using CleverBudget.Core.DTOs;
using CleverBudget.Core.Entities;
using CleverBudget.Core.Interfaces;
using CleverBudget.Infrastructure.Data;
using CleverBudget.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace CleverBudget.Tests.Services;

public class ExportDeliveryServiceTests : IDisposable
{
    private const string Artifact = "relatorio.pdf";

    private readonly AppDbContext _context;
    private readonly Mock<IEmailService> _emailServiceMock = new();
    private readonly ExportDeliveryService _service;

    public ExportDeliveryServiceTests()
    {
        _context = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options);

        _service = new ExportDeliveryService(_emailServiceMock.Object, _context, NullLogger<ExportDeliveryService>.Instance);
    }

    [Fact]
    public async Task DeliverAsync_DownloadMode_ReturnsNoDelivery()
    {
        var result = await _service.DeliverAsync("any", Artifact, [1, 2, 3], new ExportRequestOptions { DeliveryMode = ExportDeliveryMode.Download });

        Assert.False(result.Delivered);
        Assert.Equal(ExportDeliveryMode.Download, result.Mode);
        Assert.Contains("Nenhuma entrega", result.Message);
        _emailServiceMock.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task DeliverAsync_EmailMode_SendsToAccountEmailFromDatabase()
    {
        var user = await SeedUserAsync("owner@example.com", confirmed: true);
        var payload = new byte[] { 1, 2, 3 };
        _emailServiceMock.Setup(e => e.SendExportEmailAsync("owner@example.com", Artifact, payload)).ReturnsAsync(true);

        var result = await _service.DeliverAsync(user.Id, Artifact, payload, new ExportRequestOptions { DeliveryMode = ExportDeliveryMode.Email });

        Assert.True(result.Delivered);
        Assert.Equal("Arquivo enviado para o e-mail da sua conta.", result.Message);
        _emailServiceMock.Verify(e => e.SendExportEmailAsync("owner@example.com", Artifact, payload), Times.Once);
    }

    [Fact]
    public async Task DeliverAsync_EmailMode_UnconfirmedEmail_DoesNotSend()
    {
        var user = await SeedUserAsync("pending@example.com", confirmed: false);

        var result = await _service.DeliverAsync(user.Id, Artifact, [1], new ExportRequestOptions { DeliveryMode = ExportDeliveryMode.Email });

        Assert.False(result.Delivered);
        Assert.Equal("Confirme seu e-mail para receber exportações por e-mail.", result.Message);
        _emailServiceMock.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task DeliverAsync_EmailMode_UnknownUser_ReturnsFailure()
    {
        var result = await _service.DeliverAsync("missing", Artifact, [1], new ExportRequestOptions { DeliveryMode = ExportDeliveryMode.Email });

        Assert.False(result.Delivered);
        Assert.Equal("A conta não possui e-mail cadastrado.", result.Message);
    }

    [Fact]
    public async Task DeliverAsync_EmailMode_WhenSendFails_ReturnsFailureMessage()
    {
        var user = await SeedUserAsync("owner@example.com", confirmed: true);
        _emailServiceMock.Setup(e => e.SendExportEmailAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<byte[]>())).ReturnsAsync(false);

        var result = await _service.DeliverAsync(user.Id, Artifact, [], new ExportRequestOptions { DeliveryMode = ExportDeliveryMode.Email });

        Assert.False(result.Delivered);
        Assert.Equal("Falha ao enviar e-mail com o arquivo.", result.Message);
    }

    private async Task<User> SeedUserAsync(string email, bool confirmed)
    {
        var user = new User { Id = Guid.NewGuid().ToString(), Email = email, UserName = email, EmailConfirmed = confirmed, CreatedAt = DateTime.UtcNow };
        _context.Users.Add(user);
        await _context.SaveChangesAsync();
        return user;
    }

    public void Dispose() => _context.Dispose();
}
