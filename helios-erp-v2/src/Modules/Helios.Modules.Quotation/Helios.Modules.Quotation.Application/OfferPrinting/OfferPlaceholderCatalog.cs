using System.Diagnostics.CodeAnalysis;
using System.Globalization;

namespace Helios.Modules.Quotation.Application.OfferPrinting;

/// <summary>Art einer Marke der Druckvorlage.</summary>
public enum OfferPlaceholderKind
{
    /// <summary>Wertmarke: wird im Absatz durch einen reinen Text ersetzt (maskiert).</summary>
    Value = 0,

    /// <summary>Textmarke: ein Absatz, der nur sie enthält, wird durch einen formatierten Text der Offerte ersetzt.</summary>
    Text = 1,

    /// <summary>Blockmarke: ein Absatz, der nur sie enthält, wird durch Überschriften und Tabellen ersetzt.</summary>
    Block = 2,
}

/// <summary>Eine Marke <c>[[Name]]</c>, die der Druck der Offerte kennt.</summary>
/// <param name="Name">Name ohne Klammern; Gross- und Kleinschreibung zählen.</param>
/// <param name="Description">Was eingesetzt wird.</param>
/// <param name="Kind">Wert-, Text- oder Blockmarke.</param>
/// <param name="Group">Gruppe für die Anzeige in der Maske «Druckvorlage».</param>
public sealed record OfferPlaceholder(string Name, string Description, OfferPlaceholderKind Kind, string Group);

/// <summary>
/// Die Marken des Offertdrucks an genau einer Stelle (Entwurf «Offerte» 5.7, «Regel für weitere
/// Marken»): Name, Beschreibung, Art und Gruppe, dazu je Wertmarke die Quelle im Modell.
/// </summary>
/// <remarks>
/// <para>
/// Auswahl nach dem Entwurf: die Marken von <c>FillRTFTextMarkerLL</c>
/// (<c>decompiled/XS2.App.ReportingCS/…/clsFillWord.cs</c>, kurz <c>FW</c>), deren Quelle ein Feld
/// der Offertmaske ist und die ein Offertschreiben braucht. Die Zeile in <c>FW</c> steht je Marke
/// im Kommentar. Nicht aufgenommen sind Marken von Auftrag und Dossier, Agenten, Sendungsangaben
/// nach der Buchung, Varianten der Personen, <c>FaxDirekt</c> und <c>KontaktFax</c> (Entwurf 5.7).
/// </para>
/// <para>
/// Gegen die drei übernommenen Druckvorlagen geprüft (Export <c>tblTemplate.json</c> vom
/// 12.11.2026): aufgenommen wurde <c>[[Termine]]</c> (zwei Vorlagen, Quelle <c>FW:1205-1228</c>:
/// Daten der Etappen). Nicht aufgenommen ist <c>[[Beilage]]</c> (zwei Vorlagen): Sie listete die
/// Anhänge, die es nicht mehr gibt (Entwurf 2.5, D-033); der Druck meldet sie als nicht ersetzt.
/// Ebenfalls ohne Quelle im Modell und deshalb nicht aufgenommen: <c>[[AbsenderAdresse]]</c>
/// (Text 1 des Bereichs; im Nachbau die Absenderzeile des Drucklayouts, Stufe 2).
/// </para>
/// <para>
/// Die beiden übernommenen Verträge (Stufe 2, zweites PDF) verwenden zusätzlich
/// <c>[[SachbearbeiterInitialen]]</c> (<c>FW:710</c>, Kürzel des Benutzers). Das Kürzel liefert
/// <c>ListUserContactsByIds</c> (Reg. C-051: es steht auf jedem Papier); die Marke ist deshalb
/// aufgenommen und steht bei den Personen.
/// </para>
/// </remarks>
public static class OfferPlaceholderCatalog
{
    private const string GroupDocument = "Beleg";
    private const string GroupRecipient = "Empfänger";
    private const string GroupPeople = "Personen";
    private const string GroupAmounts = "Beträge";
    private const string GroupStageAddresses = "Lade-/Abladeadresse";
    private const string GroupCarriers = "Verkehrsträger";
    private const string GroupTexts = "Texte";
    private const string GroupBlocks = "Blöcke";

    /// <summary>Anzahl Verkehrsträger mit eigenen Marken (Original: 1 bis 3, <c>FW:872-1198</c>).</summary>
    public const int CarrierMarkerCount = 3;

    private static readonly List<ValueEntry> _values = BuildValues();
    private static readonly List<TextEntry> _texts = BuildTexts();
    private static readonly List<OfferPlaceholder> _blocks = BuildBlocks();
    private static readonly List<OfferPlaceholder> _all =
    [
        .. _values.Select(entry => entry.Placeholder),
        .. _texts.Select(entry => entry.Placeholder),
        .. _blocks,
    ];

    private static readonly Dictionary<string, OfferPlaceholder> _byName =
        _all.ToDictionary(placeholder => placeholder.Name, StringComparer.Ordinal);

    /// <summary>Alle Marken: zuerst die Wertmarken nach Gruppe, dann die Text- und die Blockmarken.</summary>
    public static IReadOnlyList<OfferPlaceholder> All { get; } = _all.AsReadOnly();

    /// <summary>Sucht eine Marke nach ihrem genauen Namen.</summary>
    public static bool TryGet(string? name, [NotNullWhen(true)] out OfferPlaceholder? placeholder)
    {
        placeholder = null;
        return name is not null && _byName.TryGetValue(name, out placeholder);
    }

    /// <summary>
    /// Die Werte aller Wertmarken für <c>RichTextPlaceholders.Fill</c>. Jede Wertmarke steht im
    /// Verzeichnis; ohne Wert ist sie <c>null</c> und wird durch nichts ersetzt. Lade- und
    /// Abladeadresse sind die erste Adresse des Typs 1 bzw. 2 der ersten Etappe, die eine hat
    /// (<c>SP/usp_QUOT_WORD_InitQuotation.sql:841-857</c>).
    /// </summary>
    public static IReadOnlyDictionary<string, string?> Values(OfferPrintModel model)
    {
        ArgumentNullException.ThrowIfNull(model);
        var addresses = model.Stages
            .OrderBy(stage => stage.Number)
            .SelectMany(stage => stage.Addresses.OrderBy(address => address.SortOrder))
            .ToList();
        return Fill(new ValueContext(
            model,
            addresses.FirstOrDefault(address => address.TypeNumber == PrintStageAddressTypes.Loading),
            addresses.FirstOrDefault(address => address.TypeNumber == PrintStageAddressTypes.Unloading)));
    }

    /// <summary>
    /// Die Werte für die Beschreibung einer Etappe im Block «Bestellung»: wie <see cref="Values"/>,
    /// aber Lade- und Abladeadresse aus dieser Etappe (Original: <c>FW:546-560</c>).
    /// </summary>
    public static IReadOnlyDictionary<string, string?> ValuesForStage(OfferPrintModel model, OfferPrintStage stage)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(stage);
        var addresses = stage.Addresses.OrderBy(address => address.SortOrder).ToList();
        return Fill(new ValueContext(
            model,
            addresses.FirstOrDefault(address => address.TypeNumber == PrintStageAddressTypes.Loading),
            addresses.FirstOrDefault(address => address.TypeNumber == PrintStageAddressTypes.Unloading)));
    }

    /// <summary>Der formatierte Text einer Textmarke; <c>null</c>, wenn der Name keine Textmarke ist.</summary>
    public static string? TextOf(string name, OfferPrintModel model)
    {
        ArgumentNullException.ThrowIfNull(model);
        var entry = _texts.Find(candidate => string.Equals(candidate.Placeholder.Name, name, StringComparison.Ordinal));
        return entry?.Text(model);
    }

    private static Dictionary<string, string?> Fill(ValueContext context)
    {
        var values = new Dictionary<string, string?>(_values.Count, StringComparer.Ordinal);
        foreach (var entry in _values)
        {
            values[entry.Placeholder.Name] = entry.Value(context);
        }

        return values;
    }

    private static List<ValueEntry> BuildValues()
    {
        var entries = new List<ValueEntry>();

        void Add(string name, string description, string group, Func<ValueContext, string?> value) =>
            entries.Add(new ValueEntry(new OfferPlaceholder(name, description, OfferPlaceholderKind.Value, group), value));

        // Beleg
        Add("OffertNummer", "Offertnummer", GroupDocument, c => OfferPrintFormat.Empty(c.Model.Number)); // FW:277
        Add("OffertDatum", "Offertdatum (TT.MM.JJJJ)", GroupDocument, c => OfferPrintFormat.DateOrEmpty(c.Model.OfferDate)); // FW:281
        Add("OffertTitel", "Titel der Offerte", GroupDocument, c => OfferPrintFormat.Empty(c.Model.Title)); // FW:295
        Add("ReferenzNr", "Referenz des Kunden", GroupDocument, c => OfferPrintFormat.Empty(c.Model.Reference)); // FW:392
        Add("ErsterKundenkontakt", "Datum des ersten Kundenkontakts", GroupDocument, c => OfferPrintFormat.DateOrEmpty(c.Model.FirstContactDate)); // FW:285
        Add("BesichtigungsTermin", "Datum der Besichtigung", GroupDocument, c => OfferPrintFormat.DateOrEmpty(c.Model.SurveyDate)); // FW:289
        Add("Bereich", "Name des Bereichs", GroupDocument, c => OfferPrintFormat.Empty(c.Model.DepartmentName)); // FW:690
        Add("Sparte", "Name der Sparte", GroupDocument, c => OfferPrintFormat.Empty(c.Model.BranchName)); // FW:694
        Add("Kundennummer", "Nummer des Kunden", GroupDocument, c => OfferPrintFormat.Empty(c.Model.CustomerNumber)); // FW:269
        Add("Zahlungskondition", "Zahlungskondition", GroupDocument, c => OfferPrintFormat.Empty(c.Model.PaymentTermText)); // FW:858
        Add("KontaktArt", "Kontaktart", GroupDocument, c => OfferPrintFormat.Empty(c.Model.ContactTypeText)); // FW:424
        Add("Volumen", "Feld «Volumen»", GroupDocument, c => OfferPrintFormat.Empty(c.Model.VolumeText)); // FW:866
        Add("Wert", "Feld «Objekt»", GroupDocument, c => OfferPrintFormat.Empty(c.Model.ObjectText)); // FW:862
        Add("Termine", "Daten der Etappen ohne Option, je Etappe eine Zeile «von - bis»", GroupDocument, c => Dates(c.Model)); // FW:1205-1228

        // Empfänger
        Add("BriefAnrede", "Briefanrede der Kontaktperson, sonst der Kundenadresse", GroupRecipient, c => OfferPrintFormat.Empty(c.Model.Recipient?.LetterSalutation)); // FW:303
        Add("Nachname", "Name der Kundenadresse", GroupRecipient, c => OfferPrintFormat.Empty(c.Model.Recipient?.Name)); // FW:307
        Add("Vorname", "Vorname der Kundenadresse", GroupRecipient, c => OfferPrintFormat.Empty(c.Model.Recipient?.FirstName)); // FW:311
        Add("Adresse", "Adressblock der Kundenadresse (mehrzeilig)", GroupRecipient, c => Lines(c.Model.Recipient)); // FW:315
        Add("KontaktVorname", "Vorname der Kontaktperson", GroupRecipient, c => OfferPrintFormat.Empty(c.Model.Recipient?.ContactFirstName)); // FW:319
        Add("KontaktName", "Name der Kontaktperson", GroupRecipient, c => OfferPrintFormat.Empty(c.Model.Recipient?.ContactName)); // FW:323
        Add("AdresseAcount", "Adressblock der Rechnungsadresse (mehrzeilig)", GroupRecipient, c => Lines(c.Model.InvoiceRecipient)); // FW:327
        Add("Kontaktperson1", "Kontaktperson 1 (weitere Angaben)", GroupRecipient, c => OfferPrintFormat.Empty(c.Model.ContactDetails.Person1)); // FW:396
        Add("Kontaktperson2", "Kontaktperson 2 (weitere Angaben)", GroupRecipient, c => OfferPrintFormat.Empty(c.Model.ContactDetails.Person2)); // FW:400
        Add("KontaktTelefon1", "Telefon 1 (weitere Angaben)", GroupRecipient, c => OfferPrintFormat.Empty(c.Model.ContactDetails.Phone1)); // FW:404
        Add("KontaktTelefon2", "Telefon 2 (weitere Angaben)", GroupRecipient, c => OfferPrintFormat.Empty(c.Model.ContactDetails.Phone2)); // FW:408
        Add("KontaktHandy", "Mobiltelefon (weitere Angaben)", GroupRecipient, c => OfferPrintFormat.Empty(c.Model.ContactDetails.Mobile)); // FW:412
        Add("KontaktEMail", "E-Mail (weitere Angaben)", GroupRecipient, c => OfferPrintFormat.Empty(c.Model.ContactDetails.Email)); // FW:420

        // Personen
        Add("Sachbearbeiter", "Vor- und Nachname des Sachbearbeiters", GroupPeople, c => OfferPrintFormat.Empty(c.Model.Clerk?.DisplayName)); // FW:698
        Add("SachbearbeiterName", "Nachname des Sachbearbeiters", GroupPeople, c => OfferPrintFormat.Empty(c.Model.Clerk?.LastName)); // FW:702
        Add("SachbearbeiterVorname", "Vorname des Sachbearbeiters", GroupPeople, c => OfferPrintFormat.Empty(c.Model.Clerk?.FirstName)); // FW:706
        Add("SachbearbeiterInitialen", "Kürzel des Sachbearbeiters", GroupPeople, c => OfferPrintFormat.Empty(c.Model.Clerk?.Initials)); // FW:710
        Add("SachbearbeiterFunktion", "Funktion des Sachbearbeiters", GroupPeople, c => OfferPrintFormat.Empty(c.Model.Clerk?.Function)); // FW:722
        Add("TelDirekt", "Telefon direkt des Sachbearbeiters", GroupPeople, c => OfferPrintFormat.Empty(c.Model.Clerk?.Phone)); // FW:806
        Add("EMail", "E-Mail des Sachbearbeiters", GroupPeople, c => OfferPrintFormat.Empty(c.Model.Clerk?.Email)); // FW:814
        Add("Aussendienstmitarbeiter", "Vor- und Nachname des Beraters/Vermittlers", GroupPeople, c => OfferPrintFormat.Empty(c.Model.Consultant?.DisplayName)); // FW:734

        // Das Original liest Telefon und E-Mail hier vom Verkäufer (SP/usp_QUOT_WORD_InitQuotation.sql:649-650,
        // Spalte intAccountManagerUserID); der Nachbau nimmt die des Beraters/Vermittlers selbst.
        Add("AussendienstmitarbeiterTelefon", "Telefon des Beraters/Vermittlers", GroupPeople, c => OfferPrintFormat.Empty(c.Model.Consultant?.Phone)); // FW:754
        Add("AussendienstmitarbeiterEMail", "E-Mail des Beraters/Vermittlers", GroupPeople, c => OfferPrintFormat.Empty(c.Model.Consultant?.Email)); // FW:758
        Add("Verkäufer", "Vor- und Nachname des Verkäufers", GroupPeople, c => OfferPrintFormat.Empty(c.Model.Sales?.DisplayName)); // FW:770
        Add("VerkäuferTelefon", "Telefon des Verkäufers", GroupPeople, c => OfferPrintFormat.Empty(c.Model.Sales?.Phone)); // FW:790
        Add("VerkäuferEMail", "E-Mail des Verkäufers", GroupPeople, c => OfferPrintFormat.Empty(c.Model.Sales?.Email)); // FW:794

        // Beträge (gespeicherte Summen; 0 gilt wie im Original als leer)
        Add("PauschalBetragNetto", "Nettobetrag", GroupAmounts, c => OfferPrintFormat.AmountOrEmpty(c.Model.Amounts.Subtotal)); // FW:838
        Add("RabattBetrag", "Rabattbetrag", GroupAmounts, c => OfferPrintFormat.AmountOrEmpty(c.Model.Amounts.Discount)); // FW:834
        Add("PauschalBetragBrutto", "Gesamtbetrag ohne MwSt.", GroupAmounts, c => OfferPrintFormat.AmountOrEmpty(c.Model.Amounts.TotalExclVat)); // FW:830
        Add("PauschalBetragNettoFW", "Nettobetrag in Fremdwährung", GroupAmounts, c => Foreign(c, c.Model.Amounts.SubtotalForeign)); // FW:850
        Add("RabattBetragFW", "Rabattbetrag in Fremdwährung", GroupAmounts, c => Foreign(c, c.Model.Amounts.DiscountForeign)); // FW:846
        Add("PauschalBetragBruttoFW", "Gesamtbetrag ohne MwSt. in Fremdwährung", GroupAmounts, c => Foreign(c, c.Model.Amounts.TotalExclVatForeign)); // FW:842
        Add("RabattInProzent", "Gesamtrabatt in Prozent", GroupAmounts, c => c.Model.DiscountPercent == 0m ? null : OfferPrintFormat.Number(c.Model.DiscountPercent)); // FW:854
        Add("WaehrungISOCode", "ISO-Code der Währung der Offerte", GroupAmounts, c => OfferPrintFormat.Empty(c.Model.Currency.Code)); // FW:822
        Add("WaehrungsSymbol", "Symbol der Währung der Offerte", GroupAmounts, c => OfferPrintFormat.Empty(c.Model.Currency.Symbol)); // FW:826
        Add("MwStBetrag", "MwSt. in Hauswährung (neu)", GroupAmounts, c => c.Model.Amounts.VatAmount is { } vat ? OfferPrintFormat.Amount(vat) : null);
        Add("TotalInklMwSt", "Total inkl. MwSt. in Hauswährung (neu)", GroupAmounts, c => c.Model.Amounts.TotalInclVat is { } total ? OfferPrintFormat.Amount(total) : null);

        // Lade- und Abladeadresse (FW:430-486 und 490-546)
        AddStageAddress(Add, "Lade", "Ladeadresse", context => context.Loading);
        AddStageAddress(Add, "Ablade", "Abladeadresse", context => context.Unloading);

        // Verkehrsträger 1 bis 3 (FW:872-976, 983-1087, 1094-1198)
        for (var number = 1; number <= CarrierMarkerCount; number++)
        {
            var index = number - 1;
            var suffix = number.ToString(CultureInfo.InvariantCulture);
            var of = $" des {suffix}. Verkehrsträgers";
            Add("Verkehrstraeger" + suffix, "Art" + of, GroupCarriers, c => Carrier(c, index, carrier => OfferPrintFormat.Empty(carrier.TypeText)));
            Add("VolumenM3" + suffix, "Volumen in m³" + of, GroupCarriers, c => Carrier(c, index, carrier => carrier.VolumeM3 == 0m ? null : OfferPrintFormat.OneDecimal(carrier.VolumeM3)));
            Add("GewichtKG" + suffix, "Gewicht in kg" + of, GroupCarriers, c => Carrier(c, index, carrier => carrier.WeightKg == 0m ? null : OfferPrintFormat.Whole(carrier.WeightKg)));
            Add("ETSDatum" + suffix, "ETS-Datum" + of, GroupCarriers, c => Carrier(c, index, carrier => OfferPrintFormat.DateOrEmpty(carrier.EtsDate)));
            Add("ETSOrt" + suffix, "ETS-Ort" + of, GroupCarriers, c => Carrier(c, index, carrier => OfferPrintFormat.Empty(carrier.EtsCity)));
            Add("ETADatum" + suffix, "ETA-Datum" + of, GroupCarriers, c => Carrier(c, index, carrier => OfferPrintFormat.DateOrEmpty(carrier.EtaDate)));
            Add("ETAOrt" + suffix, "ETA-Ort" + of, GroupCarriers, c => Carrier(c, index, carrier => OfferPrintFormat.Empty(carrier.EtaCity)));
            Add("Laufzeit" + suffix, "Laufzeit" + of, GroupCarriers, c => Carrier(c, index, carrier => OfferPrintFormat.Empty(carrier.Duration)));
            Add("AnzahlCollis" + suffix, "Anzahl Collis" + of, GroupCarriers, c => Carrier(c, index, carrier => carrier.CollisCount == 0 ? null : OfferPrintFormat.Whole(carrier.CollisCount)));
            Add("Abholdatum" + suffix, "Abholdatum" + of, GroupCarriers, c => Carrier(c, index, carrier => OfferPrintFormat.DateOrEmpty(carrier.PickupDate)));
            Add("Auslieferungsdatum" + suffix, "Auslieferungsdatum" + of, GroupCarriers, c => Carrier(c, index, carrier => OfferPrintFormat.DateOrEmpty(carrier.DeliveryDate)));
            Add("Packdatum" + suffix, "Packdatum" + of, GroupCarriers, c => Carrier(c, index, carrier => OfferPrintFormat.DateOrEmpty(carrier.PackingDate)));
        }

        return entries;
    }

    private static void AddStageAddress(
        Action<string, string, string, Func<ValueContext, string?>> add,
        string prefix,
        string label,
        Func<ValueContext, OfferPrintStageAddress?> address)
    {
        add(prefix + "Firma", "Firma der " + label, GroupStageAddresses, c => OfferPrintFormat.Empty(address(c)?.CompanyName));
        add(prefix + "Name", "Name der " + label, GroupStageAddresses, c => OfferPrintFormat.Empty(address(c)?.Name));
        add(prefix + "Vorname", "Vorname der " + label, GroupStageAddresses, c => OfferPrintFormat.Empty(address(c)?.FirstName));
        add(prefix + "Adresse1", "Strasse 1 der " + label, GroupStageAddresses, c => OfferPrintFormat.Empty(address(c)?.Street1));
        add(prefix + "Adresse2", "Strasse 2 der " + label, GroupStageAddresses, c => OfferPrintFormat.Empty(address(c)?.Street2));
        add(prefix + "PLZ", "PLZ der " + label, GroupStageAddresses, c => OfferPrintFormat.Empty(address(c)?.Zip));
        add(prefix + "Ort", "Ort der " + label, GroupStageAddresses, c => OfferPrintFormat.Empty(address(c)?.City));
        add(prefix + "Land", "Land der " + label, GroupStageAddresses, c => OfferPrintFormat.Empty(address(c)?.CountryName));
        add(prefix + "Stockwerk", "Stockwerk der " + label, GroupStageAddresses, c => OfferPrintFormat.Empty(address(c)?.Floor));
        add(prefix + "Lift", "Lift der " + label, GroupStageAddresses, c => OfferPrintFormat.Empty(address(c)?.Elevator));
        add(prefix + "Distanz", "Distanz der " + label, GroupStageAddresses, c => OfferPrintFormat.Empty(address(c)?.Distance));
        add(prefix + "Bemerkung", "Bemerkung der " + label, GroupStageAddresses, c => OfferPrintFormat.Empty(address(c)?.Remarks));
    }

    private static List<TextEntry> BuildTexts() =>
    [
        Text("Einleitung", "Text «Einleitung»", model => model.Texts.Intro), // FW:146
        Text("Leistungsdetail1", "Text «Unsere Leistungen»", model => model.Texts.OurServices), // FW:156
        Text("Leistungsdetail2", "Text «Ihre Leistungen»", model => model.Texts.YourServices), // FW:166
        Text("Spezielles", "Text «Spezielles»", model => model.Texts.Special), // FW:176
        Text("Bemerkungen", "Text «Bemerkungen»", model => model.Texts.Remarks), // FW:186
        Text("Abschluss", "Text «Abschluss»", model => model.Texts.Closing), // FW:196
        Text("Transportgut", "Text «Transportgut»", model => model.Texts.Freight), // FW:206
        Text("Instruktionen", "Beschreibung der ersten Etappe ohne Option", model => OfferPrintStages.Printed(model, options: false).FirstOrDefault()?.DescriptionText ?? ""), // FW:214-216
    ];

    private static TextEntry Text(string name, string description, Func<OfferPrintModel, string> text) =>
        new(new OfferPlaceholder(name, description, OfferPlaceholderKind.Text, GroupTexts), text);

    private static List<OfferPlaceholder> BuildBlocks() =>
    [
        Block(OfferBlockNames.Order, "Je Etappe ohne Option: Überschrift, Beschreibung und je Art eine Tabelle der Positionen mit Total"),
        Block(OfferBlockNames.OrderWithoutFlat, "Wie «Bestellung», nur Dienstleistung, Verkauf, Miete, Lagermiete und Gebühren"),
        Block(OfferBlockNames.OrderFlatNational, "Wie «Bestellung», nur Pauschal National"),
        Block(OfferBlockNames.OrderFlatInternational, "Wie «Bestellung», nur Pauschal International"),
        Block(OfferBlockNames.OrderWarehouse, "Wie «Bestellung», nur Lagermiete"),
        Block(OfferBlockNames.OrderWithoutWarehouse, "Wie «Bestellung», ohne Lagermiete"),
        Block(OfferBlockNames.OrderOption, "Wie «Bestellung», für die Etappen mit «Option»"),
        Block(OfferBlockNames.CostSummary, "Kostenzusammenstellung: je Art ein Betrag, Rabatt, Total ohne MwSt."),
        Block(OfferBlockNames.CostSummaryComplex, "Kostenzusammenstellung mit MwSt. je Code und Total inkl. MwSt."),
        Block(OfferBlockNames.ClerkSignature, "Platz für die Unterschrift des Sachbearbeiters"),
        Block(OfferBlockNames.ConsultantSignature, "Platz für die Unterschrift des Beraters/Vermittlers"),
        Block(OfferBlockNames.SalesSignature, "Platz für die Unterschrift des Verkäufers"),
    ];

    private static OfferPlaceholder Block(string name, string description) =>
        new(name, description, OfferPlaceholderKind.Block, GroupBlocks);

    private static string? Lines(OfferPrintRecipient? recipient) =>
        recipient is null ? null : OfferPrintFormat.Empty(string.Join('\n', recipient.AddressLines.Where(line => !string.IsNullOrWhiteSpace(line))));

    private static string? Foreign(ValueContext context, decimal value) =>
        context.Model.Currency.IsForeign ? OfferPrintFormat.AmountOrEmpty(value) : null;

    private static string? Carrier(ValueContext context, int index, Func<OfferPrintCarrier, string?> value) =>
        index < context.Model.Carriers.Count ? value(context.Model.Carriers[index]) : null;

    /// <summary>
    /// Je gedruckte Etappe ohne Option eine Zeile: «von», «von - bis» oder «- bis». Etappen ohne
    /// Datum entfallen (Original: Leerzeile, <c>FW:1209-1221</c>).
    /// </summary>
    private static string? Dates(OfferPrintModel model)
    {
        var lines = new List<string>();
        foreach (var stage in OfferPrintStages.Printed(model, options: false))
        {
            var from = OfferPrintFormat.Date(stage.DateFrom);
            var to = OfferPrintFormat.Date(stage.DateTo);
            var line = (from.Length, to.Length) switch
            {
                (> 0, > 0) => $"{from} - {to}",
                (> 0, 0) => from,
                (0, > 0) => $"- {to}",
                _ => "",
            };
            if (line.Length > 0)
            {
                lines.Add(line);
            }
        }

        return lines.Count == 0 ? null : string.Join('\n', lines);
    }

    private sealed record ValueContext(OfferPrintModel Model, OfferPrintStageAddress? Loading, OfferPrintStageAddress? Unloading);

    private sealed record ValueEntry(OfferPlaceholder Placeholder, Func<ValueContext, string?> Value);

    private sealed record TextEntry(OfferPlaceholder Placeholder, Func<OfferPrintModel, string> Text);
}

/// <summary>Typen der Etappenadresse (Typgruppe 1106).</summary>
public static class PrintStageAddressTypes
{
    /// <summary>Ladeadresse.</summary>
    public const int Loading = 1;

    /// <summary>Abladeadresse.</summary>
    public const int Unloading = 2;
}
