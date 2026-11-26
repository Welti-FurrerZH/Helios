using System.Globalization;
using FluentResults;
using Helios.Modules.Tablet.Application.Common;
using Helios.Modules.Tablet.Application.Common.Ports;
using Helios.Modules.Tablet.Domain;
using Helios.Modules.Tablet.Domain.Format;
using Helios.Modules.Tablet.Domain.Inbound;
using Helios.Modules.Tablet.Domain.Keys;
using Helios.Modules.Tablet.Domain.Outbound;
using Helios.Modules.Tablet.Domain.Returns;
using Helios.Modules.Tablet.Domain.Runs;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Abstractions;
using HeliosError = Helios.Shared.Application.Errors.Error;

namespace Helios.Modules.Tablet.Application.Inbound;

/// <summary>Rechte des Eingangs (auf dem Server geprüft).</summary>
internal static class TabletInboundAccess
{
    /// <summary>Angemeldet und eines der Rechte.</summary>
    public static Result Ensure(ICurrentUser currentUser, params string[] permissions)
    {
        ArgumentNullException.ThrowIfNull(currentUser);
        if (!currentUser.IsAuthenticated)
        {
            return Result.Fail(new UnauthorizedError());
        }

        return permissions.Any(currentUser.HasPermission)
            ? Result.Ok()
            : Result.Fail(ForbiddenError.MissingPermission(permissions[0]));
    }
}

/// <summary>Texte und Regelnamen aus Fehlern, ohne Inhalte der Dateien.</summary>
internal static class TabletInboundText
{
    /// <summary>Regelname des ersten Fehlers (Metadatum <c>rule</c>, sonst Code).</summary>
    public static string? RuleOf(IEnumerable<IError> errors)
    {
        var list = errors.ToList();
        foreach (var error in list)
        {
            if (error.Metadata.TryGetValue(BusinessRuleError.RuleMetadataKey, out var rule) && rule is string { Length: > 0 } name)
            {
                return name;
            }
        }

        return list.OfType<HeliosError>().Select(error => error.Code).FirstOrDefault(code => !string.IsNullOrWhiteSpace(code));
    }

    /// <summary>Die Meldungen, höchstens 400 Zeichen.</summary>
    public static string Describe(IEnumerable<IError> errors)
    {
        var text = string.Join(" ", errors.Select(error => error.Message?.Trim()).Where(message => !string.IsNullOrEmpty(message)));
        if (text.Length == 0)
        {
            text = "Unbekannter Fehler.";
        }

        return text.Length <= 400 ? text : text[..400];
    }

    /// <summary>Regelnamen einer Liste von Warnungen, durch Komma getrennt.</summary>
    public static IReadOnlyList<string> Split(string? warnings) =>
        string.IsNullOrWhiteSpace(warnings) ? [] : warnings.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    /// <summary>Codes der Fehler fürs Protokoll (Meldungen können Inhalte tragen).</summary>
    public static string Codes(IEnumerable<IError> errors) =>
        string.Join(", ", errors.Select(error => error is HeliosError helios ? helios.Code : error.GetType().Name));

    /// <summary>Bezeichnung einer Info-Art (XR-31).</summary>
    public static string InfoLabel(int infoType, bool hasAttachment) => infoType switch
    {
        1 => "Zusatzangabe (intern)",
        2 => "Zusatzangabe (Kundenbeleg)",
        3 => "Rapporttext",
        4 => "Bedingung",
        5 => hasAttachment ? "Anhang" : "Bemerkung",
        6 => "Notiz",
        10 => "Verlegung",
        _ => "Info",
    };

    /// <summary>Zahl in der Schreibweise des Berichts (Punkt, ohne Nullen am Ende).</summary>
    public static string Number(decimal? value) =>
        value is { } number ? number.ToString("0.###", CultureInfo.InvariantCulture) : "–";
}

/// <summary>Läufe des Eingangs: ein Lauf «Einlesen» je Tag für den Dienst, je Aufruf einer für Benutzer.</summary>
/// <remarks>
/// Der Dienst schreibt alle Ereignisse eines Tages in einen Lauf der Art 4 mit Auslöser «Zeitplan»
/// (eindeutig je Art und Tag, Entwurf 3.2): So entsteht nicht jede Minute ein Lauf, und die Lauf-Nr. im
/// Dialog «Transferstatus» bleibt über den Tag gleich. Der Lauf wird nach jedem Schritt mit Arbeit
/// beendet und am nächsten Schritt weitergeführt.
/// </remarks>
public sealed class TabletInboundRunLog(ITabletRunRepository runs, IDateTimeProvider clock)
{
    private TabletRun? _daily;

    /// <summary>Der Lauf «Einlesen» des heutigen Tags (Schweizer Zeit); legt ihn an, wenn er fehlt.</summary>
    public async Task<TabletRun> GetDailyAsync(CancellationToken cancellationToken)
    {
        if (_daily is not null)
        {
            return _daily;
        }

        var today = clock.Today;
        var run = await runs.FindScheduledAsync(TabletRunKinds.Inbound, today, cancellationToken);
        if (run is null)
        {
            var number = await runs.NextRunNumberAsync(cancellationToken);
            run = TabletRun.Start(Guid.CreateVersion7(), number, TabletRunKinds.Inbound, TabletRunTriggers.Schedule, today, clock.UtcNow.UtcDateTime, null);
            await runs.AddAsync(run, cancellationToken);
        }

        _daily = run;
        return run;
    }

    /// <summary>Beginnt einen Lauf eines Benutzers.</summary>
    public async Task<TabletRun> StartAsync(int kind, Guid? userId, CancellationToken cancellationToken)
    {
        var number = await runs.NextRunNumberAsync(cancellationToken);
        var run = TabletRun.Start(Guid.CreateVersion7(), number, kind, TabletRunTriggers.User, null, clock.UtcNow.UtcDateTime, userId);
        await runs.AddAsync(run, cancellationToken);
        return run;
    }

    /// <summary>Beendet den Lauf mit Bemerkung; einmal «mit Fehlern» bleibt «mit Fehlern».</summary>
    public void Finish(TabletRun run, string remarks, bool withErrors)
    {
        ArgumentNullException.ThrowIfNull(run);
        run.Finish(clock.UtcNow.UtcDateTime, remarks, withErrors || run.State == TabletRunStates.FinishedWithErrors);
        runs.Update(run);
    }

    /// <summary>Hält fest, dass der Lauf einen Fehler hatte.</summary>
    public void MarkErrors(TabletRun run)
    {
        ArgumentNullException.ThrowIfNull(run);
        if (run.State != TabletRunStates.FinishedWithErrors)
        {
            run.Finish(clock.UtcNow.UtcDateTime, run.Remarks, withErrors: true);
        }

        runs.Update(run);
    }
}

/// <summary>Ausgang des Verschiebens einer Datei.</summary>
public enum TabletMoveOutcome
{
    /// <summary>Verschoben.</summary>
    Moved,

    /// <summary>Die Datei lag nicht (mehr) im Ordner.</summary>
    Missing,

    /// <summary>Nicht verschoben (Zugriff, Netz); der nächste Schritt versucht es erneut.</summary>
    Failed,
}

/// <summary>
/// Rückdateien ins Archiv bzw. in den Fehlerordner verschieben (5.5). Die Zielnamen bilden sich aus dem
/// Namen im Ordner (nie aus dem Inhalt) und dem Hash: <c>XOR2Dispo/&lt;jjjj&gt;/&lt;mm&gt;/export_…_&lt;hash&gt;.xml</c>.
/// XOR schreibt jede Rückdatei einer Etappe unter demselben Namen; darum wird eine Datei einer
/// Rückdatei erst verschoben, wenn ihr Hash stimmt.
/// </summary>
public sealed class TabletInboundFiles(ITabletFolder folder, IDateTimeProvider clock)
{
    private const int MaxNameAttempts = 5;

    /// <summary><c>true</c> für <c>export_*.xml</c> (der Inhalt entscheidet, der Name dient der Vorauswahl).</summary>
    public static bool IsReturnFileName(string? name) =>
        !string.IsNullOrEmpty(name)
        && name.StartsWith(TabletFileNames.ReturnPrefix, StringComparison.OrdinalIgnoreCase)
        && name.EndsWith(TabletFileNames.Extension, StringComparison.OrdinalIgnoreCase)
        && name.Length > TabletFileNames.ReturnPrefix.Length + TabletFileNames.Extension.Length;

    /// <summary>Zielname im Archiv bzw. Fehlerordner nach Monat (Schweizer Zeit) des Zeitpunkts.</summary>
    public string TargetName(DateTime utc, string fileName, string contentHash)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(fileName);
        ArgumentNullException.ThrowIfNull(contentHash);
        var local = TimeZoneInfo.ConvertTimeFromUtc(TabletClock.Utc(utc), clock.SwissTimeZone);
        var name = Path.GetFileName(fileName.Replace('\\', '/'));
        var stem = Path.GetFileNameWithoutExtension(name);
        var extension = Path.GetExtension(name);
        if (string.IsNullOrEmpty(extension))
        {
            extension = TabletFileNames.Extension;
        }

        var tag = contentHash.Length >= 12 ? contentHash[..12] : contentHash;
        return string.Create(
            CultureInfo.InvariantCulture,
            $"{TabletInboundRules.ArchiveSubfolder}/{local:yyyy}/{local:MM}/{stem}_{tag}{extension}");
    }

    /// <summary>Verschiebt; liegt das Ziel schon vor, mit Zusatz «_2», «_3» … (nie überschreiben).</summary>
    public async Task<TabletMoveOutcome> MoveAsync(TabletFolderKind from, string fileName, TabletFolderKind to, string targetName, CancellationToken cancellationToken)
    {
        for (var attempt = 1; attempt <= MaxNameAttempts; attempt++)
        {
            var candidate = attempt == 1 ? targetName : WithSuffix(targetName, attempt);
            try
            {
                await folder.MoveAsync(from, fileName, to, candidate, cancellationToken);
                return TabletMoveOutcome.Moved;
            }
            catch (FileNotFoundException)
            {
                return TabletMoveOutcome.Missing;
            }
            catch (DirectoryNotFoundException)
            {
                return TabletMoveOutcome.Missing;
            }
            catch (IOException) when (attempt < MaxNameAttempts)
            {
                // Das Ziel liegt schon vor: nächster Name.
            }
            catch (IOException)
            {
                return TabletMoveOutcome.Failed;
            }
            catch (UnauthorizedAccessException)
            {
                return TabletMoveOutcome.Failed;
            }
        }

        return TabletMoveOutcome.Failed;
    }

    /// <summary>
    /// Die Datei einer Rückdatei ins Archiv: aus «XOR2Dispo», wenn dort die Datei mit diesem Hash liegt,
    /// sonst aus dem Fehlerordner (nach «Erneut verbuchen»).
    /// </summary>
    public async Task<TabletMoveOutcome> ArchiveAsync(TabletInboundMessage message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        var target = TargetName(message.ReceivedAt, message.FileName, message.ContentHash);
        if (await HasSameContentAsync(message, cancellationToken))
        {
            return await MoveAsync(TabletFolderKind.Inbound, message.FileName, TabletFolderKind.Archive, target, cancellationToken);
        }

        return await MoveAsync(TabletFolderKind.Error, target, TabletFolderKind.Archive, target, cancellationToken);
    }

    /// <summary>Die Datei einer Rückdatei in den Fehlerordner, wenn sie mit diesem Hash in «XOR2Dispo» liegt.</summary>
    public async Task<TabletMoveOutcome> MoveToErrorAsync(TabletInboundMessage message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);
        if (!await HasSameContentAsync(message, cancellationToken))
        {
            return TabletMoveOutcome.Missing;
        }

        return await MoveAsync(
            TabletFolderKind.Inbound,
            message.FileName,
            TabletFolderKind.Error,
            TargetName(message.ReceivedAt, message.FileName, message.ContentHash),
            cancellationToken);
    }

    private async Task<bool> HasSameContentAsync(TabletInboundMessage message, CancellationToken cancellationToken)
    {
        byte[]? bytes;
        try
        {
            bytes = await folder.TryReadStableAsync(TabletFolderKind.Inbound, message.FileName, cancellationToken);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException)
        {
            return false;
        }

        return bytes is not null && string.Equals(TabletOutboundFile.Sha256(bytes), message.ContentHash, StringComparison.Ordinal);
    }

    private static string WithSuffix(string targetName, int number)
    {
        var extension = Path.GetExtension(targetName);
        var stem = extension.Length == 0 ? targetName : targetName[..^extension.Length];
        return string.Create(CultureInfo.InvariantCulture, $"{stem}_{number}{extension}");
    }
}

/// <summary>Abbildung zwischen gespeicherter Rückdatei und den reinen Funktionen der Domäne.</summary>
internal static class TabletInboundMapping
{
    /// <summary>Die gespeicherte Rückdatei als <see cref="TabletReturn"/> ohne Dateiinhalte (die Anhänge liegen schon).</summary>
    public static TabletReturn ToReturn(TabletInboundMessage message) => new(
        unchecked((uint)message.CompanyId),
        message.ExternalOrderId,
        message.SignerName ?? string.Empty,
        null,
        message.Signer2Name,
        null,
        message.WorkStart,
        message.WorkEnd,
        message.RiskAnalysis,
        message.Positions
            .OrderBy(position => position.Sequence)
            .Select(position => new TabletReturnPosition(
                position.PositionType,
                position.PosId,
                position.ItemKey,
                position.ResourceKey,
                position.Quantity,
                position.BreakHours,
                position.TimeFrom,
                position.TimeTo,
                []))
            .ToList(),
        message.Infos
            .OrderBy(info => info.Sequence)
            .Select(info => new TabletReturnInfo(info.InfoType, info.Question, info.Answer, null))
            .ToList());

    /// <summary>
    /// Stand der Etappe für die Buchung: Gesperrte Ist-Zeilen (verrechnet, an den Lohn übertragen,
    /// A-093) gehen mit in die Buchung, statt vom Planer still übersprungen zu werden. Der Befehl
    /// <c>ApplyTabletReturn</c> des Auftrags lässt die Verbuchung scheitern, wenn die Datei an einer
    /// gesperrten Zeile etwas ändern will (Bauauftrag Welle 8: Fehler der Verbuchung, sichtbar, kein
    /// stilles Überschreiben); gleiche Werte sind kein Fehler.
    /// </summary>
    public static TabletTaskState ForBooking(TabletTaskState task) => task with
    {
        ReportRows = task.ReportRows.Select(row => row with { IsLocked = false }).ToList(),
    };

    /// <summary><c>true</c>, wenn alle Mengen in die Spalten passen (<c>numeric(12,3)</c>).</summary>
    public static bool QuantitiesFit(TabletReturn content) =>
        content.Positions.All(position =>
            Math.Abs(position.Quantity) <= TabletInboundRules.MaxQuantity
            && (position.BreakHours is not { } pause || Math.Abs(pause) <= TabletInboundRules.MaxQuantity));
}

/// <summary>
/// Löst die Schlüssel einer Rückdatei auf (XR-17, XR-23, XR-28): zuerst <c>tablet.external_keys</c>,
/// dann der alte Schlüssel im Modul der Sache; Personen über Personal- bzw. Agentur-Nr.
/// </summary>
public sealed class TabletReturnLookupResolver(IExternalKeys keys, ITabletResourceSource resources, ITabletItemSource items)
{
    /// <summary>Kurzname des fehlenden Ports oder <c>null</c>.</summary>
    public string? MissingPort =>
        !resources.IsAvailable ? UnavailableTabletResourceSource.PortName
        : !items.IsAvailable ? UnavailableTabletItemSource.PortName
        : null;

    /// <summary>Die aufgelösten Schlüssel.</summary>
    public async Task<Result<TabletReturnLookups>> ResolveAsync(TabletReturnKeys wanted, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(wanted);

        var assignments = await FindAsync(ExternalKeyKinds.Assignment, wanted.AssignmentKeys, cancellationToken);
        var vehicles = await FindAsync(ExternalKeyKinds.Vehicle, wanted.VehicleKeys, cancellationToken);
        var agencyVehicles = await FindAsync(ExternalKeyKinds.AgencyVehicle, wanted.AgencyVehicleKeys, cancellationToken);
        var itemsByKey = await FindAsync(ExternalKeyKinds.Item, wanted.ItemKeys, cancellationToken);
        var employees = new Dictionary<int, Guid>();
        var agencyEmployees = new Dictionary<int, Guid>();

        var vehicleLegacy = wanted.VehicleKeys.Where(key => !vehicles.ContainsKey(key)).ToList();
        var agencyVehicleLegacy = wanted.AgencyVehicleKeys.Where(key => !agencyVehicles.ContainsKey(key)).ToList();
        if (wanted.PersonNumbers.Count > 0 || vehicleLegacy.Count > 0 || agencyVehicleLegacy.Count > 0)
        {
            var found = await resources.FindAsync(
                new TabletResourceLookup(wanted.PersonNumbers, wanted.PersonNumbers, vehicleLegacy, agencyVehicleLegacy),
                cancellationToken);
            if (found.IsFailed)
            {
                return Result.Fail<TabletReturnLookups>(found.Errors);
            }

            foreach (var match in found.Value.Matches)
            {
                switch (match.ResourceKind)
                {
                    case TabletResourceKinds.Employee:
                        employees.TryAdd(match.Key, match.Id);
                        break;
                    case TabletResourceKinds.AgencyEmployee:
                        agencyEmployees.TryAdd(match.Key, match.Id);
                        break;
                    case TabletResourceKinds.Vehicle when vehicleLegacy.Contains(match.Key):
                        vehicles.TryAdd(match.Key, match.Id);
                        break;
                    case TabletResourceKinds.AgencyVehicle when agencyVehicleLegacy.Contains(match.Key):
                        agencyVehicles.TryAdd(match.Key, match.Id);
                        break;
                }
            }
        }

        var itemLegacy = wanted.ItemKeys.Where(key => !itemsByKey.ContainsKey(key)).ToList();
        var itemsByNumber = new Dictionary<string, Guid>(StringComparer.OrdinalIgnoreCase);
        if (itemLegacy.Count > 0 || wanted.ItemNumbers.Count > 0)
        {
            var found = await items.FindAsync(itemLegacy, wanted.ItemNumbers, cancellationToken);
            if (found.IsFailed)
            {
                return Result.Fail<TabletReturnLookups>(found.Errors);
            }

            foreach (var item in found.Value)
            {
                if (item.LegacyId is { } legacy && itemLegacy.Contains(legacy))
                {
                    itemsByKey.TryAdd(legacy, item.Id);
                }

                if (!string.IsNullOrWhiteSpace(item.Number))
                {
                    itemsByNumber.TryAdd(item.Number.Trim(), item.Id);
                }
            }
        }

        return Result.Ok(new TabletReturnLookups
        {
            AssignmentsByKey = assignments,
            EmployeesByNumber = employees,
            AgencyEmployeesByNumber = agencyEmployees,
            VehiclesByKey = vehicles,
            AgencyVehiclesByKey = agencyVehicles,
            ItemsByKey = itemsByKey,
            ItemsByNumber = itemsByNumber,
        });
    }

    private async Task<Dictionary<int, Guid>> FindAsync(int kind, IReadOnlyList<int> wanted, CancellationToken cancellationToken)
    {
        if (wanted.Count == 0)
        {
            return [];
        }

        var found = await keys.FindEntitiesAsync(kind, wanted, cancellationToken);
        return new Dictionary<int, Guid>(found);
    }
}
