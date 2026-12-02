# 💼 CleverBudget API

> API REST de controle financeiro pessoal em **ASP.NET Core 9**, hospedada **100% no plano gratuito** (Render + Neon).

[![CI](https://github.com/higorxyz/cleverbudget/actions/workflows/ci.yml/badge.svg)](https://github.com/higorxyz/cleverbudget/actions/workflows/ci.yml)
[![.NET](https://img.shields.io/badge/.NET-9.0-512BD4?style=flat&logo=dotnet)](https://dotnet.microsoft.com/)
[![PostgreSQL](https://img.shields.io/badge/PostgreSQL-17-336791?style=flat&logo=postgresql&logoColor=white)](https://neon.tech)
[![License](https://img.shields.io/badge/license-MIT-green)](LICENSE)

---

## ✨ Funcionalidades

- 🔐 **Contas seguras**: JWT de curta duração + sessões renováveis (refresh token com detecção de roubo), confirmação de e-mail, "esqueci minha senha", bloqueio após tentativas falhas e rate limit por IP
- 💸 **Transações, categorias, metas e orçamentos**, com importação de CSV e busca/filtros
- 🌍 **Multi-moeda**: lance em USD, EUR... e o valor é convertido para a sua moeda principal com a cotação do dia
- 🔮 **Previsão de gastos**: próximos meses por categoria, somando compromissos das recorrentes e a tendência dos gastos avulsos
- 🏆 **Conquistas e níveis** para manter o hábito de organizar as finanças
- 🔁 **Transações recorrentes** geradas automaticamente, sem perder ocorrências mesmo se o servidor dormir
- 📊 **Relatórios e insights** com projeções, médias históricas e recomendações automáticas
- 📄 **Exportação PDF/CSV**, com download direto ou envio para o e-mail da conta
- 🔔 **Alertas de orçamento por e-mail** em 50%, 80% e 100% do limite
- 🖼️ **Foto de perfil** via Cloudinary, com validação do tipo real do arquivo
- 🛠️ **Painel admin**: usuários, atividade e uso do banco em relação ao limite gratuito, sem expor valores de ninguém
- 🗑️ **Exclusão da própria conta** com todos os dados (LGPD)
- 📦 **Backup e restauração** (somente administradores) e backup semanal criptografado via GitHub Actions

## 🛠️ Stack

| Camada | Tecnologia |
|--------|-----------|
| API | ASP.NET Core 9, Swagger, versionamento (v2), ProblemDetails, rate limiter nativo |
| Dados | EF Core 9 + PostgreSQL (Npgsql) |
| Autenticação | ASP.NET Identity + JWT Bearer, papel `Admin` |
| Validação | FluentValidation |
| Integrações | Brevo (e-mail), Cloudinary (imagens), Frankfurter (cotações), QuestPDF (PDF), CsvHelper |
| Testes | xUnit, Moq, WebApplicationFactory, FakeTimeProvider (492 testes) |
| Infra | Docker, Render (API), Neon (banco), GitHub Actions (CI + backups) |

## 🚀 Rodando localmente

Requisitos: [.NET 9 SDK](https://dotnet.microsoft.com/download/dotnet/9.0) e Docker.

```bash
git clone https://github.com/higorxyz/cleverbudget.git
cd cleverbudget

docker compose up -d                      # PostgreSQL local
dotnet run --project CleverBudget.Api     # aplica as migrations e sobe a API
```

- API + Swagger: <http://localhost:5220>
- Testes: `dotnet test`

Nada mais é obrigatório. Para e-mails, upload de fotos ou acesso de administrador, copie `.env.example` para `.env` e preencha. Detalhes em [docs/SETUP.md](./docs/SETUP.md).

## ☁️ Deploy gratuito

| Peça | Serviço | Plano |
|------|---------|-------|
| API (Docker) | [Render](https://render.com) | Free |
| PostgreSQL | [Neon](https://neon.tech) | Free |
| E-mails | [Brevo](https://brevo.com) | Free (300/dia) |
| Imagens | [Cloudinary](https://cloudinary.com) | Free |
| Cotações | [Frankfurter](https://frankfurter.dev) | Free, sem chave |
| CI e backups | GitHub Actions | Free |

O [`render.yaml`](./render.yaml) cria o serviço com um clique (**New → Blueprint**). Passo a passo em [docs/DEPLOYMENT.md](./docs/DEPLOYMENT.md). Para migrar do Railway, veja [docs/MIGRATION_RAILWAY_TO_NEON.md](./docs/MIGRATION_RAILWAY_TO_NEON.md).

## 🏗️ Estrutura

```
CleverBudget/
├── CleverBudget.Api/            # Controllers e composição da aplicação (Configuration/)
├── CleverBudget.Application/    # Validadores (FluentValidation)
├── CleverBudget.Core/           # Entidades, DTOs, interfaces, opções e regras de recorrência
├── CleverBudget.Infrastructure/ # EF Core, serviços, integrações, workers em background
├── CleverBudget.Tests/          # Unitários, integração e tradução SQL
├── scripts/                     # Migração de dados Railway → Neon
├── docker-compose.yml           # PostgreSQL local
├── Dockerfile                   # Imagem de produção
└── render.yaml                  # Blueprint do Render
```

## 📡 Endpoints

Todos sob `/api/v2`. A referência completa fica no Swagger e em [docs/ENDPOINTS.md](./docs/ENDPOINTS.md).

| Recurso | Rotas principais |
|---------|------------------|
| Autenticação | `POST /auth/register`, `/login`, `/refresh`, `/logout`, `/forgot-password`, `/reset-password`, `/confirm-email` |
| Transações | `GET/POST /transactions`, `PUT/DELETE /transactions/{id}`, `POST /transactions/import` |
| Categorias | `GET/POST /categories`, `GET /categories/all` |
| Recorrentes | `GET/POST /recurringtransactions`, `PUT/DELETE /recurringtransactions/{id}` |
| Orçamentos | `GET/POST /budgets`, `GET /budgets/paged` |
| Metas | `GET/POST /goals`, `GET /goals/status` |
| Relatórios | `GET /reports/summary`, `/reports/categories`, `/reports/monthly`, `/reports/detailed` |
| Insights | `GET /insights`, `GET /insights/history` |
| Previsão | `GET /forecast?months=3` |
| Conquistas | `GET /achievements` |
| Moedas | `GET /currencies`, `GET /currencies/rate?from=USD&to=BRL` |
| Exportação | `GET /export/{transactions,categories,goals,budgets/overview}/csv` e `.../pdf` |
| Perfil | `GET/PUT/DELETE /profile`, `PUT /profile/password`, `PUT /profile/currency`, `POST /profile/photo` |
| Admin | `GET /admin/overview`, `GET /admin/users`, `POST /admin/users/{id}/unlock` |
| Backups (Admin) | `GET/POST /backups`, `GET /backups/{arquivo}`, `POST /backups/restore` |
| Saúde | `GET /health/live`, `GET /health/ready` (fora de `/api/v2`) |

**Autenticação no Swagger:** faça login em `/auth/login`, clique em **Authorize** 🔒 e cole o token.

## 📚 Documentação

[Setup](./docs/SETUP.md) · [Arquitetura](./docs/ARCHITECTURE.md) · [Autenticação](./docs/AUTHENTICATION.md) · [Banco](./docs/DATABASE_SCHEMA.md) · [Endpoints](./docs/ENDPOINTS.md) · [Erros](./docs/ERROR_MESSAGES.md) · [Insights](./docs/INSIGHTS.md) · [Testes](./docs/TESTING.md) · [Deploy](./docs/DEPLOYMENT.md) · [Variáveis](./docs/ENVIRONMENT_VARIABLES.md) · [Serviços externos](./docs/EXTERNAL_SERVICES.md) · [Contribuindo](./docs/CONTRIBUTING.md)

## 🎯 Roadmap

- ✅ MVP: autenticação, transações, categorias, metas, relatórios
- ✅ Exportação PDF/CSV, e-mails, recorrentes, orçamentos com alertas, perfil com foto
- ✅ Insights financeiros automáticos, backup/restore
- ✅ Hospedagem 100% gratuita (Render + Neon), CI, backups criptografados
- ✅ Refresh tokens, confirmação de e-mail e recuperação de senha
- ✅ Previsão de gastos, multi-moeda, conquistas e painel admin
- ⬜ Front-end
- ⬜ 2FA (TOTP)

## 📄 Licença

MIT. Veja [LICENSE](LICENSE).

## 👨‍💻 Autor

**Higor Batista**: [GitHub](https://github.com/higorxyz) · [LinkedIn](https://linkedin.com/in/higorbatista)
