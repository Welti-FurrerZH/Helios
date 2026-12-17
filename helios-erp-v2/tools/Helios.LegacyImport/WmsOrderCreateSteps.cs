using FluentResults;
using FluentValidation;
using Helios.Modules.Order.Application.Calculation;
using Helios.Modules.Order.Application.Integration.Wms;
using Helios.Modules.Order.Infrastructure.Persistence;
using Helios.Modules.Project.Application.DossierIntegration;
using Helios.Modules.Project.Application.DossierOrders;
using Helios.Modules.Project.Infrastructure.Persistence;
using Helios.Shared.Domain.Pricing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Helios.LegacyImport;

/// <summary>
/// Führt eine geplante Anlage aus, wie das WMS sie anlegt (WR-56, <c>WmsOrderService.CreateAsync</c> Schritte 3 bis 5):
/// Monatsdossier sichern (<c>EnsureWarehouseMonthDossier</c>), Auftrag mit Etappe 1 anlegen (<c>CreateWarehouseOrder</c>,
/// wiederholbar über die RequestId), Verknüpfung im Dossier mit Checkliste (<c>EnsureDossierOrderLink</c>). Jeder Schritt
/// wird sofort gespeichert (Dossier- bzw. Auftragsmodul); der WMS-Teil folgt im Lauf von <c>wms-orders</c>. Bricht ein
/// Lauf danach ab, findet der nächste den Auftrag über die RequestId wieder.
/// </summary>
internal sealed class WmsOrderCreateSteps
{
    private readonly IServiceProvider _services;

    private readonly OrderDbContext _orders;

    private readonly ProjectDbContext _project;

    private readonly WmsOrderCreatePorts _ports;

    // Monatsdossiers dieses Laufs: (Kunde, Jahr, Monat).
    private readonly Dictionary<(Guid Customer, int Year, int Month), Guid> _dossiers = [];

    // Vorgabe der Checkliste je Sparte (WR-56).
    private readonly Dictionary<Guid, Guid?> _checklists = [];

    public WmsOrderCreateSteps(IServiceProvider services)
    {
        ArgumentNullException.ThrowIfNull(services);
        _services = services;
        _orders = services.GetRequiredService<OrderDbContext>();
        _project = services.GetRequiredService<ProjectDbContext>();
        _ports = new WmsOrderCreatePorts(services);
    }

    public async Task<WmsOrderCreateOutcome> CreateAsync(WmsOrderCreatePlan plan, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(plan);

        // (3) Monatsdossier (WR-55).
        var month = plan.Dossier;
        var key = (month.CustomerId, month.Year, month.Month);
        var dossierCreated = false;
        if (!_dossiers.TryGetValue(key, out var dossierId))
        {
            var ensure = new EnsureWarehouseMonthDossier(
                month.CustomerId,
                month.DepartmentId,
                month.BranchId,
                month.Year,
                month.Month,
                month.Name1,
                month.ResponsibleUserId,
                month.ConsultantUserId,
                month.SalesUserId);
            if (Invalid(new EnsureWarehouseMonthDossierValidator(), ensure) is { } invalid)
            {
                return WmsOrderCreateOutcome.Failed(Problem("Monatsdossier", invalid));
            }

            var handler = ActivatorUtilities.CreateInstance<EnsureWarehouseMonthDossierHandler>(_services, _ports.DossierCustomers, _ports.DossierBranches, _ports.DossierUsers);
            var ensured = await handler.Handle(ensure, cancellationToken);
            if (ensured.IsFailed)
            {
                _project.ChangeTracker.Clear();
                return WmsOrderCreateOutcome.Failed(Problem("Monatsdossier", ensured));
            }

            dossierCreated = _project.ChangeTracker.Entries().Any(entry => entry.State == EntityState.Added);
            await _project.SaveChangesAsync(cancellationToken);
            _project.ChangeTracker.Clear();
            dossierId = ensured.Value;
            _dossiers[key] = dossierId;
        }

        // (4) Auftrag mit Etappe 1 (wiederholbar über die RequestId).
        var create = new CreateWarehouseOrder(plan.RequestId, dossierId, plan.Order);
        if (Invalid(new CreateWarehouseOrderValidator(), create) is { } rejected)
        {
            return WmsOrderCreateOutcome.Failed(Problem("Auftrag", rejected));
        }

        // Ohne Leistungspositionen spielen die Schalter der Preise keine Rolle; die Vorgabe genügt.
        var recalculator = ActivatorUtilities.CreateInstance<OrderRecalculator>(_services, _ports.CurrencyRates, new PricingOptions());
        var creator = ActivatorUtilities.CreateInstance<CreateWarehouseOrderHandler>(
            _services,
            _ports.Dossiers,
            _ports.Customers,
            _ports.Departments,
            _ports.CurrencyRates,
            recalculator);
        var created = await creator.Handle(create, cancellationToken);
        if (created.IsFailed)
        {
            _orders.ChangeTracker.Clear();
            return WmsOrderCreateOutcome.Failed(Problem("Auftrag", created));
        }

        await _orders.SaveChangesAsync(cancellationToken);
        _orders.ChangeTracker.Clear();

        // (5) Verknüpfung im Dossier: Checkliste des Lagerkunden, sonst die erste der Sparte (WR-56).
        var checklistId = plan.ChecklistId ?? await DefaultChecklistAsync(plan.BranchId, cancellationToken);
        var linker = ActivatorUtilities.CreateInstance<EnsureDossierOrderLinkHandler>(_services, _ports.DossierOrders);
        var link = await linker.Handle(new EnsureDossierOrderLink(dossierId, created.Value.OrderId, checklistId), cancellationToken);
        if (link.IsFailed)
        {
            _project.ChangeTracker.Clear();
            return WmsOrderCreateOutcome.Failed(Problem("Verknüpfung im Dossier", link));
        }

        await _project.SaveChangesAsync(cancellationToken);
        _project.ChangeTracker.Clear();
        return new WmsOrderCreateOutcome(created.Value.OrderId, created.Value.TaskId, created.Value.WasCreated, dossierCreated, null);
    }

    private async Task<Guid?> DefaultChecklistAsync(Guid branchId, CancellationToken cancellationToken)
    {
        if (!_checklists.TryGetValue(branchId, out var checklistId))
        {
            var handler = ActivatorUtilities.CreateInstance<GetDefaultWarehouseOrderChecklistHandler>(_services);
            var result = await handler.Handle(new GetDefaultWarehouseOrderChecklist(branchId), cancellationToken);
            checklistId = result.IsSuccess ? result.Value : throw WmsOrderCreatePorts.Failure(nameof(GetDefaultWarehouseOrderChecklist), result);
            _checklists[branchId] = checklistId;
        }

        return checklistId;
    }

    private static string? Invalid<T>(IValidator<T> validator, T command)
    {
        var result = validator.Validate(command);
        return result.IsValid ? null : string.Join(" ", result.Errors.Select(error => error.ErrorMessage).Distinct(StringComparer.Ordinal));
    }

    private static string Problem(string step, IResultBase result) =>
        Problem(step, string.Join(" ", result.Errors.Select(error => error.Message).Distinct(StringComparer.Ordinal)));

    /// <summary>Befund je Ursache (gleicher Text, die alten Schlüssel gesammelt).</summary>
    private static string Problem(string step, string message) =>
        $"--create-missing: {step} abgelehnt ({message}); nicht übernommen (ein späterer Lauf versucht es wieder)";
}
