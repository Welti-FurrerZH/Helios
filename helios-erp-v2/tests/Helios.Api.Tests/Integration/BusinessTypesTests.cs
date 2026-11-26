using FluentAssertions;
using Helios.Shared.Application.Business;
using Helios.Shared.Application.Errors;

namespace Helios.Api.Tests.Integration;

/// <summary>Gemeinsame Datentypen der Geschäftsmasken (Geschäftskern-Vertrag, Abschnitt 3; Vorarbeit V-02).</summary>
public sealed class BusinessTypesTests
{
    [Fact]
    public void Unavailable_traegt_Code_und_Regelname_des_Ports()
    {
        var error = IntegrationErrors.Unavailable("quotation_handover");

        error.Code.Should().Be(ErrorCodes.BusinessRule.ResourceUnavailable);
        error.Metadata[BusinessRuleError.RuleMetadataKey].Should().Be("integration.quotation_handover.unavailable");
        error.Metadata[Error.CodeMetadataKey].Should().Be(ErrorCodes.BusinessRule.ResourceUnavailable);
        error.Message.Should().NotBeNullOrWhiteSpace();
    }

    [Fact]
    public void Unavailable_liefert_bei_jedem_Aufruf_einen_neuen_Fehler()
    {
        IntegrationErrors.Unavailable("dossier_directory")
            .Should().NotBeSameAs(IntegrationErrors.Unavailable("dossier_directory"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public void Unavailable_verlangt_einen_Port(string? port)
    {
        var act = () => IntegrationErrors.Unavailable(port!);

        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Die_Nummern_der_Belegarten_bleiben_wie_im_Altsystem()
    {
        Enum.GetValues<BusinessDocumentKind>().Select(kind => (kind, (int)kind)).Should().Equal(
            (BusinessDocumentKind.Dossier, 1),
            (BusinessDocumentKind.Offer, 10),
            (BusinessDocumentKind.Order, 15),
            (BusinessDocumentKind.Invoice, 35));
    }

    [Fact]
    public void Die_Besitzer_Schluessel_der_Dokumentablage_bleiben_stabil()
    {
        DocumentOwnerTypes.Offer.Should().Be("offer");
        DocumentOwnerTypes.Dossier.Should().Be("dossier");
        DocumentOwnerTypes.Order.Should().Be("order");
        DocumentOwnerTypes.OrderTask.Should().Be("order-task");
    }

    [Fact]
    public void Die_Zustaendigen_vergleichen_nach_Wert()
    {
        var responsible = Guid.NewGuid();
        var sales = Guid.NewGuid();

        new BusinessResponsibles(responsible, null, sales)
            .Should().Be(new BusinessResponsibles(ResponsibleUserId: responsible, ConsultantUserId: null, SalesUserId: sales));
    }
}
