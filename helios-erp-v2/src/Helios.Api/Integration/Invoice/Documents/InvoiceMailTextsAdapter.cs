using Helios.Modules.Invoice.Application.Common.Ports;
using Helios.Modules.Quotation.Application.MailTexts;
using Helios.Shared.Domain.ValueObjects;
using MediatR;

namespace Helios.Api.Integration.Invoice.Documents;

/// <summary>
/// Adapter des Ports <see cref="IInvoiceMailTexts"/> (Rechnung → Maske «Mailtext»): Betreff und Text
/// über <see cref="ListMailTextOptions"/>, die nur eine Anmeldung verlangt. Ein Mailtext mit mehreren
/// Textblöcken liefert seinen ersten Block (Reihenfolge der Maske). Der Rückfall auf Deutsch bei
/// fehlender Übersetzung liegt im Modul.
/// </summary>
/// <remarks>
/// Eine unbekannte Sprache gilt als Deutsch. Der Port kennt kein <c>Result</c>: Ein Fehler der
/// Abfrage ist unerwartet und bricht mit einer Ausnahme ab.
/// </remarks>
internal sealed class InvoiceMailTextsAdapter(ISender sender) : IInvoiceMailTexts
{
    /// <inheritdoc />
    public bool IsAvailable => true;

    /// <inheritdoc />
    public async Task<InvoiceMailText?> GetAsync(Guid mailTextId, string language, CancellationToken cancellationToken)
    {
        if (mailTextId == Guid.Empty)
        {
            return null;
        }

        var code = LanguageCode.TryParse(language, out var parsed) ? parsed : LanguageCode.Default;
        var options = await sender.Send(new ListMailTextOptions(DepartmentId: null, code.Value), cancellationToken);
        if (options.IsFailed)
        {
            throw InvoiceIntegrationFailure.Of(nameof(ListMailTextOptions), options);
        }

        var block = options.Value
            .Where(option => option.MailTextId == mailTextId)
            .OrderBy(option => option.BlockSortOrder)
            .FirstOrDefault();
        return block is null ? null : new InvoiceMailText(block.MailTextId, block.Title, block.Body);
    }
}
