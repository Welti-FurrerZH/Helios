using Helios.Modules.Warehouse.Domain.Wms.Devices.Rules;
using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Warehouse.Domain.Wms.Devices;

/// <summary>
/// Artikelnummer-Regel der Scanner-App (Tabelle <c>wms_barcode_rules</c>; Entwurf «Scanner-App» 3.3, WR-S12). Ersetzt
/// die fest codierten Kennungen <c>ima</c>, <c>uzh</c>, <c>87</c>, <c>71</c> (<c>AddViewModel.cs:297-328</c>).
/// Lagerkunde leer = gilt für alle (F-S5). Gelöscht wird weich.
/// </summary>
/// <remarks>
/// Versionsmarke wie bei <see cref="ScanDraft"/>: <see cref="AggregateRoot{TId}.Version"/> liegt auf der Systemspalte
/// <c>xmin</c> und ändert sich mit jedem Speichern. Ändern und Löschen in der Maske «Handscanner» nennen die Marke des
/// gelesenen Stands; weicht sie ab, gilt die Regel als inzwischen geändert (Abgleich T3, S5 P5: sonst gewänne der
/// letzte Schreiber).
/// </remarks>
public sealed class BarcodeRule : AuditableEntity<Guid>
{
    /// <summary>Länge des Musters.</summary>
    public const int PatternMaxLength = 50;

    /// <summary>Länge der Beschreibung.</summary>
    public const int NoteMaxLength = 200;

    /// <summary>Grösste Reihenfolge.</summary>
    public const int MaxSortOrder = 9999;

    private BarcodeRule(Guid id)
        : base(id)
    {
        Pattern = string.Empty;
        Note = string.Empty;
    }

    private BarcodeRule()
    {
        Pattern = string.Empty;
        Note = string.Empty;
    }

    /// <summary>Lagerkunde (<c>wms_clients</c>); leer = alle.</summary>
    public Guid? ClientId { get; private set; }

    /// <summary>Prüfreihenfolge.</summary>
    public int SortOrder { get; private set; }

    public BarcodeMatchKind MatchKind { get; private set; }

    /// <summary>Muster, z. B. <c>ima</c> oder <c>87</c>.</summary>
    public string Pattern { get; private set; }

    public BarcodeTransform Transform { get; private set; }

    public bool IsActive { get; private set; }

    /// <summary>Beschreibung, z. B. Etikettentyp.</summary>
    public string Note { get; private set; }

    public static BarcodeRule Create(
        Guid id,
        Guid? clientId,
        int sortOrder,
        BarcodeMatchKind kind,
        string pattern,
        BarcodeTransform transform,
        string note)
    {
        if (id == Guid.Empty)
        {
            throw new BusinessRuleViolationException(ScanRuleNames.RuleKindInvalid, "Die Regel braucht eine Id.");
        }

        var rule = new BarcodeRule(id);
        rule.Apply(clientId, sortOrder, kind, pattern, transform, true, note);
        return rule;
    }

    public void Change(
        Guid? clientId,
        int sortOrder,
        BarcodeMatchKind kind,
        string pattern,
        BarcodeTransform transform,
        bool isActive,
        string note) =>
        Apply(clientId, sortOrder, kind, pattern, transform, isActive, note);

    /// <summary>Daten für die Erkennung.</summary>
    public BarcodeRuleData ToData() => new(Id, ClientId, SortOrder, MatchKind, Pattern, Transform);

    private void Apply(
        Guid? clientId,
        int sortOrder,
        BarcodeMatchKind kind,
        string pattern,
        BarcodeTransform transform,
        bool isActive,
        string note)
    {
        var text = (pattern ?? string.Empty).Trim();
        if (text.Length == 0 || text.Length > PatternMaxLength)
        {
            throw new BusinessRuleViolationException(
                ScanRuleNames.RulePatternInvalid, $"Das Muster ist leer oder länger als {PatternMaxLength} Zeichen.");
        }

        if (!Enum.IsDefined(kind) || !Enum.IsDefined(transform))
        {
            throw new BusinessRuleViolationException(ScanRuleNames.RuleKindInvalid, "Prüfart oder Umformung ist unbekannt.");
        }

        if (sortOrder is < 0 or > MaxSortOrder)
        {
            throw new BusinessRuleViolationException(
                ScanRuleNames.RuleSortOrderInvalid, $"Die Reihenfolge muss zwischen 0 und {MaxSortOrder} liegen.");
        }

        var description = (note ?? string.Empty).Trim();
        if (description.Length > NoteMaxLength)
        {
            throw new BusinessRuleViolationException(
                ScanRuleNames.RuleNoteTooLong, $"Die Beschreibung ist länger als {NoteMaxLength} Zeichen.");
        }

        ClientId = clientId == Guid.Empty ? null : clientId;
        SortOrder = sortOrder;
        MatchKind = kind;
        Pattern = text;
        Transform = transform;
        IsActive = isActive;
        Note = description;
    }
}
