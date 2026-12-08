using System.Text;
using FluentAssertions;
using Helios.Api.Integration.Order.PaperLists;
using Helios.Modules.Order.Application.Papers.MaterialSlips;
using Microsoft.Extensions.Configuration;

namespace Helios.Api.Tests.Integration.Order.PaperLists;

/// <summary>
/// Einstellungen der Firma zum Materialschein aus <c>Helios:Order:Papers</c> (Entwurf Materialschein
/// MS-03, MS-12, 6.2): leerer, voller und ungültiger Abschnitt. Vorbelegt mit den Werten des Originals
/// (Bereiche 305 und 307, «FM-062», «00/17.01.2012», ohne Firmenname).
/// </summary>
public sealed class OrderPaperConfigurationTests
{
    private const string Numbers = "Helios:Order:Papers:OrderedQuantityDepartmentNumbers";
    private const string FormNumber = "Helios:Order:Papers:FormNumber";
    private const string FormEdition = "Helios:Order:Papers:FormEdition";
    private const string CompanyName = "Helios:Order:Papers:CompanyName";

    private static IConfiguration Json(string json) =>
        new ConfigurationBuilder().AddJsonStream(new MemoryStream(Encoding.UTF8.GetBytes(json))).Build();

    [Fact]
    public void Ohne_Abschnitt_gelten_die_Werte_des_Originals()
    {
        var settings = OrderPaperConfiguration.Read(IntegrationTestServices.Configuration());

        settings.OrderedQuantityDepartmentNumbers.Should().Equal(305, 307);
        settings.FormNumber.Should().Be("FM-062");
        settings.FormEdition.Should().Be("00/17.01.2012");
        settings.CompanyName.Should().BeEmpty();
        settings.ShowsOrderedQuantity(305).Should().BeTrue();
        settings.ShowsOrderedQuantity(303).Should().BeFalse();
    }

    [Fact]
    public void Abschnitt_und_Schluessel_sind_die_des_Entwurfs()
    {
        MaterialSlipSettings.SectionName.Should().Be("Helios:Order:Papers");
        $"{MaterialSlipSettings.SectionName}:{OrderPaperConfiguration.DepartmentNumbersKey}".Should().Be(Numbers);
        $"{MaterialSlipSettings.SectionName}:{OrderPaperConfiguration.FormNumberKey}".Should().Be(FormNumber);
        $"{MaterialSlipSettings.SectionName}:{OrderPaperConfiguration.FormEditionKey}".Should().Be(FormEdition);
        $"{MaterialSlipSettings.SectionName}:{OrderPaperConfiguration.CompanyNameKey}".Should().Be(CompanyName);
    }

    [Fact]
    public void Der_volle_Abschnitt_wird_gelesen()
    {
        var settings = OrderPaperConfiguration.Read(Json(
            """
            {
              "Helios": {
                "Order": {
                  "Papers": {
                    "OrderedQuantityDepartmentNumbers": [ 303, 305, 303 ],
                    "FormNumber": " FM-070 ",
                    "FormEdition": "01/01.01.2027",
                    "CompanyName": "Muster Umzüge AG"
                  }
                }
              }
            }
            """));

        settings.OrderedQuantityDepartmentNumbers.Should().Equal([303, 305], "doppelte Nummern zählen einmal");
        settings.FormNumber.Should().Be("FM-070");
        settings.FormEdition.Should().Be("01/01.01.2027");
        settings.CompanyName.Should().Be("Muster Umzüge AG");
        settings.ShowsOrderedQuantity(307).Should().BeFalse("die Liste ersetzt die Vorgabe");
    }

    [Fact]
    public void Ein_fehlender_Wert_bleibt_beim_Original_ein_leerer_Text_bleibt_leer()
    {
        var settings = OrderPaperConfiguration.Read(IntegrationTestServices.Configuration((FormNumber, ""), (CompanyName, "Muster AG")));

        settings.FormNumber.Should().BeEmpty("leer = keine Formularnummer auf dem Schein");
        settings.FormEdition.Should().Be("00/17.01.2012");
        settings.CompanyName.Should().Be("Muster AG");
        settings.OrderedQuantityDepartmentNumbers.Should().Equal(305, 307);
    }

    [Theory]
    [InlineData("305, 307", new[] { 305, 307 })]
    [InlineData(" 303 ;305;", new[] { 303, 305 })]
    [InlineData("311", new[] { 311 })]
    [InlineData("", new int[0])]
    public void Die_Bereiche_duerfen_als_Text_stehen(string text, int[] expected)
    {
        var settings = OrderPaperConfiguration.Read(IntegrationTestServices.Configuration((Numbers, text)));

        settings.OrderedQuantityDepartmentNumbers.Should().Equal(expected);
    }

    [Fact]
    public void Die_Bereiche_stehen_als_Liste_auch_mit_einzelnen_Schluesseln()
    {
        var settings = OrderPaperConfiguration.Read(IntegrationTestServices.Configuration((Numbers + ":0", "303"), (Numbers + ":1", " 311 ")));

        settings.OrderedQuantityDepartmentNumbers.Should().Equal(303, 311);
    }

    /// <summary>Eine leere Liste ist eine Angabe: Kein Bereich zeigt die bestellte Menge.</summary>
    [Fact]
    public void Eine_leere_Liste_heisst_kein_Bereich()
    {
        var settings = OrderPaperConfiguration.Read(Json(
            """{ "Helios": { "Order": { "Papers": { "OrderedQuantityDepartmentNumbers": [] } } } }"""));

        settings.OrderedQuantityDepartmentNumbers.Should().BeEmpty();
        settings.ShowsOrderedQuantity(305).Should().BeFalse();
        settings.FormNumber.Should().Be("FM-062");
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-305")]
    [InlineData("Bern")]
    [InlineData("305.5")]
    [InlineData("305, drei")]
    [InlineData("305 307")]
    public void Eine_ungueltige_Bereichsnummer_bricht_den_Start_ab(string text)
    {
        var read = () => OrderPaperConfiguration.Read(IntegrationTestServices.Configuration((Numbers, text)));

        read.Should().Throw<InvalidOperationException>().WithMessage("*Helios:Order:Papers:OrderedQuantityDepartmentNumbers*");
    }

    [Fact]
    public void Eine_ungueltige_Bereichsnummer_in_der_Liste_bricht_den_Start_ab()
    {
        var read = () => OrderPaperConfiguration.Read(Json(
            """{ "Helios": { "Order": { "Papers": { "OrderedQuantityDepartmentNumbers": [ 305, "x" ] } } } }"""));

        read.Should().Throw<InvalidOperationException>().WithMessage("*OrderedQuantityDepartmentNumbers*«x»*");
    }

    [Fact]
    public void Ein_zu_langer_Text_bricht_den_Start_ab()
    {
        var read = () => OrderPaperConfiguration.Read(IntegrationTestServices.Configuration((CompanyName, new string('x', 101))));

        read.Should().Throw<InvalidOperationException>().WithMessage("*Helios:Order:Papers:CompanyName*");
        OrderPaperConfiguration.Read(IntegrationTestServices.Configuration((CompanyName, new string('x', 100)))).CompanyName.Should().HaveLength(100);
    }
}
