using System.Globalization;
using System.Text;
using Helios.Modules.Invoice.Domain.Invoices;

namespace Helios.Modules.Invoice.Domain.Calculation;

/// <summary>
/// Inhalt des QR-Codes der Schweizer QR-Rechnung, Version 0200, strukturierte Adressen «S»
/// (Entwurf 4.11, 4.18), und die Prüfung seiner Angaben. Reine Funktionen.
/// </summary>
/// <remarks>
/// <para>
/// Berichtigt gegenüber dem Original (F-20): Währung der Rechnung statt fest <c>CHF</c>, Land des
/// Zahlungspflichtigen aus der Adresse statt fest <c>CH</c>, Referenzart nach der Kontoart statt
/// fest QRR.
/// </para>
/// <para>
/// Abgestimmt mit dem Druckbaustein (Paket R3, <c>PrintPaymentSlipRules</c> und der Vergleich des
/// mitgegebenen Inhalts im Renderer): <see cref="Build"/> bildet Zeile für Zeile dasselbe wie der
/// Renderer aus denselben Angaben und kürzt nie. Eine zu lange oder unzulässige Angabe wird nicht
/// still passend gemacht, sondern von <see cref="Validate"/> als Befund gemeldet – vor dem
/// Abschliessen, solange die Rechnung noch änderbar ist (<c>InvoiceDocument.Finalize</c> lehnt sie ab).
/// Sonst entstünde eine unveränderliche Rechnung, deren Zahlteil der Renderer nie druckt.
/// </para>
/// </remarks>
public static class QrBillPayload
{
    /// <summary>Trennung der Zeilen: CR LF.</summary>
    public const string LineSeparator = "\r\n";

    /// <summary>Anzahl Zeilen des Inhalts (bis und mit <c>EPD</c>).</summary>
    public const int LineCount = 31;

    /// <summary>Höchste Anzahl Zeichen im QR-Code, Zeilentrenner mitgezählt (Norm; R3 prüft dasselbe).</summary>
    public const int MaxPayloadLength = 997;

    /// <summary>Höchstlänge des Namens.</summary>
    public const int NameMaxLength = 70;

    /// <summary>Höchstlänge der Strasse.</summary>
    public const int StreetMaxLength = 70;

    /// <summary>Höchstlänge der Hausnummer.</summary>
    public const int HouseNumberMaxLength = 16;

    /// <summary>Höchstlänge der Postleitzahl.</summary>
    public const int PostalCodeMaxLength = 16;

    /// <summary>Höchstlänge des Orts.</summary>
    public const int CityMaxLength = 35;

    /// <summary>Höchstlänge der unstrukturierten Mitteilung.</summary>
    public const int MessageMaxLength = 140;

    /// <summary>Kleinster Betrag eines Zahlteils.</summary>
    public const decimal MinAmount = 0.01m;

    /// <summary>Grösster Betrag eines Zahlteils.</summary>
    public const decimal MaxAmount = 999_999_999.99m;

    private const int PartyLineCount = 7;
    private const int IbanLength = 21;
    private const int FirstQrIid = 30000;
    private const int LastQrIid = 31999;

    /// <summary>Ersatz für häufige Zeichen ausserhalb des erlaubten Zeichenvorrats (<see cref="Clean"/>).</summary>
    private static readonly Dictionary<char, string> _cleanReplacements = new()
    {
        ['\x2018'] = "'",
        ['\x2019'] = "'",
        ['\x201A'] = "'",
        ['\x201B'] = "'",
        ['\x2032'] = "'",
        ['\x201C'] = "\"",
        ['\x201D'] = "\"",
        ['\x201E'] = "\"",
        ['\x201F'] = "\"",
        ['\x2033'] = "\"",
        ['\x2039'] = "<",
        ['\x203A'] = ">",
        ['\x2010'] = "-",
        ['\x2011'] = "-",
        ['\x2012'] = "-",
        ['\x2013'] = "-",
        ['\x2014'] = "-",
        ['\x2015'] = "-",
        ['\x2212'] = "-",
        ['\x2022'] = "-",
        ['\x2026'] = "...",
    };

    /// <summary>
    /// Die 31 Zeilen des QR-Codes, getrennt mit CR LF, ohne Abschluss nach <c>EPD</c>: Kopf
    /// (<c>SPC</c>, <c>0200</c>, <c>1</c>), Konto, Zahlungsempfänger (7 Zeilen), endgültiger
    /// Zahlungsempfänger (7 leere Zeilen), Betrag mit zwei Stellen und Punkt, Währung,
    /// Zahlungspflichtiger (7 Zeilen; ohne jede Angabe 7 leere Zeilen), Referenzart (<c>QRR</c>,
    /// <c>SCOR</c>, <c>NON</c>), Referenz, Mitteilung, <c>EPD</c>.
    /// </summary>
    /// <remarks>
    /// Wie der Renderer: Angaben ohne Rand, Konto und Referenz ohne Leerraum, Codes in
    /// Grossbuchstaben, Creditor Reference in Grossbuchstaben. Gekürzt wird nie. Einzig ein
    /// Zeilenumbruch innerhalb einer Angabe wird zum Leerzeichen, damit der Aufbau von 31 Zeilen
    /// erhalten bleibt; <see cref="Validate"/> meldet ihn als nicht erlaubtes Zeichen.
    /// </remarks>
    /// <param name="data">Angaben des Zahlteils.</param>
    public static string Build(PaymentSlipData data) => string.Join(LineSeparator, Lines(data));

    /// <summary>Die 31 Zeilen des QR-Codes ohne Zeilentrenner (<see cref="Build"/>).</summary>
    public static IReadOnlyList<string> Lines(PaymentSlipData data)
    {
        ArgumentNullException.ThrowIfNull(data);

        var lines = new List<string>(LineCount)
        {
            "SPC",
            "0200",
            "1",
            Account(data.Account),
        };

        AddParty(lines, data.Creditor);

        // Endgültiger Zahlungsempfänger: für die spätere Verwendung vorgesehen, sieben leere Zeilen.
        AddParty(lines, null);

        lines.Add(MoneyText(data.Amount));
        lines.Add(Code(data.CurrencyIsoCode));
        AddParty(lines, data.Debtor);
        lines.Add(ReferenceTypeCode(data.ReferenceType));
        lines.Add(ReferenceText(data.ReferenceType, data.Reference));
        lines.Add(Text(data.Message));
        lines.Add("EPD");
        return lines;
    }

    /// <summary>
    /// Prüft die Angaben des Zahlteils nach denselben Regeln wie der Druckbaustein (R3) und liefert
    /// die Befunde als deutsche Sätze; leer = der Zahlteil lässt sich drucken. Geprüft werden Konto
    /// (vorhanden; QR-Referenz nur mit QR-IBAN und umgekehrt), Währung (CHF, EUR), Betrag (0.01 bis
    /// 999'999'999.99, zwei Stellen), Referenz zur Referenzart, Zahlungsempfänger und
    /// Zahlungspflichtiger (Name, Postleitzahl, Ort und Land Pflicht; Höchstlängen der Norm; erlaubte
    /// Zeichen), Mitteilung und die Länge des ganzen Inhalts (höchstens 997 Zeichen).
    /// </summary>
    /// <remarks>
    /// Die Prüfziffern der IBAN prüft das Modul Finanzen beim Erfassen der Bank; der Renderer prüft
    /// sie beim Druck noch einmal.
    /// </remarks>
    /// <param name="data">Angaben des Zahlteils.</param>
    /// <param name="includeReference">
    /// <c>false</c>: die Referenz selbst nicht prüfen (Vorprüfung vor dem Abschliessen, solange die
    /// Rechnungsnummer und damit die Referenz noch nicht vergeben ist).
    /// </param>
    public static IReadOnlyList<string> Validate(PaymentSlipData data, bool includeReference = true)
    {
        ArgumentNullException.ThrowIfNull(data);
        var findings = new List<string>();

        var account = Account(data.Account);
        var qrIban = IsQrIban(account);
        if (account.Length == 0)
        {
            findings.Add("Das Konto (IBAN) fehlt.");
        }

        var currency = Code(data.CurrencyIsoCode);
        if (currency is not ("CHF" or "EUR"))
        {
            findings.Add(currency.Length == 0
                ? "Die Währung fehlt; der Zahlteil kennt CHF und EUR."
                : $"Die Währung «{Shown(currency)}» ist nicht erlaubt; der Zahlteil kennt nur CHF und EUR.");
        }

        if (data.Amount is < MinAmount or > MaxAmount)
        {
            findings.Add("Der Betrag des Zahlteils muss zwischen 0.01 und 999'999'999.99 liegen.");
        }
        else if (decimal.Round(data.Amount, 2) != data.Amount)
        {
            findings.Add("Der Betrag des Zahlteils hat mehr als zwei Nachkommastellen.");
        }

        CheckReference(findings, data, qrIban, includeReference);

        if (!HasParty(data.Creditor))
        {
            findings.Add("Der Zahlungsempfänger fehlt.");
        }
        else
        {
            CheckParty(findings, data.Creditor, "Zahlungsempfänger");
        }

        if (HasParty(data.Debtor))
        {
            CheckParty(findings, data.Debtor, "Zahlungspflichtiger");
        }

        CheckText(findings, data.Message, MessageMaxLength, "Die Mitteilung", required: false);

        var length = Build(data).Length;
        if (length > MaxPayloadLength)
        {
            findings.Add($"Der Inhalt des QR-Codes hat {length} Zeichen; erlaubt sind höchstens {MaxPayloadLength}.");
        }

        return findings;
    }

    /// <summary>Kürzel der Referenzart im QR-Code: <c>QRR</c>, <c>SCOR</c> oder <c>NON</c>.</summary>
    public static string ReferenceTypeCode(PaymentReferenceType type) => type switch
    {
        PaymentReferenceType.Qrr => "QRR",
        PaymentReferenceType.Scor => "SCOR",
        _ => "NON",
    };

    /// <summary>
    /// Wahr, wenn das Zeichen im QR-Code stehen darf (Zeichenvorrat der Norm, wie R3): Unicode-Blöcke
    /// «Basic Latin» (U+0020 bis U+007E), «Latin-1 Supplement» (U+00A0 bis U+00FF) und «Latin
    /// Extended-A» (U+0100 bis U+017F), dazu U+0218 bis U+021B und das Eurozeichen.
    /// </summary>
    public static bool IsAllowedCharacter(char character) =>
        character is (>= '\x0020' and <= '\x007E')
            or (>= '\x00A0' and <= '\x017F')
            or (>= '\x0218' and <= '\x021B')
            or '\x20AC';

    /// <summary>
    /// Eine Angabe in der Schreibweise der Norm, wie sie Prüfung (<see cref="PaymentSlipData.FromSnapshots"/>,
    /// <c>InvoiceDocument.Finalize</c>, die Vorprüfung der Anwendung) und Druck gleichermassen verwenden:
    /// Zeilenumbrüche, Tabulatoren, Steuerzeichen und mehrfacher Leerraum werden zu einem Leerzeichen;
    /// typografische Zeichen werden ersetzt (’ zu ', – zu -, … zu ...); Buchstaben mit Zeichen, die die
    /// Norm nicht kennt, verlieren das Zeichen (ș bleibt, ŏ wird o); was dann noch nicht erlaubt ist,
    /// wird ein Leerzeichen. Danach auf <paramref name="maxLength"/> Zeichen gekürzt (ohne Leerzeichen am
    /// Ende); die Prüfung kürzt nicht (<see cref="int.MaxValue"/>), damit zu lange Angaben gemeldet werden.
    /// </summary>
    /// <remarks>
    /// Berichtigt (Prüfung des Nachbaus, zahlteil/B1): Vorher prüfte das Abschliessen die ungereinigten
    /// Angaben und lehnte eine Adresse mit typografischem Apostroph ab, die der Druck sauber erzeugt hätte.
    /// </remarks>
    /// <param name="value">Die Angabe.</param>
    /// <param name="maxLength">Höchstlänge nach der Bereinigung.</param>
    public static string Clean(string? value, int maxLength = int.MaxValue)
    {
        if (string.IsNullOrEmpty(value))
        {
            return string.Empty;
        }

        var builder = new StringBuilder(value.Length);
        foreach (var character in value)
        {
            AppendClean(builder, character);
        }

        var text = string.Join(' ', builder.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries));
        return text.Length <= maxLength ? text : text[..Math.Max(0, maxLength)].TrimEnd();
    }

    /// <summary>Wahr, wenn eine Partei angegeben ist: nicht leer und nicht in allen Feldern leer (wie R3).</summary>
    public static bool HasParty(PaymentSlipParty? party) =>
        party is not null
        && !(string.IsNullOrWhiteSpace(party.Name)
            && string.IsNullOrWhiteSpace(party.Street)
            && string.IsNullOrWhiteSpace(party.HouseNumber)
            && string.IsNullOrWhiteSpace(party.PostalCode)
            && string.IsNullOrWhiteSpace(party.City)
            && string.IsNullOrWhiteSpace(party.CountryIsoCode));

    private static void CheckReference(List<string> findings, PaymentSlipData data, bool qrIban, bool includeReference)
    {
        var reference = Compact(data.Reference);
        switch (data.ReferenceType)
        {
            case PaymentReferenceType.Qrr:
                if (IsIbanShaped(Account(data.Account)) && !qrIban)
                {
                    findings.Add("Die QR-Referenz (QRR) verlangt eine QR-IBAN; das Konto ist eine gewöhnliche IBAN.");
                }

                if (includeReference && !PaymentReference.IsValidQrr(reference))
                {
                    findings.Add("Die QR-Referenz ist ungültig: Sie hat 27 Ziffern, die letzte ist die Prüfziffer.");
                }

                break;

            case PaymentReferenceType.Scor:
                if (qrIban)
                {
                    findings.Add("Eine QR-IBAN verlangt die QR-Referenz (QRR); die Creditor Reference (SCOR) gehört zu einer gewöhnlichen IBAN.");
                }

                if (includeReference && !PaymentReference.IsValidScor(reference.ToUpperInvariant()))
                {
                    findings.Add("Die Creditor Reference ist ungültig: «RF», zwei Prüfziffern und 1 bis 21 Buchstaben oder Ziffern.");
                }

                break;

            case PaymentReferenceType.None:
                if (qrIban)
                {
                    findings.Add("Eine QR-IBAN verlangt die QR-Referenz (QRR); ohne Referenz (NON) ist nur eine gewöhnliche IBAN erlaubt.");
                }

                if (includeReference && reference.Length > 0)
                {
                    findings.Add("Ohne Referenzart (NON) darf keine Referenz angegeben sein.");
                }

                break;

            default:
                findings.Add("Die Referenzart ist unbekannt; erlaubt sind QRR, SCOR und NON.");
                break;
        }
    }

    private static void CheckParty(List<string> findings, PaymentSlipParty party, string who)
    {
        CheckText(findings, party.Name, NameMaxLength, $"{who}: Der Name", required: true);
        CheckText(findings, party.Street, StreetMaxLength, $"{who}: Die Strasse", required: false);
        CheckText(findings, party.HouseNumber, HouseNumberMaxLength, $"{who}: Die Hausnummer", required: false);
        CheckText(findings, party.PostalCode, PostalCodeMaxLength, $"{who}: Die Postleitzahl", required: true);
        CheckText(findings, party.City, CityMaxLength, $"{who}: Der Ort", required: true);

        var country = Code(party.CountryIsoCode);
        if (country.Length == 0)
        {
            findings.Add($"{who}: Das Land fehlt.");
        }
        else if (country.Length != 2 || country[0] is < 'A' or > 'Z' || country[1] is < 'A' or > 'Z')
        {
            findings.Add($"{who}: Das Land «{Shown(country)}» ist kein ISO-Code aus zwei Buchstaben.");
        }
    }

    private static void CheckText(List<string> findings, string? value, int maxLength, string subject, bool required)
    {
        var text = (value ?? string.Empty).Trim();
        if (text.Length == 0)
        {
            if (required)
            {
                findings.Add($"{subject} fehlt.");
            }

            return;
        }

        if (text.Length > maxLength)
        {
            findings.Add($"{subject} ist länger als {maxLength} Zeichen ({text.Length}).");
        }

        var disallowed = text.Where(character => !IsAllowedCharacter(character)).Distinct().ToList();
        if (disallowed.Count > 0)
        {
            var codes = string.Join(", ", disallowed.Take(5).Select(character => "U+" + ((int)character).ToString("X4", CultureInfo.InvariantCulture)));
            findings.Add($"{subject} enthält nicht erlaubte Zeichen ({codes}).");
        }
    }

    private static void AddParty(List<string> lines, PaymentSlipParty? party)
    {
        if (!HasParty(party))
        {
            for (var index = 0; index < PartyLineCount; index++)
            {
                lines.Add(string.Empty);
            }

            return;
        }

        lines.Add("S");
        lines.Add(Text(party!.Name));
        lines.Add(Text(party.Street));
        lines.Add(Text(party.HouseNumber));
        lines.Add(Text(party.PostalCode));
        lines.Add(Text(party.City));
        lines.Add(Code(party.CountryIsoCode));
    }

    /// <summary>QR-IBAN: 21 Stellen, Land CH oder LI, Instituts-Identifikation (Stellen 5 bis 9) 30000 bis 31999.</summary>
    private static bool IsQrIban(string account) =>
        IsIbanShaped(account)
        && int.TryParse(account.AsSpan(4, 5), NumberStyles.None, CultureInfo.InvariantCulture, out var iid)
        && iid is >= FirstQrIid and <= LastQrIid;

    /// <summary>Die Form einer IBAN der Schweiz oder Liechtensteins (ohne Prüfziffern): 21 Stellen, Stellen 3 bis 9 Ziffern.</summary>
    private static bool IsIbanShaped(string account) =>
        account.Length == IbanLength
        && (account.StartsWith("CH", StringComparison.Ordinal) || account.StartsWith("LI", StringComparison.Ordinal))
        && account.Skip(2).Take(7).All(char.IsAsciiDigit);

    private static string ReferenceText(PaymentReferenceType type, string? reference) => type switch
    {
        PaymentReferenceType.Qrr => Compact(reference),
        PaymentReferenceType.Scor => Compact(reference).ToUpperInvariant(),
        _ => string.Empty,
    };

    private static string MoneyText(decimal amount) =>
        Math.Round(amount, 2, MidpointRounding.AwayFromZero).ToString("0.00", CultureInfo.InvariantCulture);

    private static string Account(string? value) => Compact(value).ToUpperInvariant();

    private static string Code(string? value) => Text(value).ToUpperInvariant();

    /// <summary>Ohne Rand; ein Zeilenumbruch innerhalb der Angabe wird zum Leerzeichen (der Aufbau bleibt erhalten).</summary>
    private static string Text(string? value) =>
        (value ?? string.Empty)
            .Replace("\r\n", " ", StringComparison.Ordinal)
            .Replace('\r', ' ')
            .Replace('\n', ' ')
            .Trim();

    private static void AppendClean(StringBuilder builder, char character)
    {
        if (char.IsWhiteSpace(character) || char.IsControl(character) || char.IsSurrogate(character))
        {
            builder.Append(' ');
            return;
        }

        if (IsAllowedCharacter(character))
        {
            builder.Append(character);
            return;
        }

        if (_cleanReplacements.TryGetValue(character, out var replacement))
        {
            builder.Append(replacement);
            return;
        }

        var kept = 0;
        foreach (var part in character.ToString().Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(part) != UnicodeCategory.NonSpacingMark && IsAllowedCharacter(part))
            {
                builder.Append(part);
                kept++;
            }
        }

        if (kept == 0)
        {
            builder.Append(' ');
        }
    }

    /// <summary>Ohne jeden Leerraum (Konto, Referenz, Ländercode).</summary>
    internal static string Compact(string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return string.Empty;
        }

        var builder = new StringBuilder(value.Length);
        foreach (var character in value)
        {
            if (!char.IsWhiteSpace(character))
            {
                builder.Append(character);
            }
        }

        return builder.ToString();
    }

    /// <summary>Ein Wert für eine Meldung: gekürzt und ohne Steuerzeichen.</summary>
    private static string Shown(string value)
    {
        var builder = new StringBuilder();
        foreach (var character in value.Length > 12 ? value[..12] : value)
        {
            builder.Append(char.IsControl(character) ? '?' : character);
        }

        return builder.ToString();
    }
}
