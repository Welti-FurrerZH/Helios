using FluentAssertions;
using Helios.Modules.Quotation.Application.OfferPrinting;

namespace Helios.Modules.Quotation.Tests.OfferPrinting;

public sealed class OfferTemplateReviewTests
{
    /// <summary>Kopf wie in den drei übernommenen Druckvorlagen (Infoblock und Anschrift vor dem Brieftext).</summary>
    private const string MigratedHead =
        "<p>Bereich:\t[[Sparte]]</p><p>Sachbearbeiter:\t[[Sachbearbeiter]]</p><p>Tel. direkt:\t[[TelDirekt]]</p>"
        + "<p>E-Mail:\t[[EMail]]</p><p>Ort und Datum:\tWindisch, [[OffertDatum]]</p><p>Offerte-Nummer:\t[[OffertNummer]]\t[[Adresse]]</p>"
        + "<p>Offerte</p><p>[[BriefAnrede]]</p><p>[[Einleitung]]</p>";

    [Fact]
    public void Kopf_der_uebernommenen_Vorlagen_meldet_Anschrift_und_Infozeilen()
    {
        OfferTemplateReview.InfoMarkersInHead(MigratedHead)
            .Should().Equal("OffertDatum", "OffertNummer", "Sachbearbeiter", "TelDirekt", "EMail");

        var warnings = OfferTemplateReview.Warnings(MigratedHead, "<p>[[Sachbearbeiter]]</p>", hasAddressBlock: true);

        warnings.Should().HaveCount(2);
        warnings[0].Should().Contain("[[Adresse]]");
        warnings[1].Should().Contain("Infozeilen");
    }

    [Fact]
    public void Marken_im_Brieftext_und_in_der_Grussformel_sind_kein_Doppel()
    {
        const string body = "<p>[[Einleitung]]</p><p>Unsere Offerte [[OffertNummer]] vom [[OffertDatum]].</p>";

        OfferTemplateReview.InfoMarkersInHead(body).Should().BeEmpty();
        OfferTemplateReview.Warnings(body, "<p>[[Sachbearbeiter]]</p>", hasAddressBlock: true).Should().BeEmpty();
    }

    [Fact]
    public void Adresse_ohne_Adressfeld_ist_kein_Doppel()
    {
        OfferTemplateReview.Warnings("<p>[[Adresse]]</p><p>[[Einleitung]]</p>", "", hasAddressBlock: false).Should().BeEmpty();
    }
}
