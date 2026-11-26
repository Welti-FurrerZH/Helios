using FluentResults;
using FluentValidation;
using Helios.Modules.Disposition.Application.Common;
using Helios.Modules.Disposition.Application.Common.Ports;
using Helios.Modules.Disposition.Application.Printing.Ports;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Application.Printing;
using Helios.Shared.Domain.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Helios.Modules.Disposition.Application.Printing;

/// <summary>
/// Erzeugt eine Druckliste der Disposition als PDF (Entwurf Disposition 5.6, 8.5). Drucken ändert
/// keinen Status: Die Abfrage liest nur.
/// </summary>
/// <param name="Kind">Die Liste.</param>
/// <param name="Date">Tag der Liste bzw. «Datum von».</param>
/// <param name="DateTo">«Datum bis» der Listen mit Zeitraum (7, 8, 3); leer = nur <paramref name="Date"/>.</param>
/// <param name="DepartmentId">Dispositionsbereich.</param>
/// <param name="StaffMemberId">Mitarbeiter der Mitarbeitereinsatzliste; leer = alle mit Einsätzen.</param>
/// <param name="Sort">Reihenfolge der Auftragsliste.</param>
public sealed record BuildDispositionList(
    DispositionListKind Kind,
    DateOnly Date,
    DateOnly? DateTo,
    Guid DepartmentId,
    Guid? StaffMemberId = null,
    DispositionListSort Sort = DispositionListSort.ByDate)
    : IQuery<DispositionListPdf>;

/// <summary>Das PDF einer Liste.</summary>
/// <param name="Content">Die Bytes der PDF-Datei.</param>
/// <param name="FileName">Vorgeschlagener Dateiname.</param>
/// <param name="PageCount">Anzahl Seiten.</param>
public sealed record DispositionListPdf(byte[] Content, string FileName, int PageCount);

public sealed class BuildDispositionListValidator : AbstractValidator<BuildDispositionList>
{
    /// <summary>Meldung zu einem Zeitraum, der vor seinem Beginn endet.</summary>
    public const string RangeMessage = "«Datum bis» darf nicht vor «Datum von» liegen.";

    /// <summary>Meldung zu einem zu langen Zeitraum.</summary>
    public const string RangeTooLongMessage = "Der Zeitraum darf höchstens 92 Tage umfassen.";

    public BuildDispositionListValidator()
    {
        RuleFor(query => query.Kind).IsInEnum().WithMessage("Diese Liste gibt es nicht.");
        RuleFor(query => query.Sort).IsInEnum().WithMessage("Diese Sortierung gibt es nicht.");
        RuleFor(query => query.Date).NotEqual(default(DateOnly)).WithMessage("Bitte ein Datum wählen.");
        RuleFor(query => query.DepartmentId).NotEmpty().WithMessage("Bitte einen Bereich wählen.");
        RuleFor(query => query.DateTo)
            .Must((query, to) => to is not { } end || end >= query.Date)
            .WithMessage(RangeMessage)
            .Must((query, to) => to is not { } end || end.DayNumber - query.Date.DayNumber <= DispositionLists.MaxRangeDays)
            .WithMessage(RangeTooLongMessage)
            .When(query => DispositionLists.UsesDateRange(query.Kind));
    }
}

public sealed class BuildDispositionListHandler(
    DispositionListLoader loader,
    IDispositionNames names,
    IPdfRenderer renderer,
    ICurrentUser currentUser)
    : IQueryHandler<BuildDispositionList, DispositionListPdf>
{
    /// <summary>Regelname: Das Dokument lässt sich nicht darstellen.</summary>
    public const string NotPrintableRule = "disposition.print.not_printable";

    public async Task<Result<DispositionListPdf>> Handle(BuildDispositionList query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var access = await EnsureAccessAsync(query, cancellationToken);
        if (access.IsFailed)
        {
            return access;
        }

        var loaded = await loader.LoadAsync(query, cancellationToken);
        if (loaded.IsFailed)
        {
            return Result.Fail<DispositionListPdf>(loaded.Errors);
        }

        var list = DispositionListFactory.Build(loaded.Value);
        try
        {
            var pdf = await renderer.RenderAsync(list.Document, cancellationToken);
            return Result.Ok(new DispositionListPdf(pdf.Content, list.FileName, pdf.PageCount));
        }
        catch (PrintDocumentException exception)
        {
            var hint = DispositionLists.UsesDateRange(query.Kind) ? " Bitte den Zeitraum verkleinern." : string.Empty;
            var error = new BusinessRuleError($"Das PDF lässt sich nicht erstellen: {exception.Message}{hint}");
            error.WithMetadata(BusinessRuleError.RuleMetadataKey, NotPrintableRule);
            return Result.Fail<DispositionListPdf>(error);
        }
    }

    /// <summary>
    /// Recht <c>disposition.board.view</c>; die Auftragsliste auch mit <c>disposition.planning.view</c>
    /// (sie ist das «Drucken» der Planung). Bereich nach R-09: Wer nicht Administrator ist, druckt aus
    /// der Tafel nur seinen Bereich; in der Planung wählen alle frei.
    /// </summary>
    private async Task<Result> EnsureAccessAsync(BuildDispositionList query, CancellationToken cancellationToken)
    {
        var board = currentUser.HasPermission(DispositionPermissions.BoardView);
        var planning = query.Kind == DispositionListKind.OrderList && currentUser.HasPermission(DispositionPermissions.PlanningView);
        if (!board && !planning)
        {
            return DispositionPermissions.EnsurePermission(currentUser, DispositionPermissions.BoardView);
        }

        if (planning || DispositionPermissions.IsAdministrator(currentUser))
        {
            return Result.Ok();
        }

        var user = currentUser.Id is { } userId ? await names.GetUserAsync(userId.Value, cancellationToken) : null;
        return DispositionPermissions.EnsureDepartment(currentUser, query.DepartmentId, user?.DepartmentId);
    }
}

/// <summary>
/// Registrierung des Pakets «Listen und Druck» (Entwurf Disposition 8.1, Paket D6). Handler und
/// Validator trägt <c>AddSharedApplication</c> aus der Assembly ein. Aufruf: eine Zeile in
/// <c>AddDispositionInfrastructure</c> bei der Zusammenführung (<c>services.AddDispositionPrinting();</c>).
/// <c>IPdfRenderer</c> (<c>AddHeliosPrinting</c>) trägt der Host ein, die Ports und
/// <see cref="DispositionOptions"/> das Fundament.
/// </summary>
public static class DispositionPrintingRegistration
{
    public static IServiceCollection AddDispositionPrinting(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddScoped<IDispositionPrintLookups, UnavailableDispositionPrintLookups>();
        services.TryAddScoped<DispositionListLoader>();
        return services;
    }
}
