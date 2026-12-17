using Helios.Api.Integration.Warehouse.Core;
using Helios.Modules.Address.Application.Countries;
using Helios.Modules.SystemAdmin.Application.Types;
using Helios.Modules.SystemAdmin.Application.Users;
using Helios.Modules.Warehouse.Application.Wms.Portal.Common.Ports;
using Helios.Shared.Application.Errors;
using MediatR;

namespace Helios.Api.Integration.Warehouse.Wms.Portal;

/// <summary>Sprachen, die Typen und Länder in den Stammdaten führen; andere fragen ohne Sprache (Deutsch).</summary>
internal static class PortalDirectoryLanguages
{
    private static readonly HashSet<string> Known = new(StringComparer.Ordinal) { "de", "fr", "it", "en" };

    public static string? Wanted(string? language)
    {
        var code = (language ?? string.Empty).Trim().ToLowerInvariant();
        return Known.Contains(code) ? code : null;
    }

    /// <summary>Fehlende Anmeldung (Portal ohne Systembenutzer), unbekannte Gruppe oder abgelehnte Eingabe.</summary>
    public static bool IsExpected(FluentResults.IResultBase result) =>
        result.Errors.Any(error => error is NotFoundError or UnauthorizedError or ForbiddenError or ValidationError);

    public static string Codes(FluentResults.IResultBase result) =>
        string.Join(", ", result.Errors.OfType<Error>().Select(error => error.Code));
}

/// <summary>
/// <see cref="IPortalTypeDirectory"/> (Port P-WP1, Entwurf «Kundenportal» 6.3): Werte einer Typengruppe über
/// <c>ListTypeValues</c> der Systemverwaltung, nach Nummer, ohne gelöschte. Fehlt die Gruppe oder die Anmeldung, bleibt die
/// Liste leer (Warnung im Protokoll); andere Fehler sind unerwartet.
/// </summary>
internal sealed class PortalTypeDirectoryAdapter(ISender sender, ILogger<PortalTypeDirectoryAdapter> logger) : IPortalTypeDirectory
{
    public bool IsAvailable => true;

    public async Task<IReadOnlyList<PortalTypeValue>> ListAsync(int groupKey, string language, CancellationToken cancellationToken)
    {
        var values = await sender.Send(
            new ListTypeValues(groupKey, PortalDirectoryLanguages.Wanted(language), TypeValueOrder.Number),
            cancellationToken);
        if (values.IsFailed)
        {
            if (PortalDirectoryLanguages.IsExpected(values))
            {
                logger.LogWarning(
                    "Portal: Die Typen der Gruppe {GroupKey} liessen sich nicht lesen ({ErrorCodes}); die Auswahl bleibt leer.",
                    groupKey,
                    PortalDirectoryLanguages.Codes(values));
                return [];
            }

            throw WarehouseIntegrationFailure.Of(nameof(ListTypeValues), values);
        }

        return values.Value
            .Where(value => !value.IsDeleted)
            .Select(value => new PortalTypeValue(value.Number, value.Name, value.Abbreviation))
            .ToList();
    }
}

/// <summary>
/// <see cref="IPortalStaffDirectory"/> (Port P-WP2): Kontakte der Mitarbeitenden über <c>ListUserContactsByIds</c>, in
/// Abschnitten zu höchstens 200 Ids. Fehlt die Anmeldung, gehen die Mails ohne Kopie (Warnung).
/// </summary>
internal sealed class PortalStaffDirectoryAdapter(ISender sender, ILogger<PortalStaffDirectoryAdapter> logger) : IPortalStaffDirectory
{
    public bool IsAvailable => true;

    public async Task<IReadOnlyList<PortalStaffContact>> GetContactsAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(userIds);
        var result = new List<PortalStaffContact>();
        foreach (var chunk in WarehouseIntegrationIds.Chunks(userIds))
        {
            var contacts = await sender.Send(new ListUserContactsByIds(chunk), cancellationToken);
            if (contacts.IsFailed)
            {
                if (PortalDirectoryLanguages.IsExpected(contacts))
                {
                    logger.LogWarning(
                        "Portal: Die Kontakte der Mitarbeitenden liessen sich nicht lesen ({ErrorCodes}); die Mails gehen ohne Kopie.",
                        PortalDirectoryLanguages.Codes(contacts));
                    return [];
                }

                throw WarehouseIntegrationFailure.Of(nameof(ListUserContactsByIds), contacts);
            }

            result.AddRange(contacts.Value
                .Where(contact => !contact.IsDeleted)
                .Select(contact => new PortalStaffContact(contact.Id, contact.DisplayName, contact.Email.Trim())));
        }

        return result;
    }
}

/// <summary>
/// <see cref="IPortalCountryDirectory"/> (Port P-WP3): Länder über <c>ListCountryOptions</c> des Moduls Adresse, ohne
/// gelöschte, Name in der Sprache. Fehlt die Anmeldung, bleibt die Liste leer (Warnung).
/// </summary>
internal sealed class PortalCountryDirectoryAdapter(ISender sender, ILogger<PortalCountryDirectoryAdapter> logger) : IPortalCountryDirectory
{
    public bool IsAvailable => true;

    public async Task<IReadOnlyList<PortalCountry>> ListAsync(string language, CancellationToken cancellationToken)
    {
        var countries = await sender.Send(new ListCountryOptions(PortalDirectoryLanguages.Wanted(language)), cancellationToken);
        if (countries.IsFailed)
        {
            if (PortalDirectoryLanguages.IsExpected(countries))
            {
                logger.LogWarning(
                    "Portal: Die Länder liessen sich nicht lesen ({ErrorCodes}); die Auswahl bleibt leer.",
                    PortalDirectoryLanguages.Codes(countries));
                return [];
            }

            throw WarehouseIntegrationFailure.Of(nameof(ListCountryOptions), countries);
        }

        return countries.Value
            .Where(country => !country.IsDeleted)
            .Select(country => new PortalCountry(country.Id, country.LegacyId, country.IsoAlpha2, country.Name))
            .ToList();
    }
}
