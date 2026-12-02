using System.Security.Cryptography;
using CleverBudget.Core.Entities;
using CleverBudget.Core.Interfaces;
using CleverBudget.Core.Options;
using CleverBudget.Infrastructure.Data;
using CleverBudget.Infrastructure.Security;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace CleverBudget.Api.Configuration;

public static class SecurityExtensions
{
    public static IServiceCollection AddCleverBudgetSecurity(
        this IServiceCollection services,
        IConfiguration configuration,
        IHostEnvironment environment)
    {
        services.Configure<AdminOptions>(configuration.GetSection(AdminOptions.SectionName));

        services.AddIdentityCore<User>(options =>
            {
                options.Password.RequiredLength = 8;
                options.Password.RequireDigit = true;
                options.Password.RequireUppercase = true;
                options.Password.RequireLowercase = true;
                options.Password.RequireNonAlphanumeric = false;
                options.User.RequireUniqueEmail = true;

                options.Lockout.AllowedForNewUsers = true;
                options.Lockout.MaxFailedAccessAttempts = 5;
                options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);

                options.Tokens.EmailConfirmationTokenProvider = EmailConfirmationTokenProvider<User>.ProviderName;
            })
            .AddRoles<IdentityRole>()
            .AddEntityFrameworkStores<AppDbContext>()
            .AddDefaultTokenProviders()
            .AddTokenProvider<EmailConfirmationTokenProvider<User>>(EmailConfirmationTokenProvider<User>.ProviderName);

        // Redefinição de senha: link curto. Confirmação de e-mail: 3 dias (EmailConfirmationTokenProviderOptions).
        services.Configure<DataProtectionTokenProviderOptions>(options => options.TokenLifespan = TimeSpan.FromHours(2));
        services.Configure<EmailConfirmationTokenProviderOptions>(_ => { });

        AddJwt(services, configuration, environment);

        services.AddAuthorizationBuilder()
            .AddPolicy(AdminOptions.PolicyName, policy => policy.RequireRole(AdminOptions.RoleName));

        services.AddSingleton<IJwtTokenService, JwtTokenService>();
        services.AddScoped<IRefreshTokenService, RefreshTokenService>();
        services.AddHttpContextAccessor();
        services.AddScoped<IAccountLinkBuilder, AccountLinkBuilder>();

        AddCors(services, configuration);
        AddForwardedHeaders(services, configuration);

        return services;
    }

    private static void AddJwt(IServiceCollection services, IConfiguration configuration, IHostEnvironment environment)
    {
        services.AddOptions<JwtOptions>()
            .Bind(configuration.GetSection(JwtOptions.SectionName))
            .PostConfigure(options =>
            {
                // Em desenvolvimento/testes, uma chave aleatória por processo evita depender de segredo local.
                // Tokens deixam de valer a cada reinício — comportamento aceitável fora de produção.
                if (string.IsNullOrWhiteSpace(options.SecretKey) && !environment.IsProduction())
                {
                    options.SecretKey = Convert.ToBase64String(RandomNumberGenerator.GetBytes(48));
                }
            })
            .Validate(
                options => options.SecretKey.Length >= JwtOptions.MinimumSecretKeyLength,
                $"JwtSettings__SecretKey é obrigatória e precisa ter pelo menos {JwtOptions.MinimumSecretKeyLength} caracteres.")
            .Validate(options => options.ExpirationMinutes > 0, "JwtSettings__ExpirationMinutes deve ser maior que zero.")
            .ValidateOnStart();

        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer();

        // Configura o JwtBearer a partir do mesmo JwtOptions validado usado para emitir os tokens.
        services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
            .Configure<IOptions<JwtOptions>>((bearer, jwtOptions) =>
            {
                var jwt = jwtOptions.Value;
                bearer.MapInboundClaims = true;
                bearer.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuer = true,
                    ValidateAudience = true,
                    ValidateLifetime = true,
                    ValidateIssuerSigningKey = true,
                    ValidIssuer = jwt.Issuer,
                    ValidAudience = jwt.Audience,
                    IssuerSigningKey = JwtTokenService.CreateSigningKey(jwt.SecretKey),
                    ClockSkew = TimeSpan.FromMinutes(1)
                };
            });
    }

    private static void AddCors(IServiceCollection services, IConfiguration configuration)
    {
        var settings = configuration.GetSection(CorsSettings.SectionName).Get<CorsSettings>() ?? new CorsSettings();
        var origins = settings.GetOrigins();

        services.AddCors(options =>
        {
            options.AddPolicy(CorsSettings.PolicyName, policy =>
            {
                if (origins.Length > 0)
                {
                    policy.WithOrigins(origins);
                }
                else
                {
                    policy.AllowAnyOrigin();
                }

                policy.AllowAnyMethod()
                    .AllowAnyHeader()
                    .WithExposedHeaders("ETag", "Content-Disposition", "Retry-After");
            });
        });
    }

    private static void AddForwardedHeaders(IServiceCollection services, IConfiguration configuration)
    {
        // Render/Railway/Fly ficam atrás de um proxy reverso: sem isto, o IP visto é o do proxy
        // e todos os clientes dividiriam o mesmo limite de requisições.
        services.Configure<ForwardedHeadersOptions>(options =>
        {
            options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
            options.ForwardLimit = configuration.GetValue("ForwardedHeaders:ForwardLimit", 1);
            options.KnownNetworks.Clear();
            options.KnownProxies.Clear();
        });
    }
}
