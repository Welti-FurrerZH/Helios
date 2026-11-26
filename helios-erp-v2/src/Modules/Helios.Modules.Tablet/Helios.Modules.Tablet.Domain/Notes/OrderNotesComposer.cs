using System.Globalization;
using System.Text;
using Helios.Modules.Tablet.Domain.Format;

namespace Helios.Modules.Tablet.Domain.Notes;

/// <summary>Name und Telefon einer Person im Kopf des Auftragstexts.</summary>
public sealed record TabletNotesPerson(string Name, string Phone)
{
    /// <summary>Leere Angabe.</summary>
    public static TabletNotesPerson None { get; } = new(string.Empty, string.Empty);
}

/// <summary>Eine Adresse der Etappe im Auftragstext (Reihenfolge der Etappe).</summary>
/// <param name="Kind">1 Laden («L»), sonst Abladen («A»).</param>
public sealed record TabletNotesAddress(
    int Kind,
    string Zip,
    string City,
    string Street,
    string AddressLine2,
    string Name,
    string FirstName,
    string Company,
    string Floor,
    string Distance,
    string Remarks,
    string Phone);

/// <summary>Eine Artikelzeile im Auftragstext.</summary>
public sealed record TabletNotesItem(string Text, decimal Quantity);

/// <summary>Alles, was der Auftragstext <c>NOTES</c> braucht (Entwurf 4.5). Texte sind reiner Text.</summary>
/// <param name="DossierNumber">«Dossier-Nr.»; so, wie sie erscheinen soll.</param>
/// <param name="OrderId">«Auftrags-Nr.»: die Kennung <c>ORDER_ID</c>.</param>
/// <param name="VehicleDemand">«Fahrzeuge»: Bedarf aus den Dienstleistungspositionen.</param>
/// <param name="StaffDemand">«Mitarbeiter»: Bedarf aus den Dienstleistungspositionen.</param>
/// <param name="CaseWorker">«Sachbearbeiter».</param>
/// <param name="Advisor">«Berater».</param>
/// <param name="Principal">«Auftraggeber» (wie <c>PRINCIPAL_NAME1</c>).</param>
/// <param name="Contact">«Kontakt».</param>
/// <param name="Reference">«Referenz» (Bestellnummer des Kunden).</param>
/// <param name="Freight">«Transportgut».</param>
/// <param name="ExecutionDate">«Ausführungsdatum» (Datum von der Etappe).</param>
/// <param name="DepotTimeFrom">«Zeit Depot».</param>
/// <param name="DepotTimeTo">Ende der Depot-Zeit (für die Dauer).</param>
/// <param name="CustomerTimeFrom">«Kunden Zeit».</param>
/// <param name="BreakHours">Pause der Etappe in Stunden (für die Dauer).</param>
/// <param name="Addresses">Adressen in der Reihenfolge der Etappe.</param>
/// <param name="AuxiliaryMaterial">«Hilfsmaterial».</param>
/// <param name="Instructions">«Instruktionen».</param>
/// <param name="HeavyItems">«Schwercolis».</param>
/// <param name="Assembly">«Montage».</param>
/// <param name="Packing">«Verpacken».</param>
/// <param name="Items">Artikelzeilen der Etappe.</param>
public sealed record TabletOrderNotesInput(
    string DossierNumber,
    string OrderId,
    string VehicleDemand,
    string StaffDemand,
    TabletNotesPerson CaseWorker,
    TabletNotesPerson Advisor,
    string Principal,
    TabletNotesPerson Contact,
    string Reference,
    string Freight,
    DateOnly ExecutionDate,
    TimeOnly? DepotTimeFrom,
    TimeOnly? DepotTimeTo,
    TimeOnly? CustomerTimeFrom,
    decimal BreakHours,
    IReadOnlyList<TabletNotesAddress> Addresses,
    string AuxiliaryMaterial,
    string Instructions,
    string HeavyItems,
    string Assembly,
    string Packing,
    IReadOnlyList<TabletNotesItem> Items);

/// <summary>
/// Bildet den Auftragstext <c>NOTES</c> (XR-20) wie <c>clsImportOrder.MakeOrderNotes</c> (<c>MI:174-185</c>,
/// <c>MI:213-351</c>): Kopf, Trenner, Datum und Zeiten, Adressen, Hinweise, Artikel; Zeilenende CR LF,
/// Trenner <c>\r\n --------- \r\n</c>. Abweichend vom Stand 2018 erscheinen die Zeiten als «HH:mm»
/// (das Original gab die Spalte der Datenbank roh aus; am Original zu bestätigen, Vergleich V1). Der
/// Text enthält Namen und Telefonnummern: Er wird nie protokolliert.
/// </summary>
public static class OrderNotesComposer
{
    /// <summary>Trenner zwischen den Teilen.</summary>
    public const string Separator = "\r\n --------- \r\n";

    private static readonly string[] _dayNames = ["Sonntag", "Montag", "Dienstag", "Mittwoch", "Donnerstag", "Freitag", "Samstag"];

    private static readonly string[] _monthNames =
        ["Januar", "Februar", "März", "April", "Mai", "Juni", "Juli", "August", "September", "Oktober", "November", "Dezember"];

    /// <summary>Bildet den Text.</summary>
    public static string Compose(TabletOrderNotesInput input)
    {
        ArgumentNullException.ThrowIfNull(input);

        var head = new StringBuilder();
        head.Append("Dossier-Nr.: ").Append(input.DossierNumber).Append(TabletText.NewLine);
        head.Append("Auftrags-Nr.: ").Append(input.OrderId).Append(TabletText.NewLine);
        head.Append("Fahrzeuge: ").Append(input.VehicleDemand).Append(TabletText.NewLine);
        head.Append("Mitarbeiter: ").Append(input.StaffDemand).Append(TabletText.NewLine);
        head.Append("Sachbearbeiter: ").Append(input.CaseWorker.Name).Append(" / ").Append(input.CaseWorker.Phone).Append(TabletText.NewLine);
        head.Append("Berater: ").Append(input.Advisor.Name).Append(" / ").Append(input.Advisor.Phone).Append(TabletText.NewLine);
        head.Append("Auftraggeber: ").Append(input.Principal).Append(TabletText.NewLine);
        head.Append("Kontakt: ").Append(input.Contact.Name).Append(" / ").Append(input.Contact.Phone).Append(TabletText.NewLine);
        head.Append("Referenz: ").Append(input.Reference).Append(TabletText.NewLine);
        head.Append("Transportgut: ").Append(input.Freight).Append(TabletText.NewLine);

        var times = new StringBuilder();
        times.Append("Ausführungsdatum: ").Append(LongDate(input.ExecutionDate)).Append(TabletText.NewLine);
        times.Append("Zeit Depot: ").Append(TabletText.Time(input.DepotTimeFrom))
            .Append(" Kunden Zeit: ").Append(TabletText.Time(input.CustomerTimeFrom)).Append(TabletText.NewLine);
        times.Append("Dauer ca: ").Append(Duration(input.DepotTimeFrom, input.DepotTimeTo, input.BreakHours).ToString("0.0#", CultureInfo.InvariantCulture))
            .Append(" Std.").Append(Separator);

        var addresses = new StringBuilder();
        for (var i = 0; i < input.Addresses.Count; i++)
        {
            var address = input.Addresses[i];
            var label = (address.Kind == 1 ? "L" : "A") + (i + 1).ToString(CultureInfo.InvariantCulture);
            var line = new StringBuilder();
            foreach (var part in new[]
            {
                address.Zip, address.City, address.Street, address.AddressLine2, address.Name, address.FirstName,
                address.Company, address.Floor, address.Distance, address.Remarks, address.Phone,
            })
            {
                if (!string.IsNullOrEmpty(part))
                {
                    line.Append(' ').Append(part);
                }
            }

            addresses.Append(label).Append(": ").Append(line).Append(Separator);
        }

        var hints = new StringBuilder();
        AppendHint(hints, "Hilfsmaterial: ", input.AuxiliaryMaterial);
        AppendHint(hints, "Instruktionen: ", input.Instructions);
        AppendHint(hints, "Schwercolis: ", input.HeavyItems);
        AppendHint(hints, "Montage: ", input.Assembly);
        AppendHint(hints, "Verpacken: ", input.Packing);

        var items = new StringBuilder();
        foreach (var item in input.Items)
        {
            if (!string.IsNullOrEmpty(item.Text))
            {
                items.Append(item.Text);
            }

            if (item.Quantity > 0m)
            {
                items.Append(", Menge: ").Append(item.Quantity.ToString("0.0#", CultureInfo.InvariantCulture));
            }

            items.Append(Separator);
        }

        return string.Concat(
            head.ToString(),
            Separator,
            times.ToString(),
            Separator,
            addresses.ToString(),
            Separator,
            hints.ToString(),
            Separator,
            items.ToString());
    }

    /// <summary>
    /// «Dauer ca»: Depot-Zeit bis minus von, abzüglich Pause, in Stunden (nie negativ); ohne beide
    /// Zeiten 0. Endet die Depot-Zeit vor dem Beginn, gilt sie für den nächsten Tag.
    /// </summary>
    public static decimal Duration(TimeOnly? from, TimeOnly? to, decimal breakHours)
    {
        if (from is not { } start || to is not { } end)
        {
            return 0m;
        }

        var span = end.ToTimeSpan() - start.ToTimeSpan();
        if (span < TimeSpan.Zero)
        {
            span += TimeSpan.FromDays(1);
        }

        var hours = (decimal)span.TotalMinutes / 60m - breakHours;
        return hours < 0m ? 0m : Math.Round(hours, 2, MidpointRounding.AwayFromZero);
    }

    /// <summary>Langes Datum wie <c>ToLongDateString()</c> in de-CH: «Donnerstag, 26. November 2026».</summary>
    public static string LongDate(DateOnly date) =>
        string.Concat(
            _dayNames[(int)date.DayOfWeek],
            ", ",
            date.Day.ToString(CultureInfo.InvariantCulture),
            ". ",
            _monthNames[date.Month - 1],
            " ",
            date.Year.ToString(CultureInfo.InvariantCulture));

    private static void AppendHint(StringBuilder builder, string label, string text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return;
        }

        builder.Append(label).Append(text).Append(Separator);
    }
}
