using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Finance.Domain.LedgerAccounts;

/// <summary>
/// Buchungskonto der Stammdaten (Altsystem: <c>tblLedgerAccount</c>, Maske «Buchungskonto»).
/// </summary>
/// <remarks>
/// <para>
/// Artikel verweisen auf ein Konto für das Inland und eines für den Export
/// (<c>tblItem.intLedgerID1</c>, <c>intLedgerID2</c>); die Fakturierung schreibt die Kontonummer
/// des Artikels in die Rechnungsposition, und die Übergabe an die Buchhaltung (Abacus) liest
/// Kontonummer und Beschreibung. Zusatzleistungen eines Auftrags (<c>tblPostOrderTaskExtra</c>)
/// verweisen ebenfalls auf ein Konto (dort als Lohnart).
/// </para>
/// <para>
/// Der Typ ist die Nummer eines Werts des zentralen Typs «Kontoart» (Gruppenschlüssel 1152).
/// Die Rechnungsmasken des Altsystems laden nur Konten mit der Nummer 1.
/// </para>
/// <para>
/// Der Bereich gehört zum Modul Systemverwaltung, das dieses Modul nicht kennt; gespeichert
/// wird deshalb nur seine Id.
/// </para>
/// </remarks>
public sealed class LedgerAccount : AuditableEntity<LedgerAccountId>
{
    public const int AccountNumberMaxLength = 20;
    public const int DescriptionMaxLength = 100;

    /// <summary>Typnummer eines Kontos ohne Typ (das Altsystem bietet in der Auswahl eine Zeile 0 an).</summary>
    public const int NoType = 0;

    private LedgerAccount(LedgerAccountId id)
        : base(id)
    {
        AccountNumber = string.Empty;
        Description = string.Empty;
    }

    private LedgerAccount()
    {
        AccountNumber = string.Empty;
        Description = string.Empty;
    }

    /// <summary>
    /// Kontonummer (Feld «Konto Nr.»), wie sie an die Buchhaltung übergeben wird. Nur bei
    /// migrierten Altdaten leer.
    /// </summary>
    public string AccountNumber { get; private set; }

    /// <summary>Beschreibung des Kontos, einzeilig; darf leer sein.</summary>
    public string Description { get; private set; }

    /// <summary>
    /// Typ des Kontos: die Nummer eines Werts des zentralen Typs «Kontoart»
    /// (Gruppenschlüssel 1152; Altsystem: <c>intType</c> = <c>tblTypeMaster.intValue</c>).
    /// <see cref="NoType"/> bedeutet «kein Typ».
    /// </summary>
    public int TypeNumber { get; private set; }

    /// <summary>
    /// Bereich, dem das Konto zugeordnet ist (Id eines Bereichs der Systemverwaltung;
    /// Altsystem: <c>intCompDepID</c>). <c>null</c> bedeutet «kein Bereich».
    /// </summary>
    public Guid? DepartmentId { get; private set; }

    /// <summary>Schlüssel im Altsystem (<c>tblLedgerAccount.intLedgerID</c>), nur für migrierte Zeilen.</summary>
    public int? LegacyId { get; private set; }

    public static LedgerAccount Create(
        LedgerAccountId id,
        string? accountNumber,
        string? description,
        int typeNumber,
        Guid? departmentId,
        int? legacyId = null)
    {
        if (id.IsEmpty)
        {
            throw new ArgumentException("Die Id des Buchungskontos darf nicht leer sein.", nameof(id));
        }

        var account = new LedgerAccount(id) { LegacyId = legacyId };
        account.Change(accountNumber, description, typeNumber, departmentId);
        return account;
    }

    /// <summary>Ändert alle Angaben des Kontos.</summary>
    public void Change(string? accountNumber, string? description, int typeNumber, Guid? departmentId)
    {
        // Erst alle Werte prüfen, dann zuweisen: Bei einem Fehler bleibt das Konto unverändert.
        if (typeNumber < 0)
        {
            throw new BusinessRuleViolationException(
                "finance.ledgeraccount.type_negative",
                "Der Typ des Buchungskontos darf nicht negativ sein.");
        }

        if (departmentId == Guid.Empty)
        {
            throw new BusinessRuleViolationException(
                "finance.ledgeraccount.department_empty",
                "Der Bereich des Buchungskontos ist ungültig.");
        }

        var newAccountNumber = Limit(
            NormalizeAccountNumber(accountNumber),
            AccountNumberMaxLength,
            "finance.ledgeraccount.account_number_too_long",
            "Die Kontonummer");
        var newDescription = Limit(
            NormalizeDescription(description),
            DescriptionMaxLength,
            "finance.ledgeraccount.description_too_long",
            "Die Beschreibung");

        AccountNumber = newAccountNumber;
        Description = newDescription;
        TypeNumber = typeNumber;
        DepartmentId = departmentId;
    }

    /// <summary>Bringt eine Kontonummer in die gespeicherte Form: ohne Leerraum am Rand.</summary>
    public static string NormalizeAccountNumber(string? accountNumber) => (accountNumber ?? string.Empty).Trim();

    /// <summary>
    /// Bringt eine Beschreibung in die gespeicherte Form: ohne Leerraum am Rand, Zeilenumbrüche
    /// und mehrfacher Leerraum werden zu einem Leerzeichen (im Altsystem war das Feld mehrzeilig).
    /// </summary>
    public static string NormalizeDescription(string? description) =>
        string.Join(' ', (description ?? string.Empty).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    private static string Limit(string value, int maxLength, string rule, string fieldName)
    {
        if (value.Length > maxLength)
        {
            throw new BusinessRuleViolationException(
                rule,
                $"{fieldName} darf höchstens {maxLength} Zeichen lang sein.");
        }

        return value;
    }
}
