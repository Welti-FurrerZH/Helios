using System.Globalization;
using System.Text.Json;
using Helios.Modules.Project.Domain.Checklists;
using Helios.Modules.Project.Domain.DossierOrders;
using Helios.Modules.Project.Domain.Dossiers;
using Helios.Modules.Project.Domain.DossierSteps;
using Helios.Modules.Project.Infrastructure.Persistence;
using Helios.Modules.SystemAdmin.Infrastructure.Persistence;
using Helios.Shared.Domain.Exceptions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Helios.LegacyImport;

/// <summary>
/// Übernimmt die Schritte der Dossier- und Auftrags-Checklisten aus <c>tblProjectDetailStep</c>
/// (Befehl <c>dossier-steps</c>; Entwurf Dossier, Abschnitt 7; Vertrag 6, Welle 4: nach «dossiers»).
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>
/// Liest <c>tblProjectDetailStep.json</c> oder deren Scheiben <c>tblProjectDetailStep.&lt;n&gt;.json</c>
/// als Strom (rund 3,4 Mio. Zeilen) und speichert in Blöcken; die Schritte eines Dossiers bleiben im
/// selben Block. Ein erster Durchgang prüft Format, eindeutige Schlüssel und Sortierung, bevor etwas
/// gespeichert wird. Der Export enthält nur nicht gelöschte Schritte.
/// </item>
/// <item>
/// <c>intProjectDID = 0</c>: Schritt der Dossier-Checkliste; sonst Schritt der Auftrags-Checkliste der
/// Verknüpfung (im Dossier der Verknüpfung). Der Punkt (<c>intChecklistDID</c>) wird über seinen alten
/// Schlüssel gefunden, auch ein gelöschter. Schritte ohne Dossier, ohne Verknüpfung oder ohne Punkt
/// sind verwaist und werden gezählt; je Ebene und Punkt entsteht höchstens ein Schritt (Entwurf 3.7).
/// </item>
/// <item>
/// «Gekennzeichnet von/am» kommt bei erledigten oder nicht benötigten Schritten aus Änderer und
/// Änderungszeit (<see cref="DossierLegacyMapping.StepMark"/>); der Änderer wird über seine alte Nummer
/// zum Anmeldenamen des übernommenen Benutzers. Die Prüfangaben tragen «altsystem:&lt;Nummer&gt;»; daran
/// erkennt ein späterer Lauf unberührte Schritte.
/// </item>
/// <item>
/// Wiederholbar über <c>intProjectStepID</c>: Unberührte Schritte werden nachgeführt («erledigt»,
/// «nicht benötigt», gekennzeichnet von/am), geänderte bleiben (Bericht). Übernommene Schritte eines
/// Dossiers im Export, die der Export nicht mehr enthält (im Altsystem gelöscht), werden als gelöscht
/// markiert, sofern unberührt. Dossiers ganz ohne Schritte im Export bleiben dabei unberührt.
/// </item>
/// </list>
/// </remarks>
public static class DossierStepImport
{
    public const string Command = "dossier-steps";

    public const string SourceFileName = "tblProjectDetailStep.json";

    /// <summary>Mindestens so viele Zeilen je Block; die Schritte eines Dossiers bleiben zusammen.</summary>
    public const int BlockSize = 5000;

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
        var files = DossierStepFiles.Find(exportDirectory, SourceFileName);

        var systemAdmin = services.GetRequiredService<SystemAdminDbContext>();
        var (legacyCompanyId, linked) = await OrderLegacyCompany.FindAsync(systemAdmin, tenantId, cancellationToken);
        var report = new DossierImportReport { Command = Command, DryRun = dryRun, LegacyCompanyId = legacyCompanyId };
        if (!linked)
        {
            report.Issues.Add($"An der Firma des Mandanten steht keine Firma des Altsystems; übernommen wird Firma {legacyCompanyId}.");
        }

        var context = services.GetRequiredService<ProjectDbContext>();
        var stored = await DossierImportLookups.DossiersAsync(context, tenantId, cancellationToken);
        if (!stored.Any(dossier => dossier.LegacyId is not null))
        {
            throw new InvalidDataException("Im neuen System gibt es keine übernommenen Dossiers. Zuerst den Befehl «dossiers» ausführen.");
        }

        var (_, points) = await DossierImportLookups.ChecklistsAsync(context, tenantId, cancellationToken);
        if (points.Count == 0)
        {
            throw new InvalidDataException("Im neuen System gibt es keine übernommenen Punkte von Projektchecklisten. Zuerst den Befehl «project-checklists» ausführen.");
        }

        var byLegacyId = new Dictionary<int, DossierTarget>();
        foreach (var dossier in stored)
        {
            if (dossier.LegacyId is { } legacyId)
            {
                byLegacyId.TryAdd(legacyId, dossier.ToTarget());
            }
        }

        var targets = new DossierStepTargets(
            byLegacyId,
            stored.ToDictionary(dossier => dossier.Id, dossier => dossier.ToTarget()),
            await DossierImportLookups.LinksAsync(context, tenantId, cancellationToken),
            points,
            await DossierImportLookups.UserNamesAsync(systemAdmin, cancellationToken));

        var tables = files.Count == 1
            ? "tblProjectDetailStep"
            : string.Create(CultureInfo.InvariantCulture, $"tblProjectDetailStep ({files.Count} Scheiben)");
        var run = new OrderImportRun(tenantId, dryRun, legacyCompanyId, report.AddPart(tables));

        var exportIds = await DossierStepScan.RunAsync(files, cancellationToken);
        var importer = new DossierStepImporter(run, context, targets, exportIds);
        foreach (var file in files)
        {
            await foreach (var block in OrderRowReader.ReadBlocksAsync(file, LegacyDossierStepRow.Parse, BlockSize, row => row.ProjectId, cancellationToken))
            {
                await importer.ProcessBlockAsync(block, cancellationToken);
            }
        }

        importer.Finish();
        run.Finish();
        return report;
    }
}

/// <summary>
/// Dossiers, Verknüpfungen und Punkte im neuen System, nach denen die Schritte aufgelöst werden, und
/// die Anmeldenamen der übernommenen Benutzer für «gekennzeichnet von».
/// </summary>
internal sealed record DossierStepTargets(
    IReadOnlyDictionary<int, DossierTarget> DossiersByLegacyId,
    IReadOnlyDictionary<Guid, DossierTarget> DossiersById,
    IReadOnlyDictionary<int, DossierLinkTarget> Links,
    IReadOnlyDictionary<int, DossierPointTarget> Points,
    IReadOnlyDictionary<int, string> UserNames);

/// <summary>
/// Erster Durchgang durch alle Dateien der Schritte: Format, eindeutige Schlüssel und Sortierung
/// nach Dossier (ein Dossier steht zusammenhängend in genau einer Datei). Bricht ab, bevor etwas
/// gespeichert wird.
/// </summary>
internal static class DossierStepScan
{
    private const int ReadBlockSize = 10_000;

    /// <returns>Die alten Schlüssel aller Schritte des Exports.</returns>
    public static async Task<HashSet<int>> RunAsync(IReadOnlyList<string> files, CancellationToken cancellationToken)
    {
        var ids = new HashSet<int>();
        var duplicates = new List<int>();
        var finishedProjects = new HashSet<int>();
        foreach (var file in files)
        {
            int? current = null;
            var rows = 0;
            try
            {
                await foreach (var block in OrderRowReader.ReadBlocksAsync(file, LegacyDossierStepRow.Parse, ReadBlockSize, null, cancellationToken))
                {
                    foreach (var row in block)
                    {
                        rows++;
                        if (!ids.Add(row.Id))
                        {
                            duplicates.Add(row.Id);
                        }

                        if (row.ProjectId == current)
                        {
                            continue;
                        }

                        if (current is { } finished)
                        {
                            finishedProjects.Add(finished);
                        }

                        if (finishedProjects.Contains(row.ProjectId))
                        {
                            throw new InvalidDataException(string.Create(
                                CultureInfo.InvariantCulture,
                                $"'{Path.GetFileName(file)}', Zeile {rows}: Die Schritte von intProjectID {row.ProjectId} stehen nicht zusammen " +
                                $"(Export nicht nach intProjectID sortiert, oder zwei Scheiben überschneiden sich). Bitte die Abfrage unter exports/ unverändert verwenden."));
                        }

                        current = row.ProjectId;
                    }
                }
            }
            catch (JsonException exception)
            {
                throw new InvalidDataException($"'{file}' ist kein gültiges JSON (nach Zeile {rows}): {exception.Message}", exception);
            }

            if (current is { } last)
            {
                finishedProjects.Add(last);
            }
        }

        if (duplicates.Count > 0)
        {
            throw new InvalidDataException($"Der Export der Schritte enthält intProjectStepID mehrfach: {OrderFindings.JoinIds(duplicates)}.");
        }

        return ids;
    }
}

/// <summary>Verarbeitet einen Block von Schritten: nachführen, aufräumen, anlegen, speichern.</summary>
internal sealed class DossierStepImporter(
    OrderImportRun run,
    ProjectDbContext context,
    DossierStepTargets targets,
    HashSet<int> exportIds)
{
    public const string Column = "intProjectStepID";

    private int _done;
    private int _notNeeded;

    public async Task ProcessBlockAsync(IReadOnlyList<LegacyDossierStepRow> block, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(block);
        run.Report.SourceRows += block.Count;

        var rows = new List<(LegacyDossierStepRow Row, DossierStepLevel Level)>(block.Count);
        foreach (var row in block)
        {
            if (!run.BelongsToCompany(row))
            {
                run.Report.OtherCompany++;
                continue;
            }

            rows.Add((row, DossierLegacyMapping.ResolveStepLevel(
                row.ProjectId,
                row.ProjectDetailId,
                targets.DossiersByLegacyId,
                targets.DossiersById,
                targets.Links)));
        }

        if (rows.Count == 0)
        {
            return;
        }

        // Die Dossiers der Projekte dieses Blocks: Ihre Schritte stehen vollständig im Export.
        var ownDossiers = rows
            .Select(entry => entry.Row.ProjectId)
            .Distinct()
            .Select(projectId => targets.DossiersByLegacyId.TryGetValue(projectId, out var dossier) ? dossier.Id : (Guid?)null)
            .Where(id => id is not null)
            .Select(id => id!.Value)
            .ToHashSet();
        var dossierIds = ownDossiers
            .Concat(rows.Where(entry => entry.Level.DossierId is not null).Select(entry => entry.Level.DossierId!.Value))
            .Distinct()
            .Select(DossierId.From)
            .ToList();
        var legacyIds = rows.Select(entry => entry.Row.Id).ToList();

        var stored = await context.Set<DossierStep>()
            .IgnoreQueryFilters()
            .AsTracking()
            .Where(step => step.TenantId == run.TenantId
                && ((step.LegacyId != null && legacyIds.Contains(step.LegacyId!.Value)) || dossierIds.Contains(step.DossierId)))
            .ToListAsync(cancellationToken);

        var byLegacyId = new Dictionary<int, DossierStep>();
        foreach (var step in stored)
        {
            if (step.LegacyId is { } legacyId)
            {
                byLegacyId.TryAdd(legacyId, step);
            }
        }

        RemoveDeletedInLegacy(stored, ownDossiers);
        var taken = stored.Where(step => !step.IsDeleted).Select(KeyOf).ToHashSet();

        foreach (var (row, level) in rows)
        {
            if (byLegacyId.TryGetValue(row.Id, out var existing))
            {
                UpdateExisting(existing, row);
                continue;
            }

            if (row.IsDeleted)
            {
                run.Report.SkippedDeleted++;
                run.Report.Count("nicht übernommen: im Altsystem gelöscht");
                continue;
            }

            if (!level.CanImport)
            {
                run.Report.NotImported++;
                NoteNotImportable(row, level);
                continue;
            }

            if (!targets.Points.TryGetValue(row.ChecklistStepId, out var point))
            {
                run.Report.NotImported++;
                if (row.ChecklistStepId > 0)
                {
                    run.Findings.Missing("intChecklistDID", "Punkt der Projektcheckliste", "nicht übernommen (verwaist)", row.ChecklistStepId, Column, row.Id);
                }
                else
                {
                    run.Findings.Add("ohne Punkt (intChecklistDID leer oder 0); verwaist, nicht übernommen", Column, row.Id);
                }

                continue;
            }

            var dossierId = level.DossierId!.Value;
            if (!taken.Add(DossierStepKey.Of(dossierId, level.LinkId, point.Id)))
            {
                run.Report.NotImported++;
                run.Findings.Add("weiterer Schritt zum selben Punkt auf derselben Ebene; nicht übernommen (je Punkt ein Schritt, Entwurf 3.7)", Column, row.Id);
                continue;
            }

            Create(row, level, dossierId, point);
        }

        if (!run.DryRun)
        {
            await context.SaveChangesAsync(cancellationToken);
        }

        context.ChangeTracker.Clear();
        run.Report.Batches++;
    }

    public void Finish()
    {
        run.Report.Count("davon «erledigt»", _done);
        run.Report.Count("davon «nicht benötigt»", _notNeeded);
    }

    private static DossierStepKey KeyOf(DossierStep step) =>
        DossierStepKey.Of(step.DossierId.Value, step.DossierOrderId?.Value, step.ChecklistStepId.Value);

    /// <summary>
    /// Übernommene Schritte der Dossiers dieses Blocks, die der Export nicht mehr enthält, sind im
    /// Altsystem gelöscht (der Export liefert nur nicht gelöschte): unberührt werden sie als gelöscht markiert.
    /// </summary>
    private void RemoveDeletedInLegacy(IEnumerable<DossierStep> stored, HashSet<Guid> ownDossiers)
    {
        foreach (var step in stored)
        {
            if (step.IsDeleted
                || step.LegacyId is not { } legacyId
                || exportIds.Contains(legacyId)
                || !ownDossiers.Contains(step.DossierId.Value))
            {
                continue;
            }

            if (!OrderImportRun.IsUntouchedSinceImport(step, DossierJson.EmptyStamp))
            {
                run.Report.NotUpdatedChanged++;
                run.Findings.Add("im Altsystem inzwischen gelöscht, im neuen System aber geändert; bleibt bestehen", Column, legacyId);
                continue;
            }

            step.MarkDeleted(run.Now, ImportUser.Name);
            run.Report.MarkedDeleted++;
            run.Findings.Add("im Altsystem inzwischen gelöscht (nicht mehr im Export); im neuen System als gelöscht markiert", Column, legacyId);
        }
    }

    private void UpdateExisting(DossierStep step, LegacyDossierStepRow row)
    {
        if (step.IsDeleted)
        {
            run.Report.Unchanged++;
            run.Report.Count("im neuen System gelöscht; unberührt");
            return;
        }

        if (!OrderImportRun.IsUntouchedSinceImport(step, row.Stamp))
        {
            run.Report.NotUpdatedChanged++;
            run.Findings.Add("im neuen System seit der Übernahme geändert; nicht nachgeführt", Column, row.Id);
            return;
        }

        if (row.IsDeleted)
        {
            step.MarkDeleted(row.Stamp.UpdatedAt is { } deletedAt ? OrderImportRun.ToOffset(deletedAt) : run.Now, OrderImportRun.LimitUser(row.Stamp.UpdatedBy));
            run.Report.MarkedDeleted++;
            run.Findings.Add("im Altsystem inzwischen gelöscht; im neuen System als gelöscht markiert", Column, row.Id);
            return;
        }

        try
        {
            // Neu gebildet und damit nach denselben Regeln geprüft; Ebene und Punkt bleiben (Fremdschlüssel).
            var (at, by) = DossierLegacyMapping.StepMark(row.IsDone, row.IsNotNeeded, row.Stamp, targets.UserNames);
            var fresh = DossierStep.Import(
                DossierStepId.New(),
                new DossierStepImportData(step.DossierId, step.DossierOrderId, step.ChecklistStepId, row.IsDone, row.IsNotNeeded, at, by, row.Id));
            if (OfferEntitySync.CopyValues(context.Entry(step), fresh) > 0)
            {
                run.Report.Updated++;
            }
            else
            {
                run.Report.Unchanged++;
            }
        }
        catch (DomainException exception)
        {
            run.Report.Failed++;
            run.Findings.Add($"nicht nachgeführt: {exception.Message}", Column, row.Id);
        }
    }

    private void Create(LegacyDossierStepRow row, DossierStepLevel level, Guid dossierId, DossierPointTarget point)
    {
        if (level.ChecklistId != point.ChecklistId)
        {
            run.Findings.Add("Punkt (intChecklistDID) gehört nicht zur Checkliste der Ebene (oder die Ebene hat keine); übernommen", Column, row.Id);
        }

        if (level.IsProjectMismatch)
        {
            run.Findings.Add("intProjectID ist nicht das Dossier der Verknüpfung (intProjectDID); im Dossier der Verknüpfung übernommen", Column, row.Id);
        }

        try
        {
            var (at, by) = DossierLegacyMapping.StepMark(row.IsDone, row.IsNotNeeded, row.Stamp, targets.UserNames);
            var step = DossierStep.Import(
                DossierStepId.New(),
                new DossierStepImportData(
                    DossierId.From(dossierId),
                    level.LinkId is { } linkId ? DossierOrderId.From(linkId) : null,
                    ProjectChecklistStepId.From(point.Id),
                    row.IsDone,
                    row.IsNotNeeded,
                    at,
                    by,
                    row.Id));
            run.Stamp(step, row.Stamp);
            context.Add(step);
            run.Report.Imported++;
            _done += row.IsDone ? 1 : 0;
            _notNeeded += row.IsNotNeeded ? 1 : 0;
        }
        catch (DomainException exception)
        {
            run.Report.Failed++;
            run.Findings.Add($"nicht übernommen: {exception.Message}", Column, row.Id);
        }
    }

    private void NoteNotImportable(LegacyDossierStepRow row, DossierStepLevel level)
    {
        switch (level.Kind)
        {
            case DossierStepLevelKind.LinkMissing:
                run.Findings.Missing(
                    "intProjectDID",
                    "Auftrag im Dossier (Verknüpfung)",
                    "nicht übernommen (Verknüpfung gelöscht, ausgelassen oder verwaist)",
                    row.ProjectDetailId,
                    Column,
                    row.Id);
                break;

            case DossierStepLevelKind.LinkDeleted:
                run.Findings.Add("Verknüpfung (intProjectDID) im neuen System gelöscht; nicht übernommen", Column, row.Id);
                break;

            case DossierStepLevelKind.DossierDeleted:
                run.Findings.Add("Dossier im neuen System gelöscht; nicht übernommen", Column, row.Id);
                break;

            default:
                if (row.ProjectId > 0)
                {
                    run.Findings.Missing(
                        "intProjectID",
                        "Dossier",
                        "nicht übernommen (Dossier im Altsystem gelöscht, nicht übernommen oder verwaist)",
                        row.ProjectId,
                        Column,
                        row.Id);
                }
                else
                {
                    run.Findings.Add("ohne Dossier (intProjectID leer oder 0); verwaist, nicht übernommen", Column, row.Id);
                }

                break;
        }
    }
}
