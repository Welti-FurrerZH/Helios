using FluentValidation;
using Helios.Modules.Order.Domain.Calculation;
using Helios.Modules.Order.Domain.Orders;

namespace Helios.Modules.Order.Application.Tasks;

/// <summary>
/// Vorgaben des Schalters «Depot» einer Etappe (R-31): Einschalten setzt alle vier Zeiten auf
/// «von» = <see cref="DepotStart"/> und «bis» = <see cref="DepotStop"/>. Einstellbar im Host über
/// <c>Helios:Order:DefaultStartTime</c> und <c>Helios:Order:DefaultStopTime</c>; fehlen sie, gelten
/// <see cref="TaskTimeWindow.DefaultStart"/> (06:30) und <see cref="TaskTimeWindow.DefaultStop"/> (18:00)
/// wie im Original (<c>OrderManager timestart/timestop</c>, <c>X:1548</c>).
/// </summary>
public sealed record OrderTaskTimeDefaults
{
    /// <summary>Abschnitt der Konfiguration.</summary>
    public const string SectionName = "Helios:Order";

    /// <summary>Schlüssel der Vorgabe «von» im Abschnitt <see cref="SectionName"/>.</summary>
    public const string StartKey = "DefaultStartTime";

    /// <summary>Schlüssel der Vorgabe «bis» im Abschnitt <see cref="SectionName"/>.</summary>
    public const string StopKey = "DefaultStopTime";

    private OrderTaskTimeDefaults(TimeOnly depotStart, TimeOnly depotStop)
    {
        DepotStart = depotStart;
        DepotStop = depotStop;
    }

    /// <summary>Die Vorgaben des Originals: 06:30 bis 18:00.</summary>
    public static OrderTaskTimeDefaults Original { get; } = new(TaskTimeWindow.DefaultStart, TaskTimeWindow.DefaultStop);

    /// <summary>Vorgabe «von».</summary>
    public TimeOnly DepotStart { get; }

    /// <summary>Vorgabe «bis».</summary>
    public TimeOnly DepotStop { get; }

    /// <summary>
    /// Vorgaben aus der Konfiguration; fehlt ein Wert, gilt der des Originals. Beide Zeiten müssen im
    /// 15-Minuten-Raster liegen (R-30), und «von» muss vor «bis» liegen.
    /// </summary>
    /// <param name="depotStart">Vorgabe «von» oder leer.</param>
    /// <param name="depotStop">Vorgabe «bis» oder leer.</param>
    /// <exception cref="ArgumentException">Eine Zeit liegt nicht im Raster, oder «von» liegt nicht vor «bis».</exception>
    public static OrderTaskTimeDefaults Create(TimeOnly? depotStart, TimeOnly? depotStop)
    {
        var start = depotStart ?? TaskTimeWindow.DefaultStart;
        var stop = depotStop ?? TaskTimeWindow.DefaultStop;
        if (!TaskTimeWindow.IsOnRaster(start) || !TaskTimeWindow.IsOnRaster(stop))
        {
            throw new ArgumentException($"Die Vorgaben {SectionName}:{StartKey} und {StopKey} müssen in Viertelstunden liegen (z. B. 06:30).");
        }

        if (start >= stop)
        {
            throw new ArgumentException($"Die Vorgabe {SectionName}:{StartKey} muss vor {StopKey} liegen.");
        }

        return new OrderTaskTimeDefaults(start, stop);
    }

    /// <summary>R-31: die vier Zeiten nach dem Einschalten von «Depot» (<see cref="TaskTimeWindow.ApplyDepotSwitch"/>).</summary>
    public (TimeOnly? DepotFrom, TimeOnly? DepotTo, TimeOnly? CustomerFrom, TimeOnly? CustomerTo) SwitchedOn() =>
        TaskTimeWindow.ApplyDepotSwitch(true, DepotStart, DepotStop);
}

/// <summary>
/// Prüft die Angaben einer Etappe, bevor der Server sie übernimmt (Entwurf Auftrag 3.3, 4.7). Lehnt
/// insbesondere unvollständige Zeiten mit Meldung ab: <see cref="TaskTimeWindow.NormalizeOptional"/>
/// leerte sonst alle vier Zeiten still, wenn eine Depot-Zeit fehlt (Auftrag aus Paket 2).
/// </summary>
/// <remarks>
/// Zulässig sind keine Zeit, beide Depot-Zeiten ohne Kundenzeiten, oder beide Depot-Zeiten mit einer
/// oder beiden Kundenzeiten (eine fehlende Kundenzeit wird wie im Original zur Depot-Zeit). Zeiten
/// ausserhalb der Reihenfolge setzt der Server danach nach R-30 auf die Grenze; abgelehnt wird das
/// nicht. Jede Zeit liegt im 15-Minuten-Raster (<c>X:356</c>).
/// </remarks>
public sealed class OrderTaskDataValidator : AbstractValidator<OrderTaskData>
{
    public OrderTaskDataValidator()
    {
        RuleFor(data => data.DateFrom)
            .NotEqual(default(DateOnly)).WithMessage(OrderTaskRules.DateRequiredMessage);
        RuleFor(data => data.DateTo)
            .Must((data, dateTo) => dateTo is not { } to || to >= data.DateFrom)
            .WithMessage(OrderTaskRules.DateToBeforeFromMessage);

        RuleFor(data => data.DepotTimeTo)
            .Must((data, _) => data.DepotTimeFrom.HasValue == data.DepotTimeTo.HasValue)
            .WithMessage(OrderTaskRules.DepotTimesIncompleteMessage);
        RuleFor(data => data.CustomerTimeFrom)
            .Must((data, _) => HasCustomerTimesOnlyWithDepot(data))
            .WithMessage(OrderTaskRules.CustomerTimesWithoutDepotMessage);

        RuleFor(data => data.DepotTimeFrom).Must(OnRaster).WithMessage(OrderTaskRules.RasterMessage);
        RuleFor(data => data.DepotTimeTo).Must(OnRaster).WithMessage(OrderTaskRules.RasterMessage);
        RuleFor(data => data.CustomerTimeFrom).Must(OnRaster).WithMessage(OrderTaskRules.RasterMessage);
        RuleFor(data => data.CustomerTimeTo).Must(OnRaster).WithMessage(OrderTaskRules.RasterMessage);

        RuleFor(data => data.BreakHours)
            .Must(value => value is >= 0m and <= OrderTask.BreakMax && OrderTaskRules.HasScale(value, OrderTask.BreakScale))
            .WithMessage(OrderTaskRules.BreakMessage);
        RuleFor(data => data.InsuranceNumber).GreaterThanOrEqualTo(0);
        RuleFor(data => data.Name).MaximumLength(OrderTask.NameMaxLength);
        RuleFor(data => data.DateTimeText).MaximumLength(OrderTask.DateTimeTextMaxLength);
    }

    /// <summary>Kundenzeiten gibt es nur zusammen mit beiden Depot-Zeiten (R-31: «Depot» schaltet alle vier).</summary>
    public static bool HasCustomerTimesOnlyWithDepot(OrderTaskData data)
    {
        ArgumentNullException.ThrowIfNull(data);
        var hasCustomerTime = data.CustomerTimeFrom.HasValue || data.CustomerTimeTo.HasValue;
        return !hasCustomerTime || (data.DepotTimeFrom.HasValue && data.DepotTimeTo.HasValue);
    }

    private static bool OnRaster(TimeOnly? time) => time is not { } value || TaskTimeWindow.IsOnRaster(value);
}

/// <summary>Prüft die Angaben einer Etappenadresse; Längen prüft die Domäne.</summary>
public sealed class OrderTaskAddressDataValidator : AbstractValidator<OrderTaskAddressData>
{
    public OrderTaskAddressDataValidator()
    {
        RuleFor(data => data.Kind)
            .InclusiveBetween(OrderTaskAddressKinds.Open, OrderTaskAddressKinds.Unloading)
            .WithMessage(OrderTaskRules.AddressKindMessage);
    }
}

/// <summary>Prüft die Angaben eines Bedarfs (Entwurf 3.5).</summary>
public sealed class OrderTaskRequirementDataValidator : AbstractValidator<OrderTaskRequirementData>
{
    public OrderTaskRequirementDataValidator()
    {
        RuleFor(data => data.LicenseTypeNumber).GreaterThanOrEqualTo(0);
        RuleFor(data => data.FunctionId)
            .Must((data, functionId) => (functionId is { } id && id != Guid.Empty) || data.LicenseTypeNumber > 0)
            .WithMessage(OrderTaskRules.RequirementMessage);
        RuleFor(data => data.Quantity)
            .Must(value => value >= 0m && OrderTaskRules.IsQuantity(value))
            .WithMessage(OrderTaskRules.NumberMessage);
    }
}
