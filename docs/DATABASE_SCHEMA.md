# 💾 Schema do Banco de Dados

PostgreSQL 17 (Neon em produção, Docker em desenvolvimento), mapeado pelo EF Core a partir de [`AppDbContext`](../CleverBudget.Infrastructure/Data/AppDbContext.cs). A fonte da verdade é a migration [`InitialPostgres`](../CleverBudget.Infrastructure/Migrations/). Este documento descreve o que ela cria.

**Convenções**
- Datas são `timestamp with time zone` e sempre gravadas em UTC; um conversor global garante isso para todo `DateTime`.
- Valores monetários são `numeric(18,2)`; cotações, `numeric(18,8)`.
- Toda tabela de dados tem `UserId`, e todas as consultas filtram por ele.

## Diagrama

```
                         AspNetUsers (Identity + perfil)
                                   │ 1
   ┌──────────────┬───────────────┼───────────────┬──────────────┬──────────────┐
   │ N            │ N             │ N             │ N            │ N            │ N
Categories   Transactions   RecurringTx      Budgets         Goals     FinancialInsights
   │ 1            │ N             │ N             │ N            │ N
   └──────────────┴───────────────┴───────────────┴──────────────┘
          (Transactions, RecurringTx, Budgets e Goals → Categories)

AspNetUsers 1 ── N RefreshTokens        AspNetUsers 1 ── N UserAchievements
CurrencyRates (cache global de cotações)   DataProtectionKeys (chaves do ASP.NET)
```

Excluir um usuário apaga em cascata tudo o que é dele. Excluir uma categoria com transações, recorrências, orçamentos ou metas é bloqueado (`NO ACTION`); o serviço verifica isso antes e devolve uma mensagem amigável.

## Tabelas

### AspNetUsers
Tabela do ASP.NET Identity (e-mail, hash de senha, bloqueio, `EmailConfirmed`...) com campos extras:

| Campo | Tipo | Observação |
|-------|------|------------|
| FirstName, LastName | varchar(100) | |
| PhotoUrl | varchar(500), nulo | Cloudinary |
| BaseCurrency | varchar(3) | Moeda principal (ISO 4217). Padrão `BRL` |
| CreatedAt | timestamptz | |

Também existem as tabelas padrão do Identity: `AspNetRoles` (papel `Admin`), `AspNetUserRoles`, `AspNetUserClaims`, `AspNetUserLogins`, `AspNetUserTokens` e `AspNetRoleClaims`.

### Categories
| Campo | Tipo | Observação |
|-------|------|------------|
| Id | int, identity | |
| UserId | text | FK → AspNetUsers (cascade) |
| Name | varchar(100) | Índice (UserId, Name) |
| Icon | varchar(50), nulo | |
| Color | varchar(20), nulo | |
| IsDefault | boolean | Criada automaticamente no cadastro |
| Kind | varchar(30) | `Essential`, `Discretionary`, `Savings`, `Income`, `Investment`, `Debt`, `Other`. Padrão `Essential` |
| Segment | varchar(120), nulo | |
| Tags | text | JSON (`["lazer","viagem"]`). Padrão `[]` |
| CreatedAt | timestamptz | |

### Transactions
| Campo | Tipo | Observação |
|-------|------|------------|
| Id | int, identity | |
| UserId | text | FK (cascade) |
| CategoryId | int | FK → Categories (no action) |
| Type | int | 1 = Receita, 2 = Despesa |
| Amount | numeric(18,2) | **Valor na moeda principal**: é o que entra em relatórios, orçamentos e metas |
| Currency | varchar(3) | Moeda original. Padrão `BRL` |
| OriginalAmount | numeric(18,2) | Valor na moeda original |
| ExchangeRate | numeric(18,8) | Cotação usada (1 unidade da moeda original em moeda principal). Padrão `1` |
| Description | varchar(500) | |
| Date | timestamptz | Data da transação |
| CreatedAt | timestamptz | |

Índices: (UserId, Date) e (UserId, CategoryId, Date).

### RecurringTransactions
| Campo | Tipo | Observação |
|-------|------|------------|
| Id | int, identity | |
| UserId, CategoryId | | FKs como em Transactions |
| Type | int | |
| Amount | numeric(18,2) | Estimativa em moeda principal (usada na previsão) |
| Currency, OriginalAmount | | Cada ocorrência é convertida com a cotação do dia em que é gerada |
| Description | varchar(500) | |
| Frequency | int | 1 Diária, 2 Semanal, 3 Mensal, 4 Anual |
| StartDate, EndDate | timestamptz | EndDate nulo = sem fim |
| DayOfMonth | int, nulo | Mensal; dias 29–31 caem no último dia dos meses curtos |
| DayOfWeek | int, nulo | Semanal (0 = domingo) |
| IsActive | boolean | |
| LastGeneratedDate | timestamptz, nulo | Última ocorrência gerada; o gerador recupera os dias perdidos a partir dela |
| CreatedAt | timestamptz | |

Índice: (UserId, IsActive).

### Budgets
| Campo | Tipo | Observação |
|-------|------|------------|
| Id | int, identity | |
| UserId, CategoryId | | FKs |
| Amount | numeric(18,2) | Moeda principal |
| Month, Year | int | Único por (UserId, CategoryId, Month, Year) |
| AlertAt50Percent, AlertAt80Percent, AlertAt100Percent | boolean | Quais alertas por e-mail estão ligados |
| Alert50Sent, Alert80Sent, Alert100Sent | boolean | Controle para não reenviar |
| CreatedAt | timestamptz | |

### Goals
| Campo | Tipo | Observação |
|-------|------|------------|
| Id | int, identity | |
| UserId, CategoryId | | FKs |
| TargetAmount | numeric(18,2) | Moeda principal |
| Month, Year | int | Índice (UserId, Year, Month) |
| CreatedAt | timestamptz | |

### FinancialInsights
Histórico dos insights gerados (180 dias de retenção).

| Campo | Tipo |
|-------|------|
| Id | int, identity |
| UserId | text, FK (cascade) |
| Category, Severity | varchar (enum como texto) |
| Title, Summary, Recommendation | varchar(200/1000/1500) |
| ImpactAmount, BenchmarkAmount | numeric(18,2), nulo |
| GeneratedAt, StartDate, EndDate | timestamptz |
| CategoryId | int, nulo |
| IncludeIncomeInsights, IncludeExpenseInsights | boolean |
| DataPointsJson | text |

Índices: (UserId, GeneratedAt) e (UserId, Category, Severity).

### RefreshTokens
Sessões de login (30 dias, renovadas a cada uso).

| Campo | Tipo | Observação |
|-------|------|------------|
| Id | uuid | |
| UserId | text | FK (cascade) |
| TokenHash | varchar(64) | **SHA-256 do token**, nunca o token em si. Único |
| FamilyId | uuid | Tokens do mesmo login; reuso de token trocado revoga a família |
| CreatedAt, ExpiresAt | timestamptz | |
| RevokedAt | timestamptz, nulo | |
| ReplacedByTokenId | uuid, nulo | Preenchido na rotação |

### UserAchievements
| Campo | Tipo | Observação |
|-------|------|------------|
| Id | int, identity | |
| UserId | text | FK (cascade) |
| Code | varchar(50) | Código da conquista (catálogo em `AchievementCatalog`). Único por usuário |
| UnlockedAt | timestamptz | |

### CurrencyRates
Cache das cotações consultadas na Frankfurter. Cada par e data é buscado uma única vez.

| Campo | Tipo | Observação |
|-------|------|------------|
| Id | int, identity | |
| Date | timestamptz | Data pedida. Único com (BaseCurrency, QuoteCurrency) |
| BaseCurrency, QuoteCurrency | varchar(3) | |
| Rate | numeric(18,8) | 1 BaseCurrency em QuoteCurrency |
| EffectiveDate | timestamptz | Data de referência informada pelo provedor (pode ser o último dia útil) |
| FetchedAt | timestamptz | |

### DataProtectionKeys
Chaves do ASP.NET Data Protection, usadas nos tokens de confirmação de e-mail e de redefinição de senha. Ficam no banco porque o disco do Render Free é apagado a cada deploy.

## Migrations

```bash
# criar após mudar o modelo
dotnet ef migrations add NomeDaMudanca --project CleverBudget.Infrastructure --startup-project CleverBudget.Api

# aplicar (a API também aplica sozinha ao iniciar)
dotnet ef database update --project CleverBudget.Infrastructure --startup-project CleverBudget.Api

# gerar SQL para revisar
dotnet ef migrations script --project CleverBudget.Infrastructure --startup-project CleverBudget.Api -o migration.sql
```

O CI falha se o modelo mudar sem uma migration correspondente (`has-pending-model-changes`).

## Tamanho e limites

No plano gratuito do Neon (~0,5 GB), o painel admin (`GET /api/v2/admin/overview`) mostra o tamanho atual do banco e o percentual usado. Para referência, uma transação ocupa algumas centenas de bytes incluindo índices, então dezenas de milhares de transações cabem com folga.
