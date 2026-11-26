using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Quotation.Domain.CalculationTemplates;

/// <summary>
/// Kalkulationsschema der Stammdaten: eine benannte Liste von Kostenzeilen, aus der die Offerte
/// die Kalkulation eines Verkehrsträgers anlegt.
/// </summary>
/// <remarks>
/// <para>
/// Altsystem: <c>tblCalculation</c> (Schema) mit <c>tblCalculationDetail</c> (Zeilen), gepflegt
/// in der Maske «Kalkulationsschema» (Context <c>CalculationTemplate</c>). Die Offerte bietet je
/// Verkehrsträger die Schemas an, deren Verkehrsträger 0 ist oder dem des Verkehrsträgers
/// entspricht, und legt mit «Hinzufügen» die Zeilen an (<c>usp_QUOT_NewQuotationCalculation</c>;
/// hier <see cref="QuotationCalculationPlan"/>).
/// </para>
/// <para>
/// Der Verkehrsträger ist die Nummer eines Werts des Typs «Verkehrsträger» (Gruppenschlüssel
/// <see cref="CarrierTypeGroupKey"/>) aus dem Modul Systemverwaltung; 0 heisst «für alle».
/// </para>
/// </remarks>
public sealed class CalculationTemplate : AuditableEntity<CalculationTemplateId>
{
    public const int NameMaxLength = 200;

    /// <summary>Gruppenschlüssel des Typs «Verkehrsträger» (Altsystem <c>tblTypeMaster.intTypeID</c> 1240).</summary>
    public const int CarrierTypeGroupKey = 1240;

    /// <summary>Verkehrsträger «für alle» (Altsystem <c>intCarrierType = 0</c>).</summary>
    public const int AllCarrierTypes = 0;

    private readonly List<CalculationTemplateLine> _lines = [];

    private CalculationTemplate(CalculationTemplateId id)
        : base(id)
    {
    }

    private CalculationTemplate()
    {
    }

    /// <summary>Bezeichnung des Schemas (Altsystem <c>strDescription</c>).</summary>
    public string Name { get; private set; } = string.Empty;

    /// <summary>
    /// Nummer des Verkehrsträgers (Wert des Typs <see cref="CarrierTypeGroupKey"/>) oder
    /// <see cref="AllCarrierTypes"/> (Altsystem <c>intCarrierType</c>).
    /// </summary>
    public int CarrierTypeNumber { get; private set; }

    /// <summary>
    /// Zähler der Änderungen am Schema samt Zeilen. Er sorgt dafür, dass auch eine Änderung nur
    /// an einer Zeile die Zeile des Schemas und damit dessen Versionsmarke ändert.
    /// </summary>
    public int Revision { get; private set; }

    /// <summary>Schlüssel im Altsystem (<c>tblCalculation.intCalculationID</c>), nur für migrierte Zeilen.</summary>
    public int? LegacyId { get; private set; }

    /// <summary>Die geladenen Zeilen samt jenen, die in dieser Sitzung gelöscht wurden.</summary>
    public IReadOnlyCollection<CalculationTemplateLine> Lines => _lines.AsReadOnly();

    /// <summary>
    /// Die nicht gelöschten Zeilen in der Reihenfolge des Schemas: nach Sortierung; bei gleicher
    /// Sortierung zuerst die übernommenen Zeilen nach alter Nummer, dann nach Id. Das Altsystem
    /// legt die Reihenfolge bei gleicher Sortierung nicht fest.
    /// </summary>
    public IEnumerable<CalculationTemplateLine> ActiveLines => _lines
        .Where(line => !line.IsDeleted)
        .OrderBy(line => line.SortOrder)
        .ThenBy(line => line.LegacyId ?? int.MaxValue)
        .ThenBy(line => line.Id.Value);

    /// <summary>
    /// Legt ein Schema an. Eine leere Bezeichnung ist hier zulässig, damit Altdaten unverändert
    /// übernommen werden können; die Anwendungsfälle verlangen sie als Pflichtfeld.
    /// </summary>
    public static CalculationTemplate Create(CalculationTemplateId id, string? name, int carrierTypeNumber, int? legacyId = null)
    {
        if (id.IsEmpty)
        {
            throw new ArgumentException("Die Id des Kalkulationsschemas darf nicht leer sein.", nameof(id));
        }

        var template = new CalculationTemplate(id) { LegacyId = legacyId };
        template.Apply(name, carrierTypeNumber);
        return template;
    }

    /// <summary>Ändert Bezeichnung und Verkehrsträger.</summary>
    public void Change(string? name, int carrierTypeNumber)
    {
        Apply(name, carrierTypeNumber);
        Revision++;
    }

    /// <summary>Fügt eine Zeile hinzu.</summary>
    /// <param name="id">Id der neuen Zeile.</param>
    /// <param name="data">Angaben der Zeile.</param>
    /// <param name="legacyId">Schlüssel im Altsystem, nur bei der Datenübernahme.</param>
    public CalculationTemplateLine AddLine(CalculationTemplateLineId id, CalculationTemplateLineData data, int? legacyId = null)
    {
        if (id.IsEmpty)
        {
            throw new ArgumentException("Die Id der Zeile darf nicht leer sein.", nameof(id));
        }

        if (_lines.Any(existing => existing.Id == id))
        {
            throw new BusinessRuleViolationException(
                "quotation.calculation_template.line_duplicate",
                "Diese Zeile ist bereits vorhanden.");
        }

        var line = new CalculationTemplateLine(id, data, legacyId);
        _lines.Add(line);
        Revision++;
        return line;
    }

    /// <summary>Ändert eine nicht gelöschte Zeile.</summary>
    public void ChangeLine(CalculationTemplateLineId lineId, CalculationTemplateLineData data)
    {
        FindActiveLine(lineId).Change(data);
        Revision++;
    }

    /// <summary>Löscht eine Zeile. Sie bleibt als Historie erhalten.</summary>
    public void RemoveLine(CalculationTemplateLineId lineId, DateTimeOffset removedAt, string removedBy)
    {
        FindActiveLine(lineId).MarkDeleted(removedAt, removedBy);
        Revision++;
    }

    /// <summary>Löscht alle Zeilen, z. B. wenn das Schema selbst gelöscht wird.</summary>
    public void RemoveAllLines(DateTimeOffset removedAt, string removedBy)
    {
        foreach (var line in _lines.Where(line => !line.IsDeleted))
        {
            line.MarkDeleted(removedAt, removedBy);
        }

        Revision++;
    }

    /// <summary>
    /// Das Schema gilt für einen Verkehrsträger, wenn es «für alle» gilt oder dessen Nummer
    /// trägt (Altsystem: Filter der Auswahlliste «Kalkulationsschema» in der Offerte).
    /// </summary>
    public bool AppliesTo(int carrierTypeNumber) =>
        CarrierTypeNumber == AllCarrierTypes || CarrierTypeNumber == carrierTypeNumber;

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

    private void Apply(string? name, int carrierTypeNumber)
    {
        // Zuerst alles prüfen, dann zuweisen: Eine abgelehnte Änderung lässt das Schema unberührt.
        var checkedName = Limit(name, NameMaxLength, "quotation.calculation_template.name_too_long", "Die Bezeichnung");
        if (carrierTypeNumber < 0)
        {
            throw new BusinessRuleViolationException(
                "quotation.calculation_template.carrier_type_invalid",
                "Der Verkehrsträger ist ungültig.");
        }

        Name = checkedName;
        CarrierTypeNumber = carrierTypeNumber;
    }

    private CalculationTemplateLine FindActiveLine(CalculationTemplateLineId lineId) =>
        _lines.FirstOrDefault(line => line.Id == lineId && !line.IsDeleted)
        ?? throw new BusinessRuleViolationException(
            "quotation.calculation_template.line_not_found",
            "Die Zeile wurde nicht gefunden oder ist bereits gelöscht.");
}
