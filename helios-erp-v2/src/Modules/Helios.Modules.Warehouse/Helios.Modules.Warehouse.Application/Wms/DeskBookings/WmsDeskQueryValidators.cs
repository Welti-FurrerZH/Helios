using FluentValidation;
using Helios.Modules.Warehouse.Domain.Wms;

namespace Helios.Modules.Warehouse.Application.Wms.DeskBookings;

// Grenzen der Abfragen der Handbuchung (Entwurf «WMS-Kern» 8.9, Nachbesserung 08.12.2026): ein Verstoss antwortet mit 400.

/// <summary>Form von <see cref="ListWmsDeskGroups"/>.</summary>
public sealed class ListWmsDeskGroupsValidator : AbstractValidator<ListWmsDeskGroups>
{
    /// <summary>Regeln.</summary>
    public ListWmsDeskGroupsValidator() =>
        RuleFor(query => query.ClientId)
            .NotEmpty()
            .WithErrorCode(WmsDeskRuleNames.ClientRequired)
            .WithMessage("Wählen Sie den Lagerkunden.");
}

/// <summary>Form von <see cref="ListWmsDeskItems"/>.</summary>
public sealed class ListWmsDeskItemsValidator : AbstractValidator<ListWmsDeskItems>
{
    /// <summary>Regeln.</summary>
    public ListWmsDeskItemsValidator()
    {
        RuleFor(query => query.ClientId)
            .NotEmpty()
            .WithErrorCode(WmsDeskRuleNames.ClientRequired)
            .WithMessage("Wählen Sie den Lagerkunden.");
        RuleFor(query => query.Search)
            .MaximumLength(WmsDeskLimits.MaxSearchLength)
            .WithMessage($"Der Suchtext darf höchstens {WmsDeskLimits.MaxSearchLength} Zeichen lang sein.");
        RuleFor(query => query.GroupId)
            .Must(groupId => groupId is null || groupId.Value != Guid.Empty)
            .WithMessage("Die Gruppe ist ungültig.");
        RuleFor(query => query.Page).InclusiveBetween(1, WmsDeskLimits.MaxPage);
        RuleFor(query => query.PageSize).InclusiveBetween(1, WmsDeskLimits.MaxPageSize);
    }
}

/// <summary>Form von <see cref="GetWmsDeskItem"/>.</summary>
public sealed class GetWmsDeskItemValidator : AbstractValidator<GetWmsDeskItem>
{
    /// <summary>Regeln.</summary>
    public GetWmsDeskItemValidator() => RuleFor(query => query.ItemId).NotEmpty();
}

/// <summary>Form von <see cref="ListWmsDeskSources"/>.</summary>
public sealed class ListWmsDeskSourcesValidator : AbstractValidator<ListWmsDeskSources>
{
    /// <summary>Regeln.</summary>
    public ListWmsDeskSourcesValidator()
    {
        RuleFor(query => query.ItemId).NotEmpty();
        RuleFor(query => query.Search)
            .MaximumLength(WmsDeskLimits.MaxSearchLength)
            .WithMessage($"Der Suchtext darf höchstens {WmsDeskLimits.MaxSearchLength} Zeichen lang sein.");
        RuleFor(query => query.Take).InclusiveBetween(1, WmsDeskLimits.MaxTake);
    }
}

/// <summary>Form von <see cref="ListWmsDeskTargets"/>.</summary>
public sealed class ListWmsDeskTargetsValidator : AbstractValidator<ListWmsDeskTargets>
{
    /// <summary>Regeln.</summary>
    public ListWmsDeskTargetsValidator()
    {
        RuleFor(query => query.Search)
            .MaximumLength(WmsDeskLimits.MaxSearchLength)
            .WithMessage($"Der Suchtext darf höchstens {WmsDeskLimits.MaxSearchLength} Zeichen lang sein.");
        RuleFor(query => query.Take).InclusiveBetween(1, WmsDeskLimits.MaxTake);
    }
}

/// <summary>Form von <see cref="ListWmsDeskSerials"/>.</summary>
public sealed class ListWmsDeskSerialsValidator : AbstractValidator<ListWmsDeskSerials>
{
    /// <summary>Regeln.</summary>
    public ListWmsDeskSerialsValidator()
    {
        RuleFor(query => query.ItemId).NotEmpty();
        RuleFor(query => query.LocationId).NotEmpty();
    }
}

/// <summary>Form von <see cref="CheckWmsDeskSerials"/>: 1 bis 2'000 Nummern, je höchstens 200 Zeichen.</summary>
public sealed class CheckWmsDeskSerialsValidator : AbstractValidator<CheckWmsDeskSerials>
{
    /// <summary>Regeln.</summary>
    public CheckWmsDeskSerialsValidator()
    {
        RuleFor(query => query.ClientId)
            .NotEmpty()
            .WithErrorCode(WmsDeskRuleNames.ClientRequired)
            .WithMessage("Wählen Sie den Lagerkunden.");
        RuleFor(query => query.ItemId).NotEmpty();
        RuleFor(query => query.Mode).IsInEnum();
        RuleFor(query => query.SourceLocationId)
            .Must(locationId => locationId is null || locationId.Value != Guid.Empty)
            .WithMessage("Die Quelle ist ungültig.");
        RuleFor(query => query.Numbers)
            .NotNull()
            .Must(numbers => numbers is { Count: > 0 and <= WmsDeskLimits.MaxSerials })
            .WithErrorCode(WmsDeskRuleNames.TooManySerials)
            .WithMessage("Die Vorprüfung nimmt 1 bis 2'000 Seriennummern.");
        When(query => query.Numbers is not null, () =>
            RuleForEach(query => query.Numbers)
                .NotNull()
                .MaximumLength(WmsDeskLimits.MaxSerialLength)
                .WithErrorCode(WmsRuleNames.SerialNumberTooLong)
                .WithMessage($"Eine Seriennummer hat höchstens {WmsDeskLimits.MaxSerialLength} Zeichen."));
    }
}

/// <summary>Form von <see cref="ListWmsDeskTasks"/>.</summary>
public sealed class ListWmsDeskTasksValidator : AbstractValidator<ListWmsDeskTasks>
{
    /// <summary>Regeln.</summary>
    public ListWmsDeskTasksValidator()
    {
        RuleFor(query => query.ClientId)
            .NotEmpty()
            .WithErrorCode(WmsDeskRuleNames.ClientRequired)
            .WithMessage("Wählen Sie den Lagerkunden.");
        RuleFor(query => query.Direction).IsInEnum();
        RuleFor(query => query.Search)
            .MaximumLength(WmsDeskLimits.MaxSearchLength)
            .WithMessage($"Der Suchtext darf höchstens {WmsDeskLimits.MaxSearchLength} Zeichen lang sein.");
        RuleFor(query => query.Page).InclusiveBetween(1, WmsDeskLimits.MaxPage);
        RuleFor(query => query.PageSize).InclusiveBetween(1, WmsDeskLimits.MaxPageSize);
    }
}

/// <summary>Form von <see cref="ProposeWmsDeskLines"/>.</summary>
public sealed class ProposeWmsDeskLinesValidator : AbstractValidator<ProposeWmsDeskLines>
{
    /// <summary>Regeln.</summary>
    public ProposeWmsDeskLinesValidator()
    {
        RuleFor(query => query.TaskId).NotEmpty();
        RuleFor(query => query.Direction).IsInEnum();
    }
}
