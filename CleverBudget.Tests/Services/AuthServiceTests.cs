using CleverBudget.Tests.TestDoubles;
using CleverBudget.Core.DTOs;
using CleverBudget.Core.Entities;
using CleverBudget.Core.Interfaces;
using CleverBudget.Infrastructure.Data;
using CleverBudget.Infrastructure.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using CleverBudget.Core.Options;
using CleverBudget.Infrastructure.Security;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Logging;
using Moq;
using Xunit;

namespace CleverBudget.Tests.Services;

public class AuthServiceTests : IDisposable
{
    private readonly AppDbContext _context;
    private readonly Mock<UserManager<User>> _userManagerMock;
    private static readonly JwtOptions JwtOptions = new()
    {
        SecretKey = "TestSecretKeyMinimum32CharactersLong!!",
        Issuer = "TestIssuer",
        Audience = "TestAudience",
        ExpirationMinutes = 60
    };

    private readonly Mock<IEmailService> _emailServiceMock;
    private readonly InlineJobQueue _jobQueue;
    private readonly Mock<IRefreshTokenService> _refreshTokensMock;
    private readonly Mock<IAccountLinkBuilder> _linksMock;
    private readonly Mock<ILogger<AuthService>> _loggerMock;
    private readonly AuthService _authService;

    public AuthServiceTests()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(databaseName: Guid.NewGuid().ToString())
            .Options;
        _context = new AppDbContext(options);

        var userStoreMock = new Mock<IUserStore<User>>();
        _userManagerMock = new Mock<UserManager<User>>(
            userStoreMock.Object, 
            null!, // IOptions<IdentityOptions>
            null!, // IPasswordHasher<User>
            null!, // IEnumerable<IUserValidator<User>>
            null!, // IEnumerable<IPasswordValidator<User>>
            null!, // ILookupNormalizer
            null!, // IdentityErrorDescriber
            null!, // IServiceProvider
            null!  // ILogger<UserManager<User>>
        );

        _emailServiceMock = new Mock<IEmailService>();
        _emailServiceMock
            .Setup(x => x.SendWelcomeEmailAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string?>()))
            .ReturnsAsync(true);

        _jobQueue = new InlineJobQueue(new ServiceCollection()
            .AddSingleton(_emailServiceMock.Object)
            .BuildServiceProvider());

        _refreshTokensMock = new Mock<IRefreshTokenService>();
        _refreshTokensMock
            .Setup(r => r.IssueAsync(It.IsAny<string>(), It.IsAny<Guid?>()))
            .ReturnsAsync(new IssuedRefreshToken("refresh-token", DateTime.UtcNow.AddDays(30)));

        _linksMock = new Mock<IAccountLinkBuilder>();
        _linksMock
            .Setup(l => l.EmailConfirmation(It.IsAny<string>(), It.IsAny<string>()))
            .Returns<string, string>((id, token) => $"https://app.test/confirm-email?userId={id}&token={token}");
        _linksMock
            .Setup(l => l.PasswordReset(It.IsAny<string>(), It.IsAny<string>()))
            .Returns<string, string>((email, token) => $"https://app.test/reset-password?email={email}&token={token}");

        _loggerMock = new Mock<ILogger<AuthService>>();
        _authService = CreateService(new AdminOptions());
    }

    private AuthService CreateService(AdminOptions adminOptions) =>
        new(
            _userManagerMock.Object,
            new JwtTokenService(Options.Create(JwtOptions), TimeProvider.System),
            _refreshTokensMock.Object,
            _linksMock.Object,
            new FakeExchangeRateService(),
            _context,
            _jobQueue,
            Options.Create(adminOptions),
            TimeProvider.System,
            _loggerMock.Object);

    [Fact]
    public async Task RegisterAsync_ValidData_ReturnsAuthResponse()
    {
        var registerDto = new RegisterDto
        {
            FirstName = "João",
            LastName = "Silva",
            Email = "joao@example.com",
            Password = "Senha123",
            ConfirmPassword = "Senha123"
        };

        _userManagerMock
            .Setup(x => x.FindByEmailAsync(registerDto.Email))
            .ReturnsAsync((User?)null);

        _userManagerMock
            .Setup(x => x.CreateAsync(It.IsAny<User>(), registerDto.Password))
            .ReturnsAsync(IdentityResult.Success);

        var result = await _authService.RegisterAsync(registerDto);

        Assert.NotNull(result);
        Assert.True(result.Success);
        Assert.NotNull(result.Data);
        Assert.Equal(registerDto.Email, result.Data.Email);
        Assert.Equal(registerDto.FirstName, result.Data.FirstName);
        Assert.Equal(registerDto.LastName, result.Data.LastName);
        Assert.NotEmpty(result.Data.Token);
        Assert.True(result.Data.ExpiresAt > DateTime.UtcNow);

        // Verify default categories were created
        var categories = await _context.Categories.ToListAsync();
        Assert.Equal(9, categories.Count);
        Assert.Contains(categories, c => c.Name == "Alimentação");
        Assert.Contains(categories, c => c.Name == "Transporte");
        Assert.Contains(categories, c => c.Name == "Salário");
    }

    [Fact]
    public async Task RegisterAsync_PasswordMismatch_ReturnsNull()
    {
        var registerDto = new RegisterDto
        {
            FirstName = "Maria",
            LastName = "Santos",
            Email = "maria@example.com",
            Password = "Senha123",
            ConfirmPassword = "SenhaDiferente123"
        };

        var result = await _authService.RegisterAsync(registerDto);

        Assert.NotNull(result);
        Assert.False(result.Success);
        Assert.Null(result.Data);
        Assert.NotNull(result.ErrorMessage);
        Assert.Equal("PASSWORD_MISMATCH", result.ErrorCode);
        _userManagerMock.Verify(x => x.CreateAsync(It.IsAny<User>(), It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task RegisterAsync_EmailAlreadyExists_ReturnsNull()
    {
        var registerDto = new RegisterDto
        {
            FirstName = "Pedro",
            LastName = "Oliveira",
            Email = "pedro@example.com",
            Password = "Senha123",
            ConfirmPassword = "Senha123"
        };

        var existingUser = new User { Email = registerDto.Email };
        _userManagerMock
            .Setup(x => x.FindByEmailAsync(registerDto.Email))
            .ReturnsAsync(existingUser);

        var result = await _authService.RegisterAsync(registerDto);

        Assert.NotNull(result);
        Assert.False(result.Success);
        Assert.Null(result.Data);
        Assert.NotNull(result.ErrorMessage);
        Assert.Equal("EMAIL_ALREADY_EXISTS", result.ErrorCode);
        _userManagerMock.Verify(x => x.CreateAsync(It.IsAny<User>(), It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task RegisterAsync_CreateUserFails_ReturnsNull()
    {
        var registerDto = new RegisterDto
        {
            FirstName = "Ana",
            LastName = "Costa",
            Email = "ana@example.com",
            Password = "Senha123",
            ConfirmPassword = "Senha123"
        };

        _userManagerMock
            .Setup(x => x.FindByEmailAsync(registerDto.Email))
            .ReturnsAsync((User?)null);

        _userManagerMock
            .Setup(x => x.CreateAsync(It.IsAny<User>(), registerDto.Password))
            .ReturnsAsync(IdentityResult.Failed(new IdentityError { Description = "Password too weak" }));

        var result = await _authService.RegisterAsync(registerDto);

        Assert.NotNull(result);
        Assert.False(result.Success);
        Assert.Null(result.Data);
        Assert.NotNull(result.ErrorMessage);
    }

    [Fact]
    public async Task LoginAsync_ValidCredentials_ReturnsAuthResponse()
    {
        var loginDto = new LoginDto
        {
            Email = "usuario@example.com",
            Password = "Senha123"
        };

        var user = new User
        {
            Id = Guid.NewGuid().ToString(),
            Email = loginDto.Email,
            UserName = loginDto.Email,
            FirstName = "Usuário",
            LastName = "Teste"
        };

        _userManagerMock
            .Setup(x => x.FindByEmailAsync(loginDto.Email))
            .ReturnsAsync(user);

        _userManagerMock
            .Setup(x => x.CheckPasswordAsync(user, loginDto.Password))
            .ReturnsAsync(true);

        var result = await _authService.LoginAsync(loginDto);

        Assert.NotNull(result);
        Assert.True(result.Success);
        Assert.NotNull(result.Data);
        Assert.Equal(loginDto.Email, result.Data.Email);
        Assert.NotEmpty(result.Data.Token);
    }

    [Fact]
    public async Task LoginAsync_UserNotFound_ReturnsNull()
    {
        var loginDto = new LoginDto
        {
            Email = "naoexiste@example.com",
            Password = "Senha123"
        };

        _userManagerMock
            .Setup(x => x.FindByEmailAsync(loginDto.Email))
            .ReturnsAsync((User?)null);

        var result = await _authService.LoginAsync(loginDto);

        Assert.NotNull(result);
        Assert.False(result.Success);
        Assert.Null(result.Data);
        Assert.NotNull(result.ErrorMessage);
        Assert.Equal("INVALID_CREDENTIALS", result.ErrorCode);
        _userManagerMock.Verify(x => x.CheckPasswordAsync(It.IsAny<User>(), It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task LoginAsync_InvalidPassword_ReturnsNull()
    {
        var loginDto = new LoginDto
        {
            Email = "usuario@example.com",
            Password = "SenhaErrada"
        };

        var user = new User
        {
            Id = Guid.NewGuid().ToString(),
            Email = loginDto.Email,
            UserName = loginDto.Email,
            FirstName = "Usuário",
            LastName = "Teste"
        };

        _userManagerMock
            .Setup(x => x.FindByEmailAsync(loginDto.Email))
            .ReturnsAsync(user);

        _userManagerMock
            .Setup(x => x.CheckPasswordAsync(user, loginDto.Password))
            .ReturnsAsync(false);

        var result = await _authService.LoginAsync(loginDto);

        Assert.NotNull(result);
        Assert.False(result.Success);
        Assert.Null(result.Data);
        Assert.NotNull(result.ErrorMessage);
        Assert.Equal("INVALID_CREDENTIALS", result.ErrorCode);
    }

    [Fact]
    public async Task RegisterAsync_SendsWelcomeEmail()
    {
        var registerDto = new RegisterDto
        {
            FirstName = "Carlos",
            LastName = "Ferreira",
            Email = "carlos@example.com",
            Password = "Senha123",
            ConfirmPassword = "Senha123"
        };

        _userManagerMock
            .Setup(x => x.FindByEmailAsync(registerDto.Email))
            .ReturnsAsync((User?)null);

        _userManagerMock
            .Setup(x => x.CreateAsync(It.IsAny<User>(), registerDto.Password))
            .ReturnsAsync(IdentityResult.Success);

        var result = await _authService.RegisterAsync(registerDto);

        Assert.NotNull(result);
        Assert.Equal(["welcome-email"], _jobQueue.ExecutedJobs);
        _emailServiceMock.Verify(
            x => x.SendWelcomeEmailAsync(
                registerDto.Email,
                It.Is<string>(name => name.Contains(registerDto.FirstName)),
                It.Is<string?>(link => link != null && link.Contains("confirm-email"))
            ),
            Times.Once
        );
    }

    [Fact]
    public async Task LoginAsync_LockedOutUser_ReturnsAccountLocked()
    {
        var user = new User { Id = "u1", Email = "locked@example.com", UserName = "locked@example.com" };
        _userManagerMock.Setup(x => x.FindByEmailAsync(user.Email)).ReturnsAsync(user);
        _userManagerMock.Setup(x => x.IsLockedOutAsync(user)).ReturnsAsync(true);

        var result = await _authService.LoginAsync(new LoginDto { Email = user.Email, Password = "Senha123" });

        Assert.False(result.Success);
        Assert.Equal("ACCOUNT_LOCKED", result.ErrorCode);
        _userManagerMock.Verify(x => x.CheckPasswordAsync(It.IsAny<User>(), It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task LoginAsync_InvalidPassword_RegistersFailedAttempt()
    {
        var user = new User { Id = "u2", Email = "user@example.com", UserName = "user@example.com" };
        _userManagerMock.Setup(x => x.FindByEmailAsync(user.Email)).ReturnsAsync(user);
        _userManagerMock.Setup(x => x.CheckPasswordAsync(user, "errada")).ReturnsAsync(false);

        await _authService.LoginAsync(new LoginDto { Email = user.Email, Password = "errada" });

        _userManagerMock.Verify(x => x.AccessFailedAsync(user), Times.Once);
    }

    [Fact]
    public async Task LoginAsync_ConfiguredAdminEmail_GrantsAdminRoleAndIncludesItInToken()
    {
        var user = new User { Id = "admin-1", Email = "admin@example.com", UserName = "admin@example.com", FirstName = "Ana" };
        _userManagerMock.Setup(x => x.FindByEmailAsync(user.Email)).ReturnsAsync(user);
        _userManagerMock.Setup(x => x.CheckPasswordAsync(user, "Senha123")).ReturnsAsync(true);
        _userManagerMock.Setup(x => x.IsInRoleAsync(user, AdminOptions.RoleName)).ReturnsAsync(false);
        _userManagerMock.Setup(x => x.AddToRoleAsync(user, AdminOptions.RoleName)).ReturnsAsync(IdentityResult.Success);
        _userManagerMock.Setup(x => x.GetRolesAsync(user)).ReturnsAsync([AdminOptions.RoleName]);

        var service = CreateService(new AdminOptions { Emails = "outro@example.com, ADMIN@example.com" });
        var result = await service.LoginAsync(new LoginDto { Email = user.Email, Password = "Senha123" });

        Assert.True(result.Success);
        _userManagerMock.Verify(x => x.AddToRoleAsync(user, AdminOptions.RoleName), Times.Once);

        var token = new JwtSecurityTokenHandler().ReadJwtToken(result.Data!.Token);
        Assert.Contains(token.Claims, c => c.Type == ClaimTypes.Role && c.Value == AdminOptions.RoleName);
    }

    [Fact]
    public async Task LoginAsync_RegularUser_DoesNotGrantAdminRole()
    {
        var user = new User { Id = "u3", Email = "user3@example.com", UserName = "user3@example.com" };
        _userManagerMock.Setup(x => x.FindByEmailAsync(user.Email)).ReturnsAsync(user);
        _userManagerMock.Setup(x => x.CheckPasswordAsync(user, "Senha123")).ReturnsAsync(true);

        var service = CreateService(new AdminOptions { Emails = "admin@example.com" });
        await service.LoginAsync(new LoginDto { Email = user.Email, Password = "Senha123" });

        _userManagerMock.Verify(x => x.AddToRoleAsync(It.IsAny<User>(), It.IsAny<string>()), Times.Never);
    }

    /// <summary>Executa as tarefas na hora, para que os testes possam verificar o efeito.</summary>
    private sealed class InlineJobQueue : IBackgroundJobQueue
    {
        private readonly IServiceProvider _services;

        public InlineJobQueue(IServiceProvider services) => _services = services;

        public List<string> ExecutedJobs { get; } = new();

        public void Enqueue(string description, Func<IServiceProvider, CancellationToken, Task> job)
        {
            job(_services, CancellationToken.None).GetAwaiter().GetResult();
            ExecutedJobs.Add(description);
        }
    }

    public void Dispose()
    {
        _context.Database.EnsureDeleted();
        _context.Dispose();
    }
}
