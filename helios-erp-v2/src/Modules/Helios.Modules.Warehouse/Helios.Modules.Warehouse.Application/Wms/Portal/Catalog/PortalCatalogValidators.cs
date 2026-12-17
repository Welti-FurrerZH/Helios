using FluentValidation;
using FluentValidation.Results;
using Helios.Modules.Warehouse.Application.Wms.Items;
using Helios.Modules.Warehouse.Domain.Wms.Portal;

namespace Helios.Modules.Warehouse.Application.Wms.Portal.Catalog;

// Prüfung der Anfragen der Stammdaten-Schnittstelle (400 mit Feld, WR-P58). Die Felder der Kundenartikel, Gruppen, Kategorien
// und Hersteller prüft dieselbe Regel wie die Maske (Teil 1, WmsItemValidators.cs); die Domäne sichert nach.

/// <summary>Adresssuche: Seiten zu höchstens 200 (WR-P27), Suchtexte begrenzt.</summary>
public sealed class SearchPortalAddressesValidator : AbstractValidator<SearchPortalAddresses>
{
    public SearchPortalAddressesValidator()
    {
        RuleFor(query => query.Page).InclusiveBetween(1, PortalCatalogLimits.MaxPage)
            .WithMessage($"Die Seite muss zwischen 1 und {PortalCatalogLimits.MaxPage} liegen.");
        RuleFor(query => query.PageSize).InclusiveBetween(1, PortalCatalogLimits.MaxPageSize)
            .WithMessage($"Eine Seite hat 1 bis {PortalCatalogLimits.MaxPageSize} Zeilen.");
        RuleFor(query => query)
            .Must(query => new[] { query.Name, query.Street, query.Zip, query.City }
                .All(text => (text ?? string.Empty).Length <= PortalCatalogLimits.MaxSearchLength))
            .OverridePropertyName("search")
            .WithMessage($"Ein Suchtext darf höchstens {PortalCatalogLimits.MaxSearchLength} Zeichen lang sein.");
    }
}

/// <summary>Eine Adresse.</summary>
public sealed class GetPortalAddressValidator : AbstractValidator<GetPortalAddress>
{
    public GetPortalAddressValidator()
    {
        RuleFor(query => query.Id).NotEmpty().WithMessage("Die Adresse ist ein Pflichtfeld.");
    }
}

/// <summary>Neue Adresse (WR-P25).</summary>
public sealed class CreatePortalAddressValidator : AbstractValidator<CreatePortalAddress>
{
    public CreatePortalAddressValidator()
    {
        RuleFor(command => command.Data).NotNull().WithMessage("Die Felder der Adresse fehlen.")
            .SetValidator(new PortalAddressDataValidator());
    }
}

/// <summary>Adresse ändern (WR-P25) mit Versionsmarke.</summary>
public sealed class UpdatePortalAddressValidator : AbstractValidator<UpdatePortalAddress>
{
    public UpdatePortalAddressValidator()
    {
        RuleFor(command => command.Id).NotEmpty().WithMessage("Die Adresse ist ein Pflichtfeld.");
        RuleFor(command => command.Data).NotNull().WithMessage("Die Felder der Adresse fehlen.")
            .SetValidator(new PortalAddressDataValidator());
    }
}

/// <summary>
/// Felder einer Adresse (WR-P25; <c>API/Models/AddressModels.cs</c>): Name Pflicht, Gebäude-Nr. ganzzahlig ab 0 oder leer, Längen
/// der Spalten von <c>wms_portal_addresses</c>, E-Mail in einfacher Form oder leer.
/// </summary>
public sealed class PortalAddressDataValidator : AbstractValidator<PortalAddressData>
{
    public PortalAddressDataValidator()
    {
        RuleFor(data => data.Name)
            .Must(text => !string.IsNullOrWhiteSpace(text)).WithMessage("Bitte einen Namen eingeben.")
            .Must(text => Fits(text, PortalLimits.AddressNameMaxLength))
            .WithMessage($"Der Name darf höchstens {PortalLimits.AddressNameMaxLength} Zeichen lang sein.");
        RuleFor(data => data.BuildingNumber).GreaterThanOrEqualTo(0).When(data => data.BuildingNumber is not null)
            .WithMessage("Die Gebäude-Nr. ist eine ganze Zahl ab 0.");
        RuleFor(data => data.CountryId).NotEqual(Guid.Empty).When(data => data.CountryId is not null)
            .WithMessage("Das Land ist nicht gültig.");
        Length(data => data.ShortName, PortalLimits.AddressShortNameMaxLength, "Der Kurzname");
        Length(data => data.FirstName, PortalLimits.AddressFirstNameMaxLength, "Der Vorname");
        Length(data => data.AddressLine1, PortalLimits.AddressLineMaxLength, "Die Adresszeile 1");
        Length(data => data.AddressLine2, PortalLimits.AddressLineMaxLength, "Die Adresszeile 2");
        Length(data => data.AddressLine3, PortalLimits.AddressLineMaxLength, "Die Adresszeile 3");
        Length(data => data.BuildingCode, PortalLimits.BuildingCodeMaxLength, "Der Gebäudecode");
        Length(data => data.Zip, PortalLimits.ZipMaxLength, "Die PLZ");
        Length(data => data.City, PortalLimits.CityMaxLength, "Der Ort");
        Length(data => data.Phone, PortalLimits.PhoneMaxLength, "Das Telefon");
        Length(data => data.Mobile, PortalLimits.PhoneMaxLength, "Das Mobile");
        Length(data => data.Web, PortalLimits.WebMaxLength, "Die Webadresse");
        RuleFor(data => data.Email)
            .Must(text => string.IsNullOrWhiteSpace(text) || PortalText.IsEmail(text.Trim()))
            .WithMessage("Die E-Mail-Adresse ist nicht gültig.");
    }

    private void Length(System.Linq.Expressions.Expression<Func<PortalAddressData, string>> field, int maxLength, string label) =>
        RuleFor(field).Must(text => Fits(text, maxLength)).WithMessage($"{label} darf höchstens {maxLength} Zeichen lang sein.");

    private static bool Fits(string? text, int maxLength) => (text ?? string.Empty).Trim().Length <= maxLength;
}

/// <summary>Artikelliste: Seiten (WR-P31), Sortierung aus fester Liste (S8), Suchtexte begrenzt.</summary>
public sealed class PortalItemQueryValidator : AbstractValidator<PortalItemQuery>
{
    public PortalItemQueryValidator()
    {
        RuleFor(query => query.Page).InclusiveBetween(1, PortalCatalogLimits.MaxPage)
            .WithMessage($"Die Seite muss zwischen 1 und {PortalCatalogLimits.MaxPage} liegen.");
        RuleFor(query => query.PageSize).InclusiveBetween(1, PortalCatalogLimits.MaxPageSize)
            .WithMessage($"Eine Seite hat 1 bis {PortalCatalogLimits.MaxPageSize} Zeilen.");
        RuleFor(query => query.SortBy).Must(sortBy => PortalItemSorts.TryParse(sortBy, out _))
            .WithMessage($"Sortiert wird nur nach {string.Join(", ", PortalItemSorts.All)}.");
        RuleFor(query => query.Number).MaximumLength(PortalCatalogLimits.MaxSearchLength)
            .WithMessage($"Die Artikel-Nr. darf höchstens {PortalCatalogLimits.MaxSearchLength} Zeichen lang sein.");
        RuleFor(query => query.Search).MaximumLength(PortalCatalogLimits.MaxSearchLength)
            .WithMessage($"Der Suchtext darf höchstens {PortalCatalogLimits.MaxSearchLength} Zeichen lang sein.");
    }
}

/// <summary>Ein Artikel.</summary>
public sealed class GetPortalItemValidator : AbstractValidator<GetPortalItem>
{
    public GetPortalItemValidator()
    {
        RuleFor(query => query.Id).NotEmpty().WithMessage("Der Artikel ist ein Pflichtfeld.");
    }
}

/// <summary>Felder eines Artikels wie in der Maske (Teil 1); beim Ändern ist die Versionsmarke Pflicht.</summary>
public sealed class SavePortalItemValidator : AbstractValidator<SavePortalItem>
{
    private static readonly SaveWmsItemValidator Inner = new();

    public SavePortalItemValidator()
    {
        RuleFor(command => command).Custom((command, context) => PortalValidation.Forward(
            Inner.Validate(new SaveWmsItem(PortalValidation.ClientPlaceholder, command.Id, command.Version, command.Input)), context));
    }
}

/// <summary>Neues Bild: Artikel, Inhalt, Längen wie in der Maske (Art und Grösse prüft der Handler am Inhalt).</summary>
public sealed class AddPortalItemPictureValidator : AbstractValidator<AddPortalItemPicture>
{
    private static readonly UploadWmsItemPictureValidator Inner = new();

    public AddPortalItemPictureValidator()
    {
        RuleFor(command => command).Custom((command, context) => PortalValidation.Forward(
            Inner.Validate(new UploadWmsItemPicture(command.ItemId, command.FileName, command.ContentType, command.Description, command.Content)), context));
    }
}

/// <summary>Bild entfernen.</summary>
public sealed class RemovePortalItemPictureValidator : AbstractValidator<RemovePortalItemPicture>
{
    public RemovePortalItemPictureValidator()
    {
        RuleFor(command => command.ItemId).NotEmpty().WithMessage("Der Artikel ist ein Pflichtfeld.");
        RuleFor(command => command.PictureId).NotEmpty().WithMessage("Das Bild ist ein Pflichtfeld.");
    }
}

/// <summary>Bild lesen.</summary>
public sealed class OpenPortalItemPictureValidator : AbstractValidator<OpenPortalItemPicture>
{
    public OpenPortalItemPictureValidator()
    {
        RuleFor(query => query.ItemId).NotEmpty().WithMessage("Der Artikel ist ein Pflichtfeld.");
        RuleFor(query => query.PictureId).NotEmpty().WithMessage("Das Bild ist ein Pflichtfeld.");
        RuleFor(query => query.Size).IsInEnum().WithMessage("Die Grösse ist «preview» oder «original».");
    }
}

/// <summary>Gruppen: Suchtext begrenzt.</summary>
public sealed class ListPortalItemGroupsValidator : AbstractValidator<ListPortalItemGroups>
{
    public ListPortalItemGroupsValidator()
    {
        RuleFor(query => query.Search).MaximumLength(PortalCatalogLimits.MaxSearchLength)
            .WithMessage($"Der Suchtext darf höchstens {PortalCatalogLimits.MaxSearchLength} Zeichen lang sein.");
    }
}

/// <summary>Kategorien: Suchtext begrenzt.</summary>
public sealed class ListPortalItemCategoriesValidator : AbstractValidator<ListPortalItemCategories>
{
    public ListPortalItemCategoriesValidator()
    {
        RuleFor(query => query.Search).MaximumLength(PortalCatalogLimits.MaxSearchLength)
            .WithMessage($"Der Suchtext darf höchstens {PortalCatalogLimits.MaxSearchLength} Zeichen lang sein.");
    }
}

/// <summary>Hersteller: Suchtext begrenzt.</summary>
public sealed class ListPortalManufacturersValidator : AbstractValidator<ListPortalManufacturers>
{
    public ListPortalManufacturersValidator()
    {
        RuleFor(query => query.Company).MaximumLength(PortalCatalogLimits.MaxSearchLength)
            .WithMessage($"Der Suchtext darf höchstens {PortalCatalogLimits.MaxSearchLength} Zeichen lang sein.");
    }
}

/// <summary>Felder einer Gruppe wie in der Maske (Teil 1, WR-15).</summary>
public sealed class SavePortalItemGroupValidator : AbstractValidator<SavePortalItemGroup>
{
    private static readonly SaveWmsItemGroupValidator Inner = new();

    public SavePortalItemGroupValidator()
    {
        RuleFor(command => command.Id).NotEqual(Guid.Empty).WithMessage("Die Gruppe ist ungültig.");
        RuleFor(command => command).Custom((command, context) => PortalValidation.Forward(
            Inner.Validate(new SaveWmsItemGroup(PortalValidation.ClientPlaceholder, command.Id, command.Input)), context));
    }
}

/// <summary>Felder einer Kategorie wie in der Maske (Teil 1, WR-15).</summary>
public sealed class SavePortalItemCategoryValidator : AbstractValidator<SavePortalItemCategory>
{
    private static readonly SaveWmsItemCategoryValidator Inner = new();

    public SavePortalItemCategoryValidator()
    {
        RuleFor(command => command.Id).NotEqual(Guid.Empty).WithMessage("Die Kategorie ist ungültig.");
        RuleFor(command => command).Custom((command, context) => PortalValidation.Forward(
            Inner.Validate(new SaveWmsItemCategory(PortalValidation.ClientPlaceholder, command.Id, command.Input)), context));
    }
}

/// <summary>Felder eines Herstellers wie in Teil 1 (Firma oder Name Pflicht).</summary>
public sealed class SavePortalManufacturerValidator : AbstractValidator<SavePortalManufacturer>
{
    private static readonly SaveWmsManufacturerValidator Inner = new();

    public SavePortalManufacturerValidator()
    {
        RuleFor(command => command.Id).NotEqual(Guid.Empty).WithMessage("Der Hersteller ist ungültig.");
        RuleFor(command => command).Custom((command, context) => PortalValidation.Forward(
            Inner.Validate(new SaveWmsManufacturer(PortalValidation.ClientPlaceholder, command.Id, command.Input)), context));
    }
}

/// <summary>Übernimmt die Befunde der Prüfung von Teil 1 (gleiche Feldnamen, ohne den Lagerkunden, den das Konto bestimmt).</summary>
internal static class PortalValidation
{
    /// <summary>Platzhalter für den Lagerkunden: die Prüfregel von Teil 1 verlangt ihn, das Portal nimmt ihn aus dem Konto.</summary>
    public static readonly Guid ClientPlaceholder = new("00000000-0000-4000-8000-0000000000aa");

    public static void Forward<T>(ValidationResult inner, ValidationContext<T> context)
    {
        foreach (var failure in inner.Errors.Where(failure => failure.PropertyName != "ClientId"))
        {
            context.AddFailure(new ValidationFailure(failure.PropertyName, failure.ErrorMessage, failure.AttemptedValue));
        }
    }
}
