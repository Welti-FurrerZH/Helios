using System.Globalization;
using System.Text.Json;
using Helios.Modules.SystemAdmin.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;

namespace Helios.LegacyImport;

/// <summary>
/// Bericht über die Zwischenstände der Handscanner (Befehl <c>wms-scan-drafts-check</c>; Entwurf «WMS-Scanner» 7.1,
/// 7.2, Schritt 6.3, vor dem Stichtag wiederholt). Schreibt nichts: Es gibt keine Brücke zum alten WMS (C-079);
/// offene Etappen werden vor dem Stichtag in XS:Lager abgeschlossen, Reste abgeschlossener Etappen (VF-S19) nur
/// gezählt.
/// </summary>
public static class WmsScanDraftCheck
{
    public const string Command = "wms-scan-drafts-check";

    /// <summary>Zwischenstände beim Auslagern (<c>xst_trtWMSOrderTask</c>).</summary>
    public const string IssueFile = "WMS_trtWMSOrderTask.json";

    /// <summary>Zwischenstände beim Einlagern (<c>xst_trtWMSOrderTaskMoveIn</c>).</summary>
    public const string ReceiptFile = "WMS_trtWMSOrderTaskMoveIn.json";

    public static Task<int> RunAsync(IServiceProvider services, string exportDirectory, Guid tenantId, bool dryRun, string? reportPath, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrWhiteSpace(exportDirectory);
        return OrderImportRunner.RunAsync(reportPath, () => CheckAsync(services, exportDirectory, tenantId, cancellationToken), cancellationToken);
    }

    private static async Task<OrderImportReport> CheckAsync(IServiceProvider services, string exportDirectory, Guid tenantId, CancellationToken cancellationToken)
    {
        OrderImportRunner.RequireTenant(tenantId);
        var issuePath = OrderImportRunner.RequireFile(exportDirectory, IssueFile);
        var receiptPath = Path.Combine(Path.GetFullPath(exportDirectory), ReceiptFile);
        var (legacyCompanyId, _) = await OrderLegacyCompany.FindAsync(services.GetRequiredService<SystemAdminDbContext>(), tenantId, cancellationToken);
        var report = new OrderImportReport
        {
            Command = Command,
            Tables = "xst_trtWMSOrderTask, xst_trtWMSOrderTaskMoveIn, tblOrderTask, tblOrderDetail des WMS (nur Bericht)",
            DryRun = true,
            LegacyCompanyId = legacyCompanyId,
        };
        var flow = new WmsScanDraftCheckFlow { Run = new OrderImportRun(tenantId, true, legacyCompanyId, report) };
        await flow.RunAsync(issuePath, File.Exists(receiptPath) ? receiptPath : null, cancellationToken);
        return report;
    }
}

/// <summary>Ablauf von <c>wms-scan-drafts-check</c> ohne Datenbank.</summary>
internal sealed class WmsScanDraftCheckFlow
{
    /// <summary>
    /// Ab diesem Zustand der Positionen ist die Richtung der Etappe abgeschlossen (<c>usp_WMS_SD_ORDE_GetOrderList</c>: offen
    /// unter 25, je Richtung). Die Exporte liefern den höchsten Zustand nur der Positionen der Richtung der Datei.
    /// </summary>
    public const int ClosedStatus = 25;

    public const string OpenLocked = "offener Zwischenstand, Etappe angenommen (Sperre): vor dem Stichtag in XS:Lager abschliessen oder freigeben";

    public const string OpenUnlocked = "offener Zwischenstand ohne Sperre: vor dem Stichtag in XS:Lager abschliessen oder verwerfen";

    public required OrderImportRun Run { get; init; }

    private OrderImportReport Report => Run.Report;

    public async Task RunAsync(string issuePath, string? receiptPath, CancellationToken cancellationToken)
    {
        var issue = await WmsImportSource.ReadAllAsync(issuePath, WmsScanDraftRow.Parse, WmsImportSource.WmsDatabase, true, cancellationToken);
        Check("Auslagern", issue);
        if (receiptPath is null)
        {
            Report.Issues.Add(WmsScanDraftCheck.ReceiptFile + " fehlt: die Zwischenstände beim Einlagern werden nicht geprüft.");
        }
        else
        {
            Check("Einlagern", await WmsImportSource.ReadAllAsync(receiptPath, WmsScanDraftRow.Parse, WmsImportSource.WmsDatabase, true, cancellationToken));
        }

        Report.Issues.Add("Zwischenstände werden nicht übernommen (keine Brücke zum alten WMS, C-079); in Helios beginnt jede Etappe mit leerer Scanliste.");
        Run.Finish();
    }

    private void Check(string direction, List<WmsScanDraftRow> rows)
    {
        Report.SourceRows += rows.Count;
        Report.Count($"{direction}: Etappen mit Zwischenstand", rows.Count(row => row.Id > 0));
        Report.Count($"{direction}: gescannte Zeilen", rows.Sum(row => row.Lines));
        Report.Count($"{direction}: davon nicht erledigt (IsDone = 0)", rows.Sum(row => row.OpenLines));
        foreach (var row in rows.Where(row => row.Id > 0))
        {
            if (row.MaxStatus is null)
            {
                Report.Count($"{direction}: Rest ohne Positionen (Etappe ohne gültige Positionen dieser Richtung), nicht übernommen");
                continue;
            }

            if (row.MaxStatus >= ClosedStatus)
            {
                Report.Count($"{direction}: Rest einer abgeschlossenen Etappe (VF-S19), nicht übernommen");
                continue;
            }

            var year = row.Last?.Year.ToString(CultureInfo.InvariantCulture) ?? "ohne Datum";
            Report.Count($"{direction}: offen, letzte Änderung im Jahr {year}");
            Run.Findings.Add($"{direction}: {(row.LockedBy > 0 ? OpenLocked : OpenUnlocked)}", WmsScanDraftRow.IdColumn, row.Id);
        }
    }
}

/// <summary>Zwischenstand einer Etappe aus <c>WMS_trtWMSOrderTask.json</c> bzw. <c>WMS_trtWMSOrderTaskMoveIn.json</c>.</summary>
internal sealed record WmsScanDraftRow : WmsLegacyRow
{
    public const string IdColumn = "intOrderTaskID";

    public int Lines { get; init; }

    public int OpenLines { get; init; }

    public DateTime? Last { get; init; }

    /// <summary>Personal-Nr. dessen, der die Etappe angenommen hat (<c>tblOrderTask.intStatusTransfer</c>); 0 = frei.</summary>
    public int LockedBy { get; init; }

    /// <summary>
    /// Höchster Zustand der gültigen Positionen der Richtung (<c>intOrderTyp</c> 1 bzw. 2, Artikel nicht gelöscht); leer,
    /// wenn die Etappe in dieser Richtung keine hat.
    /// </summary>
    public int? MaxStatus { get; init; }

    public static WmsScanDraftRow Parse(JsonElement row) => new()
    {
        Id = OrderJson.Key(row, IdColumn),
        SourceDb = Source(row),
        Lines = OrderJson.Int(row, "intLines"),
        OpenLines = OrderJson.Int(row, "intOpenLines"),
        Last = OrderJson.Moment(row, "dtmLast"),
        LockedBy = OrderJson.Key(row, "intLockedBy"),
        MaxStatus = OrderJson.NullableInt(row, "intMaxStatus"),
    };
}
