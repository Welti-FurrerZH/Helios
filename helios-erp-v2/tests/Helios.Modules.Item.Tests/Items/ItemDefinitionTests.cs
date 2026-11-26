using FluentAssertions;
using Helios.Modules.Item.Domain.Categories;
using Helios.Modules.Item.Domain.Groups;
using Helios.Modules.Item.Domain.Items;
using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.ValueObjects;

namespace Helios.Modules.Item.Tests.Items;

public sealed class ItemDefinitionTests
{
    private static ItemDefinition Carton() =>
        ItemDefinition.Create(ItemId.New(), new ItemValues { Name = "Umzugskarton", Number = "1000", PurchasePrice = 2.5m });

    [Fact]
    public void Create_normalisiert_Eingaben_und_uebernimmt_alle_Angaben()
    {
        var groupId = ItemGroupId.New();
        var categoryId = ItemCategoryId.New();
        var ledgerDomestic = Guid.NewGuid();
        var ledgerExport = Guid.NewGuid();
        var vatDomestic = Guid.NewGuid();
        var vatExport = Guid.NewGuid();
        var employeeFunction = Guid.NewGuid();
        var vehicleFunction = Guid.NewGuid();
        var department = Guid.NewGuid();

        var item = ItemDefinition.Create(
            ItemId.New(),
            new ItemValues
            {
                Name = "  Umzugs-\r\n  karton  gross ",
                Description = "  Zeile 1\r\nZeile 2  ",
                Number = " 1000 ",
                Number1 = " A ",
                Number2 = " B ",
                Number3 = " C ",
                Number4 = " D ",
                GroupId = groupId,
                CategoryId = categoryId,
                UnitNumber = 3,
                Manufacturer = "  Kartonage   AG ",
                PurchasePrice = 2.5m,
                ValuePrice = 4.75m,
                Volume = 0.12m,
                MinQuantity = 100m,
                QuantityOnPallet = 250m,
                LedgerAccountDomesticId = ledgerDomestic,
                LedgerAccountExportId = ledgerExport,
                VatCodeDomesticId = vatDomestic,
                VatCodeExportId = vatExport,
                EmployeeFunctionId = employeeFunction,
                VehicleFunctionId = vehicleFunction,
                DepartmentId = department,
                IsDiscountAllowed = true,
                IsFlatPrice = true,
                IsOverwritable = true,
                HasSerialNumbers = true,
                IsWarehouseBox = true,
                PrintOnEmptyMaterialSlip = true,
                IsActive = false,
            },
            legacyId: 42);

        item.Name.Should().Be("Umzugs- karton gross", "Zeilenumbrüche und mehrfacher Leerraum werden zu einem Leerzeichen");
        item.Description.Should().Be("Zeile 1\nZeile 2");
        item.Number.Should().Be("1000");
        item.Number1.Should().Be("A");
        item.Number2.Should().Be("B");
        item.Number3.Should().Be("C");
        item.Number4.Should().Be("D");
        item.GroupId.Should().Be(groupId);
        item.CategoryId.Should().Be(categoryId);
        item.UnitNumber.Should().Be(3);
        item.Manufacturer.Should().Be("Kartonage AG");
        item.PurchasePrice.Should().Be(2.5m);
        item.ValuePrice.Should().Be(4.75m);
        item.Volume.Should().Be(0.12m);
        item.MinQuantity.Should().Be(100m);
        item.QuantityOnPallet.Should().Be(250m);
        item.LedgerAccountDomesticId.Should().Be(ledgerDomestic);
        item.LedgerAccountExportId.Should().Be(ledgerExport);
        item.VatCodeDomesticId.Should().Be(vatDomestic);
        item.VatCodeExportId.Should().Be(vatExport);
        item.EmployeeFunctionId.Should().Be(employeeFunction);
        item.VehicleFunctionId.Should().Be(vehicleFunction);
        item.DepartmentId.Should().Be(department);
        item.IsDiscountAllowed.Should().BeTrue();
        item.IsFlatPrice.Should().BeTrue();
        item.IsOverwritable.Should().BeTrue();
        item.HasSerialNumbers.Should().BeTrue();
        item.IsWarehouseBox.Should().BeTrue();
        item.PrintOnEmptyMaterialSlip.Should().BeTrue();
        item.IsActive.Should().BeFalse();
        item.LegacyId.Should().Be(42);
        item.IsDeleted.Should().BeFalse();
    }

    [Fact]
    public void Create_ohne_weitere_Angaben_ist_aktiv_und_hat_keine_Verweise()
    {
        var item = ItemDefinition.Create(ItemId.New(), new ItemValues { Name = "Karton" });

        item.IsActive.Should().BeTrue("ein neuer Artikel soll in den Auswahllisten erscheinen");
        item.Number.Should().BeEmpty();
        item.Description.Should().BeEmpty();
        item.Manufacturer.Should().BeEmpty();
        item.GroupId.Should().BeNull();
        item.CategoryId.Should().BeNull();
        item.UnitNumber.Should().Be(ItemDefinition.NoUnit);
        item.LedgerAccountDomesticId.Should().BeNull();
        item.LegacyId.Should().BeNull();
    }

    [Fact]
    public void Create_mit_leerer_Id_wird_abgelehnt()
    {
        var act = () => ItemDefinition.Create(ItemId.Empty, new ItemValues { Name = "Karton" });

        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Leere_Ids_gelten_als_kein_Verweis()
    {
        var item = ItemDefinition.Create(
            ItemId.New(),
            new ItemValues
            {
                Name = "Karton",
                GroupId = ItemGroupId.Empty,
                CategoryId = ItemCategoryId.Empty,
                LedgerAccountDomesticId = Guid.Empty,
                VatCodeExportId = Guid.Empty,
                DepartmentId = Guid.Empty,
            });

        item.GroupId.Should().BeNull();
        item.CategoryId.Should().BeNull();
        item.LedgerAccountDomesticId.Should().BeNull();
        item.VatCodeExportId.Should().BeNull();
        item.DepartmentId.Should().BeNull();
    }

    [Fact]
    public void Change_mit_zu_langer_Bezeichnung_wird_abgelehnt_und_laesst_den_Artikel_unveraendert()
    {
        var item = Carton();

        var act = () => item.Change(new ItemValues
        {
            Name = new string('x', ItemDefinition.NameMaxLength + 1),
            Number = "2000",
        });

        act.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("item.item.name_too_long");
        item.Name.Should().Be("Umzugskarton");
        item.Number.Should().Be("1000");
    }

    [Theory]
    [InlineData(51, "item.item.number_too_long")]
    [InlineData(50, null)]
    public void Artikelnummer_darf_hoechstens_50_Zeichen_lang_sein(int length, string? expectedRule)
    {
        var act = () => ItemDefinition.Create(ItemId.New(), new ItemValues { Name = "Karton", Number3 = new string('9', length) });

        if (expectedRule is null)
        {
            act.Should().NotThrow();
        }
        else
        {
            act.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be(expectedRule);
        }
    }

    [Fact]
    public void Negative_Betraege_und_Mengen_werden_abgelehnt()
    {
        var price = () => ItemDefinition.Create(ItemId.New(), new ItemValues { Name = "Karton", PurchasePrice = -0.01m });
        var quantity = () => ItemDefinition.Create(ItemId.New(), new ItemValues { Name = "Karton", MinQuantity = -1m });

        price.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("item.item.amount_out_of_range");
        quantity.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("item.item.amount_out_of_range");
    }

    [Fact]
    public void Volumen_ist_auf_10000_begrenzt()
    {
        var allowed = () => ItemDefinition.Create(ItemId.New(), new ItemValues { Name = "Container", Volume = ItemDefinition.VolumeMax });
        var tooLarge = () => ItemDefinition.Create(ItemId.New(), new ItemValues { Name = "Container", Volume = ItemDefinition.VolumeMax + 0.01m });

        allowed.Should().NotThrow();
        tooLarge.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("item.item.amount_out_of_range");
    }

    [Fact]
    public void Mehr_als_zwei_Nachkommastellen_werden_abgelehnt()
    {
        var act = () => ItemDefinition.Create(ItemId.New(), new ItemValues { Name = "Karton", ValuePrice = 1.005m });

        act.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("item.item.amount_precision");
    }

    [Fact]
    public void Betrag_ueber_der_Obergrenze_wird_abgelehnt()
    {
        var act = () => ItemDefinition.Create(ItemId.New(), new ItemValues { Name = "Karton", ValuePrice = ItemDefinition.AmountMax + 0.01m });

        act.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("item.item.amount_out_of_range");
    }

    [Fact]
    public void Negative_Mengeneinheit_wird_abgelehnt()
    {
        var act = () => ItemDefinition.Create(ItemId.New(), new ItemValues { Name = "Karton", UnitNumber = -1 });

        act.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("item.item.unit_negative");
    }

    [Fact]
    public void Change_ersetzt_alle_Angaben_auch_die_nicht_genannten()
    {
        var item = Carton();

        item.Change(new ItemValues { Name = "Kleiderbox", IsActive = false });

        item.Name.Should().Be("Kleiderbox");
        item.Number.Should().BeEmpty("nicht genannte Angaben gelten als leer");
        item.PurchasePrice.Should().Be(0m);
        item.IsActive.Should().BeFalse();
    }

    // ---- Mehrsprachige Texte (Entscheid C-025) -------------------------------

    private static ItemDefinition TranslatedCarton() =>
        ItemDefinition.Create(
            ItemId.New(),
            new ItemValues
            {
                Name = "Umzugskarton",
                NameFr = "  Carton de\r\n déménagement ",
                NameEn = "Moving box",
                Description = "Stabil",
                DescriptionFr = " Solide\r\ndouble cannelure ",
            });

    [Fact]
    public void Create_uebernimmt_und_normalisiert_die_Texte_je_Sprache()
    {
        var item = TranslatedCarton();

        item.Name.Should().Be("Umzugskarton");
        item.NameFr.Should().Be("Carton de déménagement");
        item.NameIt.Should().BeEmpty();
        item.NameEn.Should().Be("Moving box");
        item.Description.Should().Be("Stabil");
        item.DescriptionFr.Should().Be("Solide\ndouble cannelure");
        item.DescriptionIt.Should().BeEmpty();
        item.DescriptionEn.Should().BeEmpty();
        item.GetNames().Should().Be(new ItemTranslations("Umzugskarton", "Carton de déménagement", string.Empty, "Moving box"));
    }

    [Fact]
    public void Create_ohne_Uebersetzungen_laesst_die_weiteren_Sprachen_leer()
    {
        var item = Carton();

        item.NameFr.Should().BeEmpty();
        item.NameIt.Should().BeEmpty();
        item.NameEn.Should().BeEmpty();
        item.DescriptionFr.Should().BeEmpty();
        item.DescriptionIt.Should().BeEmpty();
        item.DescriptionEn.Should().BeEmpty();
    }

    [Fact]
    public void Fehlt_ein_Text_in_einer_Sprache_gilt_beim_Lesen_der_deutsche()
    {
        var item = TranslatedCarton();
        var names = item.GetNames();
        var descriptions = item.GetDescriptions();

        names.TextIn(LanguageCode.De).Should().Be("Umzugskarton");
        names.TextIn(LanguageCode.Fr).Should().Be("Carton de déménagement");
        names.TextIn(LanguageCode.It).Should().Be("Umzugskarton");
        names.OwnTextIn(LanguageCode.It).Should().BeEmpty();
        names.IsTranslatedIn(LanguageCode.De).Should().BeTrue();
        names.IsTranslatedIn(LanguageCode.Fr).Should().BeTrue();
        names.IsTranslatedIn(LanguageCode.It).Should().BeFalse();

        descriptions.TextIn(LanguageCode.En).Should().Be("Stabil");
        descriptions.IsTranslatedIn(LanguageCode.En).Should().BeFalse();
        ItemTranslations.None.TextIn(LanguageCode.Fr).Should().BeEmpty();
        ItemTranslations.None.IsTranslatedIn(LanguageCode.Fr).Should().BeTrue("wo es keinen deutschen Text gibt, fehlt keine Übersetzung");
    }

    [Theory]
    [InlineData("fr", "Französisch")]
    [InlineData("it", "Italienisch")]
    [InlineData("en", "Englisch")]
    public void Zu_lange_Uebersetzung_wird_mit_der_Sprache_gemeldet_und_laesst_den_Artikel_unveraendert(string language, string label)
    {
        var item = TranslatedCarton();
        var tooLongName = new string('x', ItemDefinition.NameMaxLength + 1);
        var tooLongText = new string('x', ItemDefinition.DescriptionMaxLength + 1);

        var name = () => item.Change(new ItemValues
        {
            Name = "Kiste",
            NameFr = language == "fr" ? tooLongName : null,
            NameIt = language == "it" ? tooLongName : null,
            NameEn = language == "en" ? tooLongName : null,
        });
        var description = () => item.Change(new ItemValues
        {
            Name = "Kiste",
            DescriptionFr = language == "fr" ? tooLongText : null,
            DescriptionIt = language == "it" ? tooLongText : null,
            DescriptionEn = language == "en" ? tooLongText : null,
        });

        var nameError = name.Should().Throw<BusinessRuleViolationException>().Which;
        nameError.Rule.Should().Be("item.item.name_too_long");
        nameError.Message.Should().Contain(label);
        var descriptionError = description.Should().Throw<BusinessRuleViolationException>().Which;
        descriptionError.Rule.Should().Be("item.item.description_too_long");
        descriptionError.Message.Should().Contain(label);
        item.Name.Should().Be("Umzugskarton");
        item.NameFr.Should().Be("Carton de déménagement");
    }

    [Fact]
    public void Change_ersetzt_auch_die_Uebersetzungen()
    {
        var item = TranslatedCarton();

        item.Change(new ItemValues { Name = "Kleiderbox", NameIt = "Scatola" });

        item.NameFr.Should().BeEmpty("nicht genannte Angaben gelten als leer");
        item.NameIt.Should().Be("Scatola");
        item.NameEn.Should().BeEmpty();
        item.DescriptionFr.Should().BeEmpty();
    }

    [Fact]
    public void ChangeForeignTexts_setzt_nur_die_weiteren_Sprachen()
    {
        var item = ItemDefinition.Create(
            ItemId.New(),
            new ItemValues { Name = "Umzugskarton", Number = "1000", Description = "Stabil", PurchasePrice = 2.5m, IsActive = false });

        var changed = item.ChangeForeignTexts(
            new ItemTranslations("wird nicht gelesen", " Carton ", null, "Box"),
            new ItemTranslations("wird nicht gelesen", null, " Robusto\r\nforte ", null));

        changed.Should().BeTrue();
        item.Name.Should().Be("Umzugskarton", "der deutsche Text bleibt");
        item.Description.Should().Be("Stabil");
        item.NameFr.Should().Be("Carton");
        item.NameIt.Should().BeEmpty();
        item.NameEn.Should().Be("Box");
        item.DescriptionIt.Should().Be("Robusto\nforte");
        item.Number.Should().Be("1000");
        item.PurchasePrice.Should().Be(2.5m);
        item.IsActive.Should().BeFalse();
    }

    [Fact]
    public void ChangeForeignTexts_meldet_wenn_sich_nichts_aendert_und_prueft_die_Laenge()
    {
        var item = TranslatedCarton();

        var same = item.ChangeForeignTexts(item.GetNames(), item.GetDescriptions());
        var tooLong = () => item.ChangeForeignTexts(
            new ItemTranslations(null, new string('x', ItemDefinition.NameMaxLength + 1)),
            ItemTranslations.None);

        same.Should().BeFalse();
        tooLong.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("item.item.name_too_long");
        item.NameFr.Should().Be("Carton de déménagement");
    }
}
