namespace Helios.Modules.Warehouse.Application.Wms.History;

// Bestandshistorie und Paletten des WMS (Entwurf «WMS-Kern» 3.11, 4.8, 6.6, 8.5; Paket WL).

/// <summary>
/// Leser der Bestandshistorie und der zwei Palettenzahlen für Teil 2 (Listen L03, L04, L05, <c>xslager-desk-check</c>;
/// Kern 6.6). Liest ohne Verfolgung; Rechte prüft der Aufrufer. Wo eine der Zahlen gezeigt wird, steht ihr voller Name
/// «Paletten (Seriennummern)» bzw. «Paletten (Lagerjournal)» (WR-83).
/// </summary>
public interface IWmsStockHistoryReader
{
    /// <summary>Die Läufe der Bestandshistorie des Lagerkunden im Zeitraum (beide Tage eingeschlossen), nach Tag.</summary>
    Task<IReadOnlyList<WmsStockHistoryTotal>> ListTotalsAsync(Guid clientId, DateOnly from, DateOnly to, CancellationToken cancellationToken);

    /// <summary>«Paletten (Seriennummern)» auf den heutigen Stand, gezählt wie der Nachtlauf (WR-80, WR-82; für L03).</summary>
    Task<WmsSerialPalletCount> CountSerialPalletsNowAsync(Guid clientId, CancellationToken cancellationToken);

    /// <summary>«Paletten (Lagerjournal)» am Ende des Tages <paramref name="date"/> (WR-81; für L05).</summary>
    Task<int> CountJournalPalletsAsync(Guid clientId, DateOnly date, CancellationToken cancellationToken);
}

/// <summary>Ein Lauf der Bestandshistorie (Kern 6.6).</summary>
/// <param name="ClientId">Lagerkunde.</param>
/// <param name="RunDate">Tag des Laufs.</param>
/// <param name="Pallets">«Paletten (Seriennummern)» (WR-80).</param>
/// <param name="TotalQuantity">Menge: gezählte Seriennummern + 1 je gezähltem Mengenartikel.</param>
/// <param name="LocationCount">«Anzahl Lagerorte» (WR-82); leer bei übernommenen Läufen ohne Detailzeilen.</param>
public sealed record WmsStockHistoryTotal(Guid ClientId, DateOnly RunDate, decimal Pallets, decimal TotalQuantity, int? LocationCount);

/// <summary>«Paletten (Seriennummern)» auf den heutigen Stand.</summary>
/// <param name="Pallets">«Paletten (Seriennummern)»: Gruppen Kundenartikel × Fach (WR-80).</param>
/// <param name="Quantity">Menge wie <see cref="WmsStockHistoryTotal.TotalQuantity"/>.</param>
/// <param name="LocationCount">«Anzahl Lagerorte» (WR-82).</param>
public sealed record WmsSerialPalletCount(int Pallets, decimal Quantity, int LocationCount);

/// <summary>Ein Lauf der Bestandshistorie in der Liste (Signatur 8.5).</summary>
/// <param name="RunDate">Tag des Laufs.</param>
/// <param name="SerialPallets">«Paletten (Seriennummern)».</param>
/// <param name="TotalQuantity">Menge.</param>
/// <param name="LocationCount">«Anzahl Lagerorte»; leer bei übernommenen Läufen ohne Detailzeilen.</param>
public sealed record WmsHistoryRunDto(DateOnly RunDate, decimal SerialPallets, decimal TotalQuantity, int? LocationCount);

/// <summary>Die zwei Palettenzahlen eines Lagerkunden (Signatur 8.5).</summary>
/// <param name="SerialPalletsNow">«Paletten (Seriennummern)» auf den heutigen Stand (WR-80).</param>
/// <param name="SerialQuantityNow">Menge dazu.</param>
/// <param name="JournalPallets">«Paletten (Lagerjournal)» zum verlangten Datum (WR-81); leer ohne Datum.</param>
public sealed record WmsPalletCountsDto(int SerialPalletsNow, decimal SerialQuantityNow, int? JournalPallets);
