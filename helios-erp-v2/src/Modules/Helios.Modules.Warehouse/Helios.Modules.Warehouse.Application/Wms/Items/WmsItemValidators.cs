using FluentValidation;
using Helios.Modules.Warehouse.Domain.Wms;

namespace Helios.Modules.Warehouse.Application.Wms.Items;

/// <summary>Suche der Kundenartikel.</summary>
public sealed class SearchWmsItemsValidator : AbstractValidator<SearchWmsItems>
{
    public SearchWmsItemsValidator()
    {
        RuleFor(query => query.ClientId).NotEmpty().WithMessage("Der Lagerkunde ist ein Pflichtfeld.");
        RuleFor(query => query.Search)
            .MaximumLength(WmsItemLimits.MaxSearchLength)
            .WithMessage($"Der Suchtext darf höchstens {WmsItemLimits.MaxSearchLength} Zeichen lang sein.");
        RuleFor(query => query.SerialNumber)
            .MaximumLength(WmsItemLimits.MaxSearchLength)
            .WithMessage($"Die Seriennummer darf höchstens {WmsItemLimits.MaxSearchLength} Zeichen lang sein.");
        RuleFor(query => query.Page)
            .LessThanOrEqualTo(WmsItemLimits.MaxPage)
            .WithMessage($"Die Seite darf höchstens {WmsItemLimits.MaxPage} sein.");
    }
}

/// <summary>Ein Kundenartikel.</summary>
public sealed class GetWmsItemValidator : AbstractValidator<GetWmsItem>
{
    public GetWmsItemValidator()
    {
        RuleFor(query => query.Id).NotEmpty().WithMessage("Der Kundenartikel ist ein Pflichtfeld.");
    }
}

/// <summary>Felder eines Kundenartikels (Längen; Mengen und Pflicht prüft auch die Domäne, WR-11, WR-12).</summary>
public sealed class SaveWmsItemValidator : AbstractValidator<SaveWmsItem>
{
    public SaveWmsItemValidator()
    {
        RuleFor(command => command.ClientId).NotEmpty().WithMessage("Der Lagerkunde ist ein Pflichtfeld.");
        RuleFor(command => command.Id).NotEqual(Guid.Empty).WithMessage("Der Kundenartikel ist ungültig.");
        RuleFor(command => command.ExpectedVersion)
            .NotNull()
            .When(command => command.Id is not null)
            .WithMessage("Beim Ändern ist die Versionsmarke Pflicht.");
        RuleFor(command => command.Input).NotNull().WithMessage("Die Felder des Kundenartikels fehlen.");
        When(command => command.Input is not null, () =>
        {
            RuleFor(command => command.Input.Number)
                .NotEmpty().WithMessage("Bitte eine Artikelnummer eingeben.")
                .MaximumLength(WmsValues.ItemNumberMaxLength)
                .WithMessage($"Die Artikelnummer darf höchstens {WmsValues.ItemNumberMaxLength} Zeichen lang sein.");
            RuleFor(command => command.Input.Name).NotNull().WithMessage("Bitte eine Bezeichnung eingeben.");
            RuleFor(command => command.Input.Name.De)
                .NotEmpty().WithMessage("Bitte eine Bezeichnung eingeben.")
                .When(command => command.Input.Name is not null);
            RuleFor(command => command.Input.Name)
                .Must(texts => texts is null || Fits(texts, WmsValues.ItemNameMaxLength))
                .WithMessage($"Eine Bezeichnung darf höchstens {WmsValues.ItemNameMaxLength} Zeichen lang sein.");
            RuleFor(command => command.Input.Description)
                .Must(texts => texts is null || Fits(texts, WmsItemLimits.MaxLongTextLength))
                .WithMessage($"Eine Beschreibung darf höchstens {WmsItemLimits.MaxLongTextLength} Zeichen lang sein.");
            RuleFor(command => command.Input)
                .Must(input => new[] { input.Number1, input.Number2, input.Number3, input.Number4 }
                    .All(number => (number ?? string.Empty).Length <= WmsValues.ItemNumberMaxLength))
                .WithMessage($"Die Nummern 1 bis 4 dürfen höchstens {WmsValues.ItemNumberMaxLength} Zeichen lang sein.");
            RuleFor(command => command.Input)
                .Must(input => new[] { input.Color, input.Material, input.Owner }
                    .All(text => (text ?? string.Empty).Length <= WmsValues.ShortTextMaxLength))
                .WithMessage($"Farbe, Material und Besitzer dürfen höchstens {WmsValues.ShortTextMaxLength} Zeichen lang sein.");
            RuleFor(command => command.Input.MaxQuantity)
                .Must((command, max) => max == 0m || max >= command.Input.MinQuantity)
                .WithMessage("Der Höchstbestand ist 0 (ohne Grenze) oder mindestens der Mindestbestand.");
            RuleFor(command => command.Input)
                .Must(input => new[] { input.Volume, input.Width, input.Length, input.Height, input.Weight, input.MinQuantity, input.MaxQuantity, input.QuantityPerBox }
                    .All(value => value >= 0m))
                .WithMessage("Mengen und Masse sind mindestens 0.");
        });
    }

    private static bool Fits(WmsTexts texts, int maxLength) =>
        (texts.De ?? string.Empty).Length <= maxLength
        && (texts.En ?? string.Empty).Length <= maxLength
        && (texts.Fr ?? string.Empty).Length <= maxLength
        && (texts.It ?? string.Empty).Length <= maxLength;
}

/// <summary>Löschen eines Kundenartikels.</summary>
public sealed class DeleteWmsItemValidator : AbstractValidator<DeleteWmsItem>
{
    public DeleteWmsItemValidator()
    {
        RuleFor(command => command.Id).NotEmpty().WithMessage("Der Kundenartikel ist ein Pflichtfeld.");
    }
}

/// <summary>Felder einer Gruppe (WR-15).</summary>
public sealed class SaveWmsItemGroupValidator : AbstractValidator<SaveWmsItemGroup>
{
    public SaveWmsItemGroupValidator()
    {
        RuleFor(command => command.ClientId).NotEmpty().WithMessage("Der Lagerkunde ist ein Pflichtfeld.");
        RuleFor(command => command.Input).NotNull().WithMessage("Die Felder der Gruppe fehlen.");
        When(command => command.Input is not null, () =>
        {
            RuleFor(command => command.Input.Number)
                .MaximumLength(WmsValues.GroupNumberMaxLength)
                .WithMessage($"Die Nummer darf höchstens {WmsValues.GroupNumberMaxLength} Zeichen lang sein.");
            RuleFor(command => command.Input.Name).NotNull().WithMessage("Bitte einen Namen eingeben.");
            RuleFor(command => command.Input.Name.De)
                .NotEmpty().WithMessage("Bitte einen Namen eingeben.")
                .MaximumLength(WmsValues.GroupNameMaxLength)
                .WithMessage($"Der Name darf höchstens {WmsValues.GroupNameMaxLength} Zeichen lang sein.")
                .When(command => command.Input.Name is not null);
            RuleFor(command => command.Input.TypeNumber)
                .GreaterThan(0)
                .When(command => command.Input.TypeNumber is not null)
                .WithMessage("Der Typ der Gruppe ist ungültig.");
        });
    }
}

/// <summary>Felder einer Kategorie (WR-15).</summary>
public sealed class SaveWmsItemCategoryValidator : AbstractValidator<SaveWmsItemCategory>
{
    public SaveWmsItemCategoryValidator()
    {
        RuleFor(command => command.ClientId).NotEmpty().WithMessage("Der Lagerkunde ist ein Pflichtfeld.");
        RuleFor(command => command.Input).NotNull().WithMessage("Die Felder der Kategorie fehlen.");
        When(command => command.Input is not null, () =>
        {
            RuleFor(command => command.Input.Number)
                .MaximumLength(WmsValues.GroupNumberMaxLength)
                .WithMessage($"Die Nummer darf höchstens {WmsValues.GroupNumberMaxLength} Zeichen lang sein.");
            RuleFor(command => command.Input.Name).NotNull().WithMessage("Bitte einen Namen eingeben.");
            RuleFor(command => command.Input.Name.De)
                .NotEmpty().WithMessage("Bitte einen Namen eingeben.")
                .MaximumLength(WmsValues.GroupNameMaxLength)
                .WithMessage($"Der Name darf höchstens {WmsValues.GroupNameMaxLength} Zeichen lang sein.")
                .When(command => command.Input.Name is not null);
        });
    }
}

/// <summary>Felder eines Herstellers (Firma oder Name Pflicht prüft die Domäne).</summary>
public sealed class SaveWmsManufacturerValidator : AbstractValidator<SaveWmsManufacturer>
{
    public SaveWmsManufacturerValidator()
    {
        RuleFor(command => command.ClientId).NotEmpty().WithMessage("Der Lagerkunde ist ein Pflichtfeld.");
        RuleFor(command => command.Input).NotNull().WithMessage("Die Felder des Herstellers fehlen.");
        When(command => command.Input is not null, () =>
        {
            RuleFor(command => command.Input)
                .Must(input => !string.IsNullOrWhiteSpace(input.Company) || !string.IsNullOrWhiteSpace(input.Name))
                .WithMessage("Bitte eine Firma oder einen Namen eingeben.");
            RuleFor(command => command.Input)
                .Must(input => new[] { input.Company, input.Name }.All(text => (text ?? string.Empty).Length <= WmsValues.NameMaxLength))
                .WithMessage($"Firma und Name dürfen höchstens {WmsValues.NameMaxLength} Zeichen lang sein.");
            RuleFor(command => command.Input)
                .Must(input => new[] { input.Street, input.Street2, input.City }.All(text => (text ?? string.Empty).Length <= WmsValues.AddressLineMaxLength))
                .WithMessage($"Strasse und Ort dürfen höchstens {WmsValues.AddressLineMaxLength} Zeichen lang sein.");
            RuleFor(command => command.Input.Zip)
                .MaximumLength(WmsValues.PostalCodeMaxLength)
                .WithMessage($"Die PLZ darf höchstens {WmsValues.PostalCodeMaxLength} Zeichen lang sein.");
            RuleFor(command => command.Input.Email)
                .MaximumLength(WmsValues.EmailMaxLength)
                .WithMessage($"Die E-Mail-Adresse darf höchstens {WmsValues.EmailMaxLength} Zeichen lang sein.");
        });
    }
}

/// <summary>Neues Bild (WR-16; Art und Grösse prüft der Katalog am Inhalt).</summary>
public sealed class UploadWmsItemPictureValidator : AbstractValidator<UploadWmsItemPicture>
{
    public UploadWmsItemPictureValidator()
    {
        RuleFor(command => command.ItemId).NotEmpty().WithMessage("Der Kundenartikel ist ein Pflichtfeld.");
        RuleFor(command => command.Content).NotEmpty().WithMessage("Das Bild ist leer.");
        RuleFor(command => command.FileName)
            .MaximumLength(WmsValues.NameMaxLength)
            .WithMessage($"Der Dateiname darf höchstens {WmsValues.NameMaxLength} Zeichen lang sein.");
        RuleFor(command => command.Description)
            .MaximumLength(WmsItemLimits.MaxPictureDescriptionLength)
            .WithMessage($"Die Beschreibung darf höchstens {WmsItemLimits.MaxPictureDescriptionLength} Zeichen lang sein.");
    }
}

/// <summary>Inhalt eines Bildes des Kundenartikels.</summary>
public sealed class GetWmsItemPictureContentValidator : AbstractValidator<GetWmsItemPictureContent>
{
    public GetWmsItemPictureContentValidator()
    {
        RuleFor(query => query.ItemId).NotEmpty().WithMessage("Der Kundenartikel ist ein Pflichtfeld.");
        RuleFor(query => query.PictureId).NotEmpty().WithMessage("Das Bild ist ein Pflichtfeld.");
    }
}

/// <summary>Entfernen eines Bildes des Kundenartikels.</summary>
public sealed class DeleteWmsItemPictureValidator : AbstractValidator<DeleteWmsItemPicture>
{
    public DeleteWmsItemPictureValidator()
    {
        RuleFor(command => command.ItemId).NotEmpty().WithMessage("Der Kundenartikel ist ein Pflichtfeld.");
        RuleFor(command => command.PictureId).NotEmpty().WithMessage("Das Bild ist ein Pflichtfeld.");
    }
}
