using Helios.Modules.SystemAdmin.Infrastructure.Persistence;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Modules.Warehouse.Infrastructure.Persistence;
using Helios.Shared.Domain.Exceptions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Helios.LegacyImport;

/// <summary>
/// Übernimmt die Preismodelle des WMS (Befehl <c>wms-pricing</c>; Entwurf 3.10, 7.1): Modell je Lagerkunde mit
/// Stufen, Stufengruppen und Preisen je Kategorie, Distanz und Stufe; Distanzen je Lagerkunde. Vorher:
/// <c>wms-clients</c>, <c>wms-items</c> (Kategorien). Wiederholbar (Stichtag, Entwurf 7.4): vorhandene Modelle und
/// Distanzen, die seit der Übernahme niemand in Helios geändert hat, werden nachgeführt (Beschreibung, Stufen, fehlende
/// Stufengruppen, Preise); geänderte bleiben mit Befund.
/// </summary>
public static class WmsPricingImport
{
    public const string Command = "wms-pricing";

    public static readonly IReadOnlyList<string> Files =
        ["WMS_tblItemPriceModel.json", "WMS_tblItemPriceModelSteps.json", "WMS_tblItemPriceModelStepsGroup.json", "WMS_tblItemPriceModelDistance.json", "WMS_tblItemPriceModelDetail.json"];

    public static Task<int> RunAsync(IServiceProvider services, string exportDirectory, Guid tenantId, bool dryRun, string? reportPath, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrWhiteSpace(exportDirectory);
        return OrderImportRunner.RunAsync(reportPath, () => ImportAsync(services, exportDirectory, tenantId, dryRun, cancellationToken), cancellationToken);
    }

    private static async Task<OrderImportReport> ImportAsync(IServiceProvider services, string exportDirectory, Guid tenantId, bool dryRun, CancellationToken cancellationToken)
    {
        OrderImportRunner.RequireTenant(tenantId);
        var paths = Files.Select(file => OrderImportRunner.RequireFile(exportDirectory, file)).ToList();
        var (legacyCompanyId, _) = await OrderLegacyCompany.FindAsync(services.GetRequiredService<SystemAdminDbContext>(), tenantId, cancellationToken);
        var report = new OrderImportReport { Command = Command, Tables = "tblItemPriceModel, …Steps, …StepsGroup, …Distance, …Detail des WMS", DryRun = dryRun, LegacyCompanyId = legacyCompanyId };
        var warehouse = services.GetRequiredService<WarehouseDbContext>();
        var flow = new WmsPricingImportFlow
        {
            Run = new OrderImportRun(tenantId, dryRun, legacyCompanyId, report),
            Clients = await warehouse.Set<WmsClient>().IgnoreQueryFilters().AsNoTracking().Where(client => client.TenantId == tenantId && client.LegacyId != null)
                .Take(WmsImportLookups.MaxMasterRows).ToDictionaryAsync(client => client.LegacyId!.Value, client => client.Id, cancellationToken),
            Categories = await warehouse.Set<WmsItemCategory>().IgnoreQueryFilters().AsNoTracking().Where(category => category.TenantId == tenantId && category.LegacyId != null)
                .Take(WmsImportLookups.MaxMasterRows).ToDictionaryAsync(category => category.LegacyId!.Value, category => category.Id, cancellationToken),
            // Verfolgt, mit den nicht gelöschten Teilen (Preismodelle: wenige hundert; Index (tenant_id, legacy_id)).
            ExistingModels = WmsImportLookups.Limit(
                    await warehouse.Set<WmsPriceModel>().IgnoreQueryFilters()
                        .Include(model => model.Steps.Where(step => !step.IsDeleted))
                        .Include(model => model.StepGroups.Where(group => !group.IsDeleted))
                        .Include(model => model.Prices.Where(price => !price.IsDeleted))
                        .Where(model => model.TenantId == tenantId && model.LegacyId != null)
                        .OrderBy(model => model.LegacyId).Take(WmsImportLookups.MaxMasterRows + 1)
                        .AsSplitQuery().ToListAsync(cancellationToken),
                    WmsImportLookups.MaxMasterRows,
                    "Preismodelle")
                .ToDictionary(model => model.LegacyId!.Value),
            ExistingDistances = WmsImportLookups.Limit(
                    await warehouse.Set<WmsPriceDistance>().IgnoreQueryFilters()
                        .Where(distance => distance.TenantId == tenantId && distance.LegacyId != null)
                        .OrderBy(distance => distance.LegacyId).Take(WmsImportLookups.MaxMasterRows + 1).ToListAsync(cancellationToken),
                    WmsImportLookups.MaxMasterRows,
                    "Distanzen")
                .ToDictionary(distance => distance.LegacyId!.Value),
            // Lagerkunden mit einem nicht gelöschten Preismodell (höchstens eines je Lagerkunde, eindeutiger Index).
            ClientsWithModel = (await warehouse.Set<WmsPriceModel>().IgnoreQueryFilters().AsNoTracking()
                    .Where(model => model.TenantId == tenantId && !model.IsDeleted)
                    .Select(model => model.ClientId)
                    .Take(WmsImportLookups.MaxMasterRows).ToListAsync(cancellationToken))
                .ToHashSet(),
            Persist = async (added, token) =>
            {
                // Nur die neuen; die nachgeführten sind verfolgt.
                warehouse.AddRange(added);
                await warehouse.SaveChangesAsync(token);
            },
        };

        await flow.RunAsync(paths[0], paths[1], paths[2], paths[3], paths[4], cancellationToken);
        return report;
    }
}

/// <summary>Ablauf von <c>wms-pricing</c> ohne Datenbank.</summary>
internal sealed class WmsPricingImportFlow
{
    public const string ClientMissing = "Lagerkunde nicht übernommen; nicht übernommen";

    public const string ReferenceMissing = "Modell, Stufe, Kategorie oder Distanz nicht übernommen; nicht übernommen";

    public const string PriceNegative = "Preis negativ im Altsystem (WR-70: nie negativ); als 0 übernommen";

    public const string ChangedInHelios = "in Helios seit der Übernahme geändert; nicht nachgeführt";

    public const string ClientHasModel = "Lagerkunde hat schon ein Preismodell (höchstens eines je Lagerkunde); nicht übernommen";

    public required OrderImportRun Run { get; init; }

    public required IReadOnlyDictionary<int, WmsClientId> Clients { get; init; }

    public required IReadOnlyDictionary<int, WmsItemCategoryId> Categories { get; init; }

    /// <summary>Übernommene Preismodelle nach altem Schlüssel (verfolgt, mit Stufen, Stufengruppen und Preisen).</summary>
    public required IReadOnlyDictionary<int, WmsPriceModel> ExistingModels { get; init; }

    /// <summary>Lagerkunden, die schon ein nicht gelöschtes Preismodell haben (übernommen oder in Helios angelegt).</summary>
    public HashSet<WmsClientId> ClientsWithModel { get; init; } = [];

    /// <summary>Übernommene Distanzen nach altem Schlüssel (verfolgt).</summary>
    public required IReadOnlyDictionary<int, WmsPriceDistance> ExistingDistances { get; init; }

    /// <summary>Distanzen nach altem Schlüssel (vorhandene und neue), für die Preise.</summary>
    public Dictionary<int, WmsPriceDistanceId> Distances { get; } = [];

    public required Func<IReadOnlyList<object>, CancellationToken, Task> Persist { get; init; }

    public List<WmsPriceModel> Created { get; } = [];

    private OrderImportReport Report => Run.Report;

    public async Task RunAsync(string modelPath, string stepPath, string groupPath, string distancePath, string pricePath, CancellationToken cancellationToken)
    {
        var database = WmsImportSource.WmsDatabase;
        var models = await WmsImportSource.ReadAllAsync(modelPath, WmsPriceRow.ParseModel, database, false, cancellationToken);
        var steps = await WmsImportSource.ReadAllAsync(stepPath, WmsPriceRow.ParseStep, database, true, cancellationToken);
        var groups = await WmsImportSource.ReadAllAsync(groupPath, WmsPriceRow.ParseStepGroup, database, true, cancellationToken);
        var distances = await WmsImportSource.ReadAllAsync(distancePath, WmsPriceRow.ParseDistance, database, true, cancellationToken);
        var prices = await WmsImportSource.ReadAllAsync(pricePath, WmsPriceRow.ParsePrice, database, true, cancellationToken);
        var added = new List<object>();
        foreach (var (legacyId, present) in ExistingDistances)
        {
            Distances[legacyId] = present.Id;
        }

        foreach (var row in distances.Where(Valid))
        {
            if (ExistingDistances.TryGetValue(row.Id, out var present))
            {
                Try(row, () => SyncDistance(present, row));
            }
            else if (Clients.TryGetValue(row.ClientId, out var client))
            {
                Try(row, () =>
                {
                    var distance = WmsPriceDistance.Create(WmsPriceDistanceId.New(), client, row.Description ?? string.Empty, row.KmFrom, row.KmTo, row.ShowInPortal, row.Id);
                    Run.Stamp(distance, row.Stamp);
                    Distances[row.Id] = distance.Id;
                    added.Add(distance);
                    Report.Count("Distanzen übernommen");
                });
            }
            else
            {
                Run.Findings.Add(ClientMissing, row.IdColumn, row.Id);
            }
        }

        var stepModel = steps.ToDictionary(step => step.Id, step => step.ModelId);
        foreach (var row in models)
        {
            Report.SourceRows++;
            if (!Valid(row))
            {
                Report.SkippedDeleted++;
                continue;
            }

            if (ExistingModels.TryGetValue(row.Id, out var existing))
            {
                Try(row, () => Resync(existing, row, steps, groups, prices, stepModel));
                continue;
            }

            if (!Clients.TryGetValue(row.ClientId, out var client))
            {
                Run.Findings.Add(ClientMissing, row.IdColumn, row.Id);
                Report.NotImported++;
                continue;
            }

            // Ein zweites Modell für denselben Lagerkunden bräche am eindeutigen Index ab (Nachprüfung WS, W5).
            if (ClientsWithModel.Contains(client))
            {
                Run.Findings.Add(ClientHasModel, row.IdColumn, row.Id);
                Report.NotImported++;
                continue;
            }

            Try(row, () =>
            {
                var model = WmsPriceModel.Create(WmsPriceModelId.New(), client, row.Description ?? string.Empty, row.Id);
                Run.Stamp(model, row.Stamp);
                SyncParts(model, row, steps, groups, prices, stepModel);
                Created.Add(model);
                added.Add(model);
                ClientsWithModel.Add(client);
                Report.Imported++;
            });
        }

        Run.Finish();
        if (!Run.DryRun)
        {
            await Persist(added, cancellationToken);
        }
    }

    private bool Valid(WmsPriceRow row) => Run.BelongsToCompany(row) && !row.IsDeleted;

    private void SyncDistance(WmsPriceDistance distance, WmsPriceRow row)
    {
        var description = (row.Description ?? string.Empty).Trim();
        if (distance.Description == description && distance.KmFrom == row.KmFrom && distance.KmTo == row.KmTo && distance.ShowInPortal == row.ShowInPortal)
        {
            return;
        }

        if (!OrderImportRun.IsUntouchedSinceImport(distance, row.Stamp))
        {
            Run.Findings.Add(ChangedInHelios, row.IdColumn, row.Id);
            return;
        }

        distance.Update(row.Description ?? string.Empty, row.KmFrom, row.KmTo, row.ShowInPortal);
        Report.Count("Distanzen nachgeführt");
    }

    /// <summary>Führt ein übernommenes Modell nach (nur unverändert seit der Übernahme).</summary>
    private void Resync(WmsPriceModel model, WmsPriceRow row, List<WmsPriceRow> steps, List<WmsPriceRow> groups, List<WmsPriceRow> prices, Dictionary<int, int> stepModel)
    {
        if (!OrderImportRun.IsUntouchedSinceImport(model, row.Stamp))
        {
            Run.Findings.Add(ChangedInHelios, row.IdColumn, row.Id);
            Report.NotUpdatedChanged++;
            return;
        }

        var revision = model.Revision;
        if (model.Description != (row.Description ?? string.Empty).Trim())
        {
            model.Describe(row.Description ?? string.Empty);
        }

        SyncParts(model, row, steps, groups, prices, stepModel);
        if (model.Revision == revision)
        {
            Report.Unchanged++;
        }
        else
        {
            Report.Updated++;
        }
    }

    /// <summary>
    /// Stufen (nach altem Schlüssel angelegt oder nachgeführt), fehlende Stufengruppen und Preise (je Kategorie,
    /// Distanz und Stufe; nur abweichende gesetzt). Ein negativer Preis wird 0 (WR-70) mit Befund.
    /// </summary>
    private void SyncParts(WmsPriceModel model, WmsPriceRow row, List<WmsPriceRow> steps, List<WmsPriceRow> groups, List<WmsPriceRow> prices, Dictionary<int, int> stepModel)
    {
        var present = model.Steps.Where(step => step.LegacyId is not null).GroupBy(step => step.LegacyId!.Value).ToDictionary(group => group.Key, group => group.First());
        var stepIds = new Dictionary<int, WmsPriceStepId>();
        var sortOrder = 0;
        foreach (var step in steps.Where(step => Valid(step) && step.ModelId == row.Id).OrderBy(step => step.Id))
        {
            sortOrder++;
            var description = (step.Description ?? string.Empty).Trim();
            if (present.TryGetValue(step.Id, out var known))
            {
                if (known.LineTypeNumber != step.LineType || known.Description != description || known.SortOrder != sortOrder)
                {
                    model.UpdateStep(known.Id, step.LineType, description, sortOrder);
                }

                stepIds[step.Id] = known.Id;
            }
            else
            {
                stepIds[step.Id] = model.AddStep(WmsPriceStepId.New(), step.LineType, description, sortOrder, step.Id).Id;
            }
        }

        var presentGroups = model.StepGroups.Where(group => group.LegacyId is not null).Select(group => group.LegacyId!.Value).ToHashSet();
        foreach (var group in groups.Where(group => Valid(group) && stepModel.GetValueOrDefault(group.StepId) == row.Id && !presentGroups.Contains(group.Id)))
        {
            if (stepIds.TryGetValue(group.StepId, out var stepId))
            {
                model.AddStepGroup(group.LineType, stepId, stepIds.TryGetValue(group.ParentStepId, out var parent) ? parent : null, group.Description ?? string.Empty, group.Id);
            }
            else
            {
                Run.Findings.Add(ReferenceMissing, group.IdColumn, group.Id);
            }
        }

        foreach (var price in prices.Where(price => Valid(price) && price.ModelId == row.Id))
        {
            if (!(Categories.TryGetValue(price.CategoryId, out var category) && Distances.TryGetValue(price.DistanceId, out var distance) && stepIds.TryGetValue(price.StepId, out var stepId)))
            {
                Run.Findings.Add(ReferenceMissing, price.IdColumn, price.Id);
                continue;
            }

            if (price.Price < 0m)
            {
                Run.Findings.Add(PriceNegative, price.IdColumn, price.Id);
            }

            var amount = Math.Max(0m, price.Price);
            var current = model.Prices.FirstOrDefault(entry => entry.CategoryId == category && entry.DistanceId == distance && entry.StepId == stepId);
            if (current is null || current.Price != amount)
            {
                model.SetPrice(category, distance, stepId, amount, price.Id);
            }
        }
    }

    private void Try(WmsPriceRow row, Action action)
    {
        try
        {
            action();
        }
        catch (BusinessRuleViolationException exception)
        {
            Run.Findings.Add($"von der Regel abgelehnt ({exception.Rule}); nicht übernommen", row.IdColumn, row.Id);
            Report.Failed++;
        }
    }
}
