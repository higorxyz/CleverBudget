using CloudinaryDotNet;
using CloudinaryDotNet.Actions;
using CleverBudget.Core.Interfaces;
using CleverBudget.Core.Options;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CleverBudget.Infrastructure.Services;

public class CloudinaryImageUploadService : IImageUploadService
{
    private readonly CloudinaryOptions _options;
    private readonly ILogger<CloudinaryImageUploadService> _logger;
    private readonly Lazy<Cloudinary?> _cloudinary;

    public CloudinaryImageUploadService(IOptions<CloudinaryOptions> options, ILogger<CloudinaryImageUploadService> logger)
    {
        _options = options.Value;
        _logger = logger;

        // Criação adiada: sem credenciais, o construtor do SDK lançaria exceção e derrubaria
        // qualquer endpoint que dependa deste serviço (ex.: todo o ProfileController).
        _cloudinary = new Lazy<Cloudinary?>(() =>
        {
            if (!_options.IsConfigured)
            {
                return null;
            }

            var client = new Cloudinary(new Account(_options.CloudName, _options.ApiKey, _options.ApiSecret));
            client.Api.Secure = true;
            return client;
        });
    }

    public async Task<ImageUploadResponse> UploadImageAsync(Stream imageStream, string fileName, string folder = "profile-photos")
    {
        var cloudinary = _cloudinary.Value;
        if (cloudinary is null)
        {
            _logger.LogWarning("Cloudinary não configurado; upload de imagem indisponível.");
            return new ImageUploadResponse
            {
                Success = false,
                ErrorMessage = "Upload de imagens indisponível no momento."
            };
        }

        try
        {
            var uploadParams = new ImageUploadParams
            {
                File = new FileDescription(fileName, imageStream),
                Folder = folder,
                Transformation = new Transformation()
                    .Width(500)
                    .Height(500)
                    .Crop("fill")
                    .Gravity("face"),
                Overwrite = true,
                UniqueFilename = true,
                Format = "jpg"
            };

            // Moderação é um add-on com cota própria no Cloudinary; só é usada quando configurada.
            if (!string.IsNullOrWhiteSpace(_options.Moderation))
            {
                uploadParams.Moderation = _options.Moderation;
            }

            var uploadResult = await cloudinary.UploadAsync(uploadParams);

            if (uploadResult.Error != null)
            {
                _logger.LogError("Cloudinary upload error: {Error}", uploadResult.Error.Message);
                return new ImageUploadResponse 
                { 
                    Success = false, 
                    ErrorMessage = "Erro ao processar upload da imagem" 
                };
            }

            // 🔍 Verificar resultado da moderação
            if (uploadResult.Moderation != null && uploadResult.Moderation.Count > 0)
            {
                var moderationResult = uploadResult.Moderation[0];
                
                // Status pode ser: Approved, Rejected, Pending
                if (moderationResult.Status == ModerationStatus.Rejected)
                {
                    _logger.LogWarning("⚠️ Image rejected by moderation: {Reason}", moderationResult.Kind);
                    
                    // Deletar imagem rejeitada automaticamente
                    await DeleteImageAsync(uploadResult.PublicId);
                    
                    return new ImageUploadResponse 
                    { 
                        Success = false, 
                        ErrorMessage = "Imagem rejeitada: conteúdo impróprio detectado. Por favor, escolha outra imagem." 
                    };
                }

                _logger.LogInformation("✅ Image passed moderation: {Status}", moderationResult.Status);
            }

            _logger.LogInformation("✅ Image uploaded successfully: {Url}", uploadResult.SecureUrl);
            return new ImageUploadResponse 
            { 
                Success = true, 
                ImageUrl = uploadResult.SecureUrl.ToString() 
            };
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "❌ Error uploading image to Cloudinary");
            return new ImageUploadResponse 
            { 
                Success = false, 
                ErrorMessage = "Falha ao fazer upload da imagem" 
            };
        }
    }

    public async Task<bool> DeleteImageAsync(string publicId)
    {
        var cloudinary = _cloudinary.Value;
        if (cloudinary is null)
        {
            return false;
        }

        try
        {
            var deletionParams = new DeletionParams(publicId);
            var result = await cloudinary.DestroyAsync(deletionParams);

            if (result.Result == "ok")
            {
                _logger.LogInformation("✅ Image deleted successfully: {PublicId}", publicId);
                return true;
            }

            _logger.LogWarning("⚠️ Failed to delete image: {PublicId}", publicId);
            return false;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "❌ Error deleting image from Cloudinary");
            return false;
        }
    }
}
