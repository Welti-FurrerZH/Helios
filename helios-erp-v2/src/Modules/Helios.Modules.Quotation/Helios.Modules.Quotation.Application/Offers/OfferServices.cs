using Helios.Modules.Quotation.Application.Common.Ports;
using Helios.Modules.Quotation.Domain.Offers;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Quotation.Application.Offers;

/// <summary>
/// Journal der Offerte: legt einen Eintrag mit Zeitpunkt und Benutzer an. Gespeichert wird mit dem
/// aufrufenden Befehl.
/// </summary>
public sealed class OfferJournal(IOfferEventRepository events, ICurrentUser currentUser, IDateTimeProvider clock) : IOfferJournal
{
    /// <inheritdoc />
    public Task RecordAsync(OfferId id, OfferEventKind kind, string details, CancellationToken ct) =>
        events.AddAsync(
            OfferEvent.Create(id, kind, clock.UtcNow, currentUser.Id?.Value, OfferSupport.ActorName(currentUser), details),
            ct);
}

/// <summary>
/// Kopiert eine Offerte (Entwurf 5.5 und 5.9): Kopf, Texte, Preisrechnung, Agenten, Etappen mit
/// Nummern und Adressen; Positionen und Verkehrsträger kopieren die Teilnehmer der Pakete 2 und 3.
/// </summary>
/// <remarks>
/// <para>
/// Von Hand (<see cref="OfferCopyMode.Manual"/>): neue Nummer aus dem Zähler des Bereichs, Version 1,
/// Status 1, Ablehnung leer, Datum heute; Sachbearbeiter, Preise und Kurs bleiben. Das Original
/// übernimmt Status, Ablehnung und Datum (Entwurf F-17).
/// </para>
/// <para>
/// Nachfassen (<see cref="OfferCopyMode.FollowUp"/>): Nummer des Originals + «-n», Datum und Version
/// bleiben (Preise und MwSt. am ursprünglichen Stichtag), Original und Kopie auf Status 2. Den
/// Zusatzrabatt rechnet Paket 5.
/// </para>
/// <para>Verweise auf Auftrag und Nachfassen der Quelle gehen nicht mit. Die Dokumentablage wird nicht kopiert.</para>
/// </remarks>
public sealed class OfferCopier(
    IOfferRepository offers,
    IOfferNumberAllocator numbers,
    IOfferDepartmentDirectory departments,
    IOfferJournal journal,
    IEnumerable<IOfferStructureParticipant> participants,
    IDateTimeProvider clock) : IOfferCopier
{
    /// <inheritdoc />
    public async Task<OfferId> CopyAsync(OfferId source, OfferCopyMode mode, CancellationToken ct)
    {
        var original = await offers.GetWithStagesAsync(source, ct).ConfigureAwait(false)
            ?? throw new InvalidOperationException($"Die Offerte {source} gibt es nicht.");

        var today = clock.Today;
        string number;
        var sequence = 0;
        if (mode == OfferCopyMode.FollowUp)
        {
            sequence = await offers.GetHighestFollowUpSequenceAsync(original.Id, ct).ConfigureAwait(false) + 1;
            number = OfferNumbers.FollowUp(original.Number, sequence);
        }
        else
        {
            var department = await departments.GetAsync(original.DepartmentId, ct).ConfigureAwait(false);
            if (department.IsFailed)
            {
                throw new BusinessRuleViolationException(
                    "quotation.offer.department_unavailable",
                    department.Errors.Count > 0 ? department.Errors[0].Message : "Der Bereich der Offerte ist nicht verfügbar.");
            }

            number = await numbers.NextAsync(department.Value.Abbreviation, today.Year, ct).ConfigureAwait(false);
        }

        var data = original.ToData() with
        {
            EditionNumber = mode == OfferCopyMode.FollowUp ? Math.Max(1, original.EditionNumber) : 1,
            OfferDate = mode == OfferCopyMode.FollowUp ? original.OfferDate : today,
        };
        var copy = Offer.Create(data, number, OfferId.New());
        copy.CopyPricingAndAgentsFrom(original);
        var stageMap = copy.CopyStagesFrom(original);

        if (mode == OfferCopyMode.FollowUp)
        {
            var now = clock.UtcNow;
            copy.MarkAsFollowUpCopy(original.Id, sequence);
            copy.MarkFollowedUp(now);
            original.MarkFollowedUp(now);
            offers.Update(original);
        }

        await offers.AddAsync(copy, ct).ConfigureAwait(false);
        await journal.RecordAsync(copy.Id, OfferEventKind.Copied, $"Kopie von {original.Number}", ct).ConfigureAwait(false);
        await journal.RecordAsync(original.Id, OfferEventKind.Copied, $"Kopiert nach {copy.Number}", ct).ConfigureAwait(false);

        var context = new OfferCopyContext(original.Id, copy.Id, stageMap, mode);
        foreach (var participant in participants)
        {
            await participant.OfferCopiedAsync(context, ct).ConfigureAwait(false);
        }

        return copy.Id;
    }
}
