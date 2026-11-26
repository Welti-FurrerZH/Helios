using Helios.Modules.Finance.Domain.LedgerAccounts;

namespace Helios.Modules.Finance.Application.LedgerAccounts;

/// <summary>Buchungskonto, wie die Maske «Buchungskonto» es zeigt.</summary>
/// <param name="AccountNumber">Kontonummer (Feld «Konto Nr.»).</param>
/// <param name="Description">Beschreibung; darf leer sein.</param>
/// <param name="TypeNumber">Nummer des Werts im Typ «Kontoart» (Gruppenschlüssel 1152); 0 = kein Typ.</param>
/// <param name="DepartmentId">Id des Bereichs (Systemverwaltung); <c>null</c> = kein Bereich.</param>
/// <param name="LegacyId">Schlüssel im Altsystem (<c>intLedgerID</c>), nur bei migrierten Konten.</param>
/// <param name="Version">Versionsmarke für die Erkennung gleichzeitiger Änderungen.</param>
public sealed record LedgerAccountDto(
    Guid Id,
    string AccountNumber,
    string Description,
    int TypeNumber,
    Guid? DepartmentId,
    int? LegacyId,
    uint Version);

/// <summary>Buchungskonto für die Auswahllisten anderer Masken (Artikel, Rechnung, Auftrag).</summary>
/// <param name="TypeNumber">Nummer des Werts im Typ «Kontoart» (Gruppenschlüssel 1152); 0 = kein Typ.</param>
/// <param name="DepartmentId">Id des Bereichs (Systemverwaltung); <c>null</c> = kein Bereich.</param>
/// <param name="LegacyId">Schlüssel im Altsystem (<c>intLedgerID</c>), nur bei migrierten Konten.</param>
public sealed record LedgerAccountOptionDto(
    Guid Id,
    string AccountNumber,
    string Description,
    int TypeNumber,
    Guid? DepartmentId,
    int? LegacyId);

internal static class LedgerAccountMapping
{
    public static LedgerAccountDto ToDto(this LedgerAccount account) =>
        new(
            account.Id.Value,
            account.AccountNumber,
            account.Description,
            account.TypeNumber,
            account.DepartmentId,
            account.LegacyId,
            account.Version);

    public static LedgerAccountOptionDto ToOption(this LedgerAccount account) =>
        new(
            account.Id.Value,
            account.AccountNumber,
            account.Description,
            account.TypeNumber,
            account.DepartmentId,
            account.LegacyId);

    /// <summary>Reihenfolge wie im Altsystem: nach Kontonummer (<c>usp_COMM_GetLedgerAccount</c>).</summary>
    public static IOrderedEnumerable<LedgerAccount> InListOrder(this IEnumerable<LedgerAccount> accounts) =>
        accounts
            .OrderBy(account => account.AccountNumber, StringComparer.Ordinal)
            .ThenBy(account => account.Description, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(account => account.Id.Value);
}
