using FluentAssertions;
using Helios.Shared.Infrastructure.Security;

namespace Helios.Shared.Tests.Infrastructure.Security;

/// <summary>
/// Der Hasher ist die einzige Stelle für Passwörter, PIN der Handgeräte und Portal-Passwörter. Die Tests
/// rechnen mit der kleinsten zulässigen Anzahl Iterationen, damit sie schnell bleiben; alle Werte sind erfunden.
/// </summary>
public sealed class Pbkdf2PasswordHasherTests
{
    private const string Password = "Erfundenes-Kennwort-17";

    private static readonly Pbkdf2PasswordHasher Hasher = new(Pbkdf2PasswordHasher.MinIterations);

    [Fact]
    public void Hash_nennt_Verfahren_Iterationen_Salz_und_Schluessel()
    {
        var parts = Hasher.Hash(Password).Split('$');

        parts.Should().HaveCount(4);
        parts[0].Should().Be(Pbkdf2PasswordHasher.AlgorithmName);
        parts[1].Should().Be("1000");
        Convert.FromBase64String(parts[2]).Should().HaveCount(16, "das Salz hat 128 Bit");
        Convert.FromBase64String(parts[3]).Should().HaveCount(32, "der Schlüssel hat 256 Bit");
    }

    [Fact]
    public void Hash_desselben_Passworts_ist_jedes_Mal_anders()
    {
        Hasher.Hash(Password).Should().NotBe(Hasher.Hash(Password), "jedes Passwort bekommt ein eigenes Salz");
    }

    [Fact]
    public void Hash_enthaelt_das_Passwort_nicht()
    {
        Hasher.Hash(Password).Should().NotContain(Password);
    }

    [Fact]
    public void Verify_bestaetigt_das_richtige_Passwort_ohne_Neuberechnung()
    {
        var verification = Hasher.Verify(Hasher.Hash(Password), Password);

        verification.Succeeded.Should().BeTrue();
        verification.NeedsRehash.Should().BeFalse();
    }

    [Theory]
    [InlineData("erfundenes-kennwort-17")]
    [InlineData("Erfundenes-Kennwort-17 ")]
    [InlineData("")]
    public void Verify_lehnt_ein_anderes_Passwort_ab(string other)
    {
        var verification = Hasher.Verify(Hasher.Hash(Password), other);

        verification.Succeeded.Should().BeFalse();
        verification.NeedsRehash.Should().BeFalse("ein falsches Passwort löst nie eine Neuberechnung aus");
    }

    [Fact]
    public void Verify_meldet_einen_Hash_mit_weniger_Iterationen_zur_Neuberechnung()
    {
        var stored = Hasher.Hash(Password);
        var stronger = new Pbkdf2PasswordHasher(Pbkdf2PasswordHasher.MinIterations + 1);

        var verification = stronger.Verify(stored, Password);

        verification.Succeeded.Should().BeTrue("ein älterer Hash bleibt prüfbar");
        verification.NeedsRehash.Should().BeTrue();
    }

    [Fact]
    public void Verify_verlangt_keine_Neuberechnung_fuer_einen_staerkeren_Hash()
    {
        var stored = new Pbkdf2PasswordHasher(Pbkdf2PasswordHasher.MinIterations + 1).Hash(Password);

        Hasher.Verify(stored, Password).Should().Be(new Helios.Shared.Application.Security.PasswordVerification(true, false));
    }

    [Theory]
    [InlineData("")]
    [InlineData("kein-hash")]
    [InlineData("pbkdf2-sha256$1000$AAAAAAAAAAAAAAAAAAAAAA==")]
    [InlineData("pbkdf2-sha256$1000$AAAAAAAAAAAAAAAAAAAAAA==$AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA=$mehr")]
    [InlineData("pbkdf2-sha1$1000$AAAAAAAAAAAAAAAAAAAAAA==$AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA=")]
    [InlineData("pbkdf2-sha256$0$AAAAAAAAAAAAAAAAAAAAAA==$AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA=")]
    [InlineData("pbkdf2-sha256$-5$AAAAAAAAAAAAAAAAAAAAAA==$AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA=")]
    [InlineData("pbkdf2-sha256$99999999999$AAAAAAAAAAAAAAAAAAAAAA==$AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA=")]
    [InlineData("pbkdf2-sha256$abc$AAAAAAAAAAAAAAAAAAAAAA==$AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA=")]
    [InlineData("pbkdf2-sha256$1000$kein base64!$AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA=")]
    [InlineData("pbkdf2-sha256$1000$AAAA$AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA=")]
    [InlineData("pbkdf2-sha256$1000$AAAAAAAAAAAAAAAAAAAAAA==$AAAA")]
    public void Verify_wertet_beschaedigte_Hashes_als_falsch_und_wirft_nie(string stored)
    {
        var act = () => Hasher.Verify(stored, Password);

        act.Should().NotThrow();
        Hasher.Verify(stored, Password).Succeeded.Should().BeFalse();
    }

    [Fact]
    public void Verify_begrenzt_die_Laenge_des_gespeicherten_Hashs()
    {
        var stored = "pbkdf2-sha256$1000$" + new string('A', 300) + "$AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA=";

        Hasher.Verify(stored, Password).Succeeded.Should().BeFalse();
    }

    [Fact]
    public void Verify_ohne_Passwort_oder_ohne_Hash_ist_falsch()
    {
        Hasher.Verify(Hasher.Hash(Password), null!).Succeeded.Should().BeFalse();
        Hasher.Verify(null!, Password).Succeeded.Should().BeFalse();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void Hash_lehnt_ein_leeres_Passwort_ab(string? password)
    {
        var act = () => Hasher.Hash(password!);

        act.Should().Throw<ArgumentException>();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(999)]
    [InlineData(10_000_001)]
    public void Konstruktor_lehnt_Iterationen_ausserhalb_der_Grenzen_ab(int iterations)
    {
        var act = () => new Pbkdf2PasswordHasher(iterations);

        act.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void Vorgabe_sind_600000_Iterationen()
    {
        Pbkdf2PasswordHasher.DefaultIterations.Should().Be(600_000);
    }

    [Theory]
    [InlineData("irgendetwas")]
    [InlineData("")]
    [InlineData(null)]
    public void VerifyAgainstNothing_wirft_nie(string? password)
    {
        var act = () => Hasher.VerifyAgainstNothing(password!);

        act.Should().NotThrow();
    }
}
