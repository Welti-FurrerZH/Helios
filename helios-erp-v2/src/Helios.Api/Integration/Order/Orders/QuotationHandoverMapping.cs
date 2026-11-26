using Helios.Modules.Order.Application.Common.Ports;
using Helios.Modules.Order.Domain.Orders;
using Helios.Modules.Quotation.Application.OfferHandover;
using Helios.Shared.Domain.Pricing;

namespace Helios.Api.Integration.Order.Orders;

/// <summary>
/// Zuordnung Offerte → Auftrag (Geschäftskern-Vertrag 2.7): bildet aus dem Snapshot der Offerte
/// (<see cref="OfferSnapshotDto"/>, Angebot <c>GetOfferSnapshot</c>) die Übergabe des Auftrags
/// (<see cref="QuotationHandover"/>, Port P-1). Reine Funktion: Sie benennt um und setzt die Felder,
/// die die Offerte nicht führt, auf ihre Vorgabe; sie liest nichts nach, rechnet nichts und prüft
/// nichts.
/// </summary>
/// <remarks>
/// <para>
/// Beträge, Kurs und Momentaufnahmen der Positionen gehen unverändert hinüber (2.7; Original
/// <c>usp_ORDE_CopyQuotationToOrder.sql:827-846</c>). Etappen, Adressen, Positionen,
/// Verkehrsträger und Kalkulationszeilen behalten die Reihenfolge des Snapshots; die Positionen
/// stehen dort in der Reihenfolge der Anzeige, und der Auftrag nummeriert sie in dieser Folge.
/// </para>
/// <para>
/// Was der Auftrag selbst entscheidet, steht hier bewusst nicht (2.7, Entwurf Auftrag 5.2):
/// Debitor (Kunde des Dossiers; <see cref="QuotationHandover.CustomerId"/> ist der Kunde der
/// Offerte und gilt nur ohne Dossier), Auftragsdatum (Tag der Umwandlung), «Datum von» einer
/// Etappe ohne Datum, die Hauswährung als Fremdwährung, Status 15, Liefermenge 0, Depot-Zeiten und
/// «In Disposition anzeigen».
/// </para>
/// <para>
/// Am Verkehrsträger führt der Snapshot Währung, Verkaufspreis, MwSt.-Code und Ist-Werte nicht;
/// sie bleiben leer bzw. 0 (2.7: Die übrigen gesperrten Werte füllt nur die Übernahme der
/// Altdaten). Ein Fremdwährungsbetrag, den die Offerte bei verschiedenen Währungen leer lässt,
/// wird 0.
/// </para>
/// </remarks>
public static class QuotationHandoverMapping
{
    /// <summary>Die Übergabe zum Snapshot einer Offerte.</summary>
    /// <param name="snapshot">Der Stand der Offerte aus <c>GetOfferSnapshot</c>.</param>
    /// <returns>Die Übergabe für <c>CreateOrder</c>.</returns>
    public static QuotationHandover FromSnapshot(OfferSnapshotDto snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);

        return new QuotationHandover
        {
            QuotationId = snapshot.OfferId,
            QuotationNumber = snapshot.Number,
            Version = snapshot.EditionNumber,
            DepartmentId = snapshot.DepartmentId,
            BranchId = snapshot.BranchId,
            CustomerId = snapshot.CustomerId,

            // Felder, die die Offerte nicht führt (2.7; Entwurf Offerte 2.5).
            OrderTypeNumber = 0,
            ResponsiblePerson = string.Empty,
            IsCashInvoice = false,

            Title = snapshot.Title,
            CustomerAddressId = snapshot.AddressId,
            CustomerContactId = snapshot.ContactId,

            // Beide aus intAcountAddrID/DID der Offerte.
            AccountAddressId = snapshot.InvoiceAddressId,
            AccountContactId = snapshot.InvoiceContactId,

            BookingAgentAddressId = snapshot.BookingAgentAddressId,
            BookingAgentContactId = snapshot.BookingAgentContactId,
            OriginAgentAddressId = snapshot.OriginAgentAddressId,
            OriginAgentContactId = snapshot.OriginAgentContactId,
            DestinationAgentAddressId = snapshot.DestinationAgentAddressId,
            DestinationAgentContactId = snapshot.DestinationAgentContactId,
            FirstContactDate = snapshot.FirstContactDate,
            SurveyDate = snapshot.SurveyDate,
            IsVisitRequired = snapshot.IsSurveyRequired,
            CustomerReference = snapshot.Reference,

            // Die drei Zuständigen (K-5): Sachbearbeiter, Berater/Vermittler, Verkäufer.
            ResponsibleUserId = snapshot.Responsibles.ResponsibleUserId,
            ExternalUserId = snapshot.Responsibles.ConsultantUserId,
            AccountManagerUserId = snapshot.Responsibles.SalesUserId,

            Contact1 = snapshot.ContactPerson1,
            Contact2 = snapshot.ContactPerson2,
            Phone1 = snapshot.ContactPhone1,
            Phone2 = snapshot.ContactPhone2,
            Mobile = snapshot.ContactMobile,

            // strContactFax ist im Auftrag als «Int. KST» beschriftet (Entwurf Auftrag 3.2).
            InternalCostCenter = snapshot.ContactFax,
            Email = snapshot.ContactEmail,

            ReachableFrom = snapshot.ReachableFrom,
            ReachableTo = snapshot.ReachableTo,
            ContactTypeNumber = snapshot.ContactTypeNumber,
            DeliveryTypeNumber = snapshot.DeliveryTypeNumber,
            PaymentTermNumber = snapshot.PaymentTermNumber,
            PriceListId = snapshot.PriceListId,
            CurrencyId = snapshot.CurrencyId,

            // Übernommen, nicht neu gelesen: sonst änderte die erste Neuberechnung die Fremdwährungsbeträge.
            ExchangeRate = snapshot.ExchangeRate,

            IsFlatRate = snapshot.IsFlatRate,
            FlatTotal = snapshot.FlatTotal,
            FlatTotalForeign = snapshot.FlatTotalForeign,

            // Die Offerte führt nur die erste Rabattstufe (Vertrag 7, W-10).
            DiscountPercent = snapshot.DiscountPercent,
            Discount2Percent = 0m,
            Discount3Percent = 0m,
            Discount4Percent = 0m,

            // Formatierte Texte, unverändert und in der Sprache der Offerte.
            TextIntroduction = snapshot.IntroText,
            TextOurServices = snapshot.OurServicesText,
            TextYourServices = snapshot.YourServicesText,
            TextSpecial = snapshot.SpecialText,
            TextRemarks = snapshot.RemarksText,
            TextClosing = snapshot.ClosingText,
            TextFreight = snapshot.FreightText,
            Language = snapshot.Language,

            InternalNotes = snapshot.InternalNotes,
            ObjectDescription = snapshot.ObjectText,
            Volume = snapshot.VolumeText,
            CleaningCompanyAddressId = snapshot.CleaningCompanyAddressId,
            CleaningStatusNumber = snapshot.CleaningStatusNumber,

            Tasks = snapshot.Stages.Select(ToTask).ToList(),
            Carriers = snapshot.Carriers.Select(ToCarrier).ToList(),
        };
    }

    /// <summary>Etappe: Die Zeiten der Offerte sind die Kunden-Zeiten des Auftrags; Optionen gehen mit.</summary>
    private static QuotationHandoverTask ToTask(OfferSnapshotStage stage) =>
        new(
            stage.Number,
            stage.Name,
            stage.DescriptionText,
            stage.IsOption,
            stage.DateFrom,
            stage.DateTo,
            stage.TimeFrom,
            stage.TimeTo,
            stage.DateTimeText,
            stage.Addresses.Select(ToAddress).ToList(),
            stage.Positions.Select(ToPosition).ToList());

    private static QuotationHandoverAddress ToAddress(OfferSnapshotAddress address) =>
        new(
            address.SortOrder,
            address.TypeNumber,
            address.CompanyName,
            address.Name,
            address.FirstName,
            address.Street1,
            address.Street2,
            address.Zip,
            address.City,
            address.CountryId,
            address.Phone1,
            address.Phone2,
            address.Mobile,
            address.Floor,
            address.Distance,
            address.Elevator,
            address.Remarks);

    /// <summary>
    /// Position: Art der Offerte → Art der Artikelgruppe (31 «Lagermiete» → 3 mit Kennzeichen), Periode
    /// → Faktor, Momentaufnahmen und alle Beträge unverändert.
    /// </summary>
    private static QuotationHandoverPosition ToPosition(OfferSnapshotPosition position) =>
        new(
            position.ItemId,
            position.ItemNumber,
            position.ItemName,
            position.UnitNumber,
            PriceLineKinds.ToGroupTypeNumber(position.Kind),
            position.Kind == PriceLineKind.WarehouseRent,
            position.IsDiscountAllowed,
            position.IsFlatPrice,
            position.VatCodeId,
            position.Quantity,
            position.Period,
            position.UnitPrice,
            position.UnitPriceForeign,
            position.DiscountPercent,
            position.Home.Net,
            position.Home.Discount1,
            position.Home.Discount2,
            position.Home.Discount3,
            position.Home.Discount4,
            position.Home.Total,
            position.Foreign.Net,
            position.Foreign.Discount1,
            position.Foreign.Discount2,
            position.Foreign.Discount3,
            position.Foreign.Discount4,
            position.Foreign.Total);

    /// <summary>
    /// Verkehrsträger: die änderbaren Angaben, die gesperrten Werte aus der Offerte und die
    /// Kalkulationszeilen. <c>ExtrasSalesAmount</c> und <c>VatAmount</c> speichert der Auftrag nicht.
    /// </summary>
    private static QuotationHandoverCarrier ToCarrier(OfferSnapshotCarrier carrier) =>
        new()
        {
            Carrier = new OrderCarrierData
            {
                SortOrder = carrier.SortOrder,
                CarrierTypeNumber = carrier.CarrierTypeNumber,
                ShippingAddressId = carrier.ShippingAddressId,
                ShippingContactId = carrier.ShippingContactId,
                Duration = carrier.Duration,
                VolumeM3 = carrier.VolumeM3,
                VolumeCuft = carrier.VolumeCuft,
                WeightKg = carrier.WeightKg,
                WeightLbs = carrier.WeightLbs,
                WeightCuft = carrier.WeightCuft,
                PieceCount = carrier.CollisCount,
                PickupDate = carrier.PickupDate,
                DeliveryDate = carrier.DeliveryDate,
                PackingDate = carrier.PackingDate,
                Airline = carrier.Airline,
                ShipName = carrier.ShipName,
                Awb = carrier.Awb,
                BillOfLadingNo = carrier.BillOfLadingNo,
                SealNo = carrier.SealNo,
                ContainerNo = carrier.ContainerNo,
                EtsDate = carrier.EtsDate,
                EtsCity = carrier.EtsCity,
                EtaDate = carrier.EtaDate,
                EtaCity = carrier.EtaCity,
                ChargeableWeightText = carrier.ChargeableWeightText,
                MotorVehicleText = carrier.MotorVehicleText,
                LiftvanCount = carrier.LiftvanCount,
                SkyboxCount = carrier.SkyboxCount,
            },
            Values = new OrderCarrierQuotationValues
            {
                Description = carrier.Description,
                AmountForeign = carrier.CostAmountForeign ?? 0m,
                Amount = carrier.CostAmount,
                ProfitPercent = carrier.MarginPercent,
                ProfitAmount = carrier.MarginAmount,
                SellAmount = carrier.SalesAmount,
                IsPrint = carrier.IsPrint,
                IsActive = carrier.IsActive,
                IsApproved = carrier.IsApproved,
            },
            CalculationLines = carrier.Lines.Select(ToCalculationLine).ToList(),
        };

    /// <summary>Kalkulationszeile als nur lesbare Abschrift mit den Feldnamen der Offerte, samt <c>TemplateLineId</c>.</summary>
    private static OrderCarrierCalculationLineData ToCalculationLine(OfferSnapshotCalculationLine line) =>
        new()
        {
            Kind = line.Kind,
            TemplateLineId = line.TemplateLineId,
            SortOrder = line.SortOrder,
            Description = line.Description,
            AgentCustomerId = line.AgentCustomerId,
            CurrencyId = line.CurrencyId,
            ExchangeRate = line.ExchangeRate,
            CalcCode = line.CalcCode,
            Quantity = line.Quantity,
            PriceForeign = line.PriceForeign,
            AmountForeign = line.AmountForeign,
            Price = line.Price,
            Amount = line.Amount,
            MarginPercent = line.MarginPercent,
            MarginAmount = line.MarginAmount,
            IsMarginPercentManual = line.IsMarginPercentManual,
            IsMarginAmountManual = line.IsMarginAmountManual,
            SalesPrice = line.SalesPrice,
            SalesAmount = line.SalesAmount,
            VatCodeId = line.VatCodeId,

            // Zeilen ohne Satz (Altdaten) tragen im Auftrag 0.
            VatRatePercent = line.VatRatePercent ?? 0m,
            VatAmount = line.VatAmount,
            ActualQuantity = line.ActualQuantity,
            ActualAmount = line.ActualAmount,
            IsIncluded = line.IsIncluded,
            CostSource = line.CostSource,
        };
}
