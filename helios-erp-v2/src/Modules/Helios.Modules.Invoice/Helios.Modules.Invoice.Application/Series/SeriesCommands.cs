using FluentResults;
using FluentValidation;
using Helios.Modules.Invoice.Application.Common;
using Helios.Modules.Invoice.Application.Common.Ports;
using Helios.Modules.Invoice.Application.Invoices;
using Helios.Modules.Invoice.Domain.Invoices;
using Helios.Modules.Invoice.Domain.Series;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Exceptions;
using Microsoft.Extensions.Logging;

namespace Helios.Modules.Invoice.Application.Series;

// ---------------------------------------------------------------------------
// Serienfakturierung: Befehle (Entwurf «Rechnung» 4.15, 5.9, 8.4)
// ---------------------------------------------------------------------------

/// <summary>
/// «Speichern»: speichert die angekreuzten Rechnungen des Vorschlags als Entwürfe, jede für sich
/// (R-84). Scheitert eine Rechnung, werden die anderen trotzdem gespeichert; das Ergebnis nennt je
/// Rechnung Erfolg oder Grund. Der Befehl ist wiederholbar: Was der Lauf schon gespeichert hat,
/// entsteht kein zweites Mal – auch nicht nach einem Abbruch mitten im Lauf.
/// </summary>
/// <param name="RunId">Bestehender Lauf; leer = offener Lauf dieses Dossiers und Periodenendes oder ein neuer.</param>
/// <param name="ExpectedVersion">Versionsmarke des gelesenen Laufs.</param>
/// <param name="ResponsibleUserId">Sachbearbeiter; leer = der angemeldete Benutzer.</param>
/// <param name="ConfirmAdvanceBilling">
/// Reg. C-093: Das Periodenende darf mehr als 12 Monate in der Zukunft liegen. Die Bestätigung gilt nur
/// für diesen Aufruf, auch in einem schon gespeicherten Lauf.
/// </param>
public sealed record SaveSeriesRun(
    Guid? RunId,
    uint? ExpectedVersion,
    Guid DossierId,
    DateOnly PeriodEndDate,
    Guid VatCodeId,
    Guid? ResponsibleUserId,
    IReadOnlyList<SeriesInvoiceInput> Invoices,
    bool ConfirmAdvanceBilling = false) : ICommand<SeriesRunResultDto>;

/// <summary>
/// «Rechnung wurde definitiv erstellt. Rechnung wird transferiert.»: schliesst jede gespeicherte
/// Rechnung des Laufs einzeln ab (R-85). Erneutes Abschliessen nimmt nur die noch offenen.
/// </summary>
public sealed record FinalizeSeriesRun(Guid RunId, uint? ExpectedVersion) : ICommand<SeriesRunResultDto>;

/// <summary>
/// Sammelmail (Entwurf 5.9): mailt jede definitive Rechnung des Laufs, deren Auftrag eine Versandart
/// «Mail» trägt, einzeln mit ihrem PDF. Bereits gemailte werden übersprungen, ausser mit <paramref name="Force"/>.
/// </summary>
public sealed record SendSeriesMails(Guid RunId, bool Force) : ICommand<SeriesMailResultDto>;

/// <summary>
/// Nach dem Sammeldruck (<see cref="GetSeriesPdf"/>): hält im Journal jeder gedruckten Rechnung
/// «gedruckt» fest (Entwurf 5.9), mit derselben Regel wie beim Druck einer einzelnen Rechnung. Der
/// Controller sendet den Befehl nach einem gelungenen PDF; scheitert er, bleibt das PDF gültig.
/// </summary>
/// <param name="Sort">Reihenfolge des PDF: Sie bestimmt, welche Rechnungen in welchem Teil stehen.</param>
/// <param name="Part">Der ausgegebene Teil (ab 1): nur dessen Rechnungen erhalten den Eintrag.</param>
/// <param name="InvoiceIds">
/// Die Rechnungen des ausgegebenen PDF (<see cref="SeriesPdfPart.InvoiceIds"/>): Vermerkt wird genau,
/// was gedruckt wurde, auch wenn sich die Auswahl seither geändert hat; nur Rechnungen dieses Laufs.
/// Ohne Angabe gilt die Auswahl des Teils (Befund serie/B6).
/// </param>
/// <returns>Anzahl der neuen Einträge.</returns>
public sealed record RecordSeriesPrinted(
    Guid RunId,
    SeriesPrintKind Kind,
    SeriesPrintSort Sort = SeriesPrintSort.Number,
    int Part = 1,
    IReadOnlyList<Guid>? InvoiceIds = null) : ICommand<int>;

public sealed class SaveSeriesRunValidator : AbstractValidator<SaveSeriesRun>
{
    public SaveSeriesRunValidator()
    {
        RuleFor(command => command.DossierId).NotEmpty().WithMessage("Bitte ein Dossier wählen.");
        RuleFor(command => command.VatCodeId).NotEmpty().WithMessage("Bitte die MwSt. wählen.");
        RuleFor(command => command.PeriodEndDate)
            .NotEmpty().WithMessage("Bitte das Periodenende eingeben.")
            .LessThanOrEqualTo(AdvanceBilling.MaxPlausibleDate).WithMessage(AdvanceBilling.PeriodEndImplausibleMessage);
        RuleFor(command => command.Invoices)
            .NotNull()
            .Must(invoices => invoices is null || invoices.Count <= SeriesRules.MaxInvoicesPerCall)
            .WithMessage($"Höchstens {SeriesRules.MaxInvoicesPerCall} Rechnungen je Aufruf.");
        RuleForEach(command => command.Invoices).ChildRules(invoice =>
        {
            invoice.RuleFor(entry => entry.OrderId).NotEmpty();
            invoice.RuleFor(entry => entry.AdvanceAmount).GreaterThanOrEqualTo(0m).WithMessage("Das Akonto darf nicht negativ sein.");
            invoice.RuleFor(entry => entry.Lines)
                .Must(lines => lines is null || lines.Count <= SeriesRules.MaxLinesPerInvoice)
                .WithMessage($"Höchstens {SeriesRules.MaxLinesPerInvoice} Positionen je Rechnung.")
                .Must(SeriesLineDates.FromPlausible).WithMessage(AdvanceBilling.DateFromImplausibleMessage)
                .Must(SeriesLineDates.ToPlausible).WithMessage(AdvanceBilling.DateToImplausibleMessage);
        });
    }
}

public sealed class SaveSeriesRunHandler(
    IInvoiceSeriesRunRepository runs,
    SeriesProposalBuilder builder,
    ISeriesInvoiceActions actions,
    ISeriesRunCheckpoint checkpoint,
    IInvoiceRentSource rent,
    ICurrentUser currentUser,
    ILogger<SaveSeriesRunHandler> logger)
    : ICommandHandler<SaveSeriesRun, SeriesRunResultDto>
{
    public const string SavedMessage = "gespeichert";
    public const string AlreadySavedMessage = "bereits gespeichert";
    public const string AlreadyFinalMessage = "bereits definitiv";
    public const string NotProcessedMessage = "Nicht verarbeitet: Der Lauf wurde angehalten. Bitte erneut speichern.";
    public const string TechnicalMessage = "Die Rechnung konnte wegen eines technischen Fehlers nicht gespeichert werden.";

    public async Task<Result<SeriesRunResultDto>> Handle(SaveSeriesRun command, CancellationToken cancellationToken)
    {
        // Auch das Recht der Rechnung, bevor ein Lauf entsteht: sonst entstünde ein Lauf, in dem jede Rechnung scheitert (Befund ablauf/B8).
        var allowed = SeriesAccess.EnsureCanSave(currentUser, rent);
        if (allowed.IsFailed)
        {
            return Result.Fail<SeriesRunResultDto>(allowed.Errors);
        }

        // R-84: nur angekreuzte Rechnungen; je Auftrag höchstens eine.
        var selected = (command.Invoices ?? []).Where(invoice => invoice.IsSelected).DistinctBy(invoice => invoice.OrderId).ToList();
        if (selected.Count == 0)
        {
            return Result.Fail<SeriesRunResultDto>(SeriesErrors.NothingSelected());
        }

        var found = await FindRunAsync(command, cancellationToken);
        if (found.IsFailed)
        {
            return Result.Fail<SeriesRunResultDto>(found.Errors);
        }

        // Der Vorschlag wird jetzt neu aus dem Mietkonto gelesen: Gespeichert wird nur, was noch offen ist.
        // Dabei prüft er die Grenze der Vorausfakturierung (Reg. C-093), bevor ein Lauf entsteht.
        var built = await builder.BuildAsync(
            new SeriesRequest(command.DossierId, command.PeriodEndDate, command.VatCodeId, command.ResponsibleUserId ?? found.Value?.ResponsibleUserId, command.ConfirmAdvanceBilling),
            selected,
            [.. selected.Select(invoice => invoice.OrderId)],
            null,
            cancellationToken);
        if (built.IsFailed)
        {
            return Result.Fail<SeriesRunResultDto>(built.Errors);
        }

        if (built.Value.Dossier.IsLocked)
        {
            return Result.Fail<SeriesRunResultDto>(SeriesErrors.DossierLocked());
        }

        InvoiceSeriesRun run;
        try
        {
            run = found.Value ?? InvoiceSeriesRun.Create(InvoiceSeriesRunId.New(), command.DossierId, command.PeriodEndDate, command.VatCodeId, built.Value.ResponsibleUserId);
        }
        catch (DomainException exception)
        {
            return Result.Fail<SeriesRunResultDto>(BusinessRuleError.FromException(exception));
        }

        if (found.Value is null)
        {
            await runs.AddAsync(run, cancellationToken);
            var created = await checkpoint.CommitAsync(cancellationToken);
            if (created.IsFailed)
            {
                return Result.Fail<SeriesRunResultDto>(created.Errors);
            }
        }

        var builtByOrder = built.Value.Invoices.ToDictionary(invoice => invoice.Dto.OrderId);
        var results = new List<SeriesItemResultDto>();
        var halted = false;
        foreach (var input in selected)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var proposal = builtByOrder.GetValueOrDefault(input.OrderId);
            if (halted)
            {
                results.Add(new SeriesItemResultDto(input.OrderId, proposal?.Dto.OrderNumber ?? 0, null, null, SeriesRules.ItemState.Proposed, false, NotProcessedMessage, []));
                continue;
            }

            (var result, run) = await SaveOneAsync(run, input.OrderId, proposal, cancellationToken);

            // Nach jeder Rechnung steht der Stand des Laufs in der Datenbank (R-84).
            var committed = await checkpoint.CommitAsync(cancellationToken);
            if (committed.IsFailed)
            {
                // Was bis hierher gespeichert ist, bleibt; der Lauf lässt sich fortsetzen, ohne etwas doppelt zu erzeugen.
                logger.LogError("Serienlauf {RunId}: Der Stand nach Auftrag {OrderId} liess sich nicht festschreiben.", run.Id.Value, input.OrderId);
                halted = true;
                result = result with { Succeeded = false, Message = committed.Errors[0].Message };
            }

            results.Add(result);
        }

        // Reg. C-093 (Nachprüfung VF, offen 6): Wer mit Bestätigung über die Grenze der Vorausfakturierung hinaus
        // verrechnet, steht im Protokoll – je Aufruf, sobald dabei eine Rechnung gespeichert wurde.
        var savedNow = results.Count(entry => entry.Succeeded && entry.Message == SavedMessage);
        if (built.Value.ConfirmedAdvanceThrough is { } through && savedNow > 0)
        {
            logger.LogInformation(
                "Serienlauf {RunId}: Vorausfakturierung über {Months} Monate bestätigt von Benutzer {UserId}: Dossier {DossierId}, Periodenende {PeriodEnd}, verrechnet bis {Through}, {Count} Rechnung(en) gespeichert.",
                run.Id.Value,
                AdvanceBilling.MaxMonthsAhead,
                currentUser.Id?.Value,
                command.DossierId,
                AdvanceBilling.Date(command.PeriodEndDate),
                AdvanceBilling.Date(through),
                savedNow);
        }

        return Result.Ok(new SeriesRunResultDto(run.Id.Value, run.Version, (int)run.State, results));
    }

    private async Task<Result<InvoiceSeriesRun?>> FindRunAsync(SaveSeriesRun command, CancellationToken ct)
    {
        InvoiceSeriesRun? run;
        if (command.RunId is { } runId)
        {
            run = await runs.GetByIdAsync(InvoiceSeriesRunId.From(runId), ct);
            if (run is null)
            {
                return Result.Fail<InvoiceSeriesRun?>(SeriesErrors.RunNotFound(runId));
            }

            if (run.DossierId != command.DossierId || run.PeriodEndDate != command.PeriodEndDate)
            {
                return Result.Fail<InvoiceSeriesRun?>(SeriesErrors.RunMismatch());
            }

            if (command.ExpectedVersion is { } expected && expected != run.Version)
            {
                return Result.Fail<InvoiceSeriesRun?>(SeriesErrors.RunChanged());
            }
        }
        else
        {
            run = await runs.FindOpenAsync(command.DossierId, command.PeriodEndDate, ct);
        }

        return run is { State: InvoiceSeriesRunState.Finalized }
            ? Result.Fail<InvoiceSeriesRun?>(SeriesErrors.RunFinalized())
            : Result.Ok(run);
    }

    /// <summary>
    /// Eine Rechnung des Laufs. Die Id der Rechnung steht in der Zeile des Laufs, bevor gespeichert wird:
    /// Bricht der Lauf zwischen dem Speichern der Rechnung und dem Vermerk ab, findet die Fortsetzung die
    /// Rechnung unter dieser Id und legt keine zweite an.
    /// </summary>
    private async Task<(SeriesItemResultDto Result, InvoiceSeriesRun Run)> SaveOneAsync(InvoiceSeriesRun run, Guid orderId, SeriesBuiltInvoice? proposal, CancellationToken ct)
    {
        var orderNumber = proposal?.Dto.OrderNumber ?? 0;
        var item = run.Items.FirstOrDefault(entry => entry.OrderId == orderId);
        if (item?.InvoiceId is { } knownId && await actions.LoadAsync(knownId, ct) is { } existing)
        {
            var isDraft = existing.Status == InvoiceStatus.Draft;
            var state = isDraft ? InvoiceSeriesItemState.Saved : InvoiceSeriesItemState.Finalized;
            run.SetItem(orderId, knownId, state, string.Empty);
            return (new SeriesItemResultDto(orderId, orderNumber, knownId, existing.Number, (int)state, true, isDraft ? AlreadySavedMessage : AlreadyFinalMessage, []), run);
        }

        if (proposal is null)
        {
            return (Fail(run, orderId, orderNumber, SeriesErrors.NoOpenRentItemsMessage), run);
        }

        if (proposal.Blocking.Count > 0)
        {
            return (Fail(run, orderId, orderNumber, string.Join(" ", proposal.Blocking)), run);
        }

        // R-86 unmittelbar vor dem Speichern: Der Vorschlag wurde zu Beginn des Laufs gelesen. Hat seither ein
        // gleichzeitiger Lauf oder eine Einzelrechnung eine dieser Perioden gespeichert, entsteht sie nicht doppelt.
        if (await builder.IsAnyPeriodBilledAsync(orderId, [.. proposal.SelectedLines.SelectMany(line => line.Periods ?? [])], ct))
        {
            return (Fail(run, orderId, orderNumber, SeriesErrors.PeriodsAlreadyBilledMessage), run);
        }

        // Eine gelöschte oder nie entstandene Rechnung der Zeile wird durch eine neue Id ersetzt.
        var invoiceId = Guid.CreateVersion7();
        run.SetItem(orderId, invoiceId, InvoiceSeriesItemState.Proposed, string.Empty);
        var noted = await checkpoint.CommitAsync(ct);
        if (noted.IsFailed)
        {
            return (new SeriesItemResultDto(orderId, orderNumber, null, null, SeriesRules.ItemState.Proposed, false, noted.Errors[0].Message, []), run);
        }

        Result<InvoiceSavedDto> saved;
        try
        {
            saved = await actions.SaveDraftAsync(new SeriesDraft(invoiceId, run.Id.Value, proposal.Header, proposal.SelectedLines), ct);
        }
        catch (DomainException exception)
        {
            saved = Result.Fail<InvoiceSavedDto>(BusinessRuleError.FromException(exception));
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogError(exception, "Serienlauf {RunId}: Die Rechnung für Auftrag {OrderId} liess sich nicht speichern.", run.Id.Value, orderId);
            saved = Result.Fail<InvoiceSavedDto>(TechnicalMessage);
        }

        if (saved.IsFailed)
        {
            // Die Transaktion der Rechnung verwirft bei einem Fehler alles, was der Datenbankkontext verfolgt – auch den
            // Lauf. Er wird neu gelesen, damit die Meldung und die weiteren Zeilen wieder gespeichert werden.
            run = await runs.GetByIdAsync(run.Id, ct) ?? run;
            return (Fail(run, orderId, orderNumber, string.Join(" ", saved.Errors.Select(error => error.Message).Distinct())), run);
        }

        run.SetItem(orderId, saved.Value.Id, InvoiceSeriesItemState.Saved, string.Empty);
        return (new SeriesItemResultDto(orderId, orderNumber, saved.Value.Id, null, SeriesRules.ItemState.Saved, true, SavedMessage, []), run);
    }

    private static SeriesItemResultDto Fail(InvoiceSeriesRun run, Guid orderId, int orderNumber, string message)
    {
        var text = SeriesRules.Shorten(message, InvoiceValues.SeriesMessageMaxLength);
        run.SetItem(orderId, null, InvoiceSeriesItemState.Failed, text);
        return new SeriesItemResultDto(orderId, orderNumber, null, null, SeriesRules.ItemState.Failed, false, text, []);
    }
}

public sealed class FinalizeSeriesRunHandler(
    IInvoiceSeriesRunRepository runs,
    ISeriesInvoiceActions actions,
    ISeriesRunCheckpoint checkpoint,
    IDateTimeProvider clock,
    ICurrentUser currentUser,
    ILogger<FinalizeSeriesRunHandler> logger)
    : ICommandHandler<FinalizeSeriesRun, SeriesRunResultDto>
{
    public const string FinalizedMessage = "definitiv";
    public const string MissingMessage = "Die Rechnung ist nicht mehr vorhanden.";
    public const string TechnicalMessage = "Die Rechnung konnte wegen eines technischen Fehlers nicht abgeschlossen werden.";

    public async Task<Result<SeriesRunResultDto>> Handle(FinalizeSeriesRun command, CancellationToken cancellationToken)
    {
        if (!SeriesAccess.CanEdit(currentUser))
        {
            return Result.Fail<SeriesRunResultDto>(ForbiddenError.MissingPermission(InvoicePermissions.SeriesEdit));
        }

        // Das Abschliessen geht durch den Dienst der Rechnung: ohne dessen Recht scheiterte jede Rechnung einzeln (Befund ablauf/B8).
        if (!SeriesAccess.CanSaveInvoices(currentUser))
        {
            return Result.Fail<SeriesRunResultDto>(SeriesErrors.InvoiceEditMissing());
        }

        var run = await runs.GetByIdAsync(InvoiceSeriesRunId.From(command.RunId), cancellationToken);
        if (run is null)
        {
            return Result.Fail<SeriesRunResultDto>(SeriesErrors.RunNotFound(command.RunId));
        }

        if (command.ExpectedVersion is { } expected && expected != run.Version)
        {
            return Result.Fail<SeriesRunResultDto>(SeriesErrors.RunChanged());
        }

        // Die Rechnungen des Laufs. Eine Zeile, deren Speichern scheiterte, trägt eine vorgemerkte Id ohne Rechnung.
        var withInvoice = new List<(InvoiceSeriesRunItem Item, InvoiceDto? Invoice)>();
        foreach (var item in run.Items)
        {
            if (item.InvoiceId is { } invoiceId)
            {
                var invoice = await actions.LoadAsync(invoiceId, cancellationToken);
                if (invoice is not null || item.State is InvoiceSeriesItemState.Saved or InvoiceSeriesItemState.Finalized)
                {
                    withInvoice.Add((item, invoice));
                }
            }
        }

        if (!withInvoice.Exists(entry => entry.Invoice is not null))
        {
            return Result.Fail<SeriesRunResultDto>(SeriesErrors.NothingSaved());
        }

        var results = new List<SeriesItemResultDto>();
        var drafts = new List<Guid>();
        var isOpen = run.State == InvoiceSeriesRunState.Open;
        foreach (var (item, invoice) in withInvoice)
        {
            cancellationToken.ThrowIfCancellationRequested();
            (var result, run) = await FinalizeOneAsync(run, item, invoice, isOpen, cancellationToken);
            if (result.State != SeriesRules.ItemState.Finalized && result.InvoiceId is { } stillDraft)
            {
                drafts.Add(stillDraft);
            }

            results.Add(result);

            // Jede Rechnung für sich: Ihr Ergebnis steht in der Datenbank, bevor die nächste beginnt (R-85).
            var committed = await checkpoint.CommitAsync(cancellationToken);
            if (committed.IsFailed)
            {
                logger.LogError("Serienlauf {RunId}: Der Stand nach Auftrag {OrderId} liess sich nicht festschreiben.", run.Id.Value, item.OrderId);
                return Result.Fail<SeriesRunResultDto>(committed.Errors);
            }
        }

        if (isOpen)
        {
            // Der Lauf ist abgeschlossen, wenn keine seiner Rechnungen mehr Entwurf ist.
            run.RefreshState(drafts, clock.UtcNow);
            var closed = await checkpoint.CommitAsync(cancellationToken);
            if (closed.IsFailed)
            {
                return Result.Fail<SeriesRunResultDto>(closed.Errors);
            }
        }

        return Result.Ok(new SeriesRunResultDto(run.Id.Value, run.Version, (int)run.State, results));
    }

    private async Task<(SeriesItemResultDto Result, InvoiceSeriesRun Run)> FinalizeOneAsync(
        InvoiceSeriesRun run,
        InvoiceSeriesRunItem item,
        InvoiceDto? invoice,
        bool isOpen,
        CancellationToken ct)
    {
        var invoiceId = item.InvoiceId!.Value;
        var orderNumber = invoice?.Lines.FirstOrDefault(line => line.OrderId == item.OrderId)?.OrderNumber ?? 0;
        if (invoice is null)
        {
            // Ohne Rechnung steht die Zeile dem Abschluss des Laufs nicht im Weg.
            Set(run, item.OrderId, null, InvoiceSeriesItemState.Failed, MissingMessage, isOpen);
            return (new SeriesItemResultDto(item.OrderId, orderNumber, null, null, SeriesRules.ItemState.Failed, false, MissingMessage, []), run);
        }

        if (invoice.Status != InvoiceStatus.Draft)
        {
            Set(run, item.OrderId, invoiceId, InvoiceSeriesItemState.Finalized, string.Empty, isOpen);
            return (new SeriesItemResultDto(item.OrderId, orderNumber, invoiceId, invoice.Number, SeriesRules.ItemState.Finalized, true, SaveSeriesRunHandler.AlreadyFinalMessage, []), run);
        }

        Result<InvoiceFinalizedDto> finalized;
        try
        {
            finalized = await actions.FinalizeAsync(invoiceId, ct);
        }
        catch (DomainException exception)
        {
            finalized = Result.Fail<InvoiceFinalizedDto>(BusinessRuleError.FromException(exception));
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogError(exception, "Serienlauf {RunId}: Die Rechnung {InvoiceId} liess sich nicht abschliessen.", run.Id.Value, invoiceId);
            finalized = Result.Fail<InvoiceFinalizedDto>(TechnicalMessage);
        }

        if (finalized.IsFailed)
        {
            var message = SeriesRules.Shorten(string.Join(" ", finalized.Errors.Select(error => error.Message).Distinct()), InvoiceValues.SeriesMessageMaxLength);

            // Wie beim Speichern: Die gescheiterte Transaktion der Rechnung hat den Kontext geleert; der Lauf wird neu gelesen.
            run = await runs.GetByIdAsync(run.Id, ct) ?? run;
            Set(run, item.OrderId, invoiceId, InvoiceSeriesItemState.Failed, message, isOpen);
            return (new SeriesItemResultDto(item.OrderId, orderNumber, invoiceId, null, SeriesRules.ItemState.Failed, false, message, []), run);
        }

        Set(run, item.OrderId, invoiceId, InvoiceSeriesItemState.Finalized, string.Empty, isOpen);
        return (new SeriesItemResultDto(item.OrderId, orderNumber, invoiceId, finalized.Value.Number, SeriesRules.ItemState.Finalized, true, FinalizedMessage, finalized.Value.Warnings), run);
    }

    /// <summary>Ein abgeschlossener Lauf wird nicht mehr geändert; das Ergebnis nennt den Stand trotzdem.</summary>
    private static void Set(InvoiceSeriesRun run, Guid orderId, Guid? invoiceId, InvoiceSeriesItemState state, string message, bool isOpen)
    {
        if (isOpen)
        {
            run.SetItem(orderId, invoiceId, state, message);
        }
    }
}

public sealed class RecordSeriesPrintedHandler(
    IInvoiceSeriesRunRepository runs,
    ISeriesInvoiceActions actions,
    ICurrentUser currentUser)
    : ICommandHandler<RecordSeriesPrinted, int>
{
    public async Task<Result<int>> Handle(RecordSeriesPrinted command, CancellationToken cancellationToken)
    {
        if (!SeriesAccess.CanView(currentUser))
        {
            return Result.Fail<int>(ForbiddenError.MissingPermission(InvoicePermissions.SeriesView));
        }

        // Der Eintrag geht durch den Befehl der Rechnung, der ihr Leserecht verlangt: ohne es nicht still scheitern.
        if (!SeriesAccess.CanPrintInvoices(currentUser))
        {
            return Result.Fail<int>(SeriesErrors.InvoiceViewMissing());
        }

        var run = await runs.GetByIdAsync(InvoiceSeriesRunId.From(command.RunId), cancellationToken);
        if (run is null)
        {
            return Result.Fail<int>(SeriesErrors.RunNotFound(command.RunId));
        }

        IReadOnlyList<Guid> printed;
        if (command.InvoiceIds is { } given)
        {
            // Genau die Rechnungen des ausgegebenen PDF, soweit sie zu diesem Lauf gehören (Befund serie/B6).
            var ofRun = run.Items.Where(item => item.InvoiceId is not null).Select(item => item.InvoiceId!.Value).ToHashSet();
            printed = [.. given.Where(ofRun.Contains).Distinct()];
        }
        else
        {
            // Dieselbe Auswahl wie das PDF, nur der ausgegebene Teil.
            var part = await SeriesPrintSelection.SelectPartAsync(run, command.Kind, command.Sort, command.Part, actions, cancellationToken);
            printed = [.. part.Invoices.Select(invoice => invoice.Id!.Value)];
        }

        // Jede Rechnung für sich: Ein Fehler hält die anderen nicht auf.
        var written = 0;
        foreach (var invoiceId in printed)
        {
            var recorded = await actions.RecordPrintedAsync(invoiceId, command.Kind == SeriesPrintKind.Copies, cancellationToken);
            if (recorded is { IsSuccess: true, Value: true })
            {
                written++;
            }
        }

        return Result.Ok(written);
    }
}

public sealed class SendSeriesMailsHandler(
    IInvoiceSeriesRunRepository runs,
    ISeriesInvoiceActions actions,
    ISeriesRunCheckpoint checkpoint,
    IInvoiceOrderGateway orders,
    InvoiceSettings settings,
    ICurrentUser currentUser,
    ILogger<SendSeriesMailsHandler> logger)
    : ICommandHandler<SendSeriesMails, SeriesMailResultDto>
{
    public const string TechnicalMessage = "Die Mail konnte wegen eines technischen Fehlers nicht gesendet werden.";

    private const int BatchSize = 200;

    public async Task<Result<SeriesMailResultDto>> Handle(SendSeriesMails command, CancellationToken cancellationToken)
    {
        if (!SeriesAccess.CanEdit(currentUser))
        {
            return Result.Fail<SeriesMailResultDto>(ForbiddenError.MissingPermission(InvoicePermissions.SeriesEdit));
        }

        // Die Sammelmail sendet Rechnungen wie der Dialog «Mailen» der Rechnung, und der verlangt deren Recht
        // (InvoiceMailCommands); sonst mailte die Serie, was die Maske «Rechnung» dem Benutzer verwehrt.
        if (!SeriesAccess.CanSaveInvoices(currentUser))
        {
            return Result.Fail<SeriesMailResultDto>(SeriesErrors.InvoiceEditMissing("mailen"));
        }

        var run = await runs.GetByIdAsync(InvoiceSeriesRunId.From(command.RunId), cancellationToken);
        if (run is null)
        {
            return Result.Fail<SeriesMailResultDto>(SeriesErrors.RunNotFound(command.RunId));
        }

        var finals = new List<(Guid OrderId, InvoiceDto Invoice)>();
        foreach (var item in run.Items)
        {
            if (item.InvoiceId is { } invoiceId && await actions.LoadAsync(invoiceId, cancellationToken) is { Status: InvoiceStatus.Final } invoice)
            {
                finals.Add((item.OrderId, invoice));
            }
        }

        if (finals.Count == 0)
        {
            return Result.Fail<SeriesMailResultDto>(SeriesErrors.NoFinalInvoice());
        }

        var deliveryTypes = new Dictionary<Guid, int>();
        foreach (var chunk in finals.Select(entry => entry.OrderId).Distinct().Chunk(BatchSize))
        {
            foreach (var header in await orders.GetOrderHeadersAsync(chunk, cancellationToken))
            {
                deliveryTypes[header.OrderId] = header.DeliveryTypeNumber;
            }
        }

        var items = new List<SeriesMailItemDto>();
        foreach (var (orderId, invoice) in finals.OrderBy(entry => entry.Invoice.Number ?? long.MaxValue))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var invoiceId = invoice.Id!.Value;
            SeriesMailItemDto Item(SeriesMailOutcome outcome, string message, IReadOnlyList<string> recipients) =>
                new(invoiceId, invoice.Number, invoice.Names.CustomerName, outcome, message, recipients);

            if (!settings.IsMailDeliveryType(deliveryTypes.GetValueOrDefault(orderId)))
            {
                items.Add(Item(SeriesMailOutcome.NotMailDelivery, "Die Versandart des Auftrags ist nicht «Mail».", []));
                continue;
            }

            if (!command.Force && await actions.WasMailedAsync(invoiceId, cancellationToken))
            {
                items.Add(Item(SeriesMailOutcome.AlreadyMailed, "Die Rechnung wurde bereits gemailt.", []));
                continue;
            }

            Result<SeriesMailDelivery> delivery;
            try
            {
                delivery = await actions.MailAsync(invoiceId, cancellationToken);
            }
            catch (DomainException exception)
            {
                delivery = Result.Fail<SeriesMailDelivery>(BusinessRuleError.FromException(exception));
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                logger.LogError(exception, "Serienlauf {RunId}: Die Rechnung {InvoiceId} liess sich nicht mailen.", run.Id.Value, invoiceId);
                delivery = Result.Fail<SeriesMailDelivery>(TechnicalMessage);
            }

            if (delivery.IsFailed)
            {
                items.Add(Item(SeriesMailOutcome.Failed, string.Join(" ", delivery.Errors.Select(error => error.Message).Distinct()), []));
                continue;
            }

            if (!delivery.Value.WasSent)
            {
                items.Add(Item(SeriesMailOutcome.NoAddress, "Der Empfänger hat keine E-Mail-Adresse.", []));
                continue;
            }

            // Der Eintrag «gemailt» im Journal steht fest, bevor die nächste Rechnung gemailt wird.
            var committed = await checkpoint.CommitAsync(cancellationToken);
            items.Add(committed.IsSuccess
                ? Item(SeriesMailOutcome.Sent, string.Empty, delivery.Value.Recipients)
                : Item(SeriesMailOutcome.Sent, "Gesendet; der Vermerk im Journal liess sich nicht speichern.", delivery.Value.Recipients));
        }

        return Result.Ok(new SeriesMailResultDto(
            items.Count(item => item.Outcome == SeriesMailOutcome.Sent),
            items.Count(item => item.Outcome is SeriesMailOutcome.NoAddress or SeriesMailOutcome.NotMailDelivery or SeriesMailOutcome.AlreadyMailed),
            items.Count(item => item.Outcome == SeriesMailOutcome.Failed),
            items));
    }
}
