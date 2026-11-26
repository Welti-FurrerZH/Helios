using System.Text;
using FluentAssertions;
using Helios.Modules.Tablet.Domain.Format;
using Helios.Modules.Tablet.Tests.Domain;

namespace Helios.Modules.Tablet.Tests.XorContract;

/// <summary>
/// Prüfstein V5 (Entwurf 7.3): Der Nachbau der Leseregeln des XOR-Abgleichs liest die von Helios
/// erzeugten Dateien und findet, was er sucht: Mitarbeiter, Fahrzeuge, Artikel, Kennungen, Uhrzeit.
/// </summary>
public sealed class XorContractTests
{
    [Fact]
    public void V5_Listen_und_Auftrag_von_Helios_werden_von_XOR_vollstaendig_gelesen()
    {
        var reader = new XorSyncReader();

        reader.Read(ImportXmlWriter.WriteUsers(TabletSamples.Header, TabletSamples.Users())).Should().Be("USER");
        reader.Read(ImportXmlWriter.WriteVehicles(TabletSamples.Header, TabletSamples.Vehicles())).Should().Be("VEHICLE");
        reader.Read(ImportXmlWriter.WriteItems(TabletSamples.Items())).Should().Be("Artikelstamm");
        reader.Read(ImportXmlWriter.WriteOrders(TabletSamples.Header, [TabletSamples.OrderFile()])).Should().Be("ORDER");

        reader.FileFailures.Should().BeEmpty();
        reader.Problems.Should().BeEmpty();
        reader.Employees.Should().BeEquivalentTo(["0000123456", "0000234567", "0000345678"]);
        reader.VehicleArticles.Should().BeEquivalentTo(["V.17", "V.4A"]);
        reader.Articles.Should().BeEquivalentTo(["901", "902"]);

        var order = reader.Orders.Should().ContainSingle().Subject;
        order.OrderId.Should().Be("300-00017-A2");
        order.OrderDate.Should().Be(new DateTime(2026, 11, 27));
        order.EmployeeNumber.Should().Be("0000123456", "der Teamleiter ist in XOR bekannt, der Auftrag geht aufs Gerät");
        order.PartialOrderTime.Should().Be(new TimeSpan(8, 30, 0));
        order.WorkDescription.Should().Contain("\r\n", "die Zeilenumbrüche des Auftragstexts überstehen das Lesen");
        order.DispoText.Should().Be("Bemerkung der Disposition");
        order.ResponsiblePerson.Should().Be("Sachbearbeiterin");
        order.Vehicles.Should().Equal("V.17", "V.4A");
        order.Materials.Should().Equal("300-00017-A2.5", "300-00017-A2.6");
        order.AdditionalEmployees.Should().Equal("55504.4");
        order.LeaderHours.Should().Be(9.5);
    }

    [Fact]
    public void V5_Artikelliste_mit_Deklaration_erkennt_XOR_nicht()
    {
        var items = ImportXmlWriter.WriteItems(TabletSamples.Items());
        var withDeclaration = Encoding.UTF8.GetBytes(ImportXmlWriter.Declaration + "\r\n").Concat(items).ToArray();
        var reader = new XorSyncReader();

        reader.Read(items).Should().Be("Artikelstamm");
        new XorSyncReader().Read(withDeclaration).Should().BeNull("XOR prüft xmlDocument.FirstChild; die Datei bliebe liegen (XM:151-153)");
    }

    [Fact]
    public void V5_XF11_Auftrag_vor_der_Mitarbeiterliste_geht_nicht_aufs_Geraet()
    {
        // Alphabetisch steht «Import_…» vor «Userlist_…»: ohne Vorlauf der Listen (XR-06) kennt XOR den Teamleiter noch nicht.
        var reader = new XorSyncReader();

        reader.Read(ImportXmlWriter.WriteOrders(TabletSamples.Header, [TabletSamples.OrderFile()]));

        reader.Orders.Single().EmployeeNumber.Should().BeNull();
        reader.Problems.Should().Contain(problem => problem.Contains("nicht aufs Gerät gesendet"));
    }

    [Fact]
    public void V5_Ohne_Kunden_Zeit_steht_keine_Marke_im_Namen_zu_kurze_Marke_braeche_die_Datei_ab()
    {
        var withoutTime = TabletSamples.OrderFile() with
        {
            Order = TabletSamples.Order() with { PrincipalName2 = OrderFileMapping.PrincipalName2("4711", null) },
        };
        var broken = TabletSamples.OrderFile() with { Order = TabletSamples.Order() with { PrincipalName2 = "4711 Zeit: " } };

        var reader = new XorSyncReader();
        reader.Read(ImportXmlWriter.WriteOrders(TabletSamples.Header, [withoutTime]));
        reader.FileFailures.Should().BeEmpty();
        reader.Orders.Single().PartialOrderTime.Should().BeNull();

        var original = new XorSyncReader();
        original.Read(ImportXmlWriter.WriteOrders(TabletSamples.Header, [broken]));
        original.FileFailures.Should().ContainSingle();
    }

    [Fact]
    public void V5_Agenturfahrzeug_im_Auftrag_braucht_den_Schluessel_plus_100000()
    {
        var positions = TabletSamples.Positions().ToList();
        positions[1] = positions[1] with { Description2 = "4" };
        var file = TabletSamples.OrderFile() with { Positions = positions };
        var reader = new XorSyncReader();
        reader.Read(ImportXmlWriter.WriteVehicles(TabletSamples.Header, TabletSamples.Vehicles()));

        reader.Read(ImportXmlWriter.WriteOrders(TabletSamples.Header, [file]));

        reader.Problems.Should().Contain(problem => problem.Contains("V.-99996A"));
    }

    [Fact]
    public void V5_Fahrzeug_ohne_Funktion_uebergeht_XOR()
    {
        var reader = new XorSyncReader();

        reader.Read(ImportXmlWriter.WriteVehicles(TabletSamples.Header, [TabletSamples.Vehicles()[0] with { VehicleTypeId = "" }]));

        reader.VehicleArticles.Should().BeEmpty();
        reader.Problems.Should().ContainSingle();
    }

    [Fact]
    public void V5_Datei_mit_mehreren_Auftraegen_liest_XOR_wie_einzelne()
    {
        var second = TabletSamples.OrderFile() with
        {
            Order = TabletSamples.Order() with { OrderId = "300-00018-A1" },
            Supplements = [],
            Positions = TabletSamples.Positions().Select(position => position with { OrderId = "300-00018-A1" }).ToList(),
        };
        var reader = new XorSyncReader();
        reader.Read(ImportXmlWriter.WriteUsers(TabletSamples.Header, TabletSamples.Users()));
        reader.Read(ImportXmlWriter.WriteVehicles(TabletSamples.Header, TabletSamples.Vehicles()));
        reader.Read(ImportXmlWriter.WriteItems(TabletSamples.Items()));

        reader.Read(ImportXmlWriter.WriteOrders(TabletSamples.Header, [TabletSamples.OrderFile(), second]));

        reader.Problems.Should().BeEmpty();
        reader.Orders.Select(order => order.OrderId).Should().Equal("300-00017-A2", "300-00018-A1");
        reader.Orders.Should().AllSatisfy(order => order.Materials.Should().HaveCount(2));
    }
}
