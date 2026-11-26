using FluentAssertions;
using Helios.Modules.Project.Domain.Checklists;
using Helios.Modules.Project.Domain.DossierSteps;
using Helios.Shared.Application.Business;

namespace Helios.Modules.Project.Tests.DossierSteps;

/// <summary>Art und Bezug der Aktion eines Schritts (R-17, R-18).</summary>
public sealed class ChecklistStepActionsTests
{
    private static readonly Guid Quotation = Guid.Parse("10000000-0000-0000-0000-000000000010");
    private static readonly Guid Order = Guid.Parse("15000000-0000-0000-0000-000000000015");

    [Theory]
    [InlineData(0, ChecklistStepActionKind.None)]
    [InlineData(-1, ChecklistStepActionKind.None)]
    [InlineData(1, ChecklistStepActionKind.OpenDossier)]
    [InlineData(10, ChecklistStepActionKind.OpenQuotation)]
    [InlineData(15, ChecklistStepActionKind.OpenOrder)]
    [InlineData(35, ChecklistStepActionKind.OpenInvoice)]
    [InlineData(1000, ChecklistStepActionKind.CreateDocument)]
    [InlineData(1001, ChecklistStepActionKind.PrintWorkingPaper)]
    [InlineData(1002, ChecklistStepActionKind.CreateDocumentForTask)]
    [InlineData(20, ChecklistStepActionKind.Unsupported)]
    [InlineData(25, ChecklistStepActionKind.Unsupported)]
    [InlineData(999, ChecklistStepActionKind.Unsupported)]
    [InlineData(1003, ChecklistStepActionKind.Unsupported)]
    public void FromContextType_bildet_die_Anwendung_auf_die_Aktion_ab(int contextType, ChecklistStepActionKind expected)
    {
        ChecklistStepActions.FromContextType(contextType).Should().Be(expected);
    }

    [Fact]
    public void Referenz_10_im_Schritt_des_Dossiers_ist_die_Offerte_des_Dossiers()
    {
        ChecklistStepActions.ResolveReference(10, isOrderStep: false, Quotation, Order).Should().Be(Quotation);
    }

    [Fact]
    public void Referenz_15_im_Schritt_eines_Auftrags_ist_dieser_Auftrag()
    {
        ChecklistStepActions.ResolveReference(15, isOrderStep: true, Quotation, Order).Should().Be(Order);
    }

    [Theory]
    [InlineData(10, true)]
    [InlineData(15, false)]
    [InlineData(0, false)]
    [InlineData(0, true)]
    [InlineData(1, false)]
    [InlineData(35, true)]
    public void Andere_Referenzen_haben_keinen_Bezugsdatensatz(int referenceContextType, bool isOrderStep)
    {
        ChecklistStepActions.ResolveReference(referenceContextType, isOrderStep, Quotation, Order).Should().BeNull();
    }

    [Fact]
    public void Ohne_Offerte_bzw_Auftrag_gibt_es_keinen_Bezug()
    {
        ChecklistStepActions.ResolveReference(10, false, null, Order).Should().BeNull();
        ChecklistStepActions.ResolveReference(10, false, Guid.Empty, Order).Should().BeNull();
        ChecklistStepActions.ResolveReference(15, true, Quotation, null).Should().BeNull();
    }

    [Fact]
    public void Maske_oeffnen_braucht_einen_Bezugsdatensatz_der_passenden_Art()
    {
        ChecklistStepActions.IsRunnable(ChecklistStepActionKind.OpenQuotation, 10, Quotation).Should().BeTrue();
        ChecklistStepActions.IsRunnable(ChecklistStepActionKind.OpenOrder, 15, Order).Should().BeTrue();

        ChecklistStepActions.IsRunnable(ChecklistStepActionKind.OpenQuotation, 10, null).Should().BeFalse();
        ChecklistStepActions.IsRunnable(ChecklistStepActionKind.OpenQuotation, 15, Order).Should().BeFalse(
            "eine Auftrags-Id öffnet keine Offerte");
        ChecklistStepActions.IsRunnable(ChecklistStepActionKind.OpenOrder, 10, Quotation).Should().BeFalse();
        ChecklistStepActions.IsRunnable(ChecklistStepActionKind.OpenDossier, 1, Quotation).Should().BeFalse();
        ChecklistStepActions.IsRunnable(ChecklistStepActionKind.OpenInvoice, 35, Order).Should().BeFalse();
    }

    [Theory]
    [InlineData(ChecklistStepActionKind.CreateDocument)]
    [InlineData(ChecklistStepActionKind.PrintWorkingPaper)]
    [InlineData(ChecklistStepActionKind.CreateDocumentForTask)]
    public void Papiere_folgen_erst_mit_C_045_und_sind_nicht_ausfuehrbar(ChecklistStepActionKind kind)
    {
        ChecklistStepActions.IsPrintAction(kind).Should().BeTrue();
        ChecklistStepActions.IsRunnable(kind, 15, Order).Should().BeFalse();
    }

    [Theory]
    [InlineData(ChecklistStepActionKind.None)]
    [InlineData(ChecklistStepActionKind.Unsupported)]
    public void Keine_oder_unbekannte_Aktion_ist_nicht_ausfuehrbar(ChecklistStepActionKind kind)
    {
        ChecklistStepActions.IsPrintAction(kind).Should().BeFalse();
        ChecklistStepActions.IsRunnable(kind, 15, Order).Should().BeFalse();
    }

    [Fact]
    public void Zahlenwerte_der_Aktionen_sind_fest_weil_die_Oberflaeche_sie_liest()
    {
        Enum.GetValues<ChecklistStepActionKind>().Select(kind => (int)kind).Should().Equal(0, 1, 2, 3, 4, 5, 6, 7, 8);
        ((int)ChecklistStepActionKind.OpenQuotation).Should().Be(2);
        ((int)ChecklistStepActionKind.Unsupported).Should().Be(8);
    }

    [Fact]
    public void Nummern_der_Anwendung_entsprechen_den_gemeinsamen_Belegarten()
    {
        ChecklistStepContexts.Dossier.Should().Be((int)BusinessDocumentKind.Dossier);
        ChecklistStepContexts.Quotation.Should().Be((int)BusinessDocumentKind.Offer);
        ChecklistStepContexts.Order.Should().Be((int)BusinessDocumentKind.Order);
        ChecklistStepContexts.Invoice.Should().Be((int)BusinessDocumentKind.Invoice);
        ChecklistStepContexts.Quotation.Should().Be(ProjectChecklistStep.QuotationContext);
        ChecklistStepContexts.Order.Should().Be(ProjectChecklistStep.OrderContext);
    }
}
