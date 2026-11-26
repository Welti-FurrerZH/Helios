using FluentResults;

namespace Helios.Modules.Quotation.Application.Common.Ports;

/// <summary>Typgruppen, deren Bezeichnungen der Druck der Offerte braucht.</summary>
public static class OfferTypeGroups
{
    /// <summary>Einheit des Artikels.</summary>
    public const int Unit = 1072;

    /// <summary>Kontaktart.</summary>
    public const int ContactType = 1226;

    /// <summary>Art des Verkehrsträgers.</summary>
    public const int CarrierType = 1240;

    /// <summary>Zahlungskondition.</summary>
    public const int PaymentTerm = 1273;
}

/// <summary>
/// Bezeichnungen der Werte einer Typgruppe in der Sprache des Dokuments (Anbieter:
/// Systemverwaltung, <c>ListTypeValues</c>; Entwurf «Offerte» 6.2, Paket 4).
/// </summary>
public interface IOfferTypeTexts
{
    /// <summary><c>true</c>, wenn der Adapter des Hosts angeschlossen ist; die Ersatz-Umsetzung meldet <c>false</c>.</summary>
    bool IsAvailable { get; }

    /// <summary>
    /// Die Bezeichnungen aller Werte einer Gruppe, auch gelöschter, nach Nummer des Werts. Fehlt
    /// die Bezeichnung in der Sprache, gilt die deutsche.
    /// </summary>
    /// <param name="groupKey">Schlüssel der Typgruppe (<see cref="OfferTypeGroups"/>).</param>
    /// <param name="language">Sprache: <c>de</c>, <c>fr</c>, <c>it</c> oder <c>en</c>.</param>
    /// <param name="cancellationToken">Abbruchsignal.</param>
    Task<Result<IReadOnlyDictionary<int, string>>> GetTextsAsync(int groupKey, string language, CancellationToken cancellationToken);
}

/// <summary>Ersatz-Umsetzung, solange kein Adapter angeschlossen ist (Vertrag M-5): keine Bezeichnungen.</summary>
public sealed class UnavailableOfferTypeTexts : IOfferTypeTexts
{
    /// <inheritdoc />
    public bool IsAvailable => false;

    /// <inheritdoc />
    public Task<Result<IReadOnlyDictionary<int, string>>> GetTextsAsync(int groupKey, string language, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Ok<IReadOnlyDictionary<int, string>>(new Dictionary<int, string>()));
}
