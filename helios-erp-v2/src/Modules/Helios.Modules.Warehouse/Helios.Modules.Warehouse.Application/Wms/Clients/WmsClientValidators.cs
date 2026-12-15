using FluentValidation;
using Helios.Modules.Warehouse.Domain.Wms;

namespace Helios.Modules.Warehouse.Application.Wms.Clients;

/// <summary>Eingaben der Liste der Lagerkunden.</summary>
public sealed class SearchWmsClientsValidator : AbstractValidator<SearchWmsClients>
{
    public SearchWmsClientsValidator()
    {
        RuleFor(query => query.Search)
            .MaximumLength(WmsClientLimits.MaxSearchLength)
            .WithMessage($"Der Suchtext darf höchstens {WmsClientLimits.MaxSearchLength} Zeichen lang sein.");
        RuleFor(query => query.Page)
            .LessThanOrEqualTo(WmsClientLimits.MaxPage)
            .WithMessage($"Die Seite darf höchstens {WmsClientLimits.MaxPage} sein.");
    }
}

/// <summary>Ein Lagerkunde.</summary>
public sealed class GetWmsClientValidator : AbstractValidator<GetWmsClient>
{
    public GetWmsClientValidator()
    {
        RuleFor(query => query.Id).NotEmpty().WithMessage("Der Lagerkunde ist ein Pflichtfeld.");
    }
}

/// <summary>Felder eines Lagerkunden (WR-01, WR-05); Pflicht und Längen prüft auch die Domäne.</summary>
public sealed class SaveWmsClientValidator : AbstractValidator<SaveWmsClient>
{
    public SaveWmsClientValidator()
    {
        RuleFor(command => command.Id).NotEqual(Guid.Empty).WithMessage("Der Lagerkunde ist ungültig.");
        RuleFor(command => command.ExpectedVersion)
            .NotNull()
            .When(command => command.Id is not null)
            .WithMessage("Beim Ändern ist die Versionsmarke Pflicht.");
        RuleFor(command => command.Input).NotNull().WithMessage("Die Felder des Lagerkunden fehlen.");
        When(command => command.Input is not null, () =>
        {
            RuleFor(command => command.Input.Number).GreaterThan(0).WithMessage("Die Nummer muss grösser als 0 sein.");
            RuleFor(command => command.Input.Abbreviation)
                .NotEmpty().WithMessage("Bitte ein Kürzel eingeben.")
                .MaximumLength(WmsValues.AbbreviationMaxLength)
                .WithMessage($"Das Kürzel darf höchstens {WmsValues.AbbreviationMaxLength} Zeichen lang sein.");
            RuleFor(command => command.Input.Name)
                .NotEmpty().WithMessage("Bitte einen Namen eingeben.")
                .MaximumLength(WmsValues.NameMaxLength)
                .WithMessage($"Der Name darf höchstens {WmsValues.NameMaxLength} Zeichen lang sein.");
            RuleFor(command => command.Input.CustomerId).NotEmpty().WithMessage("Bitte einen Kunden wählen.");
            RuleFor(command => command.Input.DepartmentId).NotEmpty().WithMessage("Bitte einen Bereich wählen.");
            RuleFor(command => command.Input.BranchId).NotEmpty().WithMessage("Bitte eine Sparte wählen.");
            RuleFor(command => command.Input.Email)
                .MaximumLength(WmsValues.EmailMaxLength)
                .WithMessage($"Die E-Mail-Adresse darf höchstens {WmsValues.EmailMaxLength} Zeichen lang sein.")
                .EmailAddress()
                .When(command => !string.IsNullOrWhiteSpace(command.Input.Email))
                .WithMessage("Die E-Mail-Adresse ist ungültig.");
            RuleFor(command => command.Input.OrderGroup)
                .MaximumLength(WmsValues.OrderGroupMaxLength)
                .WithMessage($"Der Standort darf höchstens {WmsValues.OrderGroupMaxLength} Zeichen lang sein.");
            RuleFor(command => command.Input.Notes)
                .MaximumLength(WmsClientLimits.MaxNotesLength)
                .WithMessage($"Die Notizen dürfen höchstens {WmsClientLimits.MaxNotesLength} Zeichen lang sein.");
            RuleFor(command => command.Input.Texts)
                .Must(texts => texts is null || texts.All(text => text is not null && WmsValues.Languages.Contains((text.Language ?? string.Empty).Trim().ToLowerInvariant())))
                .WithMessage("Texte gibt es nur in Deutsch (de), Französisch (fr), Italienisch (it) und Englisch (en).")
                .Must(texts => texts is null || texts.Select(text => (text?.Language ?? string.Empty).Trim().ToLowerInvariant()).Distinct().Count() == texts.Count)
                .WithMessage("Jede Sprache darf nur einmal vorkommen.")
                .Must(texts => texts is null || texts.All(text => text is null || TextsFit(text)))
                .WithMessage($"Ein Text des Lagerkunden darf höchstens {WmsClientLimits.MaxTextLength} Zeichen lang sein.");
        });
    }

    private static bool TextsFit(WmsClientTextDto text) =>
        (text.DisplayName ?? string.Empty).Length <= WmsValues.NameMaxLength
        && (text.DocumentHeader ?? string.Empty).Length <= WmsClientLimits.MaxTextLength
        && (text.Terms ?? string.Empty).Length <= WmsClientLimits.MaxTextLength
        && (text.DocumentFooter ?? string.Empty).Length <= WmsClientLimits.MaxTextLength;
}

/// <summary>Löschen eines Lagerkunden.</summary>
public sealed class DeleteWmsClientValidator : AbstractValidator<DeleteWmsClient>
{
    public DeleteWmsClientValidator()
    {
        RuleFor(command => command.Id).NotEmpty().WithMessage("Der Lagerkunde ist ein Pflichtfeld.");
    }
}

/// <summary>Felder einer Sparte (WR-03).</summary>
public sealed class SaveWmsClientBranchValidator : AbstractValidator<SaveWmsClientBranch>
{
    public SaveWmsClientBranchValidator()
    {
        RuleFor(command => command.ClientId).NotEmpty().WithMessage("Der Lagerkunde ist ein Pflichtfeld.");
        RuleFor(command => command.BranchId).NotEqual(Guid.Empty).WithMessage("Die Sparte ist ungültig.");
        RuleFor(command => command.Number).GreaterThan(0).WithMessage("Die Nummer der Sparte muss grösser als 0 sein.");
        RuleFor(command => command.Name)
            .NotEmpty().WithMessage("Bitte einen Namen eingeben.")
            .MaximumLength(WmsValues.NameMaxLength)
            .WithMessage($"Der Name darf höchstens {WmsValues.NameMaxLength} Zeichen lang sein.");
        RuleFor(command => command.Abbreviation)
            .MaximumLength(WmsValues.AbbreviationMaxLength)
            .WithMessage($"Das Kürzel darf höchstens {WmsValues.AbbreviationMaxLength} Zeichen lang sein.");
        RuleFor(command => command.Notes)
            .MaximumLength(WmsClientLimits.MaxNotesLength)
            .WithMessage($"Die Notizen dürfen höchstens {WmsClientLimits.MaxNotesLength} Zeichen lang sein.");
    }
}

/// <summary>Löschen einer Sparte.</summary>
public sealed class DeleteWmsClientBranchValidator : AbstractValidator<DeleteWmsClientBranch>
{
    public DeleteWmsClientBranchValidator()
    {
        RuleFor(command => command.ClientId).NotEmpty().WithMessage("Der Lagerkunde ist ein Pflichtfeld.");
        RuleFor(command => command.BranchId).NotEmpty().WithMessage("Die Sparte ist ein Pflichtfeld.");
    }
}

/// <summary>Standort eines Scanner-Benutzers.</summary>
public sealed class SetWmsUserOrderGroupValidator : AbstractValidator<SetWmsUserOrderGroup>
{
    public SetWmsUserOrderGroupValidator()
    {
        RuleFor(command => command.UserId).NotEmpty().WithMessage("Der Benutzer ist ein Pflichtfeld.");
        RuleFor(command => command.OrderGroup)
            .MaximumLength(WmsValues.OrderGroupMaxLength)
            .WithMessage($"Der Standort darf höchstens {WmsValues.OrderGroupMaxLength} Zeichen lang sein.");
    }
}
