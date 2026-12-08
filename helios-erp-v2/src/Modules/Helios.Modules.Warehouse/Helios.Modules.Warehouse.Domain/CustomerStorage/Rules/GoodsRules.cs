using Helios.Modules.Warehouse.Domain.Locations;
using Helios.Modules.Warehouse.Domain.Rental;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Warehouse.Domain.CustomerStorage.Rules;

/// <summary>
/// Zustand eines Kundenguts für die reinen Regeln (Entwurf Kundenlager 3.9, 4.9): Menge, Rücknahme, Lagerort
/// und Lagermiete-Zeile.
/// </summary>
/// <param name="Quantity">Menge (<c>decQty</c>).</param>
/// <param name="ReturnedQuantity">Rücknahme (<c>decQtyReturned</c>).</param>
/// <param name="LocationId">Lagerort; leer = nicht an Lager.</param>
/// <param name="LineId">Lagermiete-Zeile des Mietkontos.</param>
public sealed record GoodState(decimal Quantity, decimal ReturnedQuantity, StorageLocationId? LocationId, RentAccountLineId? LineId)
{
    /// <summary>«an Lager»: Der Lagerort ist gesetzt.</summary>
    public bool IsStored => LocationId is not null;

    /// <summary>Bestand: an Lager Menge − Rücknahme, sonst 0 (<c>usp_CUST_GetCustRentGoods.sql:47</c>).</summary>
    public decimal Balance => IsStored ? Quantity - ReturnedQuantity : 0m;
}

/// <summary>Neuer Zustand eines Guts und die Bewegung, die das Güterjournal dafür erhält.</summary>
/// <param name="State">Zustand nach der Regel.</param>
/// <param name="Movement">Bewegung; <see cref="GoodsMovementResult.Movement"/> leer = keine Journalzeile.</param>
public sealed record GoodsChange(GoodState State, GoodsMovementResult Movement);

/// <summary>
/// Reine Regeln für Güter an Lager (Entwurf Kundenlager 4.3, 4.4; R-KL-16, R-KL-23 bis R-KL-33). Die Funktionen
/// ändern nichts, sie liefern den neuen Zustand; Verletzungen melden sie als
/// <see cref="BusinessRuleViolationException"/> mit einem Namen aus <see cref="CustomerStorageRuleNames"/>.
/// </summary>
public static class GoodsRules
{
    /// <summary>Keine Bewegung (R-KL-25).</summary>
    public static GoodsMovementResult NoMovement { get; } = new(null, 0m, null, null, false);

    /// <summary>
    /// «Speichern» im Kundenlager (R-KL-23 bis R-KL-25): nicht an Lager → Einlagerung mit ganzer Menge auf die
    /// gewählte Zeile, Rücknahme 0; an Lager und anderer Ort → Umlagerung mit dem Bestand (berichtigt F-KL-09),
    /// Zeile bleibt; an Lager und derselbe Ort → keine Bewegung (berichtigt F-KL-08).
    /// </summary>
    /// <param name="state">Zustand vorher.</param>
    /// <param name="target">Ziel (Pflicht, R-KL-21).</param>
    /// <param name="line">Gewählte Lagermiete-Zeile; gebraucht nur bei der Einlagerung.</param>
    public static GoodsChange Place(GoodState state, StorageLocationId target, RentAccountLineId line)
    {
        ArgumentNullException.ThrowIfNull(state);
        if (target.IsEmpty)
        {
            throw new BusinessRuleViolationException(CustomerStorageRuleNames.LocationRequired, "Für das Gut wurde kein Lagerort angegeben.");
        }

        if (!state.IsStored)
        {
            if (line.IsEmpty)
            {
                throw new BusinessRuleViolationException(CustomerStorageRuleNames.LineRequired, "Bitte die Lagermiete-Zeile wählen.");
            }

            if (state.Quantity <= 0m)
            {
                throw new BusinessRuleViolationException(
                    CustomerStorageRuleNames.GoodWithoutQuantity,
                    "Eingelagert wird nur ein Gut mit einer Menge grösser als 0.");
            }

            var stored = state with { LocationId = target, LineId = line, ReturnedQuantity = 0m };
            return new GoodsChange(stored, new GoodsMovementResult(GoodsMovement.StoreIn, state.Quantity, null, target, false));
        }

        if (state.LocationId == target)
        {
            return new GoodsChange(state, NoMovement);
        }

        var relocated = state with { LocationId = target };
        return new GoodsChange(
            relocated,
            new GoodsMovementResult(GoodsMovement.Relocate, Math.Max(0m, state.Balance), state.LocationId, target, false));
    }

    /// <summary>«Buchung» am Gut (R-KL-27): Menge ganzzahlig (<c>XW:743</c>), dann Einlagerung bzw. Auslagerung.</summary>
    public static GoodsChange Book(GoodState state, GoodsBookingKind kind, decimal quantity)
    {
        if (!IsWholeQuantity(quantity))
        {
            throw new BusinessRuleViolationException(CustomerStorageRuleNames.QuantityNotWhole, "Die Menge einer Buchung ist eine ganze Zahl.");
        }

        return kind switch
        {
            GoodsBookingKind.StoreIn => AddQuantity(state, quantity),
            GoodsBookingKind.Remove => Remove(state, quantity),
            _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unbekannte Art der Buchung."),
        };
    }

    /// <summary>
    /// «Einlagerung» am Gut (R-KL-27): nur an Lager (A-KL-22), Menge grösser als 0; Journal Typ 1 nach dem Lagerort.
    /// Die leere Ersteinlagerung setzt <see cref="CustomerGood.AddQuantity"/>.
    /// </summary>
    public static GoodsChange AddQuantity(GoodState state, decimal quantity)
    {
        ArgumentNullException.ThrowIfNull(state);
        EnsureStored(state);
        CustomerStorageValues.PositiveQuantity(quantity);
        var total = CustomerStorageValues.CheckedTotal(state.Quantity + quantity);
        return new GoodsChange(
            state with { Quantity = total },
            new GoodsMovementResult(GoodsMovement.StoreIn, quantity, null, state.LocationId, false));
    }

    /// <summary>
    /// «Auslagerung» einer Teilmenge (R-KL-27, R-KL-28): nur an Lager, 0 &lt; Menge ≤ Bestand (Original: still auf
    /// den Bestand gekürzt); Journal Typ 2 vom Lagerort. Ist das Gut danach ganz ausgelagert, wird der Lagerort leer
    /// und die Rücknahme 0; Menge und Zeile bleiben.
    /// </summary>
    public static GoodsChange Remove(GoodState state, decimal quantity)
    {
        ArgumentNullException.ThrowIfNull(state);
        EnsureStored(state);
        CustomerStorageValues.PositiveQuantity(quantity);
        if (quantity > state.Balance)
        {
            throw new BusinessRuleViolationException(
                CustomerStorageRuleNames.QuantityExceedsBalance,
                $"Die Auslagerung ({quantity:0.##}) ist grösser als der Bestand des Guts ({state.Balance:0.##}).");
        }

        var returned = state.ReturnedQuantity + quantity;
        var fully = returned >= state.Quantity;
        var after = fully
            ? state with { LocationId = null, ReturnedQuantity = 0m }
            : state with { ReturnedQuantity = returned };
        return new GoodsChange(after, new GoodsMovementResult(GoodsMovement.Remove, quantity, state.LocationId, null, fully));
    }

    /// <summary>
    /// Ganze Auslagerung (R-KL-16 bei voll zurückgebuchter Zeile, R-KL-29 «Teilauslagerung»): Journal Typ 2 mit dem
    /// Bestand vom Lagerort, danach Lagerort leer und Rücknahme 0. Ein Gut an Lager ohne Bestand aus den Altdaten
    /// verlässt den Ort mit Menge 0.
    /// </summary>
    public static GoodsChange RemoveAll(GoodState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        EnsureStored(state);
        return new GoodsChange(
            state with { LocationId = null, ReturnedQuantity = 0m },
            new GoodsMovementResult(GoodsMovement.Remove, Math.Max(0m, state.Balance), state.LocationId, null, true));
    }

    /// <summary>
    /// R-KL-32: Löschen nur ohne Bestand (<see cref="GoodState.Balance"/> ≤ 0, Original <c>decSaldo &gt; 0</c> sperrt,
    /// <c>MG:339</c>), sonst «Eintrag ist gesperrt!». Ein Gut an Lager ohne Bestand (Altdaten) verlässt vorher den
    /// Lagerort (<see cref="RemoveAll"/>).
    /// </summary>
    public static bool CanDelete(GoodState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        return state.Balance <= 0m;
    }

    /// <summary>
    /// R-KL-33: Transfer zu einem anderen Kunden nur ohne Bestand (<see cref="GoodState.Balance"/> ≤ 0; Original
    /// <c>decSaldo = 0</c>, <c>MG:230</c>), gesperrte Güter werden gemeldet (F-KL-21). Ein Gut an Lager ohne Bestand
    /// verlässt vorher den Lagerort, sonst ergäbe die Rücknahme 0 beim neuen Kunden einen Bestand.
    /// </summary>
    public static bool CanTransfer(GoodState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        return state.Balance <= 0m;
    }

    /// <summary>R-KL-31: Die Menge ändert sich im Stamm nur, solange das Gut nicht an Lager ist (berichtigt F-KL-15).</summary>
    public static bool CanChangeQuantity(GoodState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        return !state.IsStored;
    }

    /// <summary>Die Menge ist eine ganze Zahl.</summary>
    public static bool IsWholeQuantity(decimal quantity) => quantity == decimal.Truncate(quantity);

    private static void EnsureStored(GoodState state)
    {
        if (!state.IsStored)
        {
            throw new BusinessRuleViolationException(CustomerStorageRuleNames.GoodNotStored, "Gebucht wird nur ein Gut an Lager.");
        }
    }
}
