using FluentAssertions;
using Helios.Modules.Finance.Domain.LedgerAccounts;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Finance.Tests.LedgerAccounts;

public sealed class LedgerAccountTests
{
    private static readonly Guid Transport = Guid.Parse("0197a000-0000-7000-8000-000000000001");

    private static LedgerAccount Revenue() =>
        LedgerAccount.Create(LedgerAccountId.New(), "3400", "Ertrag Transporte", 1, Transport);

    [Fact]
    public void Create_normalisiert_Eingaben_und_uebernimmt_alle_Angaben()
    {
        var account = LedgerAccount.Create(
            LedgerAccountId.New(), "  3400 ", "  Ertrag\r\n  Transporte ", 1, Transport, legacyId: 42);

        account.AccountNumber.Should().Be("3400");
        account.Description.Should().Be("Ertrag Transporte", "Zeilenumbrüche und mehrfacher Leerraum werden zu einem Leerzeichen");
        account.TypeNumber.Should().Be(1);
        account.DepartmentId.Should().Be(Transport);
        account.LegacyId.Should().Be(42);
        account.IsDeleted.Should().BeFalse();
    }

    [Fact]
    public void Create_ohne_Bereich_Typ_und_Altschluessel()
    {
        var account = LedgerAccount.Create(LedgerAccountId.New(), "3400", null, LedgerAccount.NoType, null);

        account.Description.Should().BeEmpty();
        account.TypeNumber.Should().Be(0);
        account.DepartmentId.Should().BeNull();
        account.LegacyId.Should().BeNull();
    }

    [Fact]
    public void Create_verlangt_eine_Id()
    {
        var act = () => LedgerAccount.Create(LedgerAccountId.Empty, "3400", "Ertrag", 1, null);

        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Create_erlaubt_leere_Kontonummer_fuer_migrierte_Altdaten()
    {
        var account = LedgerAccount.Create(LedgerAccountId.New(), "   ", "Ohne Nummer", 1, null, legacyId: 7);

        account.AccountNumber.Should().BeEmpty();
    }

    [Fact]
    public void Change_ersetzt_alle_Angaben()
    {
        var account = Revenue();
        var other = Guid.Parse("0197a000-0000-7000-8000-000000000002");

        account.Change("6200", "Fahrzeugaufwand", 2, other);

        account.AccountNumber.Should().Be("6200");
        account.Description.Should().Be("Fahrzeugaufwand");
        account.TypeNumber.Should().Be(2);
        account.DepartmentId.Should().Be(other);
    }

    [Fact]
    public void Change_kann_den_Bereich_entfernen()
    {
        var account = Revenue();

        account.Change("3400", "Ertrag Transporte", 1, null);

        account.DepartmentId.Should().BeNull();
    }

    [Fact]
    public void Change_lehnt_negativen_Typ_ab()
    {
        var account = Revenue();

        var act = () => account.Change("3400", "Ertrag", -1, Transport);

        act.Should().Throw<BusinessRuleViolationException>()
            .Which.Rule.Should().Be("finance.ledgeraccount.type_negative");
    }

    [Fact]
    public void Change_lehnt_leere_Bereichs_Id_ab()
    {
        var account = Revenue();

        var act = () => account.Change("3400", "Ertrag", 1, Guid.Empty);

        act.Should().Throw<BusinessRuleViolationException>()
            .Which.Rule.Should().Be("finance.ledgeraccount.department_empty");
    }

    [Fact]
    public void Change_lehnt_zu_lange_Kontonummer_ab()
    {
        var account = Revenue();

        var act = () => account.Change(new string('1', LedgerAccount.AccountNumberMaxLength + 1), "Ertrag", 1, Transport);

        act.Should().Throw<BusinessRuleViolationException>()
            .Which.Rule.Should().Be("finance.ledgeraccount.account_number_too_long");
    }

    [Fact]
    public void Change_lehnt_zu_lange_Beschreibung_ab()
    {
        var account = Revenue();

        var act = () => account.Change("3400", new string('x', LedgerAccount.DescriptionMaxLength + 1), 1, Transport);

        act.Should().Throw<BusinessRuleViolationException>()
            .Which.Rule.Should().Be("finance.ledgeraccount.description_too_long");
    }

    [Fact]
    public void Change_laesst_das_Konto_bei_einem_Fehler_unveraendert()
    {
        var account = Revenue();

        var act = () => account.Change("6200", "Fahrzeugaufwand", -1, null);

        act.Should().Throw<BusinessRuleViolationException>();
        account.AccountNumber.Should().Be("3400");
        account.Description.Should().Be("Ertrag Transporte");
        account.TypeNumber.Should().Be(1);
        account.DepartmentId.Should().Be(Transport);
    }

    [Fact]
    public void Kontonummer_darf_genau_die_Hoechstlaenge_haben()
    {
        var number = new string('9', LedgerAccount.AccountNumberMaxLength);

        var account = LedgerAccount.Create(LedgerAccountId.New(), number, null, 1, null);

        account.AccountNumber.Should().Be(number);
    }
}
