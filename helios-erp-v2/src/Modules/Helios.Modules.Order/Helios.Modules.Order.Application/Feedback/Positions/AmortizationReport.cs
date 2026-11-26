using System.Globalization;
using FluentResults;
using FluentValidation;
using Helios.Modules.Order.Application.Common.Ports;
using Helios.Modules.Order.Application.Feedback.Common;
using Helios.Modules.Order.Application.Papers;
using Helios.Modules.Order.Domain.Calculation;
using Helios.Modules.Order.Domain.Feedback;
using Helios.Modules.Order.Domain.Orders;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Application.Printing;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Order.Application.Feedback.Positions;

/// <summary>
/// Druck «Amortisation Packmaterial» als PDF (Entwurf Rückmeldung 5.5, RF-11, RF-12): gespeicherte
/// Amortisationszeilen der Arten Verkauf und Miete ohne Lagermiete, deren Etappe im Zeitraum
/// beginnt, auf Wunsch eines Bereichs, Dossiers, Auftrags und einer Etappe; Summen je Dossier,
/// Auftrag, Etappe und Art mit dem Betrag zum Prozentsatz. Kette nach
/// <c>docs/druck/druckgrundlage.md</c>: Daten lesen → Druckdokument → Drucklayout des Bereichs →
/// <see cref="IPdfRenderer"/>. Ändert nichts. Recht <see cref="FeedbackPermissions.View"/>.
/// </summary>
/// <remarks>
/// Berichtigt F-Rm-15: Der gewählte Bereich wirkt (das Original verwirft ihn), und ohne Aufruf wird
/// nichts gedruckt (das Original druckt nach «Abbrechen» alles). Eine unbekannte Auftrags- oder
/// Etappennummer ist ein Fehler; das Original liesse den Filter dann fallen und druckte alles
/// (<c>usp_ORDE_LL_GetPostOrderDetail.sql:65-69</c>).
/// </remarks>
/// <param name="DepartmentId">Bereich des Auftrags; leer = alle.</param>
/// <param name="DateFrom">«Datum von» der Etappe ab; ohne Angabe 01.01.2000 wie im Original.</param>
/// <param name="DateTo">«Datum von» der Etappe bis; ohne Angabe 31.12.2050 wie im Original.</param>
/// <param name="DossierId">Dossier; leer = alle.</param>
/// <param name="OrderNumber">Auftragsnummer als Zahl; leer = alle.</param>
/// <param name="TaskNumber">Nummer der Etappe; wirkt nur zusammen mit <paramref name="OrderNumber"/>.</param>
/// <param name="Percent">Prozentsatz 0 bis 100; 0 gilt als 100 (RF-11).</param>
public sealed record BuildAmortizationReport(
    Guid? DepartmentId,
    DateOnly DateFrom,
    DateOnly DateTo,
    Guid? DossierId,
    int? OrderNumber,
    int? TaskNumber,
    decimal Percent) : IQuery<FeedbackPdf>
{
    /// <summary>Höchstens so viele Amortisationszeilen je Druck (Entwurf 5.5).</summary>
    public const int MaxLines = FeedbackDefaults.MaxPrintRows;

    /// <summary>
    /// Höchstens so viele Tabellenzeilen je Dokument (Druckgrundlage, Regel 8): Zeilen samt Titeln
    /// und Summen der Stufen.
    /// </summary>
    public const int MaxTableRows = 5000;

    /// <summary>«Datum von» ohne Angabe (<c>usp_ORDE_LL_GetPostOrderDetail.sql:74-75</c>).</summary>
    public static readonly DateOnly OpenDateFrom = FeedbackDefaults.PrintDateFrom;

    /// <summary>«Datum bis» ohne Angabe (<c>usp_ORDE_LL_GetPostOrderDetail.sql:77-78</c>).</summary>
    public static readonly DateOnly OpenDateTo = new(2050, 12, 31);

    /// <summary>Der wirksame Zeitraum: fehlende Angaben wie im Original.</summary>
    public (DateOnly From, DateOnly To) Period() =>
        (DateFrom == default ? OpenDateFrom : DateFrom, DateTo == default ? OpenDateTo : DateTo);
}

public sealed class BuildAmortizationReportValidator : AbstractValidator<BuildAmortizationReport>
{
    public BuildAmortizationReportValidator()
    {
        RuleFor(query => query.Percent)
            .Must(percent => percent is >= 0m and <= 100m && decimal.Round(percent, 2) == percent)
            .WithMessage("Bitte einen Prozentsatz von 0 bis 100 mit höchstens zwei Nachkommastellen eingeben.");
        RuleFor(query => query.DateTo)
            .Must((query, _) => query.Period().From <= query.Period().To)
            .WithMessage("«Datum bis» darf nicht vor «Datum von» liegen.");
        RuleFor(query => query.OrderNumber).GreaterThan(0).When(query => query.OrderNumber is not null)
            .WithMessage("Bitte eine gültige Auftragsnummer eingeben.");
        RuleFor(query => query.TaskNumber).GreaterThan(0).When(query => query.TaskNumber is not null)
            .WithMessage("Bitte eine gültige Etappennummer eingeben.");
    }
}

public sealed class BuildAmortizationReportHandler(
    IOrderFeedbackReader reader,
    IOrderTaskRepository tasks,
    IDossierDirectory dossiers,
    ICustomerDirectory customers,
    IDepartmentDirectory departments,
    IOrderPrintLayoutSource layouts,
    IPdfRenderer renderer,
    IDateTimeProvider clock,
    ICurrentUser currentUser)
    : IQueryHandler<BuildAmortizationReport, FeedbackPdf>
{
    public async Task<Result<FeedbackPdf>> Handle(BuildAmortizationReport query, CancellationToken cancellationToken)
    {
        var permission = FeedbackErrors.EnsurePermission(currentUser, FeedbackPermissions.View);
        if (permission.IsFailed)
        {
            return permission;
        }

        var (dateFrom, dateTo) = query.Period();
        var departmentId = OrderValues.OptionalId(query.DepartmentId);
        var dossierId = OrderValues.OptionalId(query.DossierId);

        // Auftrag und Etappe: Die Etappe wirkt nur zusammen mit dem Auftrag (RF-01, RF-12).
        OrderEntry? order = null;
        OrderTask? task = null;
        if (query.OrderNumber is > 0)
        {
            order = await reader.FindOrderByNumberAsync(query.OrderNumber.Value, cancellationToken);
            if (order is null || order.IsDeleted)
            {
                return Result.Fail<FeedbackPdf>(FeedbackErrors.OrderNumberNotFound(query.OrderNumber.Value));
            }

            if (query.TaskNumber is > 0)
            {
                task = (await tasks.ListByOrdersAsync([order.Id], cancellationToken))
                    .FirstOrDefault(entry => !entry.IsDeleted && entry.Number == query.TaskNumber);
                if (task is null)
                {
                    return Result.Fail<FeedbackPdf>(FeedbackErrors.TaskNumberNotFound(order.Number, query.TaskNumber.Value));
                }
            }
        }

        var filter = new AmortizationFilter(departmentId, dateFrom, dateTo, dossierId, order?.Id.Value, task?.Id.Value);
        var lines = await reader.ListAmortizationLinesAsync(filter, BuildAmortizationReport.MaxLines + 1, cancellationToken);
        if (lines.Count > BuildAmortizationReport.MaxLines)
        {
            return Result.Fail<FeedbackPdf>(FeedbackErrors.TooManyPrintRows());
        }

        var totals = AmortizationSummary.Build(lines, query.Percent);
        var names = await LoadNamesAsync(totals, dossierId, cancellationToken);
        var head = new AmortizationReportHead(
            dateFrom,
            dateTo,
            departmentId is { } chosenDepartment ? await DepartmentNameAsync(chosenDepartment, cancellationToken) ?? "gewählter Bereich" : null,
            dossierId is { } chosenDossier && names.Dossiers.TryGetValue(chosenDossier, out var dossierName) ? dossierName.Number : null,
            order is null
                ? null
                : task is null ? OrderNumbering.Format(order.Number) : PositionReportSupport.TaskLabel(order.Number, task.Number),
            clock.Today);

        var document = AmortizationReportFactory.Build(totals, head, names);
        if (AmortizationReportFactory.TableRowCount(document) > BuildAmortizationReport.MaxTableRows)
        {
            return Result.Fail<FeedbackPdf>(FeedbackErrors.TooManyPrintRows());
        }

        // Drucklayout (Briefkopf): das des gewählten Bereichs, sonst des Bereichs des gewählten
        // Auftrags, sonst die Vorgabe der Firma. Ohne angeschlossenes Layout entsteht das PDF ohne Briefkopf.
        var layout = await layouts.GetAsync(departmentId ?? order?.DepartmentId ?? Guid.Empty, cancellationToken);
        if (layout.IsFailed)
        {
            return Result.Fail<FeedbackPdf>(layout.Errors);
        }

        if (layout.Value is { } effective)
        {
            document = effective.ApplyTo(document);
        }

        RenderedPdf pdf;
        try
        {
            pdf = await renderer.RenderAsync(document, cancellationToken);
        }
        catch (PrintDocumentException exception)
        {
            return Result.Fail<FeedbackPdf>(FeedbackErrors.Rule(
                PositionReportSupport.NotPrintableRule,
                $"Das PDF lässt sich nicht erstellen: {exception.Message}"));
        }

        return Result.Ok(new FeedbackPdf(pdf.Content, AmortizationReportFactory.FileName(head), pdf.PageCount));
    }

    /// <summary>
    /// Dossiernummern in einem Aufruf, Kundennamen je verschiedenem Kunden (Entwurf 6.2) und die
    /// Kürzel der Dispositionsbereiche (A-Rm-09: Kürzel statt Name, der Port liefert keinen Namen).
    /// Ohne angeschlossene Module fehlen die Namen; der Druck entsteht trotzdem.
    /// </summary>
    private async Task<AmortizationReportNames> LoadNamesAsync(AmortizationTotals totals, Guid? chosenDossierId, CancellationToken cancellationToken)
    {
        var dossierNames = new Dictionary<Guid, AmortizationDossierName>();
        var dossierIds = totals.Dossiers.Where(dossier => dossier.DossierId is not null).Select(dossier => dossier.DossierId!.Value).ToHashSet();
        if (chosenDossierId is { } chosen)
        {
            dossierIds.Add(chosen);
        }

        if (dossierIds.Count > 0 && dossiers.IsAvailable)
        {
            var customerNames = new Dictionary<Guid, string>();
            foreach (var dossier in await dossiers.GetManyAsync(dossierIds, cancellationToken))
            {
                var customerName = string.Empty;
                if (dossier.CustomerId is { } customerId && customers.IsAvailable)
                {
                    if (!customerNames.TryGetValue(customerId, out var known))
                    {
                        known = (await customers.GetAsync(customerId, cancellationToken))?.Name ?? string.Empty;
                        customerNames[customerId] = known;
                    }

                    customerName = known;
                }

                dossierNames[dossier.Id] = new AmortizationDossierName(OrderPaperFormat.DossierNumber(dossier.Number), customerName);
            }
        }

        var departmentNames = new Dictionary<Guid, string>();
        var departmentIds = totals.Dossiers
            .SelectMany(dossier => dossier.Orders)
            .SelectMany(order => order.Tasks)
            .Where(task => task.SchedulingDepartmentId is not null)
            .Select(task => task.SchedulingDepartmentId!.Value)
            .Distinct();
        foreach (var id in departmentIds)
        {
            var name = await DepartmentNameAsync(id, cancellationToken);
            if (!string.IsNullOrEmpty(name))
            {
                departmentNames[id] = name;
            }
        }

        return new AmortizationReportNames(dossierNames, departmentNames);
    }

    private async Task<string?> DepartmentNameAsync(Guid departmentId, CancellationToken cancellationToken)
    {
        if (!departments.IsAvailable)
        {
            return null;
        }

        var department = await departments.GetAsync(departmentId, cancellationToken);
        if (department is null)
        {
            return null;
        }

        return string.IsNullOrWhiteSpace(department.Abbreviation)
            ? department.Number.ToString(CultureInfo.InvariantCulture)
            : department.Abbreviation.Trim();
    }
}
