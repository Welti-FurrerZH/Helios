using FluentResults;
using Helios.Shared.Application.Business;

namespace Helios.Modules.Quotation.Application.Common.Ports;

/// <summary>Sparte eines Bereichs, wie die Offerte sie braucht.</summary>
/// <param name="Id">Id der Sparte.</param>
/// <param name="Name">Bezeichnung.</param>
/// <param name="IsDeleted">Gelöscht: neu nicht wählbar, bestehende Verweise bleiben gültig.</param>
public sealed record OfferDepartmentBranch(Guid Id, string Name, bool IsDeleted);

/// <summary>Bereich, wie die Offerte ihn braucht: Abkürzung für die Nummer, Sparten, Preisliste.</summary>
/// <param name="Id">Id des Bereichs.</param>
/// <param name="Abbreviation">Abkürzung; Beginn der Offertnummer (Entwurf Offerte 3.7).</param>
/// <param name="Name">Bezeichnung.</param>
/// <param name="PriceListId">Preisliste des Bereichs oder <c>null</c>.</param>
/// <param name="IsDeleted">Der Bereich ist gelöscht; neue Offerten sind darin nicht möglich.</param>
/// <param name="Branches">Sparten des Bereichs, auch gelöschte.</param>
public sealed record OfferDepartment(
    Guid Id,
    string Abbreviation,
    string Name,
    Guid? PriceListId,
    bool IsDeleted,
    IReadOnlyList<OfferDepartmentBranch> Branches);

/// <summary>
/// Bereiche aus der Systemverwaltung (Entwurf Offerte 6.2, Paket 1; Muster Vertrag 1.1, M-2).
/// Adapter im Host: <c>Integration/Quotation/Offers/OfferDepartmentDirectoryAdapter.cs</c>.
/// </summary>
public interface IOfferDepartmentDirectory
{
    /// <summary><c>true</c>, wenn der Adapter des Hosts angeschlossen ist; die Ersatz-Umsetzung meldet <c>false</c>.</summary>
    bool IsAvailable { get; }

    /// <summary>Ein Bereich der Firma der Sitzung, auch ein gelöschter.</summary>
    /// <param name="departmentId">Id des Bereichs.</param>
    /// <param name="cancellationToken">Abbruchsignal.</param>
    /// <returns>Der Bereich; <c>NotFoundError</c>, wenn die Firma ihn nicht kennt.</returns>
    Task<Result<OfferDepartment>> GetAsync(Guid departmentId, CancellationToken cancellationToken);
}

/// <summary>
/// Ersatz-Umsetzung, solange kein Adapter angeschlossen ist (M-5): Ohne Bereich lässt sich keine
/// Offertnummer bilden; Anlegen und Kopieren scheitern mit
/// <see cref="IntegrationErrors.Unavailable(string)"/>.
/// </summary>
public sealed class UnavailableOfferDepartmentDirectory : IOfferDepartmentDirectory
{
    /// <inheritdoc />
    public bool IsAvailable => false;

    /// <inheritdoc />
    public Task<Result<OfferDepartment>> GetAsync(Guid departmentId, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Fail<OfferDepartment>(IntegrationErrors.Unavailable("offer_department_directory")));
}
