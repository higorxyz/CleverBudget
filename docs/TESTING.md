# 🧪 Guia de Testes - CleverBudget

## 📋 Visão Geral

A solução tem **492 testes automatizados**, cobrindo serviços, controllers, validadores, regras de domínio e a API completa em memória. Eles rodam sem banco e sem rede, e o CI executa todos a cada push e pull request.

### Stack utilizada

- **xUnit** – framework base
- **Moq** – mocks para dependências (`UserManager`, `IEmailService`, etc.)
- **EF Core InMemory** – serviços com `AppDbContext`
- **EF Core SQLite (em memória)** – cenários que precisam de banco relacional com transação (backup/restauração)
- **Microsoft.AspNetCore.Mvc.Testing** – testes de integração com a API real (`WebApplicationFactory`)
- **Microsoft.Extensions.TimeProvider.Testing** – relógio fixo (`FakeTimeProvider`) para regras que dependem da data
- **Coverlet / ReportGenerator** (opcional) – geração de relatórios de cobertura

## 🏃 Como executar

Executa toda a suíte de testes:

```bash
dotnet test
```

Saída verbosa (útil para diagnosticar falhas):

```bash
dotnet test --logger "console;verbosity=detailed"
```

Filtrando por classe, método ou namespace:

```bash
# Apenas serviços
dotnet test --filter "FullyQualifiedName~CleverBudget.Tests.Services"

# Classe específica
dotnet test --filter "ClassName=TransactionServiceTests"

# Método específico
dotnet test --filter "FullyQualifiedName~CreateAsync_ValidTransaction"
```

### Cobertura de código (opcional)

```bash
dotnet test --collect:"XPlat Code Coverage"

# Relatório HTML (executar após o comando acima)
dotnet tool install --global dotnet-reportgenerator-globaltool
reportgenerator -reports:"**/coverage.cobertura.xml" -targetdir:"coveragereport" -reporttypes:Html
```

## 📁 Estrutura atual

```
CleverBudget.Tests/
├── Controllers/       # Controllers com serviços simulados (Moq)
├── HealthChecks/
├── Infrastructure/
│   ├── DatabaseConnectionResolverTests.cs   # URLs do Neon/Render → Npgsql
│   └── NpgsqlQueryTranslationTests.cs       # consultas traduzíveis para SQL do PostgreSQL
├── Integration/
│   ├── CustomWebApplicationFactory.cs       # API real com InMemory e e-mail simulado
│   └── ApiIntegrationTests.cs               # auth, bloqueio de conta, papel Admin, rate limit, Swagger
├── Scheduling/
│   └── RecurrenceScheduleTests.cs           # recuperação de dias perdidos, dia 31, 29/02
├── Services/          # Um arquivo por serviço (inclui o gerador de recorrentes e o EmailService)
└── Validators/
```

## ✍️ Escrevendo novos testes

### Padrão AAA

```csharp
[Fact]
public async Task UpdateAsync_WhenCategoryDoesNotBelongToUser_ReturnsNull()
{
    // Arrange
    using var context = TestDbContextFactory.Create();
    var service = new TransactionService(context, TimeProvider.System);

    var dto = new UpdateTransactionDto { CategoryId = 99 };

    // Act
    var result = await service.UpdateAsync(1, dto, "user-id");

    // Assert
    Assert.Null(result);
}
```

### Trabalhando com `AppDbContext`

```csharp
public static class TestDbContextFactory
{
    public static AppDbContext Create()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;

        var context = new AppDbContext(options);
        context.Database.EnsureCreated();
        return context;
    }
}
```

Lembre-se de chamar `EnsureDeleted()` ao final do teste (ou implementar `IDisposable`) para evitar vazamento de dados entre execuções.

### Mockando `UserManager<User>`

```csharp
private static Mock<UserManager<User>> BuildUserManager()
{
    var store = new Mock<IUserStore<User>>();
    return new Mock<UserManager<User>>(store.Object,
        null, null, null, null, null, null, null, null);
}
```

### Regras que dependem da data

Todos os serviços recebem `TimeProvider`. Nos testes, fixe o relógio para que o resultado não dependa do dia em que o teste roda:

```csharp
var time = new FakeTimeProvider(new DateTimeOffset(2026, 11, 15, 12, 0, 0, TimeSpan.Zero));
var service = new BudgetService(context, NullRealtimeNotifier.Instance, time);
```

### Testes de integração

`CustomWebApplicationFactory` sobe a API real (mesma pipeline de produção) trocando o PostgreSQL por InMemory, desligando os workers em background e simulando o `IEmailService`. Para mudar uma configuração num teste específico:

```csharp
using var factory = _factory.WithWebHostBuilder(b => b.UseSetting("RateLimiting:AuthPermitLimit", "2"));
```

### O que os testes não cobrem

O EF InMemory não executa SQL. A compatibilidade com PostgreSQL é garantida por:
- `NpgsqlQueryTranslationTests`, que traduz as consultas sensíveis para SQL do PostgreSQL sem precisar de banco;
- o job `migrations` do CI, que aplica as migrations num PostgreSQL 17 real e verifica se o modelo tem mudanças sem migration.

## 📊 Cobertura e metas

Ainda não há meta formal, mas recomenda-se priorizar:

1. **Serviços críticos** (autenticação, transações, orçamentos, metas).
2. **Controllers que expõem lógica condicional** (tratamento de erros, respostas específicas).
3. **Validadores** que encapsulam regras de negócio.

Quando novos módulos forem adicionados, inclua testes em paralelo sempre que possível.

## ✅ Boas práticas

- Nomeie métodos no formato `Metodo_Cenario_ResultadoEsperado`.
- Evite dependência entre testes; cada um precisa montar e limpar seus próprios dados.
- Prefira dados explícitos em vez de mocks excessivos; use InMemory para cenários EF Core.
- Utilize `Theory` + `InlineData` para cobrir múltiplos casos simples.
- Nunca use `DateTime.UtcNow` em regra de negócio: injete `TimeProvider` e use `FakeTimeProvider` nos testes.

## ⚙️ Dicas de debug

- **Visual Studio / VS Code**: execute o teste em modo debug e use breakpoints.
- **CLI**: `dotnet test --filter "FullyQualifiedName~NomeDoTeste" --logger "console;verbosity=detailed"`.
- Use `Assert.Record` ou `try/catch` para capturar exceções e validar mensagens específicas.

## 📚 Recursos úteis

- [xUnit](https://xunit.net/)
- [Moq](https://github.com/moq/moq4)
- [Testes com EF Core](https://learn.microsoft.com/ef/core/testing/)

## Próximos passos sugeridos

- Medir cobertura periodicamente (Coverlet) e definir metas graduais.
- Testes de integração contra PostgreSQL real com Testcontainers.

---

**Veja também:** [Arquitetura](./ARCHITECTURE.md) • [Contribuindo](./CONTRIBUTING.md)
