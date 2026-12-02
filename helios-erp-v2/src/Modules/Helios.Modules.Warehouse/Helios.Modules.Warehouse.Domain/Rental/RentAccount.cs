using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Warehouse.Domain.Rental;

/// <summary>
/// Mietkonto eines Kunden (Tabelle <c>warehouse.rent_accounts</c>; Altsystem <c>tblCustRentAccount</c>;
/// Entwurf Mietkonto 3.1). Je Kunde und Art gibt es genau ein nicht gelöschtes Konto: Art 1 «Miete»
/// führt das Mietkonto, Art 2 «Kundenlager» die Lagermiete. Die Positionen sind ein eigenes Aggregat
/// (<see cref="RentAccountLine"/>).
/// </summary>
/// <remarks>
/// Nicht übernommen: Versicherung, Kommission, Prozentsatz und Verantwortlich (W-Mk-03).
/// </remarks>
public sealed class RentAccount : AuditableEntity<RentAccountId>
{
    private RentAccount(RentAccountId id)
        : base(id)
    {
    }

    private RentAccount()
    {
    }

    /// <summary>Kunde (nur Id, V M-1).</summary>
    public Guid CustomerId { get; private set; }

    public RentAccountKind Kind { get; private set; }

    /// <summary>Bereich bei der Anlage (nur Anzeige).</summary>
    public Guid? DepartmentId { get; private set; }

    /// <summary>Schlüssel im Altsystem (<c>intRentAccountID</c>).</summary>
    public int? LegacyId { get; private set; }

    /// <summary>Legt das Konto eines Kunden an (R-02, R-KL-11).</summary>
    /// <param name="customerId">Kunde.</param>
    /// <param name="kind">Art des Kontos.</param>
    /// <param name="departmentId">Bereich bei der Anlage; leer erlaubt.</param>
    public static RentAccount Create(Guid customerId, RentAccountKind kind, Guid? departmentId)
    {
        if (!Enum.IsDefined(kind))
        {
            throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unbekannte Art des Mietkontos.");
        }

        return new RentAccount(RentAccountId.New())
        {
            CustomerId = RentalValues.RequiredId(customerId, "customer", "Der Kunde"),
            Kind = kind,
            DepartmentId = RentalValues.OptionalId(departmentId),
        };
    }

    /// <summary>Übernimmt ein Konto aus dem Altsystem (Entwurf 7.4).</summary>
    /// <param name="legacyId">Schlüssel im Altsystem, grösser als 0.</param>
    public static RentAccount ImportLegacy(int legacyId, Guid customerId, RentAccountKind kind, Guid? departmentId)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(legacyId);
        var account = Create(customerId, kind, departmentId);
        account.LegacyId = legacyId;
        return account;
    }
}
