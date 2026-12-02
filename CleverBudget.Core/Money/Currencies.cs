using System.Globalization;
using System.Text.RegularExpressions;

namespace CleverBudget.Core.Money;

/// <summary>Utilitários para códigos de moeda ISO 4217.</summary>
public static partial class Currencies
{
    public const string Default = "BRL";

    /// <summary>
    /// Moedas aceitas quando a lista do provedor de cotações não está disponível (ex.: API fora do ar).
    /// </summary>
    public static readonly IReadOnlySet<string> Fallback = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "BRL", "USD", "EUR", "GBP", "JPY", "CHF", "CAD", "AUD", "NZD", "CNY", "HKD", "SGD",
        "SEK", "NOK", "DKK", "PLN", "CZK", "HUF", "MXN", "ZAR", "INR", "KRW", "TRY", "ILS"
    };

    private static readonly Lazy<Dictionary<string, string>> Symbols = new(BuildSymbols);

    public static string Normalize(string? code) =>
        string.IsNullOrWhiteSpace(code) ? Default : code.Trim().ToUpperInvariant();

    public static bool IsWellFormed(string? code) => code is not null && IsoCode().IsMatch(code.Trim());

    /// <summary>Símbolo da moeda (ex.: BRL → R$, USD → US$ em pt-BR quando disponível, senão o próprio código).</summary>
    public static string SymbolFor(string? code)
    {
        var normalized = Normalize(code);
        return Symbols.Value.TryGetValue(normalized, out var symbol) ? symbol : normalized;
    }

    private static Dictionary<string, string> BuildSymbols()
    {
        var symbols = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["BRL"] = "R$" };

        foreach (var culture in CultureInfo.GetCultures(CultureTypes.SpecificCultures))
        {
            try
            {
                var region = new RegionInfo(culture.Name);
                symbols.TryAdd(region.ISOCurrencySymbol, culture.NumberFormat.CurrencySymbol);
            }
            catch (ArgumentException)
            {
                // Culturas sem região associada: ignoradas.
            }
        }

        // Evita símbolos ambíguos para as moedas mais comuns entre usuários brasileiros.
        symbols["USD"] = "US$";
        symbols["CAD"] = "C$";
        symbols["AUD"] = "A$";
        return symbols;
    }

    [GeneratedRegex("^[A-Za-z]{3}$")]
    private static partial Regex IsoCode();
}
