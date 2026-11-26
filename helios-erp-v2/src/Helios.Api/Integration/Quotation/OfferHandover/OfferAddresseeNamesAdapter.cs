using Helios.Modules.Address.Application.Addresses;
using Helios.Modules.Quotation.Application.Common.Ports;
using MediatR;

namespace Helios.Api.Integration.Quotation.OfferHandover;

/// <summary>
/// Adapter des Ports <see cref="IOfferAddresseeNames"/> (Offerte → Adressen; Geschäftskern-Vertrag
/// 2.1, K-2; Paket V3-O): holt die Namen der Empfänger für die Auswahlzeilen der Offerte
/// (<c>SearchOfferOptions</c>, «Offerte wählen» im Dossier) gebündelt über
/// <see cref="ListAddressOptionsByIds"/> und übernimmt <see cref="AddressOptionDto.DisplayName"/>
/// (Name und Vorname in einer Zeile). Eine Fachregel enthält er nicht.
/// </summary>
/// <remarks>
/// Ein Aufruf je 200 Ids (Vertrag K-6); doppelte und leere Ids fragt er nicht ab. Die Abfrage
/// liefert auch inaktive und gelöschte Adressen; unbekannte Ids fehlen im Ergebnis (K-4). Jeder
/// Fehler der Abfrage ist unerwartet (der Aufrufer ist angemeldet) und bricht mit einer Ausnahme ab.
/// </remarks>
internal sealed class OfferAddresseeNamesAdapter(ISender sender) : IOfferAddresseeNames
{
    /// <inheritdoc />
    public bool IsAvailable => true;

    /// <inheritdoc />
    public async Task<IReadOnlyDictionary<Guid, string>> GetNamesAsync(IReadOnlyCollection<Guid> addressIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(addressIds);
        var wanted = addressIds.Where(id => id != Guid.Empty).Distinct().ToList();
        var names = new Dictionary<Guid, string>(wanted.Count);
        if (wanted.Count == 0)
        {
            return names;
        }

        foreach (var chunk in wanted.Chunk(ListAddressOptionsByIds.MaxIds))
        {
            var result = await sender.Send(new ListAddressOptionsByIds(chunk), cancellationToken);
            if (result.IsFailed)
            {
                throw OfferHandoverIntegrationFailure.Of(nameof(ListAddressOptionsByIds), result);
            }

            foreach (var address in result.Value)
            {
                names.TryAdd(address.Id, address.DisplayName);
            }
        }

        return names;
    }
}
