using CleverBudget.Core.DTOs;
using CleverBudget.Core.Interfaces;
using CleverBudget.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace CleverBudget.Infrastructure.Services;

public class ExportDeliveryService : IExportDeliveryService
{
    private readonly IEmailService _emailService;
    private readonly AppDbContext _context;
    private readonly ILogger<ExportDeliveryService> _logger;

    public ExportDeliveryService(IEmailService emailService, AppDbContext context, ILogger<ExportDeliveryService> logger)
    {
        _emailService = emailService;
        _context = context;
        _logger = logger;
    }

    public async Task<ExportDeliveryResultDto> DeliverAsync(string userId, string artifactName, byte[] payload, ExportRequestOptions options)
    {
        switch (options.DeliveryMode)
        {
            case ExportDeliveryMode.Download:
                return new ExportDeliveryResultDto
                {
                    Delivered = false,
                    Mode = ExportDeliveryMode.Download,
                    Message = "Nenhuma entrega necessária; download direto será realizado."
                };

            case ExportDeliveryMode.Email:
                // O destinatário vem sempre do cadastro do próprio usuário, nunca do cliente.
                var account = await _context.Users
                    .Where(u => u.Id == userId)
                    .Select(u => new { u.Email, u.EmailConfirmed })
                    .FirstOrDefaultAsync();

                if (string.IsNullOrWhiteSpace(account?.Email))
                {
                    return new ExportDeliveryResultDto
                    {
                        Delivered = false,
                        Mode = ExportDeliveryMode.Email,
                        Message = "A conta não possui e-mail cadastrado."
                    };
                }

                if (!account.EmailConfirmed)
                {
                    return new ExportDeliveryResultDto
                    {
                        Delivered = false,
                        Mode = ExportDeliveryMode.Email,
                        Message = "Confirme seu e-mail para receber exportações por e-mail."
                    };
                }

                var sent = await _emailService.SendExportEmailAsync(account.Email, artifactName, payload);
                if (!sent)
                {
                    _logger.LogWarning("Falha ao enviar exportação {Artifact} por e-mail para o usuário {UserId}", artifactName, userId);
                }

                return new ExportDeliveryResultDto
                {
                    Delivered = sent,
                    Mode = ExportDeliveryMode.Email,
                    Message = sent ? "Arquivo enviado para o e-mail da sua conta." : "Falha ao enviar e-mail com o arquivo."
                };

            default:
                return new ExportDeliveryResultDto
                {
                    Delivered = false,
                    Mode = options.DeliveryMode,
                    Message = "Modo de entrega não suportado."
                };
        }
    }
}
