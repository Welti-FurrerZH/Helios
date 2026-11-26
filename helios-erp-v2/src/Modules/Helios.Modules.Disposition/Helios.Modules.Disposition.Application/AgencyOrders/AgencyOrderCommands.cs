using FluentResults;
using FluentValidation;
using Helios.Modules.Disposition.Application.Common;
using Helios.Modules.Disposition.Application.Common.Ports;
using Helios.Modules.Disposition.Domain.AgencyOrders;
using Helios.Shared.Application.Abstractions;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Disposition.Application.AgencyOrders;

// ---------------------------------------------------------------------------
// Maske «Agentur Bestellung», Befehle und PDF (Entwurf Disposition 5.5 und 8.5)
// ---------------------------------------------------------------------------

/// <summary>
/// «Speichern»: Bemerkungen und Kästchen der Arbeitspapiere; legt die Bestellung an, falls sie noch
/// nicht besteht. Verlangt <c>disposition.agencyorders.edit</c>.
/// </summary>
/// <param name="AgencyId">Die Agentur.</param>
/// <param name="Date">Der Tag.</param>
/// <param name="DepartmentId">Der Dispositionsbereich.</param>
/// <param name="Version">Versionsmarke der gespeicherten Bestellung; leer, solange keine besteht.</param>
/// <param name="Remarks">«Bemerkungen» (formatierter Text); er wird geprüft.</param>
/// <param name="IncludedTaskIds">Die Etappen, deren Arbeitspapiere mitgesendet werden.</param>
public sealed record SaveAgencyOrder(
    Guid AgencyId,
    DateOnly Date,
    Guid DepartmentId,
    uint? Version,
    string Remarks,
    IReadOnlyList<Guid> IncludedTaskIds) : ICommand<Guid>;

public sealed class SaveAgencyOrderValidator : AbstractValidator<SaveAgencyOrder>
{
    public SaveAgencyOrderValidator()
    {
        RuleFor(command => command.AgencyId).NotEmpty();
        RuleFor(command => command.Date).NotEqual(default(DateOnly)).WithMessage("Bitte ein Datum wählen.");
        RuleFor(command => command.DepartmentId).NotEmpty().WithMessage("Bitte einen Bereich wählen.");
        RuleFor(command => command.Remarks)
            .MaximumLength(AgencyOrder.RemarksMaxLength)
            .WithMessage($"Die Bemerkungen sind länger als {AgencyOrder.RemarksMaxLength} Zeichen.");
        RuleFor(command => command.IncludedTaskIds)
            .Must(ids => ids is null || ids.Count <= AgencyOrder.MaxPapers)
            .WithMessage($"Höchstens {AgencyOrder.MaxPapers} Arbeitspapiere.");
    }
}

public sealed class SaveAgencyOrderHandler(
    AgencyOrderDayLoader loader,
    IAgencyOrderRepository orders,
    IDispositionResourceDirectory directory,
    IDispositionNames names,
    ICurrentUser currentUser)
    : ICommandHandler<SaveAgencyOrder, Guid>
{
    public async Task<Result<Guid>> Handle(SaveAgencyOrder command, CancellationToken cancellationToken)
    {
        var access = await AgencyOrderSupport.EnsureAccessAsync(currentUser, names, DispositionPermissions.AgencyOrdersEdit, command.DepartmentId, cancellationToken);
        if (access.IsFailed)
        {
            return access;
        }

        var agencies = await directory.ListAgenciesAsync(null, cancellationToken);
        if (agencies.All(agency => agency.Id != command.AgencyId))
        {
            return Result.Fail<Guid>(AgencyOrderSupport.AgencyNotFound(command.AgencyId));
        }

        var day = await loader.LoadAsync(command.Date, command.DepartmentId, cancellationToken);
        if (day.IsFailed)
        {
            return Result.Fail<Guid>(day.Errors);
        }

        var lines = day.Value.LinesOf(command.AgencyId);
        var order = await orders.FindAsync(command.AgencyId, command.Date, command.DepartmentId, cancellationToken);
        if (!AgencyOrderSupport.VersionMatches(command.Version, order?.Version))
        {
            return Result.Fail<Guid>(AgencyOrderSupport.ChangedByAnotherUser());
        }

        if (order is null && lines.Count == 0)
        {
            return Result.Fail<Guid>(AgencyOrderSupport.Rule(AgencyOrderSupport.NoResourcesRule, AgencyOrderSupport.NoResourcesMessage));
        }

        var tasks = AgencyOrderDay.TasksOf(lines);
        var included = (command.IncludedTaskIds ?? []).ToHashSet();
        if (included.Except(tasks.Select(task => task.TaskId)).Any())
        {
            return Result.Fail<Guid>(AgencyOrderSupport.Rule(
                AgencyOrderSupport.UnknownPaperRule,
                "Ein angekreuztes Arbeitspapier gehört zu keiner Etappe dieser Bestellung. Bitte neu laden."));
        }

        try
        {
            if (order is null)
            {
                order = AgencyOrder.Create(AgencyOrderId.New(), command.AgencyId, command.Date, command.DepartmentId);
                await orders.AddAsync(order, cancellationToken);
            }

            order.ChangeRemarks(command.Remarks);
            order.SetPapers(tasks.Select(task => new AgencyOrderPaperData(task.OrderId, task.TaskId, task.Label, included.Contains(task.TaskId))));
        }
        catch (BusinessRuleViolationException exception)
        {
            return Result.Fail<Guid>(BusinessRuleError.FromException(exception));
        }

        orders.Update(order);
        return Result.Ok(order.Id.Value);
    }
}

/// <summary>
/// «PDF anzeigen»: das Bestell-PDF nach R-41 aus dem gespeicherten Stand der Bemerkungen und den
/// heutigen Zuteilungen, ohne Statuswechsel. Verlangt <c>disposition.agencyorders.view</c>.
/// </summary>
public sealed record BuildAgencyOrderPdf(Guid AgencyId, DateOnly Date, Guid DepartmentId) : IQuery<AgencyOrderPdf>;

public sealed class BuildAgencyOrderPdfValidator : AbstractValidator<BuildAgencyOrderPdf>
{
    public BuildAgencyOrderPdfValidator()
    {
        RuleFor(query => query.AgencyId).NotEmpty();
        RuleFor(query => query.Date).NotEqual(default(DateOnly)).WithMessage("Bitte ein Datum wählen.");
        RuleFor(query => query.DepartmentId).NotEmpty().WithMessage("Bitte einen Bereich wählen.");
    }
}

public sealed class BuildAgencyOrderPdfHandler(
    AgencyOrderDayLoader loader,
    IAgencyOrderRepository orders,
    IDispositionResourceDirectory directory,
    IDispositionNames names,
    AgencyOrderPdfBuilder pdfBuilder,
    ICurrentUser currentUser)
    : IQueryHandler<BuildAgencyOrderPdf, AgencyOrderPdf>
{
    public async Task<Result<AgencyOrderPdf>> Handle(BuildAgencyOrderPdf query, CancellationToken cancellationToken)
    {
        var access = await AgencyOrderSupport.EnsureAccessAsync(currentUser, names, DispositionPermissions.AgencyOrdersView, query.DepartmentId, cancellationToken);
        if (access.IsFailed)
        {
            return access;
        }

        var contact = await directory.GetAgencyContactAsync(query.AgencyId, cancellationToken);
        if (contact is null)
        {
            return Result.Fail<AgencyOrderPdf>(AgencyOrderSupport.AgencyNotFound(query.AgencyId));
        }

        var day = await loader.LoadAsync(query.Date, query.DepartmentId, cancellationToken);
        if (day.IsFailed)
        {
            return Result.Fail<AgencyOrderPdf>(day.Errors);
        }

        var lines = day.Value.LinesOf(query.AgencyId);
        if (lines.Count == 0)
        {
            return Result.Fail<AgencyOrderPdf>(AgencyOrderSupport.Rule(AgencyOrderSupport.NoResourcesRule, AgencyOrderSupport.NoResourcesMessage));
        }

        var saved = (await orders.ListByDayAsync(query.Date, query.DepartmentId, cancellationToken))
            .FirstOrDefault(order => order.AgencyId == query.AgencyId);
        var clerk = await pdfBuilder.GetClerkAsync(cancellationToken);
        return await pdfBuilder.BuildAsync(contact, query.Date, query.DepartmentId, lines, saved?.Remarks, clerk, cancellationToken);
    }
}

/// <summary>
/// «E-Mail senden» (Entwurf 5.5): (a) prüfen (R-44) und lesen; (b) Bestell-PDF bilden und je
/// angekreuztem Arbeitspapier Auftragsschein und Lieferschein der Etappe über den Port des Auftrags
/// holen; (c) Mail über <see cref="IMailSender"/> an den Empfänger der Agentur, Text aus dem Mail-Text
/// der Agentur (R-42); (d) Status 54 und «Versendet am …» bzw. Status 9 und «Fehler: …» (R-43);
/// (e) als letzter Schritt die Nachmeldung an den Auftrag: die bestellten Zuteilungen tragen die
/// Bestellung (Vertrag S-2). Verlangt <c>disposition.agencyorders.edit</c>.
/// </summary>
/// <remarks>
/// Scheitert der Versand, gelingt der Befehl trotzdem: So wird der Fehlerstatus gespeichert (das
/// Original verlor ihn bei einem Hochkomma in der Meldung, F-08). Das Ergebnis nennt den Status.
/// Vor (b) und (c) liegen keine eigenen Änderungen offen (Vertrag S-1): Eine noch nicht gespeicherte
/// Bestellung entsteht erst in (d).
/// </remarks>
/// <param name="AgencyId">Die Agentur.</param>
/// <param name="Date">Der Tag.</param>
/// <param name="DepartmentId">Der Dispositionsbereich.</param>
/// <param name="Version">Versionsmarke der gespeicherten Bestellung; leer, solange keine besteht.</param>
public sealed record SendAgencyOrder(Guid AgencyId, DateOnly Date, Guid DepartmentId, uint? Version) : ICommand<AgencyOrderSent>;

public sealed class SendAgencyOrderValidator : AbstractValidator<SendAgencyOrder>
{
    public SendAgencyOrderValidator()
    {
        RuleFor(command => command.AgencyId).NotEmpty();
        RuleFor(command => command.Date).NotEqual(default(DateOnly)).WithMessage("Bitte ein Datum wählen.");
        RuleFor(command => command.DepartmentId).NotEmpty().WithMessage("Bitte einen Bereich wählen.");
    }
}

public sealed class SendAgencyOrderHandler(
    AgencyOrderDayLoader loader,
    IAgencyOrderRepository orders,
    IDispositionResourceDirectory directory,
    IDispositionNames names,
    IDispositionAgencyAssignments assignments,
    AgencyOrderPdfBuilder pdfBuilder,
    IMailSender mailSender,
    AgencyOrderMailSettings settings,
    IDateTimeProvider clock,
    ICurrentUser currentUser)
    : ICommandHandler<SendAgencyOrder, AgencyOrderSent>
{
    private static readonly (DispoPaperKind Kind, string Name)[] _paperKinds =
    [
        (DispoPaperKind.OrderSlip, "Auftragsschein"),
        (DispoPaperKind.DeliveryNote, "Lieferschein"),
    ];

    public async Task<Result<AgencyOrderSent>> Handle(SendAgencyOrder command, CancellationToken cancellationToken)
    {
        // (a) Prüfen und lesen.
        var access = await AgencyOrderSupport.EnsureAccessAsync(currentUser, names, DispositionPermissions.AgencyOrdersEdit, command.DepartmentId, cancellationToken);
        if (access.IsFailed)
        {
            return access;
        }

        var contact = await directory.GetAgencyContactAsync(command.AgencyId, cancellationToken);
        if (contact is null)
        {
            return Result.Fail<AgencyOrderSent>(AgencyOrderSupport.AgencyNotFound(command.AgencyId));
        }

        var recipients = contact.Recipients
            .Select(entry => (entry ?? string.Empty).Trim())
            .Where(entry => entry.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        if (recipients.Count == 0)
        {
            return Result.Fail<AgencyOrderSent>(AgencyOrderSupport.Rule(AgencyOrderSupport.NoRecipientRule, AgencyOrderSupport.NoRecipientMessage));
        }

        var day = await loader.LoadAsync(command.Date, command.DepartmentId, cancellationToken);
        if (day.IsFailed)
        {
            return Result.Fail<AgencyOrderSent>(day.Errors);
        }

        var lines = day.Value.LinesOf(command.AgencyId);
        if (lines.Count == 0)
        {
            return Result.Fail<AgencyOrderSent>(AgencyOrderSupport.Rule(AgencyOrderSupport.NoResourcesRule, AgencyOrderSupport.NoResourcesMessage));
        }

        var order = await orders.FindAsync(command.AgencyId, command.Date, command.DepartmentId, cancellationToken);
        if (!AgencyOrderSupport.VersionMatches(command.Version, order?.Version))
        {
            return Result.Fail<AgencyOrderSent>(AgencyOrderSupport.ChangedByAnotherUser());
        }

        var clerk = await pdfBuilder.GetClerkAsync(cancellationToken);
        var body = AgencyOrderMailComposer.Body(contact.MailText, clerk.Name);
        if (body.Unresolved.Count > 0)
        {
            return Result.Fail<AgencyOrderSent>(AgencyOrderSupport.Rule(
                AgencyOrderSupport.PlaceholdersRule,
                $"Der Mail-Text der Agentur enthält Platzhalter, die sich nicht ersetzen lassen: {AgencyOrderMailComposer.Tokens(body.Unresolved)}. " +
                $"Bekannt ist nur [[{AgencyOrderMailComposer.ClerkPlaceholder}]] (Maske «Agentur Kontakt»)."));
        }

        // (b) Bestell-PDF und Arbeitspapiere.
        var pdf = await pdfBuilder.BuildAsync(contact, command.Date, command.DepartmentId, lines, order?.Remarks, clerk, cancellationToken);
        if (pdf.IsFailed)
        {
            return Result.Fail<AgencyOrderSent>(pdf.Errors);
        }

        var warnings = new List<string>(pdf.Value.Warnings);
        if (body.UsedFallback)
        {
            warnings.Add("Die Agentur hat keinen Mail-Text; die Mail trägt nur den Hinweis auf das PDF.");
        }

        var attachments = new List<MailAttachment>
        {
            new(pdf.Value.FileName, AgencyOrderMailComposer.PdfContentType, pdf.Value.Content),
        };
        var tasks = AgencyOrderDay.TasksOf(lines);
        var included = order is null
            ? []
            : order.Papers.Where(paper => paper.IsIncluded).Select(paper => paper.TaskId).ToHashSet();
        foreach (var task in tasks.Where(task => included.Contains(task.TaskId)))
        {
            foreach (var (kind, name) in _paperKinds)
            {
                var paper = await assignments.BuildPaperAsync(task.OrderId, task.TaskId, kind, cancellationToken);
                if (paper.IsFailed)
                {
                    warnings.Add($"{name} zu {task.Label} liegt nicht bei: {FirstMessage(paper.Errors)}");
                    continue;
                }

                attachments.Add(new MailAttachment(paper.Value.FileName, AgencyOrderMailComposer.PdfContentType, paper.Value.Content));
            }
        }

        // (c) Mail: Empfänger und Text aus den Stammdaten der Agentur.
        var sender = AgencyOrderMailComposer.Sender(settings, clerk.User?.Email);
        var message = new MailMessage(
            sender.From,
            sender.ReplyTo,
            recipients,
            AgencyOrderMailComposer.Subject(settings.CompanyName, command.Date),
            body.Html,
            attachments);
        var sent = await mailSender.SendAsync(message, cancellationToken);

        // (d) Eigene Änderungen: Bestellung anlegen, falls nötig, und den Versuch vermerken.
        if (order is null)
        {
            order = AgencyOrder.Create(AgencyOrderId.New(), command.AgencyId, command.Date, command.DepartmentId);
            order.SetPapers(tasks.Select(task => new AgencyOrderPaperData(task.OrderId, task.TaskId, task.Label, IsIncluded: false)));
            await orders.AddAsync(order, cancellationToken);
        }

        if (sent.IsFailed)
        {
            order.MarkFailed(FirstMessage(sent.Errors));
            orders.Update(order);
            return Result.Ok(new AgencyOrderSent(order.Id.Value, order.Status, order.SendNote, warnings));
        }

        order.MarkSent(clock.NowInSwitzerland, currentUser.Id is { } userId ? userId.Value : (Guid?)null);
        orders.Update(order);

        // (e) Nachmeldung als letzter Schritt (S-2): Scheitert sie, gilt der Versand trotzdem.
        var linked = await assignments.LinkAsync(lines.Select(line => line.Entry.Assignment.Id).Distinct().ToList(), order.Id.Value, cancellationToken);
        if (linked.IsFailed)
        {
            warnings.Add("Die Zuteilungen liessen sich nicht mit der Bestellung verknüpfen; der Versand gilt trotzdem.");
        }

        return Result.Ok(new AgencyOrderSent(order.Id.Value, order.Status, order.SendNote, warnings));
    }

    private static string FirstMessage(IReadOnlyList<IError> errors) =>
        errors.Count > 0 && !string.IsNullOrWhiteSpace(errors[0].Message) ? errors[0].Message : "unbekannter Fehler";
}
