# 🚀 Guia de Configuração — Desenvolvimento Local

## Requisitos

- **.NET SDK 9.0** ([download](https://dotnet.microsoft.com/download/dotnet/9.0))
- **Docker** (para o PostgreSQL local), ou qualquer PostgreSQL 15+ acessível
- Git e um editor de sua preferência

> O projeto usa **PostgreSQL em todos os ambientes** (local, CI e produção no Neon). Assim, o que funciona na sua máquina funciona em produção.

## 1. Clonar

```bash
git clone https://github.com/higorxyz/cleverbudget.git
cd cleverbudget
```

## 2. Subir o PostgreSQL local

```bash
docker compose up -d
```

Isso sobe o Postgres 17 em `localhost:5432` (banco `cleverbudget`, usuário e senha `postgres`), que já é a connection string padrão de `appsettings.Development.json`. Os dados ficam num volume Docker e sobrevivem a `docker compose down`. Para apagar tudo: `docker compose down -v`.

**Sem Docker?** Crie um banco gratuito no [Neon](https://neon.tech) (pode ser um *branch* de desenvolvimento) e defina `DATABASE_URL` no `.env`.

## 3. Configurar o `.env` (opcional)

```bash
cp .env.example .env
```

Nada é obrigatório para rodar localmente. Sem JWT configurado, a API gera uma chave temporária a cada execução. Preencha `Brevo__*` e `Cloudinary__*` só se for testar e-mails e upload de fotos. Para testar os endpoints de backup, defina `Admin__Emails` com o e-mail da sua conta local.

## 4. Rodar a API

```bash
dotnet run --project CleverBudget.Api
```

As migrations são aplicadas automaticamente na inicialização.

- API e Swagger: <http://localhost:5220>
- Health checks: <http://localhost:5220/health/live> e `/health/ready`

Use `dotnet watch run --project CleverBudget.Api` para recarregar a API a cada alteração.

## 5. Testes

```bash
dotnet test
```

Os testes não precisam de banco: usam EF InMemory e SQLite em memória. A compatibilidade das migrations com PostgreSQL é verificada no CI. Veja [TESTING.md](./TESTING.md).

## Migrations

```bash
# criar
dotnet ef migrations add NomeDaMigracao --project CleverBudget.Infrastructure --startup-project CleverBudget.Api

# aplicar manualmente (por padrão a API aplica sozinha ao iniciar)
dotnet ef database update --project CleverBudget.Infrastructure --startup-project CleverBudget.Api

# conferir se o modelo tem mudanças sem migration (o CI também verifica)
dotnet ef migrations has-pending-model-changes --project CleverBudget.Infrastructure --startup-project CleverBudget.Api
```

Instale a ferramenta uma vez com `dotnet tool install --global dotnet-ef`. Sem `DATABASE_URL`, os comandos usam o Postgres do `docker-compose`.

## Erros comuns

| Sintoma | Correção |
|---------|----------|
| `Banco de dados não configurado` | Rode `docker compose up -d` ou defina `DATABASE_URL`. |
| `Failed to connect to 127.0.0.1:5432` | O container não está no ar: `docker compose ps`. |
| `JwtSettings__SecretKey é obrigatória` | Só acontece com `ASPNETCORE_ENVIRONMENT=Production`. Defina uma chave com 32+ caracteres. |
| `403` nos endpoints de backup | Sua conta não está em `Admin__Emails`. Adicione o e-mail e faça login de novo. |
| `429 Too Many Requests` | Limite de requisições atingido. Em desenvolvimento os limites já são altos; ajuste `RateLimiting__*` se precisar. |

## E depois?

1. [Arquitetura](./ARCHITECTURE.md): como as camadas se organizam.
2. [Autenticação](./AUTHENTICATION.md) e [Variáveis de ambiente](./ENVIRONMENT_VARIABLES.md).
3. [Endpoints](./ENDPOINTS.md), para testar via Swagger/Postman.
