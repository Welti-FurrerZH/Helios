namespace Helios.Modules.Invoice.Application.Common.Ports;

/// <summary>
/// Port P-R4 (Entwurf «Rechnung» 6.1): Adressen für Vorschlag, Momentaufnahme und Zahlteil.
/// Adapter: <c>Integration/Invoice/Addresses/InvoiceAddressBookAdapter.cs</c> (Paket R7) mit
/// <c>ListAddressOptionsByIds</c> und der Auswahl der Länder.
/// </summary>
public interface IInvoiceAddressBook
{
    /// <summary><c>false</c>, solange nur die Ersatz-Umsetzung eingetragen ist.</summary>
    bool IsAvailable { get; }

    /// <summary>Die Adressen mit diesen Ids in einem Aufruf, auch inaktive und gelöschte; unbekannte fehlen.</summary>
    Task<IReadOnlyList<InvoiceAddress>> GetManyAsync(IReadOnlyCollection<Guid> addressIds, CancellationToken cancellationToken);
}

/// <summary>Eine Adresse, wie die Rechnung sie braucht.</summary>
/// <param name="Number">Adressnummer (Übergabe an die Buchhaltung).</param>
/// <param name="Name">Vorname und Name bzw. Firma in einer Zeile (Zahlungspflichtiger des Zahlteils).</param>
/// <param name="BlockLines">Zeilen des Adressblocks ohne Kontaktperson, von oben nach unten.</param>
/// <param name="StreetAndNumber">Strasse und Hausnummer in einem Feld.</param>
/// <param name="CountryIsoCode">ISO 3166-1 Alpha-2 des Landes; leer ohne Land.</param>
/// <param name="Language">Sprache der Adresse (de, fr, it, en).</param>
public sealed record InvoiceAddress(
    Guid Id,
    int Number,
    string Name,
    IReadOnlyList<string> BlockLines,
    string StreetAndNumber,
    string Zip,
    string City,
    string CountryIsoCode,
    string Language,
    string Email,
    bool IsActive,
    bool IsDeleted,
    IReadOnlyList<InvoiceAddressContact> Contacts)
{
    /// <summary>
    /// Strasse ohne Hausnummer, wie die Adresse sie führt (strukturierte Adresse «S» des Zahlteils,
    /// zahlteil/B4). Leer bei Altdaten, deren Strasse nur als eine Zeile vorliegt.
    /// </summary>
    public string Street { get; init; } = string.Empty;

    /// <summary>Hausnummer im eigenen Feld; leer, wenn die Adresse keine führt.</summary>
    public string HouseNumber { get; init; } = string.Empty;
}

/// <summary>Kontaktperson einer Adresse.</summary>
/// <param name="Number">Kontaktnummer (Übergabe an die Buchhaltung).</param>
/// <param name="Salutation">Anrede, z. B. «Herr»; leer ohne.</param>
/// <param name="Name">Vorname und Name.</param>
public sealed record InvoiceAddressContact(Guid Id, int Number, string Salutation, string Name, string Email);

/// <summary>Ersatz-Umsetzung: keine Adressen; die Sprache ist dann «de». Folge: Abschliessen wird abgelehnt.</summary>
public sealed class UnavailableInvoiceAddressBook : IInvoiceAddressBook
{
    /// <inheritdoc />
    public bool IsAvailable => false;

    /// <inheritdoc />
    public Task<IReadOnlyList<InvoiceAddress>> GetManyAsync(IReadOnlyCollection<Guid> addressIds, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<InvoiceAddress>>([]);
}
