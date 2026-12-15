using FluentResults;
using FluentValidation;
using Helios.Modules.Warehouse.Application.Common;
using Helios.Modules.Warehouse.Application.Wms.Clients;
using Helios.Modules.Warehouse.Application.Wms.Common;
using Helios.Modules.Warehouse.Application.Wms.Locations;
using Helios.Modules.Warehouse.Domain.Locations;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Modules.Warehouse.Domain.Wms.Rules;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Warehouse.Application.Wms.History;

// Bestandshistorie und Paletten (Entwurf «WMS-Kern» 3.11, WR-80 bis WR-83, 8.5).

/// <summary>Rechte und Regelnamen der Historie.</summary>
public static class WmsHistoryRules
{
    /// <summary>
    /// Systemrecht des Hintergrunddiensts (nur der Dienst trägt es; wie <c>warehouse.rentaccounts.jobs.run</c>):
    /// Nachtlauf ohne Administrator.
    /// </summary>
    public const string JobsRun = "warehouse.wms.jobs.run";

    /// <summary>Die Rechte des Hintergrunddiensts.</summary>
    public static readonly IReadOnlyList<string> JobPermissions = [JobsRun];

    /// <summary>Der Lauf zählt den heutigen Stand: nur für heute oder gestern (Nachholen nach Mitternacht).</summary>
    public const string DateNotAllowed = "wms.history.date_not_allowed";

    /// <summary>Höchstens so viele Tage zeigt die Liste der Läufe.</summary>
    public const int MaxListDays = 1_100;

    /// <summary>Höchstens so viele Lagerkunden verarbeitet ein Lauf.</summary>
    public const int MaxClients = 10_000;
}

/// <summary>Ein Kundenartikel des Laufs (Anzeige der Detailzeilen).</summary>
public sealed record WmsHistoryItem(Guid ItemId, string Number, string Name);

/// <summary>Der heutige Stand eines Lagerkunden für die Zählung nach WR-80.</summary>
/// <param name="Facts">
/// Je Seriennummer im Zustand 1 eine Tatsache, je Bestand eines Mengenartikels in einem Fach eine Tatsache (jüngste
/// Einlagerung zuerst).
/// </param>
/// <param name="Items">Die Kundenartikel.</param>
public sealed record WmsHistorySnapshot(IReadOnlyList<SerialPalletFact> Facts, IReadOnlyDictionary<Guid, WmsHistoryItem> Items);

/// <summary>Quelle des Nachtlaufs (Infrastruktur; zählt in der Datenbank, liest ohne Verfolgung).</summary>
public interface IWmsStockHistorySource
{
    /// <summary>Die nicht gelöschten Lagerkunden (höchstens <see cref="WmsHistoryRules.MaxClients"/> + 1).</summary>
    Task<IReadOnlyList<Guid>> ListClientIdsAsync(CancellationToken cancellationToken);

    /// <summary>Der heutige Stand des Lagerkunden.</summary>
    Task<WmsHistorySnapshot> LoadAsync(Guid clientId, CancellationToken cancellationToken);
}

// ---------------------------------------------------------------------------
// Nachtlauf
// ---------------------------------------------------------------------------

/// <summary>
/// Nachtlauf «Paletten (Seriennummern)» (WR-80, WR-82): je nicht gelöschtem Lagerkunden ein Lauf mit Detailzeilen;
/// ein zweiter Lauf desselben Tages ersetzt den ersten. Ergebnis = Zahl der Läufe.
/// </summary>
/// <param name="Date">Stichtag: heute oder gestern (Ortszeit Zürich).</param>
public sealed record RunWmsStockHistory(DateOnly Date) : ICommand<int>;

/// <summary>Prüft die Form.</summary>
public sealed class RunWmsStockHistoryValidator : AbstractValidator<RunWmsStockHistory>
{
    /// <summary>Regeln.</summary>
    public RunWmsStockHistoryValidator() => RuleFor(command => command.Date).NotEqual(default(DateOnly));
}

/// <summary>Schreibt die Läufe (verfolgt, eine Speicherung).</summary>
public sealed class RunWmsStockHistoryHandler(
    IWmsStockHistorySource source,
    IWmsHistoryRepository runs,
    IWmsLocationCodes codes,
    ICurrentUser currentUser,
    IDateTimeProvider clock)
    : ICommandHandler<RunWmsStockHistory, int>
{
    /// <inheritdoc />
    public async Task<Result<int>> Handle(RunWmsStockHistory command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (!WarehousePermissions.IsAdministrator(currentUser) && !currentUser.HasPermission(WmsHistoryRules.JobsRun))
        {
            return Result.Fail(ForbiddenError.MissingPermission(WmsPermissions.Administrator));
        }

        var today = DateOnly.FromDateTime(clock.NowInSwitzerland.DateTime);
        if (command.Date != today && command.Date != today.AddDays(-1))
        {
            return Result.Fail(WmsErrors.Rule(
                WmsHistoryRules.DateNotAllowed,
                "Der Lauf zählt den heutigen Stand; er ist nur für heute oder gestern möglich."));
        }

        var clientIds = await source.ListClientIdsAsync(cancellationToken).ConfigureAwait(false);
        if (clientIds.Count > WmsHistoryRules.MaxClients)
        {
            return Result.Fail(WarehouseErrors.ListTooManyRows(WmsHistoryRules.MaxClients));
        }

        try
        {
            foreach (var clientId in clientIds)
            {
                var snapshot = await source.LoadAsync(clientId, cancellationToken).ConfigureAwait(false);
                var (totals, lines) = await WmsHistorySupport.CountAsync(snapshot, codes, cancellationToken).ConfigureAwait(false);
                var client = WmsClientId.From(clientId);
                var existing = await runs.FindRunAsync(client, command.Date, cancellationToken).ConfigureAwait(false);
                if (existing is null)
                {
                    runs.Add(WmsStockHistoryRun.Create(
                        WmsStockHistoryRunId.New(),
                        client,
                        command.Date,
                        totals.Pallets,
                        totals.Quantity,
                        totals.LocationCount,
                        lines));
                }
                else
                {
                    existing.Replace(totals.Pallets, totals.Quantity, totals.LocationCount, lines);
                }
            }
        }
        catch (DomainException exception) when (exception is not ConcurrencyConflictException)
        {
            return Result.Fail(WmsErrors.FromException(exception));
        }

        return Result.Ok(clientIds.Count);
    }
}

/// <summary>Zählung und Detailzeilen eines Stands.</summary>
public static class WmsHistorySupport
{
    /// <summary>Zählt nach WR-80 und baut die Detailzeilen mit Artikelnummer, Bezeichnung und Platzcode.</summary>
    public static async Task<(PalletTotals Totals, IReadOnlyList<WmsStockHistoryLineData> Lines)> CountAsync(
        WmsHistorySnapshot snapshot,
        IWmsLocationCodes codes,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(codes);
        var groups = PalletCount.Groups(snapshot.Facts);
        var totals = PalletCount.OfSerials(snapshot.Facts);
        var locationIds = groups.Where(group => group.LocationId is not null).Select(group => group.LocationId!.Value).Distinct().ToList();
        var locations = new Dictionary<Guid, WmsLocationCodeInfo>();
        foreach (var chunk in locationIds.Chunk(WmsLocationLimits.ChunkSize))
        {
            foreach (var (id, info) in await codes.GetAsync(chunk, cancellationToken).ConfigureAwait(false))
            {
                locations[id] = info;
            }
        }

        IReadOnlyList<WmsStockHistoryLineData> lines = groups
            .Select(group =>
            {
                var item = snapshot.Items.GetValueOrDefault(group.ItemId);
                var code = group.LocationId is { } location && locations.TryGetValue(location, out var info) ? info.Display : string.Empty;
                return new WmsStockHistoryLineData(
                    group.ItemId,
                    group.LocationId is { } bin ? StorageLocationId.From(bin) : null,
                    code,
                    item?.Number ?? string.Empty,
                    item?.Name ?? string.Empty,
                    group.Quantity);
            })
            .OrderBy(line => line.ItemNumber, StringComparer.OrdinalIgnoreCase)
            .ThenBy(line => line.LocationCode, StringComparer.OrdinalIgnoreCase)
            .ToList();
        return (totals, lines);
    }
}

// ---------------------------------------------------------------------------
// Abfragen
// ---------------------------------------------------------------------------

/// <summary>Läufe eines Lagerkunden im Zeitraum (Liste L04), nach Datum.</summary>
public sealed record ListWmsStockHistory(Guid ClientId, DateOnly From, DateOnly To) : IQuery<IReadOnlyList<WmsHistoryRunDto>>;

/// <summary>Prüft die Form: Zeitraum höchstens <see cref="WmsHistoryRules.MaxListDays"/> Tage.</summary>
public sealed class ListWmsStockHistoryValidator : AbstractValidator<ListWmsStockHistory>
{
    /// <summary>Regeln.</summary>
    public ListWmsStockHistoryValidator()
    {
        RuleFor(query => query.ClientId).NotEmpty();
        RuleFor(query => query.To).GreaterThanOrEqualTo(query => query.From);
        RuleFor(query => query)
            .Must(query => query.To.DayNumber - query.From.DayNumber <= WmsHistoryRules.MaxListDays)
            .WithMessage($"Der Zeitraum umfasst höchstens {WmsHistoryRules.MaxListDays} Tage.");
    }
}

/// <summary>Liest die Summen der Läufe (ohne Detailzeilen).</summary>
public sealed class ListWmsStockHistoryHandler(IWmsStockHistoryReader reader, IWmsClientDirectory clients, ICurrentUser currentUser)
    : IQueryHandler<ListWmsStockHistory, IReadOnlyList<WmsHistoryRunDto>>
{
    /// <inheritdoc />
    public async Task<Result<IReadOnlyList<WmsHistoryRunDto>>> Handle(ListWmsStockHistory request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var visible = await WmsHistoryAccess.EnsureClientAsync(clients, currentUser, request.ClientId, cancellationToken).ConfigureAwait(false);
        if (visible.IsFailed)
        {
            return visible;
        }

        var totals = await reader.ListTotalsAsync(request.ClientId, request.From, request.To, cancellationToken).ConfigureAwait(false);
        IReadOnlyList<WmsHistoryRunDto> rows = totals
            .OrderBy(total => total.RunDate)
            .Select(total => new WmsHistoryRunDto(total.RunDate, total.Pallets, total.TotalQuantity, total.LocationCount))
            .ToList();
        return Result.Ok(rows);
    }
}

/// <summary>
/// «Paletten (Seriennummern)» auf den heutigen Stand (WR-80) und, mit Datum, «Paletten (Lagerjournal)» zum Datum
/// (WR-81; Listen L03 und L05).
/// </summary>
public sealed record GetWmsPalletCounts(Guid ClientId, DateOnly? JournalDate) : IQuery<WmsPalletCountsDto>;

/// <summary>Prüft die Form.</summary>
public sealed class GetWmsPalletCountsValidator : AbstractValidator<GetWmsPalletCounts>
{
    /// <summary>Regeln.</summary>
    public GetWmsPalletCountsValidator() => RuleFor(query => query.ClientId).NotEmpty();
}

/// <summary>Zählt über <see cref="IWmsStockHistoryReader"/>.</summary>
public sealed class GetWmsPalletCountsHandler(IWmsStockHistoryReader reader, IWmsClientDirectory clients, ICurrentUser currentUser)
    : IQueryHandler<GetWmsPalletCounts, WmsPalletCountsDto>
{
    /// <inheritdoc />
    public async Task<Result<WmsPalletCountsDto>> Handle(GetWmsPalletCounts request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var visible = await WmsHistoryAccess.EnsureClientAsync(clients, currentUser, request.ClientId, cancellationToken).ConfigureAwait(false);
        if (visible.IsFailed)
        {
            return visible;
        }

        var now = await reader.CountSerialPalletsNowAsync(request.ClientId, cancellationToken).ConfigureAwait(false);
        int? journal = request.JournalDate is { } date
            ? await reader.CountJournalPalletsAsync(request.ClientId, date, cancellationToken).ConfigureAwait(false)
            : null;
        return Result.Ok(new WmsPalletCountsDto(now.Pallets, now.Quantity, journal));
    }
}

/// <summary>Recht und Sichtbereich der Abfragen.</summary>
internal static class WmsHistoryAccess
{
    /// <summary>Recht «Kundenartikel ansehen» und ein sichtbarer Lagerkunde (WR-03).</summary>
    public static async Task<Result> EnsureClientAsync(
        IWmsClientDirectory clients,
        ICurrentUser currentUser,
        Guid clientId,
        CancellationToken cancellationToken)
    {
        var permission = WarehousePermissions.EnsurePermission(currentUser, WmsPermissions.ItemsView);
        if (permission.IsFailed)
        {
            return permission;
        }

        var visible = await clients.GetVisibleClientIdsAsync(cancellationToken).ConfigureAwait(false);
        if (visible is not null && !visible.Contains(clientId))
        {
            return Result.Fail(WmsErrors.ClientNotFound(clientId));
        }

        var client = await clients.GetAsync(clientId, cancellationToken).ConfigureAwait(false);
        return client is null ? Result.Fail(WmsErrors.ClientNotFound(clientId)) : Result.Ok();
    }
}
