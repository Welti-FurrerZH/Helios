using System.Globalization;
using System.Text;

namespace Helios.Shared.Application.Printing;

/// <summary>Name und Adresse einer Partei des Zahlteils in strukturierter Form (Adresstyp «S» der QR-Rechnung).</summary>
/// <param name="Name">Name oder Firma, höchstens 70 Zeichen.</param>
/// <param name="Street">Strasse ohne Hausnummer, höchstens 70 Zeichen; darf leer sein.</param>
/// <param name="HouseNumber">Hausnummer, höchstens 16 Zeichen; darf leer sein.</param>
/// <param name="PostalCode">Postleitzahl ohne Länderkürzel, höchstens 16 Zeichen.</param>
/// <param name="City">Ort, höchstens 35 Zeichen.</param>
/// <param name="CountryIsoCode">Land als ISO-Code aus zwei Buchstaben, z. B. <c>CH</c>.</param>
public sealed record PrintPaymentParty(string Name, string Street, string HouseNumber, string PostalCode, string City, string CountryIsoCode);

/// <summary>
/// Schweizer QR-Zahlteil mit Empfangsschein. Steht als letzter Block des Dokuments; der Renderer setzt ihn an den Fuss der
/// letzten Seite (105 mm hoch, ganze Blattbreite, ohne Seitenränder) und beginnt dafür nötigenfalls eine neue Seite.
/// ReferenceType: "QRR", "SCOR" oder "NON". Reference ohne Leerzeichen; ReferenceDisplay so, wie sie gedruckt wird.
/// </summary>
/// <remarks>
/// <para>
/// Im Sammeldruck darf nach einem Zahlteil nur ein <see cref="PrintPageBreak"/> folgen (ein Zahlteil je Seite). Die Seite
/// muss 210 mm breit sein. Fusstext und Seitenzahl der Seite mit dem Zahlteil stehen unmittelbar über dem Zahlteil.
/// </para>
/// <para>
/// Die Angaben werden vor dem Druck geprüft (<see cref="PrintPaymentSlipRules.Validate"/>); ein Mangel führt zu einer
/// <see cref="PrintDocumentException"/> mit deutscher Meldung, nie zu einem ungültigen Zahlteil.
/// </para>
/// </remarks>
/// <param name="Account">IBAN oder QR-IBAN des Zahlungsempfängers (CH oder LI); Leerzeichen sind erlaubt und werden entfernt.</param>
/// <param name="Creditor">Zahlungsempfänger.</param>
/// <param name="Debtor">Zahlungspflichtiger; <c>null</c> = unbekannt, gedruckt wird ein leeres Feld mit Eckmarken.</param>
/// <param name="Amount">Betrag von 0.01 bis 999'999'999.99 mit höchstens zwei Nachkommastellen; <c>null</c> = leeres Betragsfeld mit Eckmarken.</param>
/// <param name="CurrencyIsoCode"><c>CHF</c> oder <c>EUR</c>.</param>
/// <param name="ReferenceType"><c>QRR</c> (nur mit QR-IBAN), <c>SCOR</c> oder <c>NON</c> (beide nur mit gewöhnlicher IBAN).</param>
/// <param name="Reference">Referenz ohne Leerzeichen: 27 Ziffern (QRR), Creditor Reference nach ISO 11649 (SCOR) oder leer (NON).</param>
/// <param name="ReferenceDisplay">Die Referenz, wie sie gedruckt wird (in Gruppen); leer = Gruppen nach der Norm.</param>
/// <param name="Message">Unstrukturierte Mitteilung, höchstens 140 Zeichen; darf leer sein.</param>
/// <param name="QrPayload">
/// Inhalt des QR-Codes («Swiss QR Code», Zeilen getrennt mit CR LF oder LF). Leer = der Renderer bildet ihn aus den
/// übrigen Angaben. Ein mitgegebener Inhalt wird Zeile für Zeile mit den übrigen Angaben verglichen; weicht er ab, wird
/// nicht gedruckt.
/// </param>
public sealed record PrintPaymentSlip(string Account, PrintPaymentParty Creditor, PrintPaymentParty? Debtor, decimal? Amount,
    string CurrencyIsoCode, string ReferenceType, string Reference, string ReferenceDisplay, string Message, string QrPayload) : PrintBlock;

/// <summary>
/// Prüfungen und Schreibweisen des QR-Zahlteils als reine Funktionen, nach den «Swiss Implementation Guidelines
/// QR-Rechnung» von SIX (Fassung 2.3, gültig ab 21.11.2025: nur strukturierte Adressen, erweiterter Zeichenvorrat).
/// </summary>
public static class PrintPaymentSlipRules
{
    /// <summary>Referenzart «QR-Referenz»: 27 Ziffern, nur mit QR-IBAN.</summary>
    public const string QrReference = "QRR";

    /// <summary>Referenzart «Creditor Reference» nach ISO 11649, nur mit gewöhnlicher IBAN.</summary>
    public const string CreditorReference = "SCOR";

    /// <summary>Ohne Referenz, nur mit gewöhnlicher IBAN.</summary>
    public const string NoReference = "NON";

    /// <summary>Kleinster Betrag eines Zahlteils.</summary>
    public const decimal MinAmount = 0.01m;

    /// <summary>Grösster Betrag eines Zahlteils.</summary>
    public const decimal MaxAmount = 999_999_999.99m;

    /// <summary>Höchstlänge des Namens.</summary>
    public const int MaxNameLength = 70;

    /// <summary>Höchstlänge der Strasse.</summary>
    public const int MaxStreetLength = 70;

    /// <summary>Höchstlänge der Hausnummer.</summary>
    public const int MaxHouseNumberLength = 16;

    /// <summary>Höchstlänge der Postleitzahl.</summary>
    public const int MaxPostalCodeLength = 16;

    /// <summary>Höchstlänge des Orts.</summary>
    public const int MaxCityLength = 35;

    /// <summary>Höchstlänge der unstrukturierten Mitteilung (zusammen mit den Rechnungsinformationen).</summary>
    public const int MaxMessageLength = 140;

    /// <summary>Länge einer IBAN der Schweiz und Liechtensteins.</summary>
    public const int IbanLength = 21;

    /// <summary>Länge der QR-Referenz.</summary>
    public const int QrReferenceLength = 27;

    private const int FirstQrIid = 30000;
    private const int LastQrIid = 31999;
    private const int MaxCreditorReferenceLength = 25;

    private static readonly int[] Mod10Table = [0, 9, 4, 6, 8, 2, 7, 1, 3, 5];

    /// <summary>Der Text ohne jeden Leerraum; <c>null</c> ergibt <c>""</c>.</summary>
    public static string Compact(string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return string.Empty;
        }

        var result = new StringBuilder(value.Length);
        foreach (var character in value)
        {
            if (!char.IsWhiteSpace(character))
            {
                result.Append(character);
            }
        }

        return result.ToString();
    }

    /// <summary>Das Konto, wie es im QR-Code steht: ohne Leerraum, in Grossbuchstaben.</summary>
    public static string NormalizeAccount(string? account) => Compact(account).ToUpperInvariant();

    /// <summary>
    /// Wahr, wenn das Konto eine formal gültige IBAN der Schweiz oder Liechtensteins ist: 21 Stellen, Land <c>CH</c> oder
    /// <c>LI</c>, Prüfziffern nach Modulo 97. Leerraum und Kleinbuchstaben stören nicht.
    /// </summary>
    public static bool IsValidIban(string? iban) => IbanFinding(NormalizeAccount(iban)) is null;

    /// <summary>
    /// Wahr, wenn das Konto eine gültige IBAN ist und ihre Instituts-Identifikation (Stellen 5 bis 9) im Bereich der
    /// QR-IBAN liegt (30000 bis 31999).
    /// </summary>
    public static bool IsQrIban(string? iban)
    {
        var account = NormalizeAccount(iban);
        if (IbanFinding(account) is not null)
        {
            return false;
        }

        var iid = int.Parse(account.AsSpan(4, 5), NumberStyles.None, CultureInfo.InvariantCulture);
        return iid is >= FirstQrIid and <= LastQrIid;
    }

    /// <summary>Prüfziffer nach «Modulo 10 rekursiv» über eine Folge von Ziffern.</summary>
    /// <exception cref="ArgumentException">Die Folge enthält anderes als die Ziffern 0 bis 9.</exception>
    public static int Mod10Recursive(string digits)
    {
        ArgumentNullException.ThrowIfNull(digits);
        var carry = 0;
        foreach (var character in digits)
        {
            if (character is < '0' or > '9')
            {
                throw new ArgumentException("Die Prüfziffer wird nur über Ziffern gerechnet.", nameof(digits));
            }

            carry = Mod10Table[(carry + (character - '0')) % 10];
        }

        return (10 - carry) % 10;
    }

    /// <summary>Wahr, wenn die Referenz eine QR-Referenz ist: genau 27 Ziffern, die letzte ist die Prüfziffer nach Modulo 10 rekursiv.</summary>
    public static bool IsValidQrReference(string? reference) => QrReferenceFinding(Compact(reference)) is null;

    /// <summary>
    /// Wahr, wenn die Referenz eine Creditor Reference nach ISO 11649 ist: <c>RF</c>, zwei Prüfziffern, 1 bis 21 Buchstaben
    /// oder Ziffern; Prüfung nach Modulo 97. Leerraum und Kleinbuchstaben stören nicht.
    /// </summary>
    public static bool IsValidCreditorReference(string? reference) =>
        CreditorReferenceFinding(Compact(reference).ToUpperInvariant()) is null;

    /// <summary>Wahr, wenn der Betrag leer ist oder zwischen 0.01 und 999'999'999.99 liegt und höchstens zwei Nachkommastellen hat.</summary>
    public static bool IsValidAmount(decimal? amount) => AmountFinding(amount) is null;

    /// <summary>
    /// Wahr, wenn das Zeichen im QR-Code stehen darf: Unicode-Blöcke «Basic Latin» (U+0020 bis U+007E), «Latin-1
    /// Supplement» (U+00A0 bis U+00FF) und «Latin Extended-A» (U+0100 bis U+017F), dazu Ș, ș, Ț, ț und €.
    /// </summary>
    public static bool IsAllowedCharacter(char character) =>
        character is (>= '\x0020' and <= '\x007E')
            or (>= '\x00A0' and <= '\x017F')
            or (>= '\x0218' and <= '\x021B')
            or '\x20AC';

    /// <summary>Die Zeichen eines Textes, die im QR-Code nicht stehen dürfen, jedes einmal, in der Reihenfolge des Vorkommens.</summary>
    public static IReadOnlyList<char> DisallowedCharacters(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return [];
        }

        List<char>? found = null;
        foreach (var character in text)
        {
            if (!IsAllowedCharacter(character) && (found is null || !found.Contains(character)))
            {
                (found ??= []).Add(character);
            }
        }

        return found is null ? [] : found;
    }

    /// <summary>Wahr, wenn eine Partei angegeben ist: nicht <c>null</c> und nicht in allen Feldern leer.</summary>
    public static bool HasParty(PrintPaymentParty? party) =>
        party is not null
        && !(string.IsNullOrWhiteSpace(party.Name)
            && string.IsNullOrWhiteSpace(party.Street)
            && string.IsNullOrWhiteSpace(party.HouseNumber)
            && string.IsNullOrWhiteSpace(party.PostalCode)
            && string.IsNullOrWhiteSpace(party.City)
            && string.IsNullOrWhiteSpace(party.CountryIsoCode));

    /// <summary>Die IBAN in Vierergruppen: <c>CH00 0000 0000 0000 0000 0</c>.</summary>
    public static string FormatIban(string? iban) => GroupFromLeft(NormalizeAccount(iban), 4);

    /// <summary>
    /// Die Referenz, wie sie nach der Norm gedruckt wird: QR-Referenz in Gruppen 2-5-5-5-5-5 (Fünfergruppen von rechts),
    /// Creditor Reference in Vierergruppen von links; ohne Referenz leer.
    /// </summary>
    public static string FormatReference(string? referenceType, string? reference)
    {
        var compact = Compact(reference);
        return NormalizeCode(referenceType) switch
        {
            QrReference => GroupFromRight(compact, 5),
            CreditorReference => GroupFromLeft(compact.ToUpperInvariant(), 4),
            _ => string.Empty,
        };
    }

    /// <summary>Der Betrag, wie er gedruckt wird: zwei Nachkommastellen, Punkt, Leerzeichen als Tausendertrenner (<c>1 949.75</c>).</summary>
    public static string FormatAmount(decimal amount) =>
        amount.ToString("#,##0.00", CultureInfo.InvariantCulture).Replace(',', ' ');

    /// <summary>
    /// Prüft alle Angaben eines Zahlteils. Liefert die Befunde als deutsche Sätze; eine leere Liste heisst: Der Zahlteil
    /// darf gedruckt werden. Der mitgegebene Inhalt des QR-Codes (<see cref="PrintPaymentSlip.QrPayload"/>) wird hier
    /// nicht beurteilt; ihn vergleicht der Renderer mit den Angaben.
    /// </summary>
    public static IReadOnlyList<string> Validate(PrintPaymentSlip slip)
    {
        ArgumentNullException.ThrowIfNull(slip);
        var findings = new List<string>();

        var account = NormalizeAccount(slip.Account);
        var accountFinding = IbanFinding(account);
        if (accountFinding is not null)
        {
            findings.Add(accountFinding);
        }

        var currency = NormalizeCode(slip.CurrencyIsoCode);
        if (currency is not ("CHF" or "EUR"))
        {
            findings.Add(currency.Length == 0
                ? "Die Währung fehlt; der Zahlteil kennt CHF und EUR."
                : $"Die Währung «{Shown(currency)}» ist nicht erlaubt; der Zahlteil kennt nur CHF und EUR.");
        }

        var amountFinding = AmountFinding(slip.Amount);
        if (amountFinding is not null)
        {
            findings.Add(amountFinding);
        }

        CheckReference(findings, slip, account, accountFinding is null);

        if (slip.Creditor is null || !HasParty(slip.Creditor))
        {
            findings.Add("Der Zahlungsempfänger fehlt.");
        }
        else
        {
            CheckParty(findings, slip.Creditor, "Zahlungsempfänger");
        }

        if (HasParty(slip.Debtor))
        {
            CheckParty(findings, slip.Debtor!, "Zahlungspflichtiger");
        }

        CheckText(findings, slip.Message, MaxMessageLength, "Die Mitteilung", required: false);
        return findings;
    }

    private static void CheckReference(List<string> findings, PrintPaymentSlip slip, string account, bool accountValid)
    {
        var type = NormalizeCode(slip.ReferenceType);
        var reference = Compact(slip.Reference);
        var isQrIban = accountValid && IsQrIban(account);
        switch (type)
        {
            case QrReference:
                if (accountValid && !isQrIban)
                {
                    findings.Add("Die QR-Referenz (QRR) verlangt eine QR-IBAN; das Konto ist eine gewöhnliche IBAN.");
                }

                if (QrReferenceFinding(reference) is { } qrFinding)
                {
                    findings.Add(qrFinding);
                }

                break;

            case CreditorReference:
                if (isQrIban)
                {
                    findings.Add("Eine QR-IBAN verlangt die QR-Referenz (QRR); die Creditor Reference (SCOR) gehört zu einer gewöhnlichen IBAN.");
                }

                reference = reference.ToUpperInvariant();
                if (CreditorReferenceFinding(reference) is { } scorFinding)
                {
                    findings.Add(scorFinding);
                }

                break;

            case NoReference:
                if (isQrIban)
                {
                    findings.Add("Eine QR-IBAN verlangt die QR-Referenz (QRR); ohne Referenz (NON) ist nur eine gewöhnliche IBAN erlaubt.");
                }

                if (reference.Length > 0)
                {
                    findings.Add("Ohne Referenzart (NON) darf keine Referenz angegeben sein.");
                }

                break;

            default:
                findings.Add(type.Length == 0
                    ? "Die Referenzart fehlt; erlaubt sind QRR, SCOR und NON."
                    : $"Die Referenzart «{Shown(type)}» ist unbekannt; erlaubt sind QRR, SCOR und NON.");
                return;
        }

        var display = Compact(slip.ReferenceDisplay);
        if (display.Length > 0 && !string.Equals(display, reference, StringComparison.OrdinalIgnoreCase))
        {
            findings.Add("Die gedruckte Referenz weicht von der Referenz ab.");
        }
    }

    private static void CheckParty(List<string> findings, PrintPaymentParty party, string who)
    {
        CheckText(findings, party.Name, MaxNameLength, $"{who}: Der Name", required: true);
        CheckText(findings, party.Street, MaxStreetLength, $"{who}: Die Strasse", required: false);
        CheckText(findings, party.HouseNumber, MaxHouseNumberLength, $"{who}: Die Hausnummer", required: false);
        CheckText(findings, party.PostalCode, MaxPostalCodeLength, $"{who}: Die Postleitzahl", required: true);
        CheckText(findings, party.City, MaxCityLength, $"{who}: Der Ort", required: true);

        var country = NormalizeCode(party.CountryIsoCode);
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

        var disallowed = DisallowedCharacters(text);
        if (disallowed.Count > 0)
        {
            findings.Add($"{subject} enthält nicht erlaubte Zeichen: {Describe(disallowed)}.");
        }
    }

    private static string? IbanFinding(string account)
    {
        if (account.Length == 0)
        {
            return "Das Konto (IBAN) fehlt.";
        }

        if (!account.StartsWith("CH", StringComparison.Ordinal) && !account.StartsWith("LI", StringComparison.Ordinal))
        {
            return "Das Konto muss eine IBAN der Schweiz oder Liechtensteins sein (Land CH oder LI).";
        }

        if (account.Length != IbanLength)
        {
            return $"Die IBAN hat {account.Length} statt {IbanLength} Stellen.";
        }

        for (var index = 2; index < account.Length; index++)
        {
            var character = account[index];
            var isDigit = character is >= '0' and <= '9';
            var isLetter = character is >= 'A' and <= 'Z';
            if (!isDigit && !(isLetter && index >= 9))
            {
                return "Die IBAN enthält unerlaubte Zeichen (Stellen 3 bis 9 sind Ziffern, danach Ziffern oder Buchstaben).";
            }
        }

        return Mod97(account.AsSpan(4), account.AsSpan(0, 4)) == 1 ? null : "Die Prüfziffern der IBAN stimmen nicht.";
    }

    private static string? QrReferenceFinding(string reference)
    {
        if (reference.Length == 0)
        {
            return "Die QR-Referenz fehlt.";
        }

        foreach (var character in reference)
        {
            if (character is < '0' or > '9')
            {
                return "Die QR-Referenz darf nur Ziffern enthalten.";
            }
        }

        if (reference.Length != QrReferenceLength)
        {
            return $"Die QR-Referenz hat {reference.Length} statt {QrReferenceLength} Stellen.";
        }

        return Mod10Recursive(reference[..^1]) == reference[^1] - '0' ? null : "Die Prüfziffer der QR-Referenz stimmt nicht.";
    }

    private static string? CreditorReferenceFinding(string reference)
    {
        if (reference.Length == 0)
        {
            return "Die Creditor Reference fehlt.";
        }

        if (reference.Length is < 5 or > MaxCreditorReferenceLength
            || !reference.StartsWith("RF", StringComparison.Ordinal)
            || reference[2] is < '0' or > '9'
            || reference[3] is < '0' or > '9')
        {
            return "Die Creditor Reference ist ungültig: «RF», zwei Prüfziffern und 1 bis 21 Buchstaben oder Ziffern.";
        }

        for (var index = 4; index < reference.Length; index++)
        {
            if (reference[index] is not ((>= '0' and <= '9') or (>= 'A' and <= 'Z')))
            {
                return "Die Creditor Reference darf nach «RF» und den Prüfziffern nur Buchstaben und Ziffern enthalten.";
            }
        }

        return Mod97(reference.AsSpan(4), reference.AsSpan(0, 4)) == 1 ? null : "Die Prüfziffern der Creditor Reference stimmen nicht.";
    }

    private static string? AmountFinding(decimal? amount)
    {
        if (amount is not { } value)
        {
            return null;
        }

        if (value is < MinAmount or > MaxAmount)
        {
            return "Der Betrag muss zwischen 0.01 und 999'999'999.99 liegen oder leer sein.";
        }

        return decimal.Round(value, 2) == value ? null : "Der Betrag hat mehr als zwei Nachkommastellen.";
    }

    /// <summary>Rest der Zahl aus den zwei Teilen (Buchstaben als 10 bis 35) bei Teilung durch 97.</summary>
    private static int Mod97(ReadOnlySpan<char> first, ReadOnlySpan<char> second) => Mod97(second, Mod97(first, 0));

    private static int Mod97(ReadOnlySpan<char> text, int remainder)
    {
        foreach (var character in text)
        {
            remainder = character is >= '0' and <= '9'
                ? ((remainder * 10) + (character - '0')) % 97
                : ((remainder * 100) + (character - 'A' + 10)) % 97;
        }

        return remainder;
    }

    private static string NormalizeCode(string? value) => (value ?? string.Empty).Trim().ToUpperInvariant();

    private static string GroupFromLeft(string text, int size)
    {
        var result = new StringBuilder(text.Length + (text.Length / size));
        for (var index = 0; index < text.Length; index++)
        {
            if (index > 0 && index % size == 0)
            {
                result.Append(' ');
            }

            result.Append(text[index]);
        }

        return result.ToString();
    }

    private static string GroupFromRight(string text, int size)
    {
        var result = new StringBuilder(text.Length + (text.Length / size));
        for (var index = 0; index < text.Length; index++)
        {
            if (index > 0 && (text.Length - index) % size == 0)
            {
                result.Append(' ');
            }

            result.Append(text[index]);
        }

        return result.ToString();
    }

    /// <summary>Ein Wert für eine Meldung: gekürzt und ohne Zeichen, die die Meldung entstellen.</summary>
    private static string Shown(string value)
    {
        var result = new StringBuilder();
        foreach (var character in value.Length > 12 ? value[..12] : value)
        {
            result.Append(char.IsControl(character) ? '?' : character);
        }

        return result.ToString();
    }

    private static string Describe(IReadOnlyList<char> characters)
    {
        var result = new StringBuilder();
        for (var index = 0; index < characters.Count && index < 5; index++)
        {
            if (index > 0)
            {
                result.Append(", ");
            }

            var character = characters[index];
            if (!char.IsControl(character) && !char.IsSurrogate(character) && !char.IsWhiteSpace(character))
            {
                result.Append('«').Append(character).Append("» ");
            }

            result.Append("U+").Append(((int)character).ToString("X4", CultureInfo.InvariantCulture));
        }

        if (characters.Count > 5)
        {
            result.Append(" und weitere");
        }

        return result.ToString();
    }
}
