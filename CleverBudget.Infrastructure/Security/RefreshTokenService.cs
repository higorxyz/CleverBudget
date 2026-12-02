using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using CleverBudget.Core.Entities;
using CleverBudget.Core.Options;
using CleverBudget.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CleverBudget.Infrastructure.Security;

public interface IRefreshTokenService
{
    /// <summary>Cria um token novo. Sem <paramref name="familyId"/>, inicia uma nova sessão.</summary>
    Task<IssuedRefreshToken> IssueAsync(string userId, Guid? familyId = null);

    /// <summary>Troca um token válido por um novo (rotação). Reuso de token já trocado revoga a sessão inteira.</summary>
    Task<RefreshRotationResult> RotateAsync(string rawToken);

    /// <summary>Revoga a sessão do token informado (logout). Não falha se o token for desconhecido.</summary>
    Task RevokeAsync(string rawToken);

    /// <summary>Revoga todas as sessões do usuário (troca/redefinição de senha).</summary>
    Task RevokeAllAsync(string userId);
}

public sealed record IssuedRefreshToken(string Token, DateTime ExpiresAt);

public sealed record RefreshRotationResult(RefreshRotationStatus Status, string? UserId = null, IssuedRefreshToken? Token = null);

public enum RefreshRotationStatus
{
    Rotated,
    Invalid,
    Reused
}

public sealed class RefreshTokenService : IRefreshTokenService
{
    /// <summary>
    /// Janela em que um token recém-trocado é apenas recusado, sem revogar a sessão: cobre o app
    /// disparando duas renovações quase ao mesmo tempo com o mesmo token.
    /// </summary>
    public static readonly TimeSpan ConcurrentRefreshGracePeriod = TimeSpan.FromSeconds(30);

    private readonly AppDbContext _context;
    private readonly JwtOptions _options;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<RefreshTokenService> _logger;

    public RefreshTokenService(
        AppDbContext context,
        IOptions<JwtOptions> options,
        TimeProvider timeProvider,
        ILogger<RefreshTokenService> logger)
    {
        _context = context;
        _options = options.Value;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    private DateTime Now => _timeProvider.GetUtcNow().UtcDateTime;

    public async Task<IssuedRefreshToken> IssueAsync(string userId, Guid? familyId = null)
    {
        var (entity, raw) = CreateToken(userId, familyId ?? Guid.NewGuid());
        _context.RefreshTokens.Add(entity);
        await RemoveStaleTokensAsync(userId);
        await _context.SaveChangesAsync();

        return new IssuedRefreshToken(raw, entity.ExpiresAt);
    }

    public async Task<RefreshRotationResult> RotateAsync(string rawToken)
    {
        if (string.IsNullOrWhiteSpace(rawToken))
        {
            return new RefreshRotationResult(RefreshRotationStatus.Invalid);
        }

        var hash = Hash(rawToken);
        var current = await _context.RefreshTokens.FirstOrDefaultAsync(t => t.TokenHash == hash);
        if (current is null)
        {
            return new RefreshRotationResult(RefreshRotationStatus.Invalid);
        }

        if (current.ReplacedByTokenId.HasValue && current.RevokedAt >= Now - ConcurrentRefreshGracePeriod)
        {
            return new RefreshRotationResult(RefreshRotationStatus.Invalid);
        }

        if (current.ReplacedByTokenId.HasValue)
        {
            // Token já trocado sendo apresentado de novo: alguém copiou a sessão.
            await RevokeFamilyAsync(current.FamilyId);
            _logger.LogWarning(
                "Reuso de refresh token detectado; sessão {FamilyId} do usuário {UserId} revogada.",
                current.FamilyId,
                current.UserId);
            return new RefreshRotationResult(RefreshRotationStatus.Reused);
        }

        if (!current.IsActive(Now))
        {
            return new RefreshRotationResult(RefreshRotationStatus.Invalid);
        }

        var (replacement, raw) = CreateToken(current.UserId, current.FamilyId);
        current.RevokedAt = Now;
        current.ReplacedByTokenId = replacement.Id;
        _context.RefreshTokens.Add(replacement);
        await _context.SaveChangesAsync();

        return new RefreshRotationResult(
            RefreshRotationStatus.Rotated,
            current.UserId,
            new IssuedRefreshToken(raw, replacement.ExpiresAt));
    }

    public async Task RevokeAsync(string rawToken)
    {
        if (string.IsNullOrWhiteSpace(rawToken))
        {
            return;
        }

        var hash = Hash(rawToken);
        var token = await _context.RefreshTokens.FirstOrDefaultAsync(t => t.TokenHash == hash);
        if (token is not null)
        {
            await RevokeFamilyAsync(token.FamilyId);
        }
    }

    public async Task RevokeAllAsync(string userId)
    {
        var active = await _context.RefreshTokens
            .Where(t => t.UserId == userId && t.RevokedAt == null)
            .ToListAsync();

        foreach (var token in active)
        {
            token.RevokedAt = Now;
        }

        await _context.SaveChangesAsync();
    }

    private async Task RevokeFamilyAsync(Guid familyId)
    {
        var tokens = await _context.RefreshTokens
            .Where(t => t.FamilyId == familyId && t.RevokedAt == null)
            .ToListAsync();

        foreach (var token in tokens)
        {
            token.RevokedAt = Now;
        }

        await _context.SaveChangesAsync();
    }

    /// <summary>Limpeza incremental: a cada login, apaga os tokens do usuário expirados há mais de uma semana.</summary>
    private async Task RemoveStaleTokensAsync(string userId)
    {
        var threshold = Now.AddDays(-7);
        var stale = await _context.RefreshTokens
            .Where(t => t.UserId == userId && t.ExpiresAt < threshold)
            .ToListAsync();

        _context.RefreshTokens.RemoveRange(stale);
    }

    private (RefreshToken Entity, string Raw) CreateToken(string userId, Guid familyId)
    {
        var raw = Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(32));
        var entity = new RefreshToken
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            TokenHash = Hash(raw),
            FamilyId = familyId,
            CreatedAt = Now,
            ExpiresAt = Now.AddDays(_options.RefreshTokenDays)
        };

        return (entity, raw);
    }

    internal static string Hash(string raw) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(raw)));
}
