using System.Globalization;
using FluentResults;
using Helios.Modules.Order.Application.Common.Ports;
using Helios.Modules.Quotation.Application.OfferHandover;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Exceptions;
using MediatR;

namespace Helios.Api.Integration.Order.Orders;

/// <summary>
/// Adapter des Ports <see cref="IQuotationHandoverSource"/> (P-1, Auftrag → Offerte;
/// Geschäftskern-Vertrag 1.5, 2.5; Paket V3-A): liest die Offerte mit <see cref="GetOfferSnapshot"/>
/// und ordnet sie nach 2.7 zu (<see cref="QuotationHandoverMapping"/>); meldet mit
/// <see cref="MarkOfferOrdered"/> und <see cref="ReleaseOfferOrder"/> zurück. Keine Fachregel: Die
/// Ergebnisse der Offerte gehen unverändert durch.
/// </summary>
/// <remarks>
/// <para>
/// Die beiden Meldungen sind Nachmeldungen (Vertrag 1.2, S-2): Der Auftrag schickt sie als letzten
/// Schritt, und ihr Scheitern darf seinen eigenen Befehl nicht umwerfen. Die Befehlsklammer der
/// Meldung speichert alle Kontexte (<c>UnitOfWorkBehavior</c>); ein Versionskonflikt dabei, etwa wenn
/// zwei Aufträge gleichzeitig aus derselben Offerte entstehen, kommt als
/// <see cref="ConcurrencyConflictException"/> aus <c>Send</c>. Der Adapter macht daraus ein
/// fehlgeschlagenes Ergebnis mit <see cref="ConflictError"/>: Der Auftrag protokolliert es wie jedes
/// andere Scheitern, und der Abgleich <c>ReconcileQuotationLinks</c> holt die Meldung nach (S-5).
/// Jede andere Ausnahme ist unerwartet und geht weiter.
/// </para>
/// <para>
/// Nach dem Konflikt verwirft der Kontext der Offerte seine gescheiterten Änderungen selbst
/// (<c>HeliosDbContext.SaveChangesAsync</c>); die Befehlsklammer des Aufrufers speichert danach ohne
/// erneuten Konflikt (Test S-2 in <c>Integration/Business/AddOrderToDossierFlowTests</c>).
/// </para>
/// <para>
/// Das Lesen ist eine Abfrage ohne Befehlsklammer; ein Fehler (unbekannte oder gelöschte Offerte,
/// fehlendes Leserecht <c>quotation.offers.view</c>) geht unverändert an <c>CreateOrder</c>, das ihn
/// dem Benutzer meldet, bevor etwas entstanden ist (S-1).
/// </para>
/// </remarks>
internal sealed class QuotationHandoverSourceAdapter(ISender sender) : IQuotationHandoverSource
{
    /// <inheritdoc />
    public bool IsAvailable => true;

    /// <inheritdoc />
    public async Task<Result<QuotationHandover>> GetAsync(Guid quotationId, CancellationToken cancellationToken)
    {
        var snapshot = await sender.Send(new GetOfferSnapshot(quotationId), cancellationToken);
        return snapshot.IsFailed
            ? Result.Fail<QuotationHandover>(snapshot.Errors)
            : Result.Ok(QuotationHandoverMapping.FromSnapshot(snapshot.Value));
    }

    /// <inheritdoc />
    public Task<Result> MarkOrderedAsync(Guid quotationId, Guid orderId, CancellationToken cancellationToken) =>
        ReportAsync(new MarkOfferOrdered(quotationId, orderId), nameof(MarkOfferOrdered), cancellationToken);

    /// <inheritdoc />
    public Task<Result> ReleaseOrderedAsync(Guid quotationId, Guid orderId, CancellationToken cancellationToken) =>
        ReportAsync(new ReleaseOfferOrder(quotationId, orderId), nameof(ReleaseOfferOrder), cancellationToken);

    /// <summary>Schickt eine Meldung; ein Versionskonflikt beim Speichern wird zum <see cref="ConflictError"/>.</summary>
    private async Task<Result> ReportAsync(IRequest<Result> command, string name, CancellationToken cancellationToken)
    {
        try
        {
            return await sender.Send(command, cancellationToken);
        }
        catch (ConcurrencyConflictException exception)
        {
            return Result.Fail(ConflictOf(name, exception));
        }
    }

    /// <summary>Der Fehler zu einem Versionskonflikt; er nennt Befehl und Entitätstyp, keine Inhalte.</summary>
    private static ConflictError ConflictOf(string command, ConcurrencyConflictException exception)
    {
        var error = new ConflictError(string.Create(
            CultureInfo.InvariantCulture,
            $"Die Meldung an die Offerte ({command}) ist an einer gleichzeitigen Änderung gescheitert ({exception.EntityType}); der Abgleich holt sie nach."));
        error.WithMetadata("command", command);
        error.WithMetadata("entityType", exception.EntityType);
        return error;
    }
}
