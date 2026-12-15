using Helios.Modules.SystemAdmin.Infrastructure.Persistence;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Modules.Warehouse.Infrastructure.Persistence;
using Helios.Shared.Domain.Exceptions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Helios.LegacyImport;

/// <summary>
/// Übernimmt die Bilder der Kundenartikel (Befehl <c>wms-pictures</c>; Entwurf 7.1): <c>tblItemPicture</c> des WMS
/// wird <c>wms_item_pictures</c> mit dem Inhalt in <c>wms_files</c>. Gestreamt (1,2 GB), je 100 Bilder eine
/// Speicherung. Vorher: <c>wms-items</c>. Wiederholbar: vorhandene Bilder (alter Schlüssel) bleiben.
/// </summary>
public static class WmsPictureImport
{
    public const string Command = "wms-pictures";

    public const string PictureFile = "WMS_tblItemPicture.json";

    /// <summary>Bilder je Speicherung.</summary>
    public const int BlockSize = 100;

    public static Task<int> RunAsync(IServiceProvider services, string exportDirectory, Guid tenantId, bool dryRun, string? reportPath, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrWhiteSpace(exportDirectory);
        return OrderImportRunner.RunAsync(reportPath, () => ImportAsync(services, exportDirectory, tenantId, dryRun, cancellationToken), cancellationToken);
    }

    private static async Task<OrderImportReport> ImportAsync(IServiceProvider services, string exportDirectory, Guid tenantId, bool dryRun, CancellationToken cancellationToken)
    {
        OrderImportRunner.RequireTenant(tenantId);
        var path = OrderImportRunner.RequireFile(exportDirectory, PictureFile);
        var (legacyCompanyId, _) = await OrderLegacyCompany.FindAsync(services.GetRequiredService<SystemAdminDbContext>(), tenantId, cancellationToken);
        var report = new OrderImportReport { Command = Command, Tables = "tblItemPicture des WMS", DryRun = dryRun, LegacyCompanyId = legacyCompanyId };
        var warehouse = services.GetRequiredService<WarehouseDbContext>();
        var items = await WmsImportLookups.TrackedByLegacyIdAsync(
            warehouse.Set<WmsItem>().IgnoreQueryFilters().AsNoTracking().Where(item => item.TenantId == tenantId),
            item => item.LegacyId,
            "Kundenartikel",
            cancellationToken);
        var existing = await warehouse.Set<WmsItemPicture>().IgnoreQueryFilters().AsNoTracking()
            .Where(picture => picture.TenantId == tenantId && picture.LegacyId != null)
            .Take(WmsImportLookups.MaxMasterRows)
            .Select(picture => new { LegacyId = picture.LegacyId!.Value, picture.ItemId })
            .ToListAsync(cancellationToken);
        var flow = new WmsPictureImportFlow
        {
            Run = new OrderImportRun(tenantId, dryRun, legacyCompanyId, report),
            Items = items.ToDictionary(entry => entry.Key, entry => entry.Value.Id),
            ExistingPictures = [.. existing.Select(picture => picture.LegacyId)],
            PicturesPerItem = existing.GroupBy(picture => picture.ItemId).ToDictionary(group => group.Key, group => group.Count()),
            Persist = async (added, token) =>
            {
                warehouse.AddRange(added);
                await warehouse.SaveChangesAsync(token);
                warehouse.ChangeTracker.Clear();
            },
        };

        await flow.RunAsync(path, cancellationToken);
        return report;
    }
}

/// <summary>Ablauf von <c>wms-pictures</c> ohne Datenbank.</summary>
internal sealed class WmsPictureImportFlow
{
    public const string ItemMissing = "Kundenartikel nicht übernommen; Bild nicht übernommen";

    public const string Empty = "Bild ohne Inhalt; nicht übernommen";

    public const string OtherType = "Bilder mit einem Typ ausserhalb JPEG/PNG/GIF/BMP (übernommen; die Maske nimmt ihn nicht mehr an, WR-16)";

    public const string Large = "Bilder grösser als 10 MB (übernommen; die Maske nimmt sie nicht mehr an, WR-16)";

    /// <summary>Grenze der Maske (Einstellung <c>MaxPictureBytes</c>, Vorgabe 10 MB); nur für den Bericht.</summary>
    public const long MaskLimitBytes = 10_485_760;

    public required OrderImportRun Run { get; init; }

    public required IReadOnlyDictionary<int, WmsItemId> Items { get; init; }

    public required HashSet<int> ExistingPictures { get; init; }

    public required Dictionary<WmsItemId, int> PicturesPerItem { get; init; }

    public required Func<IReadOnlyList<object>, CancellationToken, Task> Persist { get; init; }

    private OrderImportReport Report => Run.Report;

    public async Task RunAsync(string path, CancellationToken cancellationToken)
    {
        await WmsImportSource.RequireAsync(path, WmsImportSource.WmsDatabase, allowEmpty: false, cancellationToken);
        await foreach (var block in WmsImportSource.ReadBlocksAsync(path, WmsPictureRow.Parse, WmsImportSource.WmsDatabase, WmsPictureImport.BlockSize, null, cancellationToken))
        {
            var added = new List<object>();
            foreach (var row in block)
            {
                Import(row, added);
            }

            Report.Batches++;
            if (!Run.DryRun && added.Count > 0)
            {
                await Persist(added, cancellationToken);
            }
        }

        Run.Finish();
    }

    private void Import(WmsPictureRow row, List<object> added)
    {
        Report.SourceRows++;
        if (!Run.BelongsToCompany(row))
        {
            Report.OtherCompany++;
            return;
        }

        if (row.IsDeleted)
        {
            Report.SkippedDeleted++;
            return;
        }

        if (ExistingPictures.Contains(row.Id))
        {
            Report.Unchanged++;
            return;
        }

        if (!Items.TryGetValue(row.ItemId, out var itemId))
        {
            Run.Findings.Add(ItemMissing, WmsPictureRow.IdColumn, row.Id);
            Report.NotImported++;
            return;
        }

        if (row.Content.Length == 0)
        {
            Run.Findings.Add(Empty, WmsPictureRow.IdColumn, row.Id);
            Report.NotImported++;
            return;
        }

        var contentType = (row.DataType ?? string.Empty).Trim().ToLowerInvariant();
        if (!WmsItemPicture.AllowedContentTypes.Contains(contentType))
        {
            Report.Count(OtherType);
        }

        if (row.Content.Length > MaskLimitBytes)
        {
            Report.Count(Large);
        }

        try
        {
            var file = WmsFile.Create(WmsFileId.New(), row.Content, contentType);
            Run.Stamp(file, row.Stamp);
            var sortOrder = PicturesPerItem.GetValueOrDefault(itemId) + 1;
            var picture = WmsItemPicture.Create(
                WmsItemPictureId.New(),
                itemId,
                file.Id,
                row.FileName ?? string.Empty,
                contentType,
                row.Description ?? string.Empty,
                row.PictureType,
                sortOrder,
                row.Id);
            Run.Stamp(picture, row.Stamp);
            PicturesPerItem[itemId] = sortOrder;
            ExistingPictures.Add(row.Id);
            added.Add(file);
            added.Add(picture);
            Report.Imported++;
        }
        catch (BusinessRuleViolationException exception)
        {
            Run.Findings.Add($"von der Regel abgelehnt ({exception.Rule}); nicht übernommen", WmsPictureRow.IdColumn, row.Id);
            Report.Failed++;
        }
    }
}
