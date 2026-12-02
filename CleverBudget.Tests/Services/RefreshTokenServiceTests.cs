using CleverBudget.Core.Entities;
using CleverBudget.Core.Options;
using CleverBudget.Infrastructure.Data;
using CleverBudget.Infrastructure.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;

namespace CleverBudget.Tests.Services;

public class RefreshTokenServiceTests : IDisposable
{
    private readonly AppDbContext _context;
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 11, 1, 12, 0, 0, TimeSpan.Zero));
    private readonly RefreshTokenService _service;
    private const string UserId = "user-1";

    public RefreshTokenServiceTests()
    {
        _context = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        _context.Users.Add(new User { Id = UserId, Email = "u@example.com", UserName = "u@example.com", CreatedAt = _time.GetUtcNow().UtcDateTime });
        _context.SaveChanges();

        _service = new RefreshTokenService(
            _context,
            Options.Create(new JwtOptions { RefreshTokenDays = 30 }),
            _time,
            NullLogger<RefreshTokenService>.Instance);
    }

    [Fact]
    public async Task IssueAsync_StoresOnlyTheHash()
    {
        var issued = await _service.IssueAsync(UserId);

        var stored = await _context.RefreshTokens.SingleAsync();
        Assert.NotEqual(issued.Token, stored.TokenHash);
        Assert.Equal(RefreshTokenService.Hash(issued.Token), stored.TokenHash);
        Assert.Equal(_time.GetUtcNow().UtcDateTime.AddDays(30), issued.ExpiresAt);
    }

    [Fact]
    public async Task RotateAsync_ExpiredToken_IsInvalid()
    {
        var issued = await _service.IssueAsync(UserId);
        _time.Advance(TimeSpan.FromDays(31));

        var result = await _service.RotateAsync(issued.Token);

        Assert.Equal(RefreshRotationStatus.Invalid, result.Status);
    }

    [Fact]
    public async Task RotateAsync_ValidToken_KeepsSameSessionFamily()
    {
        var issued = await _service.IssueAsync(UserId);

        var result = await _service.RotateAsync(issued.Token);

        Assert.Equal(RefreshRotationStatus.Rotated, result.Status);
        var families = await _context.RefreshTokens.Select(t => t.FamilyId).Distinct().CountAsync();
        Assert.Equal(1, families);
    }

    [Fact]
    public async Task RotateAsync_ReuseAfterGracePeriod_RevokesWholeFamily()
    {
        var original = await _service.IssueAsync(UserId);
        var rotated = await _service.RotateAsync(original.Token);

        _time.Advance(RefreshTokenService.ConcurrentRefreshGracePeriod + TimeSpan.FromSeconds(1));
        var reuse = await _service.RotateAsync(original.Token);
        var legit = await _service.RotateAsync(rotated.Token!.Token);

        Assert.Equal(RefreshRotationStatus.Reused, reuse.Status);
        Assert.Equal(RefreshRotationStatus.Invalid, legit.Status);
    }

    [Fact]
    public async Task RotateAsync_ReuseWithinGracePeriod_IsRejectedWithoutRevoking()
    {
        var original = await _service.IssueAsync(UserId);
        var rotated = await _service.RotateAsync(original.Token);

        _time.Advance(TimeSpan.FromSeconds(5));
        var duplicate = await _service.RotateAsync(original.Token);
        var legit = await _service.RotateAsync(rotated.Token!.Token);

        Assert.Equal(RefreshRotationStatus.Invalid, duplicate.Status);
        Assert.Equal(RefreshRotationStatus.Rotated, legit.Status);
    }

    [Fact]
    public async Task RevokeAllAsync_EndsEverySession()
    {
        var phone = await _service.IssueAsync(UserId);
        var laptop = await _service.IssueAsync(UserId);

        await _service.RevokeAllAsync(UserId);

        Assert.Equal(RefreshRotationStatus.Invalid, (await _service.RotateAsync(phone.Token)).Status);
        Assert.Equal(RefreshRotationStatus.Invalid, (await _service.RotateAsync(laptop.Token)).Status);
    }

    [Fact]
    public async Task IssueAsync_RemovesTokensExpiredForMoreThanAWeek()
    {
        await _service.IssueAsync(UserId);
        _time.Advance(TimeSpan.FromDays(40));

        await _service.IssueAsync(UserId);

        Assert.Equal(1, await _context.RefreshTokens.CountAsync());
    }

    [Fact]
    public async Task RotateAsync_UnknownToken_IsInvalid()
    {
        Assert.Equal(RefreshRotationStatus.Invalid, (await _service.RotateAsync("nao-existe")).Status);
        Assert.Equal(RefreshRotationStatus.Invalid, (await _service.RotateAsync("")).Status);
    }

    public void Dispose() => _context.Dispose();
}
