using FluentAssertions;
using FluentValidation;
using Helios.Shared.Application.Validation;

namespace Helios.Shared.Tests.Application.Validation;

public sealed class SwissValidatorsTests
{
    private sealed record Payment(string Iban, string Uid, string Reference, string AhvNumber, string PostalCode);

    private sealed class PaymentValidator : AbstractValidator<Payment>
    {
        public PaymentValidator()
        {
            RuleFor(payment => payment.Iban).MustBeValidIban();
            RuleFor(payment => payment.Uid).MustBeValidUid();
            RuleFor(payment => payment.Reference).MustBeValidEsrReference();
            RuleFor(payment => payment.AhvNumber).MustBeValidAhvNumber();
            RuleFor(payment => payment.PostalCode).MustBeValidSwissPostalCode();
        }
    }

    [Theory]
    [InlineData("CH9300762011623852957")]
    [InlineData("CH44 3199 9123 0008 8901 2")]
    [InlineData("CH5800791123000889012")]
    public void IsValidIban_WithValidSwissIban_ReturnsTrue(string iban)
    {
        SwissFormats.IsValidIban(iban).Should().BeTrue();
    }

    [Theory]
    [InlineData("CH9300762011623852958")]
    [InlineData("CH930076201162385295")]
    [InlineData("DE89370400440532013000")]
    [InlineData("")]
    [InlineData("CH93-0076-2011-6238-5295-!")]
    public void IsValidIban_WithInvalidIban_ReturnsFalse(string iban)
    {
        SwissFormats.IsValidIban(iban).Should().BeFalse();
    }

    [Fact]
    public void FormatIban_GroupsInBlocksOfFour()
    {
        SwissFormats.FormatIban("CH9300762011623852957")
            .Should()
            .Be("CH93 0076 2011 6238 5295 7");
    }

    [Theory]
    [InlineData("CHE-116.281.710")]
    [InlineData("CHE-123.456.788")]
    [InlineData("CHE100000006")]
    public void IsValidUid_WithValidUid_ReturnsTrue(string uid)
    {
        SwissFormats.IsValidUid(uid).Should().BeTrue();
    }

    [Theory]
    [InlineData("CHE-123.456.789")]
    [InlineData("CHE-116.281.711")]
    [InlineData("XYZ-123.456.788")]
    [InlineData("CHE-123.456.78")]
    [InlineData("")]
    public void IsValidUid_WithInvalidUid_ReturnsFalse(string uid)
    {
        SwissFormats.IsValidUid(uid).Should().BeFalse();
    }

    [Theory]
    [InlineData("210000000003139471430009017")]
    [InlineData("000000000000000000000000000")]
    [InlineData("000000000000000000000000011")]
    public void IsValidEsrReference_WithValidReference_ReturnsTrue(string reference)
    {
        SwissFormats.IsValidEsrReference(reference).Should().BeTrue();
    }

    [Theory]
    [InlineData("210000000003139471430009018")]
    [InlineData("21000000000313947143000901")]
    [InlineData("2100000000031394714300090170")]
    [InlineData("21000000000313947143000901A")]
    [InlineData("")]
    public void IsValidEsrReference_WithInvalidReference_ReturnsFalse(string reference)
    {
        SwissFormats.IsValidEsrReference(reference).Should().BeFalse();
    }

    [Fact]
    public void ComputeEsrCheckDigit_MatchesReferenceImplementation()
    {
        SwissFormats.ComputeEsrCheckDigit("21000000000313947143000901").Should().Be(7);
    }

    [Theory]
    [InlineData("756.9217.0769.85")]
    [InlineData("756.0000.0000.02")]
    [InlineData("7561234567897")]
    public void IsValidAhvNumber_WithValidNumber_ReturnsTrue(string ahv)
    {
        SwissFormats.IsValidAhvNumber(ahv).Should().BeTrue();
    }

    [Theory]
    [InlineData("756.9217.0769.86")]
    [InlineData("123.9217.0769.85")]
    [InlineData("756.9217.0769.8")]
    [InlineData("756.9217.0769.8X")]
    [InlineData("")]
    public void IsValidAhvNumber_WithInvalidNumber_ReturnsFalse(string ahv)
    {
        SwissFormats.IsValidAhvNumber(ahv).Should().BeFalse();
    }

    [Fact]
    public void FormatAhvNumber_AppliesSwissGrouping()
    {
        SwissFormats.FormatAhvNumber("7569217076985").Should().Be("756.9217.0769.85");
    }

    [Theory]
    [InlineData("1000")]
    [InlineData("8001")]
    [InlineData("9999")]
    public void IsValidSwissPostalCode_WithValidCode_ReturnsTrue(string postalCode)
    {
        SwissFormats.IsValidSwissPostalCode(postalCode).Should().BeTrue();
    }

    [Theory]
    [InlineData("999")]
    [InlineData("0999")]
    [InlineData("10000")]
    [InlineData("80A1")]
    [InlineData("")]
    public void IsValidSwissPostalCode_WithInvalidCode_ReturnsFalse(string postalCode)
    {
        SwissFormats.IsValidSwissPostalCode(postalCode).Should().BeFalse();
    }

    [Fact]
    public void Validator_WithValidPayment_HasNoErrors()
    {
        var payment = new Payment(
            "CH9300762011623852957",
            "CHE-116.281.710",
            "210000000003139471430009017",
            "756.9217.0769.85",
            "8001");

        new PaymentValidator().Validate(payment).IsValid.Should().BeTrue();
    }

    [Fact]
    public void Validator_WithInvalidPayment_ReportsAllFields()
    {
        var payment = new Payment("XX", "YY", "ZZ", "00", "0");

        var result = new PaymentValidator().Validate(payment);

        result.IsValid.Should().BeFalse();
        result.Errors.Should().HaveCount(5);
        result.Errors.Should().OnlyContain(failure => failure.ErrorCode == "helios.validation.invalid_format");
    }
}
