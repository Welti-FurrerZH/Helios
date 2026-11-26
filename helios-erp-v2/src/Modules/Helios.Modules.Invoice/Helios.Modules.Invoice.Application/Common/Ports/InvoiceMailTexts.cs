namespace Helios.Modules.Invoice.Application.Common.Ports;

/// <summary>
/// Port P-R8, Teil 3 (Entwurf «Rechnung» 6.1): Mailtext für den Versand der Rechnung. Anbieter:
/// Maske «Mailtext». Adapter: <c>Integration/Invoice/Documents/InvoiceMailTextsAdapter.cs</c>
/// (Paket R7).
/// </summary>
public interface IInvoiceMailTexts
{
    /// <summary><c>true</c>, wenn der Adapter des Hosts angeschlossen ist; die Ersatz-Umsetzung meldet <c>false</c>.</summary>
    bool IsAvailable { get; }

    /// <summary>Betreff und Text eines Mailtexts in der Sprache, ersatzweise Deutsch; <c>null</c>, wenn es ihn nicht gibt.</summary>
    /// <param name="mailTextId">Der Mailtext.</param>
    /// <param name="language">Sprache: <c>de</c>, <c>fr</c>, <c>it</c> oder <c>en</c>.</param>
    /// <param name="cancellationToken">Abbruchsignal.</param>
    Task<InvoiceMailText?> GetAsync(Guid mailTextId, string language, CancellationToken cancellationToken);
}

/// <summary>Ein Mailtext in einer Sprache.</summary>
/// <param name="Subject">Betreff; darf Wertmarken enthalten.</param>
/// <param name="Body">Text (formatierter Text); darf Wertmarken enthalten.</param>
public sealed record InvoiceMailText(Guid Id, string Subject, string Body);

/// <summary>Ersatz-Umsetzung: kein Mailtext; der Vorschlag der Mail ist leer.</summary>
public sealed class UnavailableInvoiceMailTexts : IInvoiceMailTexts
{
    /// <inheritdoc />
    public bool IsAvailable => false;

    /// <inheritdoc />
    public Task<InvoiceMailText?> GetAsync(Guid mailTextId, string language, CancellationToken cancellationToken) =>
        Task.FromResult<InvoiceMailText?>(null);
}
