using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Finance.Domain.Vat;

/// <summary>
/// Zugriff auf MwSt.-Codes. Implementierungen laden einen Code immer zusammen mit
/// seinen Sätzen und liefern nur Codes des aktuellen Mandanten, die nicht gelöscht sind.
/// </summary>
public interface IVatCodeRepository : IRepository<VatCode, VatCodeId>
{
    /// <summary>Alle nicht gelöschten MwSt.-Codes des Mandanten mit ihren Sätzen.</summary>
    Task<IReadOnlyList<VatCode>> ListAsync(CancellationToken cancellationToken = default);
}
