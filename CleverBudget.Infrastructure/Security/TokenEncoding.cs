using System.Buffers.Text;
using System.Text;

namespace CleverBudget.Infrastructure.Security;

/// <summary>Converte os tokens do Identity (base64 com "+/=") para um formato seguro em URLs e de volta.</summary>
public static class TokenEncoding
{
    public static string Encode(string token) => Base64Url.EncodeToString(Encoding.UTF8.GetBytes(token));

    public static string? Decode(string? encoded)
    {
        if (string.IsNullOrWhiteSpace(encoded))
        {
            return null;
        }

        try
        {
            return Encoding.UTF8.GetString(Base64Url.DecodeFromChars(encoded));
        }
        catch (FormatException)
        {
            return null;
        }
    }
}
