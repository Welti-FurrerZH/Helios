using System.Diagnostics.CodeAnalysis;
using Helios.Modules.SystemAdmin.Domain.Departments;
using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.SystemAdmin.Domain.ApprovalLimits;

/// <summary>Identität einer Freigabegrenze.</summary>
public readonly record struct ApprovalLimitId(Guid Value) : IGuidStronglyTypedId<ApprovalLimitId>
{
    public static ApprovalLimitId Empty => new(Guid.Empty);

    public bool IsEmpty => Value == Guid.Empty;

    public static ApprovalLimitId New() => new(Guid.CreateVersion7());

    public static ApprovalLimitId From(Guid value) => new(value);

    public static ApprovalLimitId Parse(string value) => new(Guid.Parse(value));

    public static bool TryParse([NotNullWhen(true)] string? value, out ApprovalLimitId result)
    {
        if (Guid.TryParse(value, out var guid))
        {
            result = new ApprovalLimitId(guid);
            return true;
        }

        result = Empty;
        return false;
    }

    public override string ToString() => Value.ToString();
}

/// <summary>
/// Freigabegrenze (Maske «Benutzerautorisierung»): bis zu welchem Betrag ein Benutzer in einem
/// Modul für einen Bereich freigeben darf.
/// </summary>
/// <remarks>
/// <para>
/// Altsystem: <c>tblUserAuditRole</c> (<c>intSchemaTableID</c>, <c>intUserID</c>,
/// <c>intCompDepID</c>, <c>decAmount decimal(18,2)</c>, <c>strDescription</c>).
/// </para>
/// <para>
/// <b>Regel des Altsystems</b>, die das Offertmodul nachbauen muss:
/// </para>
/// <list type="number">
/// <item>
/// Beim Laden einer Offerte liest die Maske die Zeilen des angemeldeten Benutzers für das
/// Modul 78 und den Bereich der Offerte (<c>Quotation.resolved.xml:650-657</c>, <c>:887-894</c>,
/// <c>:928-935</c>). Die Prozedur vergleicht den Bereich auf Gleichheit
/// (<c>usp_COMM_GetUserAuditRole.sql:50</c>): es gibt keinen Eintrag «alle Bereiche». Eine
/// Zeile mit Bereich 0 passt nur zu einer Offerte ohne Bereich.
/// </item>
/// <item>
/// Je Verkehrsträger der Offerte (<c>tblQuotationCarrier</c>) ist das Kennzeichen «genehmigt»
/// (<c>IsApproved</c>) nur dann änderbar, wenn es eine solche Zeile gibt und
/// <c>decAmountSell</c> des Verkehrsträgers kleiner oder gleich <c>decAmount</c> ist
/// (<c>xsCalculationManager.cs:157-173</c>, Vergleich <c>&lt;=</c> in Zeile 165).
/// <c>decAmountSell</c> ist der Verkaufsbetrag der Kalkulation in der Firmenwährung
/// (Spalte «Gesamt CHF», <c>Quotation.resolved.xml:2298</c>), die Summe aller
/// Kalkulationszeilen ausser «Total» (<c>xsCalculationManager.cs:1252-1313</c>); ein
/// Mehrwertsteuer-Betrag ist darin nicht enthalten.
/// </item>
/// <item>
/// Ohne Zeile ist «genehmigt» gesperrt (<c>xsCalculationManager.cs:161-163</c>): wer keine
/// Grenze hat, gibt nichts frei, auch keinen Betrag 0.
/// </item>
/// <item>
/// Gab es mehrere passende Zeilen, galt die erste der Abfrage; sie ist nicht sortiert
/// (<c>usp_COMM_GetUserAuditRole.sql:35-52</c>). Hier kann es nur eine geben.
/// </item>
/// </list>
/// <para>
/// Je Firma gibt es unter den nicht gelöschten Zeilen höchstens eine je Modul, Benutzer und
/// Bereich. Modul, Benutzer und Bereich stehen nach dem Anlegen fest; geändert werden Betrag
/// und Beschreibung. Wer eine andere Zuordnung braucht, löscht die Zeile und legt eine neue an.
/// </para>
/// </remarks>
public sealed class ApprovalLimit : AuditableEntity<ApprovalLimitId>
{
    /// <summary>Nachkommastellen des Betrags (Altsystem: <c>decimal(18,2)</c>).</summary>
    public const int AmountDecimals = 2;

    /// <summary>Stellen des Betrags insgesamt (Altsystem: <c>decimal(18,2)</c>).</summary>
    public const int AmountPrecision = 18;

    /// <summary>Grösster Betrag, den die Spalte aufnimmt.</summary>
    public const decimal AmountMax = 9_999_999_999_999_999.99m;

    public const int DescriptionMaxLength = 200;

    /// <summary>Name der Regel «der Betrag ist nicht negativ, höchstens <see cref="AmountMax"/> und hat höchstens zwei Nachkommastellen».</summary>
    public const string AmountRule = "systemadmin.approvallimit.amount";

    /// <summary>Name der Regel «das Modul ist bekannt».</summary>
    public const string ModuleRule = "systemadmin.approvallimit.module";

    /// <summary>Name der Regel «die Beschreibung ist nicht zu lang».</summary>
    public const string DescriptionRule = "systemadmin.approvallimit.description";

    public const string AmountNegativeMessage = "Der Betrag darf nicht negativ sein.";

    public const string AmountTooLargeMessage = "Der Betrag ist zu gross.";

    public const string AmountDecimalsMessage = "Der Betrag darf höchstens zwei Nachkommastellen haben.";

    public const string ModuleUnknownMessage = "Das Modul ist nicht bekannt.";

    public static readonly string DescriptionTooLongMessage =
        $"Die Beschreibung darf höchstens {DescriptionMaxLength} Zeichen lang sein.";

    private ApprovalLimit(ApprovalLimitId id)
        : base(id)
    {
    }

    private ApprovalLimit()
    {
    }

    /// <summary>Modul, in dem die Grenze gilt (Altsystem: <c>intSchemaTableID</c>).</summary>
    public ApprovalModule Module { get; private set; }

    /// <summary>Benutzer, der bis zum Betrag freigeben darf (Altsystem: <c>intUserID</c>).</summary>
    public UserId UserId { get; private set; }

    /// <summary>
    /// Bereich, für dessen Belege die Grenze gilt (Altsystem: <c>intCompDepID</c>).
    /// <c>null</c> heisst «ohne Bereich» und passt nur zu Belegen, die selbst keinen Bereich
    /// tragen (Altsystem: 0); es heisst nicht «alle Bereiche».
    /// </summary>
    public DepartmentId? DepartmentId { get; private set; }

    /// <summary>Betrag in der Firmenwährung, bis zu dem (einschliesslich) freigegeben werden darf (Altsystem: <c>decAmount</c>).</summary>
    public decimal Amount { get; private set; }

    /// <summary>Freie Beschreibung (Altsystem: <c>strDescription</c>); darf leer sein.</summary>
    public string Description { get; private set; } = string.Empty;

    /// <summary>Schlüssel im Altsystem (<c>tblUserAuditRole.intUserAuditRoleID</c>), nur für migrierte Zeilen.</summary>
    public int? LegacyId { get; private set; }

    public static ApprovalLimit Create(
        ApprovalLimitId id,
        ApprovalModule module,
        UserId userId,
        DepartmentId? departmentId,
        decimal amount,
        string? description,
        int? legacyId = null)
    {
        if (id.IsEmpty)
        {
            throw new ArgumentException("Die Id der Freigabegrenze darf nicht leer sein.", nameof(id));
        }

        if (userId.IsEmpty)
        {
            throw new ArgumentException("Der Benutzer der Freigabegrenze fehlt.", nameof(userId));
        }

        if (departmentId is { IsEmpty: true })
        {
            throw new ArgumentException("Der Bereich der Freigabegrenze ist leer; «ohne Bereich» wird als null angegeben.", nameof(departmentId));
        }

        if (!ApprovalModules.IsDefined(module))
        {
            throw new BusinessRuleViolationException(ModuleRule, ModuleUnknownMessage);
        }

        var limit = new ApprovalLimit(id)
        {
            Module = module,
            UserId = userId,
            DepartmentId = departmentId,
            LegacyId = legacyId,
        };
        limit.Change(amount, description);
        return limit;
    }

    /// <summary>Ändert Betrag und Beschreibung. Modul, Benutzer und Bereich stehen fest.</summary>
    public void Change(decimal amount, string? description)
    {
        EnsureAmount(amount);

        var text = (description ?? string.Empty).Trim();
        if (text.Length > DescriptionMaxLength)
        {
            throw new BusinessRuleViolationException(DescriptionRule, DescriptionTooLongMessage);
        }

        Amount = amount;
        Description = text;
    }

    /// <summary>
    /// Der Betrag eines Belegs liegt innerhalb der Grenze: kleiner oder gleich
    /// (Altsystem: <c>xsCalculationManager.cs:165</c>).
    /// </summary>
    public bool Allows(decimal documentAmount) => Allows(Amount, documentAmount);

    /// <summary>Der Vergleich der Freigabe: Belegbetrag kleiner oder gleich der Grenze.</summary>
    public static bool Allows(decimal limit, decimal documentAmount) => documentAmount <= limit;

    /// <summary>Grund, aus dem der Betrag nicht zulässig ist, oder <c>null</c>.</summary>
    public static string? CheckAmount(decimal amount)
    {
        if (amount < 0)
        {
            return AmountNegativeMessage;
        }

        if (amount > AmountMax)
        {
            return AmountTooLargeMessage;
        }

        return decimal.Round(amount, AmountDecimals) == amount ? null : AmountDecimalsMessage;
    }

    private static void EnsureAmount(decimal amount)
    {
        if (CheckAmount(amount) is { } message)
        {
            throw new BusinessRuleViolationException(AmountRule, message);
        }
    }
}
