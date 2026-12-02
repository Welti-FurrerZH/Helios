using System.Security.Cryptography;
using System.Text;

namespace Helios.Modules.Warehouse.Domain.Rental.Rules;

/// <summary>
/// Deterministische Ids des Mietkontos (R-04, R-19): Namens-UUID Version 5 nach RFC 9562 (SHA-1) mit festem
/// Namensraum. Dieselbe Eingabe ergibt immer dieselbe Id; so legt ein wiederholter Befehl nichts doppelt an.
/// </summary>
public static class RentDeterministicIds
{
    /// <summary>Fester Namensraum des Mietkontos (nie ändern: sonst entstehen bei Wiederholungen neue Ids).</summary>
    public static readonly Guid Namespace = new("8f2c5e1a-3b7d-4c9e-a6f0-5d4b2e9c7a13");

    /// <summary>
    /// Id der Verkaufsposition aus Position und Anzahl der bisherigen Verkäufe (R-19): ein wiederholter Verkauf
    /// ergibt dieselbe Id, nach «Konto öffnen» ergibt ein neuer Verkauf eine neue.
    /// </summary>
    public static Guid SalePosition(RentAccountLineId lineId, int saleCount)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(saleCount);
        return Create(Namespace, $"rent-sale-position:{lineId.Value:D}:{saleCount}");
    }

    /// <summary>Id der Journalzeile einer Lagerbewegung je Position (R-04).</summary>
    public static RentJournalEntryId MovementEntry(Guid movementId, RentAccountLineId lineId) =>
        new(Create(Namespace, $"rent-movement-entry:{movementId:D}:{lineId.Value:D}"));

    /// <summary>Namens-UUID Version 5 (RFC 9562, Abschnitt 5.5).</summary>
    /// <param name="namespaceId">Namensraum.</param>
    /// <param name="name">Name (UTF-8).</param>
    public static Guid Create(Guid namespaceId, string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        var nameBytes = Encoding.UTF8.GetBytes(name);
        var data = new byte[16 + nameBytes.Length];
        if (!namespaceId.TryWriteBytes(data.AsSpan(0, 16), bigEndian: true, out _))
        {
            throw new InvalidOperationException("Der Namensraum liess sich nicht schreiben.");
        }

        nameBytes.CopyTo(data, 16);
        Span<byte> hash = stackalloc byte[20];
        SHA1.HashData(data, hash);
        hash[6] = (byte)((hash[6] & 0x0F) | 0x50);
        hash[8] = (byte)((hash[8] & 0x3F) | 0x80);
        return new Guid(hash[..16], bigEndian: true);
    }
}
