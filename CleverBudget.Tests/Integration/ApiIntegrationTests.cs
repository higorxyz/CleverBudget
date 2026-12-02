using System.Linq;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using CleverBudget.Core.Common;
using CleverBudget.Core.DTOs;
using CleverBudget.Core.Entities;
using CleverBudget.Core.Enums;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using CleverBudget.Core.Interfaces;
using Microsoft.AspNetCore.WebUtilities;
using Moq;

namespace CleverBudget.Tests.Integration;

public class ApiIntegrationTests : IClassFixture<CustomWebApplicationFactory>
{
    private readonly CustomWebApplicationFactory _factory;
    private readonly JsonSerializerOptions _jsonOptions = new() { PropertyNameCaseInsensitive = true };
    private const string ApiBase = "/api/v2";

    public ApiIntegrationTests(CustomWebApplicationFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task Register_ShouldReturnToken_ForValidPayload()
    {
        using var client = CreateClient();
        var email = CreateUniqueEmail();
        var registerDto = BuildRegisterDto(email);

        var response = await client.PostAsJsonAsync($"{ApiBase}/auth/register", registerDto);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var payload = await response.Content.ReadFromJsonAsync<AuthResponseDto>(_jsonOptions);
        Assert.NotNull(payload);
        Assert.False(string.IsNullOrWhiteSpace(payload!.Token));
        Assert.Equal(email, payload.Email);
    }

    [Fact]
    public async Task Login_ShouldReturnToken_AfterRegistration()
    {
        using var client = CreateClient();
        var email = CreateUniqueEmail();
        var registerDto = BuildRegisterDto(email);

        await client.PostAsJsonAsync($"{ApiBase}/auth/register", registerDto);

        using (var scope = _factory.Services.CreateScope())
        {
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<User>>();
            var user = await userManager.FindByEmailAsync(email);
            Assert.NotNull(user);
            Assert.True(await userManager.CheckPasswordAsync(user!, registerDto.Password));
        }

        var loginDto = new LoginDto
        {
            Email = email,
            Password = registerDto.Password
        };

        var loginResponse = await client.PostAsJsonAsync($"{ApiBase}/auth/login", loginDto);

        Assert.Equal(HttpStatusCode.OK, loginResponse.StatusCode);

        var auth = await loginResponse.Content.ReadFromJsonAsync<AuthResponseDto>(_jsonOptions);
        Assert.NotNull(auth);
        Assert.False(string.IsNullOrWhiteSpace(auth!.Token));
        Assert.Equal(email, auth.Email);
    }

    [Fact]
    public async Task Login_ShouldReturnUnauthorized_ForInvalidPassword()
    {
        using var client = CreateClient();
        var email = CreateUniqueEmail();
        var registerDto = BuildRegisterDto(email);

        await client.PostAsJsonAsync($"{ApiBase}/auth/register", registerDto);

        var loginDto = new LoginDto
        {
            Email = email,
            Password = "Wrong123!"
        };

        var loginResponse = await client.PostAsJsonAsync($"{ApiBase}/auth/login", loginDto);

        Assert.Equal(HttpStatusCode.Unauthorized, loginResponse.StatusCode);
    }

    [Fact]
    public async Task Register_ShouldReturnBadRequest_WhenEmailExists()
    {
        using var client = CreateClient();
        var email = CreateUniqueEmail();
        var registerDto = BuildRegisterDto(email);

        await client.PostAsJsonAsync($"{ApiBase}/auth/register", registerDto);

        var duplicatedResponse = await client.PostAsJsonAsync($"{ApiBase}/auth/register", registerDto);

        Assert.Equal(HttpStatusCode.BadRequest, duplicatedResponse.StatusCode);

        var error = await duplicatedResponse.Content.ReadFromJsonAsync<ErrorResponse>(_jsonOptions);
        Assert.NotNull(error);
        Assert.False(string.IsNullOrWhiteSpace(error!.Message));
        Assert.Equal("EMAIL_ALREADY_EXISTS", error.ErrorCode);
    }

    [Fact]
    public async Task Profile_ShouldReturnUnauthorized_WhenTokenMissing()
    {
        using var client = CreateClient();

        var response = await client.GetAsync($"{ApiBase}/profile");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Profile_ShouldReturnUserData_WhenAuthenticated()
    {
        using var client = CreateClient();
        var email = CreateUniqueEmail();
        var registerDto = BuildRegisterDto(email);

        var registerResponse = await client.PostAsJsonAsync($"{ApiBase}/auth/register", registerDto);
        var auth = await registerResponse.Content.ReadFromJsonAsync<AuthResponseDto>(_jsonOptions);
        Assert.NotNull(auth);

        AttachToken(client, auth!.Token);

        var profileResponse = await client.GetAsync($"{ApiBase}/profile");
        Assert.Equal(HttpStatusCode.OK, profileResponse.StatusCode);

        var profile = await profileResponse.Content.ReadFromJsonAsync<UserProfileDto>(_jsonOptions);
        Assert.NotNull(profile);
        Assert.Equal(email, profile!.Email);
    }

    [Fact]
    public async Task CompleteUserFlow_ShouldPersistTransaction()
    {
        using var client = CreateClient();
        var email = CreateUniqueEmail();
        var registerDto = BuildRegisterDto(email);

        var registerResponse = await client.PostAsJsonAsync($"{ApiBase}/auth/register", registerDto);
        registerResponse.EnsureSuccessStatusCode();
        var auth = await registerResponse.Content.ReadFromJsonAsync<AuthResponseDto>(_jsonOptions);
        Assert.NotNull(auth);

        using (var scope = _factory.Services.CreateScope())
        {
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<User>>();
            var user = await userManager.FindByEmailAsync(email);
            Assert.NotNull(user);
        }

        AttachToken(client, auth!.Token);

        var categoriesResponse = await client.GetAsync($"{ApiBase}/categories/all");
        categoriesResponse.EnsureSuccessStatusCode();
        var categories = await categoriesResponse.Content.ReadFromJsonAsync<List<CategoryResponseDto>>(_jsonOptions);
        Assert.NotNull(categories);
        Assert.NotEmpty(categories!);

        var categoryId = categories!.First().Id;

        var createTransactionDto = new CreateTransactionDto
        {
            Amount = 150.75m,
            Type = TransactionType.Expense,
            Description = "Integration test expense",
            CategoryId = categoryId,
            Date = DateTime.UtcNow
        };

        var transactionResponse = await client.PostAsJsonAsync($"{ApiBase}/transactions", createTransactionDto);
        Assert.Equal(HttpStatusCode.Created, transactionResponse.StatusCode);

        var createdTransaction = await transactionResponse.Content.ReadFromJsonAsync<TransactionResponseDto>(_jsonOptions);
        Assert.NotNull(createdTransaction);
        Assert.Equal(createTransactionDto.Amount, createdTransaction!.Amount);
        Assert.Equal(createTransactionDto.Description, createdTransaction.Description);
        Assert.Equal(createTransactionDto.Type, createdTransaction.Type);

        var transactionsListResponse = await client.GetAsync($"{ApiBase}/transactions");
        transactionsListResponse.EnsureSuccessStatusCode();

        var pagedResult = await transactionsListResponse.Content.ReadFromJsonAsync<PagedResult<TransactionResponseDto>>(_jsonOptions);
        Assert.NotNull(pagedResult);
        Assert.NotEmpty(pagedResult!.Items);
        Assert.Contains(pagedResult.Items, t => t.Description == createTransactionDto.Description);
    }

    [Fact]
    public async Task Backups_ShouldBeForbidden_ForRegularUsers()
    {
        using var client = CreateClient();
        var auth = await RegisterAsync(client, CreateUniqueEmail());
        AttachToken(client, auth.Token);

        var list = await client.GetAsync($"{ApiBase}/backups");
        var create = await client.PostAsync($"{ApiBase}/backups?download=true", content: null);

        Assert.Equal(HttpStatusCode.Forbidden, list.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, create.StatusCode);
    }

    [Fact]
    public async Task Backups_ShouldBeAllowed_ForConfiguredAdmin()
    {
        using var client = CreateClient();
        var auth = await LoginAsAdminAsync(client);
        AttachToken(client, auth.Token);

        var response = await client.GetAsync($"{ApiBase}/backups");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Login_ShouldLockAccount_AfterRepeatedFailures()
    {
        using var client = CreateClient();
        var email = CreateUniqueEmail();
        await RegisterAsync(client, email);

        for (var attempt = 0; attempt < 5; attempt++)
        {
            await client.PostAsJsonAsync($"{ApiBase}/auth/login", new LoginDto { Email = email, Password = "Wrong123!" });
        }

        // Mesmo com a senha correta, a conta fica bloqueada temporariamente.
        var response = await client.PostAsJsonAsync($"{ApiBase}/auth/login", new LoginDto { Email = email, Password = "P@ssw0rdA1" });
        var error = await response.Content.ReadFromJsonAsync<ErrorResponse>(_jsonOptions);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("ACCOUNT_LOCKED", error!.ErrorCode);
    }

    [Fact]
    public async Task ExportByEmail_ShouldAlwaysUseAccountEmail()
    {
        using var client = CreateClient();
        var email = CreateUniqueEmail();
        var auth = await RegisterAsync(client, email);
        await ConfirmEmailViaLinkAsync(client, email);
        AttachToken(client, auth.Token);

        _factory.EmailServiceMock
            .Setup(e => e.SendExportEmailAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<byte[]>()))
            .ReturnsAsync(true);

        // Um "email" na query string é ignorado: o destino é sempre o dono da conta.
        var response = await client.GetAsync($"{ApiBase}/export/categories/csv?Delivery=Email&Email=attacker@example.com");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        _factory.EmailServiceMock.Verify(e => e.SendExportEmailAsync(email, It.IsAny<string>(), It.IsAny<byte[]>()), Times.Once);
        _factory.EmailServiceMock.Verify(e => e.SendExportEmailAsync("attacker@example.com", It.IsAny<string>(), It.IsAny<byte[]>()), Times.Never);
    }

    [Fact]
    public async Task Register_InvalidPayload_ReturnsValidationProblem()
    {
        using var client = CreateClient();
        var invalid = new RegisterDto { FirstName = "A", LastName = "B", Email = "nao-e-email", Password = "curta", ConfirmPassword = "curta" };

        var response = await client.PostAsJsonAsync($"{ApiBase}/auth/register", invalid);
        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        Assert.Contains("\"Email\"", body);
        Assert.Contains("\"Password\"", body);
    }

    [Fact]
    public async Task SwaggerDocument_ShouldBeGenerated()
    {
        using var client = CreateClient();

        var response = await client.GetAsync("/swagger/v2/swagger.json");
        var document = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("/api/v2/transactions", document, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("/api/v2/backups/restore", document, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task HealthLive_ShouldReturnHealthy()
    {
        using var client = CreateClient();

        var response = await client.GetAsync("/health/live");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task AuthEndpoints_ShouldBeRateLimited_PerClient()
    {
        using var limitedFactory = _factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("RateLimiting:Enabled", "true");
            builder.UseSetting("RateLimiting:AuthPermitLimit", "2");
        });
        using var client = limitedFactory.CreateClient();
        var login = new LoginDto { Email = CreateUniqueEmail(), Password = "Wrong123!" };

        var statuses = new List<HttpStatusCode>();
        for (var i = 0; i < 3; i++)
        {
            var response = await client.PostAsJsonAsync($"{ApiBase}/auth/login", login);
            statuses.Add(response.StatusCode);
        }

        Assert.Equal(HttpStatusCode.Unauthorized, statuses[0]);
        Assert.Equal(HttpStatusCode.Unauthorized, statuses[1]);
        Assert.Equal(HttpStatusCode.TooManyRequests, statuses[2]);
    }

    [Fact]
    public async Task ExportByEmail_UnconfirmedAccount_IsRefused()
    {
        using var client = CreateClient();
        var email = CreateUniqueEmail();
        var auth = await RegisterAsync(client, email);
        AttachToken(client, auth.Token);

        var response = await client.GetAsync($"{ApiBase}/export/categories/csv?Delivery=Email");

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        _factory.EmailServiceMock.Verify(e => e.SendExportEmailAsync(email, It.IsAny<string>(), It.IsAny<byte[]>()), Times.Never);
    }

    [Fact]
    public async Task EmailConfirmation_LinkFromWelcomeEmail_ConfirmsAccount()
    {
        using var client = CreateClient();
        var email = CreateUniqueEmail();
        var auth = await RegisterAsync(client, email);
        Assert.False(auth.EmailConfirmed);

        var page = await ConfirmEmailViaLinkAsync(client, email);
        Assert.Contains("E-mail confirmado", page);

        AttachToken(client, auth.Token);
        var profile = await client.GetFromJsonAsync<UserProfileDto>($"{ApiBase}/profile", _jsonOptions);
        Assert.True(profile!.EmailConfirmed);
    }

    [Fact]
    public async Task EmailConfirmation_TamperedToken_IsRejected()
    {
        using var client = CreateClient();
        var email = CreateUniqueEmail();
        await RegisterAsync(client, email);
        var link = new Uri(LastEmailArgument(nameof(IEmailService.SendWelcomeEmailAsync), email, 2));
        var userId = QueryHelpers.ParseQuery(link.Query)["userId"].ToString();

        var response = await client.PostAsJsonAsync($"{ApiBase}/auth/confirm-email", new ConfirmEmailDto { UserId = userId, Token = "dG9rZW4tZmFsc28" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task PasswordReset_FullFlow_ChangesPasswordAndEndsSessions()
    {
        using var client = CreateClient();
        var email = CreateUniqueEmail();
        var auth = await RegisterAsync(client, email);

        var forgot = await client.PostAsJsonAsync($"{ApiBase}/auth/forgot-password", new ForgotPasswordDto { Email = email });
        Assert.Equal(HttpStatusCode.Accepted, forgot.StatusCode);

        var link = new Uri(LastEmailArgument(nameof(IEmailService.SendPasswordResetAsync), email, 2));
        var token = QueryHelpers.ParseQuery(link.Query)["token"].ToString();

        var reset = await client.PostAsJsonAsync($"{ApiBase}/auth/reset-password", new ResetPasswordDto
        {
            Email = email,
            Token = token,
            NewPassword = "NovaSenha123",
            ConfirmPassword = "NovaSenha123"
        });
        Assert.Equal(HttpStatusCode.NoContent, reset.StatusCode);

        var oldLogin = await client.PostAsJsonAsync($"{ApiBase}/auth/login", new LoginDto { Email = email, Password = "P@ssw0rdA1" });
        var newLogin = await client.PostAsJsonAsync($"{ApiBase}/auth/login", new LoginDto { Email = email, Password = "NovaSenha123" });
        var oldSession = await client.PostAsJsonAsync($"{ApiBase}/auth/refresh", new RefreshTokenRequestDto { RefreshToken = auth.RefreshToken });
        var reuseLink = await client.PostAsJsonAsync($"{ApiBase}/auth/reset-password", new ResetPasswordDto
        {
            Email = email,
            Token = token,
            NewPassword = "OutraSenha123",
            ConfirmPassword = "OutraSenha123"
        });

        Assert.Equal(HttpStatusCode.Unauthorized, oldLogin.StatusCode);
        Assert.Equal(HttpStatusCode.OK, newLogin.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, oldSession.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, reuseLink.StatusCode); // link de uso único
    }

    [Fact]
    public async Task PasswordReset_HtmlPage_RendersFormAndResets()
    {
        using var client = CreateClient();
        var email = CreateUniqueEmail();
        await RegisterAsync(client, email);
        await client.PostAsJsonAsync($"{ApiBase}/auth/forgot-password", new ForgotPasswordDto { Email = email });
        var link = new Uri(LastEmailArgument(nameof(IEmailService.SendPasswordResetAsync), email, 2));
        var query = QueryHelpers.ParseQuery(link.Query);

        var form = await client.GetStringAsync(link.PathAndQuery);
        var post = await client.PostAsync("/account/reset-password", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["email"] = query["email"].ToString(),
            ["token"] = query["token"].ToString(),
            ["newPassword"] = "PaginaNova123",
            ["confirmPassword"] = "PaginaNova123"
        }));

        Assert.Contains("<form", form);
        Assert.Equal(HttpStatusCode.OK, post.StatusCode);
        Assert.Contains("Senha alterada", await post.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task ForgotPassword_UnknownEmail_ReturnsAcceptedWithoutSending()
    {
        using var client = CreateClient();
        var email = CreateUniqueEmail();

        var response = await client.PostAsJsonAsync($"{ApiBase}/auth/forgot-password", new ForgotPasswordDto { Email = email });

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        _factory.EmailServiceMock.Verify(e => e.SendPasswordResetAsync(email, It.IsAny<string>(), It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task Refresh_RotatesTokens_AndAccessTokenWorks()
    {
        using var client = CreateClient();
        var auth = await RegisterAsync(client, CreateUniqueEmail());

        var response = await client.PostAsJsonAsync($"{ApiBase}/auth/refresh", new RefreshTokenRequestDto { RefreshToken = auth.RefreshToken });
        var refreshed = await response.Content.ReadFromJsonAsync<AuthResponseDto>(_jsonOptions);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.NotEqual(auth.RefreshToken, refreshed!.RefreshToken);

        AttachToken(client, refreshed.Token);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"{ApiBase}/profile")).StatusCode);
    }

    [Fact]
    public async Task Refresh_DuplicateConcurrentRefresh_DoesNotKillTheSession()
    {
        using var client = CreateClient();
        var auth = await RegisterAsync(client, CreateUniqueEmail());

        var first = await client.PostAsJsonAsync($"{ApiBase}/auth/refresh", new RefreshTokenRequestDto { RefreshToken = auth.RefreshToken });
        var rotated = (await first.Content.ReadFromJsonAsync<AuthResponseDto>(_jsonOptions))!;

        // O app manda a mesma renovação duas vezes quase juntas: a segunda é recusada...
        var duplicate = await client.PostAsJsonAsync($"{ApiBase}/auth/refresh", new RefreshTokenRequestDto { RefreshToken = auth.RefreshToken });
        var error = await duplicate.Content.ReadFromJsonAsync<ErrorResponse>(_jsonOptions);
        // ...mas a sessão continua valendo com o token novo.
        var legit = await client.PostAsJsonAsync($"{ApiBase}/auth/refresh", new RefreshTokenRequestDto { RefreshToken = rotated.RefreshToken });

        Assert.Equal(HttpStatusCode.Unauthorized, duplicate.StatusCode);
        Assert.Equal("INVALID_REFRESH_TOKEN", error!.ErrorCode);
        Assert.Equal(HttpStatusCode.OK, legit.StatusCode);
    }

    [Fact]
    public async Task Logout_RevokesRefreshToken()
    {
        using var client = CreateClient();
        var auth = await RegisterAsync(client, CreateUniqueEmail());

        var logout = await client.PostAsJsonAsync($"{ApiBase}/auth/logout", new RefreshTokenRequestDto { RefreshToken = auth.RefreshToken });
        var refresh = await client.PostAsJsonAsync($"{ApiBase}/auth/refresh", new RefreshTokenRequestDto { RefreshToken = auth.RefreshToken });

        Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, refresh.StatusCode);
    }

    [Fact]
    public async Task ForeignCurrencyTransaction_IsConvertedToBaseCurrency()
    {
        using var client = CreateClient();
        var auth = await RegisterAsync(client, CreateUniqueEmail());
        AttachToken(client, auth.Token);
        var categoryId = (await client.GetFromJsonAsync<List<CategoryResponseDto>>($"{ApiBase}/categories/all", _jsonOptions))!.First().Id;

        var response = await client.PostAsJsonAsync($"{ApiBase}/transactions", new CreateTransactionDto
        {
            Amount = 20m,
            Currency = "usd",
            Type = TransactionType.Expense,
            Description = "Compra internacional",
            CategoryId = categoryId,
            Date = DateTime.UtcNow
        });
        var created = await response.Content.ReadFromJsonAsync<TransactionResponseDto>(_jsonOptions);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Equal("USD", created!.Currency);
        Assert.Equal(20m, created.OriginalAmount);
        Assert.Equal(5m, created.ExchangeRate);
        Assert.Equal(100m, created.Amount); // 20 USD × 5 = R$ 100

        // Mudar o valor (mesma moeda e mesma data) mantém a cotação original.
        var updated = await client.PutAsJsonAsync($"{ApiBase}/transactions/{created.Id}", new UpdateTransactionDto { Amount = 30m });
        var afterUpdate = await updated.Content.ReadFromJsonAsync<TransactionResponseDto>(_jsonOptions);
        Assert.Equal(150m, afterUpdate!.Amount);
        Assert.Equal(5m, afterUpdate.ExchangeRate);
    }

    [Fact]
    public async Task ForeignCurrencyTransaction_ProviderDown_Returns503UnlessRateIsInformed()
    {
        using var client = CreateClient();
        var auth = await RegisterAsync(client, CreateUniqueEmail());
        AttachToken(client, auth.Token);
        var categoryId = (await client.GetFromJsonAsync<List<CategoryResponseDto>>($"{ApiBase}/categories/all", _jsonOptions))!.First().Id;
        var dto = new CreateTransactionDto { Amount = 10m, Currency = "EUR", Type = TransactionType.Expense, Description = "Viagem", CategoryId = categoryId, Date = DateTime.UtcNow };

        _factory.ExchangeRates.Unavailable = true;
        try
        {
            var unavailable = await client.PostAsJsonAsync($"{ApiBase}/transactions", dto);
            dto.ExchangeRate = 6.25m;
            var manual = await client.PostAsJsonAsync($"{ApiBase}/transactions", dto);
            var created = await manual.Content.ReadFromJsonAsync<TransactionResponseDto>(_jsonOptions);

            Assert.Equal(HttpStatusCode.ServiceUnavailable, unavailable.StatusCode);
            Assert.Contains("EXCHANGE_RATE_UNAVAILABLE", await unavailable.Content.ReadAsStringAsync());
            Assert.Equal(HttpStatusCode.Created, manual.StatusCode);
            Assert.Equal(62.50m, created!.Amount);
        }
        finally
        {
            _factory.ExchangeRates.Unavailable = false;
        }
    }

    [Fact]
    public async Task UnsupportedCurrency_Returns400()
    {
        using var client = CreateClient();
        var auth = await RegisterAsync(client, CreateUniqueEmail());
        AttachToken(client, auth.Token);
        var categoryId = (await client.GetFromJsonAsync<List<CategoryResponseDto>>($"{ApiBase}/categories/all", _jsonOptions))!.First().Id;

        var response = await client.PostAsJsonAsync($"{ApiBase}/transactions", new CreateTransactionDto
        {
            Amount = 10m, Currency = "JPY", Type = TransactionType.Expense, Description = "Iene", CategoryId = categoryId, Date = DateTime.UtcNow
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("UNSUPPORTED_CURRENCY", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task BaseCurrency_CanChangeOnlyWhileAccountIsEmpty()
    {
        using var client = CreateClient();
        var auth = await RegisterAsync(client, CreateUniqueEmail());
        AttachToken(client, auth.Token);

        var change = await client.PutAsJsonAsync($"{ApiBase}/profile/currency", new ChangeBaseCurrencyDto { Currency = "USD" });
        var profile = await client.GetFromJsonAsync<UserProfileDto>($"{ApiBase}/profile", _jsonOptions);
        Assert.Equal(HttpStatusCode.NoContent, change.StatusCode);
        Assert.Equal("USD", profile!.BaseCurrency);

        var categoryId = (await client.GetFromJsonAsync<List<CategoryResponseDto>>($"{ApiBase}/categories/all", _jsonOptions))!.First().Id;
        await client.PostAsJsonAsync($"{ApiBase}/transactions", new CreateTransactionDto
        {
            Amount = 10m, Type = TransactionType.Expense, Description = "Primeira", CategoryId = categoryId, Date = DateTime.UtcNow
        });

        var locked = await client.PutAsJsonAsync($"{ApiBase}/profile/currency", new ChangeBaseCurrencyDto { Currency = "BRL" });
        Assert.Equal(HttpStatusCode.Conflict, locked.StatusCode);
    }

    [Fact]
    public async Task Register_WithBaseCurrency_AndCurrenciesEndpoints()
    {
        using var client = CreateClient();
        var dto = BuildRegisterDto(CreateUniqueEmail());
        dto.BaseCurrency = "eur";
        var register = await client.PostAsJsonAsync($"{ApiBase}/auth/register", dto);
        var auth = (await register.Content.ReadFromJsonAsync<AuthResponseDto>(_jsonOptions))!;
        AttachToken(client, auth.Token);

        var profile = await client.GetFromJsonAsync<UserProfileDto>($"{ApiBase}/profile", _jsonOptions);
        var currencies = await client.GetFromJsonAsync<List<CurrencyDto>>($"{ApiBase}/currencies", _jsonOptions);
        var rate = await client.GetFromJsonAsync<ExchangeRateDto>($"{ApiBase}/currencies/rate?from=usd&to=brl", _jsonOptions);
        var invalid = await client.GetAsync($"{ApiBase}/currencies/rate?from=dolar&to=brl");

        Assert.Equal("EUR", profile!.BaseCurrency);
        Assert.Contains(currencies!, c => c.Code == "USD");
        Assert.Equal(5m, rate!.Rate);
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
    }

    [Fact]
    public async Task CsvImport_SupportsOptionalCurrencyColumn()
    {
        using var client = CreateClient();
        var auth = await RegisterAsync(client, CreateUniqueEmail());
        AttachToken(client, auth.Token);
        var csv = "date,description,amount,type,category,currency\n2026-11-10,Livro importado,12,Expense,Educação,USD\n2026-11-11,Padaria,8.5,Expense,Alimentação,\n";

        using var form = new MultipartFormDataContent
        {
            { new ByteArrayContent(System.Text.Encoding.UTF8.GetBytes(csv)), "File", "extrato.csv" }
        };
        var response = await client.PostAsync($"{ApiBase}/transactions/import", form);
        var result = await response.Content.ReadFromJsonAsync<TransactionImportResultDto>(_jsonOptions);
        var list = await client.GetFromJsonAsync<PagedResult<TransactionResponseDto>>($"{ApiBase}/transactions?pageSize=10", _jsonOptions);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(2, result!.Imported);
        var book = list!.Items.Single(t => t.Description == "Livro importado");
        Assert.Equal("USD", book.Currency);
        Assert.Equal(60m, book.Amount);
        Assert.Equal("BRL", list.Items.Single(t => t.Description == "Padaria").Currency);
    }

    private async Task<string> ConfirmEmailViaLinkAsync(HttpClient client, string email)
    {
        var link = new Uri(LastEmailArgument(nameof(IEmailService.SendWelcomeEmailAsync), email, 2));
        var response = await client.GetAsync(link.PathAndQuery);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadAsStringAsync();
    }

    /// <summary>Argumento da última chamada do e-mail simulado <paramref name="method"/> para <paramref name="recipient"/>.</summary>
    private string LastEmailArgument(string method, string recipient, int argumentIndex)
    {
        var invocation = _factory.EmailServiceMock.Invocations
            .Last(i => i.Method.Name == method && (string)i.Arguments[0] == recipient);
        return (string)invocation.Arguments[argumentIndex]!;
    }

    [Fact]
    public async Task AdminEndpoints_AreForbiddenForRegularUsers()
    {
        using var client = CreateClient();
        var auth = await RegisterAsync(client, CreateUniqueEmail());
        AttachToken(client, auth.Token);

        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync($"{ApiBase}/admin/overview")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync($"{ApiBase}/admin/users")).StatusCode);
    }

    [Fact]
    public async Task AdminPanel_ShowsAggregatesAndManagesAccounts()
    {
        using var client = CreateClient();
        var admin = await LoginAsAdminAsync(client);

        // Uma conta comum bloqueada por senhas erradas.
        var victimEmail = CreateUniqueEmail();
        await RegisterAsync(client, victimEmail);
        for (var i = 0; i < 5; i++)
        {
            await client.PostAsJsonAsync($"{ApiBase}/auth/login", new LoginDto { Email = victimEmail, Password = "Errada123" });
        }

        AttachToken(client, admin.Token);
        var overview = await client.GetFromJsonAsync<AdminOverviewDto>($"{ApiBase}/admin/overview", _jsonOptions);
        var users = await client.GetFromJsonAsync<PagedResult<AdminUserDto>>($"{ApiBase}/admin/users?search={Uri.EscapeDataString(victimEmail)}", _jsonOptions);
        var victim = Assert.Single(users!.Items);

        Assert.True(overview!.Users.Total >= 2);
        Assert.True(overview.Users.Admins >= 1);
        Assert.True(overview.Users.CurrentlyLockedOut >= 1);
        Assert.Equal(512L * 1024 * 1024, overview.Storage.DatabaseSizeLimitBytes);
        Assert.Equal("Test", overview.Runtime.Environment);
        Assert.NotNull(victim.LockedOutUntil);

        var unlock = await client.PostAsync($"{ApiBase}/admin/users/{victim.Id}/unlock", content: null);
        Assert.Equal(HttpStatusCode.NoContent, unlock.StatusCode);

        var login = await client.PostAsJsonAsync($"{ApiBase}/auth/login", new LoginDto { Email = victimEmail, Password = "P@ssw0rdA1" });
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);

        Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsync($"{ApiBase}/admin/users/nao-existe/unlock", content: null)).StatusCode);
    }

    [Fact]
    public async Task AdminRevokeSessions_InvalidatesUserRefreshTokens()
    {
        using var client = CreateClient();
        var admin = await LoginAsAdminAsync(client);
        var targetEmail = CreateUniqueEmail();
        var target = await RegisterAsync(client, targetEmail);

        AttachToken(client, admin.Token);
        var users = await client.GetFromJsonAsync<PagedResult<AdminUserDto>>($"{ApiBase}/admin/users?search={Uri.EscapeDataString(targetEmail)}", _jsonOptions);
        var targetId = Assert.Single(users!.Items).Id;
        var revoke = await client.PostAsync($"{ApiBase}/admin/users/{targetId}/revoke-sessions", content: null);
        var refresh = await client.PostAsJsonAsync($"{ApiBase}/auth/refresh", new RefreshTokenRequestDto { RefreshToken = target.RefreshToken });

        Assert.Equal(HttpStatusCode.NoContent, revoke.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, refresh.StatusCode);
    }

    [Fact]
    public async Task DeleteAccount_RequiresPasswordAndRemovesAllData()
    {
        using var client = CreateClient();
        var email = CreateUniqueEmail();
        var auth = await RegisterAsync(client, email);
        AttachToken(client, auth.Token);

        var categories = await client.GetFromJsonAsync<List<CategoryResponseDto>>($"{ApiBase}/categories/all", _jsonOptions);
        await client.PostAsJsonAsync($"{ApiBase}/transactions", new CreateTransactionDto
        {
            Amount = 42m,
            Type = TransactionType.Expense,
            Description = "Antes de excluir",
            CategoryId = categories!.First().Id,
            Date = DateTime.UtcNow
        });
        await client.GetAsync($"{ApiBase}/achievements");

        var wrong = await client.SendAsync(new HttpRequestMessage(HttpMethod.Delete, $"{ApiBase}/profile") { Content = JsonContent.Create(new DeleteAccountDto { Password = "Errada123" }) });
        var right = await client.SendAsync(new HttpRequestMessage(HttpMethod.Delete, $"{ApiBase}/profile") { Content = JsonContent.Create(new DeleteAccountDto { Password = "P@ssw0rdA1" }) });
        var login = await client.PostAsJsonAsync($"{ApiBase}/auth/login", new LoginDto { Email = email, Password = "P@ssw0rdA1" });

        Assert.Equal(HttpStatusCode.BadRequest, wrong.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, right.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, login.StatusCode);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<CleverBudget.Infrastructure.Data.AppDbContext>();
        Assert.False(db.Transactions.Any(t => t.Description == "Antes de excluir"));
        Assert.False(db.Users.Any(u => u.Email == email));
    }

    [Fact]
    public async Task ForecastAndAchievements_RespondForAuthenticatedUser()
    {
        using var client = CreateClient();
        var auth = await RegisterAsync(client, CreateUniqueEmail());
        AttachToken(client, auth.Token);

        var forecast = await client.GetFromJsonAsync<ForecastDto>($"{ApiBase}/forecast?months=4", _jsonOptions);
        var achievements = await client.GetFromJsonAsync<AchievementsOverviewDto>($"{ApiBase}/achievements", _jsonOptions);
        var invalidMonths = await client.GetAsync($"{ApiBase}/forecast?months=50");

        Assert.Equal(4, forecast!.Months.Count);
        Assert.Equal(1, achievements!.Level);
        Assert.Equal(HttpStatusCode.BadRequest, invalidMonths.StatusCode);
    }

    private async Task<AuthResponseDto> LoginAsAdminAsync(HttpClient client)
    {
        var register = await client.PostAsJsonAsync($"{ApiBase}/auth/register", BuildRegisterDto(CustomWebApplicationFactory.AdminEmail));
        if (register.IsSuccessStatusCode)
        {
            return (await register.Content.ReadFromJsonAsync<AuthResponseDto>(_jsonOptions))!;
        }

        var login = await client.PostAsJsonAsync($"{ApiBase}/auth/login", new LoginDto { Email = CustomWebApplicationFactory.AdminEmail, Password = "P@ssw0rdA1" });
        login.EnsureSuccessStatusCode();
        return (await login.Content.ReadFromJsonAsync<AuthResponseDto>(_jsonOptions))!;
    }

    private async Task<AuthResponseDto> RegisterAsync(HttpClient client, string email)
    {
        var response = await client.PostAsJsonAsync($"{ApiBase}/auth/register", BuildRegisterDto(email));
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<AuthResponseDto>(_jsonOptions))!;
    }

    private HttpClient CreateClient() => _factory.CreateClient();

    private static RegisterDto BuildRegisterDto(string email)
    {
        return new RegisterDto
        {
            FirstName = "Test",
            LastName = "User",
            Email = email,
            Password = "P@ssw0rdA1",
            ConfirmPassword = "P@ssw0rdA1"
        };
    }

    private static string CreateUniqueEmail() => $"user_{Guid.NewGuid():N}@example.com";

    private static void AttachToken(HttpClient client, string token)
    {
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
    }

    private record ErrorResponse(string Message, string? ErrorCode);
}
