using Helios.Modules.SystemAdmin.Domain.Identity;
using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.SystemAdmin.Domain.Departments;

/// <summary>
/// Sparte eines Bereichs (Altsystem: <c>tblCompanyDepartmentBranch</c>), z. B. «Umzug Inland».
/// </summary>
/// <remarks>
/// <para>
/// Die Nummer der Sparte geht im Altsystem in die Rechnungsnummer
/// (<c>usp_INVO_NO_GetInvoiceNo</c>) und zweistellig in die Projektnummer
/// (<c>usp_PROJ_NO_GetProjectNo</c>) ein; der Name steht auf Offerte und Auftrag.
/// </para>
/// <para>
/// Gelöschte Sparten bleiben erhalten (Altsystem: <c>dbStatus = 'D'</c>): Projekte, Aufträge
/// und Rechnungen verweisen weiterhin darauf.
/// </para>
/// </remarks>
public sealed class DepartmentBranch : Entity<DepartmentBranchId>, IAuditable, IAuditStamp
{
    public const int NameMaxLength = 255;
    public const int NotesMaxLength = 4000;

    internal DepartmentBranch(DepartmentBranchId id, int number, string? name, string? notes, int? legacyId)
        : base(id)
    {
        LegacyId = legacyId;
        Name = string.Empty;
        Notes = string.Empty;
        Change(number, name, notes);
    }

    private DepartmentBranch()
    {
        Name = string.Empty;
        Notes = string.Empty;
    }

    /// <summary>Nummer der Sparte (Altsystem <c>intDepBraNumber</c>); Teil der Rechnungs- und der Projektnummer.</summary>
    public int Number { get; private set; }

    public string Name { get; private set; }

    /// <summary>Bemerkungen; nur in der Maske sichtbar.</summary>
    public string Notes { get; private set; }

    public bool IsDeleted { get; private set; }

    public DateTimeOffset? DeletedAt { get; private set; }

    public string? DeletedBy { get; private set; }

    /// <summary>Schlüssel im Altsystem (<c>tblCompanyDepartmentBranch.intCompDepBraID</c>), nur für migrierte Zeilen.</summary>
    public int? LegacyId { get; private set; }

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

    internal void Change(int number, string? name, string? notes)
    {
        // Zuerst alles prüfen, dann zuweisen: Eine abgelehnte Änderung lässt die Sparte unberührt.
        DepartmentChecks.NumberNotNegative(number, "systemadmin.department.branch_number_negative", "Die Nummer der Sparte");
        var checkedName = Text.Limit(name, NameMaxLength, "systemadmin.department.branch_name_too_long", "Der Name der Sparte");
        var checkedNotes = Text.Limit(notes, NotesMaxLength, "systemadmin.department.branch_notes_too_long", "Die Bemerkungen der Sparte");

        Number = number;
        Name = checkedName;
        Notes = checkedNotes;
    }

    internal void MarkDeleted(DateTimeOffset deletedAt, string deletedBy)
    {
        IsDeleted = true;
        DeletedAt = deletedAt;
        DeletedBy = deletedBy;
    }
}

/// <summary>
/// Standort eines Bereichs (Altsystem: <c>tblCompanyDepartmentLocation</c>, seit 2018), z. B. ein
/// Depot. Die Disposition ordnet Einsätze einem Standort zu und druckt dessen Namen.
/// </summary>
/// <remarks>
/// Gelöschte Standorte bleiben erhalten (Altsystem: <c>dbStatus = 'D'</c>): Einsätze verweisen
/// weiterhin darauf.
/// </remarks>
public sealed class DepartmentLocation : Entity<DepartmentLocationId>, IAuditable, IAuditStamp
{
    public const int NameMaxLength = 255;
    public const int AbbreviationMaxLength = 50;
    public const int NotesMaxLength = 4000;

    internal DepartmentLocation(DepartmentLocationId id, int number, string? abbreviation, string? name, string? notes, int? legacyId)
        : base(id)
    {
        LegacyId = legacyId;
        Abbreviation = string.Empty;
        Name = string.Empty;
        Notes = string.Empty;
        Change(number, abbreviation, name, notes);
    }

    private DepartmentLocation()
    {
        Abbreviation = string.Empty;
        Name = string.Empty;
        Notes = string.Empty;
    }

    /// <summary>Nummer des Standorts (Altsystem <c>intLocationNumber</c>); bestimmt die Reihenfolge.</summary>
    public int Number { get; private set; }

    public string Abbreviation { get; private set; }

    public string Name { get; private set; }

    /// <summary>Bemerkungen; nur in der Maske sichtbar.</summary>
    public string Notes { get; private set; }

    public bool IsDeleted { get; private set; }

    public DateTimeOffset? DeletedAt { get; private set; }

    public string? DeletedBy { get; private set; }

    /// <summary>Schlüssel im Altsystem (<c>tblCompanyDepartmentLocation.intCompDepLocID</c>), nur für migrierte Zeilen.</summary>
    public int? LegacyId { get; private set; }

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

    internal void Change(int number, string? abbreviation, string? name, string? notes)
    {
        // Zuerst alles prüfen, dann zuweisen: Eine abgelehnte Änderung lässt den Standort unberührt.
        DepartmentChecks.NumberNotNegative(number, "systemadmin.department.location_number_negative", "Die Nummer des Standorts");
        var checkedAbbreviation = Text.Limit(abbreviation, AbbreviationMaxLength, "systemadmin.department.location_abbreviation_too_long", "Die Abkürzung des Standorts");
        var checkedName = Text.Limit(name, NameMaxLength, "systemadmin.department.location_name_too_long", "Der Name des Standorts");
        var checkedNotes = Text.Limit(notes, NotesMaxLength, "systemadmin.department.location_notes_too_long", "Die Bemerkungen des Standorts");

        Number = number;
        Abbreviation = checkedAbbreviation;
        Name = checkedName;
        Notes = checkedNotes;
    }

    internal void MarkDeleted(DateTimeOffset deletedAt, string deletedBy)
    {
        IsDeleted = true;
        DeletedAt = deletedAt;
        DeletedBy = deletedBy;
    }
}

internal static class DepartmentChecks
{
    /// <summary>Nummern sind wie im Altsystem ganze Zahlen ab 0 (Validator <c>Integer.Min0</c>).</summary>
    public static void NumberNotNegative(int number, string rule, string what)
    {
        if (number < 0)
        {
            throw new BusinessRuleViolationException(rule, $"{what} darf nicht negativ sein.");
        }
    }
}
