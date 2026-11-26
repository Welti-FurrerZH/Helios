using Helios.Api.Integration.Invoice.Dossiers;
using Helios.Modules.Order.Application.Orders;
using Helios.Modules.Project.Application.Common.Ports;
using MediatR;
using Error = Helios.Shared.Application.Errors.Error;

namespace Helios.Api.Integration.Project.Business;

/// <summary>
/// Adapter des Ports <see cref="IDossierClosingFacts"/> (P-5, Dossier → Auftrag; Geschäftskern-Vertrag
/// 2.5, Paket V3-D): fragt das Modul Aufträge nur über <see cref="GetDossierOrderFacts"/> und füllt
/// daraus <see cref="DossierClosingFacts.LatestOrderTaskDate"/>, <see cref="DossierClosingFacts.OrderCount"/>
/// und <see cref="DossierClosingFacts.OrdersKnown"/>. Eine Fachregel enthält er nicht.
/// </summary>
/// <remarks>
/// <para>
/// Ist die Rechnung angeschlossen (Welle 7; Entwurf Rechnung 6.5, R-79), fragt der Adapter über
/// <see cref="IDossierInvoiceLink"/> zusätzlich das späteste Rechnungsdatum des Dossiers und füllt
/// <see cref="DossierClosingFacts.LatestInvoiceDate"/> und <see cref="DossierClosingFacts.InvoicesKnown"/>.
/// Ohne Rechnung bleibt <see cref="DossierClosingFacts.InvoicesKnown"/> <c>false</c>. Das Mietkonto ist
/// nicht gebaut: <see cref="DossierClosingFacts.RentAccountKnown"/> bleibt <c>false</c> (Vertrag P-5),
/// die Abschlussprüfung also unvollständig.
/// </para>
/// <para>
/// Der Port scheitert nicht: Ein Teil, dessen Modul nicht antworten kann, bleibt «unbekannt». Scheitert
/// die Abfrage des Auftrags, meldet der Adapter deshalb <see cref="DossierClosingFacts.Unknown"/> und
/// schreibt eine Warnung ins Protokoll (nur die Fehlercodes, keine Inhalte). Das Dossier zählt dann
/// seine eigenen Verknüpfungen. Scheitert nur die Abfrage der Rechnung, bleiben allein die Rechnungen
/// «unbekannt».
/// </para>
/// </remarks>
internal sealed class DossierClosingFactsAdapter(
    ISender sender,
    ILogger<DossierClosingFactsAdapter> logger,
    IDossierInvoiceLink? invoices = null) : IDossierClosingFacts
{
    /// <inheritdoc />
    public bool IsAvailable => true;

    /// <inheritdoc />
    public async Task<DossierClosingFacts> GetAsync(Guid dossierId, CancellationToken cancellationToken)
    {
        var result = await sender.Send(new GetDossierOrderFacts(dossierId), cancellationToken);
        if (result.IsFailed)
        {
            var codes = string.Join(", ", result.Errors.Select(error => (error as Error)?.Code ?? error.GetType().Name));
            logger.LogWarning(
                "Die Abfrage {Query} ist gescheitert ({Codes}); die Aufträge gelten für den Abschluss als unbekannt.",
                nameof(GetDossierOrderFacts),
                codes);
            return DossierClosingFacts.Unknown;
        }

        DateOnly? latestInvoiceDate = null;
        var invoicesKnown = false;
        if (invoices is not null)
        {
            var invoiceFacts = await invoices.GetFactsAsync(dossierId, cancellationToken);
            if (invoiceFacts.IsSuccess)
            {
                latestInvoiceDate = invoiceFacts.Value.LatestInvoiceDate;
                invoicesKnown = true;
            }
            else
            {
                var codes = string.Join(", ", invoiceFacts.Errors.Select(error => (error as Error)?.Code ?? error.GetType().Name));
                logger.LogWarning(
                    "Die Abfrage der Rechnungen des Dossiers ist gescheitert ({Codes}); die Rechnungen gelten für den Abschluss als unbekannt.",
                    codes);
            }
        }

        var facts = result.Value;
        return new DossierClosingFacts(
            LatestOrderTaskDate: facts.LatestTaskDate,
            LatestInvoiceDate: latestInvoiceDate,
            HasOpenRentItems: false,
            OrderCount: facts.OrderCount,
            OrdersKnown: true,
            InvoicesKnown: invoicesKnown,
            RentAccountKnown: false);
    }
}
