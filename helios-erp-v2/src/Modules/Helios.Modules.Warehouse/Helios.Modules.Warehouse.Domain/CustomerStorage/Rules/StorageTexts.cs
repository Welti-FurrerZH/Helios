using Helios.Modules.Warehouse.Domain.Rental;

namespace Helios.Modules.Warehouse.Domain.CustomerStorage.Rules;

/// <summary>
/// Texte der Journalzeilen des Kundenlagers (R-KL-15, R-KL-16, R-KL-23, R-KL-24, R-KL-27). Leere Teile fallen
/// weg, am Ende steht nie ein Leerzeichen; höchstens <see cref="CustomerStorageValues.TextMaxLength"/> Zeichen.
/// </summary>
public static class StorageTexts
{
    /// <summary>
    /// Journalzeile der Lagermiete-Zeile (R-KL-15): «Einlagerung für Kunde: ‹Kundenname› ‹Buchungstext›» bzw.
    /// «Auslagerung für Kunde: …» (<c>usp_CUST_SaveCustRentAccountDetail.sql:112-113</c>, <c>:153</c>).
    /// </summary>
    public static string RentJournal(RentMoveType moveType, string customerName, string? bookingText)
    {
        var prefix = moveType switch
        {
            RentMoveType.Delivery => "Einlagerung für Kunde:",
            RentMoveType.Return => "Auslagerung für Kunde:",
            _ => throw new ArgumentOutOfRangeException(nameof(moveType), moveType, "Unbekannte Art der Buchung."),
        };
        return Compose(prefix, customerName, bookingText);
    }

    /// <summary>
    /// Journalzeile des Guts: «Einlagerung: ‹Beschreibung› ‹Buchungstext›», «Auslagerung: …» (bzw. «Auslagerung für
    /// Kunde: …» bei der Auslagerung über die Zeile, R-KL-16) und «Umlagerung: …».
    /// </summary>
    /// <param name="movement">Art der Bewegung.</param>
    /// <param name="description">Beschreibung des Guts.</param>
    /// <param name="bookingText">Buchungstext; leer = ohne.</param>
    /// <param name="forCustomer">Auslagerung über die Lagermiete-Zeile (R-KL-16).</param>
    public static string GoodsJournal(GoodsMovement movement, string description, string? bookingText, bool forCustomer)
    {
        var prefix = movement switch
        {
            GoodsMovement.StoreIn => "Einlagerung:",
            GoodsMovement.Remove => forCustomer ? "Auslagerung für Kunde:" : "Auslagerung:",
            GoodsMovement.Relocate => "Umlagerung:",
            _ => throw new ArgumentOutOfRangeException(nameof(movement), movement, "Unbekannte Bewegung."),
        };
        return Compose(prefix, description, bookingText);
    }

    /// <summary>Anzeigename der Bewegung im Journal (F-KL-10: auch Typ 3; unbekannte Typen als Zahl).</summary>
    public static string MovementName(int movement) =>
        movement switch
        {
            (int)GoodsMovement.StoreIn => "Einlagerung",
            (int)GoodsMovement.Remove => "Auslagerung",
            (int)GoodsMovement.Relocate => "Umlagerung",
            _ => $"Typ {movement}",
        };

    private static string Compose(string prefix, string? first, string? second)
    {
        var parts = new[] { prefix, first?.Trim(), second?.Trim() }.Where(p => !string.IsNullOrEmpty(p));
        return CustomerStorageValues.Truncate(string.Join(' ', parts), CustomerStorageValues.TextMaxLength);
    }
}
