using Helios.Modules.Item.Domain.Items;
using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Item.Domain.Prices;

/// <summary>
/// Preisliste (Altsystem: Zeile in <c>tblItemPrice</c> mit <c>intParentID = -1</c>, Maske
/// «Artikelpreise», Knoten «Artikel-Preislisten»).
/// </summary>
/// <remarks>
/// <para>
/// Auf eine Preisliste verweisen im Altsystem Offerte und Auftrag (<c>intPriceID</c>), der Kunde
/// (<c>tblCustomer.intPriceID</c>), der Bereich (<c>tblCompanyDepartment.intPriceID</c>) und die
/// Firma (<c>tblCompany.intPriceID</c>, die Standardpreisliste). Die Preise selbst hängen nicht an
/// der Liste, sondern an ihren Gültigkeitsperioden (<see cref="PriceListPeriod"/>).
/// </para>
/// <para>
/// Die Bezeichnung liegt im Altsystem als mehrsprachiger Text in <c>tblTextDetail</c>
/// (<c>intText1_tx_key</c>); hier ist sie ein einsprachiges Feld.
/// </para>
/// </remarks>
public sealed class PriceList : AuditableEntity<PriceListId>
{
    public const int NameMaxLength = 200;

    private PriceList(PriceListId id)
        : base(id)
    {
        Name = string.Empty;
    }

    private PriceList()
    {
        Name = string.Empty;
    }

    /// <summary>Bezeichnung (Altsystem: <c>strItemPriceDescr</c>). Nur bei migrierten Altdaten leer.</summary>
    public string Name { get; private set; }

    /// <summary>
    /// Bereich, dem die Liste zugeordnet ist (Altsystem: <c>intCompDepID</c>); Id aus der
    /// Systemverwaltung. Ohne Bereich gilt die Liste für alle Bereiche: Offerte und Auftrag
    /// bieten die Listen ohne Bereich und jene des Bereichs des Belegs an.
    /// </summary>
    public Guid? DepartmentId { get; private set; }

    /// <summary>Schlüssel im Altsystem (<c>tblItemPrice.intPriceID</c>), nur für migrierte Zeilen.</summary>
    public int? LegacyId { get; private set; }

    public static PriceList Create(PriceListId id, string? name, Guid? departmentId, int? legacyId = null)
    {
        if (id.IsEmpty)
        {
            throw new ArgumentException("Die Id der Preisliste darf nicht leer sein.", nameof(id));
        }

        var list = new PriceList(id) { LegacyId = legacyId };
        list.Change(name, departmentId);
        return list;
    }

    /// <summary>Ändert Bezeichnung und Bereich der Preisliste.</summary>
    public void Change(string? name, Guid? departmentId)
    {
        var newName = NormalizeName(name);
        if (newName.Length > NameMaxLength)
        {
            throw new BusinessRuleViolationException(
                "item.price_list.name_too_long",
                $"Die Bezeichnung darf höchstens {NameMaxLength} Zeichen lang sein.");
        }

        Name = newName;
        DepartmentId = departmentId is null || departmentId.Value == Guid.Empty ? null : departmentId;
    }

    /// <summary>Bringt eine Bezeichnung in die gespeicherte Form (wie beim Artikel).</summary>
    public static string NormalizeName(string? name) => ItemDefinition.NormalizeName(name);
}
