using FluentResults;
using FluentValidation;
using Helios.Modules.Project.Application.Checklists;
using Helios.Modules.Project.Application.Common.Ports;
using Helios.Modules.Project.Application.Dossiers;
using Helios.Modules.Project.Domain.Checklists;
using Helios.Modules.Project.Domain.Dossiers;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Project.Application.DossierIntegration;

// Angebote des Dossiers an das WMS (WMS-Kern 6.4; Paket WA der Welle W5). Ohne Route, nur über ISender
// (Adapter WmsDossierGatewayAdapter im Host); sie verlangen deshalb nur eine Anmeldung (Vertrag M-9) und
// sind wiederholbar (Vertrag S-3). Die Verknüpfung eines Auftrags mit dem Dossier bleibt
// EnsureDossierOrderLink (gebaut, Recht project.dossiers.edit).

// ---------------------------------------------------------------------------
// Monatsdossier (WR-55)
// ---------------------------------------------------------------------------

/// <summary>
/// Das Monatsdossier eines Lagerkunden (WR-55): das älteste aktive, nicht abgeschlossene Dossier mit
/// Kennzeichen «Monatsdossier» (<see cref="Dossier.IsWarehouseDossier"/>) des Kunden, dessen Bestelldatum
/// im Monat <b>und</b> Jahr liegt (berichtigt F-WK-17: das Original vergleicht nur den Monat; F-WK-18: das
/// Portal nahm irgendein offenes Dossier des Kunden). Fehlt es, entsteht es wie «Dossier aktivieren» mit
/// Bestelldatum = Erster des Monats, Bereich, Sparte und Zuständigen des Lagerkunden und
/// <paramref name="Name1"/> als Bezeichnung, und wird als Monatsdossier gekennzeichnet. Wiederholbar über den
/// natürlichen Schlüssel (Kunde, Monat, Jahr, Kennzeichen).
/// </summary>
/// <remarks>
/// Die Prüfungen von «Dossier aktivieren» gelten (Sparte des Bereichs R-01, Zuständige R-03, Kunde R-04),
/// nicht aber R-02 (eigener Bereich): Das Dossier entsteht für den Lagerkunden, nicht für den Benutzer.
/// Gesucht wird über den Index (<c>tenant_id, customer_id</c>) unter höchstens
/// <see cref="WarehouseDossierRules.SearchLimit"/> aktiven offenen Dossiers des Kunden.
/// </remarks>
/// <param name="CustomerId">Kunde des Lagerkunden.</param>
/// <param name="DepartmentId">Bereich des Lagerkunden.</param>
/// <param name="BranchId">Sparte des Lagerkunden.</param>
/// <param name="Year">Jahr des Ausführungsdatums.</param>
/// <param name="Month">Monat des Ausführungsdatums (1 bis 12).</param>
/// <param name="Name1">Bezeichnung, Zeile 1 («Lager Monatsdossier November 2026»).</param>
/// <param name="ResponsibleUserId">Sachbearbeiter.</param>
/// <param name="ConsultantUserId">Berater/Vermittler.</param>
/// <param name="SalesUserId">Verkäufer.</param>
/// <returns>Die Id des Monatsdossiers.</returns>
public sealed record EnsureWarehouseMonthDossier(
    Guid CustomerId,
    Guid DepartmentId,
    Guid BranchId,
    int Year,
    int Month,
    string Name1,
    Guid ResponsibleUserId,
    Guid ConsultantUserId,
    Guid SalesUserId) : ICommand<Guid>;

public sealed class EnsureWarehouseMonthDossierValidator : AbstractValidator<EnsureWarehouseMonthDossier>
{
    public EnsureWarehouseMonthDossierValidator()
    {
        RuleFor(command => command.CustomerId).NotEmpty().WithMessage("Der Kunde ist erforderlich.");
        RuleFor(command => command.DepartmentId).NotEmpty().WithMessage("Der Bereich ist erforderlich.");
        RuleFor(command => command.BranchId).NotEmpty().WithMessage("Die Sparte ist erforderlich.");
        RuleFor(command => command.Year).InclusiveBetween(WarehouseDossierRules.FirstYear, WarehouseDossierRules.LastYear);
        RuleFor(command => command.Month).InclusiveBetween(1, 12);
        RuleFor(command => command.ResponsibleUserId).NotEmpty().WithMessage("Der Sachbearbeiter ist erforderlich.");
        RuleFor(command => command.ConsultantUserId).NotEmpty().WithMessage("Der Berater/Vermittler ist erforderlich.");
        RuleFor(command => command.SalesUserId).NotEmpty().WithMessage("Der Verkäufer ist erforderlich.");
        RuleFor(command => command.Name1)
            .Must(name => Dossier.NormalizeName(name).Length > 0).WithMessage("Die Bezeichnung (Zeile 1) ist erforderlich.")
            .Must(name => Dossier.NormalizeName(name).Length <= Dossier.NameMaxLength)
            .WithMessage($"Die Bezeichnung (Zeile 1) darf höchstens {Dossier.NameMaxLength} Zeichen lang sein.");
    }
}

public sealed class EnsureWarehouseMonthDossierHandler(
    IDossierRepository repository,
    IDossierNumberAllocator numbers,
    IDossierCustomerReader customers,
    IDossierBranchReader branches,
    IDossierUserReader users,
    ICurrentUser currentUser,
    IDateTimeProvider clock)
    : ICommandHandler<EnsureWarehouseMonthDossier, Guid>
{
    public async Task<Result<Guid>> Handle(EnsureWarehouseMonthDossier command, CancellationToken cancellationToken)
    {
        var signedIn = DossierSupport.EnsureSignedIn(currentUser);
        if (signedIn.IsFailed)
        {
            return signedIn;
        }

        var today = clock.Today;
        var (candidates, _) = await repository.SearchAsync(
            new DossierSearchCriteria { CustomerIds = [command.CustomerId], IsActive = true, OpenOn = today },
            0,
            WarehouseDossierRules.SearchLimit,
            cancellationToken);
        if (WarehouseDossierRules.PickMonthDossier(candidates, command.CustomerId, command.Year, command.Month) is { } found)
        {
            return Result.Ok(found.Id.Value);
        }

        // (a) Prüfen wie «Dossier aktivieren» (ohne R-02).
        if (!users.IsAvailable || !branches.IsAvailable || !customers.IsAvailable)
        {
            return Result.Fail<Guid>(DossierSupport.Unavailable(
                !users.IsAvailable ? DossierSupport.UserReaderPort
                : !branches.IsAvailable ? DossierSupport.BranchReaderPort
                : DossierSupport.CustomerReaderPort));
        }

        var responsibles = await DossierSupport.LoadUsersAsync(
            users,
            [command.ResponsibleUserId, command.ConsultantUserId, command.SalesUserId],
            cancellationToken);
        if (DossierSupport.CheckResponsibles(responsibles, command.ResponsibleUserId, command.ConsultantUserId, command.SalesUserId) is { } responsibleProblem)
        {
            return Result.Fail<Guid>(responsibleProblem);
        }

        var branch = await branches.FindAsync(command.DepartmentId, command.BranchId, cancellationToken);
        if (DossierSupport.CheckBranch(branch) is { } branchProblem)
        {
            return Result.Fail<Guid>(branchProblem);
        }

        var customer = await customers.FindAsync(command.CustomerId, cancellationToken);
        if (DossierSupport.CheckCustomer(customer) is { } customerProblem)
        {
            return Result.Fail<Guid>(customerProblem);
        }

        // (c) Eigene Änderungen; die Nummer vergibt der Zähler ausserhalb der Speicherung (V-06).
        try
        {
            var orderDate = new DateOnly(command.Year, command.Month, 1);
            var header = new DossierHeader(
                command.DepartmentId,
                command.BranchId,
                command.CustomerId,
                customer!.Name,
                customer.Number,
                command.Name1,
                null,
                null,
                orderDate,
                command.ResponsibleUserId,
                command.ConsultantUserId,
                command.SalesUserId,
                null,
                null);
            var prefix = DossierNumber.Prefix(orderDate, branch!.BranchNumber);
            var serial = await numbers.NextSerialAsync(prefix, cancellationToken);
            var dossier = Dossier.Open(DossierId.New(), DossierNumber.Compose(prefix, serial), header, today);
            dossier.MarkAsWarehouseDossier();
            await repository.AddAsync(dossier, cancellationToken);
            return Result.Ok(dossier.Id.Value);
        }
        catch (DomainException exception)
        {
            return Result.Fail<Guid>(BusinessRuleError.FromException(exception));
        }
    }
}

// ---------------------------------------------------------------------------
// Vorgabe der Auftrags-Checkliste (WR-56)
// ---------------------------------------------------------------------------

/// <summary>
/// Die erste nicht gelöschte Auftrags-Checkliste (ohne «Projekt») der Sparte in der Reihenfolge der
/// Listen; <c>null</c>, wenn die Sparte keine hat. Das WMS nimmt sie, wenn weder die Anfrage noch der
/// Lagerkunde eine Checkliste nennt (WR-56).
/// </summary>
/// <param name="BranchId">Die Sparte.</param>
public sealed record GetDefaultWarehouseOrderChecklist(Guid BranchId) : IQuery<Guid?>;

public sealed class GetDefaultWarehouseOrderChecklistValidator : AbstractValidator<GetDefaultWarehouseOrderChecklist>
{
    public GetDefaultWarehouseOrderChecklistValidator()
    {
        RuleFor(query => query.BranchId).NotEmpty();
    }
}

public sealed class GetDefaultWarehouseOrderChecklistHandler(IProjectChecklistRepository checklists, ICurrentUser currentUser)
    : IQueryHandler<GetDefaultWarehouseOrderChecklist, Guid?>
{
    public async Task<Result<Guid?>> Handle(GetDefaultWarehouseOrderChecklist query, CancellationToken cancellationToken)
    {
        var signedIn = DossierSupport.EnsureSignedIn(currentUser);
        if (signedIn.IsFailed)
        {
            return signedIn;
        }

        var first = (await checklists.ListAsync(false, cancellationToken))
            .Where(checklist => !checklist.IsDeleted && !checklist.IsProject && checklist.BranchId == query.BranchId)
            .InListOrder()
            .FirstOrDefault();
        return Result.Ok<Guid?>(first?.Id.Value);
    }
}

/// <summary>Regeln und Grenzen der Angebote an das WMS.</summary>
public static class WarehouseDossierRules
{
    /// <summary>Höchstzahl aktiver offener Dossiers eines Kunden, unter denen das Monatsdossier gesucht wird.</summary>
    public const int SearchLimit = 200;

    /// <summary>Erstes Jahr eines Monatsdossiers (die Dossiernummer trägt das Jahr zweistellig).</summary>
    public const int FirstYear = 2000;

    /// <summary>Letztes Jahr eines Monatsdossiers.</summary>
    public const int LastYear = 2099;

    /// <summary>
    /// WR-55: unter den Dossiers das Monatsdossier des Kunden mit Bestelldatum in Monat und Jahr, aktiv, nicht
    /// gelöscht; bei mehreren das mit der kleinsten Nummer (das zuerst angelegte), damit alle Aufträge
    /// dasselbe treffen. Die Sucheinschränkung «offen» setzt der Aufrufer.
    /// </summary>
    /// <param name="dossiers">Die Kandidaten.</param>
    /// <param name="customerId">Der Kunde.</param>
    /// <param name="year">Das Jahr.</param>
    /// <param name="month">Der Monat.</param>
    public static Dossier? PickMonthDossier(IEnumerable<Dossier> dossiers, Guid customerId, int year, int month) =>
        dossiers
            .Where(dossier => !dossier.IsDeleted
                && dossier.IsActive
                && dossier.IsWarehouseDossier
                && dossier.CustomerId == customerId
                && dossier.OrderDate is { } date
                && date.Year == year
                && date.Month == month)
            .OrderBy(dossier => dossier.Number ?? long.MaxValue)
            .ThenBy(dossier => dossier.Id.Value)
            .FirstOrDefault();
}
