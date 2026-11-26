using System.Globalization;
using FluentResults;
using FluentValidation;
using Helios.Modules.Quotation.Application.Common.Ports;
using Helios.Modules.Quotation.Application.Offers;
using Helios.Modules.Quotation.Domain.OfferHandover;
using Helios.Modules.Quotation.Domain.Offers;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Quotation.Application.OfferHandover;

// Folgebefehle ohne Route (Geschäftskern-Vertrag 2.2, M-9): Sie sind die Folge eines bereits
// geprüften Befehls im Auftrag bzw. im Dossier, nur über ISender erreichbar und verlangen deshalb
// nur eine Anmeldung. Jeder ist wiederholbar (S-3): derselbe Aufruf ein zweites Mal ändert nichts
// und meldet Erfolg. Der Aufrufer schickt sie als letzten Schritt (Nachmeldung, S-2).

// ---------------------------------------------------------------------------
// «Auftrag erfasst»
// ---------------------------------------------------------------------------

/// <summary>
/// Aus der Offerte ist ein Auftrag entstanden: Status 15 «Auftrag erfasst», <c>OrderedAt</c> (nur
/// beim ersten Auftrag), Verknüpfung <see cref="OfferOrderLink"/> und Journal <c>Ordered</c>.
/// Weitere Aufträge zur selben Offerte werden als weitere Verknüpfungen geführt (Vertrag 2.9).
/// </summary>
/// <remarks>
/// <para>
/// Einzige Stelle, die den Status als Folge setzt (Vertrag 2.9, Entscheid 5; Original
/// <c>usp_ORDE_CopyQuotationToOrder.sql:476-479</c>). Ersetzt den Tagesjob
/// <c>usp_SYST_JOB_UpdQuationStatusAfterTransfer</c>; den Abgleich übernimmt der Auftrag
/// (<c>ReconcileQuotationLinks</c>, S-5).
/// </para>
/// <para>
/// Besteht die Verknüpfung schon, geschieht nichts, auch kein Statuswechsel: Hat der Benutzer den
/// Status danach von Hand geändert, setzt ihn der tägliche Abgleich nicht zurück.
/// </para>
/// <para>Eine gelöschte oder unbekannte Offerte ergibt <c>NotFoundError</c>.</para>
/// </remarks>
public sealed record MarkOfferOrdered(Guid OfferId, Guid OrderId) : ICommand;

public sealed class MarkOfferOrderedValidator : AbstractValidator<MarkOfferOrdered>
{
    public MarkOfferOrderedValidator()
    {
        RuleFor(command => command.OfferId).NotEmpty();
        RuleFor(command => command.OrderId).NotEmpty();
    }
}

public sealed class MarkOfferOrderedHandler(
    IOfferRepository offers,
    IOfferOrderLinkRepository links,
    IOfferJournal journal,
    ICurrentUser currentUser,
    IDateTimeProvider clock)
    : ICommandHandler<MarkOfferOrdered>
{
    public async Task<Result> Handle(MarkOfferOrdered command, CancellationToken cancellationToken)
    {
        var signedIn = OfferHandoverSupport.EnsureSignedIn(currentUser);
        if (signedIn.IsFailed)
        {
            return signedIn;
        }

        var offer = await offers.GetWithStagesAsync(OfferId.From(command.OfferId), cancellationToken);
        if (offer is null)
        {
            return Result.Fail(OfferSupport.OfferNotFound(command.OfferId));
        }

        if (await links.FindAsync(offer.Id, command.OrderId, cancellationToken) is not null)
        {
            return Result.Ok();
        }

        var now = clock.UtcNow;
        var previousStatus = offer.StatusNumber;
        offer.MarkOrdered(now);
        offers.Update(offer);
        await links.AddAsync(OfferOrderLink.Create(offer.Id, command.OrderId, now), cancellationToken);
        await journal.RecordAsync(offer.Id, OfferEventKind.Ordered, OrderedDetails(previousStatus, command.OrderId), cancellationToken);
        return Result.Ok();
    }

    /// <summary>Text des Journals: Statuswechsel und Id des Auftrags, ohne Inhalte der Offerte.</summary>
    internal static string OrderedDetails(int previousStatus, Guid orderId) =>
        previousStatus == OfferStatus.Ordered
            ? string.Create(CultureInfo.InvariantCulture, $"Weiterer Auftrag erfasst (Auftrag {orderId})")
            : string.Create(CultureInfo.InvariantCulture, $"Auftrag erfasst: Status {previousStatus} → {OfferStatus.Ordered} (Auftrag {orderId})");
}

// ---------------------------------------------------------------------------
// Auftrag gelöscht
// ---------------------------------------------------------------------------

/// <summary>
/// Gegenstück zu <see cref="MarkOfferOrdered"/>, wenn ein Auftrag gelöscht wird (Vertrag 2.2,
/// W-23): hebt die Verknüpfung auf. War es die letzte, wird <c>OrderedAt</c> geleert und der
/// Schreibschutz der Offerte endet; der Status bleibt 15, bis der Benutzer ihn ändert (Original:
/// <c>usp_ORDE_DeleteOrder.sql:7</c> schreibt nicht in die Offerte).
/// </summary>
/// <remarks>
/// Ohne Verknüpfung (schon aufgehoben, nie gemeldet) geschieht nichts. Auch eine inzwischen
/// gelöschte oder unbekannte Offerte meldet Erfolg: Es gibt nichts aufzuheben, und der tägliche
/// Abgleich des Auftrags soll nicht jeden Tag daran scheitern.
/// </remarks>
public sealed record ReleaseOfferOrder(Guid OfferId, Guid OrderId) : ICommand;

public sealed class ReleaseOfferOrderValidator : AbstractValidator<ReleaseOfferOrder>
{
    public ReleaseOfferOrderValidator()
    {
        RuleFor(command => command.OfferId).NotEmpty();
        RuleFor(command => command.OrderId).NotEmpty();
    }
}

public sealed class ReleaseOfferOrderHandler(
    IOfferRepository offers,
    IOfferOrderLinkRepository links,
    ICurrentUser currentUser)
    : ICommandHandler<ReleaseOfferOrder>
{
    public async Task<Result> Handle(ReleaseOfferOrder command, CancellationToken cancellationToken)
    {
        var signedIn = OfferHandoverSupport.EnsureSignedIn(currentUser);
        if (signedIn.IsFailed)
        {
            return signedIn;
        }

        var offerId = OfferId.From(command.OfferId);
        var link = await links.FindAsync(offerId, command.OrderId, cancellationToken);
        if (link is null)
        {
            return Result.Ok();
        }

        links.Remove(link);

        // Gelöscht wird erst beim Speichern: Die Liste kann die eben aufgehobene Zeile noch enthalten.
        var remaining = await links.ListByOfferAsync(offerId, cancellationToken);
        if (remaining.Any(other => other.Id != link.Id && !other.IsDeleted))
        {
            return Result.Ok();
        }

        var offer = await offers.GetWithStagesAsync(offerId, cancellationToken);
        if (offer is { IsOrdered: true })
        {
            offer.ReleaseOrdered();
            offers.Update(offer);
        }

        return Result.Ok();
    }
}

// ---------------------------------------------------------------------------
// Kunde zuweisen (Dossier)
// ---------------------------------------------------------------------------

/// <summary>
/// Setzt den Kunden einer Offerte, die keinen trägt (Vertrag 2.2, Dossier-Entwurf R-05a; Port P-7
/// des Dossiers). Gilt auch bei Schreibschutz. Trägt die Offerte schon einen Kunden, ist sie
/// gelöscht oder unbekannt, geschieht nichts, und der Befehl meldet Erfolg.
/// </summary>
public sealed record AssignOfferCustomer(Guid OfferId, Guid CustomerId) : ICommand;

public sealed class AssignOfferCustomerValidator : AbstractValidator<AssignOfferCustomer>
{
    public AssignOfferCustomerValidator()
    {
        RuleFor(command => command.OfferId).NotEmpty();
        RuleFor(command => command.CustomerId).NotEmpty();
    }
}

public sealed class AssignOfferCustomerHandler(IOfferRepository offers, ICurrentUser currentUser) : ICommandHandler<AssignOfferCustomer>
{
    public async Task<Result> Handle(AssignOfferCustomer command, CancellationToken cancellationToken)
    {
        var signedIn = OfferHandoverSupport.EnsureSignedIn(currentUser);
        if (signedIn.IsFailed)
        {
            return signedIn;
        }

        var offer = await offers.GetWithStagesAsync(OfferId.From(command.OfferId), cancellationToken);
        if (offer is not null && offer.AssignCustomer(command.CustomerId))
        {
            offers.Update(offer);
        }

        return Result.Ok();
    }
}

// ---------------------------------------------------------------------------
// Löschsperre (Vertrag 2.2: Auftrag besteht, Dossier führt die Offerte)
// ---------------------------------------------------------------------------

/// <summary>
/// Löschsperre des Pakets 7 für <c>DeleteOffer</c> (<see cref="IOfferDeletionGuard"/>): Eine
/// Offerte lässt sich nicht löschen, solange ein Auftrag mit ihr verknüpft ist oder ein nicht
/// gelöschtes Dossier sie führt (Port P-8; Vertrag 2.2, Annahme N-3). Ohne angeschlossenes
/// Dossier ruht die zweite Sperre. Das Original prüft nichts davon.
/// </summary>
public sealed class OfferHandoverDeletionGuard(IOfferOrderLinkRepository links, IOfferDossierDirectory dossiers) : IOfferDeletionGuard
{
    /// <summary>Regelname: ein Auftrag ist mit der Offerte verknüpft (wie in <c>DeleteOffer</c>).</summary>
    public const string OrderedRule = "quotation.offer.ordered";

    /// <summary>Regelname: ein Dossier führt die Offerte.</summary>
    public const string InDossierRule = "quotation.offer.in_dossier";

    /// <inheritdoc />
    public async Task<Result> CanDeleteAsync(OfferId id, CancellationToken ct)
    {
        if (await links.AnyAsync(id, ct).ConfigureAwait(false))
        {
            return Result.Fail(OfferSupport.Rule(OrderedRule, "Aus dieser Offerte ist ein Auftrag entstanden; sie lässt sich nicht löschen."));
        }

        if (!dossiers.IsAvailable)
        {
            return Result.Ok();
        }

        var found = await dossiers.FindDossiersAsync(id.Value, ct).ConfigureAwait(false);
        return found.Count == 0
            ? Result.Ok()
            : Result.Fail(OfferSupport.Rule(InDossierRule, InDossierMessage(found)));
    }

    /// <summary>Meldung mit den Nummern der Dossiers, z. B. «Die Offerte steht im Dossier 260012; …».</summary>
    internal static string InDossierMessage(IReadOnlyList<OfferDossierRef> dossiers)
    {
        var numbers = dossiers
            .Select(dossier => dossier.Number?.ToString(CultureInfo.InvariantCulture) ?? "ohne Nummer")
            .ToList();
        var list = string.Join(", ", numbers);
        return numbers.Count == 1
            ? $"Die Offerte steht im Dossier {list}; sie lässt sich nicht löschen."
            : $"Die Offerte steht in den Dossiers {list}; sie lässt sich nicht löschen.";
    }
}
