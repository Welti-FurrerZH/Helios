using FluentResults;
using Helios.Modules.Warehouse.Application.Rental.Common;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Warehouse.Application.Rental.Jobs;

/// <summary>Nachtlauf «Mietkonto automatisch schliessen» (Entwurf «Mietkonto» 4.9, R-46 bis R-49), 01:00.</summary>
/// <param name="RunDate">Tag des Laufs (Schweizer Zeit).</param>
public sealed record RunRentAutoClose(DateOnly RunDate) : ICommand<RentJobResultDto>;

/// <summary>Nachtlauf «Mietverlauf sichern» (Entwurf 4.10, R-50 bis R-54), 05:00.</summary>
/// <param name="RunDate">Tag des Laufs (Schweizer Zeit); ein Lauf je Mandant und Tag.</param>
public sealed record RecordRentHistory(DateOnly RunDate) : ICommand<RentJobResultDto>;

/// <summary>Nachtlauf «Anzeigekopien nachführen» (R-27), 00:30: Auftrag, Dossier und Artikel der nicht geschlossenen Positionen.</summary>
public sealed record RefreshRentLineReferences : ICommand<RentJobResultDto>;

/// <summary>Ergebnis eines Nachtlaufs (nur Anzahlen, für das Protokoll).</summary>
/// <param name="Processed">Geprüfte Positionen bzw. Einträge.</param>
/// <param name="Changed">Geänderte Positionen bzw. geschriebene Einträge.</param>
/// <param name="Failed">Gescheiterte Positionen bzw. Einträge.</param>
public sealed record RentJobResultDto(int Processed, int Changed, int Failed);

/// <summary>
/// Recht der Systembenutzer der Nachtläufe (<c>system:rent-auto-close</c>, <c>system:rent-history</c>,
/// <c>system:rent-refresh</c>). Es gehört zu keiner Maske und wird keiner Rolle gegeben; von Hand startet
/// einen Lauf nur ein Administrator (Muster <c>OfferMailPermissions.RunFollowUp</c>).
/// </summary>
public static class RentalJobPermissions
{
    /// <summary>Darf die Nachtläufe des Mietkontos ausführen.</summary>
    public const string Run = "warehouse.rentaccounts.jobs.run";

    /// <summary>Die Rechte der Systembenutzer: genau das, was die drei Befehle brauchen.</summary>
    public static IReadOnlyCollection<string> JobPermissions { get; } = [Run];

    /// <summary>Administrator oder Systembenutzer eines Nachtlaufs.</summary>
    public static Result Check(ICurrentUser currentUser)
    {
        ArgumentNullException.ThrowIfNull(currentUser);
        if (!currentUser.IsAuthenticated)
        {
            return Result.Fail(new UnauthorizedError());
        }

        return currentUser.HasPermission(RentalPermissions.Administrator) || currentUser.HasPermission(Run)
            ? Result.Ok()
            : Result.Fail(ForbiddenError.MissingPermission(RentalPermissions.Administrator));
    }
}

/// <summary>
/// Zwischenstand eines Nachtlaufs: speichert die offenen Änderungen des Moduls und vergisst danach alle
/// verfolgten Objekte, damit ein langer Lauf den Speicher nicht füllt und ein gescheiterter Block die
/// folgenden nicht mitreisst (Muster <c>ISeriesRunCheckpoint</c>).
/// </summary>
public interface IRentJobCheckpoint
{
    /// <summary>
    /// Speichert und vergisst danach die verfolgten Objekte. Scheitert das Speichern, sind die offenen
    /// Änderungen verworfen und das Ergebnis ist ein Fehler, keine Ausnahme.
    /// </summary>
    Task<Result> CommitAsync(CancellationToken cancellationToken);

    /// <summary>Verwirft alle offenen Änderungen.</summary>
    void Discard();
}
