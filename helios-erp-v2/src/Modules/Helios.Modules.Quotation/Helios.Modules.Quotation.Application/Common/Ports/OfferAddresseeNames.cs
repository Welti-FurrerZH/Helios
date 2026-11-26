namespace Helios.Modules.Quotation.Application.Common.Ports;

// ---------------------------------------------------------------------------
// Port Offerte → Adressen: Namen der Empfänger für Auswahlzeilen (Vertrag 2.1, K-2; Paket 7)
// ---------------------------------------------------------------------------
//
// Der Vertrag (2.6, OfferOptionDto) nennt dafür IOfferAddressBook. Jener Port gehört Paket 4 und
// liest nur eine Adresse je Aufruf; die gebündelte Abfrage steht deshalb hier.
// Adapter im Host (Welle 3, Paket V3-O): Integration/Quotation/OfferHandover/OfferAddresseeNamesAdapter.cs
// mit ListAddressOptionsByIds (je 200 Ids ein Aufruf, AddressOptionDto.DisplayName). Registrierung im Modul:
//   services.TryAddScoped<IOfferAddresseeNames, UnavailableOfferAddresseeNames>();

/// <summary>Namen von Adressen für die Auswahlzeilen der Offerte (Anbieter: Modul Adressen).</summary>
public interface IOfferAddresseeNames
{
    /// <summary><c>true</c>, wenn der Adapter des Hosts angeschlossen ist; die Ersatz-Umsetzung meldet <c>false</c>.</summary>
    bool IsAvailable { get; }

    /// <summary>
    /// Name und Vorname je Adresse in einer Zeile, mit einem Aufruf für alle Ids einer Antwort
    /// (Vertrag K-2), auch für gelöschte Adressen. Unbekannte Ids fehlen im Ergebnis.
    /// </summary>
    /// <param name="addressIds">Die Adressen.</param>
    /// <param name="cancellationToken">Abbruchsignal.</param>
    Task<IReadOnlyDictionary<Guid, string>> GetNamesAsync(IReadOnlyCollection<Guid> addressIds, CancellationToken cancellationToken);
}

/// <summary>Ersatz-Umsetzung (Vertrag M-5): kennt keine Namen; die Auswahlzeilen tragen dann einen leeren Namen.</summary>
public sealed class UnavailableOfferAddresseeNames : IOfferAddresseeNames
{
    /// <inheritdoc />
    public bool IsAvailable => false;

    /// <inheritdoc />
    public Task<IReadOnlyDictionary<Guid, string>> GetNamesAsync(IReadOnlyCollection<Guid> addressIds, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyDictionary<Guid, string>>(new Dictionary<Guid, string>());
}
