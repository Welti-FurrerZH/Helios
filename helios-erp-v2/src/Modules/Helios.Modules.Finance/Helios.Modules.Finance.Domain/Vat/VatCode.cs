using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.Primitives;
using Helios.Shared.Domain.ValueObjects;

namespace Helios.Modules.Finance.Domain.Vat;

/// <summary>
/// MwSt.-Code der Stammdaten (z. B. «Normalsatz») mit seinen datierten Sätzen.
/// </summary>
/// <remarks>
/// <para>
/// Im Altsystem liegen Codes und Sätze gemeinsam in <c>tblVAT</c>: Zeilen mit
/// <c>intParentID = -1</c> sind Codes, Zeilen mit <c>intParentID</c> = Id des Codes
/// sind seine Sätze mit Gültigkeit. Hier sind es ein Aggregat und seine Kind-Entitäten.
/// </para>
/// <para>
/// Artikel, Offerten, Aufträge und Rechnungen verweisen auf den Code. Der Satz wird
/// über die am Stichtag gültige Periode bestimmt, siehe <see cref="RateOn"/>. Der
/// U-St.-Schlüssel des Codes geht an die Buchhaltung (Abacus).
/// </para>
/// </remarks>
public sealed class VatCode : AuditableEntity<VatCodeId>
{
    public const int NameMaxLength = 100;

    /// <summary>Länge des U-St.-Schlüssels (Altsystem: <c>varchar(20)</c>).</summary>
    public const int VatKeyMaxLength = 20;

    private readonly List<VatRate> _rates = [];

    private VatCode(VatCodeId id)
        : base(id)
    {
        Name = string.Empty;
        VatKey = string.Empty;
    }

    private VatCode()
    {
        Name = string.Empty;
        VatKey = string.Empty;
    }

    /// <summary>Bezeichnung, z. B. «MwSt. Normalsatz».</summary>
    public string Name { get; private set; }

    /// <summary>U-St.-Schlüssel des Codes für die Buchhaltung. Darf leer sein.</summary>
    public string VatKey { get; private set; }

    /// <summary>Schlüssel im Altsystem (<c>tblVAT.intVATID</c>), nur für migrierte Zeilen.</summary>
    public int? LegacyId { get; private set; }

    /// <summary>Alle Sätze einschliesslich der gelöschten (Historie).</summary>
    public IReadOnlyCollection<VatRate> Rates => _rates.AsReadOnly();

    /// <summary>Die nicht gelöschten Sätze.</summary>
    public IEnumerable<VatRate> ActiveRates => _rates.Where(rate => !rate.IsDeleted);

    public static VatCode Create(VatCodeId id, string? name, string? vatKey, int? legacyId = null)
    {
        if (id.IsEmpty)
        {
            throw new ArgumentException("Die Id des MwSt.-Codes darf nicht leer sein.", nameof(id));
        }

        var code = new VatCode(id) { LegacyId = legacyId };
        code.Change(name, vatKey);
        return code;
    }

    /// <summary>Ändert die Angaben des Codes.</summary>
    public void Change(string? name, string? vatKey)
    {
        Name = Limit(name, NameMaxLength, "finance.vat.name_too_long", "Die Bezeichnung");
        VatKey = Limit(vatKey, VatKeyMaxLength, "finance.vat.vat_key_too_long", "Der U-St.-Schlüssel");
    }

    /// <summary>Fügt einen Satz hinzu. Aktive Sätze eines Codes dürfen sich zeitlich nicht überschneiden.</summary>
    public VatRate AddRate(
        VatRateId id,
        string? label,
        string? vatKey,
        decimal percentage,
        DateOnly validFrom,
        DateOnly validTo,
        int? legacyId = null)
    {
        if (id.IsEmpty)
        {
            throw new ArgumentException("Die Id des MwSt.-Satzes darf nicht leer sein.", nameof(id));
        }

        if (_rates.Any(existing => existing.Id == id))
        {
            throw new BusinessRuleViolationException(
                "finance.vat.rate_duplicate",
                "Dieser MwSt.-Satz ist bereits vorhanden.");
        }

        var validity = new DateRange(validFrom, validTo);
        EnsureNoOverlap(validity, except: null);

        var entry = new VatRate(id, label, vatKey, percentage, validity, legacyId);
        _rates.Add(entry);
        return entry;
    }

    /// <summary>Ändert einen bestehenden, nicht gelöschten Satz.</summary>
    public void ChangeRate(
        VatRateId rateId,
        string? label,
        string? vatKey,
        decimal percentage,
        DateOnly validFrom,
        DateOnly validTo)
    {
        var entry = FindActiveRate(rateId);
        var validity = new DateRange(validFrom, validTo);
        EnsureNoOverlap(validity, except: rateId);
        entry.Change(label, vatKey, percentage, validity);
    }

    /// <summary>Löscht einen Satz. Er bleibt als Historie erhalten.</summary>
    public void RemoveRate(VatRateId rateId, DateTimeOffset removedAt, string removedBy)
    {
        FindActiveRate(rateId).MarkDeleted(removedAt, removedBy);
    }

    /// <summary>Löscht alle aktiven Sätze, z. B. wenn der Code selbst gelöscht wird.</summary>
    public void RemoveAllRates(DateTimeOffset removedAt, string removedBy)
    {
        foreach (var entry in _rates.Where(rate => !rate.IsDeleted))
        {
            entry.MarkDeleted(removedAt, removedBy);
        }
    }

    /// <summary>
    /// Liefert den am Stichtag gültigen Satz oder <c>null</c>, wenn kein Satz den
    /// Stichtag abdeckt. Weil sich aktive Sätze nicht überschneiden, ist das Ergebnis eindeutig.
    /// </summary>
    public VatRate? RateOn(DateOnly date) =>
        _rates.FirstOrDefault(rate => rate.IsValidOn(date));

    private VatRate FindActiveRate(VatRateId rateId) =>
        _rates.FirstOrDefault(rate => rate.Id == rateId && !rate.IsDeleted)
        ?? throw new BusinessRuleViolationException(
            "finance.vat.rate_not_found",
            "Der MwSt.-Satz wurde nicht gefunden oder ist bereits gelöscht.");

    private void EnsureNoOverlap(DateRange validity, VatRateId? except)
    {
        var conflict = _rates.FirstOrDefault(rate =>
            !rate.IsDeleted
            && (except is null || rate.Id != except.Value)
            && rate.Validity.Overlaps(validity));

        if (conflict is not null)
        {
            throw new BusinessRuleViolationException(
                "finance.vat.rate_period_overlap",
                $"Die Gültigkeit überschneidet sich mit dem Satz {conflict.Percentage:0.00} % vom {conflict.ValidFrom:dd.MM.yyyy} bis {conflict.ValidTo:dd.MM.yyyy}.");
        }
    }

    internal static string Limit(string? value, int maxLength, string rule, string fieldName)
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
