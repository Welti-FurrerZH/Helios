using System.Globalization;
using System.Text;
using Helios.Modules.Invoice.Domain.Invoices;

namespace Helios.Modules.Invoice.Domain.Calculation;

/// <summary>
/// Ergebnis von <see cref="PaymentReference.BuildQrr"/>: die Referenz oder der Grund der Ablehnung.
/// Die Domäne kennt <c>FluentResults</c> nicht; die Form ist dieselbe (<see cref="IsSuccess"/>,
/// <see cref="IsFailed"/>, <see cref="Value"/>, <see cref="Errors"/>), <c>Result.Fail(result.Errors)</c>
/// reicht die Meldung weiter.
/// </summary>
public readonly record struct PaymentReferenceResult
{
    private readonly string? _value;
    private readonly string? _error;

    private PaymentReferenceResult(string? value, string? error)
    {
        _value = value;
        _error = error;
    }

    public bool IsSuccess => _error is null && _value is not null;

    public bool IsFailed => !IsSuccess;

    /// <summary>Die Referenz (27 Ziffern).</summary>
    /// <exception cref="InvalidOperationException">Das Ergebnis ist ein Fehler.</exception>
    public string Value => IsSuccess ? _value! : throw new InvalidOperationException(Error);

    /// <summary>Die Referenz oder leer bei einem Fehler.</summary>
    public string ValueOrDefault => _value ?? string.Empty;

    /// <summary>Meldung; leer bei Erfolg.</summary>
    public string Error => _error ?? (IsSuccess ? string.Empty : "Die Zahlungsreferenz wurde nicht gebildet.");

    /// <summary>Die Meldung als Liste (leer bei Erfolg).</summary>
    public IReadOnlyList<string> Errors => IsSuccess ? [] : [Error];

    public static PaymentReferenceResult Ok(string value) => new(value, null);

    public static PaymentReferenceResult Fail(string error) => new(null, error);
}

/// <summary>
/// Zahlungsreferenz der Rechnung (Entwurf 4.11, R-62, R-64, R-66; 4.18). Reine Funktionen.
/// </summary>
/// <remarks>
/// Aufbau der QR-Referenz wie im Original (<c>clsINVO.GenerateISRNumber</c>): Teilnehmernummer der
/// Bank (6 Stellen), Rechnungsnummer (10), Kundennummer (10), Prüfziffer Modulo 10 rekursiv – mit dem
/// Schalter der Firma stattdessen zehn Nullen vor der Rechnungsnummer. Berichtigt (F-19): Ergibt der
/// Vorsatz mit einer langen Kundennummer nicht genau 27 Stellen, wird die Referenz abgelehnt, statt
/// eine zu lange zu drucken.
/// </remarks>
public static class PaymentReference
{
    /// <summary>Länge der QR-Referenz mit Prüfziffer.</summary>
    public const int QrrLength = 27;

    /// <summary>Grösste Länge einer Creditor Reference (ISO 11649).</summary>
    public const int ScorMaxLength = 25;

    /// <summary>Meldung, wenn die Teile der QR-Referenz nicht genau 27 Stellen ergeben.</summary>
    public const string WrongLengthMessage = "Referenz hat nicht 27 Stellen";

    private const int EsrCustomerLength = 6;
    private const int InvoiceNumberLength = 10;
    private const int CustomerNumberLength = 10;
    private const int PrefixedCustomerNumberLength = 7;
    private const int ScorInvoiceNumberLength = 14;
    private const int DefaultGroupSize = 5;
    private const int ScorGroupSize = 4;

    // Übertragstabelle des Verfahrens «Modulo 10, rekursiv».
    private static readonly int[] CarryTable = [0, 9, 4, 6, 8, 2, 7, 1, 3, 5];

    /// <summary>
    /// R-62: QR-Referenz <c>B + N + K + P</c>; mit <paramref name="omitCustomer"/>
    /// <c>B + 0000000000 + N + P</c>. <c>B</c> = ESR-Kundennummer der Bank, links mit Nullen auf 6
    /// Stellen (leer = <c>000000</c>); <c>N</c> = Rechnungsnummer, 10 Stellen; <c>K</c> = Kundennummer,
    /// 10 Stellen, mit <paramref name="prefix"/> <c>00</c> + Vorsatz + Kundennummer 7-stellig;
    /// <c>P</c> = <see cref="Mod10Recursive"/> über die 26 Stellen. Aufgefüllt wird, nie gekürzt:
    /// ergeben sich nicht genau 27 Stellen, ist das Ergebnis ein Fehler (F-19).
    /// </summary>
    /// <param name="esrCustomerId">ESR-Kundennummer (BESR-Id) der Bank; leer bei Postkonto der Firma.</param>
    /// <param name="invoiceNumber">Rechnungsnummer, grösser als 0.</param>
    /// <param name="customerNumber">Kundennummer (Debitorennummer), 0 oder grösser.</param>
    /// <param name="prefix">Vorsatz der Firma (<c>PaymentReferencePrefix</c>); leer = ohne.</param>
    /// <param name="omitCustomer">Schalter der Firma: Referenz ohne Kundennummer.</param>
    public static PaymentReferenceResult BuildQrr(
        string? esrCustomerId,
        long invoiceNumber,
        long customerNumber,
        string? prefix,
        bool omitCustomer)
    {
        if (invoiceNumber <= 0)
        {
            return PaymentReferenceResult.Fail("Die Zahlungsreferenz braucht eine Rechnungsnummer.");
        }

        if (customerNumber < 0)
        {
            return PaymentReferenceResult.Fail("Die Kundennummer der Zahlungsreferenz darf nicht negativ sein.");
        }

        var bank = Pad((esrCustomerId ?? string.Empty).Trim(), EsrCustomerLength);
        var invoice = Pad(invoiceNumber.ToString(CultureInfo.InvariantCulture), InvoiceNumberLength);
        var customerDigits = customerNumber.ToString(CultureInfo.InvariantCulture);
        var trimmedPrefix = (prefix ?? string.Empty).Trim();
        var customer = trimmedPrefix.Length > 0
            ? "00" + trimmedPrefix + Pad(customerDigits, PrefixedCustomerNumberLength)
            : Pad(customerDigits, CustomerNumberLength);

        var body = omitCustomer
            ? bank + new string('0', CustomerNumberLength) + invoice
            : bank + invoice + customer;

        if (!IsDigits(body))
        {
            return PaymentReferenceResult.Fail("Die Zahlungsreferenz darf nur Ziffern enthalten (ESR-Kundennummer der Bank und Vorsatz prüfen).");
        }

        if (body.Length != QrrLength - 1)
        {
            return PaymentReferenceResult.Fail(WrongLengthMessage);
        }

        return PaymentReferenceResult.Ok(body + Mod10Recursive(body).ToString(CultureInfo.InvariantCulture));
    }

    /// <summary>
    /// R-64: Creditor Reference nach ISO 11649: <c>RF</c> + zwei Prüfziffern + Kundenkennung der Bank
    /// + Rechnungsnummer 14-stellig. Prüfziffern: <c>98 − (Zahl aus Kennung, Nummer und «RF00»
    /// modulo 97)</c>, zweistellig; Buchstaben zählen als 10 bis 35. Das Original rechnete den Zweig
    /// falsch und erreichte ihn nie (F-20).
    /// </summary>
    /// <param name="customerId">Kundenkennung der Bank (<c>ReferenceCustomerId</c>): Ziffern und Buchstaben, höchstens 7 Zeichen.</param>
    /// <param name="invoiceNumber">Rechnungsnummer, grösser als 0.</param>
    /// <exception cref="ArgumentException">Kennung mit anderen Zeichen, Referenz länger als 25 Zeichen oder Nummer nicht grösser als 0.</exception>
    public static string BuildScor(string? customerId, long invoiceNumber)
    {
        if (invoiceNumber <= 0)
        {
            throw new ArgumentException("Die Zahlungsreferenz braucht eine Rechnungsnummer.", nameof(invoiceNumber));
        }

        var id = (customerId ?? string.Empty).Replace(" ", string.Empty, StringComparison.Ordinal).ToUpperInvariant();
        var body = id + Pad(invoiceNumber.ToString(CultureInfo.InvariantCulture), ScorInvoiceNumberLength);
        if (!body.All(IsScorCharacter) || body.Length + 4 > ScorMaxLength)
        {
            throw new ArgumentException(
                "Die Kundenkennung der Bank darf nur Ziffern und Buchstaben enthalten und mit der Rechnungsnummer höchstens 21 Zeichen ergeben.",
                nameof(customerId));
        }

        var check = 98 - Mod97(body + "RF00");
        return "RF" + check.ToString("00", CultureInfo.InvariantCulture) + body;
    }

    /// <summary>
    /// Prüfziffer «Modulo 10, rekursiv» über eine Ziffernfolge: Übertrag
    /// <c>ü = Tabelle[(ü + Ziffer) mod 10]</c> mit der Tabelle 0 9 4 6 8 2 7 1 3 5, Prüfziffer
    /// <c>(10 − ü) mod 10</c> (Original: <c>clsINVO.FindCheckDigit</c>).
    /// </summary>
    /// <param name="digits">Nur Ziffern; Leerzeichen werden übergangen.</param>
    /// <exception cref="ArgumentException">Die Folge enthält andere Zeichen.</exception>
    public static int Mod10Recursive(string digits)
    {
        ArgumentNullException.ThrowIfNull(digits);

        var carry = 0;
        foreach (var character in digits)
        {
            if (character == ' ')
            {
                continue;
            }

            if (!char.IsAsciiDigit(character))
            {
                throw new ArgumentException("Die Prüfziffer wird nur über Ziffern gerechnet.", nameof(digits));
            }

            carry = CarryTable[(carry + (character - '0')) % 10];
        }

        return (10 - carry) % 10;
    }

    /// <summary>QR-Referenz gültig: genau 27 Ziffern, die letzte ist die Prüfziffer der ersten 26.</summary>
    public static bool IsValidQrr(string? reference) =>
        reference is { Length: QrrLength }
        && IsDigits(reference)
        && Mod10Recursive(reference[..^1]) == reference[^1] - '0';

    /// <summary>Creditor Reference gültig: «RF», zwei Ziffern, 1 bis 21 Ziffern oder Grossbuchstaben, Rest 1 modulo 97.</summary>
    public static bool IsValidScor(string? reference) =>
        reference is { Length: > 4 and <= ScorMaxLength }
        && reference.StartsWith("RF", StringComparison.Ordinal)
        && char.IsAsciiDigit(reference[2])
        && char.IsAsciiDigit(reference[3])
        && reference.Skip(4).All(IsScorCharacter)
        && Mod97(reference[4..] + reference[..4]) == 1;

    /// <summary>
    /// R-66: Darstellung der Referenz. QRR in Gruppen zu <paramref name="groupSize"/> Stellen von
    /// rechts (ohne Angabe 5: «2 + 5 × 5»); SCOR in Vierergruppen von links; sonst unverändert. Das
    /// Original druckte bei einer Bank ohne Gruppierung eine leere Referenz (F-20).
    /// </summary>
    /// <param name="reference">Referenz; vorhandene Leerzeichen werden entfernt.</param>
    /// <param name="type">Referenzart.</param>
    /// <param name="groupSize">Gruppengrösse der Bank (<c>ReferenceGroupSize</c>); leer oder kleiner als 1 = 5.</param>
    public static string Format(string? reference, PaymentReferenceType type, int? groupSize = null)
    {
        var compact = (reference ?? string.Empty).Replace(" ", string.Empty, StringComparison.Ordinal);
        if (compact.Length == 0)
        {
            return string.Empty;
        }

        switch (type)
        {
            case PaymentReferenceType.Qrr:
            {
                var size = groupSize is > 0 ? groupSize.Value : DefaultGroupSize;
                var builder = new StringBuilder(compact.Length + (compact.Length / size) + 1);
                var first = compact.Length % size;
                if (first > 0)
                {
                    builder.Append(compact, 0, first);
                }

                for (var index = first; index < compact.Length; index += size)
                {
                    if (builder.Length > 0)
                    {
                        builder.Append(' ');
                    }

                    builder.Append(compact, index, size);
                }

                return builder.ToString();
            }

            case PaymentReferenceType.Scor:
            {
                var builder = new StringBuilder(compact.Length + (compact.Length / ScorGroupSize) + 1);
                for (var index = 0; index < compact.Length; index += ScorGroupSize)
                {
                    if (builder.Length > 0)
                    {
                        builder.Append(' ');
                    }

                    builder.Append(compact, index, Math.Min(ScorGroupSize, compact.Length - index));
                }

                return builder.ToString();
            }

            default:
                return compact;
        }
    }

    private static string Pad(string value, int length) => value.PadLeft(length, '0');

    private static bool IsDigits(string value) => value.Length > 0 && value.All(char.IsAsciiDigit);

    private static bool IsScorCharacter(char character) => char.IsAsciiDigit(character) || character is >= 'A' and <= 'Z';

    /// <summary>Rest modulo 97 der Zeichenfolge; Buchstaben zählen als 10 (A) bis 35 (Z).</summary>
    private static int Mod97(string value)
    {
        var remainder = 0;
        foreach (var character in value)
        {
            if (char.IsAsciiDigit(character))
            {
                remainder = ((remainder * 10) + (character - '0')) % 97;
            }
            else
            {
                var number = character - 'A' + 10;
                remainder = ((remainder * 100) + number) % 97;
            }
        }

        return remainder;
    }
}
