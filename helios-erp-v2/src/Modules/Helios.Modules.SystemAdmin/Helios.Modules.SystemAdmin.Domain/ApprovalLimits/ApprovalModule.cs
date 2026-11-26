namespace Helios.Modules.SystemAdmin.Domain.ApprovalLimits;

/// <summary>
/// Modul, für das eine Freigabegrenze gilt. Die Zahlen sind die Schlüssel des Altsystems
/// (<c>xst_SchemaTable.intSchemaTableID</c>) und bleiben erhalten.
/// </summary>
/// <remarks>
/// <para>
/// Das Altsystem bot in der Maske «Benutzerautorisierung» alle Zeilen von
/// <c>xst_SchemaTable</c> der Firma an, die einen Context-Namen tragen
/// (<c>xsp_SYST_GetSchemaTable.sql:35-37</c>). Ausgewertet wird die Grenze aber an genau einer
/// Stelle: in der Offerte, fest mit der Nummer 78
/// (<c>Quotation.resolved.xml:650-657</c>, <c>:887-894</c>, <c>:928-935</c>). Keine Prozedur
/// und keine andere Maske liest <c>tblUserAuditRole</c>. Eine Grenze für ein anderes Modul
/// hatte deshalb nie eine Wirkung.
/// </para>
/// <para>
/// Die Aufzählung enthält darum nur die Offerte. Kommt eine Freigabe für weitere Belege dazu,
/// wird sie hier mit der Nummer des Altsystems ergänzt (bekannt aus den Masken: 57 Auftrag,
/// 64 Auftragsausführung, 71 Dossier).
/// </para>
/// </remarks>
public enum ApprovalModule
{
    /// <summary>Offerte (Altsystem: <c>intSchemaTableID</c> = 78).</summary>
    Quotation = 78,
}

/// <summary>Hilfen zur Aufzählung <see cref="ApprovalModule"/>.</summary>
public static class ApprovalModules
{
    /// <summary>Alle Module, für die sich eine Freigabegrenze erfassen lässt.</summary>
    public static IReadOnlyList<ApprovalModule> All { get; } = [ApprovalModule.Quotation];

    /// <summary>Die Zahl ist die Nummer eines bekannten Moduls.</summary>
    public static bool IsDefined(int value) => All.Any(module => (int)module == value);

    /// <summary>Der Wert ist ein bekanntes Modul (ein beliebig umgewandelter <c>int</c> ist es nicht).</summary>
    public static bool IsDefined(ApprovalModule module) => All.Contains(module);
}
