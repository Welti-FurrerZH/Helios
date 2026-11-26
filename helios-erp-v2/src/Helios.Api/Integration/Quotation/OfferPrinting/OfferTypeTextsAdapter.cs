using FluentResults;
using Helios.Modules.Quotation.Application.Common.Ports;
using Helios.Modules.SystemAdmin.Application.Types;
using MediatR;

namespace Helios.Api.Integration.Quotation.OfferPrinting;

/// <summary>
/// Adapter des Ports <see cref="IOfferTypeTexts"/> (Offerte → Systemverwaltung; Geschäftskern-Vertrag
/// M-4) über <see cref="ListTypeValues"/> mit gelöschten Werten, damit alte Nummern beschriftet bleiben.
/// </summary>
internal sealed class OfferTypeTextsAdapter(ISender sender) : IOfferTypeTexts
{
    /// <inheritdoc />
    public bool IsAvailable => true;

    /// <inheritdoc />
    public async Task<Result<IReadOnlyDictionary<int, string>>> GetTextsAsync(int groupKey, string language, CancellationToken cancellationToken)
    {
        var values = await sender.Send(new ListTypeValues(groupKey, language, TypeValueOrder.Number, IncludeDeleted: true), cancellationToken);
        if (values.IsFailed)
        {
            return Result.Fail<IReadOnlyDictionary<int, string>>(values.Errors);
        }

        // Ein nicht gelöschter Wert geht einem gelöschten mit derselben Nummer vor.
        var texts = new Dictionary<int, string>();
        foreach (var value in values.Value.OrderBy(value => value.IsDeleted))
        {
            texts.TryAdd(value.Number, value.Name);
        }

        return Result.Ok<IReadOnlyDictionary<int, string>>(texts);
    }
}
