using System.Globalization;
using Helios.Modules.Invoice.Domain.Calculation;
using Helios.Modules.Invoice.Domain.Invoices;
using Helios.Modules.Invoice.Infrastructure.Persistence;
using Helios.Modules.Order.Infrastructure.Persistence;
using Helios.Modules.SystemAdmin.Infrastructure.Persistence;
using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.Pricing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Helios.LegacyImport;

/// <summary>
/// Übernimmt die Rechnungen und Gutschriften des Altsystems als Belege (Befehl <c>invoices</c>; Paket
/// R8, Entwurf Rechnung Abschnitt 7; Register C-067). Vorher die Stammdaten sowie «dossiers»,
/// «orders», «order-tasks» und «order-positions»; danach «invoice-number-counter», «order-links» und
/// «order-report-links».
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>
/// Liest nur die exportierten Dateien <c>tblInvoice.json</c>, <c>tblInvoiceDetail.json</c> und
/// <c>tblInvoiceItemPeriod.json</c> (Abfragen <c>exports/invoices.tblInvoice.sql</c>,
/// <c>invoices.tblInvoiceDetail.sql</c>, <c>invoices.tblInvoiceItemPeriod.sql</c>); nie eine Datenbank des Altsystems.
/// Rechnungen und Positionen sind nach <c>intInvoiceID</c> sortiert und werden als Strom
/// nebeneinander gelesen; gespeichert wird in Blöcken von <see cref="BlockSize"/> Rechnungen.
/// </item>
/// <item>
/// Eine Rechnung entsteht als Ganzes (Kopf, Positionen, Perioden, MwSt.-Summen) über
/// <see cref="InvoiceDocument.ImportLegacy"/>: ein Beleg ohne Positionen ist nie sichtbar. Darum gibt
/// es keine eigenen Befehle für Positionen und Perioden (Abweichung von Entwurf 7.3).
/// </item>
/// <item>
/// Belege: Beträge, Nummern, Sätze, Texte und Daten werden übernommen, wie sie gespeichert sind,
/// nie neu gerechnet. Der Bericht zählt nur, wie viele Rechnungen bei einer Neuberechnung abwichen.
/// </item>
/// <item>
/// Stichjahr <c>--from-year</c> (Vorgabe 2020): Rechnungen mit früherem Rechnungsdatum bleiben im
/// Altsystem. Entwürfe (Status 35) ab dem Stichjahr werden übernommen und bleiben Entwürfe.
/// </item>
/// <item>
/// Wiederholbar über den alten Schlüssel (<c>LegacyId</c>): Eine bereits übernommene Rechnung, die im
/// neuen System seither geändert wurde, bleibt unberührt und steht im Bericht. Eine unberührte wird
/// neu aufgebaut (gleiche Id), wenn das Altsystem sie seither gespeichert hat, ein Verweis des Kopfs
/// neu zuordenbar ist oder <c>--rebuild</c> gesetzt ist; ihr Journal aus dem neuen System bleibt dabei
/// erhalten. Hat das Altsystem sie gelöscht, wird sie entfernt, ausser eine Akonto-Anrechnung, eine
/// Gutschrift oder eine Auftragsposition des neuen Systems verweist auf sie.
/// </item>
/// <item>
/// Verweise über den Schlüssel des Altsystems; 0 oder nicht auffindbar heisst leer, der alte
/// Schlüssel steht im Bericht. Der Bericht nennt Zeilen nur mit alten Schlüsseln, nie Namen und nie
/// Beträge einzelner Rechnungen.
/// </item>
/// <item>
/// Perioden, deren Position es im Altsystem nicht mehr gibt (Fehler E: das Altsystem legt Zeilen beim Speichern
/// neu an, die Periode behält den alten Schlüssel), werden der Zeile derselben Rechnung zugeordnet, wenn die
/// Regeln von <see cref="InvoiceLegacyOrphanPeriods"/> genau eine ergeben; jede Zuordnung und jede nicht
/// zuordenbare Periode steht mit ihrem Schlüssel im Bericht (alle mit <c>--orphan-details</c>). Trägt eine
/// unberührte, bereits übernommene Rechnung nicht genau die Perioden, die der Export ihr heute gibt (eigene und
/// zugeordnete, über <c>LegacyId</c>), wird sie neu aufgebaut.
/// </item>
/// </list>
/// </remarks>
public static class InvoiceImport
{
    public const string Command = "invoices";

    public const string InvoiceFile = "tblInvoice.json";

    public const string LineFile = "tblInvoiceDetail.json";

    public const string PeriodFile = "tblInvoiceItemPeriod.json";

    /// <summary>Rechnungen je Speichervorgang.</summary>
    public const int BlockSize = 500;

    /// <summary>Übernahme mit den Vorgaben (ab 2020).</summary>
    public static Task<int> RunAsync(
        IServiceProvider services,
        string exportDirectory,
        Guid tenantId,
        bool dryRun,
        string? reportPath,
        CancellationToken cancellationToken) =>
        RunAsync(services, exportDirectory, tenantId, dryRun, reportPath, InvoiceImportOptions.Default, cancellationToken);

    /// <summary>Übernahme mit den Schaltern der Befehlszeile (<c>--from-year</c>, <c>--rebuild</c>, <c>--advance-accounts</c>).</summary>
    public static Task<int> RunAsync(
        IServiceProvider services,
        string exportDirectory,
        Guid tenantId,
        bool dryRun,
        string? reportPath,
        IReadOnlyList<string> arguments,
        CancellationToken cancellationToken)
    {
        InvoiceImportOptions options;
        try
        {
            options = InvoiceImportOptions.Parse(arguments);
        }
        catch (ArgumentException exception)
        {
            Console.Error.WriteLine("Abbruch: " + exception.Message);
            return Task.FromResult(1);
        }

        return RunAsync(services, exportDirectory, tenantId, dryRun, reportPath, options, cancellationToken);
    }

    /// <summary>Führt die Übernahme aus; 0 = in Ordnung, 1 = Abbruch, 2 = Zeilen fehlgeschlagen.</summary>
    public static Task<int> RunAsync(
        IServiceProvider services,
        string exportDirectory,
        Guid tenantId,
        bool dryRun,
        string? reportPath,
        InvoiceImportOptions options,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrWhiteSpace(exportDirectory);
        ArgumentNullException.ThrowIfNull(options);
        return OrderImportRunner.RunAsync(
            reportPath,
            () => ImportAsync(services, exportDirectory, tenantId, dryRun, options, cancellationToken),
            cancellationToken);
    }

    /// <summary>
    /// Die übernommenen, nicht gelöschten Rechnungen nach <c>intInvoiceID</c> für die Verweise der
    /// Auftragspositionen und Ist-Zeilen («order-links», «order-report-links»); <c>null</c>, solange
    /// keine Rechnung übernommen ist.
    /// </summary>
    internal static async Task<IReadOnlyDictionary<int, Guid>?> TargetsAsync(IServiceProvider services, Guid tenantId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(services);
        var context = services.GetRequiredService<InvoiceDbContext>();
        var invoices = await InvoiceImportStore.KnownQuery(context, tenantId)
            .Where(invoice => !invoice.IsDeleted)
            .Select(invoice => new { invoice.Id, LegacyId = invoice.LegacyId!.Value })
            .ToListAsync(cancellationToken);
        if (invoices.Count == 0)
        {
            return null;
        }

        var map = new Dictionary<int, Guid>(invoices.Count);
        foreach (var invoice in invoices)
        {
            map.TryAdd(invoice.LegacyId, invoice.Id.Value);
        }

        return map;
    }

    private static async Task<OrderImportReport> ImportAsync(
        IServiceProvider services,
        string exportDirectory,
        Guid tenantId,
        bool dryRun,
        InvoiceImportOptions options,
        CancellationToken cancellationToken)
    {
        OrderImportRunner.RequireTenant(tenantId);
        var invoicePath = OrderImportRunner.RequireFile(exportDirectory, InvoiceFile);
        var linePath = OrderImportRunner.RequireFile(exportDirectory, LineFile);
        var periodPath = OrderImportRunner.RequireFile(exportDirectory, PeriodFile);

        var systemAdmin = services.GetRequiredService<SystemAdminDbContext>();
        var (legacyCompanyId, _) = await OrderLegacyCompany.FindAsync(systemAdmin, tenantId, cancellationToken);
        var report = new OrderImportReport
        {
            Command = Command,
            Tables = "tblInvoice, tblInvoiceDetail, tblInvoiceItemPeriod",
            DryRun = dryRun,
            LegacyCompanyId = legacyCompanyId,
        };
        var run = new OrderImportRun(tenantId, dryRun, legacyCompanyId, report);
        var context = services.GetRequiredService<InvoiceDbContext>();
        var orderContext = services.GetRequiredService<OrderDbContext>();
        var targets = await InvoiceImportTargets.LoadAsync(services, tenantId, cancellationToken);
        if (targets.Customers.Count == 0 || targets.Departments.Count == 0)
        {
            throw new InvalidDataException("Im neuen System gibt es keine übernommenen Kunden oder Bereiche. Zuerst die Stammdaten übernehmen.");
        }

        var flow = new InvoiceImportFlow
        {
            Run = run,
            Context = context,
            Targets = targets,
            Options = options,
            Today = DateOnly.FromDateTime(DateTime.Today),
            Known = await InvoiceImportStore.KnownAsync(context, tenantId, cancellationToken),
            LoadExisting = (ids, token) => InvoiceImportStore.HeadsQuery(context, tenantId, ids).ToListAsync(token),
            LoadPositions = (ids, token) => OrderReportLookups.PositionsAsync(orderContext, tenantId, ids, token),
            LoadAdvanceUse = (ids, token) => InvoiceImportStore.AdvanceUseAsync(context, tenantId, ids, token),
            LoadJournal = (ids, token) => InvoiceImportStore.JournalQuery(context, tenantId, ids).ToListAsync(token),
            LoadUsage = (ids, token) => InvoiceImportStore.UsageAsync(context, orderContext, tenantId, ids, token),
            LoadPeriodLegacyIds = (ids, token) => InvoiceImportStore.PeriodLegacyIdsAsync(context, tenantId, ids, token),
            Persist = (removeIds, token) => InvoiceImportStore.PersistAsync(context, tenantId, removeIds, token),
        };

        await flow.RunAsync(invoicePath, linePath, periodPath, cancellationToken);
        if (options.OrphanDetailsPath is { } detailsPath)
        {
            await InvoiceLegacyOrphanPeriods.WriteDetailsAsync(detailsPath, flow.OrphanDetails, cancellationToken);
            report.Issues.Add(string.Create(
                CultureInfo.InvariantCulture,
                $"Detailausgabe Perioden ohne Position (Fehler E): {flow.OrphanDetails.Count} Zeilen in {detailsPath}."));
        }

        return report;
    }
}

/// <summary>
/// Der Ablauf des Befehls «invoices». Nachschlagetabellen, das Laden bereits übernommener Rechnungen
/// und das Speichern kommen von aussen, damit sich Zuordnung, Zählung und Wiederholbarkeit ohne
/// Datenbank prüfen lassen.
/// </summary>
internal sealed class InvoiceImportFlow
{
    public const string Column = "intInvoiceID";

    public const string LineColumn = "intInvoiceDID";

    public const string PeriodColumn = "intInvoiceItemPeriodID";

    public const string InvoiceTable = "tblInvoice";

    public const string LineTable = "tblInvoiceDetail";

    public const string PeriodTable = "tblInvoiceItemPeriod";

    // Gründe, aus denen eine Rechnung nicht übernommen wird; ihre Positionen und Perioden tragen denselben.
    public const string Deleted = "Rechnung im Altsystem gelöscht";

    public const string BeforeYear = "Rechnung vor dem Stichjahr (bleibt im Altsystem)";

    public const string WithoutDate = "Rechnung ohne Rechnungs- und Erstelldatum";

    public const string OtherCompany = "Rechnung einer anderen Firma";

    public const string InvoiceMissing = "Rechnung fehlt im Export";

    public const string ChangedHere = "Rechnung im neuen System geändert oder gelöscht (unberührt)";

    public const string RowDeleted = "im Altsystem gelöscht";

    /// <summary>Befund: Die Rechnung ist im neuen System als Akonto angerechnet und bleibt darum, wie sie ist.</summary>
    public const string UsedAsAdvance = "im neuen System als Akonto angerechnet; weder neu aufgebaut noch entfernt";

    /// <summary>Grund für Positionen einer im Altsystem gelöschten Rechnung, die im neuen System verwendet wird.</summary>
    public const string UsedHere = "Rechnung im neuen System verwendet (bleibt bestehen)";

    /// <summary>Zählung: Journaleinträge, die ein Neuaufbau mit derselben Id wieder anlegt (uebernahme/B4).</summary>
    public const string JournalKept = "Journal beim Neuaufbau behalten (Einträge)";

    // Befunde zu den Perioden (Bericht Mietperioden 08.12.2026, Fehler A, C und D), je Periode mit ihrem Schlüssel.

    /// <summary>Befund: Die Periode hat im Altsystem weder «von» noch «bis» (Fehler A).</summary>
    public const string PeriodWithoutDates =
        "Periode ohne Datum von und bis im Altsystem; «bis» aus der Position, sonst Periodenende bzw. Rechnungsdatum der Rechnung, «von» abgeleitet (Fehler A)";

    /// <summary>Befund: Die Periode hat im Altsystem kein «von» (Fehler A).</summary>
    public const string PeriodWithoutFrom = "Periode ohne Datum von im Altsystem; «von» aus der Position bzw. abgeleitet (Fehler A)";

    /// <summary>Befund: Die Periode hat im Altsystem kein «bis» (Fehler A).</summary>
    public const string PeriodWithoutTo =
        "Periode ohne Datum bis im Altsystem; «bis» aus der Position, sonst Periodenende bzw. Rechnungsdatum der Rechnung (Fehler A)";

    /// <summary>Befund: Die gespeicherte Periodenzahl ist nicht der gerundete Faktor der Position (F-23).</summary>
    public const string PeriodCountMismatch =
        "Periodenzahl (intPeriod) ist nicht der gerundete Faktor der Position (decHRPeriod); gespeicherte Zahl übernommen (F-23)";

    /// <summary>Zählung: Periodenzahl aus dem Faktor der Position statt der gerundeten Zahl (F-23).</summary>
    public const string PeriodCountFromFactor = "Periodenzahl aus dem Faktor der Position übernommen (F-23: im Altsystem gerundet)";

    /// <summary>Zählung: Perioden übernommener Entwürfe; sie halten ihre Zeit gegen eine zweite Rechnung (Fehler C).</summary>
    public const string DraftPeriods = "Perioden mit Mietkonto-Position auf übernommenen Entwürfen (zählen für die Sperre gegen Doppelfaktura und «fakturiert bis»)";

    /// <summary>Befund: Die Periode eines Entwurfs endet weit nach dem Periodenende der Rechnung (Fehler C).</summary>
    public const string DraftPeriodFarAhead =
        "Periode eines Entwurfs endet mehr als 12 Monate nach dem Periodenende der Rechnung; sie sperrt die Mietkonto-Position bis dahin, solange der Entwurf besteht (Fehler C)";

    /// <summary>
    /// Befund: Die Periode eines übernommenen Entwurfs überschneidet eine verbuchte Periode derselben
    /// Mietkonto-Position (Fehler C, Nachprüfung RU offen 1; <see cref="InvoiceLegacyPeriods.DraftOverlaps"/>).
    /// </summary>
    public const string DraftPeriodOverlapsBooked =
        "Periode eines übernommenen Entwurfs überschneidet eine verbuchte Periode derselben Mietkonto-Position (intRentAccountDID); wird der Entwurf abgeschlossen, ist sie doppelt verrechnet, die Sperre prüft verbuchte Altrechnungen nicht (Fehler C)";

    /// <summary>
    /// Befund: Die Periode eines übernommenen Entwurfs überschneidet die eines anderen übernommenen
    /// Entwurfs derselben Mietkonto-Position (Fehler C, Nachprüfung RU offen 1).
    /// </summary>
    public const string DraftPeriodOverlapsDraft =
        "Periode eines übernommenen Entwurfs überschneidet die Periode eines anderen übernommenen Entwurfs derselben Mietkonto-Position (intRentAccountDID); Speichern lehnt die zweite ab, «Abschliessen» ohne Speichern nicht (Fehler C)";

    // Perioden ohne Position im Altsystem (Bericht Mietperioden 08.12.2026, Fehler E; InvoiceLegacyOrphanPeriods).

    /// <summary>
    /// Befund: Die Periode ist der Zeile derselben Rechnung zugeordnet; die Zeile des Berichts nennt je Periode die
    /// Zeile (<see cref="InvoiceLegacyOrphanPeriods.DescribeAssignments"/>), in jedem Lauf dieselbe.
    /// </summary>
    public const string OrphanReassigned =
        "Periode neu zugeordnet: Position fehlt im Altsystem (Fehler E), der übernommenen Zeile derselben Rechnung mit demselben Artikel (und Auftrag) zugeordnet";

    /// <summary>Anfang der Zähler je Ergebnis (Fehler E).</summary>
    public const string OrphanCount = "Periode ohne Position im Altsystem (Fehler E): ";

    /// <summary>Zähler: in diesem Lauf mit ihrer Rechnung übernommen.</summary>
    public const string OrphanAssigned = OrphanCount + "neu zugeordnet";

    /// <summary>Zähler: die Rechnung ist unverändert und trägt die Periode schon.</summary>
    public const string OrphanKept = OrphanCount + "zugeordnet, Rechnung unverändert (bereits übernommen)";

    /// <summary>Anfang des Zählers einer nicht übernommenen Periode; dahinter der Grund.</summary>
    public const string OrphanNotTakenCount = OrphanCount + "nicht übernommen, ";

    /// <summary>Anfang des Befunds einer nicht übernommenen Periode; dahinter der Grund.</summary>
    public const string OrphanNotTaken = "Periode ohne Position im Altsystem nicht übernommen (Fehler E): ";

    /// <summary>
    /// Zählung: Eine sonst unveränderte Rechnung wird neu aufgebaut, weil sie nicht genau die Perioden trägt, die der
    /// Export ihr heute gibt (über <c>LegacyId</c>): Es fehlt eine (z. B. eine zugeordnete aus einem Lauf vor Fehler E),
    /// oder eine hängt an, die nicht mehr zuzuordnen, im Altsystem gelöscht oder nicht mehr im Export ist.
    /// </summary>
    public const string PeriodsRebuild =
        "Neuaufbau: Perioden der übernommenen Rechnung weichen vom Export ab (eigene oder zugeordnete ohne Position, Fehler E; über LegacyId)";

    /// <summary>Grund für die Perioden einer Rechnung, die sich nicht aufbauen liess.</summary>
    public const string BuildFailed = "Rechnung liess sich nicht aufbauen";

    /// <summary>Grund für die Perioden einer Rechnung, deren Neuaufbau scheiterte (die bestehende bleibt).</summary>
    public const string RebuildFailed = "Neuaufbau gescheitert, die bestehende Rechnung bleibt";

    /// <summary>Grund für eine Periode ohne Position, die auch keine Rechnung nennt.</summary>
    public const string WithoutInvoice = "ohne Rechnung (intInvoiceID leer)";

    /// <summary>
    /// Befund (Nachprüfung PE, offen 2): Eine Periode ohne Position eines übernommenen Entwurfs ist nicht übernommen (keine
    /// Zeile, mehrdeutig oder Neuaufbau gescheitert), weder überholt noch ein Doppel und trägt eine Mietkonto-Position. Das
    /// Altsystem zählt sie als verrechnet (<c>usp_INVOv3_InitInvoiceMakeRentItem.sql:264-284</c>); in Helios hält sie weder
    /// die Sperre gegen Doppelfaktura noch «fakturiert bis» (A-121 nimmt nur verbuchte Rechnungen). Verrechnet eine Zeile des
    /// Entwurfs die Zeit, schlägt eine Serie sie erneut vor.
    /// </summary>
    public const string DraftOrphanNotLocked =
        "Entwurf: Periode ohne Position nicht übernommen, Zeit nicht gesperrt (Fehler E); das Altsystem zählt sie als verrechnet, in Helios hält sie weder die Sperre gegen Doppelfaktura noch «fakturiert bis». Vor dem Abschliessen und vor dem nächsten Lauf der Serie prüfen, ob eine Zeile des Entwurfs sie verrechnet";

    /// <summary>Zähler zu <see cref="DraftOrphanNotLocked"/>.</summary>
    public const string DraftOrphanNotLockedCount = OrphanCount + "Entwurf, nicht übernommen, Zeit nicht gesperrt";

    /// <summary>
    /// Zähler: Perioden ohne Position verbuchter Rechnungen «Rechnung», die keiner Zeile zugeordnet und nicht überholt sind;
    /// die Prüfung auf Überschneidungen (Fehler C) nimmt sie als verbucht mit, wie «fakturiert bis» (A-121).
    /// </summary>
    public const string BookedOrphanSpans = OrphanCount + "verbuchte Rechnung, keiner Zeile zugeordnet, in der Prüfung auf Überschneidungen als verbucht";

    private readonly Dictionary<long, List<int>> _numbers = [];

    // Die eigenen Perioden je Position (intInvoiceDID); ohne die verwaisten (Fehler E).
    private readonly Dictionary<int, List<LegacyInvoiceLinePeriodRow>> _periodsByLine = [];

    // Fehler E: die verwaisten Perioden dieser Firma je Rechnung (intInvoiceID), ihr Ergebnis je Periode, die
    // zugeordneten je Zeile (intInvoiceDID), der Grund je Rechnung, die nicht (neu) aufgebaut wurde, und die
    // zugeordneten Perioden unveränderter Rechnungen.
    private readonly Dictionary<int, List<LegacyInvoiceLinePeriodRow>> _orphansByInvoice = [];
    private readonly Dictionary<int, InvoiceLegacyOrphanMatch> _orphanMatches = [];
    private readonly Dictionary<int, List<LegacyInvoiceLinePeriodRow>> _reassignedByLine = [];
    private readonly Dictionary<int, string> _invoiceSkips = [];
    private readonly HashSet<int> _orphansKept = [];

    // Fehler E, Bericht: Zustand der Rechnung je intInvoiceID (Entwurf, verbucht, Gutschrift) und die Detailausgabe.
    private readonly Dictionary<int, string> _orphanInvoiceStates = [];
    private readonly List<InvoiceLegacyOrphanDetail> _orphanDetails = [];

    // Die «bis» der datierten, nicht gelöschten Perioden je Mietkonto-Position (intRentAccountDID), aufsteigend:
    // für das abgeleitete «von» einer Periode ohne Datum (InvoiceLegacyPeriods.Dates).
    private readonly Dictionary<int, List<DateOnly>> _datedEnds = [];

    // Für die Prüfung auf Überschneidungen (FinishDraftOverlaps): die Perioden mit Mietkonto-Position der
    // nicht gelöschten Rechnungen «Rechnung» dieser Firma, ob übernommen oder nicht, und die Rechnungen,
    // die nach diesem Lauf als übernommene Entwürfe in Helios bestehen (intInvoiceID).
    private readonly List<InvoiceLegacyRentSpan> _rentSpans = [];
    private readonly HashSet<int> _heldDrafts = [];
    private readonly HashSet<int> _accountedPeriods = [];
    private List<LegacyInvoiceLinePeriodRow> _periods = [];
    private OrderTextConverter? _headTexts;
    private OrderTextConverter? _lineTexts;

    public required OrderImportRun Run { get; init; }

    public required DbContext Context { get; init; }

    public required InvoiceImportTargets Targets { get; init; }

    public required InvoiceImportOptions Options { get; init; }

    /// <summary>Heute: für «Entwürfe älter als ein Jahr».</summary>
    public required DateOnly Today { get; init; }

    /// <summary>Bereits übernommene Rechnungen: alter Schlüssel → Id.</summary>
    public required Dictionary<int, Guid> Known { get; init; }

    /// <summary>Lädt die Köpfe bereits übernommener Rechnungen zu alten Schlüsseln; nicht verfolgt.</summary>
    public required Func<IReadOnlyList<int>, CancellationToken, Task<List<InvoiceDocument>>> LoadExisting { get; init; }

    /// <summary>Auftragspositionen zu alten Schlüsseln (<c>intOrderDID</c>), je Block.</summary>
    public required Func<IReadOnlyCollection<int>, CancellationToken, Task<Dictionary<int, OrderReportPositionTarget>>> LoadPositions { get; init; }

    /// <summary>
    /// Welche der genannten Rechnungen eine andere Rechnung des neuen Systems als Akonto anrechnet; sie
    /// werden nie entfernt oder neu aufgebaut (der Abzug verweist auf sie).
    /// </summary>
    public required Func<IReadOnlyCollection<Guid>, CancellationToken, Task<HashSet<Guid>>> LoadAdvanceUse { get; init; }

    /// <summary>
    /// Das Journal der genannten Rechnungen (auch logisch gelöschte Einträge), nicht verfolgt. Drucken,
    /// «Gutschrift angelegt» und «Aufträge schliessen» ändern den Kopf einer übernommenen Rechnung nicht,
    /// sie gilt danach weiter als unberührt; ein Neuaufbau legt ihr Journal darum mit denselben Ids
    /// wieder an (uebernahme/B4). Ohne Angabe: kein Journal.
    /// </summary>
    public Func<IReadOnlyCollection<Guid>, CancellationToken, Task<List<InvoiceJournalEntry>>> LoadJournal { get; init; } =
        (_, _) => Task.FromResult(new List<InvoiceJournalEntry>());

    /// <summary>
    /// Welche der genannten Rechnungen das neue System verwendet, je Id mit dem Grund: eine Gutschrift
    /// (<c>SourceInvoiceId</c>) oder Auftragspositionen (<c>InvoiceId</c>, z. B. Status 99 aus «Aufträge
    /// schliessen») verweisen auf sie. Eine im Altsystem gelöschte Rechnung wird dann nicht entfernt
    /// (uebernahme/B4). Ohne Angabe: keine.
    /// </summary>
    public Func<IReadOnlyCollection<Guid>, CancellationToken, Task<Dictionary<Guid, string>>> LoadUsage { get; init; } =
        (_, _) => Task.FromResult(new Dictionary<Guid, string>());

    /// <summary>
    /// Die alten Schlüssel (<c>intInvoiceItemPeriodID</c>) der Perioden der genannten Rechnungen, je Id der Rechnung (eine
    /// Rechnung ohne Perioden fehlt): Daran erkennt der Lauf, ob eine unveränderte Rechnung genau die Perioden trägt, die
    /// der Export ihr heute gibt, eigene und zugeordnete verwaiste (Fehler E; Nachprüfung PE, offen 4). Gefragt wird je
    /// Block für die bestehenden, nicht gelöschten Rechnungen, ausser mit <c>--rebuild</c>. Ohne Angabe (nur Tests): keine
    /// Prüfung.
    /// </summary>
    public Func<IReadOnlyCollection<Guid>, CancellationToken, Task<Dictionary<Guid, HashSet<int>>>>? LoadPeriodLegacyIds { get; init; }

    /// <summary>Bildet den Beleg (<see cref="InvoiceDocument.ImportLegacy"/>); Tests setzen hier eine Ablehnung ein.</summary>
    public Func<InvoiceLegacyData, InvoiceDocument> CreateDocument { get; init; } = InvoiceDocument.ImportLegacy;

    /// <summary>Je Periode ohne Position (Fehler E) Ergebnis und Grund, für <c>--orphan-details</c>; nach dem Lauf gefüllt.</summary>
    public IReadOnlyList<InvoiceLegacyOrphanDetail> OrphanDetails => _orphanDetails;

    /// <summary>
    /// Speichert den Block: entfernt die genannten Rechnungen aus der Datenbank und speichert die neuen
    /// in einer Transaktion. Wird im Probelauf nie aufgerufen.
    /// </summary>
    public required Func<IReadOnlyCollection<Guid>, CancellationToken, Task> Persist { get; init; }

    public int BlockSize { get; init; } = InvoiceImport.BlockSize;

    private OrderImportReport Report => Run.Report;

    private OrderTextConverter HeadTexts => _headTexts ??= new OrderTextConverter(Run, Column);

    private OrderTextConverter LineTexts => _lineTexts ??= new OrderTextConverter(Run, LineColumn);

    /// <summary>Liest die drei Exporte, übernimmt die Rechnungen und schreibt die Befunde in den Bericht.</summary>
    public async Task RunAsync(string invoicePath, string linePath, string periodPath, CancellationToken cancellationToken)
    {
        _periods = await InvoiceExports.ReadPeriodsAsync(periodPath, cancellationToken);
        foreach (var period in _periods)
        {
            if (!period.IsDeleted && InvoiceLegacyOrphanPeriods.IsOrphan(period))
            {
                // Fehler E: der Rechnung zuordnen, sobald ihre Zeilen gelesen sind (MatchOrphans).
                if (period.InvoiceId > 0 && Run.BelongsToCompany(period))
                {
                    Add(_orphansByInvoice, period.InvoiceId, period);
                }
            }
            else if (!period.IsDeleted)
            {
                Add(_periodsByLine, period.LineId, period);
            }

            // Wie das Altsystem (usp_INVOv3_InitInvoiceMakeRentItem.sql:264-284): jede nicht gelöschte Periode der Position.
            if (!period.IsDeleted && period.RentAccountLineId > 0 && OrderLegacyValues.Date(period.DateTo) is { } end)
            {
                if (!_datedEnds.TryGetValue(period.RentAccountLineId, out var ends))
                {
                    ends = [];
                    _datedEnds[period.RentAccountLineId] = ends;
                }

                ends.Add(end);
            }
        }

        foreach (var ends in _datedEnds.Values)
        {
            ends.Sort();
        }

        await using var lines = InvoiceLineReader.Open(linePath, cancellationToken);
        await using var invoices = OfferJsonRows<LegacyInvoiceRow>.Open(invoicePath, LegacyInvoiceRow.Parse, cancellationToken);
        var block = new List<InvoiceEntry>(BlockSize);
        var lastId = int.MinValue;
        while (await invoices.NextAsync() is { } row)
        {
            if (row.Id <= lastId)
            {
                throw new InvalidDataException(
                    $"Der Export '{invoices.FileName}' ist nicht nach intInvoiceID sortiert oder nennt einen Schlüssel doppelt (Zeile {invoices.RowNumber}); die Abfrage unter exports/ sortiert ihn, bitte unverändert ausführen.");
            }

            lastId = row.Id;
            var (rowLines, orphans) = await lines.TakeAsync(row.Id);
            SkipLines(orphans, InvoiceMissing, list: true);
            block.Add(new InvoiceEntry(row, rowLines));
            if (block.Count >= BlockSize)
            {
                await ProcessBlockAsync(block, cancellationToken);
                block.Clear();
            }
        }

        if (block.Count > 0)
        {
            await ProcessBlockAsync(block, cancellationToken);
        }

        await foreach (var rest in lines.RestAsync(InvoiceLineReader.RestBlockSize))
        {
            SkipLines(rest, InvoiceMissing, list: true);
        }

        FinishPeriods();
        FinishDraftOverlaps();
        FinishNumbers();
        Report.SourceRows = invoices.RowNumber + lines.ReadRows + _periods.Count;
        Report.Counts[$"{InvoiceTable}: Quellzeilen"] = invoices.RowNumber;
        Report.Counts[$"{LineTable}: Quellzeilen"] = lines.ReadRows;
        Report.Counts[$"{PeriodTable}: Quellzeilen"] = _periods.Count;
        Report.Counts["Stichjahr (--from-year)"] = Options.FromYear;
        if (Options.AdvanceAccountNumbers.Count == 0)
        {
            Report.Issues.Add(
                "Akonto: Ohne --advance-accounts gilt keine übernommene Position als Akontoposition (R-50). " +
                "Für die Anrechnung alter Akontorechnungen den Befehl mit den Kontonummern der Einstellung Helios:Invoice:AdvanceAccountNumbers und --rebuild wiederholen.");
        }

        Run.Finish();
    }

    /// <summary>
    /// Bildet die Daten einer Rechnung für <see cref="InvoiceDocument.ImportLegacy"/> aus den Zeilen des
    /// Altsystems. Rechnet nichts: Beträge, Sätze und Nummern bleiben, wie sie gespeichert sind.
    /// </summary>
    /// <param name="row">Der Kopf.</param>
    /// <param name="lines">Die nicht gelöschten Positionen in der Reihenfolge ihres Schlüssels.</param>
    /// <param name="positions">Auftragspositionen des Blocks nach <c>intOrderDID</c>.</param>
    /// <param name="id">Id der Rechnung im neuen System.</param>
    /// <param name="record">Befunde vermerken.</param>
    public InvoiceLegacyData Build(
        LegacyInvoiceRow row,
        IReadOnlyList<LegacyInvoiceLineRow> lines,
        IReadOnlyDictionary<int, OrderReportPositionTarget> positions,
        InvoiceDocumentId id,
        bool record)
    {
        ArgumentNullException.ThrowIfNull(row);
        ArgumentNullException.ThrowIfNull(lines);
        ArgumentNullException.ThrowIfNull(positions);

        var number = InvoiceLegacyValues.Number(row.Number);
        var (status, isStatusKnown) = InvoiceLegacyValues.Status(row.Status, number is not null);
        var (paymentSlip, isSlipKnown) = InvoiceLegacyValues.PaymentSlip(row.PaymentSlip);
        var reference = InvoiceLegacyValues.PaymentReference(row.PaymentSlipLine, row.PaymentSlip);
        var (rate, rateReplaced) = InvoiceLegacyValues.ExchangeRate(row.ExchangeRate);
        var header = BuildHeader(row, paymentSlip, rate, record);
        if (record)
        {
            if (!isStatusKnown)
            {
                Run.Findings.Add(
                    string.Create(CultureInfo.InvariantCulture, $"Status {row.Status?.ToString(CultureInfo.InvariantCulture) ?? "leer"} im Altsystem; übernommen als {status}"),
                    Column,
                    row.Id);
            }

            if (!isSlipKnown)
            {
                Run.Findings.Add("Art des Zahlscheins (IsISR) unbekannt; übernommen als «ohne»", Column, row.Id);
            }

            if (reference.IsLost)
            {
                Run.Findings.Add("Zahlungsreferenz (strISRNumber) nicht lesbar; leer übernommen", Column, row.Id);
            }

            if (rateReplaced)
            {
                Report.Count("Kurs leer oder nicht positiv (intConversionRate); übernommen als 1");
            }
        }

        var legacyLines = new List<InvoiceLegacyLineData>(lines.Count);
        var sequence = 0;
        var isDraft = status == InvoiceStatus.Draft;
        foreach (var line in lines)
        {
            sequence++;
            legacyLines.Add(BuildLine(row, header, isDraft, line, sequence, positions, record));
        }

        return new InvoiceLegacyData
        {
            Id = id,
            LegacyId = row.Id,
            Number = number,
            Status = status,
            Header = header,
            NetAmount = row.NetAmount,
            DiscountAmount = row.DiscountAmount,
            VatAmount = row.VatAmount,
            GrossAmount = row.GrossAmount,
            NetAmountForeign = row.NetAmountForeign,
            DiscountAmountForeign = row.DiscountAmountForeign,
            VatAmountForeign = row.VatAmountForeign,
            GrossAmountForeign = row.GrossAmountForeign,
            RoundingDifference = InvoiceLegacyValues.RoundingDifference(row.RoundingDifference),
            PaymentReferenceType = reference.Type,
            PaymentReference = reference.Reference,
            Lines = legacyLines,
            VatTotals = InvoiceLegacyValues.VatTotals(legacyLines),
        };
    }

    private async Task ProcessBlockAsync(List<InvoiceEntry> block, CancellationToken cancellationToken)
    {
        var entries = new List<InvoiceEntry>(block.Count);
        foreach (var entry in block)
        {
            if (Run.BelongsToCompany(entry.Row))
            {
                entries.Add(entry);
                MatchOrphans(entry);
                NoteRentSpans(entry);
                NoteOrphanInvoiceState(entry.Row);
            }
            else
            {
                Report.OtherCompany++;
                SkipEntry(entry, OtherCompany);
            }
        }

        var existingIds = entries.Select(entry => entry.Row.Id).Where(Known.ContainsKey).ToList();
        var existing = existingIds.Count == 0
            ? []
            : (await LoadExisting(existingIds, cancellationToken)).Where(invoice => invoice.LegacyId is not null).ToDictionary(invoice => invoice.LegacyId!.Value);
        var usedAsAdvance = existing.Count == 0
            ? []
            : await LoadAdvanceUse(existing.Values.Select(invoice => invoice.Id.Value).ToList(), cancellationToken);

        // Welche Perioden tragen die bereits übernommenen Rechnungen (über LegacyId)? Verglichen wird mit allen, die der
        // Export ihnen heute gibt (PeriodsDiffer); scheitert ein Neuaufbau, zählen die, die die bestehende trägt (ReleaseOrphans).
        Dictionary<Guid, HashSet<int>>? existingPeriods = null;
        if (LoadPeriodLegacyIds is not null)
        {
            var wanted = existing.Values.Where(invoice => !invoice.IsDeleted).Select(invoice => invoice.Id.Value).ToList();
            existingPeriods = wanted.Count == 0 ? [] : await LoadPeriodLegacyIds(wanted, cancellationToken);
        }

        // uebernahme/B4: Verweist eine Gutschrift oder eine Auftragsposition auf eine im Altsystem
        // gelöschte Rechnung, bleibt sie bestehen (wie beim Akonto).
        var deletedIds = entries
            .Where(entry => entry.Row.IsDeleted && existing.ContainsKey(entry.Row.Id))
            .Select(entry => existing[entry.Row.Id].Id.Value)
            .ToList();
        var usage = deletedIds.Count == 0 ? [] : await LoadUsage(deletedIds, cancellationToken);

        // Zuerst entscheiden, dann die Auftragspositionen der Rechnungen nachschlagen, die entstehen.
        var plans = new List<(InvoiceEntry Entry, InvoiceDocumentId Id, bool IsRebuild)>();
        var removeIds = new List<Guid>();
        foreach (var entry in entries)
        {
            var row = entry.Row;
            var year = InvoiceLegacyValues.Year(row.InvoiceDate, row.Stamp.CreatedAt);
            if (!row.IsDeleted)
            {
                Report.Count(string.Create(
                    CultureInfo.InvariantCulture,
                    $"Altsystem {(year is { } known ? known.ToString(CultureInfo.InvariantCulture) : "ohne Datum")}: Status {row.Status?.ToString(CultureInfo.InvariantCulture) ?? "leer"}"));
            }

            if (Known.TryGetValue(row.Id, out var knownId))
            {
                PlanExisting(entry, existing.GetValueOrDefault(row.Id), knownId, usedAsAdvance, usage, Carried(existingPeriods, knownId), plans, removeIds);
                continue;
            }

            var skip = row.IsDeleted ? Deleted
                : year is null ? WithoutDate
                : !Options.Includes(year.Value) ? BeforeYear
                : null;
            if (skip is not null)
            {
                SkipInvoice(entry, skip);
                continue;
            }

            plans.Add((entry, InvoiceDocumentId.New(), false));
        }

        var positionIds = plans
            .SelectMany(plan => plan.Entry.Lines)
            .Where(line => !line.IsDeleted && line.OrderPositionId > 0)
            .Select(line => line.OrderPositionId)
            .Distinct()
            .ToList();
        var positions = positionIds.Count == 0 ? [] : await LoadPositions(positionIds, cancellationToken);

        var rebuilt = new List<Guid>();
        foreach (var (entry, id, isRebuild) in plans)
        {
            if (CreateOne(entry, id, isRebuild, positions))
            {
                if (isRebuild)
                {
                    rebuilt.Add(id.Value);
                }
            }
            else if (isRebuild)
            {
                // Lässt sich die Rechnung nicht neu aufbauen, bleibt die bestehende; zugeordnet bleiben nur die verwaisten
                // Perioden, die sie schon trägt.
                removeIds.Remove(id.Value);
                _invoiceSkips[entry.Row.Id] = RebuildFailed;
                ReleaseOrphans(entry, Carried(existingPeriods, id.Value));
                if (existing.TryGetValue(entry.Row.Id, out var kept))
                {
                    NoteHeldDraft(kept, entry.Row);
                }
            }
            else
            {
                _invoiceSkips[entry.Row.Id] = BuildFailed;
                ReleaseOrphans(entry, carried: null);
            }
        }

        await KeepJournalAsync(rebuilt, cancellationToken);

        if (!Run.DryRun)
        {
            await Persist(removeIds, cancellationToken);
        }

        Context.ChangeTracker.Clear();
        Report.Batches++;
    }

    /// <summary>
    /// uebernahme/B4: Das Journal einer neu aufgebauten Rechnung (Druck, «Gutschrift angelegt»,
    /// «Aufträge geschlossen») entsteht mit denselben Ids, Zeitpunkten und Benutzern wieder; Persist
    /// entfernt es zusammen mit der alten Rechnung und speichert es mit der neuen in derselben Transaktion.
    /// </summary>
    private async Task KeepJournalAsync(List<Guid> rebuilt, CancellationToken cancellationToken)
    {
        if (rebuilt.Count == 0)
        {
            return;
        }

        var journal = await LoadJournal(rebuilt, cancellationToken);
        foreach (var entry in journal)
        {
            Context.Add(entry);
        }

        if (journal.Count > 0)
        {
            Report.Count(JournalKept, journal.Count);
        }
    }

    private void PlanExisting(
        InvoiceEntry entry,
        InvoiceDocument? invoice,
        Guid knownId,
        HashSet<Guid> usedAsAdvance,
        Dictionary<Guid, string> usage,
        HashSet<int>? carriedPeriods,
        List<(InvoiceEntry Entry, InvoiceDocumentId Id, bool IsRebuild)> plans,
        List<Guid> removeIds)
    {
        var row = entry.Row;
        NoteNumber(row);
        if (invoice is null)
        {
            // Zwischen dem Laden der Schlüssel und dem Block entfernt: nichts tun.
            Report.Unchanged++;
            AccountLines(entry.Lines);
            _invoiceSkips[row.Id] = ChangedHere;
            return;
        }

        if (invoice.IsDeleted)
        {
            Report.Unchanged++;
            Report.Count("im neuen System gelöscht; unberührt");
            SkipEntry(entry, ChangedHere);
            return;
        }

        if (!OrderImportRun.IsUntouchedSinceImport(invoice, row.Stamp) || !invoice.IsLegacy)
        {
            Report.NotUpdatedChanged++;
            Run.Findings.Add(
                row.IsDeleted
                    ? "im Altsystem inzwischen gelöscht, im neuen System aber geändert; bleibt bestehen"
                    : "im neuen System seit der Übernahme geändert; nicht nachgeführt",
                Column,
                row.Id);
            SkipEntry(entry, ChangedHere);
            return;
        }

        var legacyModifiedAt = row.Stamp.UpdatedAt is { } updated ? OrderImportRun.ToOffset(updated) : (DateTimeOffset?)null;
        var isCurrent = !row.IsDeleted && !Options.Rebuild && invoice.ModifiedAt == legacyModifiedAt && !HeadReferencesDiffer(invoice, row);
        var periodsDiffer = isCurrent && PeriodsDiffer(entry, carriedPeriods);
        var isUnchanged = isCurrent && !periodsDiffer;
        if (!isUnchanged && usedAsAdvance.Contains(knownId))
        {
            Report.NotUpdatedChanged++;
            Run.Findings.Add(UsedAsAdvance, Column, row.Id);
            SkipEntry(entry, ChangedHere);
            return;
        }

        if (row.IsDeleted)
        {
            if (usage.TryGetValue(knownId, out var usedBy))
            {
                Report.NotUpdatedChanged++;
                Run.Findings.Add($"im Altsystem inzwischen gelöscht, im neuen System aber verwendet ({usedBy}); bleibt bestehen", Column, row.Id);
                SkipEntry(entry, UsedHere);
                return;
            }

            removeIds.Add(knownId);
            Known.Remove(row.Id);
            Report.MarkedDeleted++;
            Run.Findings.Add(
                invoice.Number is null
                    ? "im Altsystem inzwischen gelöscht; im neuen System entfernt"
                    : "definitive Rechnung im Altsystem inzwischen gelöscht (F-10); im neuen System entfernt",
                Column,
                row.Id);
            SkipEntry(entry, Deleted);
            return;
        }

        if (isUnchanged)
        {
            Report.Unchanged++;
            NoteHeldDraft(invoice, row);
            AccountLines(entry.Lines);
            KeepOrphans(entry.Lines);
            return;
        }

        if (periodsDiffer)
        {
            Report.Count(PeriodsRebuild);
        }

        removeIds.Add(knownId);
        plans.Add((entry, InvoiceDocumentId.From(knownId), true));
    }

    private bool CreateOne(InvoiceEntry entry, InvoiceDocumentId id, bool isRebuild, IReadOnlyDictionary<int, OrderReportPositionTarget> positions)
    {
        var row = entry.Row;
        var lines = new List<LegacyInvoiceLineRow>(entry.Lines.Count);
        foreach (var line in entry.Lines)
        {
            if (line.IsDeleted)
            {
                SkipLine(line, RowDeleted, list: false);
            }
            else
            {
                lines.Add(line);
            }
        }

        InvoiceDocument invoice;
        try
        {
            invoice = CreateDocument(Build(row, lines, positions, id, record: true));
        }
        catch (Exception exception) when (exception is DomainException or ArgumentException)
        {
            Report.Failed++;
            Run.Findings.Add($"nicht übernommen: {exception.Message}", Column, row.Id);
            return false;
        }

        Stamp(invoice, row, lines);
        Context.Add(invoice);
        Known[row.Id] = invoice.Id.Value;
        NoteHeldDraft(invoice, row);
        if (!isRebuild)
        {
            NoteNumber(row);
            Report.Imported++;
        }
        else
        {
            Report.Updated++;
        }

        Report.Count($"{LineTable}: übernommen", lines.Count);
        Report.Count($"{PeriodTable}: übernommen", invoice.Lines.Sum(line => line.Periods.Count));
        Inspect(invoice, row, lines);
        return true;
    }

    private InvoiceHeaderData BuildHeader(LegacyInvoiceRow row, PaymentSlipKind paymentSlip, decimal rate, bool record)
    {
        var customer = row.CustomerId > 0 && Targets.Customers.TryGetValue(row.CustomerId, out var foundCustomer) ? foundCustomer : null;
        if (record)
        {
            if (row.CustomerId > 0 && customer is null)
            {
                Run.Findings.Missing("intCustomerID", "Kunde", OrderImportRun.TakenWithout, row.CustomerId, Column, row.Id);
            }

            CountEmpty(row.DossierId, "Dossier (intProjectID)");
            CountEmpty(row.CustomerId, "Kunde (intCustomerID)");
            CountEmpty(row.CurrencyId, "Währung (intCurrencyID)");
            CountEmpty(row.BankId, "Bank (intBankID)");
            if (customer is not null && row.DebtorNumber != 0 && row.DebtorNumber != customer.Number)
            {
                Run.Findings.Add("Debitorennummer der Rechnung (intSesamID) weicht von der heutigen Kundennummer ab", Column, row.Id);
            }
        }

        var addressId = Run.Reference(Targets.Addresses, row.InvoiceAddressId, "intInvoiceAddrID", "Adresse", Column, row.Id, record);
        var invoiceDate = OrderLegacyValues.Date(row.InvoiceDate);
        if (record && invoiceDate is null)
        {
            Run.Findings.Add("ohne Rechnungsdatum; das Erstelldatum eingesetzt", Column, row.Id);
        }

        var date = InvoiceDateOf(row);
        var periodEnd = OrderLegacyValues.Date(row.PeriodEndDate);
        if (record && periodEnd is null)
        {
            Report.Count("ohne Periodendatum (dtmPeriodEndDate); das Rechnungsdatum eingesetzt");
        }

        var vat = row.VatCodeId > 0 && Targets.VatCodes.TryGetValue(row.VatCodeId, out var foundVat) ? foundVat : null;
        if (record && row.VatCodeId > 0 && vat is null)
        {
            Run.Findings.Missing("intVATID", "MwSt.-Code", OrderImportRun.TakenWithout, row.VatCodeId, Column, row.Id);
        }

        return new InvoiceHeaderData
        {
            Kind = InvoiceLegacyValues.Kind(row.PaymentType),
            DossierId = Run.Reference(Targets.Dossiers, row.DossierId, "intProjectID", "Dossier", Column, row.Id, record) ?? Guid.Empty,
            TargetDossierId = Run.Reference(Targets.Dossiers, row.TargetDossierId, "intTargetProjectID", "Dossier", Column, row.Id, record),
            DepartmentId = Run.Reference(Targets.Departments, row.DepartmentId, "intCompDepID", "Bereich", Column, row.Id, record) ?? Guid.Empty,
            BranchId = Run.Reference(Targets.Branches, row.BranchId, "intCompDepBraID", "Sparte", Column, row.Id, record),
            ResponsibleUserId = Run.Reference(Targets.Users, row.ResponsibleUserId, "intInvoiceUserID", "Benutzer", Column, row.Id, record) ?? Guid.Empty,
            CustomerId = customer?.Id ?? Guid.Empty,
            InvoiceAddressId = addressId,
            InvoiceContactId = Run.Reference(Targets.Contacts, row.InvoiceContactId, "intInvoiceAddrDID", "Kontakt", Column, row.Id, record),
            AddressText = HeadTexts.Plain(InvoiceLegacyValues.StripCData(row.AddressText), InvoiceValues.AddressTextMaxLength, "strAddressText", row.Id, record),
            Language = LanguageOf(addressId, customer),
            InvoiceDate = date,
            ValueDate = OrderLegacyValues.Date(row.ValueDate),
            PeriodEndDate = periodEnd ?? date,
            PaymentTermNumber = Math.Max(0, row.PaymentTermNumber),
            CurrencyId = Run.Reference(Targets.Currencies, row.CurrencyId, "intCurrencyID", "Währung", Column, row.Id, record) ?? Guid.Empty,
            ExchangeRate = rate,
            VatCodeId = vat?.Id ?? Guid.Empty,
            BankId = Run.Reference(Targets.Banks, row.BankId, "intBankID", "Bank", Column, row.Id, record) ?? Guid.Empty,
            PaymentSlipKind = paymentSlip,
            DiscountPercent = Percent(row.DiscountPercent, "Gesamtrabatt (decDiscount)", record),
            Discount2Percent = Percent(row.Discount2Percent, "Rabattstufe 2 (decDiscount2)", record),
            Discount3Percent = Percent(row.Discount3Percent, "Rabattstufe 3 (decDiscount3)", record),
            Discount4Percent = Percent(row.Discount4Percent, "Rabattstufe 4 (decDiscount4)", record),
            HeaderText = HeadTexts.Rich(InvoiceLegacyValues.StripCData(row.HeaderText), "strHeader", row.Id, record),
            FooterText = HeadTexts.Rich(InvoiceLegacyValues.StripCData(row.FooterText), "strFooter", row.Id, record),
            AdvanceAmount = row.AdvanceAmount,
            AdvanceAmountForeign = row.AdvanceAmountForeign,
            IsSeries = row.IsSeries,
        };
    }

    private InvoiceLegacyLineData BuildLine(
        LegacyInvoiceRow head,
        InvoiceHeaderData header,
        bool isDraft,
        LegacyInvoiceLineRow line,
        int sequence,
        IReadOnlyDictionary<int, OrderReportPositionTarget> positions,
        bool record)
    {
        var item = line.ItemId > 0 && Targets.Items.TryGetValue(line.ItemId, out var foundItem) ? foundItem : null;
        if (record && item is null)
        {
            if (line.ItemId > 0)
            {
                Run.Findings.Missing("intItemID", "Artikel", "übernommen ohne Artikel (Bezeichnung aus dem Altsystem)", line.ItemId, LineColumn, line.Id);
            }
            else
            {
                Report.Count("Position ohne Artikel (intItemID leer oder 0); übernommen ohne Artikel");
            }
        }

        var userText = LineTexts.Line(InvoiceLegacyValues.StripCData(line.ItemText), InvoiceValues.ItemNameMaxLength, "strDummyItemDesc", line.Id, record);
        var itemName = userText.Length > 0 ? userText
            : item is not null ? item.NameIn(header.Language)
            : string.Create(CultureInfo.InvariantCulture, $"Artikel {line.ItemId}");

        var order = line.OrderId > 0 && Targets.Orders.TryGetValue(line.OrderId, out var foundOrder) ? foundOrder : null;
        if (record && line.OrderId > 0 && order is null)
        {
            Run.Findings.Missing("intOrderID", "Auftrag", OrderImportRun.TakenWithout, line.OrderId, LineColumn, line.Id);
        }

        Guid? positionId = null;
        if (line.OrderPositionId > 0)
        {
            if (positions.TryGetValue(line.OrderPositionId, out var position))
            {
                positionId = position.Id;
            }
            else if (record)
            {
                Run.Findings.Missing("intOrderDID", "Auftragsposition", OrderImportRun.TakenWithout, line.OrderPositionId, LineColumn, line.Id);
            }
        }

        Guid? taskId = null;
        if (line.TaskId > 0)
        {
            taskId = Run.Reference(Targets.Tasks, line.TaskId, "intOrderTaskID", "Etappe", LineColumn, line.Id, record);
        }
        else if (record && line.ReportId > 0)
        {
            Report.Count("Position mit Rückmeldung (intPostOrderTaskID), die es im Altsystem nicht mehr gibt; ohne Etappe und Stichtag übernommen");
        }

        var vat = line.VatCodeId > 0 && Targets.VatCodes.TryGetValue(line.VatCodeId, out var foundVat) ? foundVat : null;
        if (record && line.VatCodeId > 0 && vat is null)
        {
            Run.Findings.Missing("intVATID", "MwSt.-Code", OrderImportRun.TakenWithout, line.VatCodeId, LineColumn, line.Id);
        }

        var accountNumber = InvoiceValues.Truncate((line.AccountNumber ?? string.Empty).Trim(), InvoiceValues.LedgerAccountNumberMaxLength);
        var periods = PeriodsOf(line.Id);
        var data = new InvoiceLineData
        {
            Id = InvoiceLineId.New(),
            Sequence = sequence,
            Origin = InvoiceLegacyValues.Origin(line.OrderPositionId > 0, periods.Count > 0),
            OrderId = order?.Id,
            OrderNumber = order?.Number ?? 0,
            OrderReference = InvoiceValues.Truncate(order?.Reference.Trim(), InvoiceValues.OrderReferenceMaxLength),
            OrderTaskId = taskId,
            DocumentNumber = line.DocumentNumber,
            OrderPositionId = positionId,
            ItemId = item?.Id ?? Guid.Empty,
            ItemNumber = InvoiceValues.Truncate(item?.Number.Trim(), InvoiceValues.ItemNumberMaxLength),
            ItemName = itemName,
            UnitNumber = item?.UnitNumber ?? 0,
            IsOverwritable = item?.IsOverwritable ?? false,
            IsDiscountAllowed = item?.IsDiscountAllowed ?? false,
            IsFlatPrice = item?.IsFlatPrice ?? false,
            Kind = item?.Kind ?? PriceLineKind.Other,
            TextBlock = LineTexts.Rich(InvoiceLegacyValues.StripCData(line.TextBlock), "strTextBlock", line.Id, record),
            LedgerAccountId = accountNumber.Length > 0 && Targets.LedgerAccounts.TryGetValue(accountNumber, out var accountId) ? accountId : null,
            LedgerAccountNumber = accountNumber,
            Quantity = line.Quantity,
            Factor = line.Factor,
            UnitPrice = line.UnitPrice,
            UnitPriceForeign = line.UnitPriceForeign,
            DiscountPercent = Percent(line.DiscountPercent, "Rabatt der Position (decDiscount)", record),
            VatCodeId = vat?.Id,
            VatRatePercent = line.VatRatePercent,
            VatKey = InvoiceValues.Truncate(vat?.VatKey.Trim(), InvoiceValues.VatKeyMaxLength),
            ServiceDate = InvoiceLegacyValues.ServiceDate(line.ReportDate),
            DateFrom = OrderLegacyValues.Date(line.DateFrom),
            DateTo = OrderLegacyValues.Date(line.DateTo),
            IsFinalInvoice = line.IsFinalInvoice,
            HasReturns = InvoiceLegacyValues.HasReturns(line.ReturnDeliveries),
            IsAdvance = Options.IsAdvanceAccount(accountNumber),
            Periods = [.. periods.OrderBy(period => period.Id).Select(period => BuildPeriod(head, header, isDraft, line, period, item, record))],
        };

        if (record)
        {
            if (accountNumber.Length > 0 && data.LedgerAccountId is null)
            {
                Report.Count("Kontonummer ohne eindeutiges Buchungskonto der Kontoart 1; nur die Nummer übernommen");
            }

            if (data.IsAdvance)
            {
                Report.Count("Akontopositionen (Konto aus --advance-accounts)");
            }

            CountUnusedLineColumns(head, line);
        }

        var discountHome = line.Discount1Amount + line.Discount2Amount + line.Discount3Amount + line.Discount4Amount;
        var discountForeign = line.Discount1AmountForeign + line.Discount2AmountForeign + line.Discount3AmountForeign + line.Discount4AmountForeign;
        return new InvoiceLegacyLineData
        {
            Line = data,
            LegacyId = line.Id,
            Home = new PriceAmounts(
                line.NetAmount,
                line.Discount1Amount,
                line.Discount2Amount,
                line.Discount3Amount,
                line.Discount4Amount,
                line.NetAmount - discountHome),
            Foreign = new PriceAmounts(
                line.NetAmountForeign,
                line.Discount1AmountForeign,
                line.Discount2AmountForeign,
                line.Discount3AmountForeign,
                line.Discount4AmountForeign,
                line.NetAmountForeign - discountForeign),
            VatAmount = line.VatAmount,
            VatAmountForeign = line.VatAmountForeign,
            GrossAmount = line.GrossAmount,
            GrossAmountForeign = line.GrossAmountForeign,
        };
    }

    /// <summary>
    /// Eine Periode der Position. Periodenzahl nach F-23 und Daten nach Fehler A des Berichts
    /// Mietperioden (Regeln und Begründung in <see cref="InvoiceLegacyPeriods"/>); jede ersetzte Angabe
    /// steht mit dem Schlüssel der Periode im Bericht.
    /// </summary>
    private InvoiceLinePeriodData BuildPeriod(
        LegacyInvoiceRow head,
        InvoiceHeaderData header,
        bool isDraft,
        LegacyInvoiceLineRow line,
        LegacyInvoiceLinePeriodRow period,
        InvoiceItemTarget? lineItem,
        bool record)
    {
        var item = period.ItemId == line.ItemId ? lineItem
            : period.ItemId > 0 && Targets.Items.TryGetValue(period.ItemId, out var found) ? found
            : null;
        var order = period.OrderId > 0 && Targets.Orders.TryGetValue(period.OrderId, out var foundOrder) ? foundOrder : null;
        var (count, countSource, dates) = PeriodValues(head, line, period);
        if (record)
        {
            _accountedPeriods.Add(period.Id);
            RecordPeriod(period, dates, countSource);
            if (isDraft && header.Kind == InvoiceKind.Invoice && period.RentAccountLineId > 0)
            {
                Report.Count(DraftPeriods);
                if (dates.DateTo > header.PeriodEndDate.AddMonths(InvoiceLegacyPeriods.DraftFarAheadMonths))
                {
                    Run.Findings.Add(DraftPeriodFarAhead, PeriodColumn, period.Id);
                }
            }

            if (period.ItemId > 0 && item is null)
            {
                Run.Findings.Missing("intItemID", "Artikel", OrderImportRun.TakenWithout, period.ItemId, PeriodColumn, period.Id);
            }
        }

        return new InvoiceLinePeriodData
        {
            OrderId = order?.Id,
            ItemId = item?.Id ?? Guid.Empty,
            LegacyRentAccountLineId = period.RentAccountLineId > 0 ? period.RentAccountLineId : null,
            Period = count,
            Quantity = period.Quantity,
            DateFrom = dates.DateFrom,
            DateTo = dates.DateTo,
            IsFinalInvoice = period.IsFinalInvoice,
            LegacyId = period.Id,
        };
    }

    /// <summary>Befunde und Zählungen zu Daten und Periodenzahl einer Periode (Fehler A, F-23).</summary>
    private void RecordPeriod(LegacyInvoiceLinePeriodRow period, InvoiceLegacyPeriodDates dates, InvoiceLegacyPeriodCountSource countSource)
    {
        if (dates.IsFromMissing || dates.IsToMissing)
        {
            Run.Findings.Add(
                dates.IsFromMissing && dates.IsToMissing ? PeriodWithoutDates : dates.IsFromMissing ? PeriodWithoutFrom : PeriodWithoutTo,
                PeriodColumn,
                period.Id);
            if (dates.IsToMissing)
            {
                Report.Count("Periode ohne Datum bis: «bis» aus " + Describe(dates.ToSource));
            }

            if (dates.IsFromMissing)
            {
                Report.Count("Periode ohne Datum von: «von» aus " + Describe(dates.FromSource));
            }
        }

        if (countSource == InvoiceLegacyPeriodCountSource.LineFactor)
        {
            Report.Count(PeriodCountFromFactor);
        }
        else if (countSource == InvoiceLegacyPeriodCountSource.Mismatch)
        {
            Run.Findings.Add(PeriodCountMismatch, PeriodColumn, period.Id);
        }
    }

    /// <summary>
    /// Periodenzahl (F-23) und Daten (Fehler A) einer Periode nach <see cref="InvoiceLegacyPeriods"/>; dieselben
    /// Werte für den Beleg (<see cref="BuildPeriod"/>) und für die Prüfung auf Überschneidungen.
    /// </summary>
    private (decimal Count, InvoiceLegacyPeriodCountSource CountSource, InvoiceLegacyPeriodDates Dates) PeriodValues(
        LegacyInvoiceRow head,
        LegacyInvoiceLineRow line,
        LegacyInvoiceLinePeriodRow period)
    {
        var (count, countSource) = InvoiceLegacyPeriods.Count(period.Period, line.Factor);
        var dates = InvoiceLegacyPeriods.Dates(
            OrderLegacyValues.Date(period.DateFrom),
            OrderLegacyValues.Date(period.DateTo),
            OrderLegacyValues.Date(line.DateFrom),
            OrderLegacyValues.Date(line.DateTo),
            OrderLegacyValues.Date(head.PeriodEndDate),
            InvoiceDateOf(head),
            count,
            day => LatestEndBefore(period.RentAccountLineId, day));
        return (count, countSource, dates);
    }

    /// <summary>Rechnungsdatum, sonst Erstelldatum, sonst heute (wie das Rechnungsdatum des Belegs).</summary>
    private DateOnly InvoiceDateOf(LegacyInvoiceRow row) =>
        OrderLegacyValues.Date(row.InvoiceDate) ?? OrderLegacyValues.Date(row.Stamp.CreatedAt) ?? DateOnly.FromDateTime(Run.Now.UtcDateTime);

    /// <summary>
    /// Merkt die Perioden mit Mietkonto-Position einer nicht gelöschten Rechnung «Rechnung» dieser Firma für
    /// <see cref="FinishDraftOverlaps"/>, unabhängig davon, ob dieser Lauf sie übernimmt: Verbucht zählt wie
    /// «fakturiert bis» im Export des Mietkontos (Status 40, 45 oder eine Nummer, auch vor dem Stichjahr),
    /// ein Entwurf nur, wenn er danach als übernommener Entwurf besteht (<see cref="NoteHeldDraft"/>).
    /// Gutschriften bleiben draussen wie in der Sperre (R-86 nur für die Rechnungsart «Rechnung»).
    /// </summary>
    /// <remarks>
    /// Eine verbuchte Rechnung bringt auch ihre verwaisten Perioden mit, die keiner Zeile zugeordnet sind (keine Zeile,
    /// mehrdeutig; Nachprüfung PE, offen 2): Das Altsystem und «fakturiert bis» (A-121) zählen sie als verrechnet, ein
    /// Entwurf über dieselbe Zeit wäre nach dem Abschliessen doppelt verrechnet. Überholte nicht: Ihre Zeit hat die Zeile
    /// nie verrechnet (<see cref="InvoiceLegacyOrphanPeriods.IsSuperseded"/>), sie stünde sonst als falsche Überschneidung
    /// im Bericht. Doppel auch nicht: Ihre Zeit trägt die gleiche, die an die Zeile kam (C-096 (4)). «von» und «bis» wie
    /// beim Beleg, ohne Zeile (Fehler A; «bis» sonst aus dem Periodenende der Rechnung, wie A-121).
    /// </remarks>
    private void NoteRentSpans(InvoiceEntry entry)
    {
        var row = entry.Row;
        if (row.IsDeleted || InvoiceLegacyValues.Kind(row.PaymentType) != InvoiceKind.Invoice)
        {
            return;
        }

        var isDraft = IsDraft(row);
        foreach (var line in entry.Lines)
        {
            if (line.IsDeleted)
            {
                continue;
            }

            // Mit den zugeordneten Perioden ohne Position (Fehler E): Sie stehen nach der Übernahme an der Zeile.
            foreach (var period in PeriodsOf(line.Id))
            {
                if (period.RentAccountLineId > 0 && Run.BelongsToCompany(period))
                {
                    var (_, _, dates) = PeriodValues(row, line, period);
                    _rentSpans.Add(new InvoiceLegacyRentSpan(period.Id, row.Id, period.RentAccountLineId, dates.DateFrom, dates.DateTo, isDraft));
                }
            }
        }

        if (isDraft || !_orphansByInvoice.TryGetValue(row.Id, out var orphans))
        {
            return;
        }

        foreach (var orphan in orphans)
        {
            if (orphan.RentAccountLineId <= 0
                || !_orphanMatches.TryGetValue(orphan.Id, out var match)
                || match.Outcome == InvoiceLegacyOrphanOutcome.Assigned
                || InvoiceLegacyOrphanPeriods.IsSuperseded(match.Outcome))
            {
                continue;
            }

            var dates = InvoiceLegacyPeriods.Dates(
                OrderLegacyValues.Date(orphan.DateFrom),
                OrderLegacyValues.Date(orphan.DateTo),
                lineFrom: null,
                lineTo: null,
                OrderLegacyValues.Date(row.PeriodEndDate),
                InvoiceDateOf(row),
                orphan.Period,
                day => LatestEndBefore(orphan.RentAccountLineId, day));
            _rentSpans.Add(new InvoiceLegacyRentSpan(orphan.Id, row.Id, orphan.RentAccountLineId, dates.DateFrom, dates.DateTo, IsDraft: false));
            Report.Count(BookedOrphanSpans);
        }
    }

    /// <summary>Die Rechnung ist ein Entwurf (Status 35 ohne Nummer), wie der Beleg ihn setzt.</summary>
    private static bool IsDraft(LegacyInvoiceRow row) =>
        InvoiceLegacyValues.Status(row.Status, InvoiceLegacyValues.Number(row.Number) is not null).Status == InvoiceStatus.Draft;

    /// <summary>Fehler E, Bericht: der Zustand der Rechnung für die Detailausgabe, nur für Rechnungen mit verwaisten Perioden.</summary>
    private void NoteOrphanInvoiceState(LegacyInvoiceRow row)
    {
        if (_orphansByInvoice.ContainsKey(row.Id))
        {
            _orphanInvoiceStates[row.Id] = InvoiceLegacyValues.Kind(row.PaymentType) != InvoiceKind.Invoice ? "Gutschrift"
                : IsDraft(row) ? "Entwurf"
                : "verbucht";
        }
    }

    /// <summary>Die Rechnung besteht nach diesem Lauf als übernommener Entwurf der Art «Rechnung» in Helios.</summary>
    private void NoteHeldDraft(InvoiceDocument invoice, LegacyInvoiceRow row)
    {
        if (invoice.IsLegacy && invoice.Status == InvoiceStatus.Draft && invoice.Kind == InvoiceKind.Invoice)
        {
            _heldDrafts.Add(row.Id);
        }
    }

    /// <summary>
    /// Fehler E: ordnet die verwaisten Perioden der Rechnung ihren Zeilen zu (<see cref="InvoiceLegacyOrphanPeriods.Match"/>),
    /// bevor die Rechnung geplant wird; hängt nur am Export, nicht daran, ob dieser Lauf die Rechnung übernimmt.
    /// </summary>
    private void MatchOrphans(InvoiceEntry entry)
    {
        if (!_orphansByInvoice.TryGetValue(entry.Row.Id, out var orphans))
        {
            return;
        }

        var matches = InvoiceLegacyOrphanPeriods.Match(
            entry.Lines,
            orphans,
            lineId => _periodsByLine.TryGetValue(lineId, out var own) ? own : []);
        var byId = orphans.ToDictionary(period => period.Id);
        foreach (var match in matches)
        {
            _orphanMatches[match.PeriodId] = match;
            if (match.Outcome == InvoiceLegacyOrphanOutcome.Assigned)
            {
                Add(_reassignedByLine, match.LineId, byId[match.PeriodId]);
            }
        }
    }

    /// <summary>Die Perioden einer Zeile: die eigenen und die ihr zugeordneten verwaisten (Fehler E), nach Schlüssel.</summary>
    private IReadOnlyList<LegacyInvoiceLinePeriodRow> PeriodsOf(int lineId)
    {
        var own = _periodsByLine.TryGetValue(lineId, out var list) ? list : null;
        if (!_reassignedByLine.TryGetValue(lineId, out var moved))
        {
            return own ?? [];
        }

        return [.. (own ?? []).Concat(moved).OrderBy(period => period.Id)];
    }

    /// <summary>
    /// Die bereits übernommene Rechnung trägt nicht genau die Perioden, die der Export ihr heute gibt: die eigenen und die
    /// zugeordneten verwaisten ihrer nicht gelöschten Zeilen, wie <see cref="Build"/> sie bildet (Nachprüfung PE, offen 4).
    /// Es fehlt eine (z. B. eine zugeordnete aus einem Lauf vor Fehler E), oder eine hängt an, die nicht mehr zuzuordnen,
    /// im Altsystem gelöscht oder nicht mehr im Export ist. <paramref name="carried"/> <c>null</c>: keine Prüfung.
    /// </summary>
    private bool PeriodsDiffer(InvoiceEntry entry, HashSet<int>? carried)
    {
        if (carried is null)
        {
            return false;
        }

        var expected = new HashSet<int>();
        foreach (var line in entry.Lines)
        {
            if (!line.IsDeleted)
            {
                expected.UnionWith(PeriodsOf(line.Id).Select(period => period.Id));
            }
        }

        return !expected.SetEquals(carried);
    }

    /// <summary>Die alten Schlüssel der Perioden, die die bestehende Rechnung trägt; <c>null</c> ohne <see cref="LoadPeriodLegacyIds"/>.</summary>
    private static HashSet<int>? Carried(Dictionary<Guid, HashSet<int>>? existingPeriods, Guid invoiceId) =>
        existingPeriods is null ? null
        : existingPeriods.TryGetValue(invoiceId, out var carried) ? carried
        : [];

    /// <summary>
    /// Nachprüfung PE, offen 3: Die Rechnung liess sich nicht (neu) aufbauen. <see cref="BuildPeriod"/> hat ihre zugeordneten
    /// verwaisten Perioden schon vermerkt; sie gelten nicht als zugeordnet, ausser die bestehende Rechnung trägt sie
    /// (<paramref name="carried"/>, gescheiterter Neuaufbau): dann unverändert. Die übrigen stehen in <see cref="FinishPeriods"/>
    /// mit dem Grund der Rechnung im Bericht.
    /// </summary>
    private void ReleaseOrphans(InvoiceEntry entry, HashSet<int>? carried)
    {
        foreach (var line in entry.Lines)
        {
            if (line.IsDeleted || !_reassignedByLine.TryGetValue(line.Id, out var moved))
            {
                continue;
            }

            foreach (var period in moved)
            {
                if (carried?.Contains(period.Id) == true)
                {
                    _accountedPeriods.Add(period.Id);
                    _orphansKept.Add(period.Id);
                }
                else
                {
                    _accountedPeriods.Remove(period.Id);
                }
            }
        }
    }

    /// <summary>Die zugeordneten verwaisten Perioden einer unveränderten Rechnung: Sie trägt sie schon (<see cref="PeriodsDiffer"/>).</summary>
    private void KeepOrphans(IEnumerable<LegacyInvoiceLineRow> lines)
    {
        foreach (var line in lines)
        {
            if (line.IsDeleted || !_reassignedByLine.TryGetValue(line.Id, out var moved))
            {
                continue;
            }

            foreach (var period in moved)
            {
                _accountedPeriods.Add(period.Id);
                _orphansKept.Add(period.Id);
            }
        }
    }

    /// <summary>Grund im Bericht, aus dem eine verwaiste Periode nicht übernommen ist: zuerst der ihrer Rechnung.</summary>
    private string OrphanReason(LegacyInvoiceLinePeriodRow period)
    {
        if (period.InvoiceId <= 0)
        {
            return WithoutInvoice;
        }

        if (_invoiceSkips.TryGetValue(period.InvoiceId, out var skipped))
        {
            return $"Rechnung nicht übernommen ({skipped})";
        }

        // Ohne Ergebnis stand die Rechnung nicht im Export.
        if (!_orphanMatches.TryGetValue(period.Id, out var match))
        {
            return $"Rechnung nicht übernommen ({InvoiceMissing})";
        }

        return match.Outcome == InvoiceLegacyOrphanOutcome.Assigned
            ? "Rechnung nicht übernommen"
            : InvoiceLegacyOrphanPeriods.Reason(match.Outcome);
    }

    private static void Add(Dictionary<int, List<LegacyInvoiceLinePeriodRow>> map, int key, LegacyInvoiceLinePeriodRow period)
    {
        if (!map.TryGetValue(key, out var list))
        {
            list = [];
            map[key] = list;
        }

        list.Add(period);
    }

    /// <summary>
    /// Fehler C, Nachprüfung RU offen 1: Perioden übernommener Entwürfe, die sich mit einer verbuchten
    /// Periode oder mit der Periode eines anderen übernommenen Entwurfs derselben Mietkonto-Position
    /// überschneiden, stehen mit ihrem Schlüssel im Bericht. Hängt nur vom Export und vom Bestand ab, nicht
    /// davon, ob dieser Lauf die Rechnung neu aufbaut; der Fachbereich bereinigt sie vor dem Abschliessen.
    /// </summary>
    private void FinishDraftOverlaps()
    {
        var (withBooked, withDraft) = InvoiceLegacyPeriods.DraftOverlaps(
            _rentSpans.Where(span => !span.IsDraft || _heldDrafts.Contains(span.InvoiceId)));
        foreach (var id in withBooked)
        {
            Run.Findings.Add(DraftPeriodOverlapsBooked, PeriodColumn, id);
        }

        foreach (var id in withDraft)
        {
            Run.Findings.Add(DraftPeriodOverlapsDraft, PeriodColumn, id);
        }
    }

    /// <summary>Das späteste «bis» einer datierten Periode der Mietkonto-Position vor <paramref name="day"/>.</summary>
    private DateOnly? LatestEndBefore(int rentAccountLineId, DateOnly day)
    {
        if (rentAccountLineId <= 0 || !_datedEnds.TryGetValue(rentAccountLineId, out var ends))
        {
            return null;
        }

        for (var index = ends.Count - 1; index >= 0; index--)
        {
            if (ends[index] < day)
            {
                return ends[index];
            }
        }

        return null;
    }

    private static string Describe(InvoiceLegacyDateSource source) => source switch
    {
        InvoiceLegacyDateSource.Line => "der Position",
        InvoiceLegacyDateSource.InvoicePeriodEnd => "dem Periodenende der Rechnung",
        InvoiceLegacyDateSource.InvoiceDate => "dem Rechnungsdatum (Rechnung ohne Periodenende)",
        InvoiceLegacyDateSource.PreviousPeriod => "dem Tag nach dem spätesten «bis» der früheren Perioden der Mietkonto-Position",
        InvoiceLegacyDateSource.PeriodCount => "der Periodenzahl (vom Tag nach «bis» zurückgerechnet)",
        _ => "der Periode",
    };

    /// <summary>Die Prüfungen aus Entwurf 7.6; nur Zahlen und alte Schlüssel.</summary>
    private void Inspect(InvoiceDocument invoice, LegacyInvoiceRow row, List<LegacyInvoiceLineRow> lines)
    {
        Report.Count(string.Create(CultureInfo.InvariantCulture, $"übernommen: Status {invoice.Status}"));
        if (invoice.Status == InvoiceStatus.Final && invoice.Number is null)
        {
            Run.Findings.Add("Status 45 ohne Rechnungsnummer", Column, row.Id);
        }

        if (invoice.Status == InvoiceStatus.Final && row.IsReadyForTransfer != 1)
        {
            Report.Count("Status 45 ohne Kennzeichen der Übergabe (IsReadyForTransfer ≠ 1, F-26); gilt als übergeben");
        }

        if (invoice.Status == InvoiceStatus.Draft && invoice.InvoiceDate < Today.AddYears(-1))
        {
            Run.Findings.Add("Entwurf älter als ein Jahr", Column, row.Id);
        }

        if (invoice.IsSeries)
        {
            Report.Count("Serienrechnungen (IsInvoiceSeries); übernommen ohne Lauf");
        }

        if (lines.Count == 0)
        {
            Report.Count("Rechnungen ohne Position");
        }
        else if (InvoiceLegacyValues.HeadDiffersFromLines(row.GrossAmount, lines.Sum(line => line.GrossAmount), row.RoundingDifference))
        {
            Run.Findings.Add("Summe der Zeilen-Gesamtbeträge minus Rundung weicht um mehr als 0.05 vom Gesamtbetrag des Kopfs ab", Column, row.Id);
        }

        foreach (var line in invoice.Lines)
        {
            if (line.VatCodeId is not { } codeId)
            {
                Report.Count("Positionen ohne MwSt.-Code");
                continue;
            }

            if (line.VatRatePercent is null or 0m)
            {
                var date = line.ServiceDate ?? invoice.ValueDate ?? invoice.InvoiceDate;
                var code = Targets.VatCodes.Values.FirstOrDefault(target => target.Id == codeId);
                if (code?.RateOn(date) is > 0m && line.LegacyId is { } lineId)
                {
                    Run.Findings.Add("Satz 0 bei einem MwSt.-Code, der am Stichtag einen Satz hatte (Reg. C-011); unverändert übernommen", LineColumn, lineId);
                }
            }
        }

        CountUnusedHeadColumns(row);
        Recalculate(invoice);
    }

    /// <summary>
    /// Rechnet die Rechnung zum Vergleich neu und zählt je Grund, wie viele abweichen (Entwurf 7.2).
    /// Das Ergebnis wird nie gespeichert.
    /// </summary>
    private void Recalculate(InvoiceDocument invoice)
    {
        var group = invoice.Status == InvoiceStatus.Draft ? "Entwürfe" : "Belege";
        InvoiceAmountsResult recalculated;
        try
        {
            // Wie InvoiceComposer: Die 5-Rappen-Rundung hängt an der Hauswährung CHF, auch bei einer
            // Rechnung in Fremdwährung (R-48).
            recalculated = InvoiceAmounts.Calculate(invoice.ToAmountsInput(Targets.RoundTotalsToFiveCentimes), new PricingOptions());
        }
        catch (Exception exception) when (exception is DomainException or ArgumentException or OverflowException)
        {
            Report.Count($"Neuberechnung nicht möglich ({group})");
            return;
        }

        var difference = InvoiceLegacyValues.Compare(invoice.NetAmount, invoice.DiscountAmount, invoice.VatAmount, invoice.GrossAmount, recalculated);
        if (!difference.Any)
        {
            return;
        }

        Report.Count($"Neuberechnung weicht um mehr als 0.05 ab ({group}); gespeicherte Beträge unverändert");
        Count(difference.GrossDiffers, $"Neuberechnung ({group}): Gesamtbetrag weicht ab");
        Count(difference.VatDiffers, $"Neuberechnung ({group}): MwSt. weicht ab");
        Count(difference.NetDiffers, $"Neuberechnung ({group}): Netto weicht ab");
        Count(difference.DiscountDiffers, $"Neuberechnung ({group}): Rabatt weicht ab");
    }

    private void Stamp(InvoiceDocument invoice, LegacyInvoiceRow row, List<LegacyInvoiceLineRow> lines)
    {
        Run.Stamp(invoice, row.Stamp);
        var lineStamps = lines.ToDictionary(line => line.Id, line => line.Stamp);
        foreach (var line in invoice.Lines)
        {
            Run.Stamp(line, line.LegacyId is { } lineId && lineStamps.TryGetValue(lineId, out var stamp) ? stamp : row.Stamp);
            foreach (var period in line.Periods)
            {
                var periodRow = period.LegacyId is { } periodId
                    ? PeriodsOf(line.LegacyId ?? 0).FirstOrDefault(candidate => candidate.Id == periodId)
                    : null;
                Run.Stamp(period, periodRow?.Stamp ?? row.Stamp);
            }
        }

        foreach (var total in invoice.VatTotals)
        {
            Run.Stamp(total, row.Stamp);
        }
    }

    /// <summary>Ein Verweis des Kopfs ist heute anders zuordenbar als beim letzten Lauf (z. B. Dossier nachträglich übernommen).</summary>
    private bool HeadReferencesDiffer(InvoiceDocument invoice, LegacyInvoiceRow row)
    {
        var customer = row.CustomerId > 0 && Targets.Customers.TryGetValue(row.CustomerId, out var found) ? found.Id : Guid.Empty;
        var vat = row.VatCodeId > 0 && Targets.VatCodes.TryGetValue(row.VatCodeId, out var foundVat) ? foundVat.Id : Guid.Empty;
        return invoice.DossierId != Quiet(Targets.Dossiers, row.DossierId)
            || (invoice.TargetDossierId ?? Guid.Empty) != Quiet(Targets.Dossiers, row.TargetDossierId)
            || invoice.DepartmentId != Quiet(Targets.Departments, row.DepartmentId)
            || (invoice.BranchId ?? Guid.Empty) != Quiet(Targets.Branches, row.BranchId)
            || invoice.ResponsibleUserId != Quiet(Targets.Users, row.ResponsibleUserId)
            || invoice.CustomerId != customer
            || (invoice.InvoiceAddressId ?? Guid.Empty) != Quiet(Targets.Addresses, row.InvoiceAddressId)
            || (invoice.InvoiceContactId ?? Guid.Empty) != Quiet(Targets.Contacts, row.InvoiceContactId)
            || invoice.CurrencyId != Quiet(Targets.Currencies, row.CurrencyId)
            || invoice.VatCodeId != vat
            || invoice.BankId != Quiet(Targets.Banks, row.BankId);
    }

    private static Guid Quiet(IReadOnlyDictionary<int, Guid> map, int legacyId) =>
        legacyId > 0 && map.TryGetValue(legacyId, out var id) ? id : Guid.Empty;

    /// <summary>Sprache der Rechnungsadresse, sonst der Kundenadresse, sonst Deutsch (Entwurf 3.1).</summary>
    private string LanguageOf(Guid? invoiceAddressId, InvoiceCustomerTarget? customer)
    {
        if (invoiceAddressId is { } addressId && Targets.AddressLanguages.TryGetValue(addressId, out var language) && !string.IsNullOrWhiteSpace(language))
        {
            return InvoiceLanguages.NormalizeOrDefault(language);
        }

        return customer?.AddressId is { } customerAddressId && Targets.AddressLanguages.TryGetValue(customerAddressId, out var customerLanguage)
            ? InvoiceLanguages.NormalizeOrDefault(customerLanguage)
            : InvoiceLanguages.Default;
    }

    private decimal Percent(decimal legacyValue, string field, bool record)
    {
        var (value, isOutOfRange) = InvoiceLegacyValues.Percent(legacyValue);
        if (record && isOutOfRange)
        {
            Report.Count($"{field} ausserhalb 0 bis 100; unverändert übernommen");
        }

        return value;
    }

    private void CountEmpty(int legacyId, string what)
    {
        if (legacyId <= 0)
        {
            Report.Count($"Rechnungen ohne {what}");
        }
    }

    private void Count(bool condition, string key)
    {
        if (condition)
        {
            Report.Count(key);
        }
    }

    /// <summary>Spalten ohne Feld im neuen System (Entwurf 7.5): wie viele Rechnungen einen Wert tragen.</summary>
    private void CountUnusedHeadColumns(LegacyInvoiceRow row)
    {
        Count(row.TargetDepartmentId > 0, "nicht übernommene Spalte mit Wert: intTargetCompDepID");
        Count(row.TargetBranchId > 0, "nicht übernommene Spalte mit Wert: intTargetCompDepBraID");
        Count(row.IsCashInvoice, "nicht übernommene Spalte mit Wert: IsCashInvoice");
        Count(row.IsExport, "nicht übernommene Spalte mit Wert: IsExport");
        Count(row.AlternateCompanyId > 0, "nicht übernommene Spalte mit Wert: intAlternateCompanyID");
        Count(row.IsLedgerTransferDateFilled, "nicht übernommene Spalte mit Wert: dtmSesamTransferDate");
        Count(row.IsPrintedDateFilled, "nicht übernommene Spalte mit Wert: dtmPrintedDate");
    }

    private void CountUnusedLineColumns(LegacyInvoiceRow head, LegacyInvoiceLineRow line)
    {
        Count(line.Kilometres != 0m, "nicht übernommene Spalte mit Wert: decKm");
        Count(line.LineRate != 0m && line.LineRate != (head.ExchangeRate ?? 0m), "nicht übernommene Spalte: decRate der Position weicht vom Kurs des Kopfs ab");
        Count(line.DepartmentId > 0 && line.DepartmentId != head.DepartmentId, "nicht übernommene Spalte: Bereich der Position weicht vom Kopf ab");
        Count(line.BranchId > 0 && line.BranchId != head.BranchId, "nicht übernommene Spalte: Sparte der Position weicht vom Kopf ab");
    }

    private void SkipInvoice(InvoiceEntry entry, string reason)
    {
        var row = entry.Row;
        if (row.IsDeleted)
        {
            Report.SkippedDeleted++;
            if (row.Number > 0)
            {
                Run.Findings.Add("gelöschte Rechnung mit Rechnungsnummer (definitive Rechnung gelöscht, F-10); nicht übernommen", Column, row.Id);
            }
        }
        else
        {
            Report.NotImported++;
            if (reason == WithoutDate)
            {
                Run.Findings.Add(WithoutDate + "; nicht übernommen", Column, row.Id);
            }
        }

        Report.Count($"{InvoiceTable} nicht übernommen: {reason}");
        SkipEntry(entry, reason);
    }

    /// <summary>Die Rechnung wird nicht (neu) aufgebaut: ihre Positionen mit dem Grund, ihre verwaisten Perioden danach in <see cref="FinishPeriods"/>.</summary>
    private void SkipEntry(InvoiceEntry entry, string reason)
    {
        _invoiceSkips[entry.Row.Id] = reason;
        SkipLines(entry.Lines, reason, list: false);
    }

    private void SkipLines(IEnumerable<LegacyInvoiceLineRow> lines, string reason, bool list)
    {
        foreach (var line in lines)
        {
            SkipLine(line, reason, list);
        }
    }

    private void SkipLine(LegacyInvoiceLineRow line, string reason, bool list)
    {
        Report.Count($"{LineTable} nicht übernommen: {reason}");
        if (list)
        {
            Run.Findings.Add($"Position: {reason}; nicht übernommen", LineColumn, line.Id);
        }

        if (_periodsByLine.TryGetValue(line.Id, out var periods))
        {
            foreach (var period in periods)
            {
                if (_accountedPeriods.Add(period.Id))
                {
                    Report.Count($"{PeriodTable} nicht übernommen: Position nicht übernommen ({reason})");
                }
            }
        }
    }

    /// <summary>Positionen einer unverändert bestehenden Rechnung: bereits übernommen, nichts zu zählen ausser «unverändert».</summary>
    private void AccountLines(IEnumerable<LegacyInvoiceLineRow> lines)
    {
        foreach (var line in lines)
        {
            if (line.IsDeleted)
            {
                continue;
            }

            Report.Count($"{LineTable}: unverändert (Rechnung bereits übernommen)");
            if (_periodsByLine.TryGetValue(line.Id, out var periods))
            {
                foreach (var period in periods)
                {
                    _accountedPeriods.Add(period.Id);
                }
            }
        }
    }

    /// <summary>
    /// Perioden, die keine übernommene Position verbraucht hat, je Grund. Verwaiste Perioden (Fehler E) je Ergebnis:
    /// zugeordnet (neu oder schon an der unveränderten Rechnung; eine Zeile des Berichts mit jedem Paar «Periode →
    /// Zeile») oder nicht übernommen mit Grund und Schlüssel; an einem übernommenen Entwurf zusätzlich
    /// <see cref="DraftOrphanNotLocked"/>. Jede steht in der Detailausgabe (<see cref="OrphanDetails"/>).
    /// </summary>
    private void FinishPeriods()
    {
        var assigned = new List<(int PeriodId, int LineId)>();
        foreach (var period in _periods)
        {
            if (_accountedPeriods.Contains(period.Id))
            {
                if (_orphanMatches.TryGetValue(period.Id, out var match) && match.Outcome == InvoiceLegacyOrphanOutcome.Assigned)
                {
                    var isKept = _orphansKept.Contains(period.Id);
                    assigned.Add((period.Id, match.LineId));
                    Report.Count(isKept ? OrphanKept : OrphanAssigned);
                    AddOrphanDetail(period, isKept ? "zugeordnet, unverändert" : "zugeordnet", match.LineId, InvoiceLegacyOrphanPeriods.Reason(match.Outcome));
                }

                continue;
            }

            if (period.CompanyId > 0 && period.CompanyId != Run.LegacyCompanyId)
            {
                Report.Count($"{PeriodTable} nicht übernommen: andere Firma");
            }
            else if (period.IsDeleted)
            {
                Report.Count($"{PeriodTable} nicht übernommen: {RowDeleted}");
            }
            else if (InvoiceLegacyOrphanPeriods.IsOrphan(period))
            {
                var reason = OrphanReason(period);
                Report.Count($"{PeriodTable} nicht übernommen: Position fehlt im Altsystem");
                Report.Count(OrphanNotTakenCount + reason);
                Run.Findings.Add(OrphanNotTaken + reason, PeriodColumn, period.Id);
                var hasMatch = _orphanMatches.TryGetValue(period.Id, out var match);
                AddOrphanDetail(period, "nicht übernommen", hasMatch ? match.LineId : 0, reason);

                // Nachprüfung PE, offen 2: Am übernommenen Entwurf hält sie keine Zeit (überholte verrechnet er nicht, die
                // Zeit eines Doppels hält die gleiche an der Zeile).
                if (_heldDrafts.Contains(period.InvoiceId)
                    && period.RentAccountLineId > 0
                    && !(hasMatch && InvoiceLegacyOrphanPeriods.IsSuperseded(match.Outcome)))
                {
                    Report.Count(DraftOrphanNotLockedCount);
                    Run.Findings.Add(DraftOrphanNotLocked, PeriodColumn, period.Id);
                }
            }
            else
            {
                Report.Count($"{PeriodTable} nicht übernommen: Position im Altsystem gelöscht oder nicht im Export der Positionen");
            }
        }

        if (assigned.Count > 0)
        {
            Report.Issues.Add(InvoiceLegacyOrphanPeriods.DescribeAssignments(OrphanReassigned, assigned));
        }
    }

    /// <summary>Eine Zeile der Detailausgabe (<c>--orphan-details</c>) zu einer Periode ohne Position.</summary>
    private void AddOrphanDetail(LegacyInvoiceLinePeriodRow period, string result, int lineId, string reason) =>
        _orphanDetails.Add(new InvoiceLegacyOrphanDetail(
            period.Id,
            Math.Max(0, period.InvoiceId),
            Math.Max(0, period.RentAccountLineId),
            period.ItemId,
            _orphanInvoiceStates.GetValueOrDefault(period.InvoiceId) ?? string.Empty,
            result,
            lineId,
            reason));

    private void NoteNumber(LegacyInvoiceRow row)
    {
        if (row.IsDeleted || InvoiceLegacyValues.Number(row.Number) is not { } number)
        {
            return;
        }

        if (!_numbers.TryGetValue(number, out var ids))
        {
            ids = [];
            _numbers[number] = ids;
        }

        if (!ids.Contains(row.Id))
        {
            ids.Add(row.Id);
        }
    }

    /// <summary>Doppelte Rechnungsnummern bleiben erhalten und stehen im Bericht (Entwurf 7.4).</summary>
    private void FinishNumbers()
    {
        foreach (var ids in _numbers.Values.Where(list => list.Count > 1))
        {
            foreach (var id in ids)
            {
                Run.Findings.Add("Rechnungsnummer mehrfach vergeben; unverändert übernommen", Column, id);
            }
        }
    }

    /// <summary>Eine Rechnung des Exports mit ihren Positionen.</summary>
    private sealed record InvoiceEntry(LegacyInvoiceRow Row, List<LegacyInvoiceLineRow> Lines);
}
