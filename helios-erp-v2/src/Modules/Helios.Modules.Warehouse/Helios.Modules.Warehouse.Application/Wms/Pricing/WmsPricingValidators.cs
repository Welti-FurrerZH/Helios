using FluentValidation;
using Helios.Modules.Warehouse.Domain.Wms;

namespace Helios.Modules.Warehouse.Application.Wms.Pricing;

/// <summary>Preismodell eines Lagerkunden.</summary>
public sealed class GetWmsPriceModelValidator : AbstractValidator<GetWmsPriceModel>
{
    public GetWmsPriceModelValidator()
    {
        RuleFor(query => query.ClientId).NotEmpty().WithMessage("Der Lagerkunde ist ein Pflichtfeld.");
    }
}

/// <summary>Eingabe des Preismodells (Längen und Mengen; Verweise prüft der Handler).</summary>
public sealed class SaveWmsPriceModelValidator : AbstractValidator<SaveWmsPriceModel>
{
    public SaveWmsPriceModelValidator()
    {
        RuleFor(command => command.ClientId).NotEmpty().WithMessage("Der Lagerkunde ist ein Pflichtfeld.");
        RuleFor(command => command.Input).NotNull().WithMessage("Die Eingabe des Preismodells fehlt.");
        When(command => command.Input is not null, () =>
        {
            RuleFor(command => command.Input.Description)
                .MaximumLength(WmsValues.GroupNameMaxLength)
                .WithMessage($"Die Bezeichnung darf höchstens {WmsValues.GroupNameMaxLength} Zeichen lang sein.");
            RuleFor(command => command.Input.Steps)
                .NotNull().WithMessage("Die Stufen fehlen.")
                .Must(steps => steps is null || steps.Count <= WmsPricingLimits.MaxParts)
                .WithMessage($"Höchstens {WmsPricingLimits.MaxParts} Stufen.");
            RuleFor(command => command.Input.StepGroups)
                .NotNull().WithMessage("Die Stufengruppen fehlen.")
                .Must(groups => groups is null || groups.Count <= WmsPricingLimits.MaxParts)
                .WithMessage($"Höchstens {WmsPricingLimits.MaxParts} Stufengruppen.");
            RuleFor(command => command.Input.Distances)
                .NotNull().WithMessage("Die Distanzen fehlen.")
                .Must(distances => distances is null || distances.Count <= WmsPricingLimits.MaxParts)
                .WithMessage($"Höchstens {WmsPricingLimits.MaxParts} Distanzen.");
            RuleFor(command => command.Input.Prices)
                .NotNull().WithMessage("Die Preise fehlen.")
                .Must(prices => prices is null || prices.Count <= WmsPricingLimits.MaxPrices)
                .WithMessage($"Höchstens {WmsPricingLimits.MaxPrices} Preise.");
            RuleForEach(command => command.Input.Steps).ChildRules(step =>
            {
                step.RuleFor(row => row.Key).NotEmpty().MaximumLength(WmsPricingLimits.MaxKeyLength).WithMessage("Jede Stufe braucht einen Schlüssel.");
                step.RuleFor(row => row.Description)
                    .NotEmpty().WithMessage("Jede Stufe braucht eine Bezeichnung.")
                    .MaximumLength(WmsValues.GroupNameMaxLength)
                    .WithMessage($"Die Bezeichnung einer Stufe darf höchstens {WmsValues.GroupNameMaxLength} Zeichen lang sein.");
                step.RuleFor(row => row.LineTypeNumber).GreaterThan(0).WithMessage("Jede Stufe braucht eine Auftragsart.");
            }).When(command => command.Input.Steps is not null);
            RuleForEach(command => command.Input.Distances).ChildRules(distance =>
            {
                distance.RuleFor(row => row.Key).NotEmpty().MaximumLength(WmsPricingLimits.MaxKeyLength).WithMessage("Jede Distanz braucht einen Schlüssel.");
                distance.RuleFor(row => row.Description)
                    .NotEmpty().WithMessage("Jede Distanz braucht eine Bezeichnung.")
                    .MaximumLength(WmsValues.GroupNameMaxLength)
                    .WithMessage($"Die Bezeichnung einer Distanz darf höchstens {WmsValues.GroupNameMaxLength} Zeichen lang sein.");
                distance.RuleFor(row => row.KmFrom).GreaterThanOrEqualTo(0m).WithMessage("«km von» ist mindestens 0.");
                distance.RuleFor(row => row.KmTo)
                    .GreaterThanOrEqualTo(row => row.KmFrom)
                    .WithMessage("«km bis» ist mindestens «km von».");
            }).When(command => command.Input.Distances is not null);
            RuleForEach(command => command.Input.StepGroups).ChildRules(group =>
            {
                group.RuleFor(row => row.StepKey).NotEmpty().WithMessage("Jede Stufengruppe verweist auf eine Stufe.");
                group.RuleFor(row => row.LineTypeNumber).GreaterThan(0).WithMessage("Jede Stufengruppe braucht eine Auftragsart.");
                group.RuleFor(row => row.Description)
                    .MaximumLength(WmsValues.GroupNameMaxLength)
                    .WithMessage($"Die Bezeichnung einer Stufengruppe darf höchstens {WmsValues.GroupNameMaxLength} Zeichen lang sein.");
            }).When(command => command.Input.StepGroups is not null);
            RuleForEach(command => command.Input.Prices).ChildRules(price =>
            {
                price.RuleFor(row => row.CategoryId).NotEmpty().WithMessage("Jeder Preis braucht eine Kategorie.");
                price.RuleFor(row => row.DistanceKey).NotEmpty().WithMessage("Jeder Preis braucht eine Distanz.");
                price.RuleFor(row => row.StepKey).NotEmpty().WithMessage("Jeder Preis braucht eine Stufe.");
                price.RuleFor(row => row.Price)
                    .InclusiveBetween(0m, WmsValues.MaxMoney)
                    .WithMessage("Ein Preis liegt zwischen 0 und dem Höchstbetrag.");
            }).When(command => command.Input.Prices is not null);
        });
    }
}

/// <summary>Preisberechnung je Kundenartikel.</summary>
public sealed class CalculateWmsPricesValidator : AbstractValidator<CalculateWmsPrices>
{
    public CalculateWmsPricesValidator()
    {
        RuleFor(query => query.ClientId).NotEmpty().WithMessage("Der Lagerkunde ist ein Pflichtfeld.");
        RuleFor(query => query.LineTypeNumber).GreaterThan(0).WithMessage("Die Auftragsart ist ein Pflichtfeld.");
        RuleFor(query => query.ItemIds)
            .NotNull().WithMessage("Die Kundenartikel fehlen.")
            .Must(ids => ids is null || ids.Count <= WmsPricingLimits.MaxItems)
            .WithMessage($"Höchstens {WmsPricingLimits.MaxItems} Kundenartikel je Berechnung.");
    }
}
