using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Document.Domain.Templates;

/// <summary>
/// Zugriff auf Druckvorlagen. Implementierungen liefern nur Vorlagen des aktuellen Mandanten,
/// die nicht gelöscht sind.
/// </summary>
public interface ITemplateRepository : IRepository<Template, TemplateId>
{
    /// <summary>Alle nicht gelöschten Druckvorlagen des Mandanten, unsortiert.</summary>
    Task<IReadOnlyList<Template>> ListAsync(CancellationToken cancellationToken = default);
}
