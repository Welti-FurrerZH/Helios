using System.Globalization;
using Helios.Modules.Order.Application.Papers.MaterialSlips;
using Helios.Modules.Order.Domain.Orders;
using Helios.Shared.Domain.Pricing;

namespace Helios.Modules.Order.Application.Papers;

/// <summary>Eine Etappe mit ihren Unterzeilen, wie ein Papier sie druckt.</summary>
/// <param name="Task">Die Etappe.</param>
/// <param name="Positions">Ihre Positionen in der Reihenfolge der Erfassung.</param>
/// <param name="Addresses">Ihre Lade- und Abladeadressen nach Reihenfolge.</param>
/// <param name="Assignments">Ihre zugeteilten Ressourcen.</param>
public sealed record OrderPaperTaskSource(
    OrderTask Task,
    IReadOnlyList<OrderPosition> Positions,
    IReadOnlyList<OrderTaskAddress> Addresses,
    IReadOnlyList<OrderTaskAssignment> Assignments);

/// <summary>Beträge der Auftragsbestätigung aus dem gemeinsamen Rechenkern (nur gelesen, nichts neu gerechnet).</summary>
/// <param name="Prices">Ergebnis von <c>OrderRecalculation.Summarize</c> zu den Positionen der Etappen, in derselben Reihenfolge.</param>
/// <param name="Vat">MwSt. am Auftragsdatum (<c>VatCalculator</c>, Hauswährung).</param>
public sealed record OrderPaperAmounts(PriceCalculation Prices, VatCalculation Vat);

/// <summary>Alles, was <see cref="OrderPaperFactory"/> für ein Papier braucht; ohne Datenbank und Uhr.</summary>
public sealed record OrderPaperSource
{
    public required OrderPaperKind Kind { get; init; }

    public required OrderEntry Order { get; init; }

    /// <summary>Für Papiere je Etappe genau eine; für die Auftragsbestätigung alle nach Datum und Nummer.</summary>
    public required IReadOnlyList<OrderPaperTaskSource> Tasks { get; init; }

    /// <summary>Die Verkehrsträger des Auftrags nach Reihenfolge.</summary>
    public IReadOnlyList<OrderCarrier> Carriers { get; init; } = [];

    /// <summary>Namen und Anschriften aus anderen Modulen.</summary>
    public OrderPaperNames Names { get; init; } = OrderPaperNames.Empty;

    /// <summary>Adresse im Adressfenster: Kundenadresse des Auftrags, sonst die Adresse des Debitors.</summary>
    public Guid? RecipientAddressId { get; init; }

    /// <summary>Name des Debitors (Modul Kunde), falls bekannt.</summary>
    public string? CustomerName { get; init; }

    /// <summary>Dossiernummer in Schreibweise, falls bekannt.</summary>
    public string? DossierNumber { get; init; }

    /// <summary>Nummer des Auftrags, aus dem dieser entstand («Referenz Auftrags-Nr.»).</summary>
    public int? SourceOrderNumber { get; init; }

    /// <summary>
    /// Dossiernummer des Referenzauftrags in Schreibweise, nur wenn er zu einem anderen Dossier gehört
    /// (Materialschein MS-07: «&lt;Dossier der Referenz&gt; / &lt;Dossier&gt;»); sonst <c>null</c>.
    /// </summary>
    public string? SourceDossierNumber { get; init; }

    /// <summary>
    /// Lieferschein mit der bestellten statt der gelieferten Menge (Materialschein MS-03: Bereich des
    /// Auftrags in <see cref="MaterialSlipSettings.OrderedQuantityDepartmentNumbers"/>).
    /// </summary>
    public bool ShowOrderedQuantity { get; init; }

    /// <summary>Einstellungen des Materialscheins (Formular, Firmenname, Bereiche mit bestellter Menge).</summary>
    public MaterialSlipSettings MaterialSlipSettings { get; init; } = MaterialSlipSettings.Original;

    /// <summary>Beträge; nur die Auftragsbestätigung druckt sie.</summary>
    public OrderPaperAmounts? Amounts { get; init; }

    /// <summary>Kürzel der Hauswährung, z. B. «CHF».</summary>
    public string HomeCurrencyCode { get; init; } = "CHF";

    /// <summary>Kürzel der Auftragswährung, wenn sie eine Fremdwährung ist.</summary>
    public string? ForeignCurrencyCode { get; init; }

    /// <summary>Druckdatum.</summary>
    public required DateOnly PrintedOn { get; init; }
}

/// <summary>Namen und Anschriften für ein Papier, nachgeschlagen in einem Zug.</summary>
public sealed class OrderPaperNames
{
    private static readonly IReadOnlyDictionary<int, string> _noTexts = new Dictionary<int, string>();

    /// <summary>Ohne angeschlossene Module: keine Namen.</summary>
    public static OrderPaperNames Empty { get; } = new();

    public IReadOnlyDictionary<Guid, OrderPaperAddress> Addresses { get; init; } = new Dictionary<Guid, OrderPaperAddress>();

    public IReadOnlyDictionary<Guid, OrderPaperCountry> Countries { get; init; } = new Dictionary<Guid, OrderPaperCountry>();

    public IReadOnlyDictionary<Guid, OrderPaperPerson> Users { get; init; } = new Dictionary<Guid, OrderPaperPerson>();

    /// <summary>Bezeichnungen je Typgruppe und Nummer.</summary>
    public IReadOnlyDictionary<int, IReadOnlyDictionary<int, string>> TypeTexts { get; init; } = new Dictionary<int, IReadOnlyDictionary<int, string>>();

    public IReadOnlyDictionary<OrderPaperResourceKey, string> Resources { get; init; } = new Dictionary<OrderPaperResourceKey, string>();

    public IReadOnlyDictionary<Guid, string> Functions { get; init; } = new Dictionary<Guid, string>();

    /// <summary>Bezeichnung eines Typwerts; 0 ergibt leer, eine unbekannte Nummer «Nr. n».</summary>
    public string TypeText(int groupKey, int number)
    {
        if (number <= 0)
        {
            return string.Empty;
        }

        var texts = TypeTexts.TryGetValue(groupKey, out var found) ? found : _noTexts;
        return texts.TryGetValue(number, out var text) && text.Length > 0
            ? text
            : string.Create(CultureInfo.InvariantCulture, $"Nr. {number}");
    }

    /// <summary>Name eines Benutzers; leer, wenn unbekannt.</summary>
    public string UserName(Guid? userId) =>
        userId is { } id && Users.TryGetValue(id, out var person) ? person.DisplayName : string.Empty;

    /// <summary>Name einer Ressource; leer, wenn unbekannt.</summary>
    public string ResourceName(int kind, Guid id) =>
        Resources.TryGetValue(new OrderPaperResourceKey(kind, id), out var name) ? name : string.Empty;

    /// <summary>Name einer Funktion; leer, wenn unbekannt.</summary>
    public string FunctionName(Guid? functionId) =>
        functionId is { } id && Functions.TryGetValue(id, out var name) ? name : string.Empty;

    /// <summary>Name eines Lands für eine Anschrift; leer für die Schweiz, ohne Land und wenn unbekannt.</summary>
    public string ForeignCountryName(Guid? countryId) =>
        countryId is { } id && Countries.TryGetValue(id, out var country) && !string.Equals(country.IsoCode, "CH", StringComparison.OrdinalIgnoreCase)
            ? country.Name
            : string.Empty;
}

/// <summary>
/// Schreibweise auf den Papieren: Daten <c>dd.MM.yyyy</c>, Zeiten <c>HH:mm</c>, Beträge mit Hochkomma
/// als Tausendertrenner und zwei Stellen, unabhängig von der Einstellung des Servers (gleich wie der
/// Druck der Offerte).
/// </summary>
public static class OrderPaperFormat
{
    private static readonly NumberFormatInfo _numbers = new()
    {
        NumberDecimalSeparator = ".",
        NumberGroupSeparator = "'",
        NumberGroupSizes = [3],
        NegativeSign = "-",
    };

    /// <summary>Betrag: «1'234.50».</summary>
    public static string Amount(decimal value) => value.ToString("#,##0.00", _numbers);

    /// <summary>Menge, Stunden, Periode ohne überflüssige Nullen: «2», «3.5», «1'000».</summary>
    public static string Number(decimal value) => value.ToString("#,##0.##", _numbers);

    /// <summary>Datum <c>dd.MM.yyyy</c>; leer ohne Datum.</summary>
    public static string Date(DateOnly? value) =>
        value is { } date ? date.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture) : string.Empty;

    /// <summary>Zeitraum: ein Tag oder «von – bis».</summary>
    public static string DateRange(DateOnly from, DateOnly? to) =>
        to is { } end && end != from ? $"{Date(from)} – {Date(end)}" : Date(from);

    /// <summary>Zeit <c>HH:mm</c>; leer ohne Zeit.</summary>
    public static string Time(TimeOnly? value) =>
        value is { } time ? time.ToString("HH:mm", CultureInfo.InvariantCulture) : string.Empty;

    /// <summary>Zeitfenster «06:30 – 18:00»; leer, wenn beide fehlen.</summary>
    public static string TimeRange(TimeOnly? from, TimeOnly? to) =>
        from is null && to is null ? string.Empty : $"{Time(from)} – {Time(to)}".Trim();

    /// <summary>Zeitfenster ohne Leerzeichen für schmale Tabellenspalten: «06:30–18:00».</summary>
    public static string CompactTimeRange(TimeOnly? from, TimeOnly? to) =>
        from is null && to is null ? string.Empty : $"{Time(from)}–{Time(to)}";

    /// <summary>
    /// Dossiernummer wie in der Oberfläche (<c>formatDossierNumber</c>): bis fünf Stellen unverändert,
    /// sonst «ddd.jj.mm.nnn».
    /// </summary>
    public static string DossierNumber(long? number)
    {
        if (number is not { } value || value <= 0)
        {
            return string.Empty;
        }

        var text = value.ToString(CultureInfo.InvariantCulture);
        if (text.Length <= 5)
        {
            return text;
        }

        string Slice(int start, int end) => start >= text.Length ? string.Empty : text[start..Math.Min(end, text.Length)];
        return string.Join('.', new[] { Slice(0, 3), Slice(3, 5), Slice(5, 7), Slice(7, text.Length) }.Where(part => part.Length > 0));
    }

    /// <summary>Zeichen, die ein Dateiname nicht enthalten darf, werden zu «-».</summary>
    public static string FileName(string name)
    {
        var invalid = new HashSet<char>(Path.GetInvalidFileNameChars()) { '/', '\\', ':', '*', '?', '"', '<', '>', '|' };
        var cleaned = new string(name.Select(character => invalid.Contains(character) || char.IsControl(character) ? '-' : character).ToArray()).Trim();
        return cleaned.Length == 0 ? "Auftragspapier" : cleaned;
    }
}
