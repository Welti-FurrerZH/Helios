using Helios.Modules.Invoice.Application.Common.Ports;
using Helios.Modules.Invoice.Domain.Invoices;

namespace Helios.Modules.Invoice.Application.Ledger;

/// <summary>
/// Was die Kopf- und Positionszeilen der Buchhaltung über Kunde, Adresse und Bereich hinaus brauchen
/// und das Original beim Speichern aus Rechnung, Aufträgen und Benutzern liest
/// (<c>usp_INVO_SaveInvoice.sql:1150-1154</c> Referenzauftrag, <c>:1231-1259</c> «Projekt Belastung»,
/// <c>:1284</c>/<c>:1286</c> CreatedBy/ModifiedBy aus <c>intCreatedBy</c>/<c>intUpdatedBy</c>).
/// </summary>
/// <remarks>
/// Gebildet aus gespeicherten Daten, die sich nach dem Abschliessen nicht mehr ändern: Ersteller aus dem
/// Journal «Rechnung angelegt», abschliessender Benutzer aus der Rechnung, Referenzauftrag aus der
/// ersten Zeile mit Auftrag. Das Abschliessen kann die Werte mit <see cref="ApplyTo"/> in die
/// Momentaufnahme schreiben; der Übergabesatz ergänzt damit, was eine Momentaufnahme nicht führt.
/// </remarks>
/// <param name="CreatorLedgerNumber">Abacus-Nummer des Erstellers des Entwurfs.</param>
/// <param name="FinalizerLedgerNumber">Abacus-Nummer des abschliessenden Benutzers.</param>
/// <param name="ReferenceOrderDossierNumber">Dossier-Nummer des Referenzauftrags des ersten Auftrags der Rechnung.</param>
/// <param name="CustomerDepartmentNumber">Bereichsnummer des Kunden (der Port des Kunden führt sie noch nicht).</param>
public sealed record InvoiceLedgerParties(
    int? CreatorLedgerNumber,
    int? FinalizerLedgerNumber,
    long? ReferenceOrderDossierNumber,
    int? CustomerDepartmentNumber)
{
    /// <summary>Nichts bekannt.</summary>
    public static InvoiceLedgerParties None { get; } = new(null, null, null, null);

    /// <summary>Trägt die bekannten Werte in die Momentaufnahme des Debitors ein (beim Abschliessen).</summary>
    public InvoiceDebtorSnapshot ApplyTo(InvoiceDebtorSnapshot debtor)
    {
        ArgumentNullException.ThrowIfNull(debtor);
        return debtor with
        {
            CreatorLedgerNumber = CreatorLedgerNumber ?? debtor.CreatorLedgerNumber,
            FinalizerLedgerNumber = FinalizerLedgerNumber ?? debtor.FinalizerLedgerNumber,
            ReferenceOrderDossierNumber = ReferenceOrderDossierNumber ?? debtor.ReferenceOrderDossierNumber,
            CustomerDepartmentNumber = CustomerDepartmentNumber ?? debtor.CustomerDepartmentNumber,
        };
    }

    /// <summary>
    /// Bildet die Werte über die Ports. Ein fehlender oder nicht verfügbarer Port lässt seine Werte leer;
    /// gelesen wird nur, was die Rechnung braucht (höchstens zwei Benutzer, zwei Aufträge, ein Dossier).
    /// </summary>
    /// <param name="invoice">Die Rechnung mit ihren Zeilen.</param>
    /// <param name="journal">Das Journal der Rechnung (gespeichert und in diesem Arbeitsgang angefügt).</param>
    /// <param name="finalizerUserId">Der abschliessende Benutzer; ohne Angabe der der Rechnung.</param>
    /// <param name="orders">Auftrag (Kopf und Referenzauftrag).</param>
    /// <param name="dossiers">Dossier des Referenzauftrags.</param>
    /// <param name="organisation">Abacus-Nummer der Benutzer.</param>
    /// <param name="cancellationToken">Abbruch.</param>
    public static async Task<InvoiceLedgerParties> ResolveAsync(
        InvoiceDocument invoice,
        IEnumerable<InvoiceJournalEntry> journal,
        Guid? finalizerUserId,
        IInvoiceOrderGateway? orders,
        IInvoiceDossierDirectory? dossiers,
        IInvoiceOrganisation? organisation,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(invoice);
        ArgumentNullException.ThrowIfNull(journal);

        var creatorId = CreatorOf(journal);
        var finalizerId = NonEmpty(finalizerUserId) ?? NonEmpty(invoice.FinalizedByUserId);
        int? creatorNumber = null;
        int? finalizerNumber = null;
        if (organisation is { IsAvailable: true })
        {
            var userIds = new[] { creatorId, finalizerId }.OfType<Guid>().Distinct().ToList();
            if (userIds.Count > 0)
            {
                var contacts = await organisation.GetUserContactsAsync(userIds, cancellationToken).ConfigureAwait(false);
                creatorNumber = contacts.FirstOrDefault(contact => contact.Id == creatorId)?.AccountingNumber;
                finalizerNumber = contacts.FirstOrDefault(contact => contact.Id == finalizerId)?.AccountingNumber;
            }
        }

        var referenceDossierNumber = await ReferenceOrderDossierNumberAsync(invoice, orders, dossiers, cancellationToken).ConfigureAwait(false);
        return new InvoiceLedgerParties(creatorNumber, finalizerNumber, referenceDossierNumber, null);
    }

    /// <summary>Der Benutzer des ältesten Journaleintrags «angelegt»; ohne Eintrag (z. B. übernommener Entwurf) keiner.</summary>
    internal static Guid? CreatorOf(IEnumerable<InvoiceJournalEntry> journal) =>
        journal
            .Where(entry => entry.Kind == InvoiceJournalKind.Created && NonEmpty(entry.UserId) is not null)
            .OrderBy(entry => entry.At)
            .Select(entry => entry.UserId)
            .FirstOrDefault();

    /// <summary>
    /// Das Original nimmt den Auftrag der ersten Zeile, auch wenn sie keinen trägt (dann 0). Berichtigt:
    /// die erste Zeile mit Auftrag in der Reihenfolge der Rechnung; deren Referenzauftrag; dessen Dossier.
    /// </summary>
    private static async Task<long?> ReferenceOrderDossierNumberAsync(
        InvoiceDocument invoice,
        IInvoiceOrderGateway? orders,
        IInvoiceDossierDirectory? dossiers,
        CancellationToken cancellationToken)
    {
        if (orders is not { IsAvailable: true } || dossiers is not { IsAvailable: true })
        {
            return null;
        }

        var firstOrderId = invoice.Lines.Select(line => NonEmpty(line.OrderId)).FirstOrDefault(id => id is not null);
        if (firstOrderId is not { } orderId)
        {
            return null;
        }

        var order = (await orders.GetOrderHeadersAsync([orderId], cancellationToken).ConfigureAwait(false))
            .FirstOrDefault(header => header.OrderId == orderId);
        if (NonEmpty(order?.SourceOrderId) is not { } referenceId)
        {
            return null;
        }

        var reference = (await orders.GetOrderHeadersAsync([referenceId], cancellationToken).ConfigureAwait(false))
            .FirstOrDefault(header => header.OrderId == referenceId);
        if (NonEmpty(reference?.DossierId) is not { } dossierId)
        {
            return null;
        }

        var dossier = (await dossiers.GetManyAsync([dossierId], cancellationToken).ConfigureAwait(false))
            .FirstOrDefault(entry => entry.Id == dossierId);
        return dossier?.Number is { } number && number != 0 ? number : null;
    }

    private static Guid? NonEmpty(Guid? id) => id is { } value && value != Guid.Empty ? value : null;
}
