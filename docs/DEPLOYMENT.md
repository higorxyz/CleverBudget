# 🚢 Deploy — Render + Neon (100% gratuito)

A API roda no **Render** (plano Free, container Docker) com banco **PostgreSQL no Neon** (plano Free). Todas as integrações também têm plano gratuito:

| Peça | Serviço | Limite gratuito relevante |
|------|---------|---------------------------|
| API | Render Free | 512 MB RAM, 0,1 vCPU, 750 h/mês, **dorme após ~15 min sem tráfego** |
| Banco | Neon Free | ~0,5 GB por projeto, compute suspenso quando ocioso (acorda em < 1 s) |
| E-mails | Brevo Free | 300 e-mails/dia |
| Imagens | Cloudinary Free | Créditos mensais suficientes para fotos de perfil |
| PDF | QuestPDF Community | Gratuita para receita anual < US$ 1 mi |
| CI / backups | GitHub Actions | Ilimitado em repositórios públicos; 2.000 min/mês em privados |

> Os limites mudam com o tempo. Confira as páginas de preço de cada serviço.

Migrando do Railway? Siga [MIGRATION_RAILWAY_TO_NEON.md](./MIGRATION_RAILWAY_TO_NEON.md).

---

## Primeiro deploy

### 1. Banco no Neon

1. <https://neon.tech> → **New Project** → região **AWS US East 1 (N. Virginia)**, a mesma do Render, para reduzir a latência.
2. **Dashboard → Connect** → copie a connection string **sem pooling** (host sem `-pooler`).

A API aceita a URL do jeito que o Neon entrega (`postgresql://...?sslmode=require&channel_binding=require`). Não é preciso converter.

### 2. API no Render

1. <https://render.com> → **New → Blueprint** → selecione o repositório.
2. O Render lê o [`render.yaml`](../render.yaml) e pede as variáveis secretas. Veja a lista em [ENVIRONMENT_VARIABLES.md](./ENVIRONMENT_VARIABLES.md).
3. `JwtSettings__SecretKey` é gerada automaticamente.
4. No primeiro start, a API aplica as migrations no Neon e cria o papel `Admin`.

Verificação:

```bash
curl https://cleverbudget-api.onrender.com/health/live    # processo no ar
curl https://cleverbudget-api.onrender.com/health/ready   # banco acessível
```

A documentação Swagger fica na raiz: `https://cleverbudget-api.onrender.com/`.

### 3. Deploys seguintes

`autoDeploy: true`: cada push na `main` gera um deploy novo. O CI (`.github/workflows/ci.yml`) roda testes, valida as migrations num PostgreSQL real e compila a imagem Docker.

---

## Como a aplicação lida com o plano gratuito

| Situação | Comportamento |
|----------|---------------|
| **API dormindo** | A primeira requisição após ~15 min ociosa leva de 30 a 60 s (cold start). As seguintes são normais. |
| **Transações recorrentes** | Ao acordar, o gerador cria todas as ocorrências que deveriam ter sido geradas enquanto a API dormia (até 366 dias para trás). Nada se perde. |
| **Alertas de orçamento** | Verificados ao acordar e a cada 6 h enquanto a API está no ar. |
| **Disco efêmero** | Nada importante fica em disco. As chaves do Data Protection ficam no PostgreSQL e o backup automático em disco vem desligado. |
| **Neon ocioso** | O compute suspende e acorda sozinho na primeira consulta, em menos de 1 s. |
| **Configuração ausente** | A API **não sobe** sem `DATABASE_URL` ou sem `JwtSettings__SecretKey`. O log mostra exatamente o que falta, e o Render marca o deploy como falho. |

### Evitar o cold start (opcional)

Um monitor gratuito chamando `/health/live` a cada 10 minutos mantém a API acordada. Uma instância 24/7 consome ~744 h, dentro das 750 h/mês. Opções sem custo: [UptimeRobot](https://uptimerobot.com) e [cron-job.org](https://cron-job.org).

O endpoint `/health/live` não consulta o banco, então o Neon continua podendo suspender.

---

## Backups

O plano gratuito do Neon guarda um histórico curto para restauração pontual. Para ter cópias fora da hospedagem, há duas opções gratuitas:

### Workflow semanal (recomendado)

[`.github/workflows/db-backup.yml`](../.github/workflows/db-backup.yml) roda toda segunda-feira. Ele faz `pg_dump` do Neon, **criptografa com AES-256** e guarda o arquivo como artefato do GitHub por 30 dias.

Para ativar, em **Settings → Secrets and variables → Actions**, crie:

- `NEON_DATABASE_URL`: connection string do Neon.
- `BACKUP_PASSPHRASE`: senha longa. **Guarde-a fora do GitHub**: sem ela o backup não abre.

Para restaurar:

```bash
gpg --decrypt cleverbudget-AAAAMMDD.dump.gpg > cleverbudget.dump
docker run --rm -i postgres:17-alpine pg_restore --no-owner --no-privileges --clean --if-exists -d "$DATABASE_URL" < cleverbudget.dump
```

### Endpoint da API (sob demanda)

Contas listadas em `Admin__Emails` podem usar:

- `POST /api/v2/backups?download=true`: baixa um snapshot `.json.gz` com todos os dados.
- `POST /api/v2/backups/restore`: restaura um snapshot. **Substitui todo o banco.**

---

## Rodar a imagem Docker localmente

```bash
docker compose up -d                                    # PostgreSQL local
docker build -t cleverbudget-api .
docker run --rm -p 8080:8080 \
  -e DATABASE_URL="postgres://postgres:postgres@host.docker.internal:5432/cleverbudget" \
  -e JwtSettings__SecretKey="uma-chave-local-com-pelo-menos-32-caracteres" \
  cleverbudget-api
```

---

## Outras hospedagens

A imagem não depende do Render: lê a porta de `PORT` e o banco de `DATABASE_URL`. Funciona em Koyeb, Fly.io, Google Cloud Run ou numa VM própria (ex.: Oracle Cloud Always Free) com o mesmo conjunto de variáveis.
