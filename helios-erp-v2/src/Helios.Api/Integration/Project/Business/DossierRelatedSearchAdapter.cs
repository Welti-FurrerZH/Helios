using Helios.Api.Integration.Invoice.Dossiers;
using Helios.Api.Integration.Project.Core;
using Helios.Modules.Order.Application.Orders;
using Helios.Modules.Project.Application.Common.Ports;
using Helios.Shared.Domain.Exceptions;
using MediatR;

namespace Helios.Api.Integration.Project.Business;

/// <summary>
/// Adapter des Ports <see cref="IDossierRelatedSearch"/> (P-4, Dossier → Auftrag; Geschäftskern-Vertrag
/// 2.5, Paket V3-D): fragt das Modul Aufträge nur über <see cref="FindDossierIdsByOrderCriteria"/> und
/// übersetzt die Kriterien. Eine Fachregel enthält er nicht.
/// </summary>
/// <remarks>
/// <para>
/// Die Kriterien der Rechnung (Re.-Nr. von/bis) beantwortet die Rechnung (Welle 7; Entwurf Rechnung
/// 6.5): Ist sie angeschlossen (<see cref="IDossierInvoiceLink"/>), holt der Adapter die Dossiers mit
/// einer Rechnung im Nummernbereich und schneidet sie mit dem Ergebnis des Auftrags (Vertrag P-4).
/// Nennt die Suche nur Kriterien der Rechnung, wird der Auftrag nicht gefragt. Ohne Rechnung lehnt
/// der Adapter die Kriterien wie bisher als Eingabefehler ab, statt sie still wegzulassen: Sonst
/// fände die Suche Dossiers, die das Kriterium gar nicht erfüllen. Weil der Port kein Ergebnis mit
/// Fehlern kennt, geschieht das mit einer <see cref="InvalidValueObjectException"/> (HTTP 422). Die
/// Maske zeigt die Felder ohnehin erst mit <c>capabilities.invoices</c>.
/// </para>
/// <para>
/// Wie der Auftrag liefert der Adapter höchstens «Limit + 1» Ids, damit das Dossier «zu viele
/// Treffer» erkennt: Nennt die Suche nur Kriterien der Rechnung, fragt er die Rechnung mit
/// «Limit + 1». Für den Schnitt fragt er beide Seiten mit ihrer Höchstzahl
/// (<see cref="FindDossierIdsByOrderCriteria.MaxLimit"/>, <see cref="IDossierInvoiceLink.MaxLimit"/>),
/// damit kein Treffer an einer gekürzten Liste der anderen Seite verloren geht.
/// </para>
/// <para>
/// Jeder Fehler der Abfrage ist unerwartet (die Suche des Dossiers verlangt schon eine Anmeldung)
/// und bricht mit einer Ausnahme ab, statt still als «nichts gefunden» zu gelten.
/// </para>
/// </remarks>
internal sealed class DossierRelatedSearchAdapter(ISender sender, IDossierInvoiceLink? invoices = null) : IDossierRelatedSearch
{
    /// <summary>Name des Kriteriums in der Meldung der Ablehnung (Beschriftung der Suche).</summary>
    internal const string InvoiceCriteriaName = "Re.-Nr.";

    /// <inheritdoc />
    public bool IsAvailable => true;

    /// <inheritdoc />
    public async Task<IReadOnlyList<Guid>> FindDossierIdsAsync(DossierRelatedCriteria criteria, int limit, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(criteria);

        var hasInvoiceCriteria = criteria.InvoiceNumberFrom is not null || criteria.InvoiceNumberTo is not null;
        if (hasInvoiceCriteria && invoices is null)
        {
            throw new InvalidValueObjectException(
                InvoiceCriteriaName,
                "Die Suche nach Rechnungsnummern steht erst zur Verfügung, wenn die Rechnung angeschlossen ist.");
        }

        IReadOnlyList<Guid>? invoiceDossiers = null;
        if (hasInvoiceCriteria)
        {
            // Nur Kriterien der Rechnung: Der Auftrag hat nichts einzuschränken.
            var onlyInvoice = (criteria with { InvoiceNumberFrom = null, InvoiceNumberTo = null }).IsEmpty;
            var invoiceLimit = onlyInvoice ? Math.Min(limit + 1, IDossierInvoiceLink.MaxLimit) : IDossierInvoiceLink.MaxLimit;
            var byInvoice = await invoices!.FindDossierIdsAsync(criteria.InvoiceNumberFrom, criteria.InvoiceNumberTo, invoiceLimit, cancellationToken);
            if (byInvoice.IsFailed)
            {
                throw IntegrationFailure.Of("FindDossierIdsByInvoiceNumber", byInvoice);
            }

            invoiceDossiers = byInvoice.Value;
            if (invoiceDossiers.Count == 0 || onlyInvoice)
            {
                return invoiceDossiers;
            }
        }

        var orderCriteria = new OrderDossierCriteria(
            criteria.OrderNumberFrom,
            criteria.OrderNumberTo,
            criteria.OrderTitle,
            criteria.TaskDateFrom,
            criteria.TaskDateTo,
            criteria.CustomerReference,
            criteria.VolumeM3,
            criteria.CarrierType,
            criteria.EtsCity,
            criteria.EtaCity,
            criteria.LoadingCity,
            criteria.UnloadingCity);

        var orderLimit = invoiceDossiers is null ? limit : FindDossierIdsByOrderCriteria.MaxLimit;
        var result = await sender.Send(new FindDossierIdsByOrderCriteria(orderCriteria, orderLimit), cancellationToken);
        if (result.IsFailed)
        {
            throw IntegrationFailure.Of(nameof(FindDossierIdsByOrderCriteria), result);
        }

        if (invoiceDossiers is null)
        {
            return result.Value;
        }

        // Schnitt in der Reihenfolge des Auftrags (nach Id); wie die Abfragen höchstens «Limit + 1».
        var withInvoice = invoiceDossiers.ToHashSet();
        return result.Value.Where(withInvoice.Contains).Take(limit + 1).ToList();
    }
}
