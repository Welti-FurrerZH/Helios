using FluentAssertions;
using Helios.Modules.SystemAdmin.Application.Identity;
using Helios.Modules.SystemAdmin.Domain.Identity;
using Helios.Shared.Application.Security;

namespace Helios.Modules.SystemAdmin.Tests;

public sealed class SessionTokensTests
{
    // 43 Zeichen aus dem Base64url-Alphabet, einschliesslich «-» und «_».
    private const string WellFormedToken = "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLM-_0A";

    [Fact]
    public void Create_liefert_Token_der_dokumentierten_Laenge()
    {
        SessionTokens.TokenLength.Should().Be(43, "32 Bytes ergeben in Base64url ohne Füllzeichen 43 Zeichen");

        var (token, _) = SessionTokens.Create();

        token.Should().HaveLength(SessionTokens.TokenLength);
        token.Should().MatchRegex("^[A-Za-z0-9_-]+$", "das Token ist Base64url ohne Füllzeichen");
        SessionTokens.HasValidFormat(token).Should().BeTrue();
    }

    [Fact]
    public void Create_liefert_jedes_Mal_ein_anderes_Token()
    {
        var created = Enumerable.Range(0, 100).Select(_ => SessionTokens.Create()).ToList();

        created.Select(entry => entry.Token).Should().OnlyHaveUniqueItems();
        created.Select(entry => entry.Hash).Should().OnlyHaveUniqueItems();
    }

    [Fact]
    public void Create_liefert_den_Hash_des_Tokens()
    {
        var (token, hash) = SessionTokens.Create();

        hash.Should().Be(SessionTokens.Hash(token));
    }

    [Fact]
    public void Hash_besteht_aus_64_kleinen_Hexadezimalzeichen()
    {
        var (token, hash) = SessionTokens.Create();

        hash.Should().MatchRegex("^[0-9a-f]{64}$");
        SessionTokens.Hash(token).Should().HaveLength(Session.TokenHashLength, "die Sitzung speichert genau diesen Hash");
    }

    [Fact]
    public void Hash_ist_deterministisch()
    {
        var first = SessionTokens.Hash(WellFormedToken);
        var second = SessionTokens.Hash(WellFormedToken);

        second.Should().Be(first);
    }

    [Fact]
    public void Hash_ist_SHA_256_des_Tokens()
    {
        // Bekannter Prüfwert von SHA-256 für «abc» (FIPS 180-2).
        SessionTokens.Hash("abc").Should().Be("ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad");
    }

    [Fact]
    public void Hash_unterscheidet_verschiedene_Token()
    {
        var other = WellFormedToken[..^1] + "B";

        SessionTokens.Hash(other).Should().NotBe(SessionTokens.Hash(WellFormedToken));
    }

    [Fact]
    public void Hash_lehnt_null_ab()
    {
        var act = () => SessionTokens.Hash(null!);

        act.Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void HasValidFormat_akzeptiert_Token_aus_dem_Base64url_Alphabet()
    {
        WellFormedToken.Should().HaveLength(SessionTokens.TokenLength);

        SessionTokens.HasValidFormat(WellFormedToken).Should().BeTrue();
    }

    [Fact]
    public void HasValidFormat_lehnt_null_ab()
    {
        SessionTokens.HasValidFormat(null).Should().BeFalse();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(42)]
    [InlineData(44)]
    [InlineData(64)]
    public void HasValidFormat_lehnt_falsche_Laenge_ab(int length)
    {
        var token = new string('A', length);

        SessionTokens.HasValidFormat(token).Should().BeFalse();
    }

    [Theory]
    [InlineData('+')]
    [InlineData('/')]
    [InlineData('!')]
    [InlineData('*')]
    [InlineData('.')]
    [InlineData('ä')]
    public void HasValidFormat_lehnt_ungueltige_Zeichen_ab(char invalid)
    {
        // Das ungültige Zeichen steht in der Mitte; die Länge stimmt.
        var token = new string('A', 21) + invalid + new string('A', 21);
        token.Should().HaveLength(SessionTokens.TokenLength);

        SessionTokens.HasValidFormat(token).Should().BeFalse();
    }
}
