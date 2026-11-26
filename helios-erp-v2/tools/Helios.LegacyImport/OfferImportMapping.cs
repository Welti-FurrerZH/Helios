using System.Globalization;
using System.Text.RegularExpressions;
using Helios.Modules.Quotation.Domain.CalculationTemplates;
using Helios.Modules.Quotation.Domain.OfferCalculations;
using Helios.Modules.Quotation.Domain.Offers;
using Helios.Shared.Domain.Pricing;
using Helios.Shared.Domain.Text;

namespace Helios.LegacyImport;

/// <summary>Ein Text des Altsystems in einer Sprache, wie ihn die Auswahl nach Sprache braucht.</summary>
/// <param name="Language">Sprache (de, fr, it, en) aus <c>strLangCode</c>; <c>null</c>, wenn unbekannt.</param>
/// <param name="LanguageId"><c>intLanguageID</c>; ordnet unbekannte Sprachen.</param>
/// <param name="DetailId"><c>intTxtDID</c>; bei mehreren Zeilen derselben Sprache gilt die jüngste.</param>
/// <param name="Text">Der Text, wie er im Altsystem steht (RTF, HTML oder rein).</param>
public sealed record OfferTextCandidate(string? Language, int LanguageId, int DetailId, string? Text);

/// <summary>Ein Text nach der Umwandlung, gekürzt auf die Länge des Felds.</summary>
/// <param name="Value">Der Text für das Feld.</param>
/// <param name="Language">Sprache, aus der er stammt; leer ohne Text.</param>
/// <param name="WasRtf">Die Quelle war RTF.</param>
/// <param name="Lost">Verlorene Formatierung (auch «gekürzt», wenn der Text gekürzt wurde).</param>
/// <param name="LanguageCount">In so vielen Sprachen hat das Feld im Altsystem einen Text.</param>
public sealed record OfferConvertedText(string Value, string Language, bool WasRtf, IReadOnlyList<string> Lost, int LanguageCount)
{
    public static OfferConvertedText Empty { get; } = new(string.Empty, string.Empty, false, [], 0);

    /// <summary>Der Text wurde auf die Länge des Felds gekürzt.</summary>
    public bool IsShortened => Lost.Contains(OfferLegacyMapping.ShortenedLoss, StringComparer.Ordinal);
}

/// <summary>Summen der Kalkulation eines Verkehrsträgers aus den gespeicherten Werten des Altsystems.</summary>
/// <param name="Totals">Summen nach den Regeln des neuen Systems (Entwurf 4.7), gebildet aus gespeicherten Werten.</param>
/// <param name="OverrideKind">Handwert am Total aus <c>IsProfitPercentEdited</c> bzw. <c>IsProfitAmountEdited</c> der Zeile «Total».</param>
/// <param name="OverrideValue">Wert des Handwerts.</param>
/// <param name="DiffersFromCarrier">Die Summen am Verkehrsträger des Altsystems weichen davon ab (F-13).</param>
/// <param name="HasBothOverrides">Beide Kennzeichen sind gesetzt; es gilt «Marge %».</param>
public sealed record OfferLegacyCarrierTotals(
    CostTotals Totals,
    MarginOverrideKind OverrideKind,
    decimal OverrideValue,
    bool DiffersFromCarrier,
    bool HasBothOverrides);

/// <summary>
/// Reine Abbildungen der Übernahme der Offerte (Entwurf Offerte 7): Daten, Texte, Nummern, Kurs,
/// Zähler, Etappen der Kalkulation, Art der Position und Summen des Verkehrsträgers. Ohne
/// Datenzugriff, damit sie sich ohne Datenbank prüfen lassen.
/// </summary>
public static partial class OfferLegacyMapping
{
    /// <summary>Art der verlorenen Formatierung, wenn ein Text auf die Länge des Felds gekürzt wurde.</summary>
    public const string ShortenedLoss = "gekürzt";

    /// <summary>Art «Bild» in der Liste der verlorenen Formatierung.</summary>
    public const string PictureLoss = "Bild";

    /// <summary>Die Sprachen in der Reihenfolge, in der ein Ersatztext gewählt wird.</summary>
    private static readonly string[] LanguageOrder = ["de", "fr", "it", "en"];

    /// <summary>Datum; der Leerwert des Altsystems (01.01.1900 und früher) gilt als leer.</summary>
    public static DateOnly? ToDate(DateTime? value) =>
        value is { } date && date.Date > new DateTime(1900, 1, 1) ? DateOnly.FromDateTime(date) : null;

    /// <summary>Zeit; 00:00 gilt wie im Original als leer (<c>xsQuotationManager.cs:1474-1489</c>).</summary>
    public static TimeOnly? ToTime(DateTime? value)
    {
        if (value is not { } time)
        {
            return null;
        }

        var result = TimeOnly.FromDateTime(time);
        return result == TimeOnly.MinValue ? null : result;
    }

    /// <summary>Sprache aus dem Code des Altsystems (<c>de-DE</c>, <c>fr-FR</c>, …); <c>null</c>, wenn keine der vier.</summary>
    public static string? LanguageOf(string? languageCode)
    {
        var code = (languageCode ?? string.Empty).Trim();
        return code.Length >= 2 ? Offer.NormalizeLanguage(code[..2]) : null;
    }

    /// <summary>
    /// Die Texte eines Felds in der Reihenfolge, in der sie gewählt werden: Sprache der Offerte,
    /// ersatzweise Deutsch, ersatzweise der erste nicht leere (Französisch, Italienisch, Englisch,
    /// dann unbekannte Sprachen nach <c>intLanguageID</c>). Je Sprache zählt nur die jüngste Zeile
    /// mit Text.
    /// </summary>
    public static IReadOnlyList<OfferTextCandidate> OrderTexts(IEnumerable<OfferTextCandidate> rows, string offerLanguage)
    {
        ArgumentNullException.ThrowIfNull(rows);

        var newest = new Dictionary<string, OfferTextCandidate>(StringComparer.Ordinal);
        foreach (var row in rows)
        {
            if (string.IsNullOrWhiteSpace(row.Text))
            {
                continue;
            }

            var key = row.Language ?? "#" + row.LanguageId.ToString(CultureInfo.InvariantCulture);
            if (!newest.TryGetValue(key, out var current) || row.DetailId > current.DetailId)
            {
                newest[key] = row;
            }
        }

        return newest.Values
            .OrderBy(candidate => Rank(candidate, offerLanguage))
            .ThenBy(candidate => candidate.LanguageId)
            .ThenByDescending(candidate => candidate.DetailId)
            .ToList();
    }

    /// <summary>
    /// Wählt und wandelt den Text eines formatierten Felds (<see cref="LegacyRtf.ToRichText"/>). Ein
    /// Text, der nach der Umwandlung leer ist, gilt als fehlend; dann folgt der nächste. Zu lange
    /// Texte werden als reiner Text gekürzt.
    /// </summary>
    public static OfferConvertedText ConvertRich(IEnumerable<OfferTextCandidate> rows, string offerLanguage, int maxLength)
    {
        var ordered = OrderTexts(rows, offerLanguage);
        foreach (var candidate in ordered)
        {
            var converted = LegacyRtf.ToRichText(candidate.Text);
            var value = RichText.Sanitize(converted.RichText);
            if (RichText.IsEmpty(value))
            {
                continue;
            }

            var lost = new SortedSet<string>(converted.LostFormatting, StringComparer.Ordinal);
            if (converted.HadPictures)
            {
                lost.Add(PictureLoss);
            }

            if (value.Length > maxLength)
            {
                value = ShortenRich(value, maxLength);
                lost.Add(ShortenedLoss);
            }

            return new OfferConvertedText(value, candidate.Language ?? string.Empty, converted.WasRtf, lost.ToList(), ordered.Count);
        }

        return OfferConvertedText.Empty with { LanguageCount = ordered.Count };
    }

    /// <summary>Wählt den Text eines Felds aus reinem Text (Bezeichnung der Etappe) und macht ihn einzeilig.</summary>
    public static OfferConvertedText ConvertLine(IEnumerable<OfferTextCandidate> rows, string offerLanguage, int maxLength)
    {
        var ordered = OrderTexts(rows, offerLanguage);
        foreach (var candidate in ordered)
        {
            var plain = ToPlain(candidate.Text, out var wasRtf);
            var value = SingleLine(plain);
            if (value.Length == 0)
            {
                continue;
            }

            var lost = new List<string>();
            if (value.Length > maxLength)
            {
                value = value[..maxLength].TrimEnd();
                lost.Add(ShortenedLoss);
            }

            return new OfferConvertedText(value, candidate.Language ?? string.Empty, wasRtf, lost, ordered.Count);
        }

        return OfferConvertedText.Empty with { LanguageCount = ordered.Count };
    }

    /// <summary>
    /// Reiner Text aus einem Feld, das im Altsystem RTF enthalten kann (interne Notizen, Bemerkung
    /// der Etappenadresse): RTF und HTML werden reiner Text, anderes bleibt unverändert.
    /// </summary>
    public static string ToPlain(string? value, out bool wasRtf)
    {
        wasRtf = LegacyRtf.IsRtf(value);
        if (!wasRtf)
        {
            return value ?? string.Empty;
        }

        return RichText.ToPlainText(LegacyRtf.ToRichText(value).RichText);
    }

    /// <summary>Einzeiliger Text: Zeilenumbrüche und Tabulatoren werden zu Leerzeichen, Leerraum am Rand entfällt.</summary>
    public static string SingleLine(string? value) =>
        string.Join(' ', (value ?? string.Empty).Split(['\r', '\n', '\t'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));

    /// <summary>Einzeiliger Text ohne Leerraum am Rand, höchstens <paramref name="maxLength"/> Zeichen.</summary>
    public static string FitLine(string? value, int maxLength, out bool shortened)
    {
        var text = (value ?? string.Empty).Trim();
        shortened = text.Length > maxLength;
        return shortened ? text[..maxLength].TrimEnd() : text;
    }

    /// <summary>Mehrzeiliger reiner Text, höchstens <paramref name="maxLength"/> Zeichen.</summary>
    public static string FitPlain(string? value, int maxLength, out bool shortened)
    {
        var text = value ?? string.Empty;
        shortened = text.Length > maxLength;
        return shortened ? text[..maxLength] : text;
    }

    /// <summary>
    /// Kürzt einen formatierten Text, der länger als das Feld ist: Er wird reiner Text, so weit
    /// gekürzt, dass er als formatierter Text (Absätze) in das Feld passt.
    /// </summary>
    public static string ShortenRich(string richText, int maxLength)
    {
        var plain = RichText.ToPlainText(richText);
        var length = Math.Min(plain.Length, maxLength);
        while (length > 0)
        {
            var candidate = RichText.FromPlainText(plain[..length]);
            if (candidate.Length <= maxLength)
            {
                return candidate;
            }

            // Absatzmarken und maskierte Zeichen machen den Text länger; um den Überhang kürzen.
            length -= Math.Max(1, candidate.Length - maxLength);
        }

        return string.Empty;
    }

    /// <summary>Prozent zwischen 0 und 100, zwei Stellen (Spalten <c>numeric(5,2)</c>).</summary>
    public static decimal ClampPercent(decimal value, out bool clamped)
    {
        var result = Math.Round(Math.Clamp(value, 0m, 100m), 2, MidpointRounding.AwayFromZero);
        clamped = result != value;
        return result;
    }

    /// <summary>
    /// Plant die Offertnummern der nicht gelöschten Offerten einer Firma: Doppelte Nummern behält
    /// die jüngste Offerte (zuletzt angelegt, bei gleichem Zeitpunkt die höhere <c>intQuotationID</c>);
    /// die übrigen erhalten «{Nummer} (alt {intQuotationID})». Offerten ohne Nummer fehlen im Plan.
    /// </summary>
    public static IReadOnlyDictionary<int, string> PlanNumbers(IEnumerable<LegacyOfferNumberRow> rows, int legacyCompanyId)
    {
        ArgumentNullException.ThrowIfNull(rows);

        var plan = new Dictionary<int, string>();
        var groups = rows
            .Where(row => !row.IsDeleted && row.CompanyId == legacyCompanyId)
            .Select(row => (Row: row, Number: (row.Number ?? string.Empty).Trim()))
            .Where(entry => entry.Number.Length > 0)
            .GroupBy(entry => entry.Number, StringComparer.Ordinal);
        foreach (var group in groups)
        {
            var youngest = group
                .OrderByDescending(entry => entry.Row.CreatedAt ?? DateTime.MinValue)
                .ThenByDescending(entry => entry.Row.Id)
                .First();
            foreach (var entry in group)
            {
                plan[entry.Row.Id] = entry.Row.Id == youngest.Row.Id ? entry.Number : AlternativeNumber(entry.Number, entry.Row.Id);
            }
        }

        return plan;
    }

    /// <summary>
    /// Nummer einer Offerte, deren Nummer eine andere trägt: «{Nummer} (alt {intQuotationID})»,
    /// gekürzt auf die Länge der Offertnummer.
    /// </summary>
    public static string AlternativeNumber(string number, int legacyId)
    {
        var suffix = string.Create(CultureInfo.InvariantCulture, $" (alt {legacyId})");
        var head = number.Trim();
        if (head.Length + suffix.Length > Offer.NumberMaxLength)
        {
            head = head[..Math.Max(0, Offer.NumberMaxLength - suffix.Length)].TrimEnd();
        }

        return head + suffix;
    }

    /// <summary>
    /// Kurs der Offerte aus dem Verhältnis der Nettobeträge (<c>decNetFlatRate / decNetFlatRateFC</c>),
    /// auf vier Stellen; <c>null</c>, wenn einer 0 ist oder der Kurs nicht zulässig wäre.
    /// </summary>
    public static decimal? RateFromAmounts(decimal net, decimal netForeign)
    {
        if (net == 0m || netForeign == 0m)
        {
            return null;
        }

        var rate = Math.Round(net / netForeign, Offer.ExchangeRateDecimals, MidpointRounding.AwayFromZero);
        return Offer.IsValidExchangeRate(rate) ? rate : null;
    }

    /// <summary>Ein Kurs der Währungsstammdaten, auf vier Stellen; <c>null</c>, wenn er für die Offerte nicht zulässig ist.</summary>
    public static decimal? ValidRate(decimal? rate)
    {
        if (rate is not { } value)
        {
            return null;
        }

        var rounded = Math.Round(value, Offer.ExchangeRateDecimals, MidpointRounding.AwayFromZero);
        return Offer.IsValidExchangeRate(rounded) ? rounded : null;
    }

    /// <summary>
    /// Ein Zähler aus <c>xst_AutoId</c> gehört zu den Offertnummern, wenn sein Name auf vier Ziffern
    /// endet, nicht mit «tbl» beginnt und in die Spalte des Zählernamens passt (Entwurf 7).
    /// </summary>
    public static bool IsOfferCounterName(string? name)
    {
        var value = (name ?? string.Empty).Trim();
        if (value.Length < 4 || value.Length > OfferNumbers.CounterNameMaxLength
            || value.StartsWith("tbl", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        for (var index = value.Length - 4; index < value.Length; index++)
        {
            if (value[index] is < '0' or > '9')
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Liest die Etappen aus <c>strSupplier</c> einer Kalkulationszeile. Das Original schreibt dort
    /// den Filter auf die Positionen, z. B. «intQuotationTaskID IN (812,813)», ersatzweise den Filter
    /// der Positionsliste oder die Antwort des Etappendialogs «812,813,»
    /// (<c>xsCalculationManager.cs:428-441</c>, <c>dlgQuotationTask.cs:107-111</c>). Geliefert werden die
    /// Schlüssel der Etappen (<c>intQuotationTaskID</c>), nicht ihre Nummern.
    /// </summary>
    /// <returns>Die Schlüssel; leer bei leerem Text; <c>null</c>, wenn der Text kein solcher Filter ist.</returns>
    public static IReadOnlyList<int>? ParseStageKeys(string? supplier)
    {
        var text = (supplier ?? string.Empty).Trim();
        if (text.Length == 0)
        {
            return [];
        }

        string list;
        var match = StageFilterPattern().Match(text);
        if (match.Success)
        {
            list = match.Groups["in"].Success ? match.Groups["in"].Value : match.Groups["single"].Value;
        }
        else if (StageListPattern().IsMatch(text))
        {
            list = text;
        }
        else
        {
            return null;
        }

        var keys = new List<int>();
        foreach (var part in list.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (!int.TryParse(part, NumberStyles.None, CultureInfo.InvariantCulture, out var key) || key <= 0)
            {
                return null;
            }

            if (!keys.Contains(key))
            {
                keys.Add(key);
            }
        }

        return keys;
    }

    /// <summary>
    /// Nummern der Etappen einer Offerte: Die Nummer des Altsystems bleibt, wenn sie grösser als 0
    /// und in der Offerte noch frei ist; sonst erhält die Etappe die nächste freie Nummer (höchste + 1).
    /// Die Etappen werden in der gegebenen Reihenfolge behandelt.
    /// </summary>
    /// <param name="stages">Schlüssel und Nummer des Altsystems, in der Reihenfolge der Schlüssel.</param>
    /// <param name="taken">Nummern, die schon vergeben sind (bestehende Etappen).</param>
    public static IReadOnlyDictionary<int, int> AssignStageNumbers(IEnumerable<(int LegacyId, int? Number)> stages, IEnumerable<int> taken)
    {
        ArgumentNullException.ThrowIfNull(stages);
        ArgumentNullException.ThrowIfNull(taken);

        var used = new HashSet<int>(taken);
        var result = new Dictionary<int, int>();
        var pending = new List<int>();
        foreach (var (legacyId, number) in stages)
        {
            if (number is int value && value > 0 && used.Add(value))
            {
                result[legacyId] = value;
            }
            else
            {
                pending.Add(legacyId);
            }
        }

        foreach (var legacyId in pending)
        {
            var next = used.Count == 0 ? 1 : used.Max() + 1;
            used.Add(next);
            result[legacyId] = next;
        }

        return result;
    }

    /// <summary>Art der Position aus der heutigen Artikelgruppe; ohne Artikel oder Gruppe «Übrige».</summary>
    public static PriceLineKind KindOf(int? groupTypeNumber, bool isWarehouseRent) =>
        groupTypeNumber is { } type ? PriceLineKinds.FromItemGroup(type, isWarehouseRent) : PriceLineKind.Other;

    /// <summary>Art der Kalkulationszeile aus <c>intProfitOrTotal</c>; <c>null</c> bei einem unbekannten Wert.</summary>
    public static CalculationLineKind? LineKindOf(int profitOrTotal) => profitOrTotal switch
    {
        0 => CalculationLineKind.Cost,
        1 => CalculationLineKind.Profit,
        2 => CalculationLineKind.Total,
        _ => null,
    };

    /// <summary>
    /// Summen eines Verkehrsträgers aus den gespeicherten Werten der Zeilen (nicht neu gerechnet):
    /// Kosten, Marge, Marge in Prozent und Verkauf aus der Zeile «Total» (ohne Zeile «Total» die
    /// Summen der inkludierten Kostenzeilen), Zusätze aus den nicht inkludierten Kostenzeilen, MwSt.
    /// aus den inkludierten Kostenzeilen. Der Betrag in Fremdwährung gilt nur bei einheitlicher
    /// Währung (F-15). Der Handwert am Total kommt aus den Kennzeichen der Zeile «Total».
    /// </summary>
    public static OfferLegacyCarrierTotals CarrierTotals(LegacyOfferCarrierRow carrier, IReadOnlyList<LegacyOfferCalculationRow> lines)
    {
        ArgumentNullException.ThrowIfNull(carrier);
        ArgumentNullException.ThrowIfNull(lines);

        var active = lines.Where(line => !line.IsDeleted).ToList();
        var total = active.Where(line => line.ProfitOrTotal == 2).OrderBy(line => line.Id).FirstOrDefault();
        var included = active.Where(line => line.ProfitOrTotal == 0 && line.IsIncluded).ToList();
        var extras = active.Where(line => line.ProfitOrTotal == 0 && !line.IsIncluded).ToList();

        var amount = total?.Amount ?? included.Sum(line => line.Amount);
        var margin = total?.ProfitAmount ?? included.Sum(line => line.ProfitAmount);
        var sales = total?.AmountSell ?? included.Sum(line => line.AmountSell);
        var marginPercent = total?.ProfitPercent
            ?? (amount == 0m ? 0m : Math.Round(margin * 100m / amount, 2, MidpointRounding.AwayFromZero));

        var currencies = included.Select(line => line.CurrencyLegacyId).Distinct().ToList();
        decimal? amountForeign = included.Count > 0 && currencies.Count == 1
            ? total?.AmountForeign ?? included.Sum(line => line.AmountForeign)
            : null;

        var totals = new CostTotals(
            amountForeign,
            amount,
            marginPercent,
            margin,
            sales,
            included.Sum(line => line.VatAmount),
            extras.Sum(line => line.AmountSell));

        var kind = MarginOverrideKind.None;
        var value = 0m;
        var both = total is { IsProfitPercentEdited: true, IsProfitAmountEdited: true };
        if (total is { IsProfitPercentEdited: true } && total.ProfitPercent != 0m)
        {
            kind = MarginOverrideKind.Percent;
            value = total.ProfitPercent;
        }
        else if (total is { IsProfitAmountEdited: true } && total.ProfitAmount != 0m)
        {
            kind = MarginOverrideKind.Amount;
            value = total.ProfitAmount;
        }

        // Das Original summiert am Verkehrsträger alle Zeilen ausser «Total», auch «Profit» und die
        // nicht inkludierten (xsCalculationManager.cs:1252-1313, F-13).
        var differs = active.Count > 0
            && (Math.Abs(carrier.Amount - (amount + extras.Sum(line => line.Amount))) > 0.005m
                || Math.Abs(carrier.AmountSell - (sales + totals.ExtrasSalesAmount)) > 0.005m);

        return new OfferLegacyCarrierTotals(totals, kind, value, differs, both);
    }

    private static int Rank(OfferTextCandidate candidate, string offerLanguage)
    {
        if (candidate.Language is null)
        {
            return LanguageOrder.Length + 2;
        }

        if (string.Equals(candidate.Language, offerLanguage, StringComparison.Ordinal))
        {
            return 0;
        }

        var index = Array.IndexOf(LanguageOrder, candidate.Language);
        return index < 0 ? LanguageOrder.Length + 1 : index + 1;
    }

    // «intQuotationTaskID IN (1, 2)» oder «intQuotationTaskID = 1», gross/klein beliebig.
    [GeneratedRegex(@"^\(?\s*intQuotationTaskID\s*(?:IN\s*\((?<in>[0-9,\s]*)\)|=\s*(?<single>[0-9]+))\s*\)?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex StageFilterPattern();

    // «812,813,» (Antwort des Etappendialogs).
    [GeneratedRegex(@"^[0-9][0-9,\s]*$", RegexOptions.CultureInvariant)]
    private static partial Regex StageListPattern();
}
