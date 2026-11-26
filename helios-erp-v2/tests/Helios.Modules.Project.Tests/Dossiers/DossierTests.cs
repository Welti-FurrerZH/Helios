using FluentAssertions;
using Helios.Modules.Project.Domain.Dossiers;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Project.Tests.Dossiers;

/// <summary>Regeln des Aggregats (Entwurf 3.2, 3.5, R-01, R-06 bis R-09).</summary>
public sealed class DossierTests
{
    private static readonly DateOnly Today = DossierClock.Today;

    [Fact]
    public void Open_legt_ein_aktives_Dossier_mit_Nummer_und_Erstellungsdatum_an()
    {
        var header = DossierSample.Header(quotation: DossierSample.Quotation, quotationNumber: " OFF2026-1001 ") with
        {
            Name1 = "  Umzug   Zürich ",
            Name2 = "Büro",
        };

        var dossier = Dossier.Open(DossierId.New(), 2_261_104_001, header, Today);

        dossier.Number.Should().Be(2_261_104_001);
        dossier.CreatedOn.Should().Be(Today);
        dossier.OrderDate.Should().Be(DossierSample.OrderDate);
        dossier.IsActive.Should().BeTrue();
        dossier.ClosingDate.Should().BeNull();
        dossier.Name1.Should().Be("Umzug Zürich");
        dossier.Name2.Should().Be("Büro");
        dossier.Name3.Should().BeEmpty();
        dossier.CustomerName.Should().Be("Muster AG");
        dossier.CustomerNumber.Should().Be(1042);
        dossier.QuotationId.Should().Be(DossierSample.Quotation);
        dossier.QuotationNumber.Should().Be("OFF2026-1001");
        dossier.ChecklistId.Should().BeNull();
        dossier.IsNumberAmbiguous.Should().BeFalse();
        dossier.StateOn(Today).Should().Be(DossierState.Open);
    }

    [Theory]
    [InlineData("project.dossier.department_required")]
    [InlineData("project.dossier.branch_required")]
    [InlineData("project.dossier.customer_required")]
    [InlineData("project.dossier.responsible_required")]
    [InlineData("project.dossier.consultant_required")]
    [InlineData("project.dossier.sales_required")]
    [InlineData("project.dossier.order_date_required")]
    [InlineData("project.dossier.name_required")]
    public void Open_verlangt_die_Pflichtfelder_aus_R_01(string rule)
    {
        var header = DossierSample.Header();
        header = rule switch
        {
            "project.dossier.department_required" => header with { DepartmentId = Guid.Empty },
            "project.dossier.branch_required" => header with { BranchId = Guid.Empty },
            "project.dossier.customer_required" => header with { CustomerId = Guid.Empty },
            "project.dossier.responsible_required" => header with { ResponsibleUserId = Guid.Empty },
            "project.dossier.consultant_required" => header with { ConsultantUserId = Guid.Empty },
            "project.dossier.sales_required" => header with { SalesUserId = Guid.Empty },
            "project.dossier.order_date_required" => header with { OrderDate = default },
            _ => header with { Name1 = "   " },
        };

        var act = () => Dossier.Open(DossierId.New(), 2_261_104_001, header, Today);

        act.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be(rule);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void Eine_Bezeichnungszeile_hat_hoechstens_40_Zeichen(int line)
    {
        var tooLong = new string('x', Dossier.NameMaxLength + 1);
        var header = line switch
        {
            1 => DossierSample.Header() with { Name1 = tooLong },
            2 => DossierSample.Header() with { Name2 = tooLong },
            _ => DossierSample.Header() with { Name3 = tooLong },
        };

        var act = () => Dossier.Open(DossierId.New(), 2_261_104_001, header, Today);

        act.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("project.dossier.name_too_long");
        Dossier.Open(DossierId.New(), 2_261_104_001, DossierSample.Header(name1: new string('x', Dossier.NameMaxLength)), Today)
            .Name1.Should().HaveLength(Dossier.NameMaxLength);
    }

    [Fact]
    public void Ohne_Nummer_entsteht_kein_Dossier()
    {
        var act = () => Dossier.Open(DossierId.New(), 0, DossierSample.Header(), Today);

        act.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be(DossierNumber.NumberInvalidRule);
    }

    [Fact]
    public void Der_Kundenname_wird_als_Kopie_auf_200_Zeichen_gekuerzt()
    {
        var header = DossierSample.Header() with { CustomerName = new string('k', 610) };

        var dossier = Dossier.Open(DossierId.New(), 2_261_104_001, header, Today);

        dossier.CustomerName.Should().HaveLength(Dossier.CustomerNameMaxLength);
        dossier.RefreshCustomerCopy("Neuer Name AG", 7);
        dossier.CustomerName.Should().Be("Neuer Name AG");
        dossier.CustomerNumber.Should().Be(7);
    }

    [Fact]
    public void Ohne_Offerte_bleibt_die_Offertnummer_leer()
    {
        var dossier = Dossier.Open(DossierId.New(), 2_261_104_001, DossierSample.Header(quotationNumber: "OFF-1"), Today);

        dossier.QuotationId.Should().BeNull();
        dossier.QuotationNumber.Should().BeEmpty();
    }

    [Fact]
    public void Zustand_folgt_aus_Aktiv_und_Abschlussdatum()
    {
        var dossier = DossierSample.Open();

        dossier.StateOn(Today).Should().Be(DossierState.Open);
        dossier.IsLockedOn(Today).Should().BeFalse();

        dossier.SetClosingDate(Today);
        dossier.StateOn(Today).Should().Be(DossierState.ClosingScheduled);
        dossier.IsLockedOn(Today).Should().BeFalse("das Abschlussdatum selbst ist noch offen");

        dossier.SetClosingDate(Today.AddDays(-1));
        dossier.StateOn(Today).Should().Be(DossierState.Closed);
        dossier.IsLockedOn(Today).Should().BeTrue();
        dossier.IsOpenOn(Today).Should().BeFalse();

        dossier.SetClosingDate(null);
        dossier.SetActive(false);
        dossier.StateOn(Today).Should().Be(DossierState.Inactive);
        dossier.IsLockedOn(Today).Should().BeTrue();
        dossier.IsOpenOn(Today).Should().BeTrue();
    }

    [Fact]
    public void Inaktiv_geht_dem_Abschluss_vor()
    {
        Dossier.StateOf(isActive: false, Today.AddDays(-10), Today).Should().Be(DossierState.Inactive);
        Dossier.StateOf(isActive: true, Today.AddDays(1), Today).Should().Be(DossierState.ClosingScheduled);
        Dossier.IsOpen(null, Today).Should().BeTrue();
    }

    [Fact]
    public void Die_Zahlenwerte_des_Zustands_sind_fest()
    {
        ((int)DossierState.Open).Should().Be(10);
        ((int)DossierState.ClosingScheduled).Should().Be(40);
        ((int)DossierState.Closed).Should().Be(50);
        ((int)DossierState.Inactive).Should().Be(90);
    }

    [Fact]
    public void ChangeResponsibility_setzt_alle_drei_und_verlangt_jeden()
    {
        var dossier = DossierSample.Open();

        dossier.ChangeResponsibility(DossierSample.Beat, DossierSample.Beat, DossierSample.Beat);

        dossier.ResponsibleUserId.Should().Be(DossierSample.Beat);
        dossier.ConsultantUserId.Should().Be(DossierSample.Beat);
        dossier.SalesUserId.Should().Be(DossierSample.Beat);

        var act = () => dossier.ChangeResponsibility(DossierSample.Anna, Guid.Empty, DossierSample.Beat);
        act.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("project.dossier.consultant_required");
        dossier.ResponsibleUserId.Should().Be(DossierSample.Beat, "eine abgelehnte Änderung lässt das Dossier unberührt");
    }

    [Fact]
    public void AssignChecklist_setzt_und_entfernt_die_Checkliste()
    {
        var dossier = DossierSample.Open();
        var checklist = Guid.NewGuid();

        dossier.AssignChecklist(checklist);
        dossier.ChecklistId.Should().Be(checklist);

        dossier.AssignChecklist(null);
        dossier.ChecklistId.Should().BeNull();

        var act = () => dossier.AssignChecklist(Guid.Empty);
        act.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("project.dossier.checklist_invalid");
    }

    [Fact]
    public void SetClosingDate_lehnt_das_leere_Datum_ab()
    {
        var dossier = DossierSample.Open();

        var act = () => dossier.SetClosingDate(default(DateOnly));

        act.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("project.dossier.closing_date_invalid");
    }

    [Fact]
    public void LinkQuotation_ist_wiederholbar_und_haelt_hoechstens_eine_Offerte()
    {
        var dossier = DossierSample.Open();

        dossier.LinkQuotation(DossierSample.Quotation, "OFF-1");
        dossier.LinkQuotation(DossierSample.Quotation, "OFF-1");

        dossier.QuotationId.Should().Be(DossierSample.Quotation);
        dossier.QuotationNumber.Should().Be("OFF-1");
        var act = () => dossier.LinkQuotation(Guid.NewGuid(), "OFF-2");
        act.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("project.dossier.quotation_already_linked");
    }

    [Fact]
    public void Import_uebernimmt_Altdaten_mit_leeren_Pflichtfeldern()
    {
        var data = new DossierImportData(
            Number: 2_261_104_001,
            IsNumberAmbiguous: true,
            DepartmentId: DossierSample.Department,
            BranchId: null,
            CustomerId: null,
            CustomerName: null,
            CustomerNumber: null,
            Name1: null,
            Name2: null,
            Name3: null,
            CreatedOn: new DateOnly(2015, 3, 1),
            OrderDate: null,
            ClosingDate: new DateOnly(2015, 12, 31),
            ResponsibleUserId: null,
            ConsultantUserId: null,
            SalesUserId: null,
            QuotationId: null,
            QuotationNumber: null,
            QuotationLegacyId: 4711,
            ChecklistId: null,
            IsActive: false,
            IsTransferred: true,
            IsWarehouseDossier: true,
            LegacyId: 815);

        var dossier = Dossier.Import(DossierId.New(), data);

        dossier.LegacyId.Should().Be(815);
        dossier.IsNumberAmbiguous.Should().BeTrue();
        dossier.Name1.Should().BeEmpty();
        dossier.CustomerId.Should().BeNull();
        dossier.QuotationLegacyId.Should().Be(4711);
        dossier.IsTransferred.Should().BeTrue();
        dossier.IsWarehouseDossier.Should().BeTrue();
        dossier.StateOn(Today).Should().Be(DossierState.Inactive);

        var withoutDepartment = () => Dossier.Import(DossierId.New(), data with { DepartmentId = Guid.Empty });
        withoutDepartment.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("project.dossier.department_required");

        Dossier.Import(DossierId.New(), data with { Number = null }).IsNumberAmbiguous
            .Should().BeFalse("ohne Nummer gibt es nichts Mehrdeutiges");
    }
}
