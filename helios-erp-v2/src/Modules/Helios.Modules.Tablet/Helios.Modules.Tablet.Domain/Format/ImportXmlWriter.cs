using System.Text;

namespace Helios.Modules.Tablet.Domain.Format;

/// <summary>
/// Schreibt die Hindateien (Entwurf 4.2, XR-08) aus fertigen Datensätzen: UTF-8 ohne Kennung am
/// Dateianfang, Zeilenende CR LF, Einzug zwei Leerzeichen, Attribute nach den Feldtabellen (XR-13)
/// in der Reihenfolge der Erhebung, leere Elemente als <c>&lt;X … /&gt;</c>, kein Zeilenende nach der
/// Wurzel. <c>IMPORT</c>-Dateien mit Deklaration <c>&lt;?xml version="1.0" encoding="utf-8"?&gt;</c>,
/// die Artikelliste ohne Deklaration (XOR verlangt dort die Wurzel als erstes Kind, <c>XM:151</c>).
/// Unerlaubte Zeichen werden entfernt (XF-05).
/// </summary>
public static class ImportXmlWriter
{
    /// <summary>Deklaration der <c>IMPORT</c>-Dateien.</summary>
    public const string Declaration = "<?xml version=\"1.0\" encoding=\"utf-8\"?>";

    private const string Indent = "  ";

    private static readonly UTF8Encoding _utf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    /// <summary>Auftragsdatei: alle <c>ORDER</c>, dann alle <c>ORDER_SUPPLEMENT</c>, dann alle <c>POSITION</c>.</summary>
    public static byte[] WriteOrders(TabletFileHeader header, IReadOnlyList<TabletOrderFile> orders)
    {
        ArgumentNullException.ThrowIfNull(header);
        ArgumentNullException.ThrowIfNull(orders);

        var children = new List<Action<StringBuilder>>();
        foreach (var file in orders)
        {
            ArgumentNullException.ThrowIfNull(file);
            children.Add(builder => AppendEmptyElement(builder, "ORDER", OrderFileMapping.Order, file.Order));
        }

        foreach (var file in orders)
        {
            foreach (var supplement in file.Supplements)
            {
                children.Add(builder => AppendEmptyElement(builder, "ORDER_SUPPLEMENT", OrderFileMapping.Supplement, supplement));
            }
        }

        foreach (var file in orders)
        {
            foreach (var position in file.Positions)
            {
                children.Add(builder => AppendEmptyElement(builder, "POSITION", OrderFileMapping.Position, position));
            }
        }

        return WriteImport(header, children);
    }

    /// <summary>Mitarbeiterliste: je Mitarbeiter ein <c>USER</c>.</summary>
    public static byte[] WriteUsers(TabletFileHeader header, IReadOnlyList<TabletUser> users)
    {
        ArgumentNullException.ThrowIfNull(header);
        ArgumentNullException.ThrowIfNull(users);
        return WriteImport(header, users.Select<TabletUser, Action<StringBuilder>>(user =>
            builder => AppendEmptyElement(builder, "USER", UserFileMapping.User, user)).ToList());
    }

    /// <summary>Fahrzeugliste: je Fahrzeug ein <c>VEHICLE</c>.</summary>
    public static byte[] WriteVehicles(TabletFileHeader header, IReadOnlyList<TabletVehicle> vehicles)
    {
        ArgumentNullException.ThrowIfNull(header);
        ArgumentNullException.ThrowIfNull(vehicles);
        return WriteImport(header, vehicles.Select<TabletVehicle, Action<StringBuilder>>(vehicle =>
            builder => AppendEmptyElement(builder, "VEHICLE", VehicleFileMapping.Vehicle, vehicle)).ToList());
    }

    /// <summary>
    /// Artikelliste wie <c>DataTable.WriteXml</c>: Wurzel <c>DocumentElement</c> ohne Deklaration, je
    /// Artikel ein <c>Artikelstamm</c> mit sieben Kindelementen; leere Werte als <c>&lt;X /&gt;</c>.
    /// </summary>
    public static byte[] WriteItems(IReadOnlyList<TabletItem> items)
    {
        ArgumentNullException.ThrowIfNull(items);

        var builder = new StringBuilder();
        if (items.Count == 0)
        {
            builder.Append("<DocumentElement />");
            return _utf8.GetBytes(builder.ToString());
        }

        builder.Append("<DocumentElement>");
        foreach (var item in items)
        {
            ArgumentNullException.ThrowIfNull(item);
            builder.Append(TabletText.NewLine).Append(Indent).Append("<Artikelstamm>");
            foreach (var field in ItemFileMapping.Item)
            {
                var value = Clean(field.Value(item), field.MaxLength);
                if (value is null)
                {
                    continue;
                }

                builder.Append(TabletText.NewLine).Append(Indent).Append(Indent).Append('<').Append(field.Name);
                if (value.Length == 0)
                {
                    builder.Append(" />");
                    continue;
                }

                builder.Append('>');
                TabletText.AppendElementText(builder, value);
                builder.Append("</").Append(field.Name).Append('>');
            }

            builder.Append(TabletText.NewLine).Append(Indent).Append("</Artikelstamm>");
        }

        builder.Append(TabletText.NewLine).Append("</DocumentElement>");
        return _utf8.GetBytes(builder.ToString());
    }

    private static byte[] WriteImport(TabletFileHeader header, IReadOnlyList<Action<StringBuilder>> children)
    {
        var builder = new StringBuilder();
        builder.Append(Declaration).Append(TabletText.NewLine);
        builder.Append("<IMPORT xmlns:xsi=\"").Append(ImportRootMapping.XsiNamespace)
            .Append("\" xmlns:xsd=\"").Append(ImportRootMapping.XsdNamespace).Append('"');
        AppendAttributes(builder, ImportRootMapping.Root, header);

        if (children.Count == 0)
        {
            builder.Append(" />");
            return _utf8.GetBytes(builder.ToString());
        }

        builder.Append('>');
        foreach (var child in children)
        {
            builder.Append(TabletText.NewLine).Append(Indent);
            child(builder);
        }

        builder.Append(TabletText.NewLine).Append("</IMPORT>");
        return _utf8.GetBytes(builder.ToString());
    }

    private static void AppendEmptyElement<T>(StringBuilder builder, string name, IReadOnlyList<TabletFieldMap<T>> fields, T record)
    {
        ArgumentNullException.ThrowIfNull(record);
        builder.Append('<').Append(name);
        AppendAttributes(builder, fields, record);
        builder.Append(" />");
    }

    private static void AppendAttributes<T>(StringBuilder builder, IReadOnlyList<TabletFieldMap<T>> fields, T record)
    {
        foreach (var field in fields)
        {
            var value = Clean(field.Value(record), field.MaxLength);
            if (value is null)
            {
                continue;
            }

            builder.Append(' ').Append(field.Name).Append("=\"");
            TabletText.AppendAttributeValue(builder, value);
            builder.Append('"');
        }
    }

    private static string? Clean(string? value, int? maxLength)
    {
        var cleaned = TabletText.RemoveInvalidXmlChars(value);
        return cleaned is null ? null : TabletText.Truncate(cleaned, maxLength);
    }
}

/// <summary>Dateinamen der Hindateien und Rückdateien (XR-10, 2.6).</summary>
public static class TabletFileNames
{
    /// <summary>Endung der Dateien.</summary>
    public const string Extension = ".xml";

    /// <summary>Endung während des Schreibens (XR-11); XOR sieht nur <c>*.xml</c> und <c>*.imp</c>.</summary>
    public const string TemporaryExtension = ".tmp";

    /// <summary>Vorsatz der Rückdateien.</summary>
    public const string ReturnPrefix = "export_";

    /// <summary>Vorsatz je Art der Hindatei (Erhebung: <c>Import_#_#.xml</c>, <c>Userlist_#_#.xml</c>, <c>Vehicle_#_#.xml</c>, <c>Itemlist_#_#.xml</c>).</summary>
    public static string Prefix(int fileKind) => fileKind switch
    {
        TabletFileKinds.Order => "Import",
        TabletFileKinds.Users => "Userlist",
        TabletFileKinds.Vehicles => "Vehicle",
        TabletFileKinds.Items => "Itemlist",
        _ => throw new ArgumentOutOfRangeException(nameof(fileKind), fileKind, "Unbekannte Art der Hindatei."),
    };

    /// <summary>Bildet den Namen, z. B. <c>Import_1_200001.xml</c>.</summary>
    /// <param name="fileKind">Art (<see cref="TabletFileKinds"/>).</param>
    /// <param name="companyFileKey">Erste Zahl im Namen (<c>CompanyFileKey</c>): nur Ziffern und Buchstaben.</param>
    /// <param name="fileNumber">Zweite Zahl (<c>tablet.file_number_seq</c>), grösser 0.</param>
    public static string Build(int fileKind, string companyFileKey, int fileNumber)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(companyFileKey);
        ArgumentOutOfRangeException.ThrowIfLessThan(fileNumber, 1);
        if (!companyFileKey.All(char.IsAsciiLetterOrDigit) || companyFileKey.Length > 20)
        {
            throw new ArgumentException("Der Firmenschlüssel im Dateinamen darf nur Ziffern und Buchstaben enthalten.", nameof(companyFileKey));
        }

        return string.Concat(Prefix(fileKind), "_", companyFileKey, "_", TabletText.Integer(fileNumber), Extension);
    }

    /// <summary>Name der Datei ohne Endung (Grundlage der Suche nach <c>.xml.imp</c> und <c>retry</c>, 5.4).</summary>
    public static string BaseName(string fileName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(fileName);
        return fileName.EndsWith(Extension, StringComparison.OrdinalIgnoreCase) ? fileName[..^Extension.Length] : fileName;
    }

    /// <summary>
    /// Liest die Kennung aus einem Namen <c>export_&lt;ORDER_ID&gt;.xml</c>. Der Name allein entscheidet
    /// nichts (massgebend ist der Inhalt); er dient der Vorauswahl im Ordner.
    /// </summary>
    public static bool TryParseReturnFileName(string? fileName, out string orderId)
    {
        orderId = string.Empty;
        if (string.IsNullOrEmpty(fileName)
            || !fileName.StartsWith(ReturnPrefix, StringComparison.OrdinalIgnoreCase)
            || !fileName.EndsWith(Extension, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var candidate = fileName[ReturnPrefix.Length..^Extension.Length];
        if (!ExternalOrderId.TryParse(candidate, out _, out _))
        {
            return false;
        }

        orderId = candidate;
        return true;
    }

    /// <summary>
    /// Sicherer Dateiname eines Anhangs: nur der letzte Namensteil (keine Pfadteile aus dem Inhalt),
    /// unerlaubte Zeichen durch «_» ersetzt, höchstens 200 Zeichen; ohne Endung die erkannte Endung.
    /// </summary>
    /// <param name="name">Name aus der Datei oder <c>null</c>.</param>
    /// <param name="fallbackBase">Name ohne Endung, falls <paramref name="name"/> leer ist.</param>
    /// <param name="extension">Erkannte Endung mit Punkt (<see cref="AttachmentSniffer"/>).</param>
    public static string SafeAttachmentName(string? name, string fallbackBase, string extension)
    {
        ArgumentNullException.ThrowIfNull(fallbackBase);
        ArgumentNullException.ThrowIfNull(extension);

        var candidate = (name ?? string.Empty).Replace('\\', '/');
        var slash = candidate.LastIndexOf('/');
        if (slash >= 0)
        {
            candidate = candidate[(slash + 1)..];
        }

        candidate = Sanitize(candidate).Trim().Trim('.');
        if (candidate.Length == 0)
        {
            candidate = Sanitize(fallbackBase).Trim().Trim('.');
        }

        if (candidate.Length == 0)
        {
            candidate = "Anhang";
        }

        var hasExtension = Path.HasExtension(candidate) && Path.GetExtension(candidate).Length is > 1 and <= 6;
        if (!hasExtension)
        {
            candidate += extension;
        }

        return TabletText.Truncate(candidate, 200);
    }

    private static string Sanitize(string value)
    {
        var builder = new StringBuilder(value.Length);
        foreach (var ch in value)
        {
            builder.Append(char.IsControl(ch) || ch is '<' or '>' or ':' or '"' or '/' or '\\' or '|' or '?' or '*' ? '_' : ch);
        }

        return builder.ToString();
    }
}
