using FluentResults;
using Helios.Modules.Tablet.Application.Common;
using Helios.Modules.Tablet.Application.Common.Ports;
using Helios.Modules.Tablet.Domain;
using Helios.Modules.Tablet.Domain.Format;
using Helios.Modules.Tablet.Domain.Keys;
using Helios.Modules.Tablet.Domain.Outbound;
using Helios.Modules.Tablet.Domain.Runs;
using Helios.Modules.Tablet.Domain.Transfers;
using Helios.Shared.Application.Business;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Abstractions;
using Microsoft.Extensions.Logging;

namespace Helios.Modules.Tablet.Application.Outbound;

/// <summary>Was mit einer Etappe geschehen ist.</summary>
public enum OutboundTaskResult
{
    /// <summary>Die Datei liegt im Ordner «Dispo2XOR» (Status 5 gesetzt oder von der Warteschlange nachgeholt).</summary>
    Sent = 1,

    /// <summary>Die Datei ist erzeugt und wartet auf die Abholung einer Mitarbeiterliste (XR-06, XF-11).</summary>
    Deferred = 2,

    /// <summary>Probelauf: Die Datei liegt im Probeordner; der Status bleibt.</summary>
    DryRun = 3,

    /// <summary>Nicht gesendet (Grund in <see cref="OutboundTaskOutcome.Rule"/>).</summary>
    NotSent = 4,

    /// <summary>Gescheitert (Schreiben oder ein unerwarteter Fehler); die Etappe bleibt markiert.</summary>
    Failed = 5,
}

/// <summary>Ergebnis des Sendens einer Etappe (5.2).</summary>
public sealed record OutboundTaskOutcome(OutboundTaskResult Result, Guid TaskId, string ExternalOrderId, string Message, string? Rule)
{
    /// <summary><c>true</c>, wenn die Datei im Ordner «Dispo2XOR» liegt.</summary>
    public bool IsSent => Result == OutboundTaskResult.Sent;

    /// <summary>Das Ergebnis für die Tafel.</summary>
    public TaskTransferResultDto ToDto() => new(IsSent, ExternalOrderId, Message, Rule);
}

/// <summary>Ergebnis des Schreibens einer Liste (5.3).</summary>
public sealed record OutboundListOutcome(bool Written, int FileKind, Guid? FileId, string FileName, int Elements, string Message, string? Rule);

/// <summary>
/// Verwirft die nicht gespeicherten Änderungen des Moduls, nachdem das Senden einer Etappe gescheitert
/// ist (z. B. am eindeutigen Index beim Speichern). Sonst bliebe die fehlerhafte Zeile verfolgt, und jedes
/// weitere Speichern im selben Scope scheiterte mit: alle übrigen Etappen der Nacht und der Abschluss des
/// Laufs. Die Umsetzung in der Infrastruktur arbeitet mit dem <c>ChangeTracker</c>.
/// </summary>
public interface IOutboundChangeReset
{
    /// <summary>Verwirft neue, geänderte und gelöschte, noch nicht gespeicherte Einträge; Rückgabe: ihre Zahl.</summary>
    int DiscardUnsaved();
}

/// <summary>
/// Kern des Ausgangs (Entwurf 5.1 bis 5.4), gemeinsam für die Befehle und den Hintergrunddienst:
/// eine Etappe senden, eine Liste schreiben, die Warteschlange abarbeiten, alte Etappen schliessen,
/// eine Datei zurückziehen. Geschrieben wird nur über <see cref="ITabletFolder"/>, im Probelauf nur
/// in den Probeordner; der Übertragungsstatus nur über <see cref="ITabletOrderWriter"/> und nie im
/// Probelauf. Ereignisse und Bemerkungen tragen nur Kennungen, Dateinamen, Zahlen und Regelnamen.
/// </summary>
public sealed class TabletOutboundEngine(
    TabletOptions options,
    ITabletOrderSource orderSource,
    ITabletOrderWriter orderWriter,
    ITabletResourceSource resourceSource,
    ITabletItemSource itemSource,
    ITabletFolder folder,
    IExternalKeys externalKeys,
    IExternalKeyLookup keyLookup,
    IKnownEmployeeNumbers knownNumbers,
    ITabletRunRepository runs,
    ITabletOutboundFileRepository files,
    ITabletTaskTransferRepository transfers,
    ITabletEventRepository events,
    ITabletUnitOfWork unitOfWork,
    IOutboundChangeReset changeReset,
    IDateTimeProvider clock,
    ITenantContext tenantContext,
    ILogger<TabletOutboundEngine> logger)
{
    /// <summary>Höchstzahl Etappen je Aufruf eines Ports.</summary>
    public const int ChunkSize = 200;

    /// <summary>Meldung bei einer fremden Datei im Ordner (5.4, 7.2).</summary>
    public const string ForeignWriterMessage = "Im Ordner «Dispo2XOR» liegt eine Datei, die Helios nicht geschrieben hat; Helios schreibt nichts.";

    /// <summary>Meldung, wenn der Ordner «Dispo2XOR» fehlt oder nicht erreichbar ist.</summary>
    public const string FolderUnreachableMessage = "Der Ordner «Dispo2XOR» ist nicht erreichbar; Helios schreibt nichts und wertet die Abholung nicht aus.";

    /// <summary>Meldung, wenn die Kennung schon dem Stand einer anderen Etappe gehört.</summary>
    public const string OrderIdTakenMessage = "Die Kennung wurde schon für eine andere (gelöschte oder umnummerierte) Etappe verwendet; Helios sendet sie nicht für eine zweite Etappe.";

    /// <summary>Meldung, wenn der Mandant nicht der eingestellte ist.</summary>
    public const string OtherTenantMessage = "Die Übertragung an das Tablet ist für diese Firma nicht eingerichtet.";

    private static readonly int[] _openStates = [TabletOutboundFileStates.Created, TabletOutboundFileStates.Written];

    private PreviewOutboundKeyResolver? _preview;

    /// <summary>Die Einstellungen.</summary>
    public TabletOptions Options => options;

    /// <summary>Jetzt (UTC).</summary>
    public DateTime UtcNow => clock.UtcNow.UtcDateTime;

    /// <summary>Angemeldet und mindestens eines der Rechte.</summary>
    public static Result EnsureAccess(ICurrentUser currentUser, params string[] anyOf)
    {
        ArgumentNullException.ThrowIfNull(currentUser);
        ArgumentNullException.ThrowIfNull(anyOf);
        if (!currentUser.IsAuthenticated)
        {
            return Result.Fail(new UnauthorizedError());
        }

        return anyOf.Any(currentUser.HasPermission) ? Result.Ok() : Result.Fail(ForbiddenError.MissingPermission(anyOf[0]));
    }

    /// <summary>Hauptschalter und Richtung «Ausgang» sind eingeschaltet, und der Mandant ist der eingestellte.</summary>
    public Result EnsureOutboundActive()
    {
        if (!options.IsOutboundActive)
        {
            return Result.Fail(TabletErrors.Rule(TabletRules.TransferDisabled, "Die Übertragung an das Tablet ist ausgeschaltet."));
        }

        return EnsureTenant();
    }

    /// <summary>
    /// Der Mandant des Aufrufs ist der eingestellte (<c>Helios:Tablet:TenantId</c>): Ordner und
    /// Dateinamen gehören genau einer Firma. Ohne Einstellung gilt das für keinen Mandanten.
    /// </summary>
    public Result EnsureTenant() =>
        IsConfiguredTenant
            ? Result.Ok()
            : Result.Fail(TabletErrors.Rule(TabletOutboundRules.OtherTenant, OtherTenantMessage));

    /// <summary><c>true</c>, wenn der Mandant des Scopes der eingestellte ist.</summary>
    public bool IsConfiguredTenant => tenantContext.HasTenant && options.IsTenant(tenantContext.CurrentTenant.Value);

    /// <summary>Die Ports zum Auftrag sind angeschlossen.</summary>
    public Result EnsureOrderPorts()
    {
        if (!orderSource.IsAvailable)
        {
            return Result.Fail(IntegrationErrors.Unavailable(UnavailableTabletOrderSource.PortName));
        }

        return orderWriter.IsAvailable ? Result.Ok() : Result.Fail(IntegrationErrors.Unavailable(UnavailableTabletOrderWriter.PortName));
    }

    /// <summary>Der Port der Daten einer Liste ist angeschlossen.</summary>
    public Result EnsureListPort(int fileKind) => fileKind switch
    {
        TabletFileKinds.Users or TabletFileKinds.Vehicles => resourceSource.IsAvailable
            ? Result.Ok()
            : Result.Fail(IntegrationErrors.Unavailable(UnavailableTabletResourceSource.PortName)),
        TabletFileKinds.Items => itemSource.IsAvailable
            ? Result.Ok()
            : Result.Fail(IntegrationErrors.Unavailable(UnavailableTabletItemSource.PortName)),
        _ => EnsureOrderPorts(),
    };

    /// <summary>Speichert die verfolgten Änderungen des Moduls.</summary>
    public Task SaveAsync(CancellationToken cancellationToken) => unitOfWork.SaveChangesAsync(cancellationToken);

    /// <summary>Daten einer Etappe; <c>null</c>, wenn es sie nicht (mehr) gibt.</summary>
    public async Task<Result<TabletTaskSource?>> LoadTaskAsync(Guid taskId, CancellationToken cancellationToken)
    {
        var loaded = await orderSource.GetTasksAsync([taskId], cancellationToken);
        return loaded.IsFailed
            ? Result.Fail<TabletTaskSource?>(loaded.Errors)
            : Result.Ok(loaded.Value.FirstOrDefault(task => task.TaskId == taskId));
    }

    /// <summary>Beginnt einen Lauf und speichert ihn sofort (die Lauf-Nr. erscheint als «ID» im Dialog).</summary>
    public async Task<TabletRun> StartRunAsync(int kind, int trigger, DateOnly? businessDate, Guid? requestedByUserId, CancellationToken cancellationToken)
    {
        var number = await runs.NextRunNumberAsync(cancellationToken);
        var run = TabletRun.Start(Guid.CreateVersion7(), number, kind, trigger, businessDate, UtcNow, requestedByUserId);
        await runs.AddAsync(run, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return run;
    }

    /// <summary>Beendet einen Lauf.</summary>
    public void FinishRun(TabletRun run, string remarks, bool withErrors)
    {
        ArgumentNullException.ThrowIfNull(run);
        run.Finish(UtcNow, remarks, withErrors);
        runs.Update(run);
    }

    /// <summary>Ein Lauf ist gescheitert.</summary>
    public void FailRun(TabletRun run, string remarks)
    {
        ArgumentNullException.ThrowIfNull(run);
        run.Fail(UtcNow, remarks);
        runs.Update(run);
    }

    /// <summary>
    /// Sendet eine Etappe (5.2): prüfen (XR-01 bis XR-05), bei unbekanntem Teamleiter zuerst die
    /// Mitarbeiterliste (XR-06), Schlüssel auflösen, Datei erzeugen und speichern (Schritt 4), unteilbar
    /// schreiben (Schritt 5), Status 1 → 5 (Schritt 6). Ein Fehler trifft nur diese Etappe (XF-05).
    /// </summary>
    /// <param name="run">Der Lauf (Abend oder einzeln).</param>
    /// <param name="task">Die Etappe.</param>
    /// <param name="acceptInPortal">Status 5 wie 1 behandeln (nur «Neu senden» im Probelauf).</param>
    /// <param name="cancellationToken">Abbruchsignal.</param>
    public async Task<OutboundTaskOutcome> SendTaskAsync(TabletRun run, TabletTaskSource task, bool acceptInPortal, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(task);
        var orderId = OutboundSelection.CanFormatOrderId(task.OrderNumber, task.TaskNumber)
            ? ExternalOrderId.Format(task.OrderNumber, task.TaskNumber)
            : string.Empty;
        try
        {
            return await SendTaskCoreAsync(run, task, orderId, acceptInPortal, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception exception) when (OutboundKeys.RuleOf(exception) is { } rule)
        {
            var transfer = orderId.Length > 0 ? await transfers.FindByTaskAsync(task.TaskId, cancellationToken) : null;
            return await NotSentAsync(run, task.TaskId, orderId, transfer, rule, KeysMessage(rule), cancellationToken);
        }
        catch (Exception exception)
        {
            logger.LogWarning("Tablet: Senden einer Etappe ist gescheitert ({ErrorType}).", exception.GetType().FullName);

            // Die nicht gespeicherten Änderungen dieser Etappe verwerfen: Ein gescheitertes Speichern darf
            // weder die übrigen Etappen noch den Abschluss des Laufs mitreissen (XF-05). Was vorher geschah,
            // ist gespeichert (jeder Weg durch SendTaskCoreAsync endet mit einem Speichern).
            changeReset.DiscardUnsaved();
            var message = $"Fehler beim Senden ({exception.GetType().Name}); die Etappe bleibt markiert.";
            await AddEventAsync(run.Id, task.TaskId, orderId, TabletTransferEventKinds.Error, Subject(orderId, message), null, cancellationToken);
            await SaveAfterFailureAsync(cancellationToken);
            return new OutboundTaskOutcome(OutboundTaskResult.Failed, task.TaskId, orderId, message, null);
        }
    }

    /// <summary>
    /// Schreibt eine Stammdatenliste (5.3) aus den Daten der Ports. Port-Fehler kommen als Fehler
    /// zurück; eine fremde Datei im Ordner, fehlende Zähler oder ein gescheitertes Schreiben als
    /// Ergebnis mit <see cref="OutboundListOutcome.Written"/> = <c>false</c>.
    /// </summary>
    public async Task<Result<OutboundListOutcome>> WriteListAsync(TabletRun run, int fileKind, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(run);
        if (!TabletFileKinds.IsMasterData(fileKind))
        {
            throw new ArgumentOutOfRangeException(nameof(fileKind), fileKind, "Keine Stammdatenliste.");
        }

        var dryRun = options.DryRun;
        var label = OutboundText.ListName(fileKind);
        if (!dryRun && await CheckOutboundFolderAsync(cancellationToken) is { } blocked)
        {
            return Result.Ok(new OutboundListOutcome(false, fileKind, null, string.Empty, 0, blocked.Message, blocked.Rule));
        }

        byte[] bytes;
        int count;
        string detail;
        try
        {
            switch (fileKind)
            {
                case TabletFileKinds.Users:
                    {
                        var employees = await resourceSource.ListEmployeesAsync(cancellationToken);
                        if (employees.IsFailed)
                        {
                            return Result.Fail<OutboundListOutcome>(employees.Errors);
                        }

                        var content = OutboundFileBuilder.BuildUsers(employees.Value);
                        bytes = ImportXmlWriter.WriteUsers(options.ContentFileHeader, content.Users);
                        count = content.Users.Count;
                        detail = string.Concat(
                            OutboundText.Count(count),
                            " Einträge",
                            content.WithoutNumber > 0 ? $", {OutboundText.Count(content.WithoutNumber)} ohne Personalnummer" : string.Empty,
                            content.Duplicates > 0 ? $", {OutboundText.Count(content.Duplicates)} doppelte Nummern" : string.Empty);
                        break;
                    }

                case TabletFileKinds.Vehicles:
                    {
                        var vehicles = await resourceSource.ListVehiclesAsync(cancellationToken);
                        if (vehicles.IsFailed)
                        {
                            return Result.Fail<OutboundListOutcome>(vehicles.Errors);
                        }

                        var resolver = KeyResolver(dryRun);
                        var requests = OutboundFileBuilder.VehicleKeyRequests(vehicles.Value);
                        var vehicleKeys = await resolver.ResolveAsync(ExternalKeyKinds.Vehicle, requests.Vehicles, cancellationToken);
                        var agencyKeys = await resolver.ResolveAsync(ExternalKeyKinds.AgencyVehicle, requests.AgencyVehicles, cancellationToken);
                        var content = OutboundFileBuilder.BuildVehicles(vehicles.Value, vehicleKeys, agencyKeys);
                        bytes = ImportXmlWriter.WriteVehicles(options.ContentFileHeader, content.Vehicles);
                        count = content.Vehicles.Count;
                        detail = string.Concat(
                            OutboundText.Count(count),
                            " Einträge",
                            content.WithoutType > 0 ? $", {OutboundText.Count(content.WithoutType)} ohne Funktion" : string.Empty);
                        break;
                    }

                default:
                    {
                        var items = await itemSource.ListItemsAsync(cancellationToken);
                        if (items.IsFailed)
                        {
                            return Result.Fail<OutboundListOutcome>(items.Errors);
                        }

                        var itemKeys = await KeyResolver(dryRun)
                            .ResolveAsync(ExternalKeyKinds.Item, OutboundFileBuilder.ItemKeyRequests(items.Value), cancellationToken);
                        var content = OutboundFileBuilder.BuildItems(items.Value, itemKeys);
                        bytes = ImportXmlWriter.WriteItems(content.Items);
                        count = content.Items.Count;
                        detail = string.Concat(
                            OutboundText.Count(count),
                            " Einträge",
                            content.Duplicates > 0 ? $", {OutboundText.Count(content.Duplicates)} doppelte Schlüssel" : string.Empty);
                        break;
                    }
            }
        }
        catch (Exception exception) when (OutboundKeys.RuleOf(exception) is { } rule)
        {
            var message = $"{label}: {KeysMessage(rule)}";
            await AddEventAsync(run.Id, null, null, TabletTransferEventKinds.Error, message, rule, cancellationToken);
            return Result.Ok(new OutboundListOutcome(false, fileKind, null, string.Empty, 0, message, rule));
        }

        var file = await CreateFileAsync(run, fileKind, bytes, count, dryRun, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        if (!await WriteFileAsync(file, cancellationToken))
        {
            var failed = $"{label} {file.FileName}: Schreiben in den Ordner gescheitert.";
            await AddEventAsync(run.Id, null, null, TabletTransferEventKinds.Error, failed, TabletOutboundRules.WriteFailed, cancellationToken);
            await unitOfWork.SaveChangesAsync(cancellationToken);
            return Result.Ok(new OutboundListOutcome(false, fileKind, file.Id, file.FileName, count, failed, TabletOutboundRules.WriteFailed));
        }

        // Die Nummern der Liste gelten erst als bekannt, wenn XOR sie abgeholt hat (MonitorAsync, XR-06).
        var text = string.Concat(dryRun ? "Probelauf: " : string.Empty, label, " ", file.FileName, " geschrieben (", detail, ").");
        await AddEventAsync(run.Id, null, null, TabletTransferEventKinds.Sent, text, null, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return Result.Ok(new OutboundListOutcome(true, fileKind, file.Id, file.FileName, count, text, null));
    }

    /// <summary>
    /// Prüft den Ordner «Dispo2XOR» vor dem Schreiben: <c>null</c>, wenn Helios schreiben darf, sonst der
    /// Grund. Gesperrt ist er, wenn er fehlt oder nicht erreichbar ist, oder wenn eine <c>*.xml</c> bzw.
    /// <c>*.imp</c> darin liegt, die keine Namensform einer eigenen, noch nicht abgeholten Datei ist (5.4,
    /// Schutz gegen Parallelbetrieb 7.2).
    /// </summary>
    public async Task<OutboundRejection?> CheckOutboundFolderAsync(CancellationToken cancellationToken)
    {
        IReadOnlyList<TabletFolderEntry> entries;
        try
        {
            entries = await folder.ListAsync(TabletFolderKind.Outbound, cancellationToken);
        }
        catch (Exception exception) when (IsFolderError(exception))
        {
            logger.LogWarning("Tablet: Der Ordner «Dispo2XOR» ist nicht erreichbar ({ErrorType}); Helios schreibt nicht.", exception.GetType().FullName);
            return new OutboundRejection(TabletOutboundRules.FolderUnreachable, FolderUnreachableMessage);
        }

        if (entries.Count == 0)
        {
            return null;
        }

        var own = new HashSet<string>(await files.ListOpenFileNamesAsync(cancellationToken), StringComparer.OrdinalIgnoreCase);
        foreach (var created in await files.ListByStateAsync([TabletOutboundFileStates.Created], cancellationToken))
        {
            if (!created.IsDryRun)
            {
                own.Add(created.FileName);
            }
        }

        var foreign = entries.Count(entry => OutboundFileState.IsForeign(entry, own));
        if (foreign == 0)
        {
            return null;
        }

        logger.LogWarning("Tablet: {Count} fremde Datei(en) im Ordner «Dispo2XOR»; Helios schreibt nicht.", foreign);
        return new OutboundRejection(TabletRules.TransferForeignWriter, ForeignWriterMessage);
    }

    /// <summary>
    /// <c>true</c>, wenn Aufträge geschrieben werden dürfen (XR-06, XF-11): Keine Mitarbeiterliste ist
    /// erst erzeugt oder liegt seit weniger als <c>MasterDataLeadMinutes</c> ungelesen im Ordner.
    /// </summary>
    public async Task<bool> IsOrderGateOpenAsync(CancellationToken cancellationToken)
    {
        var now = UtcNow;
        var lead = TimeSpan.FromMinutes(options.MasterDataLeadMinutes);
        var open = await files.ListByStateAsync(_openStates, cancellationToken);
        return !open.Any(file => !file.IsDryRun
            && file.FileKind == TabletFileKinds.Users
            && (file.State == TabletOutboundFileStates.Created
                || (file.State == TabletOutboundFileStates.Written && (file.WrittenAt ?? now) + lead > now)));
    }

    /// <summary>
    /// <c>true</c>, wenn die Listen eines Laufs «Stammdaten» abgeholt sind oder der Lauf seit
    /// <c>MasterDataLeadMinutes</c> zurückliegt (5.1 Schritt 5).
    /// </summary>
    public async Task<bool> AreListsSettledAsync(TabletRun masterRun, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(masterRun);
        if (UtcNow >= masterRun.StartedAt.AddMinutes(options.MasterDataLeadMinutes))
        {
            return true;
        }

        var open = await files.ListByStateAsync(_openStates, cancellationToken);
        return !open.Any(file => file.RunId == masterRun.Id && file.State is TabletOutboundFileStates.Created or TabletOutboundFileStates.Written);
    }

    /// <summary>
    /// Ein Schritt der Warteschlange: Abholung überwachen (5.4), erzeugte Dateien schreiben (5.2
    /// Wiederanlauf, wartende Aufträge nach XR-06), Status 5 nachholen (5.2 Schritt 6), Inhalte nach
    /// <c>KeepContentDays</c> leeren (5.7).
    /// </summary>
    /// <returns>
    /// Zahl der Änderungen an Dateien und Etappen. Fehlt der Ordner «Dispo2XOR» oder ist er nicht
    /// erreichbar, scheitert der Schritt mit <c>tablet.transfer.folder_unreachable</c>, nachdem der Rest
    /// getan ist (Status 5 nachholen, Inhalte leeren); die Zustände der Dateien bleiben.
    /// </returns>
    public async Task<Result<int>> ProcessQueueAsync(CancellationToken cancellationToken)
    {
        var (changes, reachable) = await MonitorAsync(cancellationToken);

        var pending = await transfers.ListPendingAsync(cancellationToken);
        var byFile = new Dictionary<Guid, TabletTaskTransfer>();
        foreach (var transfer in pending)
        {
            if (transfer.PendingFileId is { } fileId)
            {
                byFile.TryAdd(fileId, transfer);
            }
        }

        var (written, blockRule) = await WriteCreatedAsync(byFile, cancellationToken);
        changes += written;

        var toConfirm = new List<(TabletTaskTransfer Transfer, TabletOutboundFile File)>();
        foreach (var transfer in pending)
        {
            if (transfer.PendingFileId is not { } fileId)
            {
                continue;
            }

            var file = await files.FindAsync(fileId, cancellationToken);
            if (file is null || file.IsDryRun || file.State is TabletOutboundFileStates.Withdrawn or TabletOutboundFileStates.Failed)
            {
                transfer.ClearPending();
                transfers.Update(transfer);
                changes++;
                continue;
            }

            if (file.State != TabletOutboundFileStates.Created)
            {
                toConfirm.Add((transfer, file));
            }
        }

        if (toConfirm.Count > 0)
        {
            changes += await ConfirmAsync(toConfirm, cancellationToken);
        }

        await files.ClearContentAsync(UtcNow.AddDays(-options.KeepContentDays), cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        if (options.DryRun || (reachable && blockRule != TabletOutboundRules.FolderUnreachable))
        {
            return Result.Ok(changes);
        }

        return Result.Fail<int>(TabletErrors.Rule(TabletOutboundRules.FolderUnreachable, FolderUnreachableMessage));
    }

    /// <summary>
    /// Automatisch schliessen (XR-14, XF-19): Etappen mit Status 1, deren Datum mindestens
    /// <c>AutoCloseAfterMonths</c> Monate vor <paramref name="businessDate"/> liegt, werden 9 (je
    /// Mandant). Etappen mit einer Datei unterwegs bleiben. Im Probelauf wird nur gezählt.
    /// </summary>
    /// <returns>Zahl der geänderten (im Probelauf: der betroffenen) Etappen.</returns>
    public async Task<Result<int>> AutoCloseAsync(TabletRun run, DateOnly businessDate, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(run);
        var upTo = businessDate.AddMonths(-options.AutoCloseAfterMonths);
        var ids = await orderSource.ListAutoCloseTaskIdsAsync(upTo, cancellationToken);
        if (ids.IsFailed)
        {
            return Result.Fail<int>(ids.Errors);
        }

        var candidates = ids.Value.Where(id => id != Guid.Empty).Distinct().ToList();
        if (candidates.Count == 0)
        {
            return Result.Ok(0);
        }

        var known = (await transfers.ListByTasksAsync(candidates, cancellationToken)).ToDictionary(transfer => transfer.TaskId);
        candidates = candidates.Where(id => !(known.TryGetValue(id, out var transfer) && transfer.IsPending)).ToList();
        if (options.DryRun)
        {
            return Result.Ok(candidates.Count);
        }

        var changed = 0;
        var text = $"Automatisch geschlossen: Datum bis {OutboundText.Date(upTo)} (älter als {OutboundText.Count(options.AutoCloseAfterMonths)} Monate).";
        foreach (var chunk in candidates.Chunk(ChunkSize))
        {
            var result = await orderWriter.SetTransferStatusAsync(
                chunk.Select(id => new TabletStatusChange(id, [TabletTransferStatuses.Marked], TabletTransferStatuses.AutoClosed)).ToList(),
                cancellationToken);
            if (result.IsFailed)
            {
                await unitOfWork.SaveChangesAsync(cancellationToken);
                return Result.Fail<int>(result.Errors);
            }

            changed += result.Value;
            foreach (var id in chunk)
            {
                var orderId = known.TryGetValue(id, out var transfer) ? transfer.ExternalOrderId : null;
                await AddEventAsync(run.Id, id, orderId, TabletTransferEventKinds.AutoClosed, text, null, cancellationToken);
            }
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        return Result.Ok(changed);
    }

    /// <summary>
    /// Zieht eine Hindatei zurück (5.4): löscht alle Namensformen im Ordner und setzt Zustand 5. Eine
    /// Etappe, die auf diese Datei wartete, bleibt markiert (Status 1); eine schon auf P gesetzte
    /// Etappe bleibt P, bis jemand «Neu senden» wählt.
    /// </summary>
    public async Task<Result> WithdrawAsync(Guid fileId, CancellationToken cancellationToken)
    {
        var file = await files.FindAsync(fileId, cancellationToken);
        if (file is null)
        {
            return Result.Fail(new NotFoundError("Hindatei", fileId));
        }

        switch (file.State)
        {
            case TabletOutboundFileStates.PickedUp:
                return Result.Fail(TabletErrors.Rule(TabletOutboundRules.PickedUp, "Die Datei ist schon abgeholt und kann nicht zurückgezogen werden."));
            case TabletOutboundFileStates.Withdrawn:
            case TabletOutboundFileStates.Failed:
                return Result.Fail(TabletErrors.Rule(TabletOutboundRules.NotInFolder, "Die Datei liegt nicht mehr im Ordner."));
        }

        // Eine erzeugte Datei, die schon bereitlag, kann nach einem Abbruch sichtbar im Ordner liegen.
        if (file.State != TabletOutboundFileStates.Created || IsStaged(file))
        {
            if (!file.IsDryRun && options.DryRun)
            {
                return Result.Fail(TabletErrors.Rule(TabletRules.TransferDisabled, "Im Probelauf wird im Ordner «Dispo2XOR» nichts gelöscht."));
            }

            var target = Target(file);
            IReadOnlyList<TabletFolderEntry> entries;
            try
            {
                entries = await folder.ListAsync(target, cancellationToken);
            }
            catch (Exception exception) when (IsFolderError(exception))
            {
                return Result.Fail(TabletErrors.Rule(TabletOutboundRules.FolderUnreachable, FolderUnreachableMessage));
            }

            try
            {
                foreach (var form in OutboundFileState.FindForms(file.FileName, entries))
                {
                    await folder.DeleteAsync(target, form.Name, cancellationToken);
                }

                var staged = StagedName(file.FileName);
                if (entries.Any(entry => IsName(entry, staged)))
                {
                    await folder.DeleteAsync(target, staged, cancellationToken);
                }
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                return Result.Fail(TabletErrors.Rule(TabletOutboundRules.FileInUse, "Die Datei ist gerade in Bearbeitung; bitte später erneut versuchen."));
            }
        }

        file.MarkWithdrawn();
        files.Update(file);

        var waiting = (await transfers.ListPendingAsync(cancellationToken)).FirstOrDefault(transfer => transfer.PendingFileId == file.Id);
        if (waiting is not null)
        {
            waiting.ClearPending();
            waiting.RecordError("Die Datei wurde zurückgezogen.");
            transfers.Update(waiting);
        }

        await FileEventAsync(file, TabletTransferEventKinds.NotSent, "zurückgezogen", cancellationToken);
        return Result.Ok();
    }

    private async Task<OutboundTaskOutcome> SendTaskCoreAsync(TabletRun run, TabletTaskSource task, string orderId, bool acceptInPortal, CancellationToken cancellationToken)
    {
        var rejection = OutboundSelection.Check(task, acceptInPortal);
        var (transfer, taken) = orderId.Length > 0 ? await GetTransferAsync(task, orderId, cancellationToken) : (null, false);
        if (taken && rejection is null)
        {
            // Die Kennung gehört dem Stand einer anderen Etappe (eindeutig je Mandant): nichts anlegen.
            rejection = new OutboundRejection(TabletOutboundRules.OrderIdTaken, OrderIdTakenMessage);
        }

        if (rejection is not null || transfer is null)
        {
            rejection ??= new OutboundRejection(TabletRules.FormatInvalid, "Auftrags- und Etappennummer ergeben keine Kennung für das Tablet.");
            return await NotSentAsync(run, task.TaskId, orderId, transfer, rejection.Rule, rejection.Message, cancellationToken);
        }

        if (transfer.IsPending)
        {
            return await NotSentAsync(run, task.TaskId, orderId, transfer, TabletRules.TransferPending, "Für die Etappe ist bereits eine Datei unterwegs.", cancellationToken);
        }

        var dryRun = options.DryRun;
        var deferred = false;
        if (!dryRun)
        {
            if (await CheckOutboundFolderAsync(cancellationToken) is { } blocked)
            {
                return await NotSentAsync(run, task.TaskId, orderId, transfer, blocked.Rule, blocked.Message, cancellationToken);
            }

            var leader = OutboundSelection.FindLeader(task)!;
            var unknown = await knownNumbers.FindUnknownAsync([leader.ResourceNumber], cancellationToken);
            if (unknown.Count > 0 && !await IsInOpenUserListAsync(leader.ResourceNumber, cancellationToken))
            {
                // XR-06: XOR kennt den Teamleiter noch nicht (abgeholt hat es keine Liste mit ihm), und keine
                // erzeugte oder ungelesen liegende Liste trägt ihn; zuerst die Mitarbeiterliste.
                var list = await WriteListAsync(run, TabletFileKinds.Users, cancellationToken);
                if (list.IsFailed || !list.Value.Written)
                {
                    var rule = list.IsFailed ? TabletRules.TransferNoLeader : list.Value.Rule ?? TabletOutboundRules.WriteFailed;
                    return await NotSentAsync(run, task.TaskId, orderId, transfer, rule, "Die Mitarbeiterliste für den Teamleiter konnte nicht geschrieben werden.", cancellationToken);
                }

                deferred = true;
            }
            else
            {
                deferred = !await IsOrderGateOpenAsync(cancellationToken);
            }
        }

        // Im Probelauf werden Schlüssel nur gelesen: nichts wird angelegt, kein Zähler weitergezählt.
        var keys = await OutboundKeys.ResolveAsync(KeyResolver(dryRun), OutboundFileBuilder.KeyRequests(task), cancellationToken);
        var record = OutboundFileBuilder.BuildOrderFile(task, keys);
        var bytes = ImportXmlWriter.WriteOrders(options.ContentFileHeader, [record]);
        var file = await CreateFileAsync(run, TabletFileKinds.Order, bytes, 1, dryRun, cancellationToken);
        if (!dryRun)
        {
            transfer.SetPending(file.Id);
            transfers.Update(transfer);
        }

        // 5.2 Schritt 4: Datei, wartende Etappe und neue Schlüssel in einer Transaktion.
        await unitOfWork.SaveChangesAsync(cancellationToken);

        if (deferred)
        {
            var waiting = $"Wartet auf die Abholung der Mitarbeiterliste; der Auftrag folgt spätestens in {OutboundText.Count(options.MasterDataLeadMinutes)} Minuten.";
            return new OutboundTaskOutcome(OutboundTaskResult.Deferred, task.TaskId, orderId, Subject(orderId, waiting), null);
        }

        if (!await WriteFileAsync(file, cancellationToken))
        {
            const string failed = "Die Datei konnte nicht in den Ordner geschrieben werden; die Etappe bleibt markiert.";
            transfer.ClearPending();
            transfer.RecordError(failed);
            transfers.Update(transfer);
            await AddEventAsync(run.Id, task.TaskId, orderId, TabletTransferEventKinds.Error, Subject(orderId, failed), TabletOutboundRules.WriteFailed, cancellationToken);
            await unitOfWork.SaveChangesAsync(cancellationToken);
            return new OutboundTaskOutcome(OutboundTaskResult.Failed, task.TaskId, orderId, Subject(orderId, failed), TabletOutboundRules.WriteFailed);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        if (dryRun)
        {
            var probe = $"Probelauf: {orderId} in den Probeordner geschrieben ({file.FileName}); der Status bleibt.";
            await AddEventAsync(run.Id, task.TaskId, orderId, TabletTransferEventKinds.Sent, probe, null, cancellationToken);
            await unitOfWork.SaveChangesAsync(cancellationToken);
            return new OutboundTaskOutcome(OutboundTaskResult.DryRun, task.TaskId, orderId, probe, null);
        }

        await ConfirmAsync([(transfer, file)], cancellationToken);
        return new OutboundTaskOutcome(OutboundTaskResult.Sent, task.TaskId, orderId, SentMessage(orderId), null);
    }

    /// <summary>
    /// 5.4: Abholung überwachen. Fehlt der Ordner «Dispo2XOR» oder ist er nicht erreichbar, bleibt jeder
    /// Zustand: Ein leerer Blick in einen fehlenden Ordner heisst nicht «abgeholt».
    /// </summary>
    private async Task<(int Changes, bool Reachable)> MonitorAsync(CancellationToken cancellationToken)
    {
        var watched = (await files.ListByStateAsync([TabletOutboundFileStates.Written, TabletOutboundFileStates.Stuck], cancellationToken))
            .Where(file => !file.IsDryRun)
            .ToList();
        if (watched.Count == 0)
        {
            return (0, true);
        }

        var now = UtcNow;
        IReadOnlyList<TabletFolderEntry> entries;
        try
        {
            entries = await folder.ListAsync(TabletFolderKind.Outbound, cancellationToken);
        }
        catch (Exception exception) when (IsFolderError(exception))
        {
            logger.LogWarning("Tablet: Der Ordner «Dispo2XOR» ist nicht erreichbar ({ErrorType}); die Abholung wird nicht ausgewertet.", exception.GetType().FullName);
            return (0, false);
        }

        var changes = 0;
        var pickedUpNumbers = new HashSet<int>();
        foreach (var file in watched)
        {
            var state = OutboundFileState.Evaluate(file.FileName, entries, file.WrittenAt ?? now, now, options.StuckAfterMinutes);
            var forms = OutboundFileState.FindForms(file.FileName, entries);
            if (state == TabletOutboundFileStates.PickedUp)
            {
                if (file.MarkPickedUp(now))
                {
                    files.Update(file);
                    if (file.FileKind == TabletFileKinds.Users && file.Content is { } content)
                    {
                        // XR-06: Erst die abgeholte Liste macht ihre Personalnummern in XOR bekannt.
                        pickedUpNumbers.UnionWith(OutboundXml.UserNumbers(OutboundXml.TryLoad(content)));
                    }

                    await FileEventAsync(file, TabletTransferEventKinds.PickedUp, "abgeholt", cancellationToken);
                    changes++;
                }

                continue;
            }

            var seen = forms.FirstOrDefault(entry => entry.Name.Contains("retry", StringComparison.OrdinalIgnoreCase))?.Name ?? forms.FirstOrDefault()?.Name;
            if (state == TabletOutboundFileStates.Stuck)
            {
                if (file.MarkStuck(seen))
                {
                    await FileEventAsync(file, TabletTransferEventKinds.Stuck, "hängt im Ordner «Dispo2XOR» (XOR hat sie nicht verarbeitet)", cancellationToken);
                    changes++;
                }
            }
            else
            {
                file.SeeName(seen);
            }

            files.Update(file);
        }

        if (pickedUpNumbers.Count > 0)
        {
            // Einmal je Durchgang und ohne Doppel: Holt XOR mehrere Listen mit denselben Nummern im selben
            // Durchgang ab (eine hängende und ihre Nachfolgerin, Abendlauf und Knopf «Mitarbeiter», Abholungen
            // nach einem Unterbruch des Ordners), legte ein Aufruf je Liste dieselbe noch unbekannte Nummer
            // zweimal an; der eindeutige Index (tenant_id, number) liesse dann jedes Speichern scheitern.
            await knownNumbers.MarkSentAsync(pickedUpNumbers.Order().ToList(), now, cancellationToken);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        return (changes, true);
    }

    /// <summary>5.2 Wiederanlauf: erzeugte Dateien schreiben; Rückgabe mit dem Grund, warum echte Dateien warten.</summary>
    private async Task<(int Changes, string? BlockRule)> WriteCreatedAsync(IReadOnlyDictionary<Guid, TabletTaskTransfer> byFile, CancellationToken cancellationToken)
    {
        var created = await files.ListByStateAsync([TabletOutboundFileStates.Created], cancellationToken);
        if (created.Count == 0)
        {
            return (0, null);
        }

        var real = created.Any(file => !file.IsDryRun);
        var block = real && !options.DryRun ? await CheckOutboundFolderAsync(cancellationToken) : null;
        var blocked = real && (options.DryRun || block is not null);
        var gateOpen = await IsOrderGateOpenAsync(cancellationToken);
        var changes = 0;
        foreach (var file in created.OrderBy(file => file.FileNumber))
        {
            if (!file.IsDryRun && (blocked || (file.FileKind == TabletFileKinds.Order && !gateOpen)))
            {
                continue;
            }

            bool written;
            if (IsStaged(file))
            {
                // Abbruch nach dem Bereitlegen: höchstens noch umbenennen, nie ein zweites Mal schreiben.
                if (!await ResumeStagedAsync(file, cancellationToken))
                {
                    continue;
                }

                written = true;
            }
            else
            {
                written = await WriteFileAsync(file, cancellationToken);
            }

            changes++;
            byFile.TryGetValue(file.Id, out var transfer);
            if (written)
            {
                if (file.FileKind != TabletFileKinds.Order)
                {
                    await FileEventAsync(file, TabletTransferEventKinds.Sent, "geschrieben", cancellationToken);
                }
            }
            else if (transfer is not null)
            {
                const string failed = "Die Datei konnte nicht in den Ordner geschrieben werden; die Etappe bleibt markiert.";
                transfer.ClearPending();
                transfer.RecordError(failed);
                transfers.Update(transfer);
                await AddEventAsync(file.RunId, transfer.TaskId, transfer.ExternalOrderId, TabletTransferEventKinds.Error, Subject(transfer.ExternalOrderId, failed), TabletOutboundRules.WriteFailed, cancellationToken);
            }
            else
            {
                await FileEventAsync(file, TabletTransferEventKinds.Error, "konnte nicht geschrieben werden", cancellationToken);
            }

            await unitOfWork.SaveChangesAsync(cancellationToken);
        }

        return (changes, block?.Rule);
    }

    /// <summary>5.2 Schritt 6 für geschriebene Dateien: Status 1 → 5, dann gilt die Etappe als gesendet.</summary>
    private async Task<int> ConfirmAsync(IReadOnlyList<(TabletTaskTransfer Transfer, TabletOutboundFile File)> written, CancellationToken cancellationToken)
    {
        var confirmed = 0;
        foreach (var chunk in written.Chunk(ChunkSize))
        {
            var result = await orderWriter.SetTransferStatusAsync(
                chunk.Select(entry => new TabletStatusChange(entry.Transfer.TaskId, [TabletTransferStatuses.Marked], TabletTransferStatuses.InPortal)).ToList(),
                cancellationToken);
            if (result.IsFailed)
            {
                // Die Datei liegt im Ordner; die Warteschlange holt den Status nach (5.2 Wiederanlauf).
                logger.LogWarning("Tablet: Status 5 für {Count} Etappe(n) nicht gesetzt ({Errors}).", chunk.Length, ErrorCodes(result.Errors));
                continue;
            }

            foreach (var (transfer, file) in chunk)
            {
                transfer.ConfirmSent(UtcNow, file.ContentHash);
                transfers.Update(transfer);
                await AddEventAsync(file.RunId, transfer.TaskId, transfer.ExternalOrderId, TabletTransferEventKinds.Sent, SentMessage(transfer.ExternalOrderId), null, cancellationToken);
                confirmed++;
            }
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        return confirmed;
    }

    /// <summary>
    /// Stand der Etappe; fehlt er, wird er angelegt. Gehört die Kennung schon dem Stand einer anderen
    /// Etappe (eine gelöschte Etappe, deren Nummer neu vergeben wurde), wird nichts angelegt und
    /// <c>Taken</c> gemeldet: Das Speichern verletzte sonst den eindeutigen Index (tenant, external_order_id).
    /// </summary>
    private async Task<(TabletTaskTransfer? Transfer, bool Taken)> GetTransferAsync(TabletTaskSource task, string orderId, CancellationToken cancellationToken)
    {
        var transfer = await transfers.FindByTaskAsync(task.TaskId, cancellationToken);
        if (transfer is not null)
        {
            return (transfer, false);
        }

        var holder = await transfers.FindByExternalOrderIdAsync(orderId, cancellationToken);
        if (holder is not null && holder.TaskId != task.TaskId)
        {
            return (null, true);
        }

        transfer = TabletTaskTransfer.Create(Guid.CreateVersion7(), task.TaskId, task.OrderNumber, task.TaskNumber);
        await transfers.AddAsync(transfer, cancellationToken);
        return (transfer, false);
    }

    private async Task<OutboundTaskOutcome> NotSentAsync(
        TabletRun run,
        Guid taskId,
        string orderId,
        TabletTaskTransfer? transfer,
        string rule,
        string message,
        CancellationToken cancellationToken)
    {
        if (transfer is not null)
        {
            transfer.RecordError(message);
            transfers.Update(transfer);
        }

        await AddEventAsync(run.Id, taskId, orderId, TabletTransferEventKinds.NotSent, Subject(orderId, message), rule, cancellationToken);

        // Gleich speichern: Scheitert eine spätere Etappe, verwirft sie nur ihre eigenen Änderungen.
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return new OutboundTaskOutcome(OutboundTaskResult.NotSent, taskId, orderId, Subject(orderId, message), rule);
    }

    private async Task<TabletOutboundFile> CreateFileAsync(TabletRun run, int fileKind, byte[] bytes, int elementCount, bool dryRun, CancellationToken cancellationToken)
    {
        var number = await files.NextFileNumberAsync(cancellationToken);
        var name = TabletFileNames.Build(fileKind, options.CompanyFileKey, number);
        var file = TabletOutboundFile.Create(Guid.CreateVersion7(), run.Id, fileKind, number, name, bytes, elementCount, dryRun);
        await files.AddAsync(file, cancellationToken);
        return file;
    }

    /// <summary>
    /// 5.2 Schritt 5: unteilbar schreiben, und nie ein zweites Mal. Liegt schon eine Namensform im Ordner
    /// (Wiederanlauf), gilt die Datei als geschrieben. Sonst geht der Inhalt zuerst unsichtbar als
    /// <c>&lt;Name&gt;.tmp</c> in den Ordner (XOR liest nur <c>*.xml</c> und <c>*.imp</c>); das wird
    /// gespeichert (<see cref="TabletOutboundFile.LastSeenName"/> = dieser Name), und erst danach wird die
    /// Datei in <c>&lt;Name&gt;.xml</c> umbenannt. Bricht der Dienst nach dem Umbenennen ab, weiss der
    /// Wiederanlauf so, dass die Datei hinausging, auch wenn XOR sie schon verarbeitet und gelöscht hat
    /// (<see cref="ResumeStagedAsync"/>). Die Zugangsdaten der Wurzel (XF-01) kommen nur in den Ordner.
    /// </summary>
    private async Task<bool> WriteFileAsync(TabletOutboundFile file, CancellationToken cancellationToken)
    {
        var target = Target(file);
        if (file.Content is not { } content)
        {
            file.MarkFailed("Der Inhalt der Datei ist nicht mehr gespeichert.");
            files.Update(file);
            return false;
        }

        var staged = StagedName(file.FileName);
        try
        {
            var entries = await folder.ListAsync(target, cancellationToken);
            if (OutboundFileState.FindForms(file.FileName, entries).Count > 0)
            {
                return Written(file);
            }

            if (entries.Any(entry => IsName(entry, staged)))
            {
                // Rest eines abgebrochenen Schreibens, das nie bereit gemeldet wurde.
                await folder.DeleteAsync(target, staged, cancellationToken);
            }

            await folder.WriteAtomicAsync(target, staged, OutboundRootCredentials.ForFolder(content, file.FileKind, options), cancellationToken);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException or NotSupportedException)
        {
            return Failed(file, exception);
        }

        file.SeeName(staged);
        files.Update(file);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        try
        {
            await folder.MoveAsync(target, staged, target, file.FileName, cancellationToken);
        }
        catch (IOException exception)
        {
            var visible = await IsInFolderAsync(target, file.FileName, cancellationToken);
            await TryDeleteAsync(target, staged, cancellationToken);
            if (!visible)
            {
                return Failed(file, exception);
            }
        }
        catch (Exception exception) when (exception is UnauthorizedAccessException or InvalidOperationException or ArgumentException or NotSupportedException)
        {
            await TryDeleteAsync(target, staged, cancellationToken);
            return Failed(file, exception);
        }

        return Written(file);
    }

    /// <summary>
    /// Wiederanlauf einer Datei, die schon bereitlag (Zustand 1 mit gespeicherter Marke): Liegt sie noch
    /// als <c>&lt;Name&gt;.tmp</c> da, wird sie umbenannt; liegt eine Namensform da oder keine Datei mehr
    /// (XOR hat sie schon verarbeitet), gilt sie als geschrieben. Geschrieben wird nie neu.
    /// </summary>
    /// <returns><c>false</c>, wenn der Ordner nicht erreichbar ist; die Datei bleibt dann im Zustand 1.</returns>
    private async Task<bool> ResumeStagedAsync(TabletOutboundFile file, CancellationToken cancellationToken)
    {
        var target = Target(file);
        var staged = StagedName(file.FileName);
        try
        {
            var entries = await folder.ListAsync(target, cancellationToken);
            if (OutboundFileState.FindForms(file.FileName, entries).Count == 0 && entries.Any(entry => IsName(entry, staged)))
            {
                await folder.MoveAsync(target, staged, target, file.FileName, cancellationToken);
            }
        }
        catch (Exception exception) when (IsFolderError(exception))
        {
            logger.LogWarning("Tablet: Wiederanlauf der Datei {FileName} ist gescheitert ({ErrorType}); später erneut.", file.FileName, exception.GetType().FullName);
            return false;
        }

        Written(file);
        return true;
    }

    private bool Written(TabletOutboundFile file)
    {
        file.MarkWritten(UtcNow);
        file.SeeName(null);
        files.Update(file);
        return true;
    }

    private bool Failed(TabletOutboundFile file, Exception exception)
    {
        logger.LogWarning("Tablet: Schreiben der Datei {FileName} ist gescheitert ({ErrorType}).", file.FileName, exception.GetType().FullName);
        file.MarkFailed($"Schreiben in den Ordner gescheitert ({exception.GetType().Name}).");
        files.Update(file);
        return false;
    }

    private async Task TryDeleteAsync(TabletFolderKind target, string fileName, CancellationToken cancellationToken)
    {
        try
        {
            await folder.DeleteAsync(target, fileName, cancellationToken);
        }
        catch (Exception exception) when (IsFolderError(exception) || exception is ArgumentException)
        {
            // Ein Rest «.tmp» stört XOR nicht; das nächste Schreiben dieses Namens räumt ihn weg.
        }
    }

    /// <summary>Speichert nach einem Fehler das Ereignis; scheitert auch das, wird verworfen.</summary>
    private async Task SaveAfterFailureAsync(CancellationToken cancellationToken)
    {
        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogWarning("Tablet: Das Ereignis zum Fehler konnte nicht gespeichert werden ({ErrorType}).", exception.GetType().FullName);
            changeReset.DiscardUnsaved();
        }
    }

    /// <summary><c>true</c>, wenn eine erzeugte oder geschriebene, noch nicht abgeholte Mitarbeiterliste die Nummer trägt.</summary>
    private async Task<bool> IsInOpenUserListAsync(int number, CancellationToken cancellationToken)
    {
        var open = await files.ListByStateAsync(_openStates, cancellationToken);
        return open.Any(file => !file.IsDryRun
            && file.FileKind == TabletFileKinds.Users
            && file.Content is { } content
            && OutboundXml.UserNumbers(OutboundXml.TryLoad(content)).Contains(number));
    }

    /// <summary>Im Probelauf nur lesend (ein Satz vorläufiger Werte je Scope), sonst speichernd.</summary>
    private IOutboundKeyResolver KeyResolver(bool dryRun) =>
        dryRun ? (_preview ??= new PreviewOutboundKeyResolver(externalKeys, keyLookup)) : new StoredOutboundKeyResolver(externalKeys);

    /// <summary>Name, unter dem der Inhalt unsichtbar bereitliegt, z. B. <c>Import_1_200001.tmp</c>.</summary>
    public static string StagedName(string fileName) => TabletFileNames.BaseName(fileName) + TabletFileNames.TemporaryExtension;

    private static bool IsStaged(TabletOutboundFile file) =>
        file.State == TabletOutboundFileStates.Created
        && string.Equals(file.LastSeenName, StagedName(file.FileName), StringComparison.OrdinalIgnoreCase);

    private static TabletFolderKind Target(TabletOutboundFile file) => file.IsDryRun ? TabletFolderKind.DryRun : TabletFolderKind.Outbound;

    private static bool IsName(TabletFolderEntry entry, string name) => string.Equals(entry.Name, name, StringComparison.OrdinalIgnoreCase);

    /// <summary>Fehler beim Zugriff auf einen Ordner: fehlt, nicht erreichbar, nicht eingestellt, Verbindung abgelehnt.</summary>
    private static bool IsFolderError(Exception exception) =>
        exception is IOException or UnauthorizedAccessException or InvalidOperationException or NotSupportedException;

    private async Task<bool> IsInFolderAsync(TabletFolderKind target, string fileName, CancellationToken cancellationToken)
    {
        try
        {
            var entries = await folder.ListAsync(target, cancellationToken);
            return OutboundFileState.FindForms(fileName, entries).Count > 0;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            return false;
        }
    }

    /// <summary>Ereignis zu einer Datei; bei Auftragsdateien mit der Etappe (Kennung aus dem gespeicherten Inhalt).</summary>
    private async Task FileEventAsync(TabletOutboundFile file, int kind, string verb, CancellationToken cancellationToken)
    {
        Guid? taskId = null;
        string? orderId = null;
        if (file.FileKind == TabletFileKinds.Order && file.Content is { } content)
        {
            orderId = OutboundXml.OrderIds(OutboundXml.TryLoad(content)).FirstOrDefault();
            if (orderId is not null)
            {
                taskId = (await transfers.FindByExternalOrderIdAsync(orderId, cancellationToken))?.TaskId;
            }
        }

        var subject = orderId is null ? $"{OutboundText.ListName(file.FileKind)} {file.FileName}" : $"{orderId} ({file.FileName})";
        await AddEventAsync(file.RunId, taskId, orderId, kind, $"{subject} {verb}.", null, cancellationToken);
    }

    private Task AddEventAsync(Guid runId, Guid? taskId, string? orderId, int kind, string text, string? rule, CancellationToken cancellationToken) =>
        events.AddAsync(TabletTransferEvent.Record(Guid.CreateVersion7(), runId, taskId, string.IsNullOrEmpty(orderId) ? null : orderId, UtcNow, kind, text, rule), cancellationToken);

    private static string SentMessage(string orderId) => $"{orderId} erfolgreich übermittelt!";

    private static string Subject(string? orderId, string message) => string.IsNullOrEmpty(orderId) ? message : $"{orderId}: {message}";

    private static string KeysMessage(string rule) => rule == TabletRules.KeysVehicleRange
        ? "Ein Fahrzeugschlüssel läge auf oder über 100000."
        : "Die Zähler der Schlüssel sind nicht eingerichtet (Einführung: Schlüssel initialisieren).";

    private static string ErrorCodes(IEnumerable<IError> errors) =>
        string.Join(", ", errors.Select(error => error is Helios.Shared.Application.Errors.Error helios ? helios.Code : error.GetType().Name));
}
