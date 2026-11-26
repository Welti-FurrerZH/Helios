using FluentResults;
using FluentValidation;
using Helios.Modules.Order.Application.Orders;
using Helios.Modules.Order.Domain.Calculation;
using Helios.Modules.Order.Domain.Feedback;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Order.Application.Integration.Invoicing;

// Angebote der Rückmeldung an die Rechnung (Auftrag «Welle 7»; Entwurf Rückmeldung 6.6; Entwurf
// Rechnung 4.4 R-20). Ohne Route, nur über ISender, nur Anmeldung (Vertrag M-9), wiederholbar
// (Vertrag S-3), höchstens 200 Etappen je Aufruf. Die Abfrage summiert in der Datenbank über den
// Index der Ist-Zeilen nach Etappe; der Vorschlag der Rechnung bleibt ohne Nebenwirkung (berichtigt
// F-08: Das Original legt beim Vorschlag Rückmeldungen an).

/// <summary>Rückgemeldete Stunden einer Etappe je Funktion und Art der Ressource.</summary>
/// <param name="TaskId">Die Etappe.</param>
/// <param name="FunctionId">Funktion der Ist-Zeilen; leer, wenn keine erfasst ist (dann lässt sich kein Artikel ableiten).</param>
/// <param name="ResourceKind">Art der Ressource: 1 Mitarbeiter, 2 Fahrzeug, 3 Agenturmitarbeiter, 4 Agenturfahrzeug.</param>
/// <param name="RowCount">Anzahl Ist-Zeilen (eine je Ressource und Tag).</param>
/// <param name="Hours">Summe der Stunden.</param>
/// <param name="Kilometres">Summe der Kilometer.</param>
public sealed record ReportedHoursDto(Guid TaskId, Guid? FunctionId, int ResourceKind, int RowCount, decimal Hours, decimal Kilometres)
{
    /// <summary>
    /// Menge für die Position der Rechnung: die Anzahl Ist-Zeilen, wenn sich die Stunden ohne Rest
    /// auf zwei Stellen gleichmässig auf sie verteilen; sonst 1.
    /// </summary>
    public decimal Quantity => ReportedHoursRules.Split(RowCount, Hours).Quantity;

    /// <summary>Stunden je Einheit der Menge; <see cref="Quantity"/> × Stunden ergibt immer genau <see cref="Hours"/>.</summary>
    public decimal HoursPerUnit => ReportedHoursRules.Split(RowCount, Hours).HoursPerUnit;
}

/// <summary>Regeln der rückgemeldeten Stunden für die Rechnung; rein und getestet.</summary>
public static class ReportedHoursRules
{
    /// <summary>Stellen von Menge und Stunden (<c>decimal(10,2)</c>).</summary>
    public const int Decimals = 2;

    /// <summary>
    /// Teilt die Summe der Stunden in Menge und Stunden je Einheit, sodass das Produkt genau die
    /// Summe ergibt: «3 Mitarbeiter × 8.00 Std.», wenn die Summe (24.00) ohne Rest aufgeht; sonst
    /// «1 × Summe» (z. B. 25.00 Std. von drei Mitarbeitern), damit kein Rappen aus der Rundung
    /// entsteht. Ohne Ist-Zeilen ist die Menge 0.
    /// </summary>
    public static (decimal Quantity, decimal HoursPerUnit) Split(int rowCount, decimal hours)
    {
        if (rowCount <= 0)
        {
            return (0m, 0m);
        }

        if (rowCount == 1)
        {
            return (1m, hours);
        }

        var perUnit = Math.Round(hours / rowCount, Decimals, MidpointRounding.AwayFromZero);
        return perUnit * rowCount == hours ? (rowCount, perUnit) : (1m, hours);
    }

    /// <summary>
    /// Die Rückmeldung ist verrechnet (Status ab 35), aber keine ihrer Ist-Zeilen trägt eine Rechnung
    /// (uebernahme/B1). Im Nachbau steigt der Status nur mit einer Ist-Zeile an der Rechnung und fällt
    /// auf 30, sobald keine mehr daran hängt; so steht nur eine Rückmeldung da, die im Altsystem
    /// verrechnet wurde, vor dem Stichjahr oder ohne <c>intInvoiceID</c> (A-094). Ihre Ist-Zeilen sind
    /// nicht mehr offen, wie <c>POT.intStatus &lt; 35</c> im Original
    /// (<c>usp_INVOv2_GetInvoiceOrderList.sql:150</c>); sonst würden die Stunden ein zweites Mal verrechnet.
    /// </summary>
    public static bool IsSettledWithoutInvoice(OrderTaskReport report)
    {
        ArgumentNullException.ThrowIfNull(report);
        return report.Status >= OrderStatusRules.InvoiceCaptured
            && report.Resources.Where(row => !row.IsDeleted).All(row => row.InvoiceId is null);
    }
}

/// <summary>
/// Die rückgemeldeten Stunden und Kilometer dieser Etappen, gebündelt je Etappe, Funktion und Art der
/// Ressource: nur Ist-Zeilen ohne Rechnungsbezug und solche, die bereits an
/// <paramref name="ForInvoiceId"/> hängen, ohne die Ist-Zeilen einer Rückmeldung, die ohne Rechnungsbezug
/// verrechnet ist (<see cref="ReportedHoursRules.IsSettledWithoutInvoice"/>). Etappen ohne Rückmeldung
/// fehlen im Ergebnis (R-12: dann gelten die Auftragspositionen). Liest nur.
/// </summary>
public sealed record ListReportedHours(IReadOnlyList<Guid> TaskIds, Guid? ForInvoiceId) : IQuery<IReadOnlyList<ReportedHoursDto>>;

public sealed class ListReportedHoursValidator : AbstractValidator<ListReportedHours>
{
    public ListReportedHoursValidator() =>
        RuleFor(query => query.TaskIds).Must(OrderFollowUpSupport.IsIdList).WithMessage(OrderFollowUpSupport.IdListMessage);
}

public sealed class ListReportedHoursHandler(IOrderInvoicingStore store, ICurrentUser currentUser)
    : IQueryHandler<ListReportedHours, IReadOnlyList<ReportedHoursDto>>
{
    public async Task<Result<IReadOnlyList<ReportedHoursDto>>> Handle(ListReportedHours query, CancellationToken cancellationToken)
    {
        var signedIn = OrderSupport.EnsureSignedIn(currentUser);
        if (signedIn.IsFailed)
        {
            return signedIn;
        }

        var rows = await store.ListReportedHoursAsync(query.TaskIds.Distinct().ToList(), OrderSupport.NonEmpty(query.ForInvoiceId), cancellationToken);
        IReadOnlyList<ReportedHoursDto> result = rows
            .OrderBy(row => row.TaskId)
            .ThenBy(row => row.ResourceKind)
            .ThenBy(row => row.FunctionId)
            .Select(row => new ReportedHoursDto(row.TaskId, row.FunctionId, row.ResourceKind, row.RowCount, row.Hours, row.Kilometres))
            .ToList();
        return Result.Ok(result);
    }
}

/// <summary>Eine Funktion einer Etappe: Schlüssel, nach dem die Rechnung Ist-Zeilen verrechnet (<c>usp_INVO_SaveInvoice.sql:869-879</c>).</summary>
/// <param name="TaskId">Die Etappe.</param>
/// <param name="FunctionId">Funktion der Ist-Zeilen; leer für Ist-Zeilen ohne Funktion (nur übernommene).</param>
public sealed record ReportedFunctionRef(Guid TaskId, Guid? FunctionId);

/// <summary>Gemeinsame Prüfung der Listen von <see cref="ReportedFunctionRef"/>.</summary>
internal static class ReportedFunctionRefs
{
    public const string ListMessage = "Es sind höchstens 200 Funktionen je Aufruf zulässig, jede mit Etappe.";

    /// <summary>Leer (<c>null</c>) oder höchstens 200 Einträge, jeder mit Etappe.</summary>
    public static bool IsOptionalList(IReadOnlyList<ReportedFunctionRef>? functions) =>
        functions is null || (functions.Count <= OrderFollowUpSupport.MaxIds && functions.All(entry => entry is not null && entry.TaskId != Guid.Empty));

    /// <summary>Die Ist-Zeile gehört zu einer der genannten Funktionen; ohne Liste zu jeder.</summary>
    public static bool Matches(IReadOnlySet<ReportedFunctionRef>? functions, OrderTaskReportResource row) =>
        functions is null || functions.Contains(new ReportedFunctionRef(row.TaskId.Value, row.FunctionId));
}

/// <summary>
/// Kennzeichen «verrechnet» setzen: Die Ist-Zeilen dieser Etappen ohne Rechnungsbezug erhalten den
/// Bezug zu <paramref name="InvoiceId"/>; die Rückmeldungen mit Ist-Zeilen an dieser Rechnung steigen
/// auf <paramref name="Status"/> (35, 40 oder 45) und sind damit gesperrt (RF-45). Ist-Zeilen einer
/// anderen Rechnung bleiben, wie sie sind (Teilrechnung). Etappen ohne Rückmeldung bleiben ohne
/// Wirkung, ebenso eine Rückmeldung, die ohne Rechnungsbezug verrechnet ist
/// (<see cref="ReportedHoursRules.IsSettledWithoutInvoice"/>, uebernahme/B1).
/// </summary>
/// <remarks>
/// Mit <see cref="Functions"/> erhalten nur die Ist-Zeilen dieser Funktionen den Bezug, wie im Original
/// je Etappe und Funktion des Artikels (<c>usp_INVO_SaveInvoice.sql:858-883</c>). Ohne die Liste wären
/// auch Funktionen, deren Position der Benutzer aus der Rechnung entfernt hat, als verrechnet gesperrt.
/// Die Rechnung sendet die Liste immer; die Etappen müssen sie umfassen.
/// </remarks>
public sealed record MarkReportedHoursInvoiced(IReadOnlyList<Guid> TaskIds, Guid InvoiceId, int Status) : ICommand
{
    /// <summary>Nur die Ist-Zeilen dieser Funktionen; <c>null</c> = alle Ist-Zeilen der Etappen.</summary>
    public IReadOnlyList<ReportedFunctionRef>? Functions { get; init; }
}

public sealed class MarkReportedHoursInvoicedValidator : AbstractValidator<MarkReportedHoursInvoiced>
{
    public MarkReportedHoursInvoicedValidator()
    {
        RuleFor(command => command.TaskIds).Must(OrderFollowUpSupport.IsIdList).WithMessage(OrderFollowUpSupport.IdListMessage);
        RuleFor(command => command.InvoiceId).NotEmpty();
        RuleFor(command => command.Status)
            .Must(status => status is OrderStatusRules.InvoiceCaptured or OrderStatusRules.InvoiceClosed or OrderStatusRules.InvoiceTransferred)
            .WithMessage("Der Status einer Rechnung ist 35, 40 oder 45.");
        RuleFor(command => command.Functions).Must(ReportedFunctionRefs.IsOptionalList).WithMessage(ReportedFunctionRefs.ListMessage);
        RuleFor(command => command)
            .Must(command => command.Functions is null || command.TaskIds is null || command.Functions.All(entry => entry is null || command.TaskIds.Contains(entry.TaskId)))
            .WithMessage("Jede Funktion gehört zu einer der genannten Etappen.");
    }
}

public sealed class MarkReportedHoursInvoicedHandler(IOrderInvoicingStore store, ICurrentUser currentUser)
    : ICommandHandler<MarkReportedHoursInvoiced>
{
    public async Task<Result> Handle(MarkReportedHoursInvoiced command, CancellationToken cancellationToken)
    {
        var signedIn = OrderSupport.EnsureSignedIn(currentUser);
        if (signedIn.IsFailed)
        {
            return signedIn;
        }

        IReadOnlySet<ReportedFunctionRef>? functions = command.Functions is { } listed ? listed.ToHashSet() : null;
        var reports = await store.LoadReportsByTasksAsync(command.TaskIds.Distinct().ToList(), cancellationToken);
        try
        {
            // uebernahme/B1: Eine ohne Rechnungsbezug verrechnete Rückmeldung bleibt, wie sie ist.
            foreach (var report in reports.Where(entry => !entry.IsDeleted && !ReportedHoursRules.IsSettledWithoutInvoice(entry)))
            {
                var onInvoice = false;
                foreach (var row in report.Resources.Where(entry => !entry.IsDeleted))
                {
                    if (row.InvoiceId is null && ReportedFunctionRefs.Matches(functions, row))
                    {
                        row.SetInvoice(command.InvoiceId);
                    }

                    onInvoice |= row.InvoiceId == command.InvoiceId;
                }

                if (onInvoice && report.Status < command.Status)
                {
                    report.RaiseStatus(command.Status);
                }
            }

            return Result.Ok();
        }
        catch (DomainException exception)
        {
            return Result.Fail(BusinessRuleError.FromException(exception));
        }
    }
}

/// <summary>
/// Kennzeichen «verrechnet» zurücknehmen: Die Ist-Zeilen an dieser Rechnung – mit
/// <paramref name="TaskIds"/> nur jene dieser Etappen – verlieren den Bezug. Eine Rückmeldung, an der
/// danach keine Ist-Zeile mehr verrechnet ist, fällt aus den Stufen der Rechnung auf 30 zurück
/// (<c>usp_INVO_DeleteInvoice.sql:122-126</c>; berichtigt F-11: betroffen sind nur die Zeilen dieser
/// Rechnung, nicht alle Rückmeldungen des Auftrags).
/// </summary>
/// <remarks>
/// Mit <see cref="Functions"/> verlieren nur die Ist-Zeilen dieser Funktionen den Bezug: eine aus der
/// Rechnung entfernte Dienstleistung oder die Freigabe durch eine Storno-Gutschrift (Reg. C-065).
/// </remarks>
public sealed record ResetReportedHoursInvoiced(Guid InvoiceId, IReadOnlyList<Guid>? TaskIds = null) : ICommand
{
    /// <summary>Nur die Ist-Zeilen dieser Funktionen; <c>null</c> = alle Ist-Zeilen an der Rechnung (bzw. an den Etappen).</summary>
    public IReadOnlyList<ReportedFunctionRef>? Functions { get; init; }
}

public sealed class ResetReportedHoursInvoicedValidator : AbstractValidator<ResetReportedHoursInvoiced>
{
    public ResetReportedHoursInvoicedValidator()
    {
        RuleFor(command => command.InvoiceId).NotEmpty();
        RuleFor(command => command.TaskIds)
            .Must(ids => ids is null || OrderFollowUpSupport.IsIdList(ids))
            .WithMessage(OrderFollowUpSupport.IdListMessage);
        RuleFor(command => command.Functions).Must(ReportedFunctionRefs.IsOptionalList).WithMessage(ReportedFunctionRefs.ListMessage);
    }
}

public sealed class ResetReportedHoursInvoicedHandler(IOrderInvoicingStore store, ICurrentUser currentUser)
    : ICommandHandler<ResetReportedHoursInvoiced>
{
    public async Task<Result> Handle(ResetReportedHoursInvoiced command, CancellationToken cancellationToken)
    {
        var signedIn = OrderSupport.EnsureSignedIn(currentUser);
        if (signedIn.IsFailed)
        {
            return signedIn;
        }

        if (command.Functions is { Count: 0 })
        {
            return Result.Ok();
        }

        IReadOnlySet<ReportedFunctionRef>? functions = command.Functions is { } listed ? listed.ToHashSet() : null;
        IReadOnlyList<OrderTaskReport> reports = command.TaskIds is { } taskIds
            ? await store.LoadReportsByTasksAsync(taskIds.Distinct().ToList(), cancellationToken)
            : await store.LoadReportsByInvoiceAsync(command.InvoiceId, cancellationToken);

        foreach (var report in reports.Where(entry => !entry.IsDeleted))
        {
            var rows = report.Resources.Where(entry => !entry.IsDeleted).ToList();
            var released = false;
            foreach (var row in rows.Where(entry => entry.InvoiceId == command.InvoiceId && ReportedFunctionRefs.Matches(functions, entry)))
            {
                row.SetInvoice(null);
                released = true;
            }

            if (released && rows.TrueForAll(entry => entry.InvoiceId is null))
            {
                report.ResetToReported();
            }
        }

        return Result.Ok();
    }
}

/// <summary>
/// Die Funktionen je Etappe, deren Ist-Zeilen an dieser Rechnung hängen (je Paar einmal). Grundlage,
/// damit die Rechnung beim Speichern freigibt, was sie nicht mehr enthält, nach dem Stand der
/// Rückmeldung statt nach den gespeicherten Zeilen (<c>usp_INVO_SaveInvoice.sql:441-469</c>). Liest
/// nur, begrenzt auf die Rechnung (Index der Ist-Zeilen nach Rechnung).
/// </summary>
/// <remarks>
/// Mit <see cref="ModifiedBefore"/> nur Funktionen, deren Ist-Zeilen an der Rechnung alle vorher zuletzt
/// geändert wurden (Schonfrist des Abgleichs der Rechnung): Eben verrechnete Ist-Zeilen gehören womöglich
/// zu einem Speichern, das noch läuft.
/// </remarks>
public sealed record ListInvoicedReportedFunctions(Guid InvoiceId) : IQuery<IReadOnlyList<ReportedFunctionRef>>
{
    /// <summary>Schonfrist: nur Funktionen ohne Ist-Zeile an der Rechnung, die seit diesem Zeitpunkt geändert wurde.</summary>
    public DateTimeOffset? ModifiedBefore { get; init; }
}

/// <summary>
/// Die verschiedenen Rechnungen, an denen Ist-Zeilen von Rückmeldungen im Status 35 hängen: Gegenstück zu
/// <c>ListDraftInvoiceReferences</c> für die Stunden (Abgleich der Rechnung 5.10 b). Damit findet der
/// Abgleich auch eine Rechnung nur mit Stunden, die nie gespeichert wurde (Nachbesserung N1).
/// </summary>
/// <remarks>Mit <see cref="ModifiedBefore"/> nur Rechnungen, deren Ist-Zeilen alle vorher zuletzt geändert wurden.</remarks>
public sealed record ListDraftReportedHoursInvoiceReferences : IQuery<IReadOnlyList<Guid>>
{
    /// <summary>Schonfrist: nur Rechnungen ohne Ist-Zeile, die seit diesem Zeitpunkt geändert wurde.</summary>
    public DateTimeOffset? ModifiedBefore { get; init; }
}

public sealed class ListDraftReportedHoursInvoiceReferencesHandler(IOrderInvoicingStore store, ICurrentUser currentUser)
    : IQueryHandler<ListDraftReportedHoursInvoiceReferences, IReadOnlyList<Guid>>
{
    public async Task<Result<IReadOnlyList<Guid>>> Handle(ListDraftReportedHoursInvoiceReferences query, CancellationToken cancellationToken)
    {
        var signedIn = OrderSupport.EnsureSignedIn(currentUser);
        if (signedIn.IsFailed)
        {
            return signedIn;
        }

        IReadOnlyList<Guid> ids = [.. (await store.ListDraftReportInvoiceIdsAsync(query.ModifiedBefore, cancellationToken)).Distinct().Order()];
        return Result.Ok(ids);
    }
}

public sealed class ListInvoicedReportedFunctionsValidator : AbstractValidator<ListInvoicedReportedFunctions>
{
    public ListInvoicedReportedFunctionsValidator() => RuleFor(query => query.InvoiceId).NotEmpty();
}

public sealed class ListInvoicedReportedFunctionsHandler(IOrderInvoicingStore store, ICurrentUser currentUser)
    : IQueryHandler<ListInvoicedReportedFunctions, IReadOnlyList<ReportedFunctionRef>>
{
    public async Task<Result<IReadOnlyList<ReportedFunctionRef>>> Handle(ListInvoicedReportedFunctions query, CancellationToken cancellationToken)
    {
        var signedIn = OrderSupport.EnsureSignedIn(currentUser);
        if (signedIn.IsFailed)
        {
            return signedIn;
        }

        var functions = query.ModifiedBefore is { } cutoff
            ? await store.ListInvoicedFunctionsAsync(query.InvoiceId, cutoff, cancellationToken)
            : await store.ListInvoicedFunctionsAsync(query.InvoiceId, cancellationToken);
        IReadOnlyList<ReportedFunctionRef> result = functions
            .Distinct()
            .OrderBy(entry => entry.TaskId)
            .ThenBy(entry => entry.FunctionId)
            .ToList();
        return Result.Ok(result);
    }
}

/// <summary>
/// Die Funktionen je Etappe, deren Ist-Zeilen an einer anderen Rechnung als
/// <paramref name="ExceptInvoiceId"/> hängen (je Paar einmal). Damit lehnt die Rechnung beim Speichern
/// eine Position aus der Rückmeldung ab, deren Stunden schon eine andere Rechnung hält, wie eine fremd
/// besetzte Auftragsposition (<see cref="InvoicingRules.PositionTakenRule"/>). Liest nur, höchstens 200
/// Etappen je Aufruf (Index der Ist-Zeilen nach Etappe).
/// </summary>
public sealed record ListTakenReportedFunctions(IReadOnlyList<Guid> TaskIds, Guid? ExceptInvoiceId) : IQuery<IReadOnlyList<ReportedFunctionRef>>;

public sealed class ListTakenReportedFunctionsValidator : AbstractValidator<ListTakenReportedFunctions>
{
    public ListTakenReportedFunctionsValidator() =>
        RuleFor(query => query.TaskIds).Must(OrderFollowUpSupport.IsIdList).WithMessage(OrderFollowUpSupport.IdListMessage);
}

public sealed class ListTakenReportedFunctionsHandler(IOrderInvoicingStore store, ICurrentUser currentUser)
    : IQueryHandler<ListTakenReportedFunctions, IReadOnlyList<ReportedFunctionRef>>
{
    public async Task<Result<IReadOnlyList<ReportedFunctionRef>>> Handle(ListTakenReportedFunctions query, CancellationToken cancellationToken)
    {
        var signedIn = OrderSupport.EnsureSignedIn(currentUser);
        if (signedIn.IsFailed)
        {
            return signedIn;
        }

        var functions = await store.ListTakenFunctionsAsync(query.TaskIds.Distinct().ToList(), OrderSupport.NonEmpty(query.ExceptInvoiceId), cancellationToken);
        IReadOnlyList<ReportedFunctionRef> result = functions
            .Distinct()
            .OrderBy(entry => entry.TaskId)
            .ThenBy(entry => entry.FunctionId)
            .ToList();
        return Result.Ok(result);
    }
}
