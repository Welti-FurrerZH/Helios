using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Project.Domain.Dossiers;

/// <summary>Kopf eines neuen Dossiers, wie ihn «Dossier aktivieren» speichert (Entwurf 3.2, R-01).</summary>
/// <param name="DepartmentId">Bereich (Modul Systemverwaltung).</param>
/// <param name="BranchId">Sparte des Bereichs.</param>
/// <param name="CustomerId">Kunde (Modul Kunden).</param>
/// <param name="CustomerName">Name des Kunden als Anzeigekopie; wird auf <see cref="Dossier.CustomerNameMaxLength"/> Zeichen gekürzt.</param>
/// <param name="CustomerNumber">Kundennummer als Anzeigekopie.</param>
/// <param name="Name1">Bezeichnung, Zeile 1 (Pflicht).</param>
/// <param name="Name2">Bezeichnung, Zeile 2.</param>
/// <param name="Name3">Bezeichnung, Zeile 3.</param>
/// <param name="OrderDate">Bestelldatum; bestimmt Jahr und Monat der Nummer.</param>
/// <param name="ResponsibleUserId">Sachbearbeiter.</param>
/// <param name="ConsultantUserId">Berater/Vermittler.</param>
/// <param name="SalesUserId">Verkäufer.</param>
/// <param name="QuotationId">Offerte (Modul Offerten); nach dem Anlegen fest.</param>
/// <param name="QuotationNumber">Nummer der Offerte als Anzeigekopie.</param>
public sealed record DossierHeader(
    Guid DepartmentId,
    Guid BranchId,
    Guid CustomerId,
    string CustomerName,
    int CustomerNumber,
    string Name1,
    string? Name2,
    string? Name3,
    DateOnly OrderDate,
    Guid ResponsibleUserId,
    Guid ConsultantUserId,
    Guid SalesUserId,
    Guid? QuotationId,
    string? QuotationNumber);

/// <summary>
/// Ein Dossier, wie die Datenübernahme es aus <c>tblProject</c> liest (Entwurf 7). Leere
/// Pflichtfelder sind hier zulässig: Altdaten tragen sie.
/// </summary>
/// <param name="Number">Dossiernummer; <c>null</c> für 0 oder leer im Altsystem.</param>
/// <param name="IsNumberAmbiguous">Zweites und jedes weitere Dossier mit derselben Nummer.</param>
/// <param name="CreatedOn">«Erstellungsdatum» (<c>dtmDateFrom</c>); ohne Angabe der Tag der Übernahme.</param>
/// <param name="ClosingDate">«Abschlussdatum» (<c>dtmFirstWorkingDate</c>); 01.01.1900 kommt als <c>null</c>.</param>
/// <param name="QuotationLegacyId">Alte Nummer der Offerte (<c>intQuotationID</c>), bis die Offerten übernommen sind.</param>
/// <param name="LegacyId">Schlüssel im Altsystem (<c>intProjectID</c>).</param>
public sealed record DossierImportData(
    long? Number,
    bool IsNumberAmbiguous,
    Guid DepartmentId,
    Guid? BranchId,
    Guid? CustomerId,
    string? CustomerName,
    int? CustomerNumber,
    string? Name1,
    string? Name2,
    string? Name3,
    DateOnly CreatedOn,
    DateOnly? OrderDate,
    DateOnly? ClosingDate,
    Guid? ResponsibleUserId,
    Guid? ConsultantUserId,
    Guid? SalesUserId,
    Guid? QuotationId,
    string? QuotationNumber,
    int? QuotationLegacyId,
    Guid? ChecklistId,
    bool IsActive,
    bool IsTransferred,
    bool IsWarehouseDossier,
    int LegacyId);

/// <summary>
/// Zustand eines Dossiers, berechnet aus «Aktiv» und Abschlussdatum (Entwurf 3.5). Gespeichert
/// wird er nicht (Geschäftskern-Vertrag 2.9, Entscheid 2).
/// </summary>
/// <remarks>Die Zahlenwerte gehen an die Oberfläche; sie dürfen sich nicht ändern.</remarks>
public enum DossierState
{
    /// <summary>«Dossier eröffnet»: aktiv, ohne Abschlussdatum.</summary>
    Open = 10,

    /// <summary>«Dossier eröffnet, Abschluss am …»: Abschlussdatum heute oder später.</summary>
    ClosingScheduled = 40,

    /// <summary>«Abgeschlossen am …»: Abschlussdatum vor heute.</summary>
    Closed = 50,

    /// <summary>«Inaktiv».</summary>
    Inactive = 90,
}

/// <summary>
/// Dossier (Altsystem: <c>tblProject</c>, Maske «Dossier», Kopfbalken «Dossierverwaltung»): die
/// Klammer um ein Vorhaben eines Kunden mit Kunde, Bereich, Sparte, drei Zuständigen,
/// Bestelldatum und eigener Nummer.
/// </summary>
/// <remarks>
/// <para>
/// Ein Dossier entsteht erst mit «Dossier aktivieren» (<see cref="Open"/>); vorher lebt es nur in
/// der Maske. Danach ist der Kopf gesperrt (R-07): Bestelldatum, Kunde, Bereich, Sparte, Offerte
/// und die drei Bezeichnungen ändern sich nicht mehr. Die drei Zuständigen ändert nur der
/// Administrator (<see cref="ChangeResponsibility"/>), «Aktiv» ebenso (<see cref="SetActive"/>).
/// </para>
/// <para>
/// Kunde, Bereich, Sparte, Benutzer, Offerte und Checkliste stehen nur als Id da, ohne
/// Fremdschlüssel (Entwurf 3.8). Von Kunde und Offerte führt das Dossier zusätzlich eine
/// Anzeigekopie für die eigene Liste und Suche; an andere Module geht sie nicht (Vertrag K-3).
/// </para>
/// <para>
/// Es gibt kein Statusfeld und keine Abschlussart (Vertrag 2.9): Der Zustand folgt aus
/// <see cref="IsActive"/> und <see cref="ClosingDate"/> (<see cref="StateOn"/>, <see cref="IsLockedOn"/>).
/// </para>
/// </remarks>
public sealed class Dossier : AuditableEntity<DossierId>
{
    /// <summary>Länge je Bezeichnungszeile; Abacus übernimmt 40 Zeichen (<c>utr_PROJ_InsUpdProject</c>).</summary>
    public const int NameMaxLength = 40;

    /// <summary>Länge der Anzeigekopie des Kundennamens.</summary>
    public const int CustomerNameMaxLength = 200;

    /// <summary>Länge der Anzeigekopie der Offertnummer.</summary>
    public const int QuotationNumberMaxLength = 50;

    private Dossier(DossierId id)
        : base(id)
    {
    }

    private Dossier()
    {
    }

    /// <summary>Dossiernummer (<see cref="DossierNumber"/>); nur bei Altdaten leer.</summary>
    public long? Number { get; private set; }

    /// <summary>Nur Übernahme: die Nummer kommt in den Altdaten mehrfach vor, dieses Dossier ist nicht das erste damit.</summary>
    public bool IsNumberAmbiguous { get; private set; }

    /// <summary>Bereich (Modul Systemverwaltung); immer gesetzt.</summary>
    public Guid DepartmentId { get; private set; }

    /// <summary>Sparte des Bereichs; nur bei Altdaten leer.</summary>
    public Guid? BranchId { get; private set; }

    /// <summary>Kunde (Modul Kunden); nur bei Altdaten leer.</summary>
    public Guid? CustomerId { get; private set; }

    /// <summary>Anzeigekopie des Kundennamens für Liste und Suche.</summary>
    public string CustomerName { get; private set; } = string.Empty;

    /// <summary>Anzeigekopie der Kundennummer.</summary>
    public int? CustomerNumber { get; private set; }

    /// <summary>Bezeichnung, Zeile 1.</summary>
    public string Name1 { get; private set; } = string.Empty;

    /// <summary>Bezeichnung, Zeile 2; leer = keine.</summary>
    public string Name2 { get; private set; } = string.Empty;

    /// <summary>Bezeichnung, Zeile 3; leer = keine.</summary>
    public string Name3 { get; private set; } = string.Empty;

    /// <summary>«Erstellungsdatum»: der Tag, an dem das Dossier aktiviert wurde.</summary>
    public DateOnly CreatedOn { get; private set; }

    /// <summary>«Bestelldatum»; bestimmt Jahr und Monat der Nummer. Nur bei Altdaten leer.</summary>
    public DateOnly? OrderDate { get; private set; }

    /// <summary>«Abschlussdatum»; leer = offen.</summary>
    public DateOnly? ClosingDate { get; private set; }

    /// <summary>Sachbearbeiter.</summary>
    public Guid? ResponsibleUserId { get; private set; }

    /// <summary>Berater/Vermittler.</summary>
    public Guid? ConsultantUserId { get; private set; }

    /// <summary>Verkäufer.</summary>
    public Guid? SalesUserId { get; private set; }

    /// <summary>Offerte (Modul Offerten); höchstens eine je Dossier (Vertrag 2.9, Entscheid 6).</summary>
    public Guid? QuotationId { get; private set; }

    /// <summary>Anzeigekopie der Offertnummer; leer ohne Offerte.</summary>
    public string QuotationNumber { get; private set; } = string.Empty;

    /// <summary>Nur Übernahme: alte Nummer der Offerte, bis die Offerten übernommen sind.</summary>
    public int? QuotationLegacyId { get; private set; }

    /// <summary>Dossier-Checkliste (gleiches Modul); leer = keine.</summary>
    public Guid? ChecklistId { get; private set; }

    /// <summary>«Aktiv». Ein inaktives Dossier sperrt Auftrags- und Rechnungsleiste (R-09).</summary>
    public bool IsActive { get; private set; }

    /// <summary>Altsystem <c>IsTransfered</c>: ohne Maske aufbewahrt; die Serienrechnung liest es.</summary>
    public bool IsTransferred { get; private set; }

    /// <summary>
    /// Monatsdossier des WMS («Lager Monatsdossier ‹Monat› ‹Jahr›», Altsystem <c>IsWMS</c>; WMS-Kern WR-55,
    /// A-WK-12). Gesetzt von <see cref="MarkAsWarehouseDossier"/> oder der Datenübernahme.
    /// </summary>
    public bool IsWarehouseDossier { get; private set; }

    /// <summary>Schlüssel im Altsystem (<c>tblProject.intProjectID</c>), nur für übernommene Zeilen.</summary>
    public int? LegacyId { get; private set; }

    /// <summary>
    /// «Dossier aktivieren»: legt das Dossier mit Nummer an (R-01, R-06). Erstellungsdatum ist
    /// <paramref name="today"/>, «Aktiv» ist gesetzt, ein Abschlussdatum gibt es nicht (F-03).
    /// </summary>
    /// <param name="number">Die vergebene Dossiernummer (<see cref="DossierNumber.Compose"/>).</param>
    /// <exception cref="BusinessRuleViolationException">Eine Pflichtangabe fehlt oder ist zu lang.</exception>
    public static Dossier Open(DossierId id, long number, DossierHeader header, DateOnly today)
    {
        ArgumentNullException.ThrowIfNull(header);
        EnsureId(id);

        if (number <= 0)
        {
            throw new BusinessRuleViolationException(DossierNumber.NumberInvalidRule, "Die Dossiernummer ist ungültig.");
        }

        Required(header.DepartmentId, "project.dossier.department_required", "Der Bereich ist erforderlich.");
        Required(header.BranchId, "project.dossier.branch_required", "Die Sparte ist erforderlich.");
        Required(header.ResponsibleUserId, "project.dossier.responsible_required", "Der Sachbearbeiter ist erforderlich.");
        Required(header.ConsultantUserId, "project.dossier.consultant_required", "Der Berater/Vermittler ist erforderlich.");
        Required(header.SalesUserId, "project.dossier.sales_required", "Der Verkäufer ist erforderlich.");
        Required(header.CustomerId, "project.dossier.customer_required", "Der Kunde ist erforderlich.");
        if (header.OrderDate == default)
        {
            throw new BusinessRuleViolationException("project.dossier.order_date_required", "Das Bestelldatum ist erforderlich.");
        }

        var name1 = NormalizeName(header.Name1);
        if (name1.Length == 0)
        {
            throw new BusinessRuleViolationException("project.dossier.name_required", "Die Bezeichnung (Zeile 1) ist erforderlich.");
        }

        if (header.QuotationId == Guid.Empty)
        {
            throw new BusinessRuleViolationException("project.dossier.quotation_invalid", "Die Offerte ist ungültig.");
        }

        var dossier = new Dossier(id)
        {
            Number = number,
            DepartmentId = header.DepartmentId,
            BranchId = header.BranchId,
            CustomerId = header.CustomerId,
            CustomerName = CustomerNameCopy(header.CustomerName),
            CustomerNumber = header.CustomerNumber,
            Name1 = CheckName(name1, 1),
            Name2 = CheckName(NormalizeName(header.Name2), 2),
            Name3 = CheckName(NormalizeName(header.Name3), 3),
            CreatedOn = today,
            OrderDate = header.OrderDate,
            ResponsibleUserId = header.ResponsibleUserId,
            ConsultantUserId = header.ConsultantUserId,
            SalesUserId = header.SalesUserId,
            QuotationId = header.QuotationId,
            QuotationNumber = header.QuotationId is null ? string.Empty : QuotationNumberCopy(header.QuotationNumber),
            IsActive = true,
        };

        return dossier;
    }

    /// <summary>
    /// Nur für die Datenübernahme: legt ein Dossier aus den Altdaten an, ohne die Pflichtangaben
    /// zu prüfen. Längen und Ids werden geprüft; ein unbekannter Bereich lässt die Zeile scheitern.
    /// </summary>
    public static Dossier Import(DossierId id, DossierImportData data)
    {
        ArgumentNullException.ThrowIfNull(data);
        EnsureId(id);
        Required(data.DepartmentId, "project.dossier.department_required", "Der Bereich ist erforderlich.");

        if (data.Number is <= 0)
        {
            throw new BusinessRuleViolationException(DossierNumber.NumberInvalidRule, "Die Dossiernummer ist ungültig.");
        }

        if (data.LegacyId <= 0)
        {
            throw new BusinessRuleViolationException("project.dossier.legacy_id_invalid", "Der Schlüssel des Altsystems ist ungültig.");
        }

        NotEmpty(data.BranchId, "project.dossier.branch_invalid", "Die Sparte ist ungültig.");
        NotEmpty(data.CustomerId, "project.dossier.customer_invalid", "Der Kunde ist ungültig.");
        NotEmpty(data.ResponsibleUserId, "project.dossier.responsible_invalid", "Der Sachbearbeiter ist ungültig.");
        NotEmpty(data.ConsultantUserId, "project.dossier.consultant_invalid", "Der Berater/Vermittler ist ungültig.");
        NotEmpty(data.SalesUserId, "project.dossier.sales_invalid", "Der Verkäufer ist ungültig.");
        NotEmpty(data.QuotationId, "project.dossier.quotation_invalid", "Die Offerte ist ungültig.");
        NotEmpty(data.ChecklistId, "project.dossier.checklist_invalid", "Die Checkliste ist ungültig.");

        return new Dossier(id)
        {
            Number = data.Number,
            IsNumberAmbiguous = data.Number is not null && data.IsNumberAmbiguous,
            DepartmentId = data.DepartmentId,
            BranchId = data.BranchId,
            CustomerId = data.CustomerId,
            CustomerName = CustomerNameCopy(data.CustomerName),
            CustomerNumber = data.CustomerNumber,
            Name1 = CheckName(NormalizeName(data.Name1), 1),
            Name2 = CheckName(NormalizeName(data.Name2), 2),
            Name3 = CheckName(NormalizeName(data.Name3), 3),
            CreatedOn = data.CreatedOn,
            OrderDate = data.OrderDate,
            ClosingDate = data.ClosingDate,
            ResponsibleUserId = data.ResponsibleUserId,
            ConsultantUserId = data.ConsultantUserId,
            SalesUserId = data.SalesUserId,
            QuotationId = data.QuotationId,
            QuotationNumber = QuotationNumberCopy(data.QuotationNumber),
            QuotationLegacyId = data.QuotationLegacyId,
            ChecklistId = data.ChecklistId,
            IsActive = data.IsActive,
            IsTransferred = data.IsTransferred,
            IsWarehouseDossier = data.IsWarehouseDossier,
            LegacyId = data.LegacyId,
        };
    }

    /// <summary>«Zuständigkeit ändern» (R-08): setzt die drei Zuständigen neu; alle drei sind Pflicht.</summary>
    public void ChangeResponsibility(Guid responsibleUserId, Guid consultantUserId, Guid salesUserId)
    {
        Required(responsibleUserId, "project.dossier.responsible_required", "Der Sachbearbeiter ist erforderlich.");
        Required(consultantUserId, "project.dossier.consultant_required", "Der Berater/Vermittler ist erforderlich.");
        Required(salesUserId, "project.dossier.sales_required", "Der Verkäufer ist erforderlich.");

        ResponsibleUserId = responsibleUserId;
        ConsultantUserId = consultantUserId;
        SalesUserId = salesUserId;
    }

    /// <summary>«Aktiv» setzen oder löschen (R-09); wer das darf, prüft der Befehl.</summary>
    public void SetActive(bool isActive)
    {
        IsActive = isActive;
    }

    /// <summary>
    /// Setzt die Dossier-Checkliste; <c>null</c> = keine. Ruft das Paket «Checkliste und Schritte»
    /// auf, das auch die Regeln R-10 und R-11 und die Schritte verantwortet.
    /// </summary>
    public void AssignChecklist(Guid? checklistId)
    {
        NotEmpty(checklistId, "project.dossier.checklist_invalid", "Die Checkliste ist ungültig.");
        ChecklistId = checklistId;
    }

    /// <summary>
    /// Setzt, ändert oder entfernt das Abschlussdatum (<c>null</c> = wieder offen). Ruft das Paket
    /// «Abschluss» auf, das die Regeln R-26 bis R-29 verantwortet.
    /// </summary>
    public void SetClosingDate(DateOnly? closingDate)
    {
        if (closingDate == default(DateOnly))
        {
            throw new BusinessRuleViolationException("project.dossier.closing_date_invalid", "Das Abschlussdatum ist ungültig.");
        }

        ClosingDate = closingDate;
    }

    /// <summary>
    /// Kennzeichnet das Dossier als Monatsdossier des WMS (WMS-Kern WR-55): Das WMS legt Lageraufträge
    /// ohne gewähltes Dossier in das Monatsdossier des Kunden. Wiederholbar; zurücksetzen lässt es sich
    /// nicht.
    /// </summary>
    public void MarkAsWarehouseDossier()
    {
        IsWarehouseDossier = true;
    }

    /// <summary>Frischt die Anzeigekopie des Kunden auf (Name und Kundennummer).</summary>
    public void RefreshCustomerCopy(string name, int number)
    {
        CustomerName = CustomerNameCopy(name);
        CustomerNumber = number;
    }

    /// <summary>
    /// Nur für die Datenübernahme (<c>dossier-links</c>): trägt die Offerte nach, auf die die alte
    /// Nummer zeigt. Wiederholbar; eine andere Offerte als die bereits eingetragene ist ein Fehler.
    /// </summary>
    public void LinkQuotation(Guid quotationId, string number)
    {
        Required(quotationId, "project.dossier.quotation_invalid", "Die Offerte ist ungültig.");
        if (QuotationId is { } current && current != quotationId)
        {
            throw new BusinessRuleViolationException(
                "project.dossier.quotation_already_linked",
                "Das Dossier führt bereits eine andere Offerte; ein Dossier trägt höchstens eine.");
        }

        QuotationId = quotationId;
        QuotationNumber = QuotationNumberCopy(number);
    }

    /// <summary>Zustand am Tag <paramref name="today"/> (Entwurf 3.5).</summary>
    public DossierState StateOn(DateOnly today) => StateOf(IsActive, ClosingDate, today);

    /// <summary>
    /// Gesperrt: inaktiv oder Abschlussdatum vor <paramref name="today"/> (eine Regel für alle
    /// Masken, Entwurf A-Dos-09; Vertrag 2.9 <c>IsLocked</c>).
    /// </summary>
    public bool IsLockedOn(DateOnly today) => !IsActive || !IsOpenOn(today);

    /// <summary>Offen im Sinn der Listen: Abschlussdatum leer oder nicht vor <paramref name="today"/>.</summary>
    public bool IsOpenOn(DateOnly today) => IsOpen(ClosingDate, today);

    /// <summary>Der Zustand aus «Aktiv» und Abschlussdatum, ohne Dossier (für Abfragen und Tests).</summary>
    public static DossierState StateOf(bool isActive, DateOnly? closingDate, DateOnly today)
    {
        if (!isActive)
        {
            return DossierState.Inactive;
        }

        if (closingDate is { } date)
        {
            return date < today ? DossierState.Closed : DossierState.ClosingScheduled;
        }

        return DossierState.Open;
    }

    /// <summary>Offen: Abschlussdatum leer oder nicht vor <paramref name="today"/>.</summary>
    public static bool IsOpen(DateOnly? closingDate, DateOnly today) => closingDate is null || closingDate >= today;

    /// <summary>Bezeichnung in gespeicherter Form: einzeilig, ohne Leerraum am Rand.</summary>
    public static string NormalizeName(string? name) =>
        string.Join(' ', (name ?? string.Empty).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    private static string CheckName(string name, int line)
    {
        if (name.Length > NameMaxLength)
        {
            throw new BusinessRuleViolationException(
                "project.dossier.name_too_long",
                $"Die Bezeichnung (Zeile {line}) darf höchstens {NameMaxLength} Zeichen lang sein.");
        }

        return name;
    }

    private static string CustomerNameCopy(string? name)
    {
        var normalized = NormalizeName(name);
        return normalized.Length <= CustomerNameMaxLength ? normalized : normalized[..CustomerNameMaxLength].TrimEnd();
    }

    private static string QuotationNumberCopy(string? number)
    {
        var trimmed = (number ?? string.Empty).Trim();
        if (trimmed.Length > QuotationNumberMaxLength)
        {
            throw new BusinessRuleViolationException(
                "project.dossier.quotation_number_too_long",
                $"Die Offertnummer darf höchstens {QuotationNumberMaxLength} Zeichen lang sein.");
        }

        return trimmed;
    }

    private static void EnsureId(DossierId id)
    {
        if (id.IsEmpty)
        {
            throw new ArgumentException("Die Id des Dossiers darf nicht leer sein.", nameof(id));
        }
    }

    private static void Required(Guid value, string rule, string message)
    {
        if (value == Guid.Empty)
        {
            throw new BusinessRuleViolationException(rule, message);
        }
    }

    private static void NotEmpty(Guid? value, string rule, string message)
    {
        if (value == Guid.Empty)
        {
            throw new BusinessRuleViolationException(rule, message);
        }
    }
}
