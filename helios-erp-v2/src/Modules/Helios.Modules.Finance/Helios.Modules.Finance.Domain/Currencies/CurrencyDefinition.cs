using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.Primitives;
using Helios.Shared.Domain.ValueObjects;

namespace Helios.Modules.Finance.Domain.Currencies;

/// <summary>
/// Währung der Stammdaten mit ihren Kursperioden.
/// </summary>
/// <remarks>
/// <para>
/// Im Altsystem liegen Währungen und Kurse gemeinsam in <c>tblCurrency</c>:
/// Zeilen mit <c>intParentID = -1</c> sind Währungen, Zeilen mit
/// <c>intParentID</c> = Währungs-Id sind Kursperioden. Hier sind es ein Aggregat
/// und seine Kind-Entitäten.
/// </para>
/// <para>
/// Die Währung trägt wie im Altsystem einen eigenen Kurs und eine eigene
/// Gültigkeit (Felder «Kurs» und «gültig von..bis» der Maske). Für Umrechnungen
/// massgebend ist aber wie im Altsystem die am Stichtag gültige Kursperiode,
/// siehe <see cref="RateOn"/>.
/// </para>
/// </remarks>
public sealed class CurrencyDefinition : AuditableEntity<CurrencyDefinitionId>
{
    public const int NameMaxLength = 100;
    public const int IsoCodeMaxLength = 3;
    public const int SymbolMaxLength = 10;

    /// <summary>Regelname: das Kennzeichen «Hauswährung» wurde abgewählt.</summary>
    public const string BaseCurrencyRequiredRule = "finance.currency.base_currency_required";

    public const string BaseCurrencyRequiredMessage =
        "Es gibt immer genau eine Hauswährung. Das Kennzeichen lässt sich nicht abwählen: "
        + "Bitte zuerst eine andere Währung zur Hauswährung machen.";

    /// <summary>Regelname: die Hauswährung sollte gelöscht werden.</summary>
    public const string BaseCurrencyNotDeletableRule = "finance.currency.base_currency_not_deletable";

    public const string BaseCurrencyNotDeletableMessage =
        "Die Hauswährung kann nicht gelöscht werden. Bitte zuerst eine andere Währung zur Hauswährung machen.";

    private readonly List<ExchangeRate> _rates = [];

    private CurrencyDefinition(CurrencyDefinitionId id)
        : base(id)
    {
        Name = string.Empty;
        IsoCode = string.Empty;
        Symbol = string.Empty;
    }

    private CurrencyDefinition()
    {
        Name = string.Empty;
        IsoCode = string.Empty;
        Symbol = string.Empty;
    }

    /// <summary>Bezeichnung, z. B. «Schweizer Franken».</summary>
    public string Name { get; private set; }

    /// <summary>ISO-4217-Code in Grossbuchstaben, z. B. «CHF». Darf leer sein.</summary>
    public string IsoCode { get; private set; }

    /// <summary>Währungssymbol, z. B. «€».</summary>
    public string Symbol { get; private set; }

    /// <summary>Kennzeichnet die Hauswährung.</summary>
    public bool IsBaseCurrency { get; private set; }

    /// <summary>Eigener Kurs der Währung (Feld «Kurs» auf der Währung selbst).</summary>
    public decimal Rate { get; private set; }

    public DateOnly ValidFrom { get; private set; }

    public DateOnly ValidTo { get; private set; }

    /// <summary>Schlüssel im Altsystem (<c>tblCurrency.intCurrencyID</c>), nur für migrierte Zeilen.</summary>
    public int? LegacyId { get; private set; }

    /// <summary>Alle Kursperioden einschliesslich der gelöschten (Historie).</summary>
    public IReadOnlyCollection<ExchangeRate> Rates => _rates.AsReadOnly();

    /// <summary>Die nicht gelöschten Kursperioden.</summary>
    public IEnumerable<ExchangeRate> ActiveRates => _rates.Where(rate => !rate.IsDeleted);

    public static CurrencyDefinition Create(
        CurrencyDefinitionId id,
        string? name,
        string? isoCode,
        string? symbol,
        bool isBaseCurrency,
        decimal rate,
        DateOnly validFrom,
        DateOnly validTo,
        int? legacyId = null)
    {
        if (id.IsEmpty)
        {
            throw new ArgumentException("Die Id der Währung darf nicht leer sein.", nameof(id));
        }

        var currency = new CurrencyDefinition(id) { LegacyId = legacyId };
        currency.Change(name, isoCode, symbol, isBaseCurrency, rate, validFrom, validTo);
        return currency;
    }

    /// <summary>Ändert die Angaben der Währung.</summary>
    /// <remarks>
    /// Es gibt je Mandant genau eine Hauswährung (Entscheid C-005). Das Kennzeichen lässt sich
    /// hier setzen, aber nicht abwählen: die Hauswährung wechselt nur, indem eine andere
    /// Währung das Kennzeichen erhält; die bisherige gibt es dann über
    /// <see cref="ReleaseBaseCurrency"/> ab.
    /// </remarks>
    public void Change(
        string? name,
        string? isoCode,
        string? symbol,
        bool isBaseCurrency,
        decimal rate,
        DateOnly validFrom,
        DateOnly validTo)
    {
        if (IsBaseCurrency && !isBaseCurrency)
        {
            throw new BusinessRuleViolationException(BaseCurrencyRequiredRule, BaseCurrencyRequiredMessage);
        }

        var validity = new DateRange(validFrom, validTo);

        Name = Limit(name, NameMaxLength, "finance.currency.name_too_long", "Die Bezeichnung");
        IsoCode = Limit(isoCode, IsoCodeMaxLength, "finance.currency.iso_code_too_long", "Der ISO-Code").ToUpperInvariant();
        Symbol = Limit(symbol, SymbolMaxLength, "finance.currency.symbol_too_long", "Das Symbol");
        IsBaseCurrency = isBaseCurrency;
        Rate = ExchangeRate.NormalizeRate(rate);
        ValidFrom = validity.Start;
        ValidTo = validity.End;
    }

    /// <summary>
    /// Nimmt der Währung das Kennzeichen «Hauswährung», weil eine andere Währung es im selben
    /// Speichervorgang übernimmt. Nur dafür gedacht; siehe <see cref="Change"/>.
    /// </summary>
    public void ReleaseBaseCurrency() => IsBaseCurrency = false;

    /// <summary>Die Hauswährung lässt sich nicht löschen (Entscheid C-005).</summary>
    public void EnsureCanBeDeleted()
    {
        if (IsBaseCurrency)
        {
            throw new BusinessRuleViolationException(BaseCurrencyNotDeletableRule, BaseCurrencyNotDeletableMessage);
        }
    }

    /// <summary>Fügt eine Kursperiode hinzu. Aktive Perioden dürfen sich nicht überschneiden.</summary>
    public ExchangeRate AddRate(
        ExchangeRateId id,
        string? label,
        decimal rate,
        DateOnly validFrom,
        DateOnly validTo,
        int? legacyId = null)
    {
        if (id.IsEmpty)
        {
            throw new ArgumentException("Die Id der Kursperiode darf nicht leer sein.", nameof(id));
        }

        if (_rates.Any(existing => existing.Id == id))
        {
            throw new BusinessRuleViolationException(
                "finance.currency.rate_duplicate",
                "Diese Kursperiode ist bereits vorhanden.");
        }

        var validity = new DateRange(validFrom, validTo);
        EnsureNoOverlap(validity, except: null);

        var entry = new ExchangeRate(id, label, rate, validity, legacyId);
        _rates.Add(entry);
        return entry;
    }

    /// <summary>Ändert eine bestehende, nicht gelöschte Kursperiode.</summary>
    public void ChangeRate(ExchangeRateId rateId, string? label, decimal rate, DateOnly validFrom, DateOnly validTo)
    {
        var entry = FindActiveRate(rateId);
        var validity = new DateRange(validFrom, validTo);
        EnsureNoOverlap(validity, except: rateId);
        entry.Change(label, rate, validity);
    }

    /// <summary>Löscht eine Kursperiode. Sie bleibt als Historie erhalten.</summary>
    public void RemoveRate(ExchangeRateId rateId, DateTimeOffset removedAt, string removedBy)
    {
        FindActiveRate(rateId).MarkDeleted(removedAt, removedBy);
    }

    /// <summary>Löscht alle aktiven Kursperioden, z. B. wenn die Währung selbst gelöscht wird.</summary>
    public void RemoveAllRates(DateTimeOffset removedAt, string removedBy)
    {
        foreach (var entry in _rates.Where(rate => !rate.IsDeleted))
        {
            entry.MarkDeleted(removedAt, removedBy);
        }
    }

    /// <summary>
    /// Liefert den am Stichtag gültigen Kurs aus den Kursperioden oder <c>null</c>,
    /// wenn keine Periode den Stichtag abdeckt.
    /// </summary>
    public decimal? RateOn(DateOnly date) =>
        _rates.FirstOrDefault(rate => rate.IsValidOn(date))?.Rate;

    private ExchangeRate FindActiveRate(ExchangeRateId rateId) =>
        _rates.FirstOrDefault(rate => rate.Id == rateId && !rate.IsDeleted)
        ?? throw new BusinessRuleViolationException(
            "finance.currency.rate_not_found",
            "Die Kursperiode wurde nicht gefunden oder ist bereits gelöscht.");

    private void EnsureNoOverlap(DateRange validity, ExchangeRateId? except)
    {
        var conflict = _rates.FirstOrDefault(rate =>
            !rate.IsDeleted
            && (except is null || rate.Id != except.Value)
            && rate.Validity.Overlaps(validity));

        if (conflict is not null)
        {
            throw new BusinessRuleViolationException(
                "finance.currency.rate_period_overlap",
                $"Die Gültigkeit überschneidet sich mit der Kursperiode {conflict.ValidFrom:dd.MM.yyyy} bis {conflict.ValidTo:dd.MM.yyyy}.");
        }
    }

    private static string Limit(string? value, int maxLength, string rule, string fieldName)
    {
        var trimmed = (value ?? string.Empty).Trim();
        if (trimmed.Length > maxLength)
        {
            throw new BusinessRuleViolationException(
                rule,
                $"{fieldName} darf höchstens {maxLength} Zeichen lang sein.");
        }

        return trimmed;
    }
}
