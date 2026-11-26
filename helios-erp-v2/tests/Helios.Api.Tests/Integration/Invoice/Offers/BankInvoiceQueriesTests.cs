using FluentAssertions;
using Helios.Modules.Finance.Application.Banks;
using Helios.Modules.Finance.Domain.Banks;
using Helios.Modules.Finance.Domain.Currencies;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Abstractions;
using NSubstitute;

namespace Helios.Api.Tests.Integration.Invoice.Offers;

/// <summary>
/// Angebote der Finanzen an die Rechnung (Entwurf Rechnung 6.3, VR-1; Reg. C-012): die Bank, die eine
/// Rechnung vorschlägt, das Kennzeichen «Vorgabe für Rechnungen» (höchstens eine Bank je Währung) und
/// die Kontoangaben für Zahlteil und Druck. Belegt die Berichtigung F-16: Das Original nahm ohne
/// Sortierung und ohne Löschfilter die erste Bank mit der Währung des Kunden. Alle Banken sind erfunden
/// und tragen keine Kontoangaben.
/// </summary>
public sealed class BankInvoiceQueriesTests
{
    private static readonly CurrencyDefinitionId Chf = CurrencyDefinitionId.From(Guid.Parse("0f3c2a61-8d1e-4b7a-9c55-1a2b3c4d7501"));
    private static readonly CurrencyDefinitionId Eur = CurrencyDefinitionId.From(Guid.Parse("0f3c2a61-8d1e-4b7a-9c55-1a2b3c4d7502"));

    private readonly List<Bank> _banks = [];
    private readonly IBankRepository _repository = Substitute.For<IBankRepository>();
    private readonly ICurrencyDefinitionRepository _currencies = Substitute.For<ICurrencyDefinitionRepository>();

    public BankInvoiceQueriesTests()
    {
        _repository.ListAsync(Arg.Any<CancellationToken>()).Returns(_ => Task.FromResult<IReadOnlyList<Bank>>(_banks.ToList()));
        _repository.GetByIdAsync(Arg.Any<BankId>(), Arg.Any<CancellationToken>())
            .Returns(call => Task.FromResult(_banks.FirstOrDefault(bank => bank.Id == call.Arg<BankId>())));
        _currencies.ExistsAsync(Arg.Any<CurrencyDefinitionId>(), Arg.Any<CancellationToken>()).Returns(true);
    }

    private static ICurrentUser User(bool authenticated = true, params string[] permissions)
    {
        var user = Substitute.For<ICurrentUser>();
        user.IsAuthenticated.Returns(authenticated);
        user.HasPermission(Arg.Any<string>()).Returns(call => permissions.Contains(call.Arg<string>()));
        return user;
    }

    private Bank AddBank(string name, CurrencyDefinitionId? currency, bool isInvoiceDefault = false)
    {
        var bank = Bank.Create(BankId.New(), new BankDetails { Name = name, City = "Musterstadt", CurrencyId = currency });
        bank.SetInvoiceDefault(isInvoiceDefault);
        _banks.Add(bank);
        return bank;
    }

    private Task<FluentResults.Result<Guid?>> Proposal(CurrencyDefinitionId? currency, ICurrentUser? user = null) =>
        new GetInvoiceBankHandler(_repository, user ?? User()).Handle(new GetInvoiceBank(currency?.Value), CancellationToken.None);

    // ---- Vorschlag der Bank (R-06) -----------------------------------------------------------

    [Fact]
    public async Task Die_Vorgabe_mit_der_Waehrung_der_Rechnung_geht_der_Vorgabe_ohne_Waehrung_vor_F_16()
    {
        AddBank("A Bank in Euro ohne Kennzeichen", Eur);
        var withoutCurrency = AddBank("B Bank ohne Währung", null, isInvoiceDefault: true);
        var euro = AddBank("C Bank in Euro", Eur, isInvoiceDefault: true);
        AddBank("D Bank in Franken", Chf, isInvoiceDefault: true);

        (await Proposal(Eur)).Value.Should().Be(euro.Id.Value, "nicht die erste Bank der Währung, sondern die bezeichnete");
        (await Proposal(null)).Value.Should().Be(withoutCurrency.Id.Value, "ohne Währung zählen nur Banken ohne Währung");
    }

    [Fact]
    public async Task Ohne_Vorgabe_der_Waehrung_gilt_die_Vorgabe_ohne_Waehrung()
    {
        var withoutCurrency = AddBank("Bank ohne Währung", null, isInvoiceDefault: true);
        AddBank("Bank in Franken", Chf, isInvoiceDefault: true);

        (await Proposal(Eur)).Value.Should().Be(withoutCurrency.Id.Value, "eine Bank in Franken ist für eine Rechnung in Euro nicht wählbar");
    }

    [Fact]
    public async Task Ohne_Kennzeichen_gilt_nur_die_einzige_waehlbare_Bank_sonst_waehlt_der_Benutzer()
    {
        var only = AddBank("Bank in Euro", Eur);
        AddBank("Bank in Franken", Chf);

        (await Proposal(Eur)).Value.Should().Be(only.Id.Value);

        AddBank("Zweite Bank ohne Währung", null);

        (await Proposal(Eur)).Value.Should().BeNull("zwei wählbare Banken ohne Kennzeichen: kein Vorschlag");
        (await Proposal(Chf)).Value.Should().BeNull();
    }

    [Fact]
    public async Task Ohne_Banken_kein_Vorschlag_ohne_Anmeldung_abgelehnt()
    {
        (await Proposal(Chf)).Value.Should().BeNull();
        (await Proposal(Chf, User(authenticated: false))).HasError<UnauthorizedError>().Should().BeTrue();
    }

    // ---- Kennzeichen «Vorgabe für Rechnungen» ------------------------------------------------

    [Fact]
    public async Task Je_Waehrung_traegt_hoechstens_eine_Bank_das_Kennzeichen()
    {
        var oldEuro = AddBank("Alte Vorgabe Euro", Eur, isInvoiceDefault: true);
        var franc = AddBank("Vorgabe Franken", Chf, isInvoiceDefault: true);
        var editor = User(true, BankPermissions.View, BankPermissions.Edit);
        _repository.When(repository => repository.AddAsync(Arg.Any<Bank>(), Arg.Any<CancellationToken>()))
            .Do(call => _banks.Add(call.Arg<Bank>()));

        var created = await new CreateBankHandler(_repository, _currencies, editor).Handle(
            new CreateBank(new BankInput { Name = "Neue Vorgabe Euro", CurrencyId = Eur.Value, IsInvoiceDefault = true }),
            CancellationToken.None);

        created.IsSuccess.Should().BeTrue();
        _banks.Single(bank => bank.Id.Value == created.Value).IsInvoiceDefault.Should().BeTrue();
        oldEuro.IsInvoiceDefault.Should().BeFalse("dieselbe Währung: die alte Vorgabe verliert das Kennzeichen");
        franc.IsInvoiceDefault.Should().BeTrue("eine andere Währung bleibt unberührt");
        _repository.Received(1).Update(oldEuro);

        var cleared = await new UpdateBankHandler(_repository, _currencies, editor).Handle(
            new UpdateBank(franc.Id.Value, franc.Version, new BankInput { Name = "Vorgabe Franken", CurrencyId = Chf.Value }),
            CancellationToken.None);

        cleared.IsSuccess.Should().BeTrue();
        franc.IsInvoiceDefault.Should().BeFalse("ohne Kennzeichen gespeichert");
    }

    // ---- Kontoangaben für Zahlteil und Druck -------------------------------------------------

    [Fact]
    public async Task Kontoangaben_nur_mit_Anmeldung_unbekannte_Bank_nicht_gefunden_Textform_ohne_Konto()
    {
        var bank = AddBank("Beispielbank", null, isInvoiceDefault: true);
        var handler = new GetBankPaymentProfileHandler(_repository, _currencies, User());

        var profile = await handler.Handle(new GetBankPaymentProfile(bank.Id.Value), CancellationToken.None);
        var unknown = await handler.Handle(new GetBankPaymentProfile(Guid.NewGuid()), CancellationToken.None);
        var empty = await handler.Handle(new GetBankPaymentProfile(Guid.Empty), CancellationToken.None);
        var anonymous = await new GetBankPaymentProfileHandler(_repository, _currencies, User(authenticated: false))
            .Handle(new GetBankPaymentProfile(bank.Id.Value), CancellationToken.None);

        profile.Value.Should().BeEquivalentTo(new { Id = bank.Id.Value, Name = "Beispielbank", CurrencyId = (Guid?)null, CurrencyIsoCode = "", IsInvoiceDefault = true, IsDeleted = false });
        profile.Value.ToString().Should().Contain("Beispielbank").And.NotContain(nameof(BankPaymentProfileDto.Iban));
        unknown.HasError<NotFoundError>().Should().BeTrue();
        empty.HasError<NotFoundError>().Should().BeTrue();
        anonymous.HasError<UnauthorizedError>().Should().BeTrue();
    }
}
