using FluentResults;
using FluentValidation;
using Helios.Modules.Warehouse.Application.Common;
using Helios.Modules.Warehouse.Application.Common.Ports;
using Helios.Modules.Warehouse.Application.Wms.Clients;
using Helios.Modules.Warehouse.Application.Wms.Common;
using Helios.Modules.Warehouse.Domain.Locations;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Application.Models;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Warehouse.Application.Wms.Serials;

// Abfragen zu Seriennummern, Etiketten und Infoblatt (Entwurf «WMS-Kern» 8.5; Teil 2 WR-M60 bis WR-M63).
// Recht «Kundenartikel ansehen» (4.9); Lagerkunden ausserhalb des Sichtbereichs (WR-03) bleiben verborgen.

/// <summary>Suchkriterien der Seriennummern; mindestens eines von Lagerkunde, Artikel, Nummer oder Fach.</summary>
/// <param name="ClientId">Lagerkunde.</param>
/// <param name="ItemId">Kundenartikel.</param>
/// <param name="Number">Anfang der Nummer (ohne Gross/Klein nicht unterschieden: wie erfasst).</param>
/// <param name="State">Zustand.</param>
/// <param name="LocationId">Fach.</param>
/// <param name="IsPrinted">Etikett gedruckt.</param>
public sealed record SerialSearch(
    Guid? ClientId,
    Guid? ItemId,
    string? Number,
    SerialState? State,
    Guid? LocationId,
    bool? IsPrinted);

/// <summary>Eine Seriennummer mit ihrem Journal (neueste zuerst).</summary>
/// <param name="Serial">Die Seriennummer.</param>
/// <param name="Journal">Journalzeilen, höchstens <see cref="WmsSerialLimits.MaxJournalRows"/>.</param>
/// <param name="JournalTruncated">Es gibt ältere Zeilen.</param>
public sealed record WmsSerialDetailDto(WmsSerialRowDto Serial, IReadOnlyList<WmsSerialJournalDto> Journal, bool JournalTruncated);

/// <summary>Eine Journalzeile (3.6, WR-26).</summary>
public sealed record WmsSerialJournalDto(
    Guid Id,
    DateTimeOffset At,
    SerialMove Move,
    SerialState State,
    string StateText,
    decimal Quantity,
    Guid? LocationId,
    string LocationCode,
    Guid? OrderLineId,
    Guid? OrderPositionId,
    Guid? RentAccountLineId,
    Guid? BookingId,
    string AssetNumber,
    string Remarks,
    string ByName);

/// <summary>Daten eines Artikelnummer-Etiketts (Teil 2 WR-M61; OD <c>WmsItemLabel</c>).</summary>
public sealed record WmsItemLabelDto(Guid ItemId, string ItemNumber, string ItemName, string Color, string Material);

/// <summary>Daten eines Infoblatts (Teil 2 WR-M63; OD <c>WmsInfoSheet</c>); das Bild liest der Druck über den Katalog.</summary>
public sealed record WmsItemInfoSheetDto(
    Guid ItemId,
    Guid ClientId,
    string ItemNumber,
    string ClientName,
    string ItemName,
    decimal? LengthCm,
    decimal? WidthCm,
    decimal? HeightCm,
    string Color,
    string Material,
    bool HasPicture);

/// <summary>Leser der Abfragen von WL (Infrastruktur; ohne Verfolgung, begrenzt, über Indizes).</summary>
public interface IWmsSerialQueries
{
    /// <summary>Eine Seite der Suche (nur Herkunft WMS), nach Nummer.</summary>
    /// <param name="criteria">Kriterien.</param>
    /// <param name="clientIds">Sichtbare Lagerkunden; <c>null</c> = alle.</param>
    /// <param name="page">Seite ab 1.</param>
    /// <param name="pageSize">Zeilen je Seite.</param>
    /// <param name="cancellationToken">Abbruchsignal.</param>
    Task<PagedResult<WmsSerialRowDto>> SearchAsync(
        SerialSearch criteria,
        IReadOnlySet<Guid>? clientIds,
        int page,
        int pageSize,
        CancellationToken cancellationToken);

    /// <summary>Eine Seriennummer der Herkunft WMS mit Journal; <c>null</c>, wenn es sie nicht gibt oder sie zum ERP gehört.</summary>
    Task<WmsSerialDetailDto?> GetAsync(Guid id, int maxJournalRows, CancellationToken cancellationToken);

    /// <summary>Seriennummern der Herkunft WMS mit genau dieser Nummer (höchstens <paramref name="take"/>).</summary>
    Task<IReadOnlyList<WmsSerialRowDto>> FindByNumberAsync(string number, int take, CancellationToken cancellationToken);

    /// <summary>Kundenartikel für Etiketten und Infoblatt (höchstens <see cref="WmsSerialLimits.MaxIds"/>), in Sprache.</summary>
    Task<IReadOnlyList<WmsItemInfoSheetDto>> ListItemSheetsAsync(
        IReadOnlyCollection<Guid> itemIds,
        string language,
        CancellationToken cancellationToken);
}

/// <summary>Grenzen der Seriennummer-Abfragen.</summary>
public static class WmsSerialLimits
{
    /// <summary>Höchste Seitengrösse der Suche.</summary>
    public const int MaxPageSize = 200;

    /// <summary>Höchstens so viele Journalzeilen zeigt die Einzelansicht.</summary>
    public const int MaxJournalRows = 1_000;

    /// <summary>Höchstens so viele Ids je Etiketten-Abfrage bzw. -Befehl.</summary>
    public const int MaxIds = 1_000;

    /// <summary>Höchstens so viele Treffer zeigt «Wo ist die Seriennummer?».</summary>
    public const int MaxLocationMatches = 50;

    /// <summary>Höchstens so viele Ids je Abfrage (Blöcke).</summary>
    public const int ChunkSize = 500;
}

/// <summary>Gemeinsame Prüfungen der Seriennummer-Abfragen.</summary>
internal static class WmsSerialAccess
{
    /// <summary>Sieht der Benutzer den Lagerkunden? <c>null</c> als Menge = alle.</summary>
    public static bool CanSee(IReadOnlySet<Guid>? visible, Guid? clientId) =>
        visible is null || (clientId is { } client && visible.Contains(client));

    /// <summary>Recht «Kundenartikel ansehen».</summary>
    public static Result EnsureView(ICurrentUser currentUser) =>
        WarehousePermissions.EnsurePermission(currentUser, WmsPermissions.ItemsView);

    /// <summary>Fehler für eine Seriennummer, die es nicht gibt oder die verborgen ist.</summary>
    public static NotFoundError SerialNotFound(Guid id) => new("Seriennummer", id);

    /// <summary>Fehler für einen Kundenartikel, den es nicht gibt oder der verborgen ist.</summary>
    public static NotFoundError ItemNotFound(Guid id) => new("Kundenartikel", id);

    /// <summary>Fehler für einen Lagerkunden, den es nicht gibt oder der verborgen ist (WR-03).</summary>
    public static NotFoundError ClientNotFound(Guid id) => new("Lagerkunde", id);

    /// <summary>Prüft eine Id-Liste (1 bis <see cref="WmsSerialLimits.MaxIds"/>, keine leere Id).</summary>
    public static IRuleBuilderOptions<T, IReadOnlyList<Guid>> ValidIds<T>(IRuleBuilder<T, IReadOnlyList<Guid>> rule) =>
        rule.NotNull()
            .Must(ids => ids is { Count: > 0 and <= WmsSerialLimits.MaxIds })
            .WithMessage($"Bitte 1 bis {WmsSerialLimits.MaxIds} Einträge angeben.")
            .Must(ids => ids is null || ids.All(id => id != Guid.Empty))
            .WithMessage("Eine Id ist leer.");
}

// ---------------------------------------------------------------------------
// Suche und Einzelansicht
// ---------------------------------------------------------------------------

/// <summary>Seriennummern suchen (Teil 2 «Seriennummern suchen», Reiter «Seriennummern» des Kundenartikels).</summary>
public sealed record SearchSerialNumbers(SerialSearch Criteria, int Page = 1, int PageSize = 50) : IQuery<PagedResult<WmsSerialRowDto>>;

/// <summary>Prüft die Form: mindestens ein eingrenzendes Kriterium, Seiten begrenzt.</summary>
public sealed class SearchSerialNumbersValidator : AbstractValidator<SearchSerialNumbers>
{
    /// <summary>Regeln.</summary>
    public SearchSerialNumbersValidator()
    {
        RuleFor(query => query.Page).GreaterThanOrEqualTo(1);
        RuleFor(query => query.PageSize).InclusiveBetween(1, WmsSerialLimits.MaxPageSize);
        RuleFor(query => query.Criteria).NotNull();
        RuleFor(query => query.Criteria.Number).MaximumLength(WmsValues.SerialNumberMaxLength).When(query => query.Criteria is not null);
        RuleFor(query => query.Criteria)
            .Must(criteria => criteria is null
                || criteria.ClientId is { } client && client != Guid.Empty
                || criteria.ItemId is { } item && item != Guid.Empty
                || criteria.LocationId is { } location && location != Guid.Empty
                || !string.IsNullOrWhiteSpace(criteria.Number))
            .WithMessage("Bitte Lagerkunde, Kundenartikel, Nummer oder Fach angeben.");
    }
}

/// <summary>
/// Liest eine Seite im Sichtbereich der Lagerkunden; ein verborgener Lagerkunde als Kriterium gilt als nicht gefunden
/// (wie Einzelansicht, Etikettennummern und Historie).
/// </summary>
public sealed class SearchSerialNumbersHandler(IWmsSerialQueries queries, IWmsClientDirectory clients, ICurrentUser currentUser)
    : IQueryHandler<SearchSerialNumbers, PagedResult<WmsSerialRowDto>>
{
    /// <inheritdoc />
    public async Task<Result<PagedResult<WmsSerialRowDto>>> Handle(SearchSerialNumbers request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var permission = WmsSerialAccess.EnsureView(currentUser);
        if (permission.IsFailed)
        {
            return permission;
        }

        var visible = await clients.GetVisibleClientIdsAsync(cancellationToken).ConfigureAwait(false);
        if (request.Criteria.ClientId is { } clientId && !WmsSerialAccess.CanSee(visible, clientId))
        {
            return Result.Fail(WmsSerialAccess.ClientNotFound(clientId));
        }

        var criteria = request.Criteria with { Number = WmsValues.Clean(request.Criteria.Number) };
        return Result.Ok(await queries.SearchAsync(criteria, visible, request.Page, request.PageSize, cancellationToken).ConfigureAwait(false));
    }
}

/// <summary>Eine Seriennummer mit Journal (8.5). Das Tracking (Teil 5) liest die Maske über die Abfrage von TRK.</summary>
public sealed record GetSerialNumber(Guid Id) : IQuery<WmsSerialDetailDto>;

/// <summary>Prüft die Form.</summary>
public sealed class GetSerialNumberValidator : AbstractValidator<GetSerialNumber>
{
    /// <summary>Regeln.</summary>
    public GetSerialNumberValidator() => RuleFor(query => query.Id).NotEmpty();
}

/// <summary>Liest die Seriennummer; verborgen = nicht gefunden.</summary>
public sealed class GetSerialNumberHandler(IWmsSerialQueries queries, IWmsClientDirectory clients, ICurrentUser currentUser)
    : IQueryHandler<GetSerialNumber, WmsSerialDetailDto>
{
    /// <inheritdoc />
    public async Task<Result<WmsSerialDetailDto>> Handle(GetSerialNumber request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var permission = WmsSerialAccess.EnsureView(currentUser);
        if (permission.IsFailed)
        {
            return permission;
        }

        var detail = await queries.GetAsync(request.Id, WmsSerialLimits.MaxJournalRows, cancellationToken).ConfigureAwait(false);
        if (detail is null)
        {
            return Result.Fail(WmsSerialAccess.SerialNotFound(request.Id));
        }

        var visible = await clients.GetVisibleClientIdsAsync(cancellationToken).ConfigureAwait(false);
        return WmsSerialAccess.CanSee(visible, detail.Serial.ClientId)
            ? Result.Ok(detail)
            : Result.Fail(WmsSerialAccess.SerialNotFound(request.Id));
    }
}

/// <summary>«Wo ist die Seriennummer?» (8.5): alle sichtbaren Seriennummern der Herkunft WMS mit genau dieser Nummer.</summary>
public sealed record GetSerialLocationInfo(string Number) : IQuery<IReadOnlyList<WmsSerialRowDto>>;

/// <summary>Prüft die Form.</summary>
public sealed class GetSerialLocationInfoValidator : AbstractValidator<GetSerialLocationInfo>
{
    /// <summary>Regeln.</summary>
    public GetSerialLocationInfoValidator() =>
        RuleFor(query => query.Number).NotEmpty().MaximumLength(WmsValues.SerialNumberMaxLength);
}

/// <summary>Liest die Treffer; leer, wenn keiner sichtbar ist.</summary>
public sealed class GetSerialLocationInfoHandler(IWmsSerialQueries queries, IWmsClientDirectory clients, ICurrentUser currentUser)
    : IQueryHandler<GetSerialLocationInfo, IReadOnlyList<WmsSerialRowDto>>
{
    /// <inheritdoc />
    public async Task<Result<IReadOnlyList<WmsSerialRowDto>>> Handle(GetSerialLocationInfo request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var permission = WmsSerialAccess.EnsureView(currentUser);
        if (permission.IsFailed)
        {
            return permission;
        }

        var found = await queries.FindByNumberAsync(WmsValues.Clean(request.Number), WmsSerialLimits.MaxLocationMatches, cancellationToken)
            .ConfigureAwait(false);
        var visible = await clients.GetVisibleClientIdsAsync(cancellationToken).ConfigureAwait(false);
        IReadOnlyList<WmsSerialRowDto> rows = found.Where(row => WmsSerialAccess.CanSee(visible, row.ClientId)).ToList();
        return Result.Ok(rows);
    }
}

// ---------------------------------------------------------------------------
// Inhalt eines Fachs
// ---------------------------------------------------------------------------

/// <summary>Inhalt eines Fachs (8.5): Kundenartikel mit Bestand und Seriennummern im Zustand 1, 2.</summary>
public sealed record GetBinContent(Guid LocationId) : IQuery<WmsBinContentDto>;

/// <summary>Prüft die Form.</summary>
public sealed class GetBinContentValidator : AbstractValidator<GetBinContent>
{
    /// <summary>Regeln.</summary>
    public GetBinContentValidator() => RuleFor(query => query.LocationId).NotEmpty();
}

/// <summary>Liest den Inhalt im Sichtbereich des Lagers (R-L05) und der Lagerkunden (WR-03).</summary>
public sealed class GetBinContentHandler(
    IWmsScanLookup lookup,
    IWarehouseTreeReader trees,
    IWarehouseNames names,
    IWmsClientDirectory clients,
    ICurrentUser currentUser)
    : IQueryHandler<GetBinContent, WmsBinContentDto>
{
    /// <inheritdoc />
    public async Task<Result<WmsBinContentDto>> Handle(GetBinContent request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var permission = WmsSerialAccess.EnsureView(currentUser);
        if (permission.IsFailed)
        {
            return permission;
        }

        var tree = await trees.LoadAsync(cancellationToken).ConfigureAwait(false);
        var locationId = StorageLocationId.From(request.LocationId);
        if (tree.Find(locationId) is null)
        {
            return Result.Fail(WarehouseErrors.LocationNotFound(request.LocationId));
        }

        var scope = await WarehouseAccess.GetScopeAsync(currentUser, names, cancellationToken).ConfigureAwait(false);
        if (!scope.CanSee(tree, locationId))
        {
            return Result.Fail(WarehouseErrors.NotVisible());
        }

        var content = await lookup.GetBinContentAsync(request.LocationId, WmsValues.DefaultLanguage, cancellationToken).ConfigureAwait(false);
        if (content is null)
        {
            return Result.Fail(WarehouseErrors.LocationNotFound(request.LocationId));
        }

        var visible = await clients.GetVisibleClientIdsAsync(cancellationToken).ConfigureAwait(false);
        return Result.Ok(content with { Items = content.Items.Where(item => WmsSerialAccess.CanSee(visible, item.ClientId)).ToList() });
    }
}

// ---------------------------------------------------------------------------
// Etiketten und Infoblatt
// ---------------------------------------------------------------------------

/// <summary>Daten der Seriennummer-Etiketten (Teil 2 WR-M60) in der Reihenfolge der Ids; verborgene fallen weg.</summary>
public sealed record ListSerialLabelData(IReadOnlyList<Guid> SerialIds) : IQuery<IReadOnlyList<WmsSerialLabelDto>>;

/// <summary>Prüft die Form.</summary>
public sealed class ListSerialLabelDataValidator : AbstractValidator<ListSerialLabelData>
{
    /// <summary>Regeln.</summary>
    public ListSerialLabelDataValidator() => WmsSerialAccess.ValidIds(RuleFor(query => query.SerialIds));
}

/// <summary>Liest die Etiketten über <see cref="IWmsSerialReader.ListLabelsAsync"/>.</summary>
public sealed class ListSerialLabelDataHandler(
    IWmsSerialReader reader,
    IWmsScanLookup lookup,
    IWmsClientDirectory clients,
    ICurrentUser currentUser)
    : IQueryHandler<ListSerialLabelData, IReadOnlyList<WmsSerialLabelDto>>
{
    /// <inheritdoc />
    public async Task<Result<IReadOnlyList<WmsSerialLabelDto>>> Handle(ListSerialLabelData request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var permission = WmsSerialAccess.EnsureView(currentUser);
        if (permission.IsFailed)
        {
            return permission;
        }

        var ids = request.SerialIds.Distinct().ToList();
        var allowed = await WmsSerialCommandSupport.VisibleSerialIdsAsync(lookup, clients, ids, cancellationToken).ConfigureAwait(false);
        var labels = (await reader.ListLabelsAsync(allowed, cancellationToken).ConfigureAwait(false)).ToDictionary(label => label.SerialId);
        IReadOnlyList<WmsSerialLabelDto> ordered = ids.Where(labels.ContainsKey).Select(id => labels[id]).ToList();
        return Result.Ok(ordered);
    }
}

/// <summary>Daten der Artikelnummer-Etiketten (Teil 2 WR-M61) in der Reihenfolge der Ids; verborgene fallen weg.</summary>
public sealed record ListItemNumberLabelData(IReadOnlyList<Guid> ItemIds) : IQuery<IReadOnlyList<WmsItemLabelDto>>;

/// <summary>Prüft die Form.</summary>
public sealed class ListItemNumberLabelDataValidator : AbstractValidator<ListItemNumberLabelData>
{
    /// <summary>Regeln.</summary>
    public ListItemNumberLabelDataValidator() => WmsSerialAccess.ValidIds(RuleFor(query => query.ItemIds));
}

/// <summary>Liest die Kundenartikel.</summary>
public sealed class ListItemNumberLabelDataHandler(IWmsSerialQueries queries, IWmsClientDirectory clients, ICurrentUser currentUser)
    : IQueryHandler<ListItemNumberLabelData, IReadOnlyList<WmsItemLabelDto>>
{
    /// <inheritdoc />
    public async Task<Result<IReadOnlyList<WmsItemLabelDto>>> Handle(ListItemNumberLabelData request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var permission = WmsSerialAccess.EnsureView(currentUser);
        if (permission.IsFailed)
        {
            return permission;
        }

        var ids = request.ItemIds.Distinct().ToList();
        var visible = await clients.GetVisibleClientIdsAsync(cancellationToken).ConfigureAwait(false);
        var sheets = (await queries.ListItemSheetsAsync(ids, WmsValues.DefaultLanguage, cancellationToken).ConfigureAwait(false))
            .Where(sheet => WmsSerialAccess.CanSee(visible, sheet.ClientId))
            .ToDictionary(sheet => sheet.ItemId);
        IReadOnlyList<WmsItemLabelDto> labels = ids
            .Where(sheets.ContainsKey)
            .Select(id => sheets[id])
            .Select(sheet => new WmsItemLabelDto(sheet.ItemId, sheet.ItemNumber, sheet.ItemName, sheet.Color, sheet.Material))
            .ToList();
        return Result.Ok(labels);
    }
}

/// <summary>Daten des Infoblatts eines Kundenartikels (Teil 2 WR-M63).</summary>
public sealed record GetWmsItemInfoSheet(Guid ItemId) : IQuery<WmsItemInfoSheetDto>;

/// <summary>Prüft die Form.</summary>
public sealed class GetWmsItemInfoSheetValidator : AbstractValidator<GetWmsItemInfoSheet>
{
    /// <summary>Regeln.</summary>
    public GetWmsItemInfoSheetValidator() => RuleFor(query => query.ItemId).NotEmpty();
}

/// <summary>Liest den Kundenartikel; verborgen = nicht gefunden.</summary>
public sealed class GetWmsItemInfoSheetHandler(IWmsSerialQueries queries, IWmsClientDirectory clients, ICurrentUser currentUser)
    : IQueryHandler<GetWmsItemInfoSheet, WmsItemInfoSheetDto>
{
    /// <inheritdoc />
    public async Task<Result<WmsItemInfoSheetDto>> Handle(GetWmsItemInfoSheet request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var permission = WmsSerialAccess.EnsureView(currentUser);
        if (permission.IsFailed)
        {
            return permission;
        }

        var sheet = (await queries.ListItemSheetsAsync([request.ItemId], WmsValues.DefaultLanguage, cancellationToken).ConfigureAwait(false))
            .FirstOrDefault();
        var visible = await clients.GetVisibleClientIdsAsync(cancellationToken).ConfigureAwait(false);
        return sheet is not null && WmsSerialAccess.CanSee(visible, sheet.ClientId)
            ? Result.Ok(sheet)
            : Result.Fail(WmsSerialAccess.ItemNotFound(request.ItemId));
    }
}
