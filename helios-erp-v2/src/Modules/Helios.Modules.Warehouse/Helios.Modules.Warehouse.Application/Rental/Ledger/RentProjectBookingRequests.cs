using FluentResults;
using FluentValidation;
using Helios.Modules.Warehouse.Application.Common.Ports;
using Helios.Modules.Warehouse.Application.Rental.Common;
using Helios.Modules.Warehouse.Application.Rental.Common.Ports;
using Helios.Modules.Warehouse.Domain.Rental;
using Helios.Shared.Application.Business;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Application.Models;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Exceptions;
using Microsoft.Extensions.Logging;

namespace Helios.Modules.Warehouse.Application.Rental.Ledger;

// ---------------------------------------------------------------------------
// Projektbuchungen aus dem Mietverlauf (Entwurf Mietkonto 4.10, R-55, R-56; Paket M6 / MU).
//
// Ablauf der Schnittstelle (Abacus-Paket), «nur offene»:
//   1. ListRentProjectBookings(OnlyPending: true, Page: 1, PageSize: 200, AfterKey: höchster xsdId, der schon in
//      trtProjektBuchung steht, sonst 0) → je Satz ein Satz in trtProjektBuchung (feste Werte Status 1, TArt 170,
//      ExpTArt 171, Gegenkostenstelle, Mitarbeiter- und Fahrzeugnummer 0 setzt das Abacus-Paket).
//   2. ConfirmRentProjectBookings mit den Schlüsseln der geschriebenen Sätze.
//   3. Wieder Seite 1 (die bestätigten fallen weg; NICHT Seite 2 – die Menge schrumpft beim Bestätigen, Seite 2
//      überspränge Sätze), AfterKey = grösster geschriebener Schlüssel; bis eine Seite leer ist und HasNextPage
//      falsch. Nur eine leere Seite mit HasNextPage wahr (alle Einträge der Seite ohne Artikelnummer) geht zur
//      nächsten Seite weiter, ohne zu bestätigen.
// AfterKey ist nur die Startstelle der Suche (Teilindex nach Schlüssel): Einträge, die nie bereitgestellt werden
// (Stichtag, Bereich ohne Leistungsart), liest dann nicht jeder Aufruf erneut. Mit AfterKey 0 kommt alles Offene.
// Kein Satz entsteht ohne Leistungsart des Bereichs (der Lesespeicher lässt diese Bereiche weg, das Protokoll
// nennt sie je Bereich) und ohne Artikelnummer (gelöschter Artikel; das Protokoll nennt den Artikel). Ein
// bestätigter Satz wird nie erneut als offen geliefert (der Doppelfehler der Leistungsart 3413 entfällt).
// HasNextPage stimmt, TotalCount ist eine Untergrenze (genau erst auf der letzten Seite): gezählt wird nicht.
// ---------------------------------------------------------------------------

/// <summary>
/// Die bereitzustellenden Projektbuchungen, älteste zuerst (nach Schlüssel). Verlangt
/// <c>system.administrator</c>. Ablauf siehe Kopf der Datei.
/// </summary>
/// <param name="OnlyPending">Nur noch nicht bestätigte.</param>
/// <param name="Page">Seite ab 1, gezählt ab <paramref name="AfterKey"/> (bei «nur offene» immer 1, siehe Kopf).</param>
/// <param name="PageSize">Zeilen je Seite, höchstens <see cref="MaxPageSize"/>.</param>
/// <param name="AfterKey">Nur Schlüssel grösser als dieser (0: alle).</param>
public sealed record ListRentProjectBookings(bool OnlyPending, int Page, int PageSize, long AfterKey = 0) : IQuery<PagedResult<RentProjectBookingDto>>
{
    public const int DefaultPageSize = 200;

    /// <summary>Höchstens so viele Zeilen je Seite (eine Seite ruft jeden Port mit höchstens 200 Artikeln, V K-6).</summary>
    public const int MaxPageSize = 200;
}

/// <summary>Ein Satz der Projektbuchung (R-55).</summary>
/// <param name="ExportKey">Schlüssel (<c>xsdId</c> der Zwischendatenbank, R-54).</param>
/// <param name="BookingDate">Datum = «Datum von» der Etappe, auch bei Verkauf.</param>
/// <param name="Kind">«Bestand» oder «Verkauf».</param>
/// <param name="DossierNumber">Projekt-Nr.</param>
/// <param name="OrderNumber">Auftrags-Nr.</param>
/// <param name="ItemNumber">Artikel-Nr. (immer gesetzt: ohne Nummer entsteht kein Satz).</param>
/// <param name="Quantity">Anzahl: Saldo, bei Verkauf die Menge.</param>
/// <param name="Rate">Ansatz: Preis der Preisliste am Lauftag, bei Bestand je Tag.</param>
/// <param name="Text">Buchungstext.</param>
/// <param name="ServiceType">Leistungsart nach dem Bereich des Auftrags (immer gesetzt: ohne Leistungsart kein Satz).</param>
/// <param name="CostCenter">Kostenstelle = Nummer der Sparte des Auftrags, dreistellig.</param>
/// <param name="CompanyNumber">Mandantennummer.</param>
/// <param name="UserAbacusNumber">Abacus-Nummer des Benutzers (Einstellung).</param>
/// <param name="CreatedAt">Erstellt.</param>
public sealed record RentProjectBookingDto(
    long ExportKey,
    DateOnly BookingDate,
    RentHistoryEntryKind Kind,
    long? DossierNumber,
    int OrderNumber,
    string ItemNumber,
    decimal Quantity,
    decimal Rate,
    string Text,
    int? ServiceType,
    string CostCenter,
    int CompanyNumber,
    int? UserAbacusNumber,
    DateTimeOffset CreatedAt);

public sealed class ListRentProjectBookingsValidator : AbstractValidator<ListRentProjectBookings>
{
    public ListRentProjectBookingsValidator()
    {
        RuleFor(query => query.Page).GreaterThanOrEqualTo(1).WithMessage("Die Seite beginnt bei 1.");
        RuleFor(query => query.PageSize)
            .InclusiveBetween(1, ListRentProjectBookings.MaxPageSize)
            .WithMessage($"Die Seitengrösse liegt zwischen 1 und {ListRentProjectBookings.MaxPageSize}.");
        RuleFor(query => query.AfterKey).GreaterThanOrEqualTo(0L).WithMessage("Der Schlüssel «nach» ist 0 oder grösser.");
    }
}

public sealed class ListRentProjectBookingsHandler(
    IRentLedgerReadStore store,
    RentalSettings settings,
    ICurrentUser currentUser,
    IWarehouseItemCatalog items,
    IWarehouseNames names,
    IRentItemPricing pricing,
    ILogger<ListRentProjectBookingsHandler> logger)
    : IQueryHandler<ListRentProjectBookings, PagedResult<RentProjectBookingDto>>
{
    public async Task<Result<PagedResult<RentProjectBookingDto>>> Handle(ListRentProjectBookings query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var access = RentalPermissions.EnsurePermission(currentUser, RentalPermissions.Administrator);
        if (access.IsFailed)
        {
            return Result.Fail<PagedResult<RentProjectBookingDto>>(access.Errors);
        }

        // Ohne Artikelnummer, Bereich oder Preis entstünde ein falscher Satz: dann lieber keiner.
        var unavailable = RentProjectBookingMapping.UnavailablePort(items, names, pricing);
        if (unavailable is not null)
        {
            return Result.Fail<PagedResult<RentProjectBookingDto>>(IntegrationErrors.Unavailable(unavailable));
        }

        // Zuerst die Bereiche mit Leistungsart: nur sie liest der Lesespeicher (R-55, kein Satz ohne Leistungsart).
        var booking = settings.ProjectBooking;
        var departments = RentProjectBookingDepartments.From(await names.GetDepartmentsAsync(cancellationToken), booking);
        var filter = new RentProjectBookingFilter(query.OnlyPending, booking.FirstDate, Math.Max(0L, query.AfterKey), [.. departments.ServiceTypes.Keys]);
        var page = await store.ListProjectBookingsAsync(filter, query.Page, query.PageSize, cancellationToken);
        await LogWithoutServiceTypeAsync(filter, query.Page, page, departments, cancellationToken);

        var total = RentProjectBookingRules.TotalAtLeast(query.Page, query.PageSize, page.Rows.Count, page.HasMore);
        if (page.Rows.Count == 0)
        {
            return Result.Ok(PagedResult<RentProjectBookingDto>.Create([], query.Page, query.PageSize, total));
        }

        var context = await RentProjectBookingMapping.LoadContextAsync(page.Rows, booking, departments, items, pricing, cancellationToken);
        var bookings = new List<RentProjectBookingDto>(page.Rows.Count);
        var skipped = new List<RentProjectBookingRow>();
        foreach (var row in page.Rows)
        {
            if (RentProjectBookingMapping.ToDto(row, context, booking) is { } dto)
            {
                bookings.Add(dto);
            }
            else
            {
                skipped.Add(row);
            }
        }

        LogSkippedRows(skipped, context);
        return Result.Ok(PagedResult<RentProjectBookingDto>.Create(bookings, query.Page, query.PageSize, total));
    }

    /// <summary>R-55: «fehlt sie, entsteht kein Satz und das Protokoll nennt den Bereich» – je Bereich eine Zeile.</summary>
    private async Task LogWithoutServiceTypeAsync(
        RentProjectBookingFilter filter,
        int pageNumber,
        RentProjectBookingPage page,
        RentProjectBookingDepartments departments,
        CancellationToken cancellationToken)
    {
        var range = RentProjectBookingRules.SkippedRange(pageNumber, filter.AfterKey, [.. page.Rows.Select(row => row.ExportKey)], page.HasMore);
        if (range is not { } keys)
        {
            return;
        }

        foreach (var group in await store.CountWithoutServiceTypeAsync(filter, keys.AfterKey, keys.ThroughKey, cancellationToken))
        {
            logger.LogWarning(
                "Projektbuchungen: {Count} Einträge des Bereichs {Department} ohne Leistungsart übergangen (Schlüssel {FirstKey} bis {LastKey}); kein Satz. Leistungsart in ProjectBooking:ServiceTypes ergänzen.",
                group.Count,
                departments.Describe(group.DepartmentId),
                group.FirstKey,
                group.LastKey);
        }
    }

    private void LogSkippedRows(IReadOnlyList<RentProjectBookingRow> skipped, RentProjectBookingContext context)
    {
        foreach (var group in skipped.GroupBy(row => context.Departments.ServiceTypes.ContainsKey(row.DepartmentId) ? (Guid?)null : row.DepartmentId))
        {
            if (group.Key is { } departmentId)
            {
                // Nur wenn der Lesespeicher den Bereich doch geliefert hat (Bereiche zwischen den Aufrufen geändert).
                logger.LogWarning(
                    "Projektbuchungen: {Count} Einträge des Bereichs {Department} ohne Leistungsart übergangen (Schlüssel {Keys}); kein Satz.",
                    group.Count(),
                    context.Departments.Describe(departmentId),
                    RentProjectBookingMapping.KeyList(group.Select(row => row.ExportKey)));
                continue;
            }

            foreach (var item in group.GroupBy(row => row.ItemId))
            {
                logger.LogWarning(
                    "Projektbuchungen: Artikel {ItemId} fehlt im Artikelstamm (gelöscht oder ohne Nummer); kein Satz für {Count} Einträge (Schlüssel {Keys}).",
                    item.Key,
                    item.Count(),
                    RentProjectBookingMapping.KeyList(item.Select(row => row.ExportKey)));
            }
        }
    }
}

/// <summary>
/// Bestätigt die Übergabe der Sätze mit diesen Schlüsseln (R-56). Wiederholbar: ein schon bestätigter Satz
/// behält seinen ersten Bezug. Angenommen werden nur Schlüssel, die die Liste liefern kann: Einträge
/// abgeschlossener, nicht gescheiterter Läufe ab dem Stichtag. Jeder andere Schlüssel (unbekannt, Lauf offen
/// oder gescheitert, vor dem Stichtag) lehnt den ganzen Aufruf ab (nichts wird bestätigt). Verlangt
/// <c>system.administrator</c>.
/// </summary>
/// <param name="ExportKeys">Schlüssel der Sätze.</param>
/// <param name="ExternalReference">Bezug der Übergabe in der Zwischendatenbank (höchstens 100 Zeichen).</param>
public sealed record ConfirmRentProjectBookings(IReadOnlyList<long> ExportKeys, string ExternalReference) : ICommand
{
    /// <summary>Höchstens so viele Schlüssel je Aufruf.</summary>
    public const int MaxKeys = 1000;
}

public sealed class ConfirmRentProjectBookingsValidator : AbstractValidator<ConfirmRentProjectBookings>
{
    public ConfirmRentProjectBookingsValidator()
    {
        RuleFor(command => command.ExportKeys)
            .NotEmpty()
            .WithMessage("Mindestens ein Schlüssel ist nötig.")
            .Must(keys => keys is null || keys.Count <= ConfirmRentProjectBookings.MaxKeys)
            .WithMessage($"Höchstens {ConfirmRentProjectBookings.MaxKeys} Schlüssel je Aufruf.");
        RuleForEach(command => command.ExportKeys).GreaterThan(0L).WithMessage("Ein Schlüssel ist grösser als 0.");
        RuleFor(command => command.ExternalReference)
            .Must(reference => !string.IsNullOrWhiteSpace(reference))
            .WithMessage("Der Bezug der Übergabe ist ein Pflichtfeld.")
            .Must(reference => (reference ?? string.Empty).Trim().Length <= RentalValues.ExportReferenceMaxLength)
            .WithMessage($"Der Bezug der Übergabe darf höchstens {RentalValues.ExportReferenceMaxLength} Zeichen lang sein.");
    }
}

public sealed class ConfirmRentProjectBookingsHandler(
    IRentHistoryRepository runs,
    RentalSettings settings,
    IDateTimeProvider clock,
    ICurrentUser currentUser)
    : ICommandHandler<ConfirmRentProjectBookings>
{
    public async Task<Result> Handle(ConfirmRentProjectBookings command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var access = RentalPermissions.EnsurePermission(currentUser, RentalPermissions.Administrator);
        if (access.IsFailed)
        {
            return access;
        }

        var keys = RentProjectBookingRules.DistinctKeys(command.ExportKeys ?? []);
        var firstDate = settings.ProjectBooking.FirstDate;
        var accepted = (await runs.ListForExportAsync(keys, cancellationToken))
            .Where(RentProjectBookingRules.IsDeliverable)
            .ToList();
        var found = accepted
            .SelectMany(run => run.Entries)
            .Where(entry => RentProjectBookingRules.IsDue(entry.Kind, entry.TaskDateFrom, entry.CreatedAt, firstDate))
            .Select(entry => entry.ExportKey)
            .ToHashSet();
        var missing = keys.Where(key => !found.Contains(key)).ToList();
        if (missing.Count > 0)
        {
            return Result.Fail(RentProjectBookingMapping.UnknownKeys(missing));
        }

        try
        {
            foreach (var run in accepted)
            {
                run.MarkExported(keys, command.ExternalReference ?? string.Empty, clock.UtcNow);
            }
        }
        catch (DomainException exception)
        {
            return Result.Fail(RentalErrors.FromException(exception));
        }

        return Result.Ok();
    }
}
