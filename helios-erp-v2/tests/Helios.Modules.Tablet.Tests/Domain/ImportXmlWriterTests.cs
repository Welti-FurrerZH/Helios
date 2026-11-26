using System.Xml;
using FluentAssertions;
using Helios.Modules.Tablet.Domain.Format;

namespace Helios.Modules.Tablet.Tests.Domain;

/// <summary>
/// Form der Hindateien gegen die Erhebung an der Ablage (XR-08, XR-13): Kopf, Zeilenenden, Kennung am
/// Dateianfang, Reihenfolge der Attribute je Element, Reihenfolge der Kinder.
/// </summary>
public sealed class ImportXmlWriterTests
{
    [Fact]
    public void Auftragsdatei_beginnt_mit_der_Deklaration_ohne_Kennung_und_hat_nur_CRLF()
    {
        var bytes = ImportXmlWriter.WriteOrders(TabletSamples.Header, [TabletSamples.OrderFile()]);

        bytes.Take(5).Should().Equal("<?xml"u8.ToArray());
        TabletSamples.Text(bytes).Should().StartWith(ImportXmlWriter.Declaration + "\r\n<IMPORT ");
        HasOnlyCrLf(bytes).Should().BeTrue();
        TabletSamples.Text(bytes).Should().EndWith("</IMPORT>");
    }

    [Fact]
    public void Attribute_des_ORDER_stehen_in_der_Reihenfolge_der_Erhebung()
    {
        var withAddress = ImportXmlWriter.WriteOrders(TabletSamples.Header, [TabletSamples.OrderFile(withAddress: true)]);
        var withoutAddress = ImportXmlWriter.WriteOrders(TabletSamples.Header, [TabletSamples.OrderFile(withAddress: false)]);

        AttributeOrder(withAddress, "ORDER").Should().Be(TabletSamples.OrderWithAddress);
        AttributeOrder(withoutAddress, "ORDER").Should().Be(TabletSamples.OrderWithoutAddress);
    }

    [Fact]
    public void Wurzel_Zusatz_und_Position_stehen_in_der_Reihenfolge_der_Erhebung()
    {
        var bytes = ImportXmlWriter.WriteOrders(TabletSamples.Header, [TabletSamples.OrderFile()]);

        AttributeOrder(bytes, "IMPORT").Should().Be(TabletSamples.ImportRootOrder);
        AttributeOrder(bytes, "ORDER_SUPPLEMENT").Should().Be(TabletSamples.SupplementOrder);
        AttributeOrder(bytes, "POSITION").Should().Be(TabletSamples.PositionOrder);
    }

    [Fact]
    public void Kinder_der_Wurzel_ORDER_vor_ORDER_SUPPLEMENT_vor_POSITION()
    {
        var bytes = ImportXmlWriter.WriteOrders(TabletSamples.Header, [TabletSamples.OrderFile(), TabletSamples.OrderFile(withAddress: false)]);

        var names = Load(bytes).DocumentElement!.ChildNodes.Cast<XmlNode>().Select(node => node.Name).ToList();
        names.Should().StartWith(["ORDER", "ORDER", "ORDER_SUPPLEMENT", "ORDER_SUPPLEMENT", "POSITION"]);
        names.Count(name => name == "POSITION").Should().Be(12);
    }

    [Fact]
    public void Einzug_zwei_Leerzeichen_und_leere_Elemente_mit_Leerzeichen_vor_dem_Schrägstrich()
    {
        var text = TabletSamples.Text(ImportXmlWriter.WriteOrders(TabletSamples.Header, [TabletSamples.OrderFile()]));

        text.Should().Contain("\r\n  <ORDER ORDER_ID=\"300-00017-A2\" ");
        text.Should().Contain("\" />\r\n  <ORDER_SUPPLEMENT ");
        text.Should().Contain("xmlns:xsi=\"http://www.w3.org/2001/XMLSchema-instance\" xmlns:xsd=\"http://www.w3.org/2001/XMLSchema\" xsi:noNamespaceSchemaLocation=\"import.xsd\" comp_id=\"10000001\"");
    }

    [Fact]
    public void Datum_ohne_Uhrzeit_Menge_mit_Punkt_ohne_Nullen_und_feste_Werte()
    {
        var document = Load(ImportXmlWriter.WriteOrders(TabletSamples.Header, [TabletSamples.OrderFile()]));
        var order = (XmlElement)document.GetElementsByTagName("ORDER")[0]!;
        var positions = document.GetElementsByTagName("POSITION").Cast<XmlElement>().ToList();

        order.GetAttribute("ORDERDATE").Should().Be("2026-11-27");
        order.GetAttribute("ORDERTYPE").Should().Be("1");
        order.GetAttribute("COMPLETE").Should().Be("1");
        order.GetAttribute("NEEDSIGN").Should().Be("1");
        order.GetAttribute("VEHICLE_ID").Should().Be("123456", "die Erhebung zeigt die Personalnummer ohne führende Nullen");
        positions.Select(position => position.GetAttribute("QUANTITY")).Should().Equal("1", "1", "1", "1", "12", "1.5");
        positions.Should().AllSatisfy(position =>
        {
            position.GetAttribute("QUANTITY_REAL").Should().Be("0");
            position.GetAttribute("QUANTITY_GET").Should().Be("0");
            position.GetAttribute("ACTION_TYPE").Should().Be("0");
            position.HasAttribute("ORDERNUMBER").Should().BeTrue();
        });
    }

    [Fact]
    public void XR08_Zeilenumbrueche_im_Auftragstext_ueberstehen_das_Lesen()
    {
        var bytes = ImportXmlWriter.WriteOrders(TabletSamples.Header, [TabletSamples.OrderFile()]);

        TabletSamples.Text(bytes).Should().Contain("Dossier-Nr.: 4711&#xD;&#xA;Auftrags-Nr.");
        var order = (XmlElement)Load(bytes).GetElementsByTagName("ORDER")[0]!;
        order.GetAttribute("NOTES").Should().Be("Dossier-Nr.: 4711\r\nAuftrags-Nr.: 300-00017-A2");
    }

    [Fact]
    public void XF05_Unerlaubte_Zeichen_werden_entfernt_statt_den_Lauf_abzubrechen()
    {
        var file = TabletSamples.OrderFile() with { Order = TabletSamples.Order(notes: "A\x0001B\x0008C & <D> \"E\"\x001F") };

        var bytes = ImportXmlWriter.WriteOrders(TabletSamples.Header, [file]);

        var order = (XmlElement)Load(bytes).GetElementsByTagName("ORDER")[0]!;
        order.GetAttribute("NOTES").Should().Be("ABC & <D> \"E\"");
    }

    [Fact]
    public void XF01_Zugangsdaten_der_Wurzel_sind_leer_und_erscheinen_nicht_im_Text_des_Kopfs()
    {
        var bytes = ImportXmlWriter.WriteOrders(TabletSamples.Header, [TabletSamples.OrderFile()]);
        var root = Load(bytes).DocumentElement!;

        root.GetAttribute("loginname").Should().BeEmpty();
        root.GetAttribute("password").Should().BeEmpty();
        new TabletFileHeader(1, "anmeldename", "geheimwert").ToString().Should().NotContain("geheimwert").And.NotContain("anmeldename");
    }

    [Fact]
    public void Ohne_Ladeadresse_fehlen_die_sechs_Adressattribute()
    {
        var order = (XmlElement)Load(ImportXmlWriter.WriteOrders(TabletSamples.Header, [TabletSamples.OrderFile(withAddress: false)])).GetElementsByTagName("ORDER")[0]!;

        foreach (var name in new[] { "PRINCIPAL_STREET", "PRINCIPAL_HOUSENUMBER", "PRINCIPAL_COUNTRY", "PRINCIPAL_STATE", "PRINCIPAL_ZIP", "PRINCIPAL_CITY" })
        {
            order.HasAttribute(name).Should().BeFalse(name);
        }

        order.GetAttribute("PRINCIPAL_APP").Should().BeEmpty();
        order.HasAttribute("PRINCIPAL_APP").Should().BeTrue();
    }

    [Fact]
    public void Strasse_wird_wie_2018_auf_40_Zeichen_gekuerzt_der_Name_nicht()
    {
        var longText = new string('x', 120);
        var file = TabletSamples.OrderFile() with
        {
            Order = TabletSamples.Order() with
            {
                PrincipalName1 = longText,
                LoadAddress = new TabletPrincipalAddress(longText, "8000", "Zürich", "CH"),
            },
        };

        var order = (XmlElement)Load(ImportXmlWriter.WriteOrders(TabletSamples.Header, [file])).GetElementsByTagName("ORDER")[0]!;

        order.GetAttribute("PRINCIPAL_STREET").Should().HaveLength(40);
        order.GetAttribute("PRINCIPAL_NAME1").Should().HaveLength(120);
    }

    [Fact]
    public void Mitarbeiterliste_Reihenfolge_der_Erhebung_und_XF02_ohne_Passwort()
    {
        var bytes = ImportXmlWriter.WriteUsers(TabletSamples.Header, TabletSamples.Users());
        var users = Load(bytes).GetElementsByTagName("USER").Cast<XmlElement>().ToList();

        TabletSamples.Text(bytes).Should().StartWith(ImportXmlWriter.Declaration + "\r\n");
        HasOnlyCrLf(bytes).Should().BeTrue();
        AttributeOrder(bytes, "USER").Should().Be(TabletSamples.UserOrder);
        users.Should().HaveCount(3);
        users.Should().AllSatisfy(user => user.GetAttribute("PW").Should().BeEmpty());
        users[0].GetAttribute("LOGINNAME").Should().Be("123456");
        users[0].GetAttribute("EMPLOYEE_NUMBER").Should().Be("123456");
        users[0].GetAttribute("COUNTRY").Should().Be("CH");
        users[0].GetAttribute("LANG_ID").Should().Be("DE");
        users.Select(user => user.GetAttribute("ENABLED")).Should().Equal("1", "1", "0");
    }

    [Fact]
    public void Fahrzeugliste_Reihenfolge_der_Erhebung()
    {
        var bytes = ImportXmlWriter.WriteVehicles(TabletSamples.Header, TabletSamples.Vehicles());
        var vehicles = Load(bytes).GetElementsByTagName("VEHICLE").Cast<XmlElement>().ToList();

        AttributeOrder(bytes, "VEHICLE").Should().Be(TabletSamples.VehicleOrder);
        vehicles.Should().AllSatisfy(vehicle => vehicle.GetAttribute("VEHICLESTATUS_ID").Should().Be("100_OK"));
        vehicles[0].GetAttribute("NAME").Should().Be("17 LKW gross");
    }

    [Fact]
    public void Artikelliste_ohne_Deklaration_mit_CRLF_und_sieben_Kindern_in_Reihenfolge()
    {
        var bytes = ImportXmlWriter.WriteItems(TabletSamples.Items());
        var text = TabletSamples.Text(bytes);
        var document = Load(bytes);

        text.Should().StartWith("<DocumentElement>\r\n  <Artikelstamm>\r\n    <ExtKeyArtikel>901</ExtKeyArtikel>\r\n    <Fahrzeugkennung />\r\n");
        HasOnlyCrLf(bytes).Should().BeTrue();
        document.FirstChild!.Name.Should().Be("DocumentElement", "XOR prüft xmlDocument.FirstChild (XM:151)");
        var children = document.GetElementsByTagName("Artikelstamm").Cast<XmlElement>()
            .Select(item => string.Join(' ', item.ChildNodes.Cast<XmlNode>().Select(node => node.Name)))
            .Distinct()
            .ToList();
        children.Should().Equal(TabletSamples.ItemChildren);
        text.Should().Contain("<Bezeichnung>Umzugskarton (M)</Bezeichnung>").And.Contain("<Typ>ARTICLE</Typ>");
    }

    [Fact]
    public void Leere_Listen_ergeben_leere_Wurzeln()
    {
        TabletSamples.Text(ImportXmlWriter.WriteItems([])).Should().Be("<DocumentElement />");
        TabletSamples.Text(ImportXmlWriter.WriteUsers(TabletSamples.Header, [])).Should().EndWith("version=\"1\" />");
    }

    [Fact]
    public void Feldtabellen_tragen_je_Name_eine_Quelle_und_keine_Doppel()
    {
        foreach (var names in new[]
        {
            OrderFileMapping.Order.Select(field => field.Name),
            OrderFileMapping.Position.Select(field => field.Name),
            UserFileMapping.User.Select(field => field.Name),
            VehicleFileMapping.Vehicle.Select(field => field.Name),
            ItemFileMapping.Item.Select(field => field.Name),
        })
        {
            names.Should().OnlyHaveUniqueItems();
        }

        OrderFileMapping.Order.Should().AllSatisfy(field => field.Source.Should().NotBeNullOrWhiteSpace());
    }

    [Fact]
    public void Dateinamen_nach_Erhebung_und_Rueckdatei_nach_Kennung()
    {
        TabletFileNames.Build(TabletFileKinds.Order, "1", 200001).Should().Be("Import_1_200001.xml");
        TabletFileNames.Build(TabletFileKinds.Users, "1", 2).Should().Be("Userlist_1_2.xml");
        TabletFileNames.Build(TabletFileKinds.Vehicles, "1", 3).Should().Be("Vehicle_1_3.xml");
        TabletFileNames.Build(TabletFileKinds.Items, "1", 4).Should().Be("Itemlist_1_4.xml");
        FluentActions.Invoking(() => TabletFileNames.Build(TabletFileKinds.Order, "..\\x", 1)).Should().Throw<ArgumentException>();

        TabletFileNames.TryParseReturnFileName("export_300-00017-A2.xml", out var orderId).Should().BeTrue();
        orderId.Should().Be("300-00017-A2");
        TabletFileNames.TryParseReturnFileName("export_..\\x.xml", out _).Should().BeFalse();
    }

    [Fact]
    public void Name_eines_Anhangs_hat_keine_Pfadteile()
    {
        TabletFileNames.SafeAttachmentName("..\\..\\Windows\\boot.ini", "x", ".bin").Should().Be("boot.ini");
        TabletFileNames.SafeAttachmentName("C:/a/b/Rapport.pdf", "x", ".pdf").Should().Be("Rapport.pdf");
        TabletFileNames.SafeAttachmentName(null, "Kunde_27.11.2026_300-00017-A2-Anhang", ".pdf").Should().Be("Kunde_27.11.2026_300-00017-A2-Anhang.pdf");
        TabletFileNames.SafeAttachmentName("a<b>|c", "x", ".jpg").Should().Be("a_b__c.jpg");
    }

    internal static XmlDocument Load(byte[] bytes)
    {
        var document = new XmlDocument { XmlResolver = null };
        using var stream = new MemoryStream(bytes);
        using var reader = XmlReader.Create(stream, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
        document.Load(reader);
        return document;
    }

    internal static string AttributeOrder(byte[] bytes, string element)
    {
        var node = Load(bytes).GetElementsByTagName(element)[0]!;
        return string.Join(' ', node.Attributes!.Cast<XmlAttribute>()
            .Where(attribute => attribute.Prefix != "xmlns" && attribute.Name != "xmlns")
            .Select(attribute => attribute.LocalName));
    }

    internal static bool HasOnlyCrLf(byte[] bytes)
    {
        for (var i = 0; i < bytes.Length; i++)
        {
            if (bytes[i] == (byte)'\n' && (i == 0 || bytes[i - 1] != (byte)'\r'))
            {
                return false;
            }

            if (bytes[i] == (byte)'\r' && (i + 1 >= bytes.Length || bytes[i + 1] != (byte)'\n'))
            {
                return false;
            }
        }

        return true;
    }
}
