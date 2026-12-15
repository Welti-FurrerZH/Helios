using Helios.Api.Integration.Warehouse.Core;
using Helios.Modules.SystemAdmin.Application.Types;
using Helios.Modules.SystemAdmin.Domain.Types;
using Helios.Modules.Warehouse.Application.Wms.Tracking.Common.Ports;
using Helios.Modules.Warehouse.Domain.Wms.Tracking;
using Helios.Shared.Application.Errors;
using MediatR;

namespace Helios.Api.Integration.Warehouse.Wms.Tracking;

/// <summary>
/// <see cref="IWmsTrackingStageTexts"/> (Entwurf «WMS-Tracking» 6.1): Werte des Typs 1675 über <c>ListTypeValues</c> der
/// Systemverwaltung, nach Nummer, auch gelöschte.
/// </summary>
/// <remarks>
/// Die Texte sind nur Beschriftung; fehlen sie, zeigen die Regeln «Stufe n» und lassen alle Stufen des Bereichs zu. Darum
/// ergeben ein fehlender Typ, eine fehlende Anmeldung (Hintergrundarbeit, Portal) und eine abgelehnte Abfrage eine leere
/// Liste und eine Warnung im Protokoll statt eines Abbruchs. Ein Sprachcode, den die Stammdaten nicht kennen können (länger
/// als <see cref="TypeValue.LanguageMaxLength"/> Zeichen), fragt ohne Sprache, also Deutsch. Andere Fehler sind unerwartet.
/// </remarks>
internal sealed class WmsTrackingStageTextsAdapter(ISender sender, ILogger<WmsTrackingStageTextsAdapter> logger) : IWmsTrackingStageTexts
{
    public bool IsAvailable => true;

    public async Task<IReadOnlyList<WmsTrackingStageText>> ListAsync(string language, CancellationToken cancellationToken)
    {
        var values = await sender.Send(
            new ListTypeValues(WmsTrackingKeys.StageTypeKey, WantedLanguage(language), TypeValueOrder.Number, IncludeDeleted: true),
            cancellationToken);
        if (values.IsFailed)
        {
            if (values.HasError<NotFoundError>())
            {
                logger.LogWarning(
                    "Tracking: Der Typ {TypeKey} der Stufentexte fehlt in den Stammdaten; die Stufen erscheinen als «Stufe n».",
                    WmsTrackingKeys.StageTypeKey);
                return [];
            }

            if (values.HasError<UnauthorizedError>() || values.HasError<ValidationError>())
            {
                logger.LogWarning(
                    "Tracking: Die Stufentexte (Typ {TypeKey}) liessen sich nicht lesen ({ErrorCodes}); die Stufen erscheinen als «Stufe n».",
                    WmsTrackingKeys.StageTypeKey,
                    string.Join(", ", values.Errors.OfType<Error>().Select(error => error.Code)));
                return [];
            }

            throw WarehouseIntegrationFailure.Of(nameof(ListTypeValues), values);
        }

        return values.Value
            .Select(value => new WmsTrackingStageText(value.Number, value.Name, value.IsDeleted))
            .ToList();
    }

    private string? WantedLanguage(string? language)
    {
        if (string.IsNullOrWhiteSpace(language))
        {
            return null;
        }

        var trimmed = language.Trim();
        if (trimmed.Length <= TypeValue.LanguageMaxLength)
        {
            return trimmed;
        }

        logger.LogWarning(
            "Tracking: Der Sprachcode hat {Length} Zeichen, erlaubt sind höchstens {MaxLength}; die Stufentexte kommen auf Deutsch.",
            trimmed.Length,
            TypeValue.LanguageMaxLength);
        return null;
    }
}
