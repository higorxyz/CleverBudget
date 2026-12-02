# 🏗️ Arquitetura do Projeto - CleverBudget

## 📐 Visão Geral

O CleverBudget segue a **Clean Architecture** com separação clara de responsabilidades em 4 camadas principais.

```
┌─────────────────────────────────────────┐
│         CleverBudget.Api                │  ← Camada de Apresentação
│      (Controllers, Middlewares)         │
└─────────────────────────────────────────┘
                   ↓
┌─────────────────────────────────────────┐
│      CleverBudget.Application           │  ← Camada de Aplicação
│    (Services, Validators, DTOs)         │
└─────────────────────────────────────────┘
                   ↓
┌─────────────────────────────────────────┐
│         CleverBudget.Core               │  ← Camada de Domínio
│   (Entities, Interfaces, Enums)         │
└─────────────────────────────────────────┘
                   ↑
┌─────────────────────────────────────────┐
## 📐 Visão Geral

O CleverBudget utiliza uma arquitetura em camadas. Cada projeto cumpre um papel específico e depende apenas do que realmente precisa para entregar a funcionalidade.

```
┌─────────────────────────────────────────┐
│         CleverBudget.Api                │  ← Camada de Apresentação
│      (Controllers, Configuração)        │
└─────────────────────────────────────────┘
                         ↓
┌─────────────────────────────────────────┐
│      CleverBudget.Application           │  ← Camada de Aplicação
│          (Validadores)                  │
└─────────────────────────────────────────┘
                         ↓
┌─────────────────────────────────────────┐
│         CleverBudget.Core               │  ← Camada de Domínio
│    (Entidades, DTOs, Interfaces)        │
└─────────────────────────────────────────┘
                         ↑
┌─────────────────────────────────────────┐
│    CleverBudget.Infrastructure          │  ← Camada de Infraestrutura
│ (EF Core, Serviços, Integrações externas)│
└─────────────────────────────────────────┘
```

## 📦 Camadas do Projeto

### 1️⃣ **CleverBudget.Api** (Apresentação)

**Responsabilidade:** expor endpoints HTTP, aplicar autenticação/autorização e compor a pipeline da aplicação.

```
CleverBudget.Api/
├── Controllers/
│   ├── AuthController.cs
│   ├── BudgetsController.cs
│   ├── CategoriesController.cs
│   ├── ExportController.cs
│   ├── GoalsController.cs
│   ├── ProfileController.cs
│   ├── RecurringTransactionsController.cs
│   ├── ReportsController.cs
│   └── TransactionsController.cs
├── Configuration/            # Composição da aplicação, um módulo por assunto
│   ├── DatabaseExtensions.cs        # EF Core + Npgsql, migrations no startup, papel Admin
│   ├── SecurityExtensions.cs        # Identity, JWT, políticas, CORS, forwarded headers
│   ├── RateLimitingExtensions.cs    # rate limiter nativo do ASP.NET Core
│   ├── ApplicationServicesExtensions.cs  # serviços, integrações e workers
│   └── ApiExtensions.cs             # controllers, versionamento, Swagger, health checks
├── Program.cs                # ~70 linhas: só compõe os módulos acima
└── appsettings*.json
```

**Highlights:**
- ASP.NET Core 9, Minimal Hosting Model.
- `Program.cs` só compõe os módulos de `Configuration/`. Cada assunto (banco, segurança, rate limit...) tem seu próprio arquivo.
- Configuração tipada (`JwtOptions`, `AdminOptions`, `EmailOptions`...) com validação na inicialização: configuração obrigatória ausente impede a API de subir.
- Responsável apenas por orquestrar requisições; regras de negócio vivem nas camadas inferiores.

---

### 2️⃣ **CleverBudget.Application** (Aplicação)

**Responsabilidade:** centralizar validações de entrada reutilizáveis. Atualmente a pasta contém validadores FluentValidation para DTOs expostos pela API.

```
CleverBudget.Application/
└── Validators/
     ├── CreateBudgetDtoValidator.cs
     ├── CreateCategoryDtoValidator.cs
     ├── CreateGoalDtoValidator.cs
     ├── CreateRecurringTransactionDtoValidator.cs
     ├── CreateTransactionDtoValidator.cs
     ├── RegisterDtoValidator.cs
     └── UserProfileDtoValidator.cs
```

> Nota: não há serviços ou handlers nesta camada no momento. A intenção futura é mover orquestrações mais complexas para cá.

---

### 3️⃣ **CleverBudget.Core** (Domínio)

**Responsabilidade:** definir o contrato da aplicação (entidades, DTOs, enums e interfaces). Nenhuma dependência externa é utilizada aqui.

```
CleverBudget.Core/
├── Common/              # Tipos utilitários (PagedResult, PaginationParams)
├── DTOs/                # Contratos usados na fronteira da aplicação
├── Entities/            # Modelos de domínio
├── Enums/               # Enumerações compartilhadas
├── Interfaces/          # Interfaces consumidas pela API
├── Exceptions/          # Exceções de regra de negócio (moeda não suportada, cotação indisponível...)
├── Gamification/        # Catálogo de conquistas e níveis, cálculo de sequências
├── Money/               # Códigos e símbolos de moeda (ISO 4217)
├── Options/             # Configuração tipada (JwtOptions, AdminOptions, EmailOptions...)
└── Scheduling/          # RecurrenceSchedule: regras de calendário das recorrências
```

Interfaces como `ITransactionService`, `IGoalService` ou `IExportService` são implementadas na camada de infraestrutura.

---

### 4️⃣ **CleverBudget.Infrastructure** (Infraestrutura)

**Responsabilidade:** implementar as interfaces definidas no Core, coordenar o Entity Framework Core, integrar com serviços externos (Cloudinary, Brevo, QuestPDF) e hospedar os background services.

```
CleverBudget.Infrastructure/
├── Analytics/
│   └── BudgetAnalytics.cs         # Métricas e recomendações de orçamento (funções puras)
├── BackgroundJobs/                # Fila em memória + worker para tarefas curtas
├── Snapshots/
│   └── DatabaseSnapshot.cs        # Formato versionado dos backups (.json.gz)
├── Data/
│   ├── AppDbContext.cs            # IdentityDbContext + Data Protection keys; datas sempre em UTC
│   ├── DatabaseConnectionResolver.cs  # DATABASE_URL (Neon/Render) → connection string Npgsql
│   └── DesignTimeDbContextFactory.cs  # Usado pelo `dotnet ef`
├── Email/
│   └── EmailTemplates.cs          # HTML dos e-mails, com escape de dados do usuário
├── Extensions/                    # Helpers de paginação
├── Helpers/                       # PDF e classificação de categorias
├── Security/
│   ├── JwtTokenService.cs         # Emissão dos tokens de acesso
│   ├── RefreshTokenService.cs     # Sessões: rotação, detecção de reuso, revogação
│   ├── IdentityErrorTranslator.cs # Mensagens do Identity em português
│   └── TokenEncoding.cs           # Tokens dos links de e-mail em formato seguro para URL
├── Services/
│   ├── AchievementService.cs      # Gamificação
│   ├── AdminService.cs            # Painel admin (só agregados)
│   ├── AuthService.cs             # Cadastro, login, sessão, confirmação, recuperação de senha
│   ├── BackupService.cs / BackupSchedulerService.cs
│   ├── CurrencyConverter.cs       # Conversão para a moeda principal
│   ├── ExchangeRateService.cs     # Cotações (Frankfurter) com cache no banco
│   ├── ForecastService.cs         # Previsão de gastos
│   ├── BudgetAlertService.cs      # BackgroundService
│   ├── BudgetService.cs
│   ├── CategoryService.cs
│   ├── CloudinaryImageUploadService.cs
│   ├── EmailService.cs            # API REST do Brevo via HttpClient
│   ├── ExportService.cs (+ .Csv.cs, .Pdf.cs)
│   ├── FinancialInsightService.cs
│   ├── GoalService.cs
│   ├── RecurringTransactionGeneratorService.cs # BackgroundService com recuperação de dias perdidos
│   ├── RecurringTransactionService.cs
│   ├── ReportService.cs
│   ├── TransactionService.cs
│   └── UserProfileService.cs
└── Migrations/                    # Migrations do PostgreSQL (base: InitialPostgres)
```

> Não há camada de repositórios dedicada: os serviços usam diretamente o `AppDbContext` para consultar e persistir dados.

---

### 5️⃣ **CleverBudget.Tests** (Testes)

**Responsabilidade:** garantir que controllers e serviços respeitem os contratos definidos. São 492 testes, cobrindo autenticação, segurança, transações, orçamentos, metas, relatórios, exportação, backups, perfil e integrações externas simuladas.

```
CleverBudget.Tests/
├── Controllers/       # Controllers isolados com serviços simulados (Moq)
├── HealthChecks/
├── Infrastructure/    # Resolver de connection string, tradução LINQ → SQL do PostgreSQL
├── Integration/       # API completa em memória (WebApplicationFactory): auth, segurança, rate limit, Swagger
├── Scheduling/        # Regras de recorrência (catch-up, fim de mês, ano bissexto)
├── Services/          # Serviços com EF InMemory/SQLite e relógio fixo (FakeTimeProvider)
└── Validators/
```

## 🔄 Fluxo de Uma Requisição

```
1. Cliente HTTP
    ↓
2. Controller (CleverBudget.Api)
    - Valida JWT e o modelo recebido
    - Encaminha para a interface correspondente
    ↓
3. Interface definida no Core (ex.: ITransactionService)
    ↓
4. Implementação na Infrastructure
    - Usa AppDbContext (EF Core) para ler/escrever dados
    - Chama serviços auxiliares (email, exportação, storage)
    ↓
5. Banco de dados / serviços externos
    ↓
6. Resultado retorna como DTO para o controller → resposta HTTP
```

## 🎯 Padrões Utilizados

- **Injeção de dependências** para isolar contratos e implementações.
- **DTO Pattern** para controlar o que trafega pela API.
- **Result Pattern** (`AuthResult`, `OperationResult<T>`) para mensagens ricas de erro.
- **FluentValidation** para validar DTOs antes da execução de regras de negócio.
- **BackgroundService** para rotinas recorrentes (transações recorrentes, alertas de orçamento e backups).
- **Fila em background** (`IBackgroundJobQueue`) para tarefas curtas fora da requisição, como o e-mail de boas-vindas. Cada tarefa roda num escopo de DI próprio.
- **`TimeProvider`** injetado em todos os serviços que dependem da data atual, o que torna os testes determinísticos.
- **Regras puras isoladas:** `RecurrenceSchedule` (calendário de recorrências) e `BudgetAnalytics` (métricas e recomendações de orçamento) não acessam banco e são testadas diretamente.

## 🔐 Considerações de Segurança

- Autenticação baseada em JWT com ASP.NET Identity.
- Políticas de senha configuradas via `IdentityOptions`.
- Rate limiter nativo do ASP.NET Core (global e específico para autenticação), com IP real via `X-Forwarded-For`.
- Bloqueio de conta após tentativas de login falhas.
- Papel `Admin` para os endpoints de backup/restauração.
- Chaves do Data Protection persistidas no PostgreSQL, porque o disco do Render Free é efêmero.
- Upload de imagens com validação do tipo real do arquivo; moderação do Cloudinary opcional.

## � Diagrama de Dependências

```
CleverBudget.Api
     ├── depende → CleverBudget.Application
     ├── depende → CleverBudget.Infrastructure
     └── depende → CleverBudget.Core

CleverBudget.Application → CleverBudget.Core
CleverBudget.Infrastructure → CleverBudget.Core
CleverBudget.Tests → (todas as camadas conforme o cenário)

CleverBudget.Core → sem dependências internas
```

## 🔮 Próximos Passos

- Migrar orquestrações mais complexas para serviços na camada Application quando necessário.
- Reduzir consultas N+1 em serviços de orçamento e metas com consultas agregadas (hoje são 2 consultas por orçamento listado).
- Introduzir cache ou CQRS caso surja necessidade de escalabilidade.

## 📚 Documentos Relacionados

- [Guia de Configuração](./SETUP.md)
- [Autenticação](./AUTHENTICATION.md)
- [Database Schema](./DATABASE_SCHEMA.md)
- [Testes](./TESTING.md)
- **Clean Architecture** - Separação de camadas
