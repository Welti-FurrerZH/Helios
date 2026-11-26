using FluentAssertions;
using Helios.Modules.Customer.Domain.Customers;
using Helios.Modules.Customer.Domain.Groups;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Customer.Tests.Customers;

public sealed class CustomerEntryTests
{
    private static readonly Guid Address = Guid.NewGuid();
    private static readonly Guid OtherAddress = Guid.NewGuid();

    private static CustomerEntry NewCustomer(CustomerData? data = null, int number = 1042) =>
        CustomerEntry.Create(CustomerEntryId.New(), number, data ?? new CustomerData());

    [Fact]
    public void Create_uebernimmt_die_Vorgaben_des_Altsystems()
    {
        var customer = NewCustomer();

        customer.Number.Should().Be(1042);
        customer.IsActive.Should().BeTrue();
        customer.IsBlocked.Should().BeFalse();
        customer.AccountProposalNumber.Should().Be(CustomerEntry.DefaultAccountProposal);
        customer.WarehouseInvoicingPeriod.Should().Be(30);
        customer.RentalInvoicingPeriod.Should().Be(30);
        customer.DiscountPercent.Should().Be(0m);
        customer.AddressId.Should().BeNull();
        customer.Name.Should().BeEmpty();
        customer.Remarks.Should().BeEmpty();
        customer.CostCenter.Should().BeEmpty();
        customer.LicenseTypeNumbers.Should().BeEmpty();
        customer.LegacyId.Should().BeNull();
        customer.IsDeleted.Should().BeFalse();
    }

    [Fact]
    public void Create_uebernimmt_alle_Angaben()
    {
        var group = CustomerGroupId.New();
        var invoiceAddress = Guid.NewGuid();
        var currency = Guid.NewGuid();
        var secondCurrency = Guid.NewGuid();
        var bank = Guid.NewGuid();
        var department = Guid.NewGuid();

        var customer = CustomerEntry.Create(
            CustomerEntryId.New(),
            7,
            new CustomerData
            {
                InvoiceAddressId = invoiceAddress,
                GroupId = group,
                Priority = 3,
                TypeNumber = 2,
                CurrencyId = currency,
                SecondCurrencyId = secondCurrency,
                BankId = bank,
                PriceListLegacyId = 12,
                AccountProposalNumber = CustomerEntry.AccountProposalByDepartment,
                DepartmentId = department,
                PaymentTermNumber = 30,
                DiscountPercent = 12.5m,
                WarehouseInvoicingPeriod = 14,
                RentalInvoicingPeriod = 7,
                IsActive = false,
                InactiveFrom = new DateOnly(2026, 3, 31),
                IsBlocked = true,
                Remarks = "  Zeile 1\r\nZeile 2  ",
                CostCenter = " 4711 ",
                LicenseTypeNumbers = [5, 2, 5],
            },
            legacyId: 99);

        customer.Number.Should().Be(7);
        customer.InvoiceAddressId.Should().Be(invoiceAddress);
        customer.GroupId.Should().Be(group);
        customer.Priority.Should().Be(3);
        customer.TypeNumber.Should().Be(2);
        customer.CurrencyId.Should().Be(currency);
        customer.SecondCurrencyId.Should().Be(secondCurrency);
        customer.BankId.Should().Be(bank);
        customer.PriceListLegacyId.Should().Be(12);
        customer.AccountProposalNumber.Should().Be(20);
        customer.DepartmentId.Should().Be(department);
        customer.PaymentTermNumber.Should().Be(30);
        customer.DiscountPercent.Should().Be(12.5m);
        customer.WarehouseInvoicingPeriod.Should().Be(14);
        customer.RentalInvoicingPeriod.Should().Be(7);
        customer.IsActive.Should().BeFalse();
        customer.InactiveFrom.Should().Be(new DateOnly(2026, 3, 31));
        customer.IsBlocked.Should().BeTrue();
        customer.Remarks.Should().Be("Zeile 1\nZeile 2", "Zeilenenden werden vereinheitlicht, der Rand entfällt");
        customer.CostCenter.Should().Be("4711");
        customer.LicenseTypeNumbers.Should().Equal(2, 5);
        customer.LegacyId.Should().Be(99);
    }

    [Fact]
    public void Liefer_und_Abholadresse_sind_ohne_Angabe_leer_und_bleiben_in_ToData_erhalten()
    {
        var delivery = Guid.NewGuid();
        var pickup = Guid.NewGuid();

        var without = NewCustomer();
        var with = NewCustomer(new CustomerData { DeliveryAddressId = delivery, PickupAddressId = pickup });
        var copy = NewCustomer(with.ToData());

        without.DeliveryAddressId.Should().BeNull();
        without.PickupAddressId.Should().BeNull();
        with.DeliveryAddressId.Should().Be(delivery);
        with.PickupAddressId.Should().Be(pickup);
        copy.DeliveryAddressId.Should().Be(delivery);
        copy.PickupAddressId.Should().Be(pickup);
    }

    [Fact]
    public void Create_verlangt_eine_Id()
    {
        var act = () => CustomerEntry.Create(CustomerEntryId.Empty, 1, new CustomerData());

        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Create_lehnt_negative_Kundennummer_ab()
    {
        var act = () => NewCustomer(number: -1);

        act.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("customer.customer.number_negative");
    }

    [Fact]
    public void Create_erlaubt_Kundennummer_0_fuer_Altdaten()
    {
        NewCustomer(number: 0).Number.Should().Be(0);
    }

    private static readonly (CustomerData Data, string Rule)[] InvalidData =
    [
        // Jede Zeile verletzt genau eine Regel.
        (new CustomerData { Priority = -1 }, "customer.customer.priority_negative"),
        (new CustomerData { TypeNumber = -1 }, "customer.customer.type_negative"),
        (new CustomerData { AccountProposalNumber = -1 }, "customer.customer.account_proposal_negative"),
        (new CustomerData { PaymentTermNumber = -1 }, "customer.customer.payment_term_negative"),
        (new CustomerData { WarehouseInvoicingPeriod = -1 }, "customer.customer.warehouse_period_negative"),
        (new CustomerData { RentalInvoicingPeriod = -1 }, "customer.customer.rental_period_negative"),
        (new CustomerData { DiscountPercent = -0.01m }, "customer.customer.discount_out_of_range"),
        (new CustomerData { DiscountPercent = 100.01m }, "customer.customer.discount_out_of_range"),
        (new CustomerData { DiscountPercent = 1.005m }, "customer.customer.discount_precision"),
        (new CustomerData { PriceListLegacyId = 0 }, "customer.customer.price_list_invalid"),
        (new CustomerData { InvoiceAddressId = Guid.Empty }, "customer.customer.invoice_address_empty"),
        (new CustomerData { DeliveryAddressId = Guid.Empty }, "customer.customer.delivery_address_empty"),
        (new CustomerData { PickupAddressId = Guid.Empty }, "customer.customer.pickup_address_empty"),
        (new CustomerData { GroupId = CustomerGroupId.Empty }, "customer.customer.group_empty"),
        (new CustomerData { CurrencyId = Guid.Empty }, "customer.customer.currency_empty"),
        (new CustomerData { SecondCurrencyId = Guid.Empty }, "customer.customer.second_currency_empty"),
        (new CustomerData { BankId = Guid.Empty }, "customer.customer.bank_empty"),
        (new CustomerData { DepartmentId = Guid.Empty }, "customer.customer.department_empty"),
        (new CustomerData { LicenseTypeNumbers = [3, 0] }, "customer.customer.license_invalid"),
        (new CustomerData { Remarks = new string('x', CustomerEntry.RemarksMaxLength + 1) }, "customer.customer.remarks_too_long"),
        (new CustomerData { CostCenter = new string('x', CustomerEntry.CostCenterMaxLength + 1) }, "customer.customer.cost_center_too_long"),
    ];

    [Fact]
    public void Change_lehnt_ungueltige_Angaben_ab_und_laesst_den_Kunden_unveraendert()
    {
        foreach (var (invalid, rule) in InvalidData)
        {
            var customer = NewCustomer(new CustomerData { Priority = 4, Remarks = "bleibt" });

            var act = () => customer.Change(invalid);

            act.Should().Throw<BusinessRuleViolationException>(rule).Which.Rule.Should().Be(rule);
            customer.Priority.Should().Be(4, rule);
            customer.Remarks.Should().Be("bleibt", rule);
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(100)]
    [InlineData(12.25)]
    public void Change_erlaubt_Rabatt_von_0_bis_100_mit_zwei_Stellen(double discount)
    {
        var customer = NewCustomer();

        customer.Change(new CustomerData { DiscountPercent = (decimal)discount });

        customer.DiscountPercent.Should().Be((decimal)discount);
    }

    [Fact]
    public void Change_laesst_Kundennummer_und_Adresse_stehen()
    {
        var customer = NewCustomer();
        customer.AssignAddress(Address, "Muster Hans", 815);

        customer.Change(new CustomerData { Priority = 2 });

        customer.Number.Should().Be(1042);
        customer.AddressId.Should().Be(Address);
        customer.Name.Should().Be("Muster Hans");
        customer.AddressNumber.Should().Be(815);
    }

    [Fact]
    public void ToData_gibt_den_jetzigen_Stand_zurueck()
    {
        var data = new CustomerData
        {
            Priority = 2,
            TypeNumber = 1,
            DiscountPercent = 5m,
            IsBlocked = true,
            Remarks = "Hinweis",
            LicenseTypeNumbers = [1, 4],
        };
        var customer = NewCustomer(data);

        var copy = NewCustomer(customer.ToData());

        copy.Priority.Should().Be(2);
        copy.TypeNumber.Should().Be(1);
        copy.DiscountPercent.Should().Be(5m);
        copy.IsBlocked.Should().BeTrue();
        copy.Remarks.Should().Be("Hinweis");
        copy.LicenseTypeNumbers.Should().Equal(1, 4);
    }

    // ---- Kundenadresse ----------------------------------------------------

    [Fact]
    public void AssignAddress_ordnet_die_Adresse_zu_und_bringt_den_Namen_auf_eine_Zeile()
    {
        var customer = NewCustomer();

        customer.AssignAddress(Address, "  Muster AG\r\n  Zürich ", 815);

        customer.AddressId.Should().Be(Address);
        customer.Name.Should().Be("Muster AG Zürich");
        customer.AddressNumber.Should().Be(815);
    }

    [Fact]
    public void AssignAddress_erneuert_die_Kopie_bei_derselben_Adresse()
    {
        var customer = NewCustomer();
        customer.AssignAddress(Address, "Muster AG", 815);

        customer.AssignAddress(Address, "Muster Holding AG", 816);

        customer.Name.Should().Be("Muster Holding AG");
        customer.AddressNumber.Should().Be(816);
    }

    [Fact]
    public void AssignAddress_lehnt_eine_andere_Adresse_ab()
    {
        var customer = NewCustomer();
        customer.AssignAddress(Address, "Muster AG", 815);

        var act = () => customer.AssignAddress(OtherAddress, "Andere AG", 900);

        act.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("customer.customer.address_fixed");
        customer.AddressId.Should().Be(Address);
        customer.Name.Should().Be("Muster AG");
    }

    [Fact]
    public void AssignAddress_lehnt_leere_Id_negative_Nummer_und_zu_langen_Namen_ab()
    {
        var customer = NewCustomer();

        var emptyId = () => customer.AssignAddress(Guid.Empty, "Muster AG", 1);
        var negativeNumber = () => customer.AssignAddress(Address, "Muster AG", -1);
        var longName = () => customer.AssignAddress(Address, new string('x', CustomerEntry.NameMaxLength + 1), 1);

        emptyId.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("customer.customer.address_empty");
        negativeNumber.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("customer.customer.address_number_negative");
        longName.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("customer.customer.name_too_long");
        customer.AddressId.Should().BeNull();
    }
}
