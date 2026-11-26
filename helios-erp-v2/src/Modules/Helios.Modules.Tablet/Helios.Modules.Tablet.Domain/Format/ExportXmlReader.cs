using System.Globalization;
using System.Xml;
using System.Xml.Linq;

namespace Helios.Modules.Tablet.Domain.Format;

/// <summary>Inhalt einer Rückdatei <c>export_&lt;ORDER_ID&gt;.xml</c> (Entwurf 2.6).</summary>
/// <param name="CompanyId"><c>comp_id</c> der Wurzel <c>EXPORT</c> (XR-32 prüft der Aufrufer).</param>
/// <param name="OrderId"><c>ORDER_ID</c> des <c>ORDER</c>; eine gültige <see cref="ExternalOrderId"/>.</param>
/// <param name="Signer">Name des Unterzeichners; leer ohne.</param>
/// <param name="Signature">Unterschrift als Bild; <c>null</c> ohne oder bei unlesbarem Base64.</param>
/// <param name="Signer2">Zweiter Unterzeichner; <c>null</c>, wenn das Attribut fehlt.</param>
/// <param name="Signature2">Zweite Unterschrift (JPEG); <c>null</c> ohne (XF-13: kein Platzhalter).</param>
/// <param name="WorkStart">Arbeitsbeginn (<c>FREE1</c> des <c>ORDER</c>).</param>
/// <param name="WorkEnd">Arbeitsende (<c>FREE2</c> des <c>ORDER</c>).</param>
/// <param name="RiskAnalysis"><c>RISKANALYSES</c> «ja»/«nein»; <c>null</c>, wenn es fehlt.</param>
/// <param name="Positions">Die <c>POSITION</c> in der Reihenfolge der Datei.</param>
/// <param name="Infos">Die <c>INFO</c> in der Reihenfolge der Datei.</param>
public sealed record TabletReturn(
    uint CompanyId,
    string OrderId,
    string Signer,
    byte[]? Signature,
    string? Signer2,
    byte[]? Signature2,
    TimeOnly? WorkStart,
    TimeOnly? WorkEnd,
    bool? RiskAnalysis,
    IReadOnlyList<TabletReturnPosition> Positions,
    IReadOnlyList<TabletReturnInfo> Infos)
{
    /// <summary>Warnungen zum <c>ORDER</c> und zur ganzen Datei (Regelnamen, keine Inhalte).</summary>
    public IReadOnlyList<string> Warnings { get; init; } = [];
}

/// <summary>Eine <c>POSITION</c> der Rückdatei.</summary>
/// <param name="PositionType"><c>POSTYPE_ID</c>; 0, wenn unlesbar.</param>
/// <param name="PosId"><c>POS_ID</c> aus der Hindatei; <c>null</c> bei Artikeln, die auf dem Tablet dazukamen.</param>
/// <param name="ItemId"><c>ITEM_ID</c>: Artikelnummer in XOR bzw. Schlüssel der Zuteilung.</param>
/// <param name="Description2"><c>DESCRIPTION2</c>: Personalnummer bzw. Fahrzeugschlüssel; leer bei Material.</param>
/// <param name="Quantity"><c>QUANTITY_REAL</c>: Liefermenge, Stunden oder Kilometer; 0, wenn unlesbar (mit Warnung).</param>
/// <param name="BreakHours"><c>QUANTITY_GET</c>: Pause; <c>null</c>, wenn leer.</param>
/// <param name="TimeFrom"><c>FREE1</c>; <c>null</c> ohne Zeit und beim Paar 23:55/00:00 (XF-12).</param>
/// <param name="TimeTo"><c>FREE2</c>; wie <paramref name="TimeFrom"/>.</param>
/// <param name="Warnings">Warnungen dieser Position (Regelnamen).</param>
public sealed record TabletReturnPosition(
    int PositionType,
    int? PosId,
    string ItemId,
    string Description2,
    decimal Quantity,
    decimal? BreakHours,
    TimeOnly? TimeFrom,
    TimeOnly? TimeTo,
    IReadOnlyList<string> Warnings);

/// <summary>Eine <c>INFO</c> der Rückdatei.</summary>
/// <param name="InfoType"><c>INFOTYPE_ID</c> (1, 2 Zusatzangaben; 3 Rapporttext; 4 Bedingung; 5 Bemerkung oder Anhang; 6 Notiz; 10 Verlegung); 0 ohne.</param>
/// <param name="Description1"><c>DESCRIPTION1</c>: Frage, Text oder Dateiname.</param>
/// <param name="Text"><c>DESCRIPTION2</c> als Text; <c>null</c> bei einem Anhang oder ohne Attribut.</param>
/// <param name="File">Der Anhang (Art 5 mit gültigem Base64 ab 64 Zeichen, XR-30); sonst <c>null</c>.</param>
public sealed record TabletReturnInfo(int InfoType, string Description1, string? Text, byte[]? File);

/// <summary>
/// Liest eine Rückdatei (XR-21 bis XR-33, Lesen): ohne DTD und ohne externe Entitäten, mit oder ohne
/// Kennung am Dateianfang (die Erhebung zeigt UTF-8 mit Kennung). Lesbar ist nur ein <c>EXPORT</c> mit
/// genau einem <c>ORDER</c> und gültiger Kennung; alles andere scheitert mit
/// <see cref="TabletRules.ReturnUnreadable"/>. Einzelne unlesbare Werte ergeben Warnungen, nie einen
/// stillen Verlust (XF-10).
/// </summary>
public static class ExportXmlReader
{
    /// <summary>Grösste lesbare Datei (die grösste erhobene hat rund 0,9 MB).</summary>
    public const int MaxFileBytes = 64 * 1024 * 1024;

    /// <summary>Kürzeste Base64-Länge eines Anhangs (XR-30).</summary>
    public const int MinAttachmentBase64Length = 64;

    /// <summary>Info-Art «Bemerkung oder Anhang».</summary>
    public const int NoteOrAttachmentInfoType = 5;

    /// <summary>Liest die Bytes einer Rückdatei.</summary>
    public static TabletResult<TabletReturn> Read(ReadOnlyMemory<byte> file)
    {
        if (file.IsEmpty)
        {
            return Unreadable("Die Rückdatei ist leer.");
        }

        if (file.Length > MaxFileBytes)
        {
            return Unreadable("Die Rückdatei ist zu gross.");
        }

        XDocument document;
        try
        {
            using var stream = new MemoryStream(file.ToArray(), writable: false);
            using var reader = XmlReader.Create(stream, new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Prohibit,
                XmlResolver = null,
                IgnoreComments = true,
                IgnoreProcessingInstructions = true,
                IgnoreWhitespace = true,
                MaxCharactersFromEntities = 1024,
                CloseInput = false,
            });
            document = XDocument.Load(reader, LoadOptions.None);
        }
        catch (XmlException)
        {
            return Unreadable("Die Rückdatei ist kein gültiges XML.");
        }

        var root = document.Root;
        if (root is null || root.Name.LocalName != "EXPORT")
        {
            return Unreadable("Die Wurzel der Rückdatei ist nicht EXPORT.");
        }

        if (!uint.TryParse(Attribute(root, "comp_id"), NumberStyles.None, CultureInfo.InvariantCulture, out var companyId))
        {
            return Unreadable("Die Rückdatei trägt keine Firmennummer (comp_id).");
        }

        var orders = root.Elements().Where(element => element.Name.LocalName == "ORDER").ToList();
        if (orders.Count != 1)
        {
            return Unreadable("Die Rückdatei enthält nicht genau ein ORDER.");
        }

        var order = orders[0];
        var orderId = Attribute(order, "ORDER_ID")?.Trim() ?? string.Empty;
        if (!ExternalOrderId.TryParse(orderId, out _, out _))
        {
            return Unreadable("Die Kennung der Etappe (ORDER_ID) ist ungültig.");
        }

        var warnings = new List<string>();
        var signature = DecodeSignature(Attribute(order, "SIGNATURE"), warnings);
        var signer2 = Attribute(order, "SIGNER2");
        var signature2 = DecodeSignature(Attribute(order, "SIGNATURE2"), warnings);
        var workStart = ReadTime(Attribute(order, "FREE1"), warnings);
        var workEnd = ReadTime(Attribute(order, "FREE2"), warnings);
        bool? risk = Attribute(order, "RISKANALYSES")?.Trim().ToUpperInvariant() switch
        {
            null => null,
            "JA" => true,
            "NEIN" => false,
            _ => null,
        };

        var positions = new List<TabletReturnPosition>();
        var infos = new List<TabletReturnInfo>();
        foreach (var element in root.Elements())
        {
            switch (element.Name.LocalName)
            {
                case "POSITION":
                    if (!SameOrder(element, orderId, warnings))
                    {
                        continue;
                    }

                    positions.Add(ReadPosition(element));
                    break;
                case "INFO":
                    if (!SameOrder(element, orderId, warnings))
                    {
                        continue;
                    }

                    infos.Add(ReadInfo(element));
                    break;
            }
        }

        return TabletResult<TabletReturn>.Ok(new TabletReturn(
            companyId,
            orderId,
            Attribute(order, "SIGNER") ?? string.Empty,
            signature,
            signer2,
            signature2,
            workStart,
            workEnd,
            risk,
            positions,
            infos)
        {
            Warnings = warnings.Distinct(StringComparer.Ordinal).ToList(),
        });
    }

    /// <summary>
    /// Entschlüsselt Base64 (mit oder ohne Leerraum). <c>null</c>, wenn der Text leer oder kein Base64 ist.
    /// </summary>
    public static byte[]? TryDecodeBase64(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        var buffer = new byte[(text.Length * 3 / 4) + 3];
        return Convert.TryFromBase64String(text, buffer, out var written) ? buffer[..written] : null;
    }

    private static TabletReturnPosition ReadPosition(XElement element)
    {
        var warnings = new List<string>();
        var typeText = Attribute(element, "POSTYPE_ID");
        if (!int.TryParse(typeText, NumberStyles.None, CultureInfo.InvariantCulture, out var positionType))
        {
            positionType = 0;
            warnings.Add(TabletRules.ReturnPositionTypeUnknown);
        }

        int? posId = null;
        var posText = Attribute(element, "POS_ID")?.Trim();
        if (!string.IsNullOrEmpty(posText))
        {
            if (int.TryParse(posText, NumberStyles.None, CultureInfo.InvariantCulture, out var parsedPos))
            {
                posId = parsedPos;
            }
            else
            {
                warnings.Add(TabletRules.ReturnNumberUnreadable);
            }
        }

        if (!TabletNumbers.TryParseDecimal(Attribute(element, "QUANTITY_REAL"), out var quantity))
        {
            quantity = 0m;
            warnings.Add(TabletRules.ReturnNumberUnreadable);
        }

        decimal? breakHours = null;
        var breakText = Attribute(element, "QUANTITY_GET");
        if (!string.IsNullOrWhiteSpace(breakText))
        {
            if (TabletNumbers.TryParseDecimal(breakText, out var parsedBreak))
            {
                breakHours = parsedBreak;
            }
            else
            {
                warnings.Add(TabletRules.ReturnNumberUnreadable);
            }
        }

        var timeFrom = ReadTime(Attribute(element, "FREE1"), warnings);
        var timeTo = ReadTime(Attribute(element, "FREE2"), warnings);
        if (TabletNumbers.IsNoStampPair(timeFrom, timeTo))
        {
            timeFrom = null;
            timeTo = null;
        }

        return new TabletReturnPosition(
            positionType,
            posId,
            Attribute(element, "ITEM_ID")?.Trim() ?? string.Empty,
            Attribute(element, "DESCRIPTION2")?.Trim() ?? string.Empty,
            quantity,
            breakHours,
            timeFrom,
            timeTo,
            warnings.Distinct(StringComparer.Ordinal).ToList());
    }

    private static TabletReturnInfo ReadInfo(XElement element)
    {
        _ = int.TryParse(Attribute(element, "INFOTYPE_ID"), NumberStyles.None, CultureInfo.InvariantCulture, out var infoType);
        var description1 = Attribute(element, "DESCRIPTION1") ?? string.Empty;
        var description2 = Attribute(element, "DESCRIPTION2");
        if (infoType == NoteOrAttachmentInfoType
            && description2 is { Length: >= MinAttachmentBase64Length }
            && TryDecodeBase64(description2) is { Length: > 0 } file)
        {
            return new TabletReturnInfo(infoType, description1, null, file);
        }

        return new TabletReturnInfo(infoType, description1, description2, null);
    }

    private static bool SameOrder(XElement element, string orderId, List<string> warnings)
    {
        var own = Attribute(element, "ORDER_ID")?.Trim();
        if (own is null || string.Equals(own, orderId, StringComparison.Ordinal))
        {
            return true;
        }

        warnings.Add(TabletRules.ReturnOrderMismatch);
        return false;
    }

    private static byte[]? DecodeSignature(string? text, List<string> warnings)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        var bytes = TryDecodeBase64(text);
        if (bytes is null || bytes.Length == 0)
        {
            warnings.Add(TabletRules.ReturnSignatureUnreadable);
            return null;
        }

        return bytes;
    }

    private static TimeOnly? ReadTime(string? text, List<string> warnings)
    {
        if (!TabletNumbers.TryParseTime(text, out var time, out var capped))
        {
            warnings.Add(TabletRules.ReturnTimeUnreadable);
            return null;
        }

        if (capped)
        {
            warnings.Add(TabletRules.ReturnTimeCapped);
        }

        return time;
    }

    private static string? Attribute(XElement element, string name) =>
        element.Attributes().FirstOrDefault(attribute => attribute.Name.LocalName == name && attribute.Name.Namespace == XNamespace.None)?.Value;

    private static TabletResult<TabletReturn> Unreadable(string message) =>
        TabletResult<TabletReturn>.Fail(TabletRules.ReturnUnreadable, message);
}
