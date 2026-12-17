using Helios.Modules.SystemAdmin.Infrastructure.Persistence;
using Helios.Modules.Warehouse.Domain.Wms.Devices;
using Helios.Modules.Warehouse.Infrastructure.Persistence;
using Helios.Shared.Domain.Exceptions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Helios.LegacyImport;

/// <summary>
/// Legt die vier Barcode-Regeln an, die heute fest im Handscanner stehen (Befehl <c>wms-barcode-rules</c>; Entwurf
/// «WMS-Scanner» 3.3, 7.1, 7.2, Schritt 6.2): «enthält» <c>ima</c> und <c>uzh</c>, «letzter Teil beginnt mit»
/// <c>87</c> und <c>71</c>, alle für alle Lagerkunden, mit Umformung 1 und aktiv (gleiches Verhalten wie
/// <c>AddViewModel.cs:297-341</c>). Ohne Export. Angelegt wird nur, wenn der Mandant noch keine Regel hat (auch keine
/// gelöschte): eine spätere Pflege in der Maske «Handscanner» überschreibt der Befehl nie.
/// </summary>
public static class WmsBarcodeRuleImport
{
    public const string Command = "wms-barcode-rules";

    public static Task<int> RunAsync(IServiceProvider services, string exportDirectory, Guid tenantId, bool dryRun, string? reportPath, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(services);
        return OrderImportRunner.RunAsync(reportPath, () => ImportAsync(services, tenantId, dryRun, cancellationToken), cancellationToken);
    }

    private static async Task<OrderImportReport> ImportAsync(IServiceProvider services, Guid tenantId, bool dryRun, CancellationToken cancellationToken)
    {
        OrderImportRunner.RequireTenant(tenantId);
        var (legacyCompanyId, _) = await OrderLegacyCompany.FindAsync(services.GetRequiredService<SystemAdminDbContext>(), tenantId, cancellationToken);
        var report = new OrderImportReport
        {
            Command = Command,
            Tables = "keine (feste Kennungen des Handscanners, AddViewModel.cs:297-341)",
            DryRun = dryRun,
            LegacyCompanyId = legacyCompanyId,
        };
        var warehouse = services.GetRequiredService<WarehouseDbContext>();

        // Index (tenant_id, client_id, sort_order) von wms_barcode_rules; der Mandant hat höchstens einige Dutzend Regeln.
        var existing = await warehouse.Set<BarcodeRule>().IgnoreQueryFilters().CountAsync(rule => rule.TenantId == tenantId, cancellationToken);
        var flow = new WmsBarcodeRuleImportFlow
        {
            Run = new OrderImportRun(tenantId, dryRun, legacyCompanyId, report),
            ExistingRules = existing,
            Persist = async (rules, token) =>
            {
                warehouse.AddRange(rules);
                await warehouse.SaveChangesAsync(token);
            },
        };

        await flow.RunAsync(cancellationToken);
        return report;
    }
}

/// <summary>Ablauf von <c>wms-barcode-rules</c> ohne Datenbank.</summary>
internal sealed class WmsBarcodeRuleImportFlow
{
    /// <summary>Die vier Kennungen in der Reihenfolge des Originals (erst «enthält», dann «letzter Teil beginnt mit»).</summary>
    public static readonly IReadOnlyList<(int SortOrder, BarcodeMatchKind Kind, string Pattern, string Note)> Defaults =
    [
        (10, BarcodeMatchKind.Contains, "ima", "Übernahme: Kennung «ima» des Handscanners (AddViewModel.cs:328)"),
        (20, BarcodeMatchKind.Contains, "uzh", "Übernahme: Kennung «uzh» des Handscanners (AddViewModel.cs:328)"),
        (30, BarcodeMatchKind.LastSegmentStartsWith, "87", "Übernahme: letzter Teil «87…» (AddViewModel.cs:328)"),
        (40, BarcodeMatchKind.LastSegmentStartsWith, "71", "Übernahme: letzter Teil «71…» (AddViewModel.cs:328)"),
    ];

    public required OrderImportRun Run { get; init; }

    /// <summary>Regeln des Mandanten, auch gelöschte.</summary>
    public required int ExistingRules { get; init; }

    public required Func<IReadOnlyList<BarcodeRule>, CancellationToken, Task> Persist { get; init; }

    private OrderImportReport Report => Run.Report;

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        Report.SourceRows = Defaults.Count;
        if (ExistingRules > 0)
        {
            Report.Unchanged = Defaults.Count;
            Report.Count("Regeln vorhanden (auch gelöschte); nichts angelegt", ExistingRules);
            Report.Issues.Add("Der Mandant hat schon Barcode-Regeln; der Befehl legt nur bei leerer Tabelle an und ändert nie bestehende Regeln.");
            Run.Finish();
            return;
        }

        var added = new List<BarcodeRule>();
        foreach (var (sortOrder, kind, pattern, note) in Defaults)
        {
            try
            {
                var rule = BarcodeRule.Create(Guid.CreateVersion7(), null, sortOrder, kind, pattern, BarcodeTransform.SecondSegmentAndTwo, note);
                Run.Stamp(rule, new LegacyStamp(null, ImportUser.Name, null, string.Empty));
                added.Add(rule);
                Report.Imported++;
            }
            catch (BusinessRuleViolationException exception)
            {
                Report.Issues.Add($"Regel «{pattern}» abgelehnt ({exception.Rule}).");
                Report.Failed++;
            }
        }

        Report.Count("Regeln für alle Lagerkunden, Umformung 1, aktiv", added.Count);
        Report.Issues.Add("Die Zuordnung zu einzelnen Lagerkunden folgt in der Maske «Handscanner» (F-S5); bis dahin gelten die Regeln für alle.");
        Run.Finish();
        if (!Run.DryRun && Report.Failed == 0)
        {
            await Persist(added, cancellationToken);
        }
    }
}
