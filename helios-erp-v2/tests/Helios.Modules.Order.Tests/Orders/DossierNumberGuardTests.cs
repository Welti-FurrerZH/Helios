using FluentAssertions;
using Helios.Modules.Order.Application.Common.Ports;
using Helios.Modules.Order.Application.Orders;
using Helios.Shared.Application.Business;

namespace Helios.Modules.Order.Tests.Orders;

/// <summary>
/// Dossier-Nr. in den Sperrmeldungen (R-33) wie überall in Helios: <c>udf_PROJ_FormatProjectNo</c>
/// (<c>output/db/XS_ERP_V250_Welti/sql/functions/udf_PROJ_FormatProjectNo.sql:19-33</c>), kürzere
/// Nummern ohne Punkt am Ende wie <c>formatDossierNumber</c> der Oberfläche (A-137, Abgleich N K6).
/// </summary>
public sealed class DossierNumberGuardTests
{
    [Theory]
    [InlineData(2_261_104_003L, "226.11.04.003")]
    [InlineData(2_090_100_012L, "209.01.00.012")]
    [InlineData(30_020_261_878L, "300.20.26.1878")]
    [InlineData(12_345_678L, "123.45.67.8")]
    [InlineData(2_026_303L, "202.63.03")]
    [InlineData(1_234_567L, "123.45.67")]
    [InlineData(123_456L, "123.45.6")]
    [InlineData(12_345L, "12345")]
    [InlineData(7L, "7")]
    [InlineData(0L, "")]
    [InlineData(-3L, "")]
    public void Die_Dossiernummer_steht_wie_in_der_Oberflaeche(long number, string expected) =>
        OrderLocks.FormatDossierNumber(number).Should().Be(expected);

    [Fact]
    public void Eine_siebenstellige_Nummer_erscheint_in_der_Sperrmeldung_mit_Punkten()
    {
        // Bisher blieben Nummern bis sieben Stellen ohne Punkte («2026303»).
        var locked = OrderLocks.DossierLock(Dossier(2_026_303L, isActive: false));

        locked.Should().NotBeNull();
        locked!.Message.Should().Be("Das Dossier 202.63.03 ist nicht aktiv; seine Aufträge lassen sich nicht ändern.");
    }

    [Fact]
    public void Eine_zehnstellige_Nummer_erscheint_in_der_Sperrmeldung_mit_Punkten()
    {
        var locked = OrderLocks.DossierLock(Dossier(2_261_104_003L, isDeleted: true));

        locked!.Message.Should().Be("Das Dossier 226.11.04.003 ist gelöscht; seine Aufträge lassen sich nicht mehr ändern.");
    }

    [Theory]
    [InlineData(null)]
    [InlineData(0L)]
    public void Ohne_Nummer_nennt_die_Meldung_keine_Nummer(long? number)
    {
        var locked = OrderLocks.DossierLock(Dossier(number, isActive: false));

        locked!.Message.Should().Be("Das Dossier ist nicht aktiv; seine Aufträge lassen sich nicht ändern.");
    }

    private static DossierReference Dossier(long? number, bool isActive = true, bool isDeleted = false) =>
        new(
            Guid.NewGuid(),
            number,
            null,
            Guid.NewGuid(),
            null,
            new BusinessResponsibles(null, null, null),
            null,
            null,
            isActive,
            true,
            null,
            isDeleted);
}
