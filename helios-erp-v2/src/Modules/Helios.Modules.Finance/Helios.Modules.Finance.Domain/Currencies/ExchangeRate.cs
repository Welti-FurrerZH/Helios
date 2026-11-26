using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.Primitives;
using Helios.Shared.Domain.ValueObjects;

namespace Helios.Modules.Finance.Domain.Currencies;

/// <summary>
/// Kursperiode einer Währung: ein Umrechnungskurs zur Hauswährung, gültig von/bis
/// (beide Tage inklusive).
/// </summary>
/// <remarks>
/// Entspricht im Altsystem einer Zeile in <c>tblCurrency</c> mit
/// <c>intParentID</c> = Id der Währung. Gelöschte Perioden bleiben als Historie
/// erhalten (Altsystem: <c>dbStatus = 'D'</c>).
/// </remarks>
public sealed class ExchangeRate : Entity<ExchangeRateId>, IAuditable, IAuditStamp
{
    /// <summary>Kleinster zulässiger Kurs (Altsystem: Validator <c>Currency.Rate</c>, min 0.0001).</summary>
    public const decimal MinimumRate = 0.0001m;

    /// <summary>Anzahl Nachkommastellen eines Kurses (Altsystem: <c>decimal(10,4)</c>, Format F4).</summary>
    public const int RateDecimals = 4;

    /// <summary>Grösster darstellbarer Kurs bei <c>numeric(10,4)</c>.</summary>
    public const decimal MaximumRate = 999_999.9999m;

    public const int LabelMaxLength = 100;

    internal ExchangeRate(ExchangeRateId id, string? label, decimal rate, DateRange validity, int? legacyId)
        : base(id)
    {
        Label = NormalizeLabel(label);
        Rate = NormalizeRate(rate);
        ValidFrom = validity.Start;
        ValidTo = validity.End;
        LegacyId = legacyId;
    }

    private ExchangeRate()
    {
        Label = string.Empty;
    }

    // Jede Kursperiode trägt wie im Altsystem eigene Audit-Angaben.
    public DateTimeOffset CreatedAt { get; private set; }

    public string CreatedBy { get; private set; } = string.Empty;

    public DateTimeOffset? ModifiedAt { get; private set; }

    public string? ModifiedBy { get; private set; }

    /// <summary>Nur für die Infrastruktur (Speicher-Interceptor, Datenübernahme).</summary>
    public void SetCreated(DateTimeOffset createdAt, string createdBy)
    {
        CreatedAt = createdAt;
        CreatedBy = createdBy;
    }

    /// <summary>Nur für die Infrastruktur (Speicher-Interceptor, Datenübernahme).</summary>
    public void SetModified(DateTimeOffset modifiedAt, string modifiedBy)
    {
        ModifiedAt = modifiedAt;
        ModifiedBy = modifiedBy;
    }

    /// <summary>Bezeichnung der Periode, im Altsystem meist der Währungscode (z. B. «EUR»).</summary>
    public string Label { get; private set; }

    /// <summary>Wert einer Einheit der Fremdwährung in Hauswährung.</summary>
    public decimal Rate { get; private set; }

    public DateOnly ValidFrom { get; private set; }

    public DateOnly ValidTo { get; private set; }

    public bool IsDeleted { get; private set; }

    public DateTimeOffset? DeletedAt { get; private set; }

    public string? DeletedBy { get; private set; }

    /// <summary>Schlüssel im Altsystem (<c>tblCurrency.intCurrencyID</c>), nur für migrierte Zeilen.</summary>
    public int? LegacyId { get; private set; }

    /// <summary>Versionsmarke der Zeile für die Erkennung gleichzeitiger Änderungen (PostgreSQL <c>xmin</c>).</summary>
    public uint Version { get; private set; }

    public DateRange Validity => new(ValidFrom, ValidTo);

    /// <summary>Gibt an, ob die Periode am Stichtag gilt. Gelöschte Perioden gelten nie.</summary>
    public bool IsValidOn(DateOnly date) => !IsDeleted && date >= ValidFrom && date <= ValidTo;

    internal void Change(string? label, decimal rate, DateRange validity)
    {
        Label = NormalizeLabel(label);
        Rate = NormalizeRate(rate);
        ValidFrom = validity.Start;
        ValidTo = validity.End;
    }

    internal void MarkDeleted(DateTimeOffset deletedAt, string deletedBy)
    {
        IsDeleted = true;
        DeletedAt = deletedAt;
        DeletedBy = deletedBy;
    }

    /// <summary>Prüft den Wertebereich und rundet kaufmännisch auf vier Nachkommastellen.</summary>
    public static decimal NormalizeRate(decimal rate)
    {
        var rounded = Math.Round(rate, RateDecimals, MidpointRounding.AwayFromZero);
        if (rounded < MinimumRate || rounded > MaximumRate)
        {
            throw new BusinessRuleViolationException(
                "finance.currency.rate_out_of_range",
                $"Der Kurs muss zwischen {MinimumRate} und {MaximumRate} liegen.");
        }

        return rounded;
    }

    private static string NormalizeLabel(string? label)
    {
        var value = (label ?? string.Empty).Trim();
        if (value.Length > LabelMaxLength)
        {
            throw new BusinessRuleViolationException(
                "finance.currency.label_too_long",
                $"Die Bezeichnung des Kurses darf höchstens {LabelMaxLength} Zeichen lang sein.");
        }

        return value;
    }
}
