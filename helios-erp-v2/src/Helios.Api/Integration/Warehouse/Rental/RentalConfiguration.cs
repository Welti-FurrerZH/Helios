using Helios.Modules.Warehouse.Application.Rental.Common;

namespace Helios.Api.Integration.Warehouse.Rental;

/// <summary>
/// Liest den Abschnitt <c>Helios:Warehouse:Rental</c> (Entwurf Mietkonto 8.7) einmal beim Start und prüft
/// ihn. Was fehlt, behält die Vorgabe aus <see cref="RentalSettings.Default"/>.
/// </summary>
/// <remarks>
/// Beispiel (Entwicklung: Nachtläufe aus):
/// <code>
/// "Helios": { "Warehouse": { "Rental": { "AutoClose": { "Enabled": false }, "History": { "Enabled": false },
///     "Refresh": { "Enabled": false }, "SaleFallbackPriceListLegacyId": 83, "MaxSelection": 500 } } }
/// </code>
/// </remarks>
public static class RentalConfiguration
{
    /// <summary>Grösste Zahl angehakter Zeilen, die sich für «Ok» einstellen lässt.</summary>
    public const int MaxSelectionLimit = 10_000;

    /// <summary>Die Einstellungen des Mietkontos; ohne Abschnitt die Vorgaben.</summary>
    /// <exception cref="InvalidOperationException">Ein Wert liegt ausserhalb seiner Grenzen.</exception>
    public static RentalSettings Read(IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        var settings = configuration.GetSection(RentalSettings.SectionName).Get<RentalSettings>() ?? RentalSettings.Default;
        var booking = settings.ProjectBooking ?? new RentProjectBookingSettings();

        Ensure(settings.SaleFallbackPriceListLegacyId is null or > 0, nameof(RentalSettings.SaleFallbackPriceListLegacyId), "leer oder grösser als 0 sein");
        Ensure(
            settings.MaxSelection is >= 1 and <= MaxSelectionLimit,
            nameof(RentalSettings.MaxSelection),
            $"zwischen 1 und {MaxSelectionLimit} liegen");
        Ensure(booking.PriceListLegacyId is null or > 0, "ProjectBooking:PriceListLegacyId", "leer oder grösser als 0 sein");
        Ensure(booking.DaysPerMonth is >= 1 and <= 31, "ProjectBooking:DaysPerMonth", "zwischen 1 und 31 liegen");
        Ensure(booking.CompanyNumber > 0, "ProjectBooking:CompanyNumber", "grösser als 0 sein");
        Ensure(booking.UserAbacusNumber is null or > 0, "ProjectBooking:UserAbacusNumber", "leer oder grösser als 0 sein");
        Ensure(
            booking.ServiceTypes is null || booking.ServiceTypes.All(entry => entry.Key > 0 && entry.Value > 0),
            "ProjectBooking:ServiceTypes",
            "nur Bereiche und Leistungsarten grösser als 0 enthalten");

        return settings with
        {
            AutoClose = settings.AutoClose ?? RentalSettings.Default.AutoClose,
            History = settings.History ?? RentalSettings.Default.History,
            Refresh = settings.Refresh ?? RentalSettings.Default.Refresh,
            ProjectBooking = booking with { ServiceTypes = booking.ServiceTypes ?? [] },
        };
    }

    private static void Ensure(bool valid, string name, string requirement)
    {
        if (!valid)
        {
            throw new InvalidOperationException($"{RentalSettings.SectionName}:{name} muss {requirement}.");
        }
    }
}
