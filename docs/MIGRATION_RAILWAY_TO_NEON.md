# 🚚 Migração: Railway → Render + Neon

Passo a passo para tirar o CleverBudget do Railway e colocá-lo em **Render (API) + Neon (PostgreSQL)**, ambos no plano gratuito, **sem perder dados**.

Tempo estimado: 30–45 minutos. Há dois caminhos:

- **Pelo GitHub Actions (recomendado):** tudo roda nos servidores do GitHub, de graça, e você não precisa instalar nada. Veja a seção logo abaixo.
- **Na sua máquina:** precisa do **Docker** (para rodar `psql`/`pg_dump` sem instalar o PostgreSQL). Siga os passos 1 a 6.

> ⚠️ **Não faça merge desta branch na `main` antes do passo 5.** A nova versão usa uma migration base nova para PostgreSQL. Se o Railway fizer deploy dela contra o banco antigo, a inicialização falha de propósito (é melhor não subir do que subir com schema errado), e a API fica fora do ar até a migração terminar.

---

## Visão geral

```
Railway (Postgres antigo)  ──dados──▶  Neon (Postgres novo, schema criado pelas migrations)
                                            ▲
Render (API nova) ──────────────────────────┘
```

1. Fazer backup completo do banco do Railway (segurança).
2. Criar o banco no Neon.
3. Criar o schema no Neon (as migrations da própria API fazem isso).
4. Copiar os dados com `scripts/migrate-railway-to-neon.sh`.
5. Publicar a API no Render.
6. Conferir e desligar o Railway.

---

## Caminho recomendado: GitHub Actions

O workflow [`.github/workflows/railway-to-neon.yml`](../.github/workflows/railway-to-neon.yml) faz o backup, cria o schema no Neon e copia os dados.

**Preparação (uma vez)**
1. Crie o banco no Neon (passo 2 abaixo) e copie a connection string.
2. No Railway, copie a `DATABASE_PUBLIC_URL` do Postgres.
3. No GitHub, em **Settings → Secrets and variables → Actions → New repository secret**, crie:
   - `RAILWAY_DATABASE_URL`: a URL pública do Railway
   - `NEON_DATABASE_URL`: a connection string do Neon
   - `BACKUP_PASSPHRASE`: uma senha longa. **Guarde-a fora do GitHub**: sem ela o backup não abre.
4. O botão "Run workflow" só aparece depois que o arquivo do workflow existe na `main`. Faça merge do pull request pequeno `chore/railway-neon-migration-workflow`, que contém **só** o workflow e o script, sem mudar a API. O Railway vai refazer o deploy da mesma versão de hoje, sem impacto.

**Execução** (aba **Actions → Migração Railway → Neon → Run workflow**). Em "Use workflow from", escolha a branch **`refactor/render-neon-restructure`**, porque é nela que está a API nova com as migrations:

| Rodada | `mode` | O que faz |
|--------|--------|-----------|
| 1 | `backup` | Só o backup criptografado do Railway, guardado como artefato por 90 dias. **Faça isso já**, antes que os créditos acabem |
| 2 | `dry-run` | Backup + cria o schema no Neon + mostra o plano da cópia (tabelas, colunas, contagens), sem gravar dados |
| 3 | `migrate` | Backup + schema + cópia real, conferindo as contagens no final |

Para repetir a cópia do zero, rode `migrate` com **reset_target** marcado. Depois siga para o **passo 5** (publicar no Render).

Para restaurar um backup baixado da aba Actions:

```bash
gpg --decrypt railway-backup-AAAAMMDD-HHMMSS.dump.gpg > railway.dump
docker run --rm -i postgres:17-alpine pg_restore --no-owner --no-privileges -d "$DATABASE_URL" < railway.dump
```

---

## 1. Backup completo do Railway (obrigatório)

No painel do Railway, abra o serviço **Postgres → Variables** e copie a **`DATABASE_PUBLIC_URL`**. A `DATABASE_URL` interna não funciona de fora do Railway.

```bash
# bash
export RAILWAY_URL='postgresql://postgres:SENHA@HOST.proxy.rlwy.net:PORTA/railway'
docker run --rm postgres:17-alpine pg_dump --format=custom --no-owner --no-privileges "$RAILWAY_URL" > railway-backup.dump
```

```powershell
# PowerShell
$env:RAILWAY_URL = 'postgresql://postgres:SENHA@HOST.proxy.rlwy.net:PORTA/railway'
docker run --rm postgres:17-alpine pg_dump --format=custom --no-owner --no-privileges $env:RAILWAY_URL > railway-backup.dump
```

Guarde o `railway-backup.dump` fora do repositório. Ele contém dados financeiros e hashes de senha de todos os usuários. Se algo der errado, este arquivo restaura tudo.

> No PowerShell 5, o `>` pode corromper arquivos binários. Prefira o PowerShell 7+ ou o Git Bash para este comando.

## 2. Criar o banco no Neon

1. Crie uma conta em <https://neon.tech> (gratuita, sem cartão).
2. **New Project** → região **AWS US East 1 (N. Virginia)**, a mesma do Render no `render.yaml`. Postgres **17**.
3. Em **Dashboard → Connect**, copie a connection string **sem pooling** (host sem `-pooler`). Exemplo:
   ```
   postgresql://neondb_owner:SENHA@ep-xxxx-123456.us-east-1.aws.neon.tech/neondb?sslmode=require&channel_binding=require
   ```

## 3. Criar o schema no Neon

As migrations rodam automaticamente quando a API inicia. Rode a API **localmente** apontando para o Neon só uma vez:

```bash
# bash, na raiz do repositório (nesta branch)
DATABASE_URL='postgresql://...neon...' dotnet run --project CleverBudget.Api
```

```powershell
# PowerShell
$env:DATABASE_URL = 'postgresql://...neon...'; dotnet run --project CleverBudget.Api
```

Espere o log `Banco de dados atualizado.` e encerre com `Ctrl+C`. Alternativa sem rodar a API: `dotnet ef database update --project CleverBudget.Infrastructure --startup-project CleverBudget.Api` com a mesma variável.

## 4. Copiar os dados

O script copia tabela por tabela, só as colunas que existem nos dois bancos. Ele converte os tipos (o banco do Railway tem colunas `text`/`integer` onde o novo tem `timestamptz`/`boolean`), ignora linhas órfãs e confere as contagens no final.

**Primeiro, uma simulação**, que não grava nada:

```bash
# bash
docker run --rm -v "$PWD/scripts:/scripts" \
  -e SOURCE_DATABASE_URL="$RAILWAY_URL" \
  -e TARGET_DATABASE_URL='postgresql://...neon...' \
  -e DRY_RUN=1 \
  postgres:17-alpine sh /scripts/migrate-railway-to-neon.sh
```

```powershell
# PowerShell
docker run --rm -v "${PWD}/scripts:/scripts" `
  -e SOURCE_DATABASE_URL="$env:RAILWAY_URL" `
  -e TARGET_DATABASE_URL='postgresql://...neon...' `
  -e DRY_RUN=1 `
  postgres:17-alpine sh /scripts/migrate-railway-to-neon.sh
```

Confira na saída as tabelas, colunas e contagens. Se estiver tudo certo, **rode de novo sem `DRY_RUN=1`**. Para repetir a cópia do zero, adicione `-e RESET_TARGET=1`.

Ao final, o script também:
- marca como confirmados os e-mails das contas migradas (o sistema antigo não tinha confirmação, e sem isso elas deixariam de receber alertas);
- preenche moeda (`BRL`), valor original e cotação (`1`) das transações e recorrências migradas.

Para não marcar os e-mails, use `-e MARK_EMAILS_CONFIRMED=0`.

Resultado esperado no final:

```
==> Migração concluída. Contagem final no destino:
    AspNetUsers              12
    Categories               108
    Transactions             1534
    ...
```

### Se algo falhar

| Erro | Causa provável | O que fazer |
|------|----------------|-------------|
| `o destino não tem o schema` | Passo 3 não foi feito | Rode a API uma vez contra o Neon |
| `o destino já tem N usuário(s)` | Já houve uma cópia | Repita com `-e RESET_TARGET=1` |
| `invalid input syntax for type ...` | Valor antigo em formato incompatível | Anote a tabela/coluna e me envie a mensagem; dá para tratar no script |
| `violates foreign key constraint` | Dado inconsistente não coberto pelos filtros | Idem |
| Falha de conexão no Railway | URL interna em vez da pública | Use `DATABASE_PUBLIC_URL` |

## 5. Publicar a API no Render

1. Faça merge desta branch na `main` e dê push.
2. Crie uma conta em <https://render.com> (plano gratuito; o login com GitHub facilita).
3. **New → Blueprint** → selecione o repositório. O Render lê o `render.yaml` e pede as variáveis marcadas com `sync: false`:

   | Variável | Valor |
   |----------|-------|
   | `DATABASE_URL` | Connection string do Neon (passo 2) |
   | `Admin__Emails` | Seu e-mail de login, para acessar os backups |
   | `Brevo__ApiKey`, `Brevo__FromEmail` | As mesmas do Railway |
   | `Cloudinary__*` | As mesmas do Railway |
   | `Cors__AllowedOrigins` | URL do front-end, se houver (vazio = qualquer origem) |
   | `Brevo__AppUrl` | URL do front-end, usada nos botões dos e-mails |

   `JwtSettings__SecretKey` é gerada automaticamente pelo Render.
4. Aguarde o deploy e abra `https://cleverbudget-api.onrender.com/health/ready`. O retorno deve ser `"status":"Healthy"`.

> 🔑 Como a chave JWT muda, todos os usuários precisam **fazer login de novo** uma vez. As senhas continuam as mesmas. A partir daí, a sessão dura 30 dias e é renovada automaticamente pelo app (refresh token).

## 6. Conferir e desligar o Railway

1. Faça login pelo Swagger (`https://cleverbudget-api.onrender.com/`) com uma conta real e confira transações, categorias e orçamentos.
2. Atualize a URL da API no front-end, se houver.
3. **Só depois de conferir**, apague o projeto no Railway.
4. (Recomendado) Ative o backup semanal gratuito. Veja [DEPLOYMENT.md](./DEPLOYMENT.md#backups).

---

## Rollback

Se precisar voltar atrás antes de apagar o Railway: reverta o merge na `main`. O Railway volta a fazer deploy da versão antiga, e o banco antigo não foi alterado em nenhum passo deste guia.
