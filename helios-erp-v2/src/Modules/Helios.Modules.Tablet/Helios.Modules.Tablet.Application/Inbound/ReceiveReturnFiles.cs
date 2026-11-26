using System.Globalization;
using FluentResults;
using Helios.Modules.Tablet.Application.Common;
using Helios.Modules.Tablet.Domain;
using Helios.Modules.Tablet.Domain.Format;
using Helios.Modules.Tablet.Domain.Inbound;
using Helios.Modules.Tablet.Domain.Outbound;
using Helios.Modules.Tablet.Domain.Runs;
using Helios.Modules.Tablet.Domain.Transfers;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Tablet.Application.Inbound;

/// <summary>
/// 5.5 Schritte 1 bis 4: Rückdateien <c>export_*.xml</c> aus «XOR2Dispo» lesen (nur ruhende, ausschliesslich
/// geöffnete), Hash bilden, sicher lesen (<see cref="ExportXmlReader"/>: ohne DTD, ohne externe Entitäten,
/// mit Grössengrenze), XR-32 prüfen und je Datei in einer Transaktion aufnehmen: Rückdatei (Zustand 1),
/// Positionen, Infos und Anhänge (Unterschriften und gelieferte Dokumente; Reg. C-073: nur abgelegt,
/// Paket X6 legt sie unter «Dokumente» ab).
/// </summary>
/// <remarks>
/// <para>Bekannter Hash: verbucht, ersetzt oder Duplikat – Ereignis 9 und Datei ins Archiv (XR-21); noch
/// offen – die Datei bleibt, bis die Verbuchung sie verschiebt (XOR schreibt keine neue, solange sie
/// liegt). Unlesbar oder fremde Firma: Fehlerordner und Ereignis 7, ohne Rückdatei in der Datenbank
/// (keine fremden Inhalte). Ein Fehler an einer Datei hält die übrigen nicht auf (XF-08).</para>
/// <para>Probelauf (<c>DryRun</c>): «XOR2Dispo» wird nicht berührt (7.2); das Lesen prüft der Vergleich V4
/// aus dem Vergleichsordner.</para>
/// </remarks>
public sealed class ReceiveReturnFilesHandler(
    TabletOptions options,
    ITabletFolder folder,
    ITabletInboundRepository inbound,
    ITabletAttachmentRepository attachments,
    ITabletEventRepository events,
    TabletInboundFiles files,
    TabletInboundRunLog runs,
    ITabletUnitOfWork unitOfWork,
    IDateTimeProvider clock,
    ICurrentUser currentUser)
    : ICommandHandler<ReceiveReturnFiles, int>
{
    public async Task<Result<int>> Handle(ReceiveReturnFiles command, CancellationToken cancellationToken)
    {
        var access = TabletInboundAccess.Ensure(currentUser, TabletPermissions.Run, TabletPermissions.Send);
        if (access.IsFailed)
        {
            return access;
        }

        if (!options.IsInboundActive)
        {
            return Result.Fail<int>(TabletErrors.Rule(TabletRules.TransferDisabled, "Das Einlesen der Rückdateien ist ausgeschaltet."));
        }

        if (options.DryRun)
        {
            return Result.Ok(0);
        }

        IReadOnlyList<TabletFolderEntry> listed;
        try
        {
            listed = await folder.ListAsync(TabletFolderKind.Inbound, cancellationToken);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // Ablage nicht erreichbar: nichts geschehen, der nächste Schritt versucht es erneut.
            return Result.Fail<int>(TabletErrors.Rule(TabletInboundRules.FolderUnavailable, $"Der Ordner der Rückdateien ist nicht erreichbar ({exception.GetType().Name})."));
        }

        var entries = listed
            .Where(entry => TabletInboundFiles.IsReturnFileName(entry.Name))
            .OrderBy(entry => entry.Name, StringComparer.OrdinalIgnoreCase)
            .Take(TabletInboundRules.MaxFilesPerStep)
            .ToList();
        if (entries.Count == 0)
        {
            return Result.Ok(0);
        }

        var step = new StepCounts();
        TabletRun? run = null;
        foreach (var entry in entries)
        {
            try
            {
                run = await ProcessAsync(entry, run, step, cancellationToken);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // Zugriff auf diese Datei gescheitert: Sie bleibt liegen, der nächste Schritt versucht es erneut.
                step.Skipped++;
            }
        }

        if (run is not null && step.HasWork)
        {
            var local = TimeZoneInfo.ConvertTimeFromUtc(clock.UtcNow.UtcDateTime, clock.SwissTimeZone);
            runs.Finish(
                run,
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"Einlesen {local:dd.MM.yyyy}, Schritt {local:HH:mm}: {step.Received} neu, {step.Duplicates} Duplikate, {step.Unreadable} unlesbar, {step.Foreign} fremde Firma."),
                withErrors: step.Unreadable + step.Foreign > 0);
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }

        return Result.Ok(step.Received);
    }

    private async Task<TabletRun?> ProcessAsync(TabletFolderEntry entry, TabletRun? run, StepCounts step, CancellationToken cancellationToken)
    {
        var now = clock.UtcNow.UtcDateTime;

        // Ohne Hash (die Datei wird nicht gelesen) unterscheidet der Zeitpunkt den Namen im Fehlerordner.
        var oversizeTarget = files.TargetName(now, entry.Name, now.Ticks.ToString("x16", CultureInfo.InvariantCulture));
        if (entry.SizeBytes > ExportXmlReader.MaxFileBytes)
        {
            run ??= await runs.GetDailyAsync(cancellationToken);
            await RejectAsync(entry.Name, oversizeTarget, run, TabletRules.ReturnUnreadable, "Die Rückdatei ist zu gross.", cancellationToken);
            step.Unreadable++;
            return run;
        }

        byte[]? bytes;
        try
        {
            bytes = await folder.TryReadStableAsync(TabletFolderKind.Inbound, entry.Name, cancellationToken);
        }
        catch (InvalidDataException)
        {
            run ??= await runs.GetDailyAsync(cancellationToken);
            await RejectAsync(entry.Name, oversizeTarget, run, TabletRules.ReturnUnreadable, "Die Rückdatei ist zu gross.", cancellationToken);
            step.Unreadable++;
            return run;
        }

        if (bytes is null)
        {
            // XOR schreibt noch, oder die Datei ist jünger als 5 Sekunden.
            return run;
        }

        var hash = TabletOutboundFile.Sha256(bytes);
        var known = await inbound.FindByHashAsync(hash, cancellationToken);
        if (known is not null)
        {
            return await KnownAsync(entry.Name, hash, known, run, step, cancellationToken);
        }

        run ??= await runs.GetDailyAsync(cancellationToken);
        var target = files.TargetName(now, entry.Name, hash);
        var read = ExportXmlReader.Read(bytes);
        if (read.IsFailed)
        {
            await RejectAsync(entry.Name, target, run, TabletRules.ReturnUnreadable, read.Error, cancellationToken);
            step.Unreadable++;
            return run;
        }

        var content = read.Value;
        if (content.CompanyId != options.PortalCompanyId)
        {
            // XR-32: nichts wird verbucht und nichts gespeichert (fremde Inhalte).
            await RejectAsync(entry.Name, target, run, TabletRules.ReturnForeignCompany, "Die Rückdatei gehört nicht zur eigenen Firma (comp_id).", cancellationToken);
            step.Foreign++;
            return run;
        }

        if (!TabletInboundMapping.QuantitiesFit(content))
        {
            await RejectAsync(entry.Name, target, run, TabletRules.ReturnUnreadable, "Eine Menge der Rückdatei liegt ausserhalb des zulässigen Bereichs.", cancellationToken);
            step.Unreadable++;
            return run;
        }

        // 5.5 Schritt 4: eine Transaktion je Datei.
        var message = TabletInboundMessage.Receive(Guid.CreateVersion7(), run.Id, entry.Name, hash, content, now);
        foreach (var attachment in CollectAttachments(content))
        {
            var entity = TabletAttachment.Create(Guid.CreateVersion7(), message.Id, null, attachment.Kind, attachment.FileName, attachment.MediaType, attachment.Content);
            foreach (var sequence in attachment.InfoSequences)
            {
                message.LinkAttachment(sequence, entity.Id);
            }

            await attachments.AddAsync(entity, cancellationToken);
        }

        await inbound.AddAsync(message, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        step.Received++;
        return run;
    }

    private async Task<TabletRun?> KnownAsync(string fileName, string hash, TabletInboundMessageSummary known, TabletRun? run, StepCounts step, CancellationToken cancellationToken)
    {
        if (known.State is TabletInboundStates.Read or TabletInboundStates.Failed)
        {
            if (known.State == TabletInboundStates.Failed && known.Attempts >= options.MaxInboundAttempts)
            {
                // Das Verschieben nach dem letzten Versuch ist gescheitert: jetzt nachholen.
                await files.MoveAsync(TabletFolderKind.Inbound, fileName, TabletFolderKind.Error, files.TargetName(known.ReceivedAt, fileName, hash), cancellationToken);
            }

            // Sonst wartet die Datei auf ihre Verbuchung.
            return run;
        }

        run ??= await runs.GetDailyAsync(cancellationToken);
        var moved = await files.MoveAsync(
            TabletFolderKind.Inbound,
            fileName,
            TabletFolderKind.Archive,
            files.TargetName(clock.UtcNow.UtcDateTime, fileName, hash),
            cancellationToken);
        if (moved == TabletMoveOutcome.Moved)
        {
            await events.AddAsync(
                TabletTransferEvent.Record(
                    Guid.CreateVersion7(),
                    run.Id,
                    known.TaskId,
                    known.ExternalOrderId,
                    clock.UtcNow.UtcDateTime,
                    TabletTransferEventKinds.Duplicate,
                    $"{fileName}: dieselbe Rückdatei ist bereits eingelesen; ins Archiv verschoben."),
                cancellationToken);
            await unitOfWork.SaveChangesAsync(cancellationToken);
            step.Duplicates++;
        }

        return run;
    }

    /// <summary>Unlesbar oder fremd: Fehlerordner und Ereignis 7, ohne Inhalte.</summary>
    private async Task RejectAsync(string fileName, string target, TabletRun run, string rule, string reason, CancellationToken cancellationToken)
    {
        var outcome = await files.MoveAsync(TabletFolderKind.Inbound, fileName, TabletFolderKind.Error, target, cancellationToken);
        if (outcome == TabletMoveOutcome.Missing)
        {
            return;
        }

        var orderId = TabletFileNames.TryParseReturnFileName(fileName, out var parsed) ? parsed : null;
        var text = outcome == TabletMoveOutcome.Moved
            ? $"{fileName}: {reason} In den Fehlerordner verschoben."
            : $"{fileName}: {reason} Das Verschieben in den Fehlerordner ist gescheitert.";
        await events.AddAsync(
            TabletTransferEvent.Record(Guid.CreateVersion7(), run.Id, null, orderId, clock.UtcNow.UtcDateTime, TabletTransferEventKinds.Error, text, rule),
            cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
    }

    /// <summary>
    /// Anhänge der Datei (XR-29, XR-30): Unterschriften (Art 1, 2) und Dateien aus <c>INFO</c> 5 (Art 3);
    /// gleiche Bytes derselben Art nur einmal. Der Name kommt aus <c>DESCRIPTION1</c>, wenn er eine Endung
    /// hat (ohne Pfadteile), sonst vorläufig «&lt;ORDER_ID&gt;-Anhang» mit der Endung nach dem Inhalt (XF-18):
    /// Kunde und Datum der Etappe kennt erst die Verbuchung, die den Namen nach XR-30 nachträgt
    /// (<see cref="TabletReturnBooker"/>).
    /// </summary>
    internal static IReadOnlyList<ReceivedAttachment> CollectAttachments(TabletReturn content)
    {
        var list = new List<ReceivedAttachment>();

        void Add(int kind, byte[] bytes, string? givenName, string fallback, int? infoSequence)
        {
            var hash = TabletOutboundFile.Sha256(bytes);
            var existing = list.Find(candidate => candidate.Kind == kind && candidate.Sha256 == hash);
            if (existing is null)
            {
                var (extension, mediaType) = AttachmentSniffer.Detect(bytes);
                existing = new ReceivedAttachment(kind, TabletFileNames.SafeAttachmentName(givenName, fallback, extension), mediaType, bytes, hash, []);
                list.Add(existing);
            }

            if (infoSequence is { } sequence)
            {
                existing.InfoSequences.Add(sequence);
            }
        }

        if (content.Signature is { Length: > 0 } signature)
        {
            Add(TabletAttachmentKinds.Signature, signature, null, content.OrderId + "-Unterschrift", null);
        }

        if (content.Signature2 is { Length: > 0 } signature2)
        {
            Add(TabletAttachmentKinds.Signature2, signature2, null, content.OrderId + "-Unterschrift2", null);
        }

        for (var index = 0; index < content.Infos.Count; index++)
        {
            var info = content.Infos[index];
            if (info.File is { Length: > 0 } file)
            {
                Add(TabletAttachmentKinds.Document, file, Path.HasExtension(info.Description1) ? info.Description1 : null, ProvisionalDocumentBase(content.OrderId), index + 1);
            }
        }

        return list;
    }

    /// <summary>Vorläufiger Name eines Dokuments ohne Endung, bis die Verbuchung die Etappe kennt (XR-30).</summary>
    internal static string ProvisionalDocumentBase(string orderId) => orderId + "-Anhang";

    /// <summary>Ein Anhang, wie er aufgenommen wird.</summary>
    internal sealed record ReceivedAttachment(int Kind, string FileName, string MediaType, byte[] Content, string Sha256, List<int> InfoSequences);

    private sealed class StepCounts
    {
        public int Received { get; set; }

        public int Duplicates { get; set; }

        public int Unreadable { get; set; }

        public int Foreign { get; set; }

        public int Skipped { get; set; }

        public bool HasWork => Received + Duplicates + Unreadable + Foreign > 0;
    }
}
