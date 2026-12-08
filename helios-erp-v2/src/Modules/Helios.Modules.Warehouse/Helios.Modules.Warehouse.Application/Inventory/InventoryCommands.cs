using FluentResults;
using FluentValidation;
using Helios.Modules.Warehouse.Application.Bookings;
using Helios.Modules.Warehouse.Application.Common;
using Helios.Modules.Warehouse.Application.Common.Bookings;
using Helios.Modules.Warehouse.Application.Common.Ports;
using Helios.Modules.Warehouse.Domain.Inventory;
using Helios.Modules.Warehouse.Domain.Locations;
using Helios.Modules.Warehouse.Domain.Rules;
using Helios.Modules.Warehouse.Domain.Stock;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Warehouse.Application.Inventory;

// Befehle der Maske «Lager Inventur» (Entwurf «Lager» 8.4 «L5», R-L40 bis R-L45). Recht
// `warehouse.inventory.edit`; ein Nicht-Administrator mit Bereich ändert nur Läufe seines Bereichs. Jeder Befehl
// speichert einmal (Befehlsklammer); die Versionsmarke ändert sich erst dabei, der Aufrufer lädt den Lauf neu.
// Ein Lauf aus dem Altsystem ist Historie (Reg. C-088): nur «Bezeichnung ändern» nimmt ihn an, alle anderen
// Befehle lehnen mit der Regel `warehouse.inventory.history_read_only` ab.

// ---------------------------------------------------------------------------
// Neu
// ---------------------------------------------------------------------------

/// <summary>
/// Neuer Inventurlauf (R-L40): Status 1 «erfasst», Datum heute, Bereich des Benutzers. Das Original legte den
/// Lauf mit Status 0 und Datum 1.1.1900 an (F-L20).
/// </summary>
/// <param name="Name">«Inventarlauf Bezeichnung» (Pflicht).</param>
public sealed record CreateInventoryRun(string Name) : ICommand<Guid>;

/// <summary>Prüft den Befehl.</summary>
public sealed class CreateInventoryRunValidator : AbstractValidator<CreateInventoryRun>
{
    /// <summary>Regeln.</summary>
    public CreateInventoryRunValidator() =>
        RuleFor(command => command.Name)
            .Must(InventoryNames.IsValid)
            .WithMessage(InventoryNames.Message);
}

/// <summary>Legt den Lauf mit der nächsten «Inventar ID» an (Zähler <c>inventory-number</c>).</summary>
public sealed class CreateInventoryRunHandler(
    IInventoryRunRepository runs,
    IWarehouseCounter counter,
    IWarehouseNames names,
    ICurrentUser currentUser,
    IDateTimeProvider clock)
    : ICommandHandler<CreateInventoryRun, Guid>
{
    /// <inheritdoc />
    public async Task<Result<Guid>> Handle(CreateInventoryRun command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var permission = WarehousePermissions.EnsurePermission(currentUser, WarehousePermissions.InventoryEdit);
        if (permission.IsFailed)
        {
            return permission;
        }

        // Vor dem Zähler: eine ungültige Bezeichnung verbraucht keine Nummer.
        if (!InventoryNames.IsValid(command.Name))
        {
            return Result.Fail(WarehouseErrors.Rule(WarehouseRuleNames.InventoryNameRequired, InventoryNames.Message));
        }

        Guid? departmentId = null;
        if (names.IsAvailable && currentUser.Id is { } userId && userId.Value != Guid.Empty)
        {
            departmentId = await names.GetUserDepartmentIdAsync(userId.Value, cancellationToken).ConfigureAwait(false);
        }

        var number = await counter.NextInventoryNumberAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var run = InventoryRun.Create(InventoryRunId.New(), number, command.Name, clock.Today, departmentId, currentUser.Id?.Value);
            runs.Add(run);
            return Result.Ok(run.Id.Value);
        }
        catch (DomainException exception)
        {
            return Result.Fail(WarehouseErrors.FromException(exception));
        }
    }
}

/// <summary>Bezeichnung eines Laufs (R-L40, R-L45).</summary>
internal static class InventoryNames
{
    /// <summary>Meldung.</summary>
    public const string Message = "Die Bezeichnung ist Pflicht und hat höchstens 200 Zeichen.";

    /// <summary>Nicht leer und höchstens <see cref="WarehouseValues.InventoryNameMaxLength"/> Zeichen (getrimmt).</summary>
    public static bool IsValid(string? name) =>
        (name ?? string.Empty).Trim().Length is > 0 and <= WarehouseValues.InventoryNameMaxLength;
}

// ---------------------------------------------------------------------------
// Bezeichnung ändern
// ---------------------------------------------------------------------------

/// <summary>«Bezeichnung ändern»: jederzeit, auch nach dem Verbuchen (R-L45).</summary>
/// <param name="Id">Der Lauf.</param>
/// <param name="ExpectedVersion">Versionsmarke beim Lesen.</param>
/// <param name="Name">Neue Bezeichnung.</param>
public sealed record RenameInventoryRun(Guid Id, uint ExpectedVersion, string Name) : ICommand;

/// <summary>Prüft den Befehl.</summary>
public sealed class RenameInventoryRunValidator : AbstractValidator<RenameInventoryRun>
{
    /// <summary>Regeln.</summary>
    public RenameInventoryRunValidator()
    {
        RuleFor(command => command.Id).NotEmpty();
        RuleFor(command => command.Name)
            .Must(InventoryNames.IsValid)
            .WithMessage(InventoryNames.Message);
    }
}

/// <summary>Ändert die Bezeichnung.</summary>
public sealed class RenameInventoryRunHandler(
    IInventoryRunRepository runs,
    IWarehouseNames names,
    ICurrentUser currentUser)
    : ICommandHandler<RenameInventoryRun>
{
    /// <inheritdoc />
    public async Task<Result> Handle(RenameInventoryRun command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var loaded = await InventorySupport
            .LoadAsync(runs, names, currentUser, WarehousePermissions.InventoryEdit, command.Id, cancellationToken)
            .ConfigureAwait(false);
        if (loaded.IsFailed)
        {
            return loaded.ToResult();
        }

        var run = loaded.Value.Run;
        if (run.Version != command.ExpectedVersion)
        {
            return Result.Fail(InventorySupport.Changed());
        }

        try
        {
            run.Rename(command.Name);
            InventorySupport.MarkChanged(runs, run);
            return Result.Ok();
        }
        catch (DomainException exception)
        {
            return Result.Fail(WarehouseErrors.FromException(exception));
        }
    }
}

// ---------------------------------------------------------------------------
// Zählung erfassen und löschen
// ---------------------------------------------------------------------------

/// <summary>
/// «Zählung erfassen» (R-L41, neu A-L12): eine Zählung von Hand, solange der Lauf nicht verbucht ist. Ort ist
/// ein Fach, Container oder Liftvan in einem Lagerhaus des Bereichs des Laufs.
/// </summary>
/// <param name="RunId">Der Lauf.</param>
/// <param name="LocationId">Gezählter Ort.</param>
/// <param name="ItemId">Gezählter Artikel.</param>
/// <param name="Quantity">Gezählte Menge ab 0.</param>
/// <param name="SerialNumber">Seriennummer; je Lauf einmal.</param>
public sealed record AddInventoryCount(Guid RunId, Guid LocationId, Guid ItemId, decimal Quantity, string? SerialNumber) : ICommand<Guid>;

/// <summary>Prüft den Befehl.</summary>
public sealed class AddInventoryCountValidator : AbstractValidator<AddInventoryCount>
{
    /// <summary>Regeln.</summary>
    public AddInventoryCountValidator()
    {
        RuleFor(command => command.RunId).NotEmpty();
        RuleFor(command => command.LocationId).NotEmpty().WithMessage("Bitte einen Lagerort wählen.");
        RuleFor(command => command.ItemId).NotEmpty().WithMessage("Bitte einen Artikel wählen.");
        RuleFor(command => command.Quantity)
            .Must(quantity => quantity >= 0m && quantity <= WarehouseValues.MaxQuantity && WarehouseValues.HasValidScale(quantity))
            .WithMessage("Die Menge ist eine Zahl ab 0 mit höchstens zwei Nachkommastellen.");
        RuleFor(command => command.SerialNumber).MaximumLength(WarehouseValues.SerialNumberMaxLength);
    }
}

/// <summary>Fügt die Zählung mit Herkunft «von Hand» und dem Benutzer der Sitzung an.</summary>
public sealed class AddInventoryCountHandler(
    IInventoryRunRepository runs,
    IWarehouseTreeReader trees,
    IWarehouseItemCatalog items,
    IWarehouseNames names,
    ICurrentUser currentUser,
    IDateTimeProvider clock)
    : ICommandHandler<AddInventoryCount, Guid>
{
    /// <inheritdoc />
    public async Task<Result<Guid>> Handle(AddInventoryCount command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var loaded = await InventorySupport
            .LoadAsync(runs, names, currentUser, WarehousePermissions.InventoryEdit, command.RunId, cancellationToken)
            .ConfigureAwait(false);
        if (loaded.IsFailed)
        {
            return loaded.ToResult();
        }

        var run = loaded.Value.Run;
        var added = await InventoryCounting
            .AddAsync(
                run,
                [new InventoryCountInput(command.LocationId, command.ItemId, command.Quantity, command.SerialNumber)],
                currentUser.Id?.Value,
                InventoryCountOrigin.Hand,
                trees,
                items,
                clock,
                cancellationToken)
            .ConfigureAwait(false);
        if (added.IsFailed)
        {
            return added.ToResult();
        }

        InventorySupport.MarkChanged(runs, run);
        return Result.Ok(added.Value[0]);
    }
}

/// <summary>Löscht eine Zählung im Status 1 (R-L41).</summary>
/// <param name="RunId">Der Lauf.</param>
/// <param name="CountId">Die Zählung.</param>
public sealed record RemoveInventoryCount(Guid RunId, Guid CountId) : ICommand;

/// <summary>Prüft den Befehl.</summary>
public sealed class RemoveInventoryCountValidator : AbstractValidator<RemoveInventoryCount>
{
    /// <summary>Regeln.</summary>
    public RemoveInventoryCountValidator()
    {
        RuleFor(command => command.RunId).NotEmpty();
        RuleFor(command => command.CountId).NotEmpty();
    }
}

/// <summary>Entfernt die Zählung aus dem Lauf.</summary>
public sealed class RemoveInventoryCountHandler(
    IInventoryRunRepository runs,
    IWarehouseNames names,
    ICurrentUser currentUser)
    : ICommandHandler<RemoveInventoryCount>
{
    /// <inheritdoc />
    public async Task<Result> Handle(RemoveInventoryCount command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var loaded = await InventorySupport
            .LoadAsync(runs, names, currentUser, WarehousePermissions.InventoryEdit, command.RunId, cancellationToken)
            .ConfigureAwait(false);
        if (loaded.IsFailed)
        {
            return loaded.ToResult();
        }

        var run = loaded.Value.Run;
        if (InventorySupport.IsHistory(run))
        {
            return Result.Fail(InventorySupport.History());
        }

        try
        {
            run.RemoveCount(command.CountId);
            InventorySupport.MarkChanged(runs, run);
            return Result.Ok();
        }
        catch (DomainException exception)
        {
            return Result.Fail(WarehouseErrors.FromException(exception));
        }
    }
}

// ---------------------------------------------------------------------------
// Komprimieren
// ---------------------------------------------------------------------------

/// <summary>
/// «Inventardaten komprimieren» (R-L42): Zählungen im Status 1 je Ort und Artikel summiert in Inventurzeilen;
/// wiederholbar, solange der Lauf nicht verbucht ist (im Original nur einmal, F-L23).
/// </summary>
/// <param name="Id">Der Lauf.</param>
/// <param name="ExpectedVersion">Versionsmarke beim Lesen.</param>
public sealed record CompressInventoryRun(Guid Id, uint ExpectedVersion) : ICommand;

/// <summary>Prüft den Befehl.</summary>
public sealed class CompressInventoryRunValidator : AbstractValidator<CompressInventoryRun>
{
    /// <summary>Regeln.</summary>
    public CompressInventoryRunValidator() => RuleFor(command => command.Id).NotEmpty();
}

/// <summary>Komprimiert den Lauf.</summary>
public sealed class CompressInventoryRunHandler(
    IInventoryRunRepository runs,
    IWarehouseNames names,
    ICurrentUser currentUser)
    : ICommandHandler<CompressInventoryRun>
{
    /// <inheritdoc />
    public async Task<Result> Handle(CompressInventoryRun command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var loaded = await InventorySupport
            .LoadAsync(runs, names, currentUser, WarehousePermissions.InventoryEdit, command.Id, cancellationToken)
            .ConfigureAwait(false);
        if (loaded.IsFailed)
        {
            return loaded.ToResult();
        }

        var run = loaded.Value.Run;
        if (InventorySupport.IsHistory(run))
        {
            return Result.Fail(InventorySupport.History());
        }

        if (run.Version != command.ExpectedVersion)
        {
            return Result.Fail(InventorySupport.Changed());
        }

        try
        {
            run.Compress();
            InventorySupport.MarkChanged(runs, run);
            return Result.Ok();
        }
        catch (DomainException exception)
        {
            return Result.Fail(WarehouseErrors.FromException(exception));
        }
    }
}

// ---------------------------------------------------------------------------
// Verbuchen («Speichern»)
// ---------------------------------------------------------------------------

/// <summary>Eine Zeile des Vergleichs mit ihrer Korrektur.</summary>
/// <param name="LocationId">Ort der Zeile.</param>
/// <param name="ItemId">Artikel der Zeile.</param>
/// <param name="CorrectedQuantity">«Effektive Lagermenge (Korrektur)»; leer = keine Korrektur, 0 ist zulässig (F-L19).</param>
/// <param name="ExpectedSystemQuantity">
/// «Menge an Lager», wie die Maske sie anzeigt. Ist sie gesetzt und weicht der heutige Bestand ab, wird nichts
/// verbucht (Konflikt): die Korrektur stützt sich auf einen Bestand, den es so nicht mehr gibt.
/// </param>
/// <param name="ExpectedCountedQuantity">
/// «Menge Inventar», wie die Maske sie anzeigt (0 bei «nicht gezählt»). Ist sie gesetzt und weicht die gezählte Menge
/// der Zeile ab, wird nichts verbucht (Konflikt): Jemand hat inzwischen Zählungen erfasst und erneut komprimiert,
/// was die Versionsmarke des Laufs nicht anzeigt.
/// </param>
public sealed record InventoryCorrectionInput(
    Guid LocationId,
    Guid ItemId,
    decimal? CorrectedQuantity,
    decimal? ExpectedSystemQuantity = null,
    decimal? ExpectedCountedQuantity = null);

/// <summary>
/// «Speichern» (R-L44): verbucht im Status 2 alle Zeilen mit gesetzter Korrektur in einem Vorgang und einer
/// Speicherung (im Original Zeile für Zeile, der Lauf nach der ersten Zeile im Status 3, F-L24). Die Zeilennummern
/// im Ergebnis (<see cref="BookingIssue.LineNumber"/>) sind die Stellen in <paramref name="Corrections"/>, ab 1.
/// Eine Ablehnung ausserhalb des Ergebnisses nennt die Zeile mit Stelle, Artikel und Lagerort.
/// </summary>
/// <param name="Id">Der Lauf.</param>
/// <param name="ExpectedVersion">Versionsmarke beim Lesen.</param>
/// <param name="Corrections">Die Zeilen des Vergleichs (höchstens 2000); Zeilen ohne Korrektur werden übergangen.</param>
public sealed record BookInventoryCorrections(Guid Id, uint ExpectedVersion, IReadOnlyList<InventoryCorrectionInput> Corrections)
    : ICommand<StockBookingResult>;

/// <summary>Prüft die Form der Anfrage.</summary>
public sealed class BookInventoryCorrectionsValidator : AbstractValidator<BookInventoryCorrections>
{
    /// <summary>Regeln.</summary>
    public BookInventoryCorrectionsValidator()
    {
        RuleFor(command => command.Id).NotEmpty();
        RuleFor(command => command.Corrections)
            .NotNull()
            .Must(rows => rows is { Count: <= InventoryLimits.MaxCorrections })
            .WithMessage($"Eine Verbuchung hat höchstens {InventoryLimits.MaxCorrections} Zeilen.");
        When(command => command.Corrections is not null, () =>
            RuleForEach(command => command.Corrections).NotNull().ChildRules(row =>
            {
                row.RuleFor(input => input.LocationId).NotEmpty();
                row.RuleFor(input => input.ItemId).NotEmpty();
                row.RuleFor(input => input.CorrectedQuantity)
                    .Must(BookInventoryCorrectionsHandler.IsQuantity)
                    .WithMessage(BookInventoryCorrectionsHandler.QuantityMessage);
            }));
    }
}

/// <summary>
/// Verbucht die Korrekturen über <see cref="IStockBookingService"/> (Herkunft «Inventur», Valuta = Datum der
/// Inventur, Bezug auf den Lauf, ohne Prüfung des Sichtbereichs: der Lauf ist geprüft).
/// </summary>
/// <remarks>
/// <para>
/// Der Vergleich wird beim Verbuchen neu gelesen; die Differenz gilt gegen den heutigen Bestand. Auslagerungen und
/// Einlagerungen sind je eigene Buchungen (ein Reiter je Buchung) in Teilen zu
/// <see cref="BookingLimits.MaxLines"/> Zeilen. Lehnt der Buchungsweg eine Zeile ab oder scheitert ein Teil, werden
/// alle ungespeicherten Änderungen des Lagers verworfen: Es wird alles verbucht oder nichts. War noch nichts
/// angewendet, kommen die Fehler je Zeile als Ergebnis zurück (<see cref="StockBookingResult.Issues"/>); stand
/// schon etwas zum Speichern an, scheitert der Befehl, damit seine Klammer sicher nichts speichert.
/// </para>
/// <para>
/// Erst wenn alle Bewegungen stehen, erhält der Lauf seine Änderungen: Zeilen für «nicht gezählt» mit Korrektur,
/// je Zeile die festgehaltenen Mengen und die Bewegung, Status 3 für Zeilen, ihre Zählungen und den Lauf. Zeilen
/// ohne Korrektur bleiben im Status 2.
/// </para>
/// </remarks>
public sealed class BookInventoryCorrectionsHandler(
    IInventoryRunRepository runs,
    IWarehouseTreeReader trees,
    IStockRepository stock,
    IStockBookingService bookings,
    IStockBookingSession session,
    IWarehouseItemCatalog items,
    IWarehouseNames names,
    ICurrentUser currentUser)
    : ICommandHandler<BookInventoryCorrections, StockBookingResult>
{
    /// <summary>Meldung zu einer ungültigen Korrektur.</summary>
    public const string QuantityMessage = "Die effektive Lagermenge ist eine Menge ab 0 mit höchstens zwei Nachkommastellen.";

    private static readonly (BookingMode Mode, StockMovementKind Kind)[] _passes =
    [
        (BookingMode.Remove, StockMovementKind.Outbound),
        (BookingMode.Store, StockMovementKind.Inbound),
    ];

    /// <summary>Leer oder eine Menge ab 0 mit höchstens zwei Nachkommastellen.</summary>
    public static bool IsQuantity(decimal? value) =>
        value is not { } quantity || (quantity >= 0m && quantity <= WarehouseValues.MaxQuantity && WarehouseValues.HasValidScale(quantity));

    /// <inheritdoc />
    public async Task<Result<StockBookingResult>> Handle(BookInventoryCorrections command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var loaded = await InventorySupport
            .LoadAsync(runs, names, currentUser, WarehousePermissions.InventoryEdit, command.Id, cancellationToken)
            .ConfigureAwait(false);
        if (loaded.IsFailed)
        {
            return loaded.ToResult();
        }

        var run = loaded.Value.Run;
        if (InventorySupport.IsHistory(run))
        {
            return Result.Fail(InventorySupport.History());
        }

        if (run.Version != command.ExpectedVersion)
        {
            return Result.Fail(InventorySupport.Changed());
        }

        // Dieselben Regeln wie InventoryRun.MarkBooked, hier vor der ersten Bewegung.
        if (StateRule(run) is { } state)
        {
            return Result.Fail(state);
        }

        IReadOnlyList<InventoryCorrectionInput> corrections = command.Corrections ?? [];
        if (corrections.Count > InventoryLimits.MaxCorrections)
        {
            return Result.Fail(WarehouseErrors.Rule(
                InventoryRuleNames.TooManyRows,
                $"Eine Verbuchung hat höchstens {InventoryLimits.MaxCorrections} Zeilen."));
        }

        if (!corrections.Any(input => input is { CorrectedQuantity: not null }))
        {
            return Result.Fail(WarehouseErrors.Rule(
                WarehouseRuleNames.InventoryNothingToBook,
                "Ohne gesetzte Korrektur gibt es nichts zu verbuchen."));
        }

        var tree = await trees.LoadAsync(cancellationToken).ConfigureAwait(false);
        var comparison = await InventorySupport.CompareAsync(run, tree, stock, cancellationToken).ConfigureAwait(false);
        var (planned, rejection) = Plan(corrections, comparison);
        if (rejection is not null)
        {
            // Der Artikel wird nur für die Meldung gelesen: Stelle, Artikel und Lagerort nennen die Zeile.
            var itemsById = await InventorySupport.ItemsAsync(items, [rejection.ItemId], cancellationToken).ConfigureAwait(false);
            return Result.Fail(rejection.Error(InventorySupport.RowLabel(
                rejection.Number,
                InventorySupport.ItemName(itemsById, rejection.ItemId),
                InventorySupport.PathOf(tree, rejection.LocationId))));
        }

        var movementIds = new Dictionary<int, Guid>();
        var warnings = new List<string>();
        var bookingId = Guid.Empty;
        var applied = false;
        foreach (var (mode, kind) in _passes)
        {
            foreach (var chunk in planned.Where(row => row.Plan?.Kind == kind).Chunk(BookingLimits.MaxLines))
            {
                var request = new StockBookingRequest(
                    Guid.CreateVersion7(),
                    mode,
                    run.InventoryDate,
                    IsReturn: false,
                    chunk.Select(row => Line(mode, row)).ToList(),
                    run.Id.Value,
                    SkipScopeCheck: true);
                var booked = await bookings
                    .BookAsync(request, StockMovementOrigin.Inventory, currentUser.Id?.Value, cancellationToken)
                    .ConfigureAwait(false);
                if (booked.IsFailed || booked.Value.Issues.Count > 0)
                {
                    // Alles oder nichts: Was frühere Teile (oder der Buchungsweg selbst) angewendet, aber noch
                    // nicht gespeichert haben, wird verworfen.
                    var discarded = session.DiscardUnsavedChanges();
                    if (booked.IsFailed)
                    {
                        return Result.Fail<StockBookingResult>(booked.Errors);
                    }

                    if (!applied && discarded == 0)
                    {
                        // Nichts war angewendet: Die Fehler je Zeile gehen als Ergebnis an die Maske.
                        return Result.Ok(new StockBookingResult(Guid.Empty, 0, booked.Value.Issues, [], true, []));
                    }

                    // Es stand schon etwas zum Speichern an. Ein erfolgreiches Ergebnis liesse die Klammer des
                    // Befehls speichern, was nach dem Verwerfen noch im Kontext stünde; ein gescheiterter Befehl
                    // speichert nie. Die Fehler nennen darum selbst Stelle, Artikel und Lagerort.
                    return Result.Fail<StockBookingResult>(
                        await RefusedAsync(booked.Value.Issues, planned, tree, cancellationToken).ConfigureAwait(false));
                }

                if (booked.Value.MovementIds.Count != chunk.Length)
                {
                    throw new InvalidOperationException("Die Buchung der Inventurkorrekturen ergab nicht je Zeile eine Bewegung.");
                }

                // Die Bewegungen kommen in Zeilenfolge zurück; die Zeilennummern eines Teils steigen.
                for (var index = 0; index < chunk.Length; index++)
                {
                    movementIds[chunk[index].Number] = booked.Value.MovementIds[index];
                }

                warnings.AddRange(booked.Value.Warnings);
                bookingId = bookingId == Guid.Empty ? request.BookingId : bookingId;
                applied = true;
            }
        }

        try
        {
            var lineBookings = new List<InventoryLineBooking>(planned.Count);
            foreach (var row in planned)
            {
                var lineId = row.Entry.Row.LineId ?? run.AddUncountedLine(row.Entry.Row.LocationId, row.Entry.Row.ItemId).Id;
                lineBookings.Add(new InventoryLineBooking(
                    lineId,
                    row.Entry.Row.System,
                    row.Corrected,
                    row.Plan?.Kind,
                    movementIds.TryGetValue(row.Number, out var movementId) ? StockMovementId.From(movementId) : null));
            }

            run.MarkBooked(lineBookings);
            InventorySupport.MarkChanged(runs, run);
        }
        catch (DomainException exception)
        {
            session.DiscardUnsavedChanges();
            return Result.Fail(WarehouseErrors.FromException(exception));
        }

        return Result.Ok(new StockBookingResult(
            bookingId,
            movementIds.Count,
            [],
            warnings,
            true,
            movementIds.OrderBy(entry => entry.Key).Select(entry => entry.Value).ToList()));
    }

    /// <summary>Die Fehler je Zeile des Buchungswegs als Fehler des Befehls, je mit der Bezeichnung der Zeile.</summary>
    private async Task<List<IError>> RefusedAsync(
        IReadOnlyList<BookingIssue> issues,
        IReadOnlyList<PlannedCorrection> planned,
        LocationTree tree,
        CancellationToken cancellationToken)
    {
        var rows = planned.ToDictionary(row => row.Number);
        var itemsById = await InventorySupport
            .ItemsAsync(
                items,
                issues.Select(issue => rows.GetValueOrDefault(issue.LineNumber)?.Entry.Row.ItemId).OfType<Guid>().Distinct(),
                cancellationToken)
            .ConfigureAwait(false);
        var errors = new List<IError>(issues.Count);
        foreach (var issue in issues)
        {
            var message = rows.TryGetValue(issue.LineNumber, out var row)
                ? $"{InventorySupport.RowLabel(row.Number, InventorySupport.ItemName(itemsById, row.Entry.Row.ItemId), InventorySupport.PathOf(tree, row.Entry.Row.LocationId))}: {issue.Message}"
                : issue.Message;
            errors.Add(WarehouseErrors.Rule(issue.Rule, message));
        }

        return errors;
    }

    private static BusinessRuleError? StateRule(InventoryRun run)
    {
        if (run.IsClosed)
        {
            return WarehouseErrors.Rule(WarehouseRuleNames.InventoryClosed, "Die Inventur ist schon verbucht.");
        }

        if (run.Status != InventoryStatus.Compressed)
        {
            return WarehouseErrors.Rule(WarehouseRuleNames.InventoryNotCompressed, "Die Inventur ist noch nicht komprimiert.");
        }

        return run.Counts.Any(count => count.IsCompressible)
            ? WarehouseErrors.Rule(
                WarehouseRuleNames.InventoryUncompressedCounts,
                "Es bestehen noch nicht komprimierte Zählungen; bitte zuerst komprimieren.")
            : null;
    }

    /// <summary>
    /// Ordnet jede gesetzte Korrektur ihrer Zeile des Vergleichs zu und rechnet die Bewegung (R-L44). Die erste
    /// Korrektur, die sich nicht verbuchen lässt, kommt als <see cref="Rejection"/> zurück; dann ist nichts geplant.
    /// </summary>
    private static (IReadOnlyList<PlannedCorrection> Planned, Rejection? Rejection) Plan(
        IReadOnlyList<InventoryCorrectionInput> corrections,
        IReadOnlyList<ComparisonEntry> comparison)
    {
        var byKey = new Dictionary<(StorageLocationId Location, Guid Item), ComparisonEntry>();
        foreach (var entry in comparison)
        {
            byKey.TryAdd((entry.Row.LocationId, entry.Row.ItemId), entry);
        }

        var planned = new List<PlannedCorrection>();
        var seen = new HashSet<(StorageLocationId Location, Guid Item)>();
        for (var index = 0; index < corrections.Count; index++)
        {
            var number = index + 1;
            if (corrections[index] is not { } input)
            {
                continue;
            }

            var key = (Location: StorageLocationId.From(input.LocationId), Item: input.ItemId);
            (IReadOnlyList<PlannedCorrection> Planned, Rejection? Rejection) Reject(Func<string, IError> error) =>
                ([], new Rejection(number, key.Location, key.Item, error));

            if (!seen.Add(key))
            {
                return Reject(row => WarehouseErrors.Rule(
                    InventoryRuleNames.CorrectionDuplicate,
                    $"{row}: Ort und Artikel kommen mehrfach vor."));
            }

            if (input.CorrectedQuantity is not { } corrected)
            {
                // Leer = keine Korrektur; die Zeile bleibt im Status 2.
                continue;
            }

            if (!byKey.TryGetValue(key, out var entry) || entry.IsBooked)
            {
                return Reject(row => WarehouseErrors.Rule(
                    WarehouseRuleNames.InventoryLineNotFound,
                    $"{row}: Zu Ort und Artikel gibt es keine offene Zeile im Vergleich. Bitte aktualisieren."));
            }

            if (!entry.IsUsable)
            {
                return Reject(row => WarehouseErrors.Rule(
                    InventoryRuleNames.LocationInvalid,
                    $"{row}: Der Ort liegt nicht mehr in einem Lagerhaus des Bereichs dieser Inventur; eine Korrektur ist dort nicht möglich."));
            }

            if (input.ExpectedCountedQuantity is { } counted && counted != entry.Row.Counted)
            {
                return Reject(InventorySupport.CountChanged);
            }

            if (input.ExpectedSystemQuantity is { } expected && expected != entry.Row.System)
            {
                return Reject(InventorySupport.StockChanged);
            }

            try
            {
                var plans = InventoryCorrection.Plan([(entry.Row, (decimal?)corrected)]);
                planned.Add(new PlannedCorrection(number, entry, corrected, plans.Count > 0 ? plans[0] : null));
            }
            catch (DomainException exception)
            {
                return Reject(row => InventorySupport.FromException(exception, row));
            }
        }

        return (planned, null);
    }

    private static StockBookingLineInput Line(BookingMode mode, PlannedCorrection row)
    {
        var plan = row.Plan!;
        var remove = mode == BookingMode.Remove;
        return new StockBookingLineInput(
            row.Number,
            plan.ItemId,
            plan.Quantity,
            remove ? plan.LocationId.Value : null,
            remove ? null : plan.LocationId.Value,
            remove ? InventoryTexts.RemoveCorrection : InventoryTexts.StoreCorrection,
            null,
            null,
            null);
    }

    /// <summary>Eine gesetzte Korrektur: Stelle in der Anfrage, Zeile des Vergleichs, Menge und – bei einer Differenz – die Bewegung.</summary>
    private sealed record PlannedCorrection(int Number, ComparisonEntry Entry, decimal Corrected, CorrectionPlan? Plan);

    /// <summary>
    /// Eine Korrektur, die sich nicht verbuchen lässt: Stelle in der Anfrage, Ort und Artikel; <paramref name="Error"/>
    /// baut den Fehler aus der Bezeichnung der Zeile (<see cref="InventorySupport.RowLabel"/>).
    /// </summary>
    private sealed record Rejection(int Number, StorageLocationId LocationId, Guid ItemId, Func<string, IError> Error);
}
