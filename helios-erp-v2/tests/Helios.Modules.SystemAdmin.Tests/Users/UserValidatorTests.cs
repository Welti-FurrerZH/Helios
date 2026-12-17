using FluentAssertions;
using Helios.Modules.SystemAdmin.Application.Users;
using Helios.Modules.SystemAdmin.Domain.Identity;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.SystemAdmin.Tests.Users;

public sealed class UserValidatorTests
{
    private static readonly CreateUserValidator CreateValidator = new();
    private static readonly UpdateUserValidator UpdateValidator = new();

    private static UpdateUser ValidUpdate()
    {
        var user = User.Create(UserId.New(), "m.muster", "Max", "Muster", "max.muster@example.ch");
        return UserSamples.Update(user);
    }

    [Fact]
    public void Gueltige_Befehle_bestehen_die_Pruefung()
    {
        CreateValidator.Validate(UserSamples.Create()).IsValid.Should().BeTrue();
        UpdateValidator.Validate(ValidUpdate()).IsValid.Should().BeTrue();
    }

    [Fact]
    public void Nur_der_Benutzername_ist_Pflicht()
    {
        var minimal = new CreateUser(
            UserName: "n.neu",
            FirstName: null,
            LastName: null,
            Initials: null,
            AbacusNumber: null,
            Email: null,
            Phone: null,
            Fax: null,
            Website: null,
            Street: null,
            PostalCode: null,
            City: null,
            JobFunction: null,
            ManagementLevel: null,
            LanguageCode: null,
            WorkLanguageCode: null,
            IsLocked: false,
            IsFieldStaff: false,
            CanTransferOrders: false,
            IsMiddleman: false,
            CanLockCustomers: false,
            CanEditInvoiceValueDate: false);

        CreateValidator.Validate(minimal).IsValid.Should().BeTrue();
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Leerer_Benutzername_wird_abgelehnt(string userName)
    {
        var create = CreateValidator.Validate(UserSamples.Create() with { UserName = userName });
        var update = UpdateValidator.Validate(ValidUpdate() with { UserName = userName });

        create.Errors.Should().ContainSingle(failure => failure.PropertyName == nameof(CreateUser.UserName))
            .Which.ErrorMessage.Should().Be(UserRules.UserNameRequiredMessage);
        update.Errors.Should().ContainSingle(failure => failure.PropertyName == nameof(UpdateUser.UserName))
            .Which.ErrorMessage.Should().Be(UserRules.UserNameRequiredMessage);
    }

    [Theory]
    [InlineData("system:nachfassen")]
    [InlineData("System:Abgleich")]
    [InlineData("  SYSTEM:x")]
    [InlineData("portal:1001")]
    [InlineData(" Portal:x")]
    public void Benutzernamen_der_Systembenutzer_sind_reserviert(string userName)
    {
        var create = CreateValidator.Validate(UserSamples.Create() with { UserName = userName });
        var update = UpdateValidator.Validate(ValidUpdate() with { UserName = userName });

        create.Errors.Should().ContainSingle(failure => failure.PropertyName == nameof(CreateUser.UserName))
            .Which.ErrorMessage.Should().Be(UserRules.ReservedUserNameMessage);
        update.Errors.Should().ContainSingle(failure => failure.PropertyName == nameof(UpdateUser.UserName))
            .Which.ErrorMessage.Should().Be(UserRules.ReservedUserNameMessage);
    }

    [Theory]
    [InlineData("systemadmin")]
    [InlineData("m.system")]
    public void Aehnliche_Benutzernamen_bleiben_erlaubt(string userName)
    {
        CreateValidator.Validate(UserSamples.Create() with { UserName = userName }).IsValid.Should().BeTrue();
    }

    [Fact]
    public void Zu_langer_Benutzername_wird_mit_verstaendlicher_Meldung_abgelehnt()
    {
        var tooLong = new string('a', User.UserNameMaxLength + 1);

        var create = CreateValidator.Validate(UserSamples.Create() with { UserName = tooLong });
        var atLimit = CreateValidator.Validate(UserSamples.Create() with { UserName = new string('a', User.UserNameMaxLength) });

        create.Errors.Should().ContainSingle(failure => failure.PropertyName == nameof(CreateUser.UserName))
            .Which.ErrorMessage.Should().Be($"Der Benutzername darf höchstens {User.UserNameMaxLength} Zeichen lang sein.");
        atLimit.IsValid.Should().BeTrue();
    }

    [Fact]
    public void Jedes_Textfeld_hat_seine_Hoechstlaenge()
    {
        static string Over(int maxLength) => new('x', maxLength + 1);

        var command = UserSamples.Create() with
        {
            FirstName = Over(User.NameMaxLength),
            LastName = Over(User.NameMaxLength),
            Initials = Over(User.InitialsMaxLength),
            Phone = Over(User.PhoneMaxLength),
            Fax = Over(User.PhoneMaxLength),
            Website = Over(User.WebsiteMaxLength),
            Street = Over(User.StreetMaxLength),
            PostalCode = Over(User.PostalCodeMaxLength),
            City = Over(User.CityMaxLength),
            JobFunction = Over(User.JobFunctionMaxLength),
            ManagementLevel = Over(User.ManagementLevelMaxLength),
        };

        var create = CreateValidator.Validate(command);
        var update = UpdateValidator.Validate(ValidUpdate() with
        {
            FirstName = command.FirstName,
            LastName = command.LastName,
            Initials = command.Initials,
            Phone = command.Phone,
            Fax = command.Fax,
            Website = command.Website,
            Street = command.Street,
            PostalCode = command.PostalCode,
            City = command.City,
            JobFunction = command.JobFunction,
            ManagementLevel = command.ManagementLevel,
        });

        var expected = new[]
        {
            nameof(CreateUser.FirstName),
            nameof(CreateUser.LastName),
            nameof(CreateUser.Initials),
            nameof(CreateUser.Phone),
            nameof(CreateUser.Fax),
            nameof(CreateUser.Website),
            nameof(CreateUser.Street),
            nameof(CreateUser.PostalCode),
            nameof(CreateUser.City),
            nameof(CreateUser.JobFunction),
            nameof(CreateUser.ManagementLevel),
        };
        create.Errors.Select(failure => failure.PropertyName).Should().BeEquivalentTo(expected);
        update.Errors.Select(failure => failure.PropertyName).Should().BeEquivalentTo(expected);
    }

    [Theory]
    [InlineData("ohne-at-zeichen")]
    [InlineData("@example.ch")]
    [InlineData("max@")]
    [InlineData("max@muster@example.ch")]
    [InlineData("max muster@example.ch")]
    public void Ungueltige_E_Mail_Adresse_wird_abgelehnt(string email)
    {
        var create = CreateValidator.Validate(UserSamples.Create() with { Email = email });
        var update = UpdateValidator.Validate(ValidUpdate() with { Email = email });

        create.Errors.Should().ContainSingle(failure => failure.PropertyName == nameof(CreateUser.Email))
            .Which.ErrorMessage.Should().Be(UserRules.EmailMessage);
        update.Errors.Should().ContainSingle(failure => failure.PropertyName == nameof(UpdateUser.Email));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData("max.muster@example.ch")]
    [InlineData(" max.muster@example.ch ")]
    public void Leere_oder_gueltige_E_Mail_Adresse_wird_angenommen(string? email)
    {
        CreateValidator.Validate(UserSamples.Create() with { Email = email }).IsValid.Should().BeTrue();
    }

    [Fact]
    public void Zu_lange_E_Mail_Adresse_wird_abgelehnt()
    {
        var email = new string('a', User.EmailMaxLength) + "@example.ch";

        var result = CreateValidator.Validate(UserSamples.Create() with { Email = email });

        result.Errors.Should().ContainSingle(failure => failure.PropertyName == nameof(CreateUser.Email));
    }

    [Fact]
    public void Negative_Mitarbeiter_Nummer_wird_abgelehnt_null_und_0_nicht()
    {
        var negative = CreateValidator.Validate(UserSamples.Create() with { AbacusNumber = -1 });
        var negativeUpdate = UpdateValidator.Validate(ValidUpdate() with { AbacusNumber = -1 });

        negative.Errors.Should().ContainSingle(failure => failure.PropertyName == nameof(CreateUser.AbacusNumber))
            .Which.ErrorMessage.Should().Be(UserRules.AbacusNumberMessage);
        negativeUpdate.Errors.Should().ContainSingle(failure => failure.PropertyName == nameof(UpdateUser.AbacusNumber));
        CreateValidator.Validate(UserSamples.Create() with { AbacusNumber = null }).IsValid.Should().BeTrue();
        CreateValidator.Validate(UserSamples.Create() with { AbacusNumber = 0 }).IsValid.Should().BeTrue();
    }

    [Theory]
    [InlineData("de-DE")]
    [InlineData("xx")]
    [InlineData("DE-CH")]
    public void Nicht_unterstuetzte_Sprache_wird_abgelehnt(string languageCode)
    {
        var language = CreateValidator.Validate(UserSamples.Create() with { LanguageCode = languageCode });
        var workLanguage = UpdateValidator.Validate(ValidUpdate() with { WorkLanguageCode = languageCode });

        language.Errors.Should().ContainSingle(failure => failure.PropertyName == nameof(CreateUser.LanguageCode))
            .Which.ErrorMessage.Should().Be(UserRules.LanguageMessage);
        workLanguage.Errors.Should().ContainSingle(failure => failure.PropertyName == nameof(UpdateUser.WorkLanguageCode));
    }

    [Fact]
    public void Jede_unterstuetzte_Sprache_und_die_leere_Angabe_werden_angenommen()
    {
        UserRules.SupportedLanguages.Should().Contain(User.DefaultLanguageCode);

        var accepted = new List<string?>(UserRules.SupportedLanguages) { null, string.Empty };
        foreach (var languageCode in accepted)
        {
            var command = UserSamples.Create() with { LanguageCode = languageCode, WorkLanguageCode = languageCode };

            CreateValidator.Validate(command).IsValid.Should().BeTrue($"«{languageCode}» ist zulässig");
        }
    }

    [Fact]
    public void Aendern_und_Loeschen_verlangen_die_Id_des_Benutzers()
    {
        var update = UpdateValidator.Validate(ValidUpdate() with { Id = Guid.Empty });
        var delete = new DeleteUserValidator().Validate(new DeleteUser(Guid.Empty, 0));

        update.Errors.Should().ContainSingle(failure => failure.PropertyName == nameof(UpdateUser.Id));
        delete.Errors.Should().ContainSingle(failure => failure.PropertyName == nameof(DeleteUser.Id));
        new DeleteUserValidator().Validate(new DeleteUser(Guid.NewGuid(), 0)).IsValid.Should().BeTrue();
    }
}
