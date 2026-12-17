using FluentValidation;
using Helios.Modules.Warehouse.Application.Wms.Orders;
using Helios.Modules.Warehouse.Application.Wms.Portal.Notifications;
using Helios.Modules.Warehouse.Application.Wms.Printing;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Application.Models;

namespace Helios.Modules.Warehouse.Application.Wms.Portal.Orders;

// Aufträge im Kundenportal (Entwurf «WMS-Portal» 8.5, Paket WP4; Original api/Order/* `OR:27-524`). Jede Abfrage und jeder
// Befehl verlangt eine Portal-Sitzung und die Funktion des Kontos (IPortalAccessGuard, WR-P14) und arbeitet nur mit den
// Aufträgen des eigenen Lagerkunden (WR-P23). Schreiben und Lesen erledigt Teil 1 über IWmsPortalOrderIntake und
// IWmsPortalOrderDirectory (B-4, B-5); die Mails entstehen in derselben Speicherung als Ausgangsliste (WR-P50, E-P5).

/// <summary>Suche in den Aufträgen des Lagerkunden (WR-P38); Seiten bis 200, Sortierung nach fester Liste.</summary>
/// <param name="Filter">Filter (je «enthält» bzw. gleich).</param>
/// <param name="Page">Seite ab 1.</param>
/// <param name="PageSize">Seitengrösse 1 bis 200 (Vorgabe 100).</param>
/// <param name="SortBy"><c>title</c> (Vorgabe), <c>executionDate</c> oder <c>orderNumber</c>.</param>
/// <param name="Descending">Absteigend sortieren.</param>
public sealed record PortalOrderQuery(WmsPortalOrderFilter Filter, int Page = 1, int PageSize = 100, string? SortBy = null, bool Descending = false)
    : IQuery<PagedResult<PortalOrderDto>>;

/// <summary>Auftrag mit dem Portalstatus nach WR-P39 (14, 15, 21, 99 oder Status der Etappe).</summary>
public sealed record PortalOrderDto(WmsPortalOrderView Order, int PortalStatus);

/// <summary>Auftragsliste des Portals (<c>GET orders</c>, Funktion <c>orders.read</c>).</summary>
public sealed record SearchPortalOrders(PortalOrderQuery Query) : IQuery<PagedResult<PortalOrderDto>>;

/// <summary>Einzelansicht (<c>GET orders/{id}</c>); fremde oder unbekannte Id: 404.</summary>
public sealed record GetPortalOrder(Guid Id) : IQuery<PortalOrderDto>;

/// <summary>Ein Dokument des Auftrags (<c>GET orders/{id}/documents/{documentId}</c>).</summary>
public sealed record OpenPortalOrderDocument(Guid OrderId, Guid DocumentId) : IQuery<WmsDocumentContent>;

/// <summary>Bestätigung als PDF zum Herunterladen (B-10), ohne Mail.</summary>
public sealed record GetPortalOrderConfirmation(Guid OrderId) : IQuery<WmsPdf>;

/// <summary>Antwort auf Erfassen und Ändern.</summary>
public sealed record PortalOrderSaved(Guid OrderId, uint Version, string OrderNumber, long? DossierNumber, int PortalStatus);

/// <summary>Auftrag erfassen (WR-P40 bis WR-P45, WR-P50); <paramref name="IdempotencyKey"/> aus der Kopfzeile <c>Idempotency-Key</c>.</summary>
public sealed record CreatePortalOrder(WmsPortalOrderInput Input, Guid IdempotencyKey) : ICommand<PortalOrderSaved>;

/// <summary>Auftrag ändern (Version aus dem Körper; WR-P40, WR-P41).</summary>
public sealed record UpdatePortalOrder(Guid Id, uint Version, WmsPortalOrderInput Input, Guid IdempotencyKey) : ICommand<PortalOrderSaved>;

/// <summary>Auftrag löschen (WR-P41, WR-P51).</summary>
public sealed record DeletePortalOrder(Guid Id, Guid IdempotencyKey) : ICommand;

/// <summary>Bisher verwendete interne Kostenstellen des Lagerkunden (WR-P43).</summary>
public sealed record ListPortalCostCenters : IQuery<IReadOnlyList<string>>;

/// <summary>Grenzen der Portalaufträge.</summary>
public static class PortalOrderLimits
{
    /// <summary>Grösste Seite (WR-P38).</summary>
    public const int MaxPageSize = 200;

    /// <summary>Vorgabe der Seitengrösse (WR-P38).</summary>
    public const int DefaultPageSize = 100;

    /// <summary>Höchstens so viele Dokumente je Anfrage (WR-P45).</summary>
    public const int MaxDocuments = 10;

    /// <summary>Höchstens so viele Adressen je Auftrag (wie der Auftrag der Maske).</summary>
    public const int MaxAddresses = WmsOrderInputValidator.MaxAddresses;

    /// <summary>Höchstens so viele Positionen je Auftrag (wie die Etappe).</summary>
    public const int MaxLines = WmsOrderLimits.MaxLinesPerTask;

    /// <summary>Höchstens so viele Kostenstellen in der Auswahl.</summary>
    public const int MaxCostCenters = 1_000;

    /// <summary>Länge der kurzen Textfelder (Referenz, Kostenstelle, Kontakt, Raum).</summary>
    public const int ShortTextMaxLength = WmsValues.ShortTextMaxLength;

    /// <summary>Länge von Beschreibung und Bemerkungen.</summary>
    public const int LongTextMaxLength = 8_000;
}

/// <summary>Kopfzeile <c>Idempotency-Key</c> (WR-P42).</summary>
public static class PortalIdempotency
{
    /// <summary>
    /// Die GUID aus der Kopfzeile; fehlt sie oder ist sie keine GUID, <see cref="Guid.Empty"/>, das die Prüfung des Befehls
    /// ablehnt (400).
    /// </summary>
    public static Guid Parse(string? header) => Guid.TryParse(header?.Trim(), out var key) ? key : Guid.Empty;
}

/// <summary>Sortierung nach fester Liste (WR-P38; kein freies Sortierfeld, Sicherheitsmangel S8).</summary>
public static class PortalOrderSorting
{
    /// <summary>Die erlaubten Werte von <c>sortBy</c>.</summary>
    public static IReadOnlyList<string> Allowed { get; } = ["title", "executionDate", "orderNumber"];

    /// <summary>Liest <c>sortBy</c> ohne Rücksicht auf Gross-/Kleinschreibung; leer = Titel (Vorgabe des Originals).</summary>
    /// <returns>Die Sortierung oder <c>null</c>, wenn der Wert nicht erlaubt ist.</returns>
    public static WmsPortalOrderSort? Parse(string? sortBy) => sortBy?.Trim().ToUpperInvariant() switch
    {
        null or "" or "TITLE" => WmsPortalOrderSort.Title,
        "EXECUTIONDATE" or "EXECUTION_DATE" => WmsPortalOrderSort.ExecutionDate,
        "ORDERNUMBER" or "ORDER_NUMBER" => WmsPortalOrderSort.OrderNumber,
        _ => null,
    };
}

public sealed class PortalOrderQueryValidator : AbstractValidator<PortalOrderQuery>
{
    public PortalOrderQueryValidator()
    {
        RuleFor(query => query.Filter).NotNull();
        RuleFor(query => query.Page).GreaterThanOrEqualTo(1);
        RuleFor(query => query.PageSize).InclusiveBetween(1, PortalOrderLimits.MaxPageSize);
        RuleFor(query => query.SortBy).Must(sortBy => PortalOrderSorting.Parse(sortBy) is not null)
            .WithMessage($"Sortierung nur nach {string.Join(", ", PortalOrderSorting.Allowed)}.");
        RuleFor(query => query.Filter.OrderNumber).MaximumLength(50).When(query => query.Filter is not null);
        RuleFor(query => query.Filter.Title).MaximumLength(WmsValues.NameMaxLength).When(query => query.Filter is not null);
        RuleFor(query => query.Filter.CustomerReference).MaximumLength(PortalOrderLimits.ShortTextMaxLength).When(query => query.Filter is not null);
        RuleFor(query => query.Filter.CostCenter).MaximumLength(PortalOrderLimits.ShortTextMaxLength).When(query => query.Filter is not null);
        RuleFor(query => query.Filter.ContactPerson).MaximumLength(PortalOrderLimits.ShortTextMaxLength).When(query => query.Filter is not null);
        RuleFor(query => query.Filter.ContactEmail).MaximumLength(WmsValues.EmailMaxLength).When(query => query.Filter is not null);
        RuleFor(query => query.Filter.Name1).MaximumLength(WmsValues.NameMaxLength).When(query => query.Filter is not null);
        RuleFor(query => query.Filter.Name2).MaximumLength(WmsValues.NameMaxLength).When(query => query.Filter is not null);
    }
}

public sealed class SearchPortalOrdersValidator : AbstractValidator<SearchPortalOrders>
{
    public SearchPortalOrdersValidator() =>
        RuleFor(query => query.Query).NotNull().SetValidator(new PortalOrderQueryValidator());
}

public sealed class GetPortalOrderValidator : AbstractValidator<GetPortalOrder>
{
    public GetPortalOrderValidator() => RuleFor(query => query.Id).NotEmpty();
}

public sealed class OpenPortalOrderDocumentValidator : AbstractValidator<OpenPortalOrderDocument>
{
    public OpenPortalOrderDocumentValidator()
    {
        RuleFor(query => query.OrderId).NotEmpty();
        RuleFor(query => query.DocumentId).NotEmpty();
    }
}

public sealed class GetPortalOrderConfirmationValidator : AbstractValidator<GetPortalOrderConfirmation>
{
    public GetPortalOrderConfirmationValidator() => RuleFor(query => query.OrderId).NotEmpty();
}

/// <summary>Form der Eingabe (WR-P44, WR-P45, WR-P47); Status (WR-P40) und Dokumentart prüft der Befehl.</summary>
public sealed class WmsPortalOrderInputValidator : AbstractValidator<WmsPortalOrderInput>
{
    public WmsPortalOrderInputValidator()
    {
        // Der Titel steht im Betreff der Mails; Zeilenumbrüche und Steuerzeichen lehnt der Mailversand ab.
        RuleFor(input => input.Title).NotEmpty().MaximumLength(WmsValues.NameMaxLength)
            .Must(title => !PortalMailSubjects.HasLineBreakOrControl(title))
            .WithMessage("Der Titel darf keine Zeilenumbrüche oder Steuerzeichen enthalten.");
        RuleFor(input => input.CustomerReference).MaximumLength(PortalOrderLimits.ShortTextMaxLength);
        RuleFor(input => input.CostCenter).MaximumLength(PortalOrderLimits.ShortTextMaxLength);
        RuleFor(input => input.ContactPerson).MaximumLength(PortalOrderLimits.ShortTextMaxLength);
        RuleFor(input => input.ContactPhone).MaximumLength(50);
        RuleFor(input => input.ContactMobile).MaximumLength(50);
        RuleFor(input => input.ContactEmail).MaximumLength(WmsValues.EmailMaxLength)
            .EmailAddress().When(input => !string.IsNullOrWhiteSpace(input.ContactEmail))
            .WithMessage("Die Kontakt-E-Mail ist ungültig.");
        RuleFor(input => input.Description).MaximumLength(PortalOrderLimits.LongTextMaxLength);
        RuleFor(input => input.Remarks).MaximumLength(PortalOrderLimits.LongTextMaxLength);
        RuleFor(input => input.Addresses).NotNull().Must(list => list is null || list.Count <= PortalOrderLimits.MaxAddresses)
            .WithMessage($"Höchstens {PortalOrderLimits.MaxAddresses} Adressen.");
        RuleForEach(input => input.Addresses).NotNull().ChildRules(address =>
        {
            address.RuleFor(row => row.Name).MaximumLength(WmsValues.NameMaxLength);
            address.RuleFor(row => row.FirstName).MaximumLength(100);
            address.RuleFor(row => row.AddressLine1).MaximumLength(WmsValues.AddressLineMaxLength);
            address.RuleFor(row => row.AddressLine2).MaximumLength(WmsValues.AddressLineMaxLength);
            address.RuleFor(row => row.AddressLine3).MaximumLength(WmsValues.AddressLineMaxLength);
            address.RuleFor(row => row.BuildingCode).MaximumLength(100);
            address.RuleFor(row => row.Zip).MaximumLength(WmsValues.PostalCodeMaxLength);
            address.RuleFor(row => row.City).MaximumLength(100);
            address.RuleFor(row => row.Phone).MaximumLength(50);
            address.RuleFor(row => row.Mobile).MaximumLength(50);
            address.RuleFor(row => row.Remarks).MaximumLength(PortalOrderLimits.LongTextMaxLength);
        });
        RuleFor(input => input.Lines).NotNull().Must(list => list is null || list.Count <= PortalOrderLimits.MaxLines)
            .WithMessage($"Höchstens {PortalOrderLimits.MaxLines} Positionen.");
        RuleForEach(input => input.Lines).NotNull().ChildRules(line =>
        {
            // WR-P44: der Artikel über Id oder Artikel-Nr. (ersetzt den Sonderweg «Artikel-Nr. im Raum», WF-P21).
            line.RuleFor(row => row).Must(row => (row.ItemId is { } id && id != Guid.Empty) || !string.IsNullOrWhiteSpace(row.ItemNumber))
                .WithName("item").WithMessage("Die Position nennt weder Artikel noch Artikel-Nr.");
            line.RuleFor(row => row.ItemNumber).MaximumLength(WmsValues.ItemNumberMaxLength);
            line.RuleFor(row => row.Quantity).GreaterThan(0m);
            line.RuleFor(row => row.Duration).GreaterThanOrEqualTo(0m);
            line.RuleFor(row => row.OrderTypeNumber).GreaterThan(0);
            line.RuleFor(row => row.Room).MaximumLength(PortalOrderLimits.ShortTextMaxLength);
        });
        RuleFor(input => input.Documents).NotNull().Must(list => list is null || list.Count <= PortalOrderLimits.MaxDocuments)
            .WithMessage($"Höchstens {PortalOrderLimits.MaxDocuments} Dokumente je Anfrage.");
        RuleForEach(input => input.Documents).NotNull().ChildRules(document =>
        {
            document.RuleFor(row => row.Title).MaximumLength(WmsValues.ShortTextMaxLength);
            document.RuleFor(row => row.FileName).NotEmpty().MaximumLength(WmsOrderLimits.MaxFileNameLength);
            document.RuleFor(row => row.Content).NotNull().Must(content => content is { Length: > 0 })
                .WithMessage("Das Dokument ist leer.");
        });
    }
}

public sealed class CreatePortalOrderValidator : AbstractValidator<CreatePortalOrder>
{
    public CreatePortalOrderValidator()
    {
        RuleFor(command => command.IdempotencyKey).NotEmpty().WithMessage("Die Kopfzeile Idempotency-Key fehlt.");
        RuleFor(command => command.Input).NotNull().SetValidator(new WmsPortalOrderInputValidator());
    }
}

public sealed class UpdatePortalOrderValidator : AbstractValidator<UpdatePortalOrder>
{
    public UpdatePortalOrderValidator()
    {
        RuleFor(command => command.Id).NotEmpty();
        RuleFor(command => command.IdempotencyKey).NotEmpty().WithMessage("Die Kopfzeile Idempotency-Key fehlt.");
        RuleFor(command => command.Input).NotNull().SetValidator(new WmsPortalOrderInputValidator());
    }
}

public sealed class DeletePortalOrderValidator : AbstractValidator<DeletePortalOrder>
{
    public DeletePortalOrderValidator()
    {
        RuleFor(command => command.Id).NotEmpty();
        RuleFor(command => command.IdempotencyKey).NotEmpty().WithMessage("Die Kopfzeile Idempotency-Key fehlt.");
    }
}
