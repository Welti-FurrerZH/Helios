using Helios.Modules.SystemAdmin.Domain.Departments;
using Helios.Shared.Domain.ValueObjects;

namespace Helios.Modules.SystemAdmin.Application.Departments;

/// <summary>Die Texte eines Bereichs in einer Sprache («de», «fr», «it», «en»), ohne Rückfall auf Deutsch.</summary>
/// <param name="DocumentHeader">Adresse im Dokumentenkopf.</param>
/// <param name="Terms">AGB bzw. langer Hinweis auf Dokumenten.</param>
/// <param name="DocumentFooter">Fusszeile der Dokumente.</param>
/// <param name="PrintName">Bereichsname auf Dokumenten.</param>
/// <param name="City">Ortschaft auf Dokumenten.</param>
/// <param name="Remarks">Bemerkungen, gedruckt auf Rechnungen.</param>
public sealed record DepartmentTextsDto(
    string Language,
    string DocumentHeader,
    string Terms,
    string DocumentFooter,
    string PrintName,
    string City,
    string Remarks);

/// <summary>Sparte eines Bereichs.</summary>
/// <param name="LegacyId">Schlüssel im Altsystem (<c>intCompDepBraID</c>), nur für übernommene Sparten.</param>
/// <param name="Number">Nummer der Sparte; Teil der Rechnungs- und der Projektnummer.</param>
public sealed record DepartmentBranchDto(Guid Id, int? LegacyId, int Number, string Name, string Notes);

/// <summary>Standort eines Bereichs.</summary>
/// <param name="LegacyId">Schlüssel im Altsystem (<c>intCompDepLocID</c>), nur für übernommene Standorte.</param>
public sealed record DepartmentLocationDto(Guid Id, int? LegacyId, int Number, string Abbreviation, string Name, string Notes);

/// <summary>Bereich mit seinen nicht gelöschten Sparten und Standorten (je nach Nummer sortiert).</summary>
/// <param name="LegacyId">Schlüssel im Altsystem (<c>intCompDepID</c>), nur für übernommene Bereiche.</param>
/// <param name="Number">Nummer des Bereichs; Teil der Auftrags- und der Rechnungsnummer.</param>
/// <param name="Abbreviation">Abkürzung; Beginn der Offertnummer.</param>
/// <param name="PriceListLegacyId">
/// Preisliste als Schlüssel des Altsystems. Solange <see cref="PriceListId"/> fehlt, zeigt die
/// Maske damit, welche Preisliste das Altsystem führte; <c>null</c>, sobald ein Benutzer die
/// Preisliste geändert hat.
/// </param>
/// <param name="SavePath">Verzeichnis für gespeicherte Dokumente; im Altsystem zugleich der Exportpfad des Benutzers.</param>
/// <param name="Texts">Texte je Sprache, immer alle vier Sprachen in der Reihenfolge de, fr, it, en.</param>
/// <param name="Version">Versionsmarke; sie ändert sich auch bei einer Änderung an Sparten oder Standorten.</param>
public sealed record DepartmentDto(
    Guid Id,
    int? LegacyId,
    int Number,
    string Abbreviation,
    string Name,
    bool IsSchedulingDepartment,
    string Email,
    int? PriceListLegacyId,
    string DocumentPath,
    string TemplatePath,
    string SavePath,
    string FirstPageTray,
    string OtherPagesTray,
    string HighValueQuotationText,
    IReadOnlyList<DepartmentTextsDto> Texts,
    IReadOnlyList<DepartmentBranchDto> Branches,
    IReadOnlyList<DepartmentLocationDto> Locations,
    uint Version)
{
    /// <summary>Feld «Preisliste»: Id einer Preisliste der Maske «Artikelpreise»; <c>null</c> ohne Preisliste.</summary>
    public Guid? PriceListId { get; init; }
}

/// <summary>Sparte in einer Auswahlliste.</summary>
public sealed record DepartmentBranchOption(Guid Id, int? LegacyId, int Number, string Name, bool IsDeleted);

/// <summary>Standort in einer Auswahlliste.</summary>
public sealed record DepartmentLocationOption(Guid Id, int? LegacyId, int Number, string Abbreviation, string Name, bool IsDeleted);

/// <summary>Bereich in einer Auswahlliste anderer Masken, mit seinen Sparten und Standorten.</summary>
/// <param name="LegacyId">Schlüssel im Altsystem (<c>intCompDepID</c>), nur für übernommene Bereiche.</param>
/// <param name="IsDeleted">
/// Der Eintrag ist gelöscht. Er erscheint nur, wenn gelöschte Einträge ausdrücklich verlangt
/// sind, und dient dann dazu, einen alten Datensatz noch zu beschriften.
/// </param>
public sealed record DepartmentOption(
    Guid Id,
    int? LegacyId,
    int Number,
    string Abbreviation,
    string Name,
    bool IsSchedulingDepartment,
    bool IsDeleted,
    IReadOnlyList<DepartmentBranchOption> Branches,
    IReadOnlyList<DepartmentLocationOption> Locations)
{
    /// <summary>
    /// Preisliste des Bereichs: Id einer Preisliste der Maske «Artikelpreise»; <c>null</c> ohne
    /// Preisliste. Offerte und Auftrag fallen darauf zurück, wenn weder Beleg noch Kunde eine nennen.
    /// </summary>
    public Guid? PriceListId { get; init; }

    /// <summary>Dieselbe Preisliste als Schlüssel des Altsystems; gilt, solange <see cref="PriceListId"/> fehlt.</summary>
    public int? PriceListLegacyId { get; init; }
}

// ---------------------------------------------------------------------------
// Eingaben der Maske
// ---------------------------------------------------------------------------

/// <summary>Texte einer Sprache, wie die Maske sie sendet.</summary>
public sealed record DepartmentTextsInput(
    string? Language,
    string? DocumentHeader,
    string? Terms,
    string? DocumentFooter,
    string? PrintName,
    string? City,
    string? Remarks);

/// <summary>Sparte, wie die Maske sie sendet. Ohne <c>Id</c> wird sie angelegt, mit <c>Id</c> geändert.</summary>
public sealed record DepartmentBranchInput(Guid? Id, int Number, string? Name, string? Notes);

/// <summary>Standort, wie die Maske ihn sendet. Ohne <c>Id</c> wird er angelegt, mit <c>Id</c> geändert.</summary>
public sealed record DepartmentLocationInput(Guid? Id, int Number, string? Abbreviation, string? Name, string? Notes);

/// <summary>
/// Der ganze Inhalt der Maske «Bereich», wie im Altsystem in einem Zug gespeichert. Sparten und
/// Standorte, die beim Ändern fehlen, werden gelöscht; Sprachen, die fehlen, verlieren ihre Texte.
/// </summary>
public sealed record DepartmentInput(
    int Number,
    string? Abbreviation,
    string? Name,
    bool IsSchedulingDepartment,
    string? Email,
    int? PriceListLegacyId,
    string? DocumentPath,
    string? TemplatePath,
    string? SavePath,
    string? FirstPageTray,
    string? OtherPagesTray,
    string? HighValueQuotationText,
    IReadOnlyList<DepartmentTextsInput>? Texts,
    IReadOnlyList<DepartmentBranchInput>? Branches,
    IReadOnlyList<DepartmentLocationInput>? Locations)
{
    /// <summary>
    /// Feld «Preisliste»: Id einer Preisliste der Maske «Artikelpreise»; <c>null</c> ohne
    /// Preisliste. <c>PriceListLegacyId</c> gibt die Maske daneben unverändert zurück; ändert sich
    /// die Preisliste, entfällt der Schlüssel des Altsystems.
    /// </summary>
    public Guid? PriceListId { get; init; }
}

internal static class DepartmentMapping
{
    public static DepartmentDto ToDto(this Department department) =>
        new(
            department.Id.Value,
            department.LegacyId,
            department.Number,
            department.Abbreviation,
            department.Name,
            department.IsSchedulingDepartment,
            department.Email,
            department.PriceListLegacyId,
            department.DocumentPath,
            department.TemplatePath,
            department.SavePath,
            department.FirstPageTray,
            department.OtherPagesTray,
            department.HighValueQuotationText,
            LanguageCode.All.Select(language => ToDto(language, department.OwnTextsIn(language))).ToList(),
            department.ActiveBranches
                .OrderBy(branch => branch.Number)
                .ThenBy(branch => branch.Name, StringComparer.CurrentCultureIgnoreCase)
                .Select(branch => new DepartmentBranchDto(branch.Id.Value, branch.LegacyId, branch.Number, branch.Name, branch.Notes))
                .ToList(),
            department.ActiveLocations
                .OrderBy(location => location.Number)
                .ThenBy(location => location.Name, StringComparer.CurrentCultureIgnoreCase)
                .Select(location => new DepartmentLocationDto(
                    location.Id.Value,
                    location.LegacyId,
                    location.Number,
                    location.Abbreviation,
                    location.Name,
                    location.Notes))
                .ToList(),
            department.Version)
        {
            PriceListId = department.PriceListId,
        };

    public static DepartmentOption ToOption(this Department department, bool includeDeleted) =>
        new(
            department.Id.Value,
            department.LegacyId,
            department.Number,
            department.Abbreviation,
            department.Name,
            department.IsSchedulingDepartment,
            department.IsDeleted,
            department.Branches
                .Where(branch => includeDeleted || !branch.IsDeleted)
                .OrderBy(branch => branch.Number)
                .ThenBy(branch => branch.Name, StringComparer.CurrentCultureIgnoreCase)
                .Select(branch => new DepartmentBranchOption(branch.Id.Value, branch.LegacyId, branch.Number, branch.Name, branch.IsDeleted))
                .ToList(),
            department.Locations
                .Where(location => includeDeleted || !location.IsDeleted)
                .OrderBy(location => location.Number)
                .ThenBy(location => location.Name, StringComparer.CurrentCultureIgnoreCase)
                .Select(location => new DepartmentLocationOption(
                    location.Id.Value,
                    location.LegacyId,
                    location.Number,
                    location.Abbreviation,
                    location.Name,
                    location.IsDeleted))
                .ToList())
        {
            PriceListId = department.PriceListId,
            PriceListLegacyId = department.PriceListLegacyId,
        };

    public static DepartmentSettings ToSettings(this DepartmentInput input) =>
        new(
            input.Number,
            input.Abbreviation,
            input.Name,
            input.IsSchedulingDepartment,
            input.Email,
            input.PriceListLegacyId,
            input.DocumentPath,
            input.TemplatePath,
            input.SavePath,
            input.FirstPageTray,
            input.OtherPagesTray,
            input.HighValueQuotationText,
            input.PriceListId);

    /// <summary>Die Texte je Sprache. Die Sprachcodes hat der Validator bereits geprüft.</summary>
    public static IReadOnlyDictionary<LanguageCode, DepartmentTexts> ToTexts(this DepartmentInput input)
    {
        var texts = new Dictionary<LanguageCode, DepartmentTexts>();
        foreach (var entry in input.Texts ?? [])
        {
            texts[LanguageCode.Parse(entry.Language ?? string.Empty)] = new DepartmentTexts(
                entry.DocumentHeader ?? string.Empty,
                entry.Terms ?? string.Empty,
                entry.DocumentFooter ?? string.Empty,
                entry.PrintName ?? string.Empty,
                entry.City ?? string.Empty,
                entry.Remarks ?? string.Empty);
        }

        return texts;
    }

    private static DepartmentTextsDto ToDto(LanguageCode language, DepartmentTexts texts) =>
        new(language.Value, texts.DocumentHeader, texts.Terms, texts.DocumentFooter, texts.PrintName, texts.City, texts.Remarks);
}
