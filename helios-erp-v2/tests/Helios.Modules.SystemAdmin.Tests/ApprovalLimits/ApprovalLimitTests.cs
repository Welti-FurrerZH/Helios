using FluentAssertions;
using Helios.Modules.SystemAdmin.Domain.ApprovalLimits;
using Helios.Modules.SystemAdmin.Domain.Departments;
using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.SystemAdmin.Tests.ApprovalLimits;

public sealed class ApprovalLimitTests
{
    private static ApprovalLimit Limit(decimal amount = 50000m, string? description = null, DepartmentId? departmentId = null) =>
        ApprovalLimit.Create(ApprovalLimitId.New(), ApprovalModule.Quotation, UserId.New(), departmentId, amount, description);

    [Fact]
    public void Create_uebernimmt_alle_Angaben_und_den_Alt_Schluessel()
    {
        var id = ApprovalLimitId.New();
        var userId = UserId.New();
        var departmentId = DepartmentId.New();

        var limit = ApprovalLimit.Create(id, ApprovalModule.Quotation, userId, departmentId, 12500.50m, "  Verkauf  ", legacyId: 8);

        limit.Id.Should().Be(id);
        limit.Module.Should().Be(ApprovalModule.Quotation);
        limit.UserId.Should().Be(userId);
        limit.DepartmentId.Should().Be(departmentId);
        limit.Amount.Should().Be(12500.50m);
        limit.Description.Should().Be("Verkauf", "Leerraum am Rand wird entfernt");
        limit.LegacyId.Should().Be(8);
        limit.IsDeleted.Should().BeFalse();
        limit.TenantId.Should().Be(Guid.Empty, "die Firma setzt die Infrastruktur beim Speichern");
    }

    [Fact]
    public void Create_ohne_Bereich_Beschreibung_und_Alt_Schluessel()
    {
        var limit = Limit(amount: 0m);

        limit.DepartmentId.Should().BeNull("ohne Bereich wird als null gespeichert");
        limit.Description.Should().BeEmpty();
        limit.LegacyId.Should().BeNull();
        limit.Amount.Should().Be(0m, "eine Grenze von 0 ist zulässig");
    }

    [Fact]
    public void Create_lehnt_leere_Id_leeren_Benutzer_und_leeren_Bereich_ab()
    {
        var withoutId = () => ApprovalLimit.Create(ApprovalLimitId.Empty, ApprovalModule.Quotation, UserId.New(), null, 1m, null);
        var withoutUser = () => ApprovalLimit.Create(ApprovalLimitId.New(), ApprovalModule.Quotation, UserId.Empty, null, 1m, null);
        var emptyDepartment = () => ApprovalLimit.Create(ApprovalLimitId.New(), ApprovalModule.Quotation, UserId.New(), DepartmentId.Empty, 1m, null);

        withoutId.Should().Throw<ArgumentException>();
        withoutUser.Should().Throw<ArgumentException>();
        emptyDepartment.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Create_lehnt_ein_unbekanntes_Modul_ab()
    {
        var act = () => ApprovalLimit.Create(ApprovalLimitId.New(), (ApprovalModule)57, UserId.New(), null, 1m, null);

        act.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be(ApprovalLimit.ModuleRule);
    }

    [Theory]
    [InlineData("-0.01", ApprovalLimit.AmountNegativeMessage)]
    [InlineData("10000000000000000", ApprovalLimit.AmountTooLargeMessage)]
    [InlineData("10.005", ApprovalLimit.AmountDecimalsMessage)]
    public void Der_Betrag_ist_nicht_negativ_passt_in_die_Spalte_und_hat_hoechstens_zwei_Nachkommastellen(string amount, string message)
    {
        var value = decimal.Parse(amount, System.Globalization.CultureInfo.InvariantCulture);

        var create = () => Limit(amount: value);
        var change = () => Limit().Change(value, null);

        create.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be(ApprovalLimit.AmountRule);
        change.Should().Throw<BusinessRuleViolationException>().WithMessage(message);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("0.01")]
    [InlineData("25000.5")]
    [InlineData("25000.50")]
    [InlineData("9999999999999999.99")]
    public void Zulaessige_Betraege(string amount)
    {
        var value = decimal.Parse(amount, System.Globalization.CultureInfo.InvariantCulture);

        ApprovalLimit.CheckAmount(value).Should().BeNull();
        Limit(amount: value).Amount.Should().Be(value);
    }

    [Fact]
    public void Die_Beschreibung_ist_hoechstens_200_Zeichen_lang()
    {
        var limit = Limit();

        limit.Change(1m, new string('x', ApprovalLimit.DescriptionMaxLength));
        var tooLong = () => limit.Change(1m, new string('x', ApprovalLimit.DescriptionMaxLength + 1));

        limit.Description.Should().HaveLength(ApprovalLimit.DescriptionMaxLength);
        tooLong.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be(ApprovalLimit.DescriptionRule);
    }

    [Fact]
    public void Change_aendert_Betrag_und_Beschreibung_und_laesst_die_Zuordnung_stehen()
    {
        var departmentId = DepartmentId.New();
        var limit = Limit(amount: 100m, description: "alt", departmentId: departmentId);
        var userId = limit.UserId;

        limit.Change(250.75m, "neu");

        limit.Amount.Should().Be(250.75m);
        limit.Description.Should().Be("neu");
        limit.UserId.Should().Be(userId);
        limit.DepartmentId.Should().Be(departmentId);
        limit.Module.Should().Be(ApprovalModule.Quotation);
    }

    [Fact]
    public void Eine_abgelehnte_Aenderung_laesst_die_Grenze_unveraendert()
    {
        var limit = Limit(amount: 100m, description: "alt");

        var act = () => limit.Change(-1m, "neu");

        act.Should().Throw<BusinessRuleViolationException>();
        limit.Amount.Should().Be(100m);
        limit.Description.Should().Be("alt");
    }

    [Theory]
    [InlineData("49999.99", true)]
    [InlineData("50000", true)]
    [InlineData("50000.01", false)]
    [InlineData("0", true)]
    [InlineData("-10", true)]
    public void Freigeben_darf_wer_eine_Grenze_groesser_oder_gleich_dem_Betrag_hat(string documentAmount, bool expected)
    {
        var value = decimal.Parse(documentAmount, System.Globalization.CultureInfo.InvariantCulture);

        Limit(amount: 50000m).Allows(value).Should().Be(expected);
    }

    [Fact]
    public void Eine_Grenze_von_0_erlaubt_nur_Belege_bis_0()
    {
        var limit = Limit(amount: 0m);

        limit.Allows(0m).Should().BeTrue();
        limit.Allows(0.01m).Should().BeFalse();
    }

    [Fact]
    public void Die_Module_tragen_die_Nummern_des_Altsystems()
    {
        ((int)ApprovalModule.Quotation).Should().Be(78);
        ApprovalModules.All.Should().Equal(ApprovalModule.Quotation);
        ApprovalModules.IsDefined(78).Should().BeTrue();
        ApprovalModules.IsDefined(0).Should().BeFalse();
        ApprovalModules.IsDefined(57).Should().BeFalse("für den Auftrag wertete das Altsystem keine Grenze aus");
    }
}
