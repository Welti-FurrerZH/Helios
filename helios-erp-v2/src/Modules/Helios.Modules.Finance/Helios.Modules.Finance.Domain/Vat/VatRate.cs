using System.Globalization;
using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.Primitives;
using Helios.Shared.Domain.ValueObjects;

namespace Helios.Modules.Finance.Domain.Vat;

/// <summary>
/// Datierter Satz eines MwSt.-Codes: Steuersatz in Prozent, gültig von/bis
/// (beide Tage inklusive).
/// </summary>
/// <remarks>
/// Entspricht im Altsystem einer Zeile in <c>tblVAT</c> mit <c>intParentID</c> = Id
/// des Codes. Gelöschte Sätze bleiben als Historie erhalten (Altsystem: <c>dbStatus = 'D'</c>).
/// </remarks>
public sealed class VatRate : Entity<VatRateId>, IAuditable, IAuditStamp
{
    /// <summary>Kleinster zulässiger Satz in Prozent (0 für steuerfreie Leistungen, z. B. Export).</summary>
    public const decimal MinimumPercentage = 0m;

    /// <summary>Grösster zulässiger Satz in Prozent.</summary>
    public const decimal MaximumPercentage = 100m;

    /// <summary>Anzahl Nachkommastellen eines Satzes (Altsystem: <c>decimal(10,2)</c>).</summary>
    public const int PercentageDecimals = 2;

    public const int LabelMaxLength = 100;

    internal VatRate(VatRateId id, string? label, string? vatKey, decimal percentage, DateRange validity, int? legacyId)
        : base(id)
    {
        Label = NormalizeLabel(label);
        VatKey = NormalizeVatKey(vatKey);
        Percentage = NormalizePercentage(percentage);
        ValidFrom = validity.Start;
        ValidTo = validity.End;
        LegacyId = legacyId;
    }

    private VatRate()
    {
        Label = string.Empty;
        VatKey = string.Empty;
    }

    // Jeder Satz trägt wie im Altsystem eigene Audit-Angaben.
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

    /// <summary>Bezeichnung des Satzes, z. B. «8.1 % ab 2024».</summary>
    public string Label { get; private set; }

    /// <summary>
    /// U-St.-Schlüssel des Satzes. Im Altsystem drucken Offerte, Auftrag und Rechnung den
    /// Schlüssel des am Stichtag gültigen Satzes; an die Buchhaltung geht der Schlüssel des Codes.
    /// Darf leer sein.
    /// </summary>
    public string VatKey { get; private set; }

    /// <summary>Steuersatz in Prozent, z. B. 8.10.</summary>
    public decimal Percentage { get; private set; }

    public DateOnly ValidFrom { get; private set; }

    public DateOnly ValidTo { get; private set; }

    public bool IsDeleted { get; private set; }

    public DateTimeOffset? DeletedAt { get; private set; }

    public string? DeletedBy { get; private set; }

    /// <summary>Schlüssel im Altsystem (<c>tblVAT.intVATID</c>), nur für migrierte Zeilen.</summary>
    public int? LegacyId { get; private set; }

    /// <summary>Versionsmarke der Zeile für die Erkennung gleichzeitiger Änderungen (PostgreSQL <c>xmin</c>).</summary>
    public uint Version { get; private set; }

    public DateRange Validity => new(ValidFrom, ValidTo);

    /// <summary>Gibt an, ob der Satz am Stichtag gilt. Gelöschte Sätze gelten nie.</summary>
    public bool IsValidOn(DateOnly date) => !IsDeleted && date >= ValidFrom && date <= ValidTo;

    internal void Change(string? label, string? vatKey, decimal percentage, DateRange validity)
    {
        Label = NormalizeLabel(label);
        VatKey = NormalizeVatKey(vatKey);
        Percentage = NormalizePercentage(percentage);
        ValidFrom = validity.Start;
        ValidTo = validity.End;
    }

    internal void MarkDeleted(DateTimeOffset deletedAt, string deletedBy)
    {
        IsDeleted = true;
        DeletedAt = deletedAt;
        DeletedBy = deletedBy;
    }

    /// <summary>Prüft den Wertebereich und rundet kaufmännisch auf zwei Nachkommastellen.</summary>
    public static decimal NormalizePercentage(decimal percentage)
    {
        var rounded = Math.Round(percentage, PercentageDecimals, MidpointRounding.AwayFromZero);
        if (rounded < MinimumPercentage || rounded > MaximumPercentage)
        {
            throw new BusinessRuleViolationException(
                "finance.vat.percentage_out_of_range",
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"Der Steuersatz muss zwischen {MinimumPercentage} und {MaximumPercentage} Prozent liegen."));
        }

        return rounded;
    }

    private static string NormalizeLabel(string? label) =>
        VatCode.Limit(label, LabelMaxLength, "finance.vat.label_too_long", "Die Bezeichnung des Satzes");

    private static string NormalizeVatKey(string? vatKey) =>
        VatCode.Limit(vatKey, VatCode.VatKeyMaxLength, "finance.vat.vat_key_too_long", "Der U-St.-Schlüssel");
}
