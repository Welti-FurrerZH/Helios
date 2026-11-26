using System.Globalization;
using Helios.Modules.Customer.Infrastructure.Persistence;
using Helios.Modules.Project.Domain.DossierOrders;
using Helios.Modules.Project.Domain.Dossiers;
using Helios.Modules.Project.Infrastructure.Persistence;
using Helios.Modules.Quotation.Infrastructure.Persistence;
using Helios.Modules.SystemAdmin.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Helios.LegacyImport;

/// <summary>
/// Übernimmt die Dossiers aus <c>tblProject</c> und ihre Verknüpfungen mit Aufträgen aus
/// <c>tblProjectDetail</c> (Befehl <c>dossiers</c>; Entwurf Dossier, Abschnitt 7; Vertrag 6, Welle 4:
/// nach «offers» bis «offer-calculations», vor «dossier-steps» und «orders»).
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>
/// Liest <c>&lt;Export-Ordner&gt;/tblProject.json</c> und <c>tblProjectDetail.json</c> in Blöcken; nie eine
/// Datenbank des Altsystems. Vorher übernommen sein müssen Bereiche und Sparten, Benutzer, Kunden und
/// Projektchecklisten; fehlt ein Kunde, ein Benutzer, eine Sparte oder eine Checkliste, entsteht das
/// Dossier ohne diesen Verweis (Bericht). Ohne bekannten Bereich schlägt die Zeile fehl.
/// </item>
/// <item>
/// Wiederholbar über <c>intProjectID</c> bzw. <c>intProjectDID</c>: Bereits übernommene, seither
/// unberührte Zeilen werden nachgeführt (Nummer und eingetragene Offerte bleiben); im neuen System
/// geänderte bleiben und stehen im Bericht. Im Altsystem gelöschte Dossiers und Verknüpfungen werden
/// nicht übernommen (Bericht); sind sie schon übernommen und unberührt, werden sie als gelöscht markiert.
/// </item>
/// <item>
/// Dossiernummer: 0 und leer ergeben keine Nummer. Kommt eine Nummer mehrfach vor, behält sie das
/// Dossier mit dem kleinsten Schlüssel regulär, die übrigen tragen sie als mehrdeutig
/// (<c>IsNumberAmbiguous</c>); der Bericht nennt alle mit ihren alten Schlüsseln.
/// </item>
/// <item>
/// Zustand (Register C-046, vorläufig): Dossiers mit Abschlussdatum werden mit dem Datum übernommen
/// und gelten als abgeschlossen; inaktive bleiben inaktiv und lesbar. <c>intOrderStatus</c> und
/// <c>intClosingType</c> werden nicht übernommen; der Bericht zählt sie und nennt Abweichungen.
/// </item>
/// <item>
/// Die Offerte wird eingetragen, wenn sie schon übernommen ist (Befehl «offers»); sonst bleibt die alte
/// Nummer (<c>QuotationLegacyId</c>) und «dossier-links» trägt sie nach. Die Aufträge der Verknüpfungen
/// (Typ 15) trägt immer «dossier-links» nach, denn «orders» läuft erst danach. Zeilen des Typs 10
/// (Offerte im Dossier) entfallen (D-Dos-03) und werden nur mit <c>tblProject.intQuotationID</c> verglichen.
/// </item>
/// </list>
/// </remarks>
public static class DossierImport
{
    public const string Command = "dossiers";

    public const string DossierFileName = "tblProject.json";

    public const string DetailFileName = "tblProjectDetail.json";

    /// <summary>Zeilen je Block.</summary>
    public const int BlockSize = 2000;

    /// <summary>So viele mehrfach vorkommende Dossiernummern nennt der Bericht einzeln.</summary>
    private const int MaxDuplicateLines = 500;

    public static Task<int> RunAsync(
        IServiceProvider services,
        string exportDirectory,
        Guid tenantId,
        bool dryRun,
        string? reportPath,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrWhiteSpace(exportDirectory);
        return DossierImportRunner.RunAsync(
            reportPath,
            () => ImportAsync(services, exportDirectory, tenantId, dryRun, cancellationToken),
            cancellationToken);
    }

    private static async Task<DossierImportReport> ImportAsync(
        IServiceProvider services,
        string exportDirectory,
        Guid tenantId,
        bool dryRun,
        CancellationToken cancellationToken)
    {
        OrderImportRunner.RequireTenant(tenantId);
        var dossierPath = OrderImportRunner.RequireFile(exportDirectory, DossierFileName);
        var detailPath = OrderImportRunner.RequireFile(exportDirectory, DetailFileName);

        var systemAdmin = services.GetRequiredService<SystemAdminDbContext>();
        var (legacyCompanyId, linked) = await OrderLegacyCompany.FindAsync(systemAdmin, tenantId, cancellationToken);
        var report = new DossierImportReport { Command = Command, DryRun = dryRun, LegacyCompanyId = legacyCompanyId };
        if (!linked)
        {
            report.Issues.Add($"An der Firma des Mandanten steht keine Firma des Altsystems; übernommen wird Firma {legacyCompanyId}.");
        }

        var departments = await OrderImportLookups.DepartmentsAsync(systemAdmin, tenantId, cancellationToken);
        if (departments.Departments.Count == 0)
        {
            throw new InvalidDataException("Im neuen System gibt es keine übernommenen Bereiche. Zuerst den Befehl «departments» ausführen.");
        }

        var context = services.GetRequiredService<ProjectDbContext>();
        var (checklists, _) = await DossierImportLookups.ChecklistsAsync(context, tenantId, cancellationToken);
        var targets = new DossierHeaderTargets(
            departments,
            await OrderImportLookups.UsersAsync(systemAdmin, cancellationToken),
            await DossierImportLookups.CustomersAsync(services.GetRequiredService<CustomerDbContext>(), tenantId, cancellationToken),
            checklists,
            await DossierImportLookups.OffersAsync(services.GetRequiredService<QuotationDbContext>(), tenantId, cancellationToken));
        if (targets.Checklists.Count == 0)
        {
            report.Issues.Add("Im neuen System gibt es keine übernommenen Projektchecklisten (Befehl «project-checklists»); Dossiers und Verknüpfungen entstehen ohne Checkliste.");
        }

        if (targets.Offers.Count == 0)
        {
            report.Issues.Add("Im neuen System gibt es noch keine übernommenen Offerten (Befehl «offers»); der Befehl «dossier-links» trägt sie später nach.");
        }

        var stored = await DossierImportLookups.DossiersAsync(context, tenantId, cancellationToken);
        var knownDossiers = DossierImportLookups.Known(stored);

        // Teil 1: Dossiers.
        var dossierRun = new OrderImportRun(tenantId, dryRun, legacyCompanyId, report.AddPart("tblProject"));
        var numbers = new DossierNumberBook(stored
            .Where(dossier => dossier.Number is not null && !dossier.IsDeleted && !dossier.IsNumberAmbiguous)
            .Select(dossier => (dossier.Number!.Value, dossier.LegacyId)));
        var headers = new DossierHeaderImporter(dossierRun, context, targets, numbers);
        var dossierTable = new OrderTableImport<LegacyDossierRow, Dossier>
        {
            Run = dossierRun,
            Context = context,
            IdColumn = DossierHeaderImporter.Column,
            FilePath = dossierPath,
            Parse = LegacyDossierRow.Parse,
            Known = knownDossiers,
            BlockSize = BlockSize,
            LoadExisting = (ids, token) =>
            {
                var wanted = ids.ToList();
                return context.Set<Dossier>()
                    .IgnoreQueryFilters()
                    .AsTracking()
                    .Where(dossier => dossier.TenantId == tenantId && dossier.LegacyId != null && wanted.Contains(dossier.LegacyId!.Value))
                    .ToListAsync(token);
            },
            LegacyIdOf = dossier => dossier.LegacyId!.Value,
            IdOf = dossier => dossier.Id.Value,
            Inspect = headers.Inspect,
            Create = headers.Create,
            Update = headers.Update,
        };

        await dossierTable.RunAsync(await dossierTable.ScanAsync(cancellationToken), cancellationToken);
        headers.Finish(MaxDuplicateLines);
        dossierRun.Finish();

        // Teil 2: Verknüpfungen mit Aufträgen (Typ 15); Typ 10 nur geprüft.
        var linkRun = new OrderImportRun(tenantId, dryRun, legacyCompanyId, report.AddPart("tblProjectDetail"));
        var knownLinks = (await DossierImportLookups.LinksAsync(context, tenantId, cancellationToken))
            .ToDictionary(entry => entry.Key, entry => entry.Value.Id);
        var links = new DossierLinkRowImporter(linkRun, targets.Checklists, knownDossiers, headers.Projects);
        var linkTable = new OrderTableImport<LegacyDossierDetailRow, DossierOrder>
        {
            Run = linkRun,
            Context = context,
            IdColumn = DossierLinkRowImporter.Column,
            FilePath = detailPath,
            Parse = LegacyDossierDetailRow.Parse,
            Known = knownLinks,
            BlockSize = BlockSize,
            LoadExisting = (ids, token) =>
            {
                var wanted = ids.ToList();
                return context.Set<DossierOrder>()
                    .IgnoreQueryFilters()
                    .AsTracking()
                    .Where(link => link.TenantId == tenantId && link.LegacyId != null && wanted.Contains(link.LegacyId!.Value))
                    .ToListAsync(token);
            },
            LegacyIdOf = link => link.LegacyId!.Value,
            IdOf = link => link.Id.Value,
            SkipReason = links.SkipReason,
            Inspect = links.Inspect,
            Create = links.Create,
            Update = links.Update,
        };

        await linkTable.RunAsync(await linkTable.ScanAsync(cancellationToken), cancellationToken);
        links.Finish();
        linkRun.Finish();
        return report;
    }
}

/// <summary>Datensätze anderer Module und der Checklisten, auf die ein Dossier verweist, nach ihrem alten Schlüssel.</summary>
internal sealed record DossierHeaderTargets(
    OrderDepartmentTargets Departments,
    IReadOnlyDictionary<int, Guid> Users,
    IReadOnlyDictionary<int, DossierCustomerTarget> Customers,
    IReadOnlyDictionary<int, DossierChecklistTarget> Checklists,
    IReadOnlyDictionary<int, DossierOfferTarget> Offers);

/// <summary>Was die Verknüpfungen von einem Dossier des Exports wissen müssen.</summary>
/// <param name="IsDeleted">Im Altsystem gelöscht.</param>
/// <param name="QuotationId"><c>intQuotationID</c>; 0 = keine Offerte.</param>
internal sealed record LegacyProjectInfo(bool IsDeleted, int QuotationId);

/// <summary>Anlegen und Nachführen der Dossiers aus <c>tblProject</c>.</summary>
internal sealed class DossierHeaderImporter(
    OrderImportRun run,
    ProjectDbContext context,
    DossierHeaderTargets targets,
    DossierNumberBook numbers)
{
    public const string Column = "intProjectID";

    /// <summary>
    /// Bleiben beim Nachführen, wie sie sind: die Nummer (der eindeutige Index hängt daran) und die
    /// Offerte (fest nach dem Anlegen, R-07; fehlt sie, trägt sie <see cref="Dossier.LinkQuotation"/> nach).
    /// </summary>
    private static readonly string[] KeptOnUpdate =
    [
        nameof(Dossier.Number),
        nameof(Dossier.IsNumberAmbiguous),
        nameof(Dossier.QuotationId),
        nameof(Dossier.QuotationNumber),
    ];

    private readonly OrderTextConverter _texts = new(run, Column);

    /// <summary>Die Dossiers der Firma im Export (auch gelöschte), für die Verknüpfungen.</summary>
    public Dictionary<int, LegacyProjectInfo> Projects { get; } = [];

    /// <summary>Erster Durchgang: Dossier vormerken, Nummer eines nicht gelöschten Dossiers vormerken.</summary>
    public void Inspect(LegacyDossierRow row)
    {
        Projects[row.Id] = new LegacyProjectInfo(row.IsDeleted, row.QuotationId);
        if (!row.IsDeleted && DossierLegacyMapping.Number(row.Number) is { } number)
        {
            numbers.NoteExport(row.Id, number);
        }
    }

    public OrderCreateResult<Dossier> Create(LegacyDossierRow row, Func<int, Guid?> sameTable)
    {
        _ = sameTable;
        if (row.DepartmentId <= 0)
        {
            run.Findings.Add("ohne Bereich (intCompDepID leer oder 0); nicht übernommen", Column, row.Id);
            return OrderCreate.Failed<Dossier>();
        }

        var departmentId = run.Reference(
            targets.Departments.Departments, row.DepartmentId, "intCompDepID", "Bereich", Column, row.Id, record: true, OrderImportRun.NotTaken);
        if (departmentId is null)
        {
            return OrderCreate.Failed<Dossier>();
        }

        var number = DossierLegacyMapping.Number(row.Number);
        var use = number is { } value ? numbers.UseOf(row.Id, value) : DossierNumberUse.Regular;
        var data = Build(row, departmentId.Value, number, use != DossierNumberUse.Regular, DateOnly.FromDateTime(run.Now.UtcDateTime), record: true);
        var dossier = Dossier.Import(DossierId.New(), data);

        // Ab hier kann nichts mehr scheitern: Nummer belegen und Befunde vermerken.
        if (number is { } used && use == DossierNumberUse.Regular)
        {
            numbers.UseRegular(row.Id, used);
        }

        NoteCreated(row, data, use);
        return OrderCreate.Done(dossier);
    }

    public bool Update(Dossier dossier, LegacyDossierRow row)
    {
        var departmentId = run.Reference(targets.Departments.Departments, row.DepartmentId, "intCompDepID", "Bereich", Column, row.Id, record: false);
        if (departmentId is null)
        {
            run.Report.Count("nicht nachgeführt: Bereich (intCompDepID) fehlt im neuen System");
            return false;
        }

        var data = Build(row, departmentId.Value, dossier.Number, dossier.IsNumberAmbiguous, dossier.CreatedOn, record: false);
        var excluded = new List<string>(KeptOnUpdate);
        if (dossier.QuotationId is not null && data.QuotationLegacyId != dossier.QuotationLegacyId)
        {
            excluded.Add(nameof(Dossier.QuotationLegacyId));
            run.Findings.Add("Offerte (intQuotationID) im Altsystem geändert, im neuen System bereits eingetragen; nicht nachgeführt", Column, row.Id);
        }

        // Neu gebildet und damit nach denselben Regeln geprüft wie bei der ersten Übernahme.
        var fresh = Dossier.Import(DossierId.New(), data);
        OfferEntitySync.CopyValues(context.Entry(dossier), fresh, excluded);
        if (dossier.QuotationId is null && data.QuotationId is { } quotationId)
        {
            dossier.LinkQuotation(quotationId, data.QuotationNumber ?? string.Empty);
        }

        return true;
    }

    /// <summary>Nennt die mehrfach vorkommenden Dossiernummern mit den alten Schlüsseln.</summary>
    public void Finish(int maxLines)
    {
        var duplicates = numbers.Duplicates();
        if (duplicates.Count == 0)
        {
            return;
        }

        run.Report.Issues.Add(string.Create(
            CultureInfo.InvariantCulture,
            $"{duplicates.Count} Dossiernummern kommen bei nicht gelöschten Dossiers mehrfach vor: Je Nummer behält das Dossier mit dem " +
            $"kleinsten intProjectID sie regulär, die übrigen tragen sie als mehrdeutig (IsNumberAmbiguous)."));
        foreach (var duplicate in duplicates.Take(maxLines))
        {
            run.Report.Issues.Add($"Gleiche Dossiernummer (intProjectID): {OrderFindings.JoinIds(duplicate.LegacyIds)}.");
        }

        if (duplicates.Count > maxLines)
        {
            run.Report.Issues.Add(string.Create(CultureInfo.InvariantCulture, $"… und {duplicates.Count - maxLines} weitere mehrfach vorkommende Dossiernummern."));
        }
    }

    private DossierImportData Build(LegacyDossierRow row, Guid departmentId, long? number, bool isAmbiguous, DateOnly createdOnFallback, bool record)
    {
        Guid? User(int legacyId, string column) => run.Reference(targets.Users, legacyId, column, "Benutzer", Column, row.Id, record);
        string Name(string? value, string field) => _texts.Line(value, Dossier.NameMaxLength, field, row.Id, record);

        DossierCustomerTarget? customer = null;
        if (row.CustomerId > 0 && !targets.Customers.TryGetValue(row.CustomerId, out customer) && record)
        {
            run.Findings.Missing("intCustomerID", "Kunde", OrderImportRun.TakenWithout, row.CustomerId, Column, row.Id);
        }

        Guid? checklistId = null;
        if (row.ChecklistId > 0)
        {
            if (targets.Checklists.TryGetValue(row.ChecklistId, out var checklist))
            {
                checklistId = checklist.Id;
                if (record && !checklist.IsProject)
                {
                    run.Report.Count("Dossier-Checkliste ohne Kennzeichen «Projekt» (übernommen)");
                }
            }
            else if (record)
            {
                run.Findings.Missing("intChecklistID", "Projektcheckliste", OrderImportRun.TakenWithout, row.ChecklistId, Column, row.Id);
            }
        }

        DossierOfferTarget? offer = null;
        if (row.QuotationId > 0 && !targets.Offers.TryGetValue(row.QuotationId, out offer) && record)
        {
            run.Findings.Missing("intQuotationID", "Offerte", "noch ohne Offerte (der Befehl «dossier-links» trägt sie nach)", row.QuotationId, Column, row.Id);
        }

        var (createdOn, replaced) = DossierLegacyMapping.CreatedOn(row.CreatedOn, row.Stamp.CreatedAt, createdOnFallback);
        if (record && replaced)
        {
            run.Findings.Add("ohne Erstellungsdatum (dtmDateFrom leer oder 01.01.1900); das Erfassungsdatum der Zeile ist eingesetzt", Column, row.Id);
        }

        return new DossierImportData(
            Number: number,
            IsNumberAmbiguous: isAmbiguous,
            DepartmentId: departmentId,
            BranchId: run.Reference(targets.Departments.Branches, row.BranchId, "intCompDepBraID", "Sparte", Column, row.Id, record),
            CustomerId: customer?.Id,
            CustomerName: customer?.Name,
            CustomerNumber: customer?.Number,
            Name1: Name(row.Name1, "Bezeichnung 1 (strProjectName)"),
            Name2: Name(row.Name2, "Bezeichnung 2 (strProjectName2)"),
            Name3: Name(row.Name3, "Bezeichnung 3 (strProjectName3)"),
            CreatedOn: createdOn,
            OrderDate: DossierLegacyMapping.Date(row.OrderDate),
            ClosingDate: DossierLegacyMapping.Date(row.ClosingDate),
            ResponsibleUserId: User(row.ResponsibleUserId, "intProjectUserID"),
            ConsultantUserId: User(row.ConsultantUserId, "intExternalUserID"),
            SalesUserId: User(row.SalesUserId, "intAccountManagerUserID"),
            QuotationId: offer?.Id,
            QuotationNumber: offer?.Number,
            QuotationLegacyId: row.QuotationId > 0 ? row.QuotationId : null,
            ChecklistId: checklistId,
            IsActive: row.IsActive,
            IsTransferred: row.IsTransferred,
            IsWarehouseDossier: row.IsWarehouseDossier,
            LegacyId: row.Id);
    }

    private void NoteCreated(LegacyDossierRow row, DossierImportData data, DossierNumberUse use)
    {
        switch (use)
        {
            case DossierNumberUse.Duplicate:
                run.Report.Count("Dossiernummer mehrfach: als mehrdeutig übernommen (IsNumberAmbiguous)");
                break;
            case DossierNumberUse.TakenInNewSystem:
                run.Findings.Add("Dossiernummer bereits von einem im neuen System angelegten Dossier belegt; als mehrdeutig übernommen", Column, row.Id);
                break;
        }

        if (data.Number is null)
        {
            run.Findings.Add("ohne Dossiernummer (intrProjectNo leer, 0 oder negativ); ohne Nummer übernommen", Column, row.Id);
        }

        var status = row.Status?.ToString(CultureInfo.InvariantCulture) ?? "leer";
        run.Report.Count($"Status (intOrderStatus) {status}: nicht übernommen, der Zustand wird berechnet (D-Dos-01)");
        if (row.Status != DossierLegacyMapping.OpenedStatus)
        {
            run.Findings.Add($"Status (intOrderStatus) {status} statt 10 «Dossier eröffnet»; nicht übernommen, der Zustand folgt aus «Aktiv» und Abschlussdatum", Column, row.Id);
        }

        if (data.ClosingDate is not null)
        {
            run.Report.Count("mit Abschlussdatum (gilt ab dem Folgetag als abgeschlossen, C-046 vorläufig)");
            if (DossierLegacyMapping.IsClosingTypeUnexpected(data.ClosingDate, row.ClosingType))
            {
                var closingType = row.ClosingType?.ToString(CultureInfo.InvariantCulture) ?? "leer";
                run.Findings.Add(
                    $"Abschlussdatum mit Abschlussart (intClosingType) {closingType} statt 3 (Verdacht F-03); mit Abschlussdatum übernommen (C-046 vorläufig)",
                    Column,
                    row.Id);
            }
        }

        if (!data.IsActive)
        {
            run.Report.Count("inaktiv übernommen (bleibt lesbar, C-046, A-Dos-10)");
        }

        if (data.IsWarehouseDossier)
        {
            run.Report.Count("Jahresdossier der Lager-Schnittstellen (IsWMS)");
        }

        if (data.IsTransferred)
        {
            run.Report.Count("IsTransfered gesetzt (aufbewahrt, ohne Maske)");
        }

        if (Dossier.NormalizeName(data.Name1).Length == 0)
        {
            run.Findings.Add("ohne Bezeichnung (strProjectName leer); übernommen", Column, row.Id);
        }

        if (data.OrderDate is null)
        {
            run.Findings.Add("ohne Bestelldatum (dtmDateTo leer oder 01.01.1900); übernommen", Column, row.Id);
        }

        if (row.CustomerId <= 0)
        {
            run.Findings.Add("ohne Kunde im Altsystem (intCustomerID leer oder 0); übernommen", Column, row.Id);
        }

        if (row.BranchId <= 0)
        {
            run.Report.Count("ohne Sparte im Altsystem (intCompDepBraID leer oder 0)");
        }

        if (row.ResponsibleUserId <= 0 || row.ConsultantUserId <= 0 || row.SalesUserId <= 0)
        {
            run.Report.Count("mit leerem Sachbearbeiter, Berater/Vermittler oder Verkäufer im Altsystem");
        }
    }
}

/// <summary>Anlegen und Nachführen der Verknüpfungen aus <c>tblProjectDetail</c>; prüft die Zeilen des Typs 10.</summary>
internal sealed class DossierLinkRowImporter(
    OrderImportRun run,
    IReadOnlyDictionary<int, DossierChecklistTarget> checklists,
    IReadOnlyDictionary<int, Guid> dossiers,
    IReadOnlyDictionary<int, LegacyProjectInfo> projects)
{
    public const string Column = "intProjectDID";

    private readonly Dictionary<int, int> _linkOfOrder = [];
    private readonly HashSet<int> _projectsWithQuotationRow = [];

    /// <summary>Erster Durchgang: doppelte Verknüpfungen eines Auftrags und Zeilen des Typs 10 prüfen.</summary>
    public void Inspect(LegacyDossierDetailRow row)
    {
        if (row.IsDeleted)
        {
            return;
        }

        switch (DossierLegacyMapping.KindOf(row.ContextType))
        {
            case DossierDetailKind.Order when row.DataId > 0 && SkipReason(row) is null:
                if (!_linkOfOrder.TryAdd(row.DataId, row.Id))
                {
                    run.Findings.Add(
                        "weitere nicht gelöschte Verknüpfung desselben Auftrags (intDataID); übernommen, «dossier-links» behält eine und markiert die übrigen als gelöscht",
                        Column,
                        row.Id);
                }

                break;

            case DossierDetailKind.Quotation:
                CheckQuotation(row);
                break;
        }
    }

    /// <summary>Verknüpfungen eines im Altsystem gelöschten Dossiers werden nicht übernommen.</summary>
    public string? SkipReason(LegacyDossierDetailRow row) =>
        DossierLegacyMapping.KindOf(row.ContextType) == DossierDetailKind.Order
        && projects.TryGetValue(row.ProjectId, out var project)
        && project.IsDeleted
            ? "Dossier im Altsystem gelöscht"
            : null;

    public OrderCreateResult<DossierOrder> Create(LegacyDossierDetailRow row, Func<int, Guid?> sameTable)
    {
        _ = sameTable;
        switch (DossierLegacyMapping.KindOf(row.ContextType))
        {
            case DossierDetailKind.Quotation:
                run.Report.Count("Typ 10 (Offerte im Dossier): entfällt, die Offerte steht am Dossier (D-Dos-03)");
                return OrderCreate.NotImported<DossierOrder>();

            case DossierDetailKind.Other:
                run.Findings.Add(
                    string.Create(CultureInfo.InvariantCulture, $"Art {row.ContextType} (intContextType) im Dossier ohne Bedeutung; nicht übernommen"),
                    Column,
                    row.Id);
                return OrderCreate.NotImported<DossierOrder>();
        }

        if (row.DataId <= 0)
        {
            run.Findings.Add("ohne Auftrag (intDataID leer oder 0); ausgelassen (Entwurf 7)", Column, row.Id);
            return OrderCreate.NotImported<DossierOrder>();
        }

        if (!dossiers.TryGetValue(row.ProjectId, out var dossierId))
        {
            if (row.ProjectId > 0 && projects.ContainsKey(row.ProjectId))
            {
                // Das Dossier steht im Export, ist aber (noch) nicht übernommen: ein späterer Lauf versucht es wieder.
                run.Findings.Missing("intProjectID", "Dossier", OrderImportRun.NotTaken, row.ProjectId, Column, row.Id);
                return OrderCreate.Failed<DossierOrder>();
            }

            run.Findings.Add("ohne Dossier der Firma im Export (intProjectID leer oder unbekannt); verwaist, nicht übernommen", Column, row.Id);
            return OrderCreate.NotImported<DossierOrder>();
        }

        var link = DossierOrder.Import(
            DossierOrderId.New(),
            new DossierOrderImportData(DossierId.From(dossierId), null, row.DataId, Checklist(row, record: true), row.Id));
        run.Report.Count("Auftrag (OrderId) offen; der Befehl «dossier-links» trägt ihn nach");
        return OrderCreate.Done(link);
    }

    /// <summary>
    /// Führt eine unberührte Verknüpfung nach: nur die Auftrags-Checkliste. Der Auftrag (eingetragen von
    /// «dossier-links») und das Dossier bleiben; ein Wechsel im Altsystem steht im Bericht.
    /// </summary>
    public bool Update(DossierOrder link, LegacyDossierDetailRow row)
    {
        if (DossierLegacyMapping.KindOf(row.ContextType) != DossierDetailKind.Order || row.DataId != link.OrderLegacyId)
        {
            run.Findings.Add("Art oder Auftrag (intContextType, intDataID) im Altsystem geändert; nicht nachgeführt", Column, row.Id);
            return false;
        }

        if (dossiers.TryGetValue(row.ProjectId, out var dossierId) && dossierId != link.DossierId.Value)
        {
            run.Findings.Add("Dossier (intProjectID) im Altsystem gewechselt; nicht nachgeführt (im neuen System über «Transfer»)", Column, row.Id);
        }

        var checklistId = Checklist(row, record: false);
        if (checklistId != link.ChecklistId)
        {
            link.AssignChecklist(checklistId);
        }

        return true;
    }

    /// <summary>Nennt die Dossiers mit Offerte, zu denen keine Zeile des Typs 10 gehört (ohne Folgen).</summary>
    public void Finish()
    {
        foreach (var (projectId, project) in projects.OrderBy(entry => entry.Key))
        {
            if (!project.IsDeleted && project.QuotationId > 0 && !_projectsWithQuotationRow.Contains(projectId))
            {
                run.Findings.Add("Dossier mit Offerte (intQuotationID) ohne Zeile Typ 10 in tblProjectDetail; ohne Folgen", DossierHeaderImporter.Column, projectId);
            }
        }
    }

    /// <summary>Prüft Typ 10 gegen <c>tblProject.intQuotationID</c> (Entwurf 7).</summary>
    private void CheckQuotation(LegacyDossierDetailRow row)
    {
        if (!projects.TryGetValue(row.ProjectId, out var project))
        {
            run.Findings.Add("Typ 10 (Offerte) zu einem Dossier, das der Export der Firma nicht enthält; ohne Folgen", Column, row.Id);
            return;
        }

        if (project.IsDeleted)
        {
            return;
        }

        if (project.QuotationId > 0 && project.QuotationId == row.DataId)
        {
            _projectsWithQuotationRow.Add(row.ProjectId);
            return;
        }

        run.Findings.Add("Typ 10 (Offerte) nennt eine andere Offerte als tblProject.intQuotationID; massgebend ist intQuotationID (Entwurf 3.1)", Column, row.Id);
    }

    private Guid? Checklist(LegacyDossierDetailRow row, bool record)
    {
        if (row.ChecklistId <= 0)
        {
            return null;
        }

        if (checklists.TryGetValue(row.ChecklistId, out var checklist))
        {
            if (record && checklist.IsProject)
            {
                run.Report.Count("Auftrags-Checkliste mit Kennzeichen «Projekt» (übernommen)");
            }

            return checklist.Id;
        }

        if (record)
        {
            run.Findings.Missing("intChecklistID", "Projektcheckliste", OrderImportRun.TakenWithout, row.ChecklistId, Column, row.Id);
        }

        return null;
    }
}
