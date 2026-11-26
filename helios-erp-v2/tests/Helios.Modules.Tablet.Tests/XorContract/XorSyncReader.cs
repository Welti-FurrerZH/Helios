using System.Globalization;
using System.Xml;

namespace Helios.Modules.Tablet.Tests.XorContract;

/// <summary>
/// Kleiner Nachbau der Leseregeln des XOR-Abgleichs (<c>decompiled/XOR_XSDispo_Sync/MainSync.cs</c>,
/// Prüfstein V5, Entwurf 7.3). Er bildet nach, was XOR verlangt und wie es Kennungen bildet, ohne
/// Webdienst: Statt Aufträge, Artikel und Mitarbeiter in XOR anzulegen, sammelt er sie und meldet
/// jede Stelle, an der XOR eine Datei abbräche oder einen Auftrag nicht aufs Gerät sendete.
/// </summary>
internal sealed class XorSyncReader
{
    private readonly HashSet<string> _employees = new(StringComparer.Ordinal);
    private readonly HashSet<string> _articles = new(StringComparer.Ordinal);
    private readonly HashSet<string> _vehicleArticles = new(StringComparer.Ordinal);

    /// <summary>Mitarbeiternummern in XOR (zehnstellig).</summary>
    public IReadOnlySet<string> Employees => _employees;

    /// <summary>Artikelnummern in XOR aus der Artikelliste.</summary>
    public IReadOnlySet<string> Articles => _articles;

    /// <summary>Artikelnummern der Fahrzeuge (<c>V.…</c>) aus der Fahrzeugliste.</summary>
    public IReadOnlySet<string> VehicleArticles => _vehicleArticles;

    /// <summary>Gelesene Aufträge (Kennung, Mitarbeiter, Uhrzeit, Positionen).</summary>
    public List<XorOrder> Orders { get; } = [];

    /// <summary>Fehler, an denen XOR die Datei abbräche (sie bliebe als <c>.imp</c> und würde jede Minute wiederholt).</summary>
    public List<string> FileFailures { get; } = [];

    /// <summary>Hinweise, die einen Auftrag nicht aufs Gerät brächten oder Daten verlören.</summary>
    public List<string> Problems { get; } = [];

    /// <summary>
    /// Liest eine Datei wie <c>m_timTimer_Elapsed</c> (<c>XM:119-167</c>): Art nach Inhalt, nicht nach
    /// Namen. Rückgabe: erkannte Art oder <c>null</c>.
    /// </summary>
    public string? Read(byte[] bytes)
    {
        var document = new XmlDocument { XmlResolver = null };
        try
        {
            using var stream = new MemoryStream(bytes);
            using var reader = XmlReader.Create(stream, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
            document.Load(reader);
        }
        catch (XmlException exception)
        {
            FileFailures.Add("Read file failed: " + exception.Message);
            return null;
        }

        string? kind = null;
        var imports = document.GetElementsByTagName("IMPORT");
        if (imports.Count > 0)
        {
            var import = imports[0]!;
            if (import.ChildNodes.Count == 0)
            {
                kind = "leer";
            }
            else
            {
                kind = import.ChildNodes[0]!.Name switch
                {
                    "VEHICLE" => ReadVehicles(import),
                    "USER" => ReadUsers(import),
                    _ => ReadOrders(import),
                };
            }
        }

        // XM:151-153: xmlDocument.FirstChild muss die Wurzel sein; eine Deklaration wäre FirstChild.
        if (document.FirstChild!.Name.Equals("DOCUMENTELEMENT", StringComparison.OrdinalIgnoreCase))
        {
            kind = ReadParts(document.FirstChild);
        }

        return kind;
    }

    private string ReadVehicles(XmlNode import)
    {
        foreach (XmlNode node in import.ChildNodes)
        {
            if (!node.Name.Equals("VEHICLE", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var number = "V." + Attribute(node, "VEHICLE_ID");
            var typeId = Attribute(node, "VEHICLETYPE_ID");
            if (string.IsNullOrEmpty(typeId))
            {
                Problems.Add($"Fahrzeug {number} ohne VEHICLETYPE_ID wird übergangen (XM:1412-1417)");
                continue;
            }

            number += Attribute(node, "NOTE").ToUpperInvariant() switch
            {
                "AGENTUR-INTERN" => "AI",
                "AGENTUR" => "A",
                "PARTNER" => "P",
                _ => string.Empty,
            };
            _vehicleArticles.Add(number);
        }

        return "VEHICLE";
    }

    private string ReadUsers(XmlNode import)
    {
        foreach (XmlNode node in import.ChildNodes)
        {
            if (!node.Name.Equals("USER", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var userId = Attribute(node, "USER_ID");
            if (userId.Length == 0)
            {
                continue;
            }

            // XM:1290: Strings.Format(Conversion.Val(USER_ID), "0000000000").
            var number = Pad(userId);
            if (number == "0000000000")
            {
                Problems.Add("Mitarbeiter mit USER_ID 0 ergibt einen gemeinsamen Mitarbeiter 0000000000 (XF-07)");
            }

            _employees.Add(number);
        }

        return "USER";
    }

    private string ReadParts(XmlNode root)
    {
        foreach (XmlNode item in root.ChildNodes)
        {
            if (!item.Name.Equals("ARTIKELSTAMM", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            string number = string.Empty, key = string.Empty;
            foreach (XmlNode child in item.ChildNodes)
            {
                switch (child.Name.ToUpperInvariant())
                {
                    case "ARTIKELNUMMER":
                        number = child.InnerText;
                        break;
                    case "EXTKEYARTIKEL":
                        key = child.InnerText;
                        break;
                }
            }

            if (number.Length != 0)
            {
                _articles.Add(key.Length == 0 ? number : key);
            }
        }

        return "Artikelstamm";
    }

    private string ReadOrders(XmlNode import)
    {
        var known = new Dictionary<string, XorOrder>(StringComparer.Ordinal);
        foreach (XmlNode node in import.ChildNodes)
        {
            var orderId = Attribute(node, "ORDER_ID");
            switch (node.Name.ToUpperInvariant())
            {
                case "ORDER":
                    var order = ReadOrder(node, orderId);
                    if (order is null)
                    {
                        return "ORDER";
                    }

                    known[orderId] = order;
                    Orders.Add(order);
                    break;
                case "POSITION":
                    if (!known.TryGetValue(orderId, out var owner))
                    {
                        // GetOrderByReference liefert nichts: Die Position bliebe ohne Auftrag.
                        Problems.Add($"POSITION vor ihrem ORDER oder ohne ORDER ({orderId})");
                        continue;
                    }

                    if (!ReadPosition(node, owner))
                    {
                        // XM:264-268: Import aborted, die ganze Datei gilt als gescheitert.
                        return "ORDER";
                    }

                    break;
            }
        }

        foreach (var order in Orders)
        {
            if (order.EmployeeNumber is null)
            {
                Problems.Add($"Auftrag {order.OrderId}: Mitarbeiter nicht gefunden, nicht aufs Gerät gesendet (XM:687-700)");
            }
        }

        return "ORDER";
    }

    private XorOrder? ReadOrder(XmlNode node, string orderId)
    {
        if (orderId.Length == 0 || orderId.Contains('.', StringComparison.Ordinal))
        {
            Problems.Add($"ORDER_ID «{orderId}» ist leer oder enthält einen Punkt; XOR trennt Kennungen am Punkt (XM:528)");
        }

        if (!DateTime.TryParse(Attribute(node, "ORDERDATE"), CultureInfo.GetCultureInfo("de-CH"), DateTimeStyles.None, out var orderDate))
        {
            Problems.Add($"ORDERDATE von {orderId} ist nicht lesbar (XM:492)");
        }

        TimeSpan? time = null;
        var name2 = Attribute(node, "PRINCIPAL_NAME2");
        if (name2.Contains("Zeit:", StringComparison.Ordinal))
        {
            try
            {
                // XM:610-618: Substring(IndexOf("Zeit:") + 6, 5); ein zu kurzer Text wirft und bricht die Datei ab.
                if (TimeSpan.TryParse(name2.Substring(name2.IndexOf("Zeit:", StringComparison.Ordinal) + 6, 5), CultureInfo.InvariantCulture, out var parsed))
                {
                    time = parsed;
                }
            }
            catch (ArgumentOutOfRangeException)
            {
                FileFailures.Add($"PRINCIPAL_NAME2 von {orderId}: zu kurz nach «Zeit:»");
                return null;
            }
        }

        var commission = Attribute(node, "COMMISSION_ID");
        if (commission.Length > 0 && !commission.All(char.IsAsciiDigit))
        {
            Problems.Add($"COMMISSION_ID von {orderId} ist keine Bereichsnummer");
        }

        string? employee = null;
        var leader = Attribute(node, "VEHICLE_ID");
        if (leader.Length > 0)
        {
            var padded = Pad(leader);
            if (_employees.Contains(padded))
            {
                employee = padded;
            }
        }

        return new XorOrder(orderId, orderDate, time, employee, Attribute(node, "NOTES"), Attribute(node, "PICKUP_NOTES"), Attribute(node, "EXTERNALORDER_ID"));
    }

    private bool ReadPosition(XmlNode node, XorOrder order)
    {
        var itemId = Attribute(node, "ITEM_ID");
        var posId = Attribute(node, "POS_ID");
        if (itemId.Contains('.', StringComparison.Ordinal) || posId.Contains('.', StringComparison.Ordinal))
        {
            Problems.Add($"ITEM_ID oder POS_ID von {order.OrderId} enthält einen Punkt (Kennung {order.OrderId}.{itemId}.{posId})");
        }

        switch (Attribute(node, "POSTYPE_ID"))
        {
            case "1":
                // XM:710-792: Artikel über ITEM_ID; fehlt er, legt XOR ihn an (dann ohne Daten der Liste).
                if (!_articles.Contains(itemId))
                {
                    Problems.Add($"Material {itemId} von {order.OrderId} fehlt in der Artikelliste");
                }

                if (!TryParseQuantity(Attribute(node, "QUANTITY")))
                {
                    Problems.Add($"QUANTITY von {order.OrderId}.{posId} ist nicht lesbar (Menge 0)");
                }

                order.Materials.Add(order.OrderId + "." + posId);
                return true;
            case "3":
                var description2 = Attribute(node, "DESCRIPTION2");
                var article = Attribute(node, "NOTES").ToUpperInvariant() switch
                {
                    // XM:799-815: Agentur: Val(DESCRIPTION2) - 100000 und Anhang A bzw. AI; Partner: Anhang P.
                    "AGENTUR-INTERN" => "V." + (Val(description2) - 100000).ToString(CultureInfo.InvariantCulture) + "AI",
                    "AGENTUR" => "V." + (Val(description2) - 100000).ToString(CultureInfo.InvariantCulture) + "A",
                    "PARTNER" => "V." + description2 + "P",
                    _ => "V." + description2,
                };
                if (!_vehicleArticles.Contains(article))
                {
                    Problems.Add($"Fahrzeug {article} von {order.OrderId} fehlt in der Fahrzeugliste");
                }

                order.Vehicles.Add(article);
                return true;
            case "2":
                var number = Val(Attribute(node, "DESCRIPTION2")) == 0 ? string.Empty : Pad(Attribute(node, "DESCRIPTION2"));
                if (number.Length == 0 || !_employees.Contains(number))
                {
                    Problems.Add($"Person {Attribute(node, "DESCRIPTION2")} von {order.OrderId} fehlt in der Mitarbeiterliste; XOR legt sie über den Namen an");
                }

                if (number == order.EmployeeNumber)
                {
                    var from = TimeSpan.TryParse(Attribute(node, "FREE1"), CultureInfo.InvariantCulture, out var start);
                    var to = TimeSpan.TryParse(Attribute(node, "FREE2"), CultureInfo.InvariantCulture, out var end);
                    order.LeaderHours = from && to ? Math.Abs(end.TotalHours - start.TotalHours) : null;
                }
                else
                {
                    order.AdditionalEmployees.Add(itemId + "." + posId);
                }

                return true;
            default:
                Problems.Add($"Unbekannte POSTYPE_ID von {order.OrderId}");
                return true;
        }
    }

    private static bool TryParseQuantity(string text) =>
        double.TryParse(text, NumberStyles.Float, CultureInfo.GetCultureInfo("de-CH"), out _);

    /// <summary><c>Conversion.Val</c>: führende Ziffern, sonst 0.</summary>
    private static long Val(string text)
    {
        var digits = new string(text.Trim().TakeWhile(char.IsAsciiDigit).ToArray());
        return digits.Length == 0 ? 0 : long.Parse(digits, CultureInfo.InvariantCulture);
    }

    private static string Pad(string text) => Val(text).ToString("0000000000", CultureInfo.InvariantCulture);

    /// <summary><c>GetXMLAttribute</c> (<c>XM:1982-1997</c>): fehlendes Attribut ergibt "".</summary>
    private static string Attribute(XmlNode node, string name) => node.Attributes?.GetNamedItem(name)?.Value ?? string.Empty;
}

/// <summary>Ein Auftrag, wie XOR ihn anlegen würde.</summary>
internal sealed record XorOrder(string OrderId, DateTime OrderDate, TimeSpan? PartialOrderTime, string? EmployeeNumber, string WorkDescription, string DispoText, string ResponsiblePerson)
{
    /// <summary>Kennungen der Materialzeilen (<c>ORDER_ID.POS_ID</c>).</summary>
    public List<string> Materials { get; } = [];

    /// <summary>Artikelnummern der Fahrzeuge.</summary>
    public List<string> Vehicles { get; } = [];

    /// <summary>Kennungen der Zusatzmitarbeiter (<c>ITEM_ID.POS_ID</c>).</summary>
    public List<string> AdditionalEmployees { get; } = [];

    /// <summary>Soll-Stunden aus FREE1/FREE2 des Verantwortlichen.</summary>
    public double? LeaderHours { get; set; }
}
