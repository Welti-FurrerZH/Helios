using FluentResults;
using FluentValidation;
using Helios.Modules.Item.Domain.Prices;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Item.Application.Prices;

// Hinweis zu den Rückgabewerten: Die Versionsmarke einer Zeile ändert sich erst beim
// Speichern, das nach dem Handler geschieht. Befehle geben deshalb nur die Id zurück;
// der Aufrufer lädt die Preisliste danach neu (GetPriceList) und erhält die gültige Marke.
//
// Hinweis zum Bereich: Er gehört zur Systemverwaltung, die das Modul Artikel nicht kennt;
// gespeichert wird seine Id ungeprüft.

// ---------------------------------------------------------------------------
// Preisliste anlegen (Altsystem: Menü Neu > Artikel-Preislisten, Speichern)
// ---------------------------------------------------------------------------

public sealed record CreatePriceList(PriceListData Data) : ICommand<Guid>;

public sealed class CreatePriceListValidator : AbstractValidator<CreatePriceList>
{
    public CreatePriceListValidator()
    {
        RuleFor(command => command.Data).NotNull().SetValidator(new PriceListDataValidator());
    }
}

public sealed class CreatePriceListHandler(
    IPriceListRepository repository,
    ICurrentUser currentUser)
    : ICommandHandler<CreatePriceList, Guid>
{
    public async Task<Result<Guid>> Handle(CreatePriceList command, CancellationToken cancellationToken)
    {
        var permission = ItemPriceSupport.EnsurePermission(currentUser, ItemPricePermissions.Edit);
        if (permission.IsFailed)
        {
            return permission;
        }

        try
        {
            var list = PriceList.Create(PriceListId.New(), command.Data.Name, command.Data.DepartmentId);

            await repository.AddAsync(list, cancellationToken);
            return Result.Ok(list.Id.Value);
        }
        catch (DomainException exception)
        {
            return Result.Fail<Guid>(BusinessRuleError.FromException(exception));
        }
    }
}

// ---------------------------------------------------------------------------
// Preisliste ändern
// ---------------------------------------------------------------------------

public sealed record UpdatePriceList(Guid Id, uint ExpectedVersion, PriceListData Data) : ICommand;

public sealed class UpdatePriceListValidator : AbstractValidator<UpdatePriceList>
{
    public UpdatePriceListValidator()
    {
        RuleFor(command => command.Id).NotEmpty();
        RuleFor(command => command.Data).NotNull().SetValidator(new PriceListDataValidator());
    }
}

public sealed class UpdatePriceListHandler(
    IPriceListRepository repository,
    ICurrentUser currentUser)
    : ICommandHandler<UpdatePriceList>
{
    public async Task<Result> Handle(UpdatePriceList command, CancellationToken cancellationToken)
    {
        var permission = ItemPriceSupport.EnsurePermission(currentUser, ItemPricePermissions.Edit);
        if (permission.IsFailed)
        {
            return permission;
        }

        var list = await repository.GetByIdAsync(PriceListId.From(command.Id), cancellationToken);
        if (list is null)
        {
            return Result.Fail(ItemPriceSupport.PriceListNotFound(command.Id));
        }

        if (list.Version != command.ExpectedVersion)
        {
            return Result.Fail(ItemPriceSupport.ChangedByAnotherUser("Die Preisliste"));
        }

        try
        {
            list.Change(command.Data.Name, command.Data.DepartmentId);

            repository.Update(list);
            return Result.Ok();
        }
        catch (DomainException exception)
        {
            return Result.Fail(BusinessRuleError.FromException(exception));
        }
    }
}

// ---------------------------------------------------------------------------
// Preisliste löschen (Liste und Perioden bleiben als Historie erhalten)
// ---------------------------------------------------------------------------

public sealed record DeletePriceList(Guid Id, uint ExpectedVersion) : ICommand;

public sealed class DeletePriceListValidator : AbstractValidator<DeletePriceList>
{
    public DeletePriceListValidator()
    {
        RuleFor(command => command.Id).NotEmpty();
    }
}

public sealed class DeletePriceListHandler(
    IPriceListRepository repository,
    IPriceListPeriodRepository periods,
    ICurrentUser currentUser)
    : ICommandHandler<DeletePriceList>
{
    public async Task<Result> Handle(DeletePriceList command, CancellationToken cancellationToken)
    {
        var permission = ItemPriceSupport.EnsurePermission(currentUser, ItemPricePermissions.Delete);
        if (permission.IsFailed)
        {
            return permission;
        }

        var list = await repository.GetByIdAsync(PriceListId.From(command.Id), cancellationToken);
        if (list is null)
        {
            return Result.Fail(ItemPriceSupport.PriceListNotFound(command.Id));
        }

        if (list.Version != command.ExpectedVersion)
        {
            return Result.Fail(ItemPriceSupport.ChangedByAnotherUser("Die Preisliste"));
        }

        // Mit der Liste werden ihre Perioden gelöscht; deren Preise gelten damit nicht mehr
        // (die Preisfindung sieht nur Preise nicht gelöschter Perioden). Das Altsystem löscht nur
        // die Zeile der Liste und lässt Perioden und Preise verwaist weitergelten.
        //
        // Hinweis: Bereich, Firma, Kunde, Offerte und Auftrag, die auf die Liste verweisen,
        // gehören zu anderen Modulen und können hier nicht geprüft werden.
        foreach (var period in await periods.ListByPriceListAsync(list.Id, cancellationToken))
        {
            periods.Remove(period);
        }

        repository.Remove(list);
        return Result.Ok();
    }
}

// ---------------------------------------------------------------------------
// Periode anlegen (Altsystem: Menü Neu > Artikel-Preislistendetail)
// ---------------------------------------------------------------------------

public sealed record CreatePriceListPeriod(Guid PriceListId, PriceListPeriodData Data) : ICommand<Guid>;

public sealed class CreatePriceListPeriodValidator : AbstractValidator<CreatePriceListPeriod>
{
    public CreatePriceListPeriodValidator()
    {
        RuleFor(command => command.PriceListId).NotEmpty();
        RuleFor(command => command.Data).NotNull().SetValidator(new PriceListPeriodDataValidator());
    }
}

public sealed class CreatePriceListPeriodHandler(
    IPriceListRepository lists,
    IPriceListPeriodRepository repository,
    ICurrentUser currentUser)
    : ICommandHandler<CreatePriceListPeriod, Guid>
{
    public async Task<Result<Guid>> Handle(CreatePriceListPeriod command, CancellationToken cancellationToken)
    {
        var permission = ItemPriceSupport.EnsurePermission(currentUser, ItemPricePermissions.Edit);
        if (permission.IsFailed)
        {
            return permission;
        }

        var listId = PriceListId.From(command.PriceListId);
        if (!await lists.ExistsAsync(listId, cancellationToken))
        {
            return Result.Fail<Guid>(ItemPriceSupport.PriceListNotFound(command.PriceListId));
        }

        try
        {
            var siblings = await repository.ListByPriceListAsync(listId, cancellationToken);
            PriceListPeriod.EnsureNoOverlap(siblings, null, command.Data.ValidFrom, command.Data.ValidTo);

            var period = PriceListPeriod.Create(
                PriceListPeriodId.New(),
                listId,
                command.Data.Name,
                command.Data.ValidFrom,
                command.Data.ValidTo);

            await repository.AddAsync(period, cancellationToken);
            return Result.Ok(period.Id.Value);
        }
        catch (DomainException exception)
        {
            return Result.Fail<Guid>(BusinessRuleError.FromException(exception));
        }
    }
}

// ---------------------------------------------------------------------------
// Periode ändern
// ---------------------------------------------------------------------------

public sealed record UpdatePriceListPeriod(Guid Id, uint ExpectedVersion, PriceListPeriodData Data) : ICommand;

public sealed class UpdatePriceListPeriodValidator : AbstractValidator<UpdatePriceListPeriod>
{
    public UpdatePriceListPeriodValidator()
    {
        RuleFor(command => command.Id).NotEmpty();
        RuleFor(command => command.Data).NotNull().SetValidator(new PriceListPeriodDataValidator());
    }
}

public sealed class UpdatePriceListPeriodHandler(
    IPriceListPeriodRepository repository,
    ICurrentUser currentUser)
    : ICommandHandler<UpdatePriceListPeriod>
{
    public async Task<Result> Handle(UpdatePriceListPeriod command, CancellationToken cancellationToken)
    {
        var permission = ItemPriceSupport.EnsurePermission(currentUser, ItemPricePermissions.Edit);
        if (permission.IsFailed)
        {
            return permission;
        }

        var period = await repository.GetByIdAsync(PriceListPeriodId.From(command.Id), cancellationToken);
        if (period is null)
        {
            return Result.Fail(ItemPriceSupport.PeriodNotFound(command.Id));
        }

        if (period.Version != command.ExpectedVersion)
        {
            return Result.Fail(ItemPriceSupport.ChangedByAnotherUser("Die Periode"));
        }

        try
        {
            // Eine Periode, deren Zeitraum unverändert bleibt, wird nicht erneut auf Überschneidung
            // geprüft: Übernommene Altdaten mit Überschneidung bleiben so speicherbar.
            if (period.ValidFrom != command.Data.ValidFrom || period.ValidTo != command.Data.ValidTo)
            {
                var siblings = await repository.ListByPriceListAsync(period.PriceListId, cancellationToken);
                PriceListPeriod.EnsureNoOverlap(siblings, period.Id, command.Data.ValidFrom, command.Data.ValidTo);
            }

            period.Change(command.Data.Name, command.Data.ValidFrom, command.Data.ValidTo);

            repository.Update(period);
            return Result.Ok();
        }
        catch (DomainException exception)
        {
            return Result.Fail(BusinessRuleError.FromException(exception));
        }
    }
}

// ---------------------------------------------------------------------------
// Periode löschen (die Zeile und ihre Preise bleiben als Historie erhalten)
// ---------------------------------------------------------------------------

public sealed record DeletePriceListPeriod(Guid Id, uint ExpectedVersion) : ICommand;

public sealed class DeletePriceListPeriodValidator : AbstractValidator<DeletePriceListPeriod>
{
    public DeletePriceListPeriodValidator()
    {
        RuleFor(command => command.Id).NotEmpty();
    }
}

public sealed class DeletePriceListPeriodHandler(
    IPriceListPeriodRepository repository,
    ICurrentUser currentUser)
    : ICommandHandler<DeletePriceListPeriod>
{
    public async Task<Result> Handle(DeletePriceListPeriod command, CancellationToken cancellationToken)
    {
        var permission = ItemPriceSupport.EnsurePermission(currentUser, ItemPricePermissions.Delete);
        if (permission.IsFailed)
        {
            return permission;
        }

        var period = await repository.GetByIdAsync(PriceListPeriodId.From(command.Id), cancellationToken);
        if (period is null)
        {
            return Result.Fail(ItemPriceSupport.PeriodNotFound(command.Id));
        }

        if (period.Version != command.ExpectedVersion)
        {
            return Result.Fail(ItemPriceSupport.ChangedByAnotherUser("Die Periode"));
        }

        // Die Preise der Periode bleiben in der Tabelle; sie gelten nicht mehr, weil die
        // Preisfindung nur Preise nicht gelöschter Perioden sieht.
        repository.Remove(period);
        return Result.Ok();
    }
}
