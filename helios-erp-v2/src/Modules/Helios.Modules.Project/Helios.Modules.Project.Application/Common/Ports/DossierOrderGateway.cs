using FluentResults;
using Helios.Shared.Application.Business;

namespace Helios.Modules.Project.Application.Common.Ports;

// ---------------------------------------------------------------------------
// Port P-3: Dossier → Auftrag (Geschäftskern-Vertrag 2.5; Entwurf «Dossier» Paket 3)
// ---------------------------------------------------------------------------
//
// Adapter im Host (Welle 3, Paket V3-D): Integration/Project/Business/DossierOrderGatewayAdapter.cs
// mit ListOrdersOfDossier, CreateOrder, CopyOrder, DeleteOrder und MoveOrderToDossier (je gewähltem
// Auftrag einmal; bricht beim ersten Fehler ab). Bis dahin gilt die Ersatz-Umsetzung. Registrierung
// im Modul:
//   services.TryAddScoped<IDossierOrderGateway, UnavailableDossierOrderGateway>();

/// <summary>Kurzangaben eines Auftrags, wie das Dossier sie braucht (Vertrag 2.6; ohne Kundenname, K-1).</summary>
/// <param name="OrderId">Id des Auftrags.</param>
/// <param name="Number">Auftragsnummer.</param>
/// <param name="Title">Titel des Auftrags.</param>
/// <param name="Status">Status des Auftrags (Typgruppe 1092).</param>
/// <param name="CustomerId">Debitor des Auftrags; den Namen löst das Dossier gebündelt auf (K-2).</param>
/// <param name="ParentOrderId">Übergeordneter Auftrag eines Unterauftrags.</param>
/// <param name="QuotationId">Offerte, aus der der Auftrag entstand.</param>
/// <param name="Version">Versionsmarke des Auftrags; «Löschen» reicht sie zurück (Vertrag W-19).</param>
/// <param name="IsDeleted">Logisch gelöscht (K-4).</param>
public sealed record DossierOrderSummary(
    Guid OrderId,
    int Number,
    string Title,
    int Status,
    Guid? CustomerId,
    Guid? ParentOrderId,
    Guid? QuotationId,
    uint Version,
    bool IsDeleted);

/// <summary>
/// Aufträge eines Dossiers lesen, anlegen, kopieren, löschen und verschieben (Anbieter: Modul
/// Aufträge). Welches Dossier ein Auftrag hat, bestimmt allein der Auftrag (Vertrag 1.4).
/// </summary>
/// <remarks>
/// Die schreibenden Methoden laufen beim Anbieter als eigener Befehl und speichern dabei auch die
/// offenen Änderungen des Dossiers (Vertrag 1.2). Der Aufrufer ruft sie deshalb vor seinen eigenen
/// Änderungen auf (S-1).
/// </remarks>
public interface IDossierOrderGateway
{
    /// <summary><c>true</c>, wenn der Adapter des Hosts angeschlossen ist; die Ersatz-Umsetzung meldet <c>false</c>.</summary>
    bool IsAvailable { get; }

    /// <summary>Alle Aufträge mit dieser Dossier-Id, samt Unteraufträgen (Wahrheit beim Auftrag).</summary>
    Task<Result<IReadOnlyList<DossierOrderSummary>>> ListAsync(Guid dossierId, CancellationToken cancellationToken);

    /// <summary>
    /// Legt im Dossier einen Auftrag an: als Abschrift der Offerte, wenn <paramref name="quotationId"/>
    /// gesetzt ist, sonst leer mit den Vorgaben des Dossiers (R-20). Liefert die Id des Auftrags.
    /// </summary>
    Task<Result<Guid>> CreateAsync(Guid dossierId, Guid? quotationId, CancellationToken cancellationToken);

    /// <summary>
    /// Kopiert einen Auftrag (R-21). Das Dossier übergibt seinen Bereich und seine Sparte; wahlweise
    /// wird die Kopie ein Unterauftrag der Quelle. Liefert die Id der Kopie.
    /// </summary>
    Task<Result<Guid>> CopyAsync(Guid sourceOrderId, Guid departmentId, Guid? branchId, bool asSubOrder, CancellationToken cancellationToken);

    /// <summary>Löscht einen Auftrag; der Auftrag lehnt ab, wenn er nicht löschbar ist (R-22) oder sich geändert hat.</summary>
    Task<Result> DeleteAsync(Guid orderId, uint expectedVersion, CancellationToken cancellationToken);

    /// <summary>
    /// Verschiebt die Aufträge samt Unteraufträgen aller Ebenen ins Zieldossier (R-23; Vertrag 2.4).
    /// Liefert alle verschobenen Ids: die gewählten und die mitverschobenen Unteraufträge.
    /// </summary>
    Task<Result<IReadOnlyList<Guid>>> MoveAsync(IReadOnlyCollection<Guid> orderIds, Guid targetDossierId, CancellationToken cancellationToken);
}

/// <summary>
/// Ersatz-Umsetzung, solange das Modul Aufträge nicht angeschlossen ist (Vertrag 2.5, P-3): Die Liste
/// ist leer, alles andere scheitert mit <c>integration.dossier_order_gateway.unavailable</c>.
/// <c>GetDossierCapabilities.Orders</c> meldet dann <c>false</c>, und die Auftragsleiste ist ausgeblendet.
/// </summary>
public sealed class UnavailableDossierOrderGateway : IDossierOrderGateway
{
    /// <summary>Kurzname des Ports für <see cref="IntegrationErrors.Unavailable"/>.</summary>
    public const string PortName = "dossier_order_gateway";

    public bool IsAvailable => false;

    public Task<Result<IReadOnlyList<DossierOrderSummary>>> ListAsync(Guid dossierId, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Ok<IReadOnlyList<DossierOrderSummary>>([]));

    public Task<Result<Guid>> CreateAsync(Guid dossierId, Guid? quotationId, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Fail<Guid>(IntegrationErrors.Unavailable(PortName)));

    public Task<Result<Guid>> CopyAsync(Guid sourceOrderId, Guid departmentId, Guid? branchId, bool asSubOrder, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Fail<Guid>(IntegrationErrors.Unavailable(PortName)));

    public Task<Result> DeleteAsync(Guid orderId, uint expectedVersion, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Fail(IntegrationErrors.Unavailable(PortName)));

    public Task<Result<IReadOnlyList<Guid>>> MoveAsync(IReadOnlyCollection<Guid> orderIds, Guid targetDossierId, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Fail<IReadOnlyList<Guid>>(IntegrationErrors.Unavailable(PortName)));
}
