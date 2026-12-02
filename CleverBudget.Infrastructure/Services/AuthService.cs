using CleverBudget.Core.DTOs;
using CleverBudget.Core.Entities;
using CleverBudget.Core.Enums;
using CleverBudget.Core.Interfaces;
using CleverBudget.Core.Money;
using CleverBudget.Core.Options;
using CleverBudget.Infrastructure.Data;
using CleverBudget.Infrastructure.Security;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CleverBudget.Infrastructure.Services;

public class AuthService : IAuthService
{
    private const string InvalidCredentialsMessage = "E-mail ou senha incorretos. Verifique seus dados e tente novamente.";
    private const string InvalidSessionMessage = "Sessão expirada. Faça login novamente.";

    private readonly UserManager<User> _userManager;
    private readonly IJwtTokenService _tokenService;
    private readonly IRefreshTokenService _refreshTokens;
    private readonly IAccountLinkBuilder _links;
    private readonly IExchangeRateService _exchangeRates;
    private readonly AppDbContext _context;
    private readonly IBackgroundJobQueue _jobQueue;
    private readonly AdminOptions _adminOptions;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<AuthService> _logger;

    public AuthService(
        UserManager<User> userManager,
        IJwtTokenService tokenService,
        IRefreshTokenService refreshTokens,
        IAccountLinkBuilder links,
        IExchangeRateService exchangeRates,
        AppDbContext context,
        IBackgroundJobQueue jobQueue,
        IOptions<AdminOptions> adminOptions,
        TimeProvider timeProvider,
        ILogger<AuthService> logger)
    {
        _userManager = userManager;
        _tokenService = tokenService;
        _refreshTokens = refreshTokens;
        _links = links;
        _exchangeRates = exchangeRates;
        _context = context;
        _jobQueue = jobQueue;
        _adminOptions = adminOptions.Value;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    private int RequiredPasswordLength => _userManager.Options?.Password.RequiredLength ?? 8;

    public async Task<AuthResult> RegisterAsync(RegisterDto registerDto)
    {
        if (registerDto.Password != registerDto.ConfirmPassword)
        {
            return Failure("As senhas não conferem. Por favor, digite a mesma senha nos dois campos.", "PASSWORD_MISMATCH");
        }

        var existingUser = await _userManager.FindByEmailAsync(registerDto.Email);
        if (existingUser != null)
        {
            return Failure("Já existe uma conta com esse e-mail. Tente fazer login ou use outro e-mail.", "EMAIL_ALREADY_EXISTS");
        }

        var baseCurrency = Currencies.Normalize(registerDto.BaseCurrency);
        if (!await _exchangeRates.IsSupportedAsync(baseCurrency))
        {
            return Failure($"A moeda '{baseCurrency}' não é suportada.", "UNSUPPORTED_CURRENCY");
        }

        var user = new User
        {
            UserName = registerDto.Email,
            Email = registerDto.Email,
            FirstName = registerDto.FirstName,
            LastName = registerDto.LastName,
            BaseCurrency = baseCurrency,
            CreatedAt = _timeProvider.GetUtcNow().UtcDateTime
        };

        var result = await _userManager.CreateAsync(user, registerDto.Password);

        if (!result.Succeeded)
        {
            var error = result.Errors.FirstOrDefault();
            return Failure(IdentityErrorTranslator.Describe(error, RequiredPasswordLength), error?.Code ?? "REGISTRATION_FAILED");
        }

        await CreateDefaultCategoriesAsync(user.Id);
        await EnsureAdminRoleAsync(user);

        // O link é montado ainda durante a requisição; o envio acontece em background.
        var confirmationLink = await BuildConfirmationLinkAsync(user);
        var email = user.Email!;
        var fullName = FullName(user);
        _jobQueue.Enqueue("welcome-email", (services, _) =>
            services.GetRequiredService<IEmailService>().SendWelcomeEmailAsync(email, fullName, confirmationLink));

        return Success(await CreateSessionAsync(user));
    }

    public async Task<AuthResult> LoginAsync(LoginDto loginDto)
    {
        var user = await _userManager.FindByEmailAsync(loginDto.Email);

        // Mesma mensagem para e-mail inexistente e senha errada: não revela quais contas existem.
        if (user == null)
        {
            return Failure(InvalidCredentialsMessage, "INVALID_CREDENTIALS");
        }

        if (await _userManager.IsLockedOutAsync(user))
        {
            return Failure("Muitas tentativas de login. Aguarde alguns minutos e tente novamente.", "ACCOUNT_LOCKED");
        }

        if (!await _userManager.CheckPasswordAsync(user, loginDto.Password))
        {
            await _userManager.AccessFailedAsync(user);
            return Failure(InvalidCredentialsMessage, "INVALID_CREDENTIALS");
        }

        await _userManager.ResetAccessFailedCountAsync(user);
        await EnsureAdminRoleAsync(user);

        return Success(await CreateSessionAsync(user));
    }

    public async Task<AuthResult> RefreshAsync(string refreshToken)
    {
        var rotation = await _refreshTokens.RotateAsync(refreshToken);
        if (rotation.Status != RefreshRotationStatus.Rotated)
        {
            return Failure(InvalidSessionMessage, rotation.Status == RefreshRotationStatus.Reused ? "REFRESH_TOKEN_REUSED" : "INVALID_REFRESH_TOKEN");
        }

        var user = await _userManager.FindByIdAsync(rotation.UserId!);
        if (user == null || await _userManager.IsLockedOutAsync(user))
        {
            await _refreshTokens.RevokeAsync(rotation.Token!.Token);
            return Failure(InvalidSessionMessage, "INVALID_REFRESH_TOKEN");
        }

        return Success(await CreateAccessTokenAsync(user, rotation.Token!));
    }

    public Task LogoutAsync(string refreshToken) => _refreshTokens.RevokeAsync(refreshToken);

    public async Task ForgotPasswordAsync(string email)
    {
        var user = await _userManager.FindByEmailAsync(email);
        if (user?.Email is null)
        {
            // Sem resposta diferente para e-mails desconhecidos.
            _logger.LogInformation("Pedido de redefinição de senha para e-mail não cadastrado.");
            return;
        }

        var token = await _userManager.GeneratePasswordResetTokenAsync(user);
        var link = _links.PasswordReset(user.Email, TokenEncoding.Encode(token));
        var toEmail = user.Email;
        var fullName = FullName(user);

        _jobQueue.Enqueue("password-reset-email", (services, _) =>
            services.GetRequiredService<IEmailService>().SendPasswordResetAsync(toEmail, fullName, link));
    }

    public async Task<OperationResult> ResetPasswordAsync(ResetPasswordDto dto)
    {
        if (dto.NewPassword != dto.ConfirmPassword)
        {
            return OperationResult.FailureResult("A nova senha e a confirmação não conferem.", "PASSWORD_MISMATCH");
        }

        var user = await _userManager.FindByEmailAsync(dto.Email);
        var token = TokenEncoding.Decode(dto.Token);
        if (user == null || token == null)
        {
            return OperationResult.FailureResult(IdentityErrorTranslator.Describe(new IdentityError { Code = "InvalidToken" }, RequiredPasswordLength), "InvalidToken");
        }

        var result = await _userManager.ResetPasswordAsync(user, token, dto.NewPassword);
        if (!result.Succeeded)
        {
            var error = result.Errors.FirstOrDefault();
            return OperationResult.FailureResult(IdentityErrorTranslator.Describe(error, RequiredPasswordLength, "A nova senha"), error?.Code ?? "RESET_PASSWORD_FAILED");
        }

        // O link chegou nesse endereço: ele está comprovado.
        if (!user.EmailConfirmed)
        {
            user.EmailConfirmed = true;
            await _userManager.UpdateAsync(user);
        }

        await _userManager.ResetAccessFailedCountAsync(user);
        await _userManager.SetLockoutEndDateAsync(user, null);
        await _refreshTokens.RevokeAllAsync(user.Id);

        _logger.LogInformation("Senha redefinida para o usuário {UserId}; sessões revogadas.", user.Id);
        return OperationResult.SuccessResult();
    }

    public async Task<OperationResult> ConfirmEmailAsync(string userId, string encodedToken)
    {
        var user = await _userManager.FindByIdAsync(userId);
        var token = TokenEncoding.Decode(encodedToken);
        if (user == null || token == null)
        {
            return OperationResult.FailureResult("O link de confirmação é inválido.", "InvalidToken");
        }

        if (user.EmailConfirmed)
        {
            return OperationResult.SuccessResult();
        }

        var result = await _userManager.ConfirmEmailAsync(user, token);
        return result.Succeeded
            ? OperationResult.SuccessResult()
            : OperationResult.FailureResult(IdentityErrorTranslator.Describe(result.Errors.FirstOrDefault(), RequiredPasswordLength), "InvalidToken");
    }

    public async Task<OperationResult> ResendEmailConfirmationAsync(string userId)
    {
        var user = await _userManager.FindByIdAsync(userId);
        if (user?.Email is null)
        {
            return OperationResult.FailureResult("Usuário não encontrado.", "USER_NOT_FOUND");
        }

        if (user.EmailConfirmed)
        {
            return OperationResult.FailureResult("Seu e-mail já está confirmado.", "EMAIL_ALREADY_CONFIRMED");
        }

        var link = await BuildConfirmationLinkAsync(user);
        var toEmail = user.Email;
        var fullName = FullName(user);
        _jobQueue.Enqueue("email-confirmation", (services, _) =>
            services.GetRequiredService<IEmailService>().SendEmailConfirmationAsync(toEmail, fullName, link));

        return OperationResult.SuccessResult();
    }

    private async Task<string> BuildConfirmationLinkAsync(User user)
    {
        var token = await _userManager.GenerateEmailConfirmationTokenAsync(user);
        return _links.EmailConfirmation(user.Id, TokenEncoding.Encode(token ?? string.Empty));
    }

    private async Task<AuthResponseDto> CreateSessionAsync(User user)
    {
        var refresh = await _refreshTokens.IssueAsync(user.Id);
        return await CreateAccessTokenAsync(user, refresh);
    }

    private async Task<AuthResponseDto> CreateAccessTokenAsync(User user, IssuedRefreshToken refresh)
    {
        var roles = await _userManager.GetRolesAsync(user) ?? Array.Empty<string>();
        var response = _tokenService.CreateToken(user, roles);
        response.RefreshToken = refresh.Token;
        response.RefreshTokenExpiresAt = refresh.ExpiresAt;
        response.EmailConfirmed = user.EmailConfirmed;
        return response;
    }

    /// <summary>
    /// Garante o papel Admin para os e-mails listados em <c>Admin:Emails</c>.
    /// O papel em si é criado no startup da aplicação.
    /// </summary>
    private async Task EnsureAdminRoleAsync(User user)
    {
        if (!_adminOptions.IsAdminEmail(user.Email) || await _userManager.IsInRoleAsync(user, AdminOptions.RoleName))
        {
            return;
        }

        var result = await _userManager.AddToRoleAsync(user, AdminOptions.RoleName);
        if (result is { Succeeded: false })
        {
            _logger.LogWarning(
                "Não foi possível conceder o papel {Role} ao usuário {UserId}: {Errors}",
                AdminOptions.RoleName,
                user.Id,
                string.Join(", ", result.Errors.Select(e => e.Code)));
        }
    }

    private async Task CreateDefaultCategoriesAsync(string userId)
    {
        var now = _timeProvider.GetUtcNow().UtcDateTime;

        Category Default(string name, string icon, string color, CategoryKind kind) => new()
        {
            UserId = userId,
            Name = name,
            Icon = icon,
            Color = color,
            Kind = kind,
            IsDefault = true,
            CreatedAt = now
        };

        _context.Categories.AddRange(
            Default("Alimentação", "🍔", "#FF6B6B", CategoryKind.Essential),
            Default("Transporte", "🚗", "#4ECDC4", CategoryKind.Essential),
            Default("Moradia", "🏠", "#95E1D3", CategoryKind.Essential),
            Default("Lazer", "🎮", "#F38181", CategoryKind.Discretionary),
            Default("Saúde", "💊", "#AA96DA", CategoryKind.Essential),
            Default("Educação", "📚", "#FCBAD3", CategoryKind.Essential),
            Default("Salário", "💰", "#38E54D", CategoryKind.Income),
            Default("Investimentos", "📈", "#3423A6", CategoryKind.Investment),
            Default("Outros", "📦", "#9E9E9E", CategoryKind.Other));

        await _context.SaveChangesAsync();
    }

    private static string FullName(User user) => $"{user.FirstName} {user.LastName}".Trim();

    private static AuthResult Success(AuthResponseDto data) => new() { Success = true, Data = data };

    private static AuthResult Failure(string message, string code) => new()
    {
        Success = false,
        ErrorMessage = message,
        ErrorCode = code
    };
}
