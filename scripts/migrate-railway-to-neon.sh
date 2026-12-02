#!/bin/sh
# Copia os DADOS do PostgreSQL antigo (Railway) para o banco novo (Neon), já com o schema criado
# pelas migrations da aplicação. Pensado para um schema de origem que foi corrigido à mão ao longo
# do tempo: copia apenas as colunas presentes nos dois lados e deixa o PostgreSQL converter os tipos
# (ex.: text → timestamptz, integer 0/1 → boolean).
#
# Uso (PowerShell ou bash, na raiz do repositório — só precisa do Docker):
#   docker run --rm -v "${PWD}/scripts:/scripts" \
#     -e SOURCE_DATABASE_URL="postgresql://...railway..." \
#     -e TARGET_DATABASE_URL="postgresql://...neon...?sslmode=require" \
#     postgres:17-alpine sh /scripts/migrate-railway-to-neon.sh
#
# Variáveis opcionais:
#   RESET_TARGET=1  apaga os dados já existentes no destino antes de copiar (para repetir a migração)
#   DRY_RUN=1       só mostra o plano (tabelas, colunas e contagens), sem copiar nada
#   MARK_EMAILS_CONFIRMED=0  não marca os e-mails migrados como confirmados (padrão: marca)

set -eu

: "${SOURCE_DATABASE_URL:?Defina SOURCE_DATABASE_URL (use a URL pública do Postgres do Railway)}"
: "${TARGET_DATABASE_URL:?Defina TARGET_DATABASE_URL (connection string do Neon)}"
RESET_TARGET="${RESET_TARGET:-0}"
DRY_RUN="${DRY_RUN:-0}"

# Ordem respeita as chaves estrangeiras (pais antes dos filhos).
TABLES="AspNetRoles AspNetUsers AspNetRoleClaims AspNetUserClaims AspNetUserLogins AspNetUserRoles AspNetUserTokens Categories Budgets Goals RecurringTransactions Transactions FinancialInsights"

src() { psql "$SOURCE_DATABASE_URL" -X -q -v ON_ERROR_STOP=1 -At "$@"; }
dst() { psql "$TARGET_DATABASE_URL" -X -q -v ON_ERROR_STOP=1 -At "$@"; }

log() { printf '%s\n' "$*"; }
fail() { printf 'ERRO: %s\n' "$*" >&2; exit 1; }

columns_of() { # $1 = função (src|dst), $2 = tabela
  "$1" -c "SELECT column_name FROM information_schema.columns
           WHERE table_schema = 'public' AND table_name = '$2'
           ORDER BY ordinal_position"
}

table_exists() { # $1 = função, $2 = tabela
  [ "$("$1" -c "SELECT to_regclass('public.\"$2\"') IS NOT NULL")" = "t" ]
}

# Filtra linhas órfãs na origem (schemas antigos podiam não ter todas as FKs).
USERS='SELECT "Id" FROM "AspNetUsers"'
ROLES='SELECT "Id" FROM "AspNetRoles"'
CATEGORIES="SELECT \"Id\" FROM \"Categories\" WHERE \"UserId\" IN ($USERS)"
filter_for() {
  case "$1" in
    AspNetRoleClaims) echo "WHERE \"RoleId\" IN ($ROLES)" ;;
    AspNetUserClaims|AspNetUserLogins|AspNetUserTokens|Categories|FinancialInsights) echo "WHERE \"UserId\" IN ($USERS)" ;;
    AspNetUserRoles) echo "WHERE \"UserId\" IN ($USERS) AND \"RoleId\" IN ($ROLES)" ;;
    Budgets|Goals|RecurringTransactions|Transactions) echo "WHERE \"UserId\" IN ($USERS) AND \"CategoryId\" IN ($CATEGORIES)" ;;
    *) echo "" ;;
  esac
}

log "==> Verificando conexões"
src -c "SELECT 1" >/dev/null || fail "não foi possível conectar na ORIGEM"
dst -c "SELECT 1" >/dev/null || fail "não foi possível conectar no DESTINO"

table_exists dst "__EFMigrationsHistory" && table_exists dst "AspNetUsers" \
  || fail "o destino não tem o schema. Faça o primeiro deploy da API apontando para o Neon (as migrations rodam no startup) e execute de novo."

existing=$(dst -c 'SELECT count(*) FROM "AspNetUsers"')
if [ "$existing" != "0" ]; then
  if [ "$RESET_TARGET" = "1" ]; then
    log "==> RESET_TARGET=1: apagando dados existentes no destino"
    if [ "$DRY_RUN" != "1" ]; then
      list=""
      for t in $TABLES; do list="$list\"$t\","; done
      dst -c "TRUNCATE ${list%,} RESTART IDENTITY CASCADE"
    fi
  else
    fail "o destino já tem $existing usuário(s). Use RESET_TARGET=1 para sobrescrever."
  fi
fi

for table in $TABLES; do
  if ! table_exists src "$table"; then
    log "--  $table: não existe na origem, ignorada"
    continue
  fi

  source_cols=$(columns_of src "$table")
  common=""
  for col in $(columns_of dst "$table"); do
    if printf '%s\n' "$source_cols" | grep -qx "$col"; then
      common="$common\"$col\","
    fi
  done
  common="${common%,}"
  [ -n "$common" ] || fail "$table: nenhuma coluna em comum entre origem e destino"

  filter=$(filter_for "$table")
  total=$(src -c "SELECT count(*) FROM \"$table\"")
  valid=$(src -c "SELECT count(*) FROM \"$table\" $filter")
  skipped=$((total - valid))

  log "==> $table: $valid linha(s)$( [ "$skipped" -gt 0 ] && printf ' (%s órfã(s) ignorada(s))' "$skipped" )"
  log "    colunas: $common"

  if [ "$DRY_RUN" = "1" ] || [ "$valid" = "0" ]; then
    continue
  fi

  src -c "\\copy (SELECT $common FROM \"$table\" $filter) TO STDOUT" \
    | dst -c "\\copy \"$table\" ($common) FROM STDIN"

  copied=$(dst -c "SELECT count(*) FROM \"$table\"")
  [ "$copied" = "$valid" ] || fail "$table: esperava $valid linha(s), destino tem $copied"
done

if [ "$DRY_RUN" = "1" ]; then
  log "==> DRY_RUN=1: nada foi copiado"
  exit 0
fi

log "==> Ajustando sequências de Id"
for table in AspNetRoleClaims AspNetUserClaims Categories Budgets Goals RecurringTransactions Transactions FinancialInsights; do
  dst -c "SELECT setval(pg_get_serial_sequence('\"$table\"', 'Id'), COALESCE(MAX(\"Id\"), 0) + 1, false) FROM \"$table\"" >/dev/null
done

# O sistema antigo só tinha uma moeda: o valor original é o próprio valor (BRL, cotação 1).
log "==> Preenchendo moeda e valor original das transações migradas"
dst -c 'UPDATE "Transactions" SET "OriginalAmount" = "Amount" WHERE "OriginalAmount" = 0' >/dev/null
dst -c 'UPDATE "RecurringTransactions" SET "OriginalAmount" = "Amount" WHERE "OriginalAmount" = 0' >/dev/null

# O sistema antigo não tinha confirmação de e-mail; sem isto, as contas migradas deixariam de
# receber alertas e exportações por e-mail até confirmarem.
if [ "${MARK_EMAILS_CONFIRMED:-1}" = "1" ]; then
  log "==> Marcando e-mails das contas migradas como confirmados"
  dst -c 'UPDATE "AspNetUsers" SET "EmailConfirmed" = true WHERE "EmailConfirmed" = false' >/dev/null
fi

log "==> Migração concluída. Contagem final no destino:"
for table in $TABLES; do
  printf '    %-24s %s\n' "$table" "$(dst -c "SELECT count(*) FROM \"$table\"")"
done
