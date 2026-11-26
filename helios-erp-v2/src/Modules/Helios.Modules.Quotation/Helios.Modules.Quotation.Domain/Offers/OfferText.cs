using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.Text;

namespace Helios.Modules.Quotation.Domain.Offers;

/// <summary>Prüfung der Texte von Offerte, Etappe und Etappenadresse: Längen, formatierter Text.</summary>
internal static class OfferText
{
    /// <summary>Einzeiliger Text: ohne Leerraum am Rand, höchstens <paramref name="maxLength"/> Zeichen.</summary>
    public static string Line(string? value, int maxLength, string rule, string fieldName) =>
        Check((value ?? string.Empty).Trim(), maxLength, rule, fieldName);

    /// <summary>Mehrzeiliger reiner Text: unverändert, höchstens <paramref name="maxLength"/> Zeichen.</summary>
    public static string Plain(string? value, int maxLength, string rule, string fieldName) =>
        Check(value ?? string.Empty, maxLength, rule, fieldName);

    /// <summary>
    /// Formatierter Text nach <c>docs/druck/formatierte-texte.md</c>: geprüft mit
    /// <see cref="RichText.Sanitize"/>; die Länge gilt für die gespeicherte Zeichenkette.
    /// </summary>
    public static string Rich(string? value, int maxLength, string rule, string fieldName) =>
        Check(RichText.Sanitize(value), maxLength, rule, fieldName);

    private static string Check(string value, int maxLength, string rule, string fieldName)
    {
        if (value.Length > maxLength)
        {
            throw new BusinessRuleViolationException(rule, $"{fieldName} darf höchstens {maxLength} Zeichen lang sein.");
        }

        return value;
    }
}
