using FluentAssertions;
using Helios.Modules.SystemAdmin.Domain.Replacements;
using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.SystemAdmin.Tests.Replacements;

public sealed class UserReplacementTests
{
    [Fact]
    public void Create_uebernimmt_beide_Benutzer_und_den_Alt_Schluessel()
    {
        var id = UserReplacementId.New();
        var userId = UserId.New();
        var representedUserId = UserId.New();

        var replacement = UserReplacement.Create(id, userId, representedUserId, legacyId: 729);

        replacement.Id.Should().Be(id);
        replacement.UserId.Should().Be(userId);
        replacement.RepresentedUserId.Should().Be(representedUserId);
        replacement.LegacyId.Should().Be(729);
        replacement.IsDeleted.Should().BeFalse();
        replacement.TenantId.Should().Be(Guid.Empty, "die Firma setzt die Infrastruktur beim Speichern");
    }

    [Fact]
    public void Create_ohne_Alt_Schluessel_laesst_ihn_leer()
    {
        var replacement = UserReplacement.Create(UserReplacementId.New(), UserId.New(), UserId.New());

        replacement.LegacyId.Should().BeNull();
    }

    [Fact]
    public void Create_lehnt_leere_Id_und_leere_Benutzer_ab()
    {
        var withoutId = () => UserReplacement.Create(UserReplacementId.Empty, UserId.New(), UserId.New());
        var withoutUser = () => UserReplacement.Create(UserReplacementId.New(), UserId.Empty, UserId.New());
        var withoutRepresented = () => UserReplacement.Create(UserReplacementId.New(), UserId.New(), UserId.Empty);

        withoutId.Should().Throw<ArgumentException>();
        withoutUser.Should().Throw<ArgumentException>();
        withoutRepresented.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Niemand_vertritt_sich_selbst()
    {
        var userId = UserId.New();

        var act = () => UserReplacement.Create(UserReplacementId.New(), userId, userId);

        act.Should().Throw<BusinessRuleViolationException>()
            .Which.Rule.Should().Be(UserReplacement.SelfReplacementRule);
    }

    [Fact]
    public void Die_Gegenrichtung_ist_eine_eigene_Stellvertretung()
    {
        var first = UserId.New();
        var second = UserId.New();

        var forward = UserReplacement.Create(UserReplacementId.New(), first, second);
        var backward = UserReplacement.Create(UserReplacementId.New(), second, first);

        forward.UserId.Should().Be(backward.RepresentedUserId);
        forward.RepresentedUserId.Should().Be(backward.UserId);
        forward.Should().NotBe(backward);
    }

    [Fact]
    public void Neue_Ids_sind_nicht_leer_und_verschieden()
    {
        var first = UserReplacementId.New();
        var second = UserReplacementId.New();

        first.IsEmpty.Should().BeFalse();
        first.Should().NotBe(second);
        UserReplacementId.TryParse(first.ToString(), out var parsed).Should().BeTrue();
        parsed.Should().Be(first);
        UserReplacementId.TryParse("keine-id", out _).Should().BeFalse();
    }
}
