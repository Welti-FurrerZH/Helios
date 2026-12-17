#if HELIOS_LEGACY_IMPORT
using FluentAssertions;
using Helios.LegacyImport;
using Helios.Modules.Project.Domain.Dossiers;
using Helios.Modules.Warehouse.Domain.Wms;
using static Helios.Modules.Warehouse.Tests.Wms.Import.WmsImportTestFiles;

namespace Helios.Modules.Warehouse.Tests.Wms.Import;

/// <summary>
/// <c>wms-clients</c>: Ohne Lager-Dossier des Kunden fehlen dem Lagerkunden die Zuständigen, und das Monatsdossier (WR-55)
/// lässt sich nicht anlegen. Das Original setzt dort feste Benutzer (F-WK-20: Sachbearbeiter 669, Berater 220, Verkauf
/// 221); die Übernahme trägt sie ein. Ohne Datenbank; alle Nummern frei erfunden.
/// </summary>
public sealed class WmsClientDefaultResponsiblesTests : IDisposable
{
    private static readonly Guid Customer = Id(500);
    private static readonly Guid Department = Id(600);
    private static readonly Guid Branch = Id(601);
    private static readonly WmsDefaultResponsibles Defaults = new(Id(669), Id(220), Id(221));

    private readonly WmsImportTestFiles _files = new();

    public void Dispose() => _files.Dispose();

    [Fact]
    public async Task Ohne_Lager_Dossier_gelten_die_festen_Zustaendigen_des_Originals()
    {
        var (flow, report) = Flow(new Dictionary<Guid, WmsDossierChoice>(), Defaults);

        await RunAsync(flow);

        var client = flow.Clients[99];
        client.ResponsibleUserId.Should().Be(Id(669));
        client.ConsultantUserId.Should().Be(Id(220));
        client.SalesUserId.Should().Be(Id(221));
        report.Counts[WmsClientImportFlow.FromDefault].Should().Be(1);
        report.Counts[WmsClientImportFlow.ResponsiblesFromOriginal].Should().Be(1);
    }

    [Fact]
    public async Task Zustaendige_des_Lager_Dossiers_gehen_vor_nur_Luecken_werden_gefuellt()
    {
        var dossiers = new Dictionary<Guid, WmsDossierChoice>
        {
            [Customer] = new(Id(700), Department, Branch, Id(11), null, Id(13), null),
        };
        var (flow, report) = Flow(dossiers, Defaults);

        await RunAsync(flow);

        var client = flow.Clients[99];
        client.ResponsibleUserId.Should().Be(Id(11));
        client.ConsultantUserId.Should().Be(Id(220), "nur das leere Feld kommt aus der Vorgabe");
        client.SalesUserId.Should().Be(Id(13));
        report.Counts[WmsClientImportFlow.FromDossier].Should().Be(1);
        report.Counts[WmsClientImportFlow.ResponsiblesFromOriginal].Should().Be(1);
    }

    [Fact]
    public async Task Fehlen_die_festen_Benutzer_in_Helios_bleiben_die_Felder_leer()
    {
        var (flow, report) = Flow(new Dictionary<Guid, WmsDossierChoice>(), WmsDefaultResponsibles.None);

        await RunAsync(flow);

        flow.Clients[99].ResponsibleUserId.Should().BeNull();
        report.Counts.Should().NotContainKey(WmsClientImportFlow.ResponsiblesFromOriginal);
    }

    [Fact]
    public async Task Vorgabe_nur_mit_Benutzern_die_das_Dossier_Modul_annimmt_sonst_Befund()
    {
        // 221 ist keiner Firma zugeordnet, 220 ist Aussendienst, 669 ist Sachbearbeiter ohne Aussendienst.
        var candidates = new WmsResponsibleCandidates(
            new Dictionary<Guid, DossierResponsibleCandidate>
            {
                [Id(669)] = new(Id(669), IsFieldStaff: false, IsMiddleman: false, IsSelectable: true),
                [Id(220)] = new(Id(220), IsFieldStaff: true, IsMiddleman: false, IsSelectable: true),
                [Id(221)] = new(Id(221), IsFieldStaff: true, IsMiddleman: false, IsSelectable: false),
            },
            new Dictionary<int, Guid> { [669] = Id(669), [220] = Id(220), [221] = Id(221) });
        var (flow, report) = Flow(new Dictionary<Guid, WmsDossierChoice>(), candidates.Defaults(), candidates);

        await RunAsync(flow);

        var client = flow.Clients[99];
        client.ResponsibleUserId.Should().Be(Id(669));
        client.ConsultantUserId.Should().Be(Id(220));
        client.SalesUserId.Should().BeNull("das Dossier-Modul lehnt 221 ab (nicht in der Firma)");
        report.Counts["Lagerkunden: Verkäufer fehlt"].Should().Be(1);
        flow.Run.Findings.CountOf(WmsClientImportFlow.ResponsiblesNotUsable).Should().Be(1);
    }

    [Fact]
    public async Task Nicht_waehlbarer_Zustaendiger_aus_dem_Lager_Dossier_bleibt_mit_Befund()
    {
        var candidates = new WmsResponsibleCandidates(
            new Dictionary<Guid, DossierResponsibleCandidate>
            {
                [Id(11)] = new(Id(11), false, false, true),
                [Id(12)] = new(Id(12), true, false, true),
                [Id(13)] = new(Id(13), true, false, IsSelectable: false),
            },
            new Dictionary<int, Guid>());
        var dossiers = new Dictionary<Guid, WmsDossierChoice>
        {
            [Customer] = new(Id(700), Department, Branch, Id(11), Id(12), Id(13), null),
        };
        var (flow, report) = Flow(dossiers, candidates.Defaults(), candidates);

        await RunAsync(flow);

        flow.Clients[99].SalesUserId.Should().Be(Id(13), "der Wert des Originals bleibt; der Bericht nennt ihn");
        report.Counts.Should().ContainKey("Lagerkunden: Verkäufer nicht wählbar (gesperrt, gelöscht, nicht in der Firma oder Rolle nicht erlaubt)");
        flow.Run.Findings.CountOf(WmsClientImportFlow.ResponsiblesNotUsable).Should().Be(1);
    }

    private (WmsClientImportFlow Flow, OrderImportReport Report) Flow(
        IReadOnlyDictionary<Guid, WmsDossierChoice> dossiers,
        WmsDefaultResponsibles defaults,
        WmsResponsibleCandidates? candidates = null)
    {
        var (run, report) = NewRun(WmsClientImport.Command);
        var flow = new WmsClientImportFlow
        {
            Run = run,
            Options = WmsImportOptions.Default,
            Customers = new Dictionary<int, Guid> { [5] = Customer },
            Dossiers = dossiers,
            Departments = [new WmsDepartmentChoice(Department, WmsImportOptions.Default.DepartmentNumber, false, new Dictionary<int, Guid> { [WmsImportOptions.Default.BranchNumber] = Branch })],
            Users = new WmsUserMatcher([]),
            Candidates = candidates,
            DefaultResponsibles = defaults,
            UserKeys = new WmsKeyBook(WmsLegacyEntities.User, new Dictionary<int, Guid>()),
            Clients = [],
            Settings = [],
            LineTypes = [],
            Persist = (_, _) => Task.CompletedTask,
        };
        return (flow, report);
    }

    private Task RunAsync(WmsClientImportFlow flow) => flow.RunAsync(
        _files.Write(WmsClientImport.ClientFile, [With(Row("intCompDepID", 99), ("intDepNumber", 20000199), ("strAbbr", "LK"), ("strName", "Lagerkunde Beispiel"), ("intCustomerID", 5))]),
        null,
        _files.Write(WmsClientImport.BranchFile, []),
        _files.Write(WmsClientImport.UserFile, []),
        _files.Write(WmsClientImport.LineTypeFile, []),
        CancellationToken.None);
}
#endif
