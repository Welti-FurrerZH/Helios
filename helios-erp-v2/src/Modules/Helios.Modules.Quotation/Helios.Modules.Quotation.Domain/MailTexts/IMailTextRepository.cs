using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Quotation.Domain.MailTexts;

/// <summary>
/// Zugriff auf Mailtexte. Implementierungen liefern nur Mailtexte des aktuellen Mandanten, die
/// nicht gelöscht sind, jeweils mit allen Textblöcken (auch den gelöschten).
/// </summary>
public interface IMailTextRepository : IRepository<MailText, MailTextId>
{
    /// <summary>Alle nicht gelöschten Mailtexte des Mandanten.</summary>
    Task<IReadOnlyList<MailText>> ListAsync(CancellationToken cancellationToken = default);
}
