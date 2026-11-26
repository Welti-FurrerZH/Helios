using FluentAssertions;
using Helios.Modules.Project.Domain.Checklists;
using Helios.Modules.Project.Domain.DossierOrders;
using Helios.Modules.Project.Domain.Dossiers;
using Helios.Modules.Project.Domain.DossierSteps;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Project.Tests.Import;

/// <summary>
/// Die Einstiege der Domäne, auf denen die Übernahme der Altdaten aufbaut (Paket D7; Entwurf Dossier,
/// Abschnitt 7): <see cref="Dossier.Import"/>, <see cref="Dossier.LinkQuotation"/>,
/// <see cref="DossierOrder.Import"/>, <see cref="DossierOrder.LinkOrder"/> und
/// <see cref="DossierStep.Import"/>. Geprüft wird, was die Befehle «dossiers», «dossier-steps» und
/// «dossier-links» von der Domäne verlangen; die reinen Abbildungen des Werkzeugs prüft
/// <c>DossierImportMappingTests</c>.
/// </summary>
public sealed class DossierImportEntryPointTests
{
    private static readonly Guid Department = Guid.Parse("0193a5c0-0000-7000-8000-0000000000d1");
    private static readonly Guid Offer = Guid.Parse("0193a5c0-0000-7000-8000-0000000000d2");
    private static readonly Guid Order = Guid.Parse("0193a5c0-0000-7000-8000-0000000000d3");
    private static readonly Guid Checklist = Guid.Parse("0193a5c0-0000-7000-8000-0000000000d4");
    private static readonly DateOnly Today = new(2026, 11, 25);

    [Fact]
    public void Altdossier_mit_Abschlussdatum_gilt_als_abgeschlossen_und_sperrt_C046()
    {
        var closed = Dossier.Import(DossierId.New(), Data(closingDate: new DateOnly(2019, 6, 30)));
        var scheduled = Dossier.Import(DossierId.New(), Data(closingDate: Today));

        closed.StateOn(Today).Should().Be(DossierState.Closed);
        closed.IsLockedOn(Today).Should().BeTrue();
        scheduled.StateOn(Today).Should().Be(DossierState.ClosingScheduled);
        scheduled.IsLockedOn(Today).Should().BeFalse("gesperrt erst ab dem Tag nach dem Abschlussdatum (A-Dos-09)");
    }

    [Fact]
    public void Inaktives_Altdossier_bleibt_inaktiv_und_der_Administrator_kann_es_wieder_aktivieren()
    {
        var dossier = Dossier.Import(DossierId.New(), Data(isActive: false));

        dossier.StateOn(Today).Should().Be(DossierState.Inactive);
        dossier.IsLockedOn(Today).Should().BeTrue();

        dossier.SetActive(true);

        dossier.StateOn(Today).Should().Be(DossierState.Open);
    }

    [Fact]
    public void Offerte_fehlt_bei_der_Uebernahme_dossier_links_traegt_sie_samt_Nummer_nach()
    {
        var dossier = Dossier.Import(DossierId.New(), Data(quotationLegacyId: 4711));

        dossier.QuotationId.Should().BeNull();
        dossier.QuotationNumber.Should().BeEmpty();

        dossier.LinkQuotation(Offer, "ZH2015-0042");
        dossier.LinkQuotation(Offer, "ZH2015-0042");

        dossier.QuotationId.Should().Be(Offer);
        dossier.QuotationNumber.Should().Be("ZH2015-0042");
        dossier.QuotationLegacyId.Should().Be(4711, "die alte Nummer bleibt als Herkunft stehen");
    }

    [Fact]
    public void Offerte_schon_bei_der_Uebernahme_eingetragen_ein_zweiter_Lauf_aendert_nichts()
    {
        var dossier = Dossier.Import(DossierId.New(), Data(quotationLegacyId: 4711) with { QuotationId = Offer, QuotationNumber = "ZH2015-0042" });

        dossier.LinkQuotation(Offer, "ZH2015-0042");
        var other = () => dossier.LinkQuotation(Guid.NewGuid(), "ZH2015-0043");

        dossier.QuotationId.Should().Be(Offer);
        other.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("project.dossier.quotation_already_linked");
    }

    [Fact]
    public void Bezeichnung_ueber_40_Zeichen_lehnt_die_Domaene_ab_die_Uebernahme_kuerzt_vorher()
    {
        var fits = Dossier.Import(DossierId.New(), Data() with { Name1 = "  " + new string('a', 40) + "  " });
        var tooLong = () => Dossier.Import(DossierId.New(), Data() with { Name1 = new string('a', 41) });

        fits.Name1.Should().HaveLength(Dossier.NameMaxLength);
        tooLong.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("project.dossier.name_too_long");
    }

    [Fact]
    public void Mehrdeutige_Nummer_bleibt_am_Dossier_und_ist_vom_eindeutigen_Index_ausgenommen()
    {
        var regular = Dossier.Import(DossierId.New(), Data(number: 2_151_104_003));
        var ambiguous = Dossier.Import(DossierId.New(), Data(number: 2_151_104_003, isAmbiguous: true));

        regular.IsNumberAmbiguous.Should().BeFalse();
        ambiguous.Number.Should().Be(2_151_104_003);
        ambiguous.IsNumberAmbiguous.Should().BeTrue();
        DossierNumber.Format(ambiguous.Number!.Value).Should().Be("215.11.04.003");
    }

    [Fact]
    public void Verknuepfung_entsteht_ohne_Auftrag_und_erhaelt_ihn_mit_dossier_links()
    {
        var link = DossierOrder.Import(DossierOrderId.New(), new DossierOrderImportData(DossierId.New(), null, 15_000_123, Checklist, 9001));

        link.IsOrderMissing.Should().BeTrue();
        link.OrderLegacyId.Should().Be(15_000_123);

        link.LinkOrder(Order);

        link.IsOrderMissing.Should().BeFalse();
        link.OrderId.Should().Be(Order);
        link.OrderLegacyId.Should().Be(15_000_123);
        link.ChecklistId.Should().Be(Checklist);
    }

    [Fact]
    public void Nachfuehren_der_Verknuepfung_setzt_nur_die_Checkliste()
    {
        var link = DossierOrder.Import(DossierOrderId.New(), new DossierOrderImportData(DossierId.New(), null, 15_000_123, Checklist, 9001));
        link.LinkOrder(Order);

        link.AssignChecklist(null);

        link.ChecklistId.Should().BeNull();
        link.OrderId.Should().Be(Order, "den von «dossier-links» eingetragenen Auftrag fasst das Nachführen nicht an");
    }

    [Fact]
    public void Schritt_eines_Auftrags_liegt_im_Dossier_seiner_Verknuepfung()
    {
        var dossierId = DossierId.New();
        var linkId = DossierOrderId.New();

        var step = DossierStep.Import(
            DossierStepId.New(),
            new DossierStepImportData(dossierId, linkId, ProjectChecklistStepId.New(), false, true, new DateTimeOffset(2016, 2, 3, 9, 0, 0, TimeSpan.Zero), "mkonrad", 77));

        step.IsOrderStep.Should().BeTrue();
        step.DossierId.Should().Be(dossierId);
        step.DossierOrderId.Should().Be(linkId);
        step.IsNotNeeded.Should().BeTrue();
        step.MarkedBy.Should().Be("mkonrad");
    }

    [Fact]
    public void Gekennzeichnet_von_wird_auf_die_Spaltenlaenge_gekuerzt()
    {
        var step = DossierStep.Import(
            DossierStepId.New(),
            new DossierStepImportData(DossierId.New(), null, ProjectChecklistStepId.New(), true, false, null, "  " + new string('x', 150) + " ", 78));

        step.MarkedBy.Should().HaveLength(DossierStep.MarkedByMaxLength);
        step.MarkedAt.Should().BeNull("ohne Zeitpunkt im Altsystem bleibt er leer");
    }

    private static DossierImportData Data(
        long? number = 2_151_104_001,
        bool isAmbiguous = false,
        DateOnly? closingDate = null,
        bool isActive = true,
        int? quotationLegacyId = null) =>
        new(
            Number: number,
            IsNumberAmbiguous: isAmbiguous,
            DepartmentId: Department,
            BranchId: null,
            CustomerId: null,
            CustomerName: "Muster AG",
            CustomerNumber: 1042,
            Name1: "Umzug Zürich",
            Name2: null,
            Name3: null,
            CreatedOn: new DateOnly(2015, 11, 2),
            OrderDate: new DateOnly(2015, 11, 14),
            ClosingDate: closingDate,
            ResponsibleUserId: null,
            ConsultantUserId: null,
            SalesUserId: null,
            QuotationId: null,
            QuotationNumber: null,
            QuotationLegacyId: quotationLegacyId,
            ChecklistId: null,
            IsActive: isActive,
            IsTransferred: false,
            IsWarehouseDossier: false,
            LegacyId: 815);
}
