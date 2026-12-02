namespace Helios.Modules.Warehouse.Application.Rental.Transfers;

/// <summary>
/// Lesesicht der Maske «Transfer Mietartikel» (Paket MT). Gezählt werden nur übertragbare offene
/// Mietpositionen mit Dossier: nicht geschlossen, mit Auftragsposition, Art 3 ohne Lagermiete, Saldo &gt; 0
/// (R-63; Teilindex <c>ix_rent_account_lines_history</c>), im Konto der Art «Miete».
/// </summary>
public interface IRentTransferReadStore
{
    /// <summary>Kunden mit offenen Mietpositionen (R-60), höchstens <see cref="RentTransferRules.CustomerLimit"/>.</summary>
    Task<IReadOnlyList<RentTransferCustomerCount>> ListCustomersAsync(CancellationToken cancellationToken);

    /// <summary>Dossiers der offenen Mietpositionen im Mietkonto des Kunden (R-61), höchstens <see cref="RentTransferRules.SourceLimit"/>.</summary>
    Task<IReadOnlyList<RentTransferDossierCount>> ListSourceDossiersAsync(Guid customerId, CancellationToken cancellationToken);

    /// <summary>Nicht abgeschlossene, nicht gelöschte Transfers mit dieser Quelle (Index (tenant, source_dossier_id)).</summary>
    Task<IReadOnlyList<Guid>> ListUnfinishedTransferIdsAsync(Guid sourceDossierId, CancellationToken cancellationToken);
}

/// <summary>Ein Kunde mit der Zahl seiner offenen Mietpositionen.</summary>
public sealed record RentTransferCustomerCount(Guid CustomerId, int OpenLineCount);

/// <summary>Ein Dossier mit der Zahl der offenen Mietpositionen des Kunden darin.</summary>
public sealed record RentTransferDossierCount(Guid DossierId, int OpenLineCount);

/// <summary>
/// Speichert nur den Datenkontext des Lagers. Der Transfer braucht das, wenn ein fremder Schritt (Auftrag,
/// Dossier) scheitert: Die Unterbrechung muss gespeichert sein, der Befehl meldet aber einen Fehler, damit die
/// Klammer nicht auch liegengebliebene Änderungen des gescheiterten fremden Befehls speichert (V S-1).
/// </summary>
public interface IRentTransferProtocol
{
    Task SaveAsync(CancellationToken cancellationToken);
}
