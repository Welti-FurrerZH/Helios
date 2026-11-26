-- Export für «Helios.LegacyImport vehicles»: Fahrzeuge aus tblVehicle.
-- Nur lesend. Ergebnis als <Export-Ordner>/tblVehicle.json speichern (Liste flacher Objekte).
--
-- Die beiden Bilder (picVehicle, picVehicle2) werden nicht exportiert; geliefert wird nur, ob ein
-- Bild vorhanden ist (HasPicture1, HasPicture2), damit der Bericht der Übernahme die betroffenen
-- Fahrzeuge nennt.
-- strRemarks ist formatierter Text (RTF); die Übernahme wandelt ihn in reinen Text.
-- Gelöschte Fahrzeuge (dbStatus = 'D') und die aller Firmen sind enthalten; gelöschte werden als
-- gelöscht übernommen, die Firma wählt die Übernahme.
SELECT
    v.intVehicleID,
    v.intVehicleNo,
    v.intFunctionID,
    v.strDescription,
    v.decVolume,
    v.decVehicleWeight,
    v.strPayload,
    v.decInternalHeight,
    v.decInternalLength,
    v.decInternalBreadth,
    v.decExternalHeight,
    v.decExternalLength,
    v.decExternalBreadth,
    v.decHatchbackHeight,
    v.strLiftingPlatform,
    v.strNoOfSeats,
    v.decHorsePower,
    v.intType,
    v.intEmployeeID,
    v.intAlterEmployeeID,
    v.intTrollyVehicleID,
    v.dtmYearOfPurchase,
    v.strMatriculation,
    v.strInsurance,
    v.dtmDateOfGovApproval,
    v.decTotalKm,
    v.strIdentityNo,
    v.IsActive,
    v.strRemarks,
    CASE WHEN DATALENGTH(v.picVehicle) > 0 THEN 1 ELSE 0 END AS HasPicture1,
    CASE WHEN DATALENGTH(v.picVehicle2) > 0 THEN 1 ELSE 0 END AS HasPicture2,
    v.strVehicleSetup,
    v.strEmissionStandard,
    v.strSuspension,
    v.decTareWeight,
    v.strTrailerLoad,
    v.decTareWeightComposition,
    v.decLiftingPlateLength,
    v.IsPowerOutletTrailer,
    v.strAirCoupling,
    v.strCompatibleTrailer,
    v.strSwapBody,
    v.strSpecialEquipment,
    v.strChassisHeight,
    v.IsMotorwayChargeSticker,
    v.intPaletteQty,
    v.intContainerQty,
    v.strTireDimensionFrontWinter,
    v.strTireDimensionFrontSummer,
    v.strTireDimensionRearWinter,
    v.strTireDimensionRearSummer,
    v.intCompDepID,
    v.intCompanyID,
    v.dbStatus,
    v.intCreatedBy,
    createdBy.strUserName AS strCreatedByName,
    v.dtmCreatedDate,
    v.intUpdatedBy,
    updatedBy.strUserName AS strUpdatedByName,
    v.dtmUpdatedDate
FROM tblVehicle AS v
LEFT JOIN tblUser AS createdBy ON createdBy.intUserID = v.intCreatedBy
LEFT JOIN tblUser AS updatedBy ON updatedBy.intUserID = v.intUpdatedBy
ORDER BY v.intVehicleID;
