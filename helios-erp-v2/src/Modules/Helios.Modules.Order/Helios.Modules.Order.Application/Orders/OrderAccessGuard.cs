using System.Globalization;
using FluentResults;
using Helios.Modules.Order.Application.Common;
using Helios.Modules.Order.Application.Common.Ports;
using Helios.Modules.Order.Domain.Orders;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Order.Application.Orders;

/// <summary>Ein Grund, weshalb sich ein Auftrag nicht ändern lässt (Anzeige in der Maske).</summary>
/// <param name="Code">
/// Kennung: <c>dossier_locked</c> (Dossier nicht aktiv oder abgeschlossen, R-33),
/// <c>dossier_deleted</c> (Dossier gelöscht) oder <c>customer_blocked</c> (Kunde gesperrt, R-34).
/// </param>
/// <param name="Message">Meldung für den Benutzer.</param>
public sealed record OrderLockDto(string Code, string Message);

/// <summary>
/// Umsetzung von <see cref="IOrderAccessGuard"/> (Entwurf 8.2, 8.3): Recht
/// <see cref="OrderPermissions.Edit"/>, Dossier nicht gesperrt (R-33 nach Vertrag 2.9 über
/// <see cref="IDossierDirectory"/>) und Kunde nicht gesperrt (R-34 über <see cref="ICustomerDirectory"/>).
/// </summary>
/// <remarks>
/// Ohne angeschlossenes Dossier ruht R-33, ohne angeschlossenen Kunden R-34 (Entwurf 6.1). Ein
/// unbekanntes Dossier oder ein unbekannter Kunde sperrt nicht; ein gelöschtes Dossier sperrt wie ein
/// abgeschlossenes. Die Etappen der Pakete 4 und 6 prüfen über diese Schnittstelle, bevor sie ändern.
/// </remarks>
public sealed class OrderAccessGuard(
    ICurrentUser currentUser,
    IDossierDirectory dossiers,
    ICustomerDirectory customers) : IOrderAccessGuard
{
    /// <inheritdoc />
    public async Task<Result> EnsureEditableAsync(OrderEntry order, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(order);

        var permission = OrderSupport.EnsurePermission(currentUser, OrderPermissions.Edit);
        if (permission.IsFailed)
        {
            return permission;
        }

        var state = await OrderLocks.ReadAsync(order, dossiers, customers, cancellationToken).ConfigureAwait(false);
        return state.ToResult();
    }
}

/// <summary>Sperrzustand eines Auftrags und was dafür gelesen wurde.</summary>
/// <param name="Dossier">Das Dossier des Auftrags; leer ohne Dossier oder ohne angeschlossenes Dossier.</param>
/// <param name="Customer">Der Debitor; leer ohne Kunde oder ohne angeschlossenen Kunden.</param>
/// <param name="Locks">Die Gründe, weshalb der Auftrag gesperrt ist; leer, wenn er sich ändern lässt.</param>
internal sealed record OrderLockState(DossierReference? Dossier, CustomerReference? Customer, IReadOnlyList<OrderLockDto> Locks)
{
    public bool IsLocked => Locks.Count > 0;

    /// <summary>Erfolg ohne Sperre, sonst der erste Grund als Fehler mit Regelname.</summary>
    public Result ToResult() =>
        Locks.Count == 0
            ? Result.Ok()
            : Result.Fail(OrderSupport.Rule("order.order." + Locks[0].Code, Locks[0].Message));
}

/// <summary>Liest die Sperren R-33 und R-34 eines Auftrags (Vertrag 2.9).</summary>
internal static class OrderLocks
{
    public const string DossierLockedCode = "dossier_locked";
    public const string DossierDeletedCode = "dossier_deleted";
    public const string CustomerBlockedCode = "customer_blocked";

    public static async Task<OrderLockState> ReadAsync(
        OrderEntry order,
        IDossierDirectory dossiers,
        ICustomerDirectory customers,
        CancellationToken cancellationToken)
    {
        var locks = new List<OrderLockDto>();

        DossierReference? dossier = null;
        if (order.DossierId is { } dossierId && dossiers.IsAvailable)
        {
            dossier = await dossiers.GetAsync(dossierId, cancellationToken).ConfigureAwait(false);
            if (DossierLock(dossier) is { } dossierLock)
            {
                locks.Add(dossierLock);
            }
        }

        CustomerReference? customer = null;
        if (order.CustomerId is { } customerId && customers.IsAvailable)
        {
            customer = await customers.GetAsync(customerId, cancellationToken).ConfigureAwait(false);
            if (customer is { IsBlocked: true })
            {
                locks.Add(CustomerLock(customer));
            }
        }

        return new OrderLockState(dossier, customer, locks);
    }

    /// <summary>Der Sperrgrund eines Dossiers nach Vertrag 2.9; <c>null</c>, wenn es nicht sperrt.</summary>
    public static OrderLockDto? DossierLock(DossierReference? dossier)
    {
        if (dossier is null)
        {
            return null;
        }

        var label = DossierLabel(dossier);
        if (dossier.IsDeleted)
        {
            return new OrderLockDto(DossierDeletedCode, $"{label} ist gelöscht; seine Aufträge lassen sich nicht mehr ändern.");
        }

        if (!dossier.IsActive)
        {
            return new OrderLockDto(DossierLockedCode, $"{label} ist nicht aktiv; seine Aufträge lassen sich nicht ändern.");
        }

        if (!dossier.IsOpen)
        {
            var closed = dossier.ClosingDate is { } date
                ? " seit dem " + date.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture)
                : string.Empty;
            return new OrderLockDto(DossierLockedCode, $"{label} ist{closed} abgeschlossen; seine Aufträge lassen sich nicht mehr ändern.");
        }

        return null;
    }

    /// <summary>Der Sperrgrund eines gesperrten Kunden (R-34).</summary>
    public static OrderLockDto CustomerLock(CustomerReference customer) =>
        new(
            CustomerBlockedCode,
            string.Create(CultureInfo.InvariantCulture, $"Der Kunde {customer.Number} ist gesperrt; seine Aufträge lassen sich nicht ändern."));

    private static string DossierLabel(DossierReference dossier) =>
        dossier.Number is { } number && number > 0
            ? "Das Dossier " + FormatDossierNumber(number)
            : "Das Dossier";

    /// <summary>
    /// Dossiernummer mit Punkten wie in Listen und Druck (<c>226.11.04.003</c>; Original
    /// <c>udf_PROJ_FormatProjectNo</c>, dieselbe Regel wie <c>formatDossierNumber</c> der Oberfläche und
    /// <c>DossierNumber.Format</c> im Modul Dossier, das dieses Modul nicht kennt). Nummern bis fünf
    /// Stellen bleiben ohne Punkte; kürzere Nummern enden ohne Punkt («202.63.03», A-137); 0 und
    /// negative Werte ergeben einen leeren Text.
    /// </summary>
    internal static string FormatDossierNumber(long number)
    {
        if (number <= 0)
        {
            return string.Empty;
        }

        var digits = number.ToString(CultureInfo.InvariantCulture);
        if (digits.Length <= 5)
        {
            return digits;
        }

        string Part(int start, int end) => start >= digits.Length ? string.Empty : digits[start..Math.Min(end, digits.Length)];
        return string.Join('.', new[] { Part(0, 3), Part(3, 5), Part(5, 7), Part(7, digits.Length) }.Where(part => part.Length > 0));
    }
}
