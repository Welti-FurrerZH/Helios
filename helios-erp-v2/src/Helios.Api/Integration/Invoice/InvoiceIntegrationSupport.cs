using FluentResults;
using Helios.Modules.Invoice.Application.Common;
using Error = Helios.Shared.Application.Errors.Error;

namespace Helios.Api.Integration.Invoice;

/// <summary>
/// Unerwartetes Scheitern einer Abfrage, die ein Adapter der Rechnung sendet. Ports ohne
/// <c>Result</c> können einen Fehler nicht melden; der Adapter bricht dann mit einer Ausnahme ab,
/// statt still «nichts gefunden» zu liefern. Die Meldung nennt nur die Fehlercodes, keine Inhalte.
/// </summary>
internal static class InvoiceIntegrationFailure
{
    public static InvalidOperationException Of(string query, IResultBase result)
    {
        ArgumentNullException.ThrowIfNull(result);
        var codes = result.Errors.Select(error => (error as Error)?.Code ?? error.GetType().Name);
        return new InvalidOperationException($"Die Abfrage {query} ist unerwartet gescheitert ({string.Join(", ", codes)}).");
    }
}

/// <summary>Hilfen der Adapter der Rechnung: Ids bereinigen und in Pakete zu höchstens 200 teilen (Vertrag K-6).</summary>
internal static class InvoiceIntegrationIds
{
    /// <summary>Obergrenze der Ids je Aufruf eines Angebots (Vertrag 2.1, K-6).</summary>
    public const int MaxIds = 200;

    /// <summary>Jede nicht leere Id einmal, in der Reihenfolge der Anfrage.</summary>
    public static List<Guid> Clean(IReadOnlyCollection<Guid> ids)
    {
        ArgumentNullException.ThrowIfNull(ids);
        return ids.Where(id => id != Guid.Empty).Distinct().ToList();
    }

    /// <summary>Die bereinigten Ids in Paketen zu höchstens <see cref="MaxIds"/>.</summary>
    public static IEnumerable<Guid[]> Chunks(IReadOnlyCollection<Guid> ids) => Clean(ids).Chunk(MaxIds);
}

/// <summary>
/// Liest die Einstellungen der Rechnung aus der Konfiguration des Hosts (Entwurf Rechnung 8.6):
/// Abschnitt <see cref="InvoiceSettings.SectionName"/> und <see cref="InvoiceMailSettings.SectionName"/>.
/// Was fehlt, behält die Vorgabe.
/// </summary>
/// <remarks>
/// Beispiel für die Zeit ohne Lager (Entwurf 8.6):
/// <code>
/// "Helios": { "Invoice": { "SalesBillableFromStatus": 15, "RentBillableFromStatus": 15, "SalesUseDeliveredQuantity": false,
///     "AdvanceAccountNumbers": [ "2030" ], "PaymentTermByDepartmentNumber": { "1": 3 }, "Mail": { "SendAsClerk": false } } }
/// </code>
/// </remarks>
public static class InvoiceConfiguration
{
    /// <summary>Die Einstellungen der Rechnung; ohne Abschnitt die Vorgaben.</summary>
    /// <exception cref="InvalidOperationException">Eine Untergrenze der Fakturierbarkeit liegt nicht zwischen 0 und 34.</exception>
    public static InvoiceSettings Read(IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        var settings = configuration.GetSection(InvoiceSettings.SectionName).Get<InvoiceSettings>() ?? new InvoiceSettings();
        EnsureThreshold(settings.SalesBillableFromStatus, nameof(InvoiceSettings.SalesBillableFromStatus));
        EnsureThreshold(settings.RentBillableFromStatus, nameof(InvoiceSettings.RentBillableFromStatus));
        return settings;
    }

    /// <summary>Die Einstellungen des Mailversands der Rechnung; ohne Abschnitt die Vorgaben.</summary>
    public static InvoiceMailSettings ReadMail(IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        var section = configuration.GetSection(InvoiceMailSettings.SectionName);
        return new InvoiceMailSettings(section.GetValue(nameof(InvoiceMailSettings.SendAsClerk), InvoiceMailSettings.Default.SendAsClerk));
    }

    private static void EnsureThreshold(int value, string name)
    {
        if (value is < 0 or > 34)
        {
            throw new InvalidOperationException($"{InvoiceSettings.SectionName}:{name} muss zwischen 0 und 34 liegen.");
        }
    }
}
