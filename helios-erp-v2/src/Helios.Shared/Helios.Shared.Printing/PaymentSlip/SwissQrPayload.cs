using System.Globalization;
using Helios.Shared.Application.Printing;

namespace Helios.Shared.Printing.PaymentSlip;

/// <summary>Was in den QR-Code kommt und was davon zusätzlich gedruckt wird.</summary>
/// <param name="Payload">Der Inhalt des QR-Codes.</param>
/// <param name="BillInformation">Rechnungsinformationen (Zeile nach <c>EPD</c>); leer = keine.</param>
/// <param name="AlternativeSchemes">Parameter alternativer Verfahren (höchstens zwei Zeilen).</param>
internal sealed record SwissQrContent(string Payload, string BillInformation, IReadOnlyList<string> AlternativeSchemes);

/// <summary>
/// Der Inhalt des «Swiss QR Code» nach den «Swiss Implementation Guidelines QR-Rechnung» von SIX, Fassung 2.3: Kopf
/// <c>SPC</c>, Version <c>0200</c>, Zeichensatz <c>1</c> (UTF-8), Adressen in strukturierter Form (Adresstyp <c>S</c>),
/// Abschluss <c>EPD</c>. Reine Funktionen.
/// </summary>
internal static class SwissQrPayload
{
    /// <summary>Höchste Anzahl Zeichen im QR-Code, Zeilentrenner mitgezählt.</summary>
    public const int MaxLength = 997;

    /// <summary>Anzahl Zeilen vom Kopf bis und mit <c>EPD</c>.</summary>
    public const int LineCount = 31;

    /// <summary>Höchste Anzahl Zeilen: dazu Rechnungsinformationen und zwei alternative Verfahren.</summary>
    public const int MaxLineCount = 34;

    /// <summary>Höchstlänge einer Zeile mit Parametern eines alternativen Verfahrens.</summary>
    public const int MaxAlternativeSchemeLength = 100;

    /// <summary>Zeilentrenner, mit dem der Inhalt gebildet wird. Gelesen wird auch der einfache Zeilenvorschub.</summary>
    public const string LineSeparator = "\r\n";

    private const string QrType = "SPC";
    private const string Version = "0200";
    private const string CodingType = "1";
    private const string StructuredAddress = "S";
    private const string Trailer = "EPD";
    private const int MaxReportedDifferences = 5;

    private static readonly string[] PartyFields = ["Adresstyp", "Name", "Strasse", "Hausnummer", "Postleitzahl", "Ort", "Land"];

    private static readonly string[] LineNames = BuildLineNames();

    /// <summary>Die 31 Zeilen des QR-Codes aus den Angaben des Zahlteils, ohne Zeilentrenner.</summary>
    public static IReadOnlyList<string> Lines(PrintPaymentSlip slip)
    {
        var type = Code(slip.ReferenceType);
        var reference = type switch
        {
            PrintPaymentSlipRules.QrReference => PrintPaymentSlipRules.Compact(slip.Reference),
            PrintPaymentSlipRules.CreditorReference => PrintPaymentSlipRules.Compact(slip.Reference).ToUpperInvariant(),
            _ => string.Empty,
        };

        var lines = new List<string>(LineCount)
        {
            QrType,
            Version,
            CodingType,
            PrintPaymentSlipRules.NormalizeAccount(slip.Account),
        };
        AddParty(lines, slip.Creditor);

        // Endgültiger Zahlungsempfänger: für die spätere Verwendung vorgesehen, sieben leere Zeilen.
        AddParty(lines, null);

        lines.Add(slip.Amount is { } amount ? amount.ToString("0.00", CultureInfo.InvariantCulture) : string.Empty);
        lines.Add(Code(slip.CurrencyIsoCode));
        AddParty(lines, slip.Debtor);
        lines.Add(type);
        lines.Add(reference);
        lines.Add(Text(slip.Message));
        lines.Add(Trailer);
        return lines;
    }

    /// <summary>Der Inhalt des QR-Codes aus den Angaben des Zahlteils: 31 Zeilen, getrennt mit CR LF, ohne Abschluss nach <c>EPD</c>.</summary>
    public static string Build(PrintPaymentSlip slip) => string.Join(LineSeparator, Lines(slip));

    /// <summary>
    /// Bestimmt, was in den QR-Code kommt. Ohne mitgegebenen Inhalt wird er aus den Angaben gebildet. Ein mitgegebener
    /// Inhalt wird Zeile für Zeile mit den Angaben verglichen (Leerraum am Rand zählt nicht); er darf nach <c>EPD</c>
    /// Rechnungsinformationen und höchstens zwei alternative Verfahren tragen. Jede Abweichung ist ein Befund.
    /// </summary>
    /// <param name="slip">Der Zahlteil; seine Angaben sind bereits geprüft.</param>
    /// <param name="findings">Nimmt die Befunde auf.</param>
    public static SwissQrContent Resolve(PrintPaymentSlip slip, List<string> findings)
    {
        var expected = Lines(slip);
        if (string.IsNullOrWhiteSpace(slip.QrPayload))
        {
            var built = string.Join(LineSeparator, expected);
            CheckLength(built, findings);
            return new SwissQrContent(built, string.Empty, []);
        }

        var given = slip.QrPayload;
        var lines = given.Split('\n');
        for (var index = 0; index < lines.Length; index++)
        {
            if (lines[index].EndsWith('\r'))
            {
                lines[index] = lines[index][..^1];
            }
        }

        if (lines.Length is < LineCount or > MaxLineCount)
        {
            findings.Add($"Der Inhalt des QR-Codes hat {lines.Length} Zeilen; erwartet sind {LineCount} bis {MaxLineCount}.");
            return new SwissQrContent(given, string.Empty, []);
        }

        var differences = 0;
        for (var index = 0; index < LineCount; index++)
        {
            if (string.Equals(lines[index].Trim(), expected[index], StringComparison.Ordinal))
            {
                continue;
            }

            differences++;
            if (differences <= MaxReportedDifferences)
            {
                findings.Add($"Der Inhalt des QR-Codes weicht in Zeile {index + 1} ({LineNames[index]}) von den Angaben des Zahlteils ab.");
            }
        }

        if (differences > MaxReportedDifferences)
        {
            findings.Add($"Der Inhalt des QR-Codes weicht in {differences - MaxReportedDifferences} weiteren Zeilen ab.");
        }

        for (var index = 0; index < lines.Length; index++)
        {
            var disallowed = PrintPaymentSlipRules.DisallowedCharacters(lines[index]);
            if (disallowed.Count > 0)
            {
                var code = ((int)disallowed[0]).ToString("X4", CultureInfo.InvariantCulture);
                findings.Add($"Zeile {index + 1} des QR-Codes enthält nicht erlaubte Zeichen (U+{code}).");
            }
        }

        var billInformation = lines.Length > LineCount ? lines[LineCount].Trim() : string.Empty;
        if (Text(slip.Message).Length + billInformation.Length > PrintPaymentSlipRules.MaxMessageLength)
        {
            findings.Add($"Mitteilung und Rechnungsinformationen sind zusammen länger als {PrintPaymentSlipRules.MaxMessageLength} Zeichen.");
        }

        var schemes = new List<string>();
        for (var index = LineCount + 1; index < lines.Length; index++)
        {
            var scheme = lines[index].Trim();
            if (scheme.Length > MaxAlternativeSchemeLength)
            {
                findings.Add($"Zeile {index + 1} des QR-Codes (alternatives Verfahren) ist länger als {MaxAlternativeSchemeLength} Zeichen.");
            }

            if (scheme.Length > 0)
            {
                schemes.Add(scheme);
            }
        }

        CheckLength(given, findings);
        return new SwissQrContent(given, billInformation, schemes);
    }

    private static void CheckLength(string payload, List<string> findings)
    {
        if (payload.Length > MaxLength)
        {
            findings.Add($"Der Inhalt des QR-Codes hat {payload.Length} Zeichen; erlaubt sind höchstens {MaxLength}.");
        }
    }

    private static void AddParty(List<string> lines, PrintPaymentParty? party)
    {
        if (!PrintPaymentSlipRules.HasParty(party))
        {
            for (var index = 0; index < PartyFields.Length; index++)
            {
                lines.Add(string.Empty);
            }

            return;
        }

        lines.Add(StructuredAddress);
        lines.Add(Text(party!.Name));
        lines.Add(Text(party.Street));
        lines.Add(Text(party.HouseNumber));
        lines.Add(Text(party.PostalCode));
        lines.Add(Text(party.City));
        lines.Add(Code(party.CountryIsoCode));
    }

    private static string Text(string? value) => (value ?? string.Empty).Trim();

    private static string Code(string? value) => (value ?? string.Empty).Trim().ToUpperInvariant();

    private static string[] BuildLineNames()
    {
        var names = new List<string>(LineCount) { "QR-Typ", "Version", "Zeichensatz", "Konto" };
        AddPartyNames(names, "Zahlungsempfänger");
        AddPartyNames(names, "Endgültiger Zahlungsempfänger");
        names.Add("Betrag");
        names.Add("Währung");
        AddPartyNames(names, "Zahlungspflichtiger");
        names.Add("Referenzart");
        names.Add("Referenz");
        names.Add("Mitteilung");
        names.Add("Abschluss");
        return [.. names];
    }

    private static void AddPartyNames(List<string> names, string who)
    {
        foreach (var field in PartyFields)
        {
            names.Add($"{who}: {field}");
        }
    }
}
