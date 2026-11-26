using FluentAssertions;
using Helios.Modules.Employee.Domain.Vehicles;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Employee.Tests.Vehicles;

public sealed class VehicleTests
{
    private static VehicleData Truck() => new()
    {
        VehicleNumber = 12,
        Description = "Möbelwagen 18 t",
        LicensePlate = "ZH 123 456",
        IsActive = true,
        LicenseTypes = [3, 1],
    };

    [Fact]
    public void Create_normalisiert_Eingaben()
    {
        var department = Guid.NewGuid();
        var function = Guid.NewGuid();

        var vehicle = Vehicle.Create(
            VehicleId.New(),
            new VehicleData
            {
                VehicleNumber = 12,
                IdentityNumber = "  123.456.789 ",
                Description = "  Möbelwagen\r\n  18 t ",
                VehicleSetup = " Kasten ",
                IsActive = true,
                DepartmentId = department,
                FunctionId = function,
                DriverEmployeeId = Guid.Empty,
                LicensePlate = " ZH 123 456 ",
                Mileage = 120500.456m,
                PurchaseDate = new DateOnly(2019, 3, 1),
                Remarks = "  Zeile 1  \r\nZeile 2\r\n\r\n",
                LicenseTypes = [3, 1, 3],
                Volume = 45.005m,
                TrailerCouplingType = 0,
                PalletCount = 18,
            },
            legacyId: 7);

        vehicle.VehicleNumber.Should().Be(12);
        vehicle.IdentityNumber.Should().Be("123.456.789");
        vehicle.Description.Should().Be("Möbelwagen 18 t", "Zeilenumbrüche und mehrfacher Leerraum werden zu einem Leerzeichen");
        vehicle.VehicleSetup.Should().Be("Kasten");
        vehicle.DepartmentId.Should().Be(department);
        vehicle.FunctionId!.Value.Value.Should().Be(function);
        vehicle.DriverEmployeeId.Should().BeNull("eine leere Id heisst «kein Fahrer»");
        vehicle.LicensePlate.Should().Be("ZH 123 456");
        vehicle.Mileage.Should().Be(120500.46m, "Masse werden kaufmännisch auf zwei Stellen gerundet");
        vehicle.Volume.Should().Be(45.01m);
        vehicle.PurchaseDate.Should().Be(new DateOnly(2019, 3, 1));
        vehicle.Remarks.Should().Be("Zeile 1\nZeile 2");
        vehicle.LicenseTypes.Should().Equal(1, 3);
        vehicle.TrailerCouplingType.Should().BeNull("0 heisst im Altsystem «keine Anhängerkupplung»");
        vehicle.PalletCount.Should().Be(18);
        vehicle.Seats.Should().BeEmpty();
        vehicle.TareWeight.Should().BeNull();
        vehicle.LegacyId.Should().Be(7);
        vehicle.IsDeleted.Should().BeFalse();
        vehicle.DisplayName.Should().Be("12 Möbelwagen 18 t");
    }

    [Fact]
    public void Create_verlangt_eine_Id()
    {
        var act = () => Vehicle.Create(VehicleId.Empty, Truck());

        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Change_lehnt_negative_Fahrzeugnummer_ab()
    {
        var vehicle = Vehicle.Create(VehicleId.New(), Truck());

        var act = () => vehicle.Change(Truck() with { VehicleNumber = -1 });

        act.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("employee.vehicle.number_negative");
    }

    [Fact]
    public void Change_laesst_das_Fahrzeug_bei_einem_Fehler_unveraendert()
    {
        var vehicle = Vehicle.Create(VehicleId.New(), Truck());

        var act = () => vehicle.Change(Truck() with
        {
            VehicleNumber = 99,
            Description = "Anderer Name",
            LicensePlate = new string('X', Vehicle.LicensePlateMaxLength + 1),
            LicenseTypes = [5],
        });

        act.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("employee.vehicle.license_plate_too_long");
        vehicle.VehicleNumber.Should().Be(12);
        vehicle.Description.Should().Be("Möbelwagen 18 t");
        vehicle.LicenseTypes.Should().Equal(1, 3);
    }

    [Theory]
    [InlineData(-0.01)]
    [InlineData(100_000_000.0)]
    public void Change_lehnt_Masse_ausserhalb_des_Bereichs_ab(double value)
    {
        var vehicle = Vehicle.Create(VehicleId.New(), Truck());

        var act = () => vehicle.Change(Truck() with { TotalWeight = (decimal)value });

        act.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("employee.vehicle.total_weight_out_of_range");
    }

    [Fact]
    public void Change_lehnt_negative_Anzahl_Paletten_ab()
    {
        var vehicle = Vehicle.Create(VehicleId.New(), Truck());

        var act = () => vehicle.Change(Truck() with { PalletCount = -1 });

        act.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("employee.vehicle.pallet_count_out_of_range");
    }

    [Fact]
    public void Change_lehnt_ungueltige_Fuehrerschein_Kategorie_ab()
    {
        var vehicle = Vehicle.Create(VehicleId.New(), Truck());

        var act = () => vehicle.Change(Truck() with { LicenseTypes = [1, 0] });

        act.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("employee.vehicle.license_type_invalid");
    }

    [Fact]
    public void Change_ergaenzt_und_entfernt_nur_den_Unterschied_der_Fuehrerscheine()
    {
        var vehicle = Vehicle.Create(VehicleId.New(), Truck());
        var kept = vehicle.Licenses.Single(license => license.LicenseType == 3);

        vehicle.Change(Truck() with { LicenseTypes = [3, 4] });

        vehicle.LicenseTypes.Should().Equal(3, 4);
        vehicle.Licenses.Single(license => license.LicenseType == 3).Should().BeSameAs(kept, "eine bestehende Zeile bleibt erhalten");
    }

    [Fact]
    public void AddLicense_meldet_eine_bereits_verlangte_Kategorie()
    {
        var vehicle = Vehicle.Create(VehicleId.New(), Truck());

        vehicle.AddLicense(3, legacyId: 55).Should().BeFalse();
        vehicle.AddLicense(6, legacyId: 56).Should().BeTrue();

        vehicle.LicenseTypes.Should().Equal(1, 3, 6);
        vehicle.Licenses.Single(license => license.LicenseType == 6).LegacyId.Should().Be(56);
    }

    [Fact]
    public void Ein_Fahrzeug_kann_nicht_sein_eigener_Standard_Anhaenger_sein()
    {
        var vehicle = Vehicle.Create(VehicleId.New(), Truck());

        var viaChange = () => vehicle.Change(Truck() with { DefaultTrailerId = vehicle.Id.Value });
        var viaImport = () => vehicle.ChangeDefaultTrailer(vehicle.Id);

        viaChange.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("employee.vehicle.trailer_is_self");
        viaImport.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("employee.vehicle.trailer_is_self");
        vehicle.DefaultTrailerId.Should().BeNull();
    }

    [Fact]
    public void ChangeDefaultTrailer_setzt_und_entfernt_den_Anhaenger()
    {
        var vehicle = Vehicle.Create(VehicleId.New(), Truck());
        var trailer = VehicleId.New();

        vehicle.ChangeDefaultTrailer(trailer);
        vehicle.DefaultTrailerId.Should().Be(trailer);

        vehicle.ChangeDefaultTrailer(VehicleId.Empty);
        vehicle.DefaultTrailerId.Should().BeNull();
    }

    [Fact]
    public void LinkLegacyDrivers_haelt_nur_echte_Schluessel_fest()
    {
        var vehicle = Vehicle.Create(VehicleId.New(), Truck());

        vehicle.LinkLegacyDrivers(41, 0);

        vehicle.DriverEmployeeLegacyId.Should().Be(41);
        vehicle.DeputyDriverEmployeeLegacyId.Should().BeNull("0 heisst im Altsystem «kein Mitarbeiter»");
    }

    // ---- Zähler der Änderungen (Versionsmarke) -----------------------------

    [Fact]
    public void Create_beginnt_mit_Revision_0()
    {
        var vehicle = Vehicle.Create(VehicleId.New(), Truck());

        vehicle.Revision.Should().Be(0);
    }

    [Fact]
    public void Change_nur_der_Fuehrerscheine_erhoeht_die_Revision()
    {
        var vehicle = Vehicle.Create(VehicleId.New(), Truck());

        vehicle.Change(Truck() with { LicenseTypes = [3, 1, 4] });
        vehicle.Revision.Should().Be(1, "ein ergänzter Führerschein ändert das Fahrzeug");

        vehicle.Change(Truck() with { LicenseTypes = [4] });
        vehicle.Revision.Should().Be(2, "entfernte Führerscheine ändern das Fahrzeug");
        vehicle.LicenseTypes.Should().Equal(4);
    }

    [Fact]
    public void Change_ohne_Aenderung_erhoeht_die_Revision_nicht()
    {
        var vehicle = Vehicle.Create(VehicleId.New(), Truck() with { Mileage = 1500.5m, Remarks = "Zeile 1\nZeile 2" });

        // Dieselben Angaben in anderer Schreibweise: Leerraum, Reihenfolge und doppelte Führerscheine.
        vehicle.Change(Truck() with
        {
            Description = "  Möbelwagen  18 t ",
            Mileage = 1500.50m,
            Remarks = "Zeile 1  \r\nZeile 2\r\n",
            LicenseTypes = [1, 3, 3],
            DriverEmployeeId = Guid.Empty,
        });
        vehicle.Change(vehicle.ToData());

        vehicle.Revision.Should().Be(0);
    }

    [Fact]
    public void Change_einer_Angabe_erhoeht_die_Revision_um_eins()
    {
        var vehicle = Vehicle.Create(VehicleId.New(), Truck());

        vehicle.Change(Truck() with { Description = "Möbelwagen 26 t", LicenseTypes = [5] });

        vehicle.Revision.Should().Be(1, "eine Anfrage zählt einmal, auch wenn sie Angaben und Führerscheine ändert");
    }

    [Fact]
    public void Change_mit_Fehler_erhoeht_die_Revision_nicht()
    {
        var vehicle = Vehicle.Create(VehicleId.New(), Truck());

        var act = () => vehicle.Change(Truck() with { LicenseTypes = [5], PalletCount = -1 });

        act.Should().Throw<BusinessRuleViolationException>();
        vehicle.Revision.Should().Be(0);
    }

    [Fact]
    public void AddLicense_und_ChangeDefaultTrailer_erhoehen_die_Revision_nur_bei_einer_Aenderung()
    {
        var vehicle = Vehicle.Create(VehicleId.New(), Truck());
        var trailer = VehicleId.New();

        vehicle.AddLicense(3).Should().BeFalse();
        vehicle.ChangeDefaultTrailer(null);
        vehicle.Revision.Should().Be(0);

        vehicle.AddLicense(6).Should().BeTrue();
        vehicle.Revision.Should().Be(1);

        vehicle.ChangeDefaultTrailer(trailer);
        vehicle.ChangeDefaultTrailer(trailer);
        vehicle.Revision.Should().Be(2);
    }

    // ---- Fahrer aus der Datenübernahme -------------------------------------

    [Fact]
    public void AdoptLegacyDrivers_traegt_Fahrer_und_Stellvertreter_ein_und_laesst_alles_andere_stehen()
    {
        var vehicle = Vehicle.Create(VehicleId.New(), Truck());
        vehicle.LinkLegacyDrivers(41, 42);
        var before = vehicle.ToData();
        var revision = vehicle.Revision;
        var driver = Guid.NewGuid();
        var deputy = Guid.NewGuid();

        var linked = vehicle.AdoptLegacyDrivers(driver, deputy);

        linked.Driver.Should().BeTrue();
        linked.Deputy.Should().BeTrue();
        vehicle.DriverEmployeeId.Should().Be(driver);
        vehicle.DeputyDriverEmployeeId.Should().Be(deputy);
        vehicle.DriverEmployeeLegacyId.Should().Be(41, "der alte Schlüssel zeigt weiter, woher der Fahrer stammt");
        vehicle.DeputyDriverEmployeeLegacyId.Should().Be(42);
        vehicle.Revision.Should().Be(revision + 1);
        vehicle.ToData().Should().BeEquivalentTo(
            before with { DriverEmployeeId = driver, DeputyDriverEmployeeId = deputy },
            options => options.ComparingRecordsByMembers());
    }

    [Fact]
    public void AdoptLegacyDrivers_traegt_nur_ein_wo_ein_alter_Schluessel_steht_und_noch_niemand_eingetragen_ist()
    {
        var chosen = Guid.NewGuid();
        var vehicle = Vehicle.Create(VehicleId.New(), Truck() with { DriverEmployeeId = chosen });
        vehicle.LinkLegacyDrivers(41, null);
        var revision = vehicle.Revision;

        var linked = vehicle.AdoptLegacyDrivers(Guid.NewGuid(), Guid.NewGuid());

        linked.Driver.Should().BeFalse();
        linked.Deputy.Should().BeFalse();
        vehicle.DriverEmployeeId.Should().Be(chosen, "ein eingetragener Fahrer wird nicht überschrieben");
        vehicle.DeputyDriverEmployeeId.Should().BeNull("ohne alten Schlüssel gibt es nichts zu übernehmen");
        vehicle.Revision.Should().Be(revision);
    }

    [Fact]
    public void AdoptLegacyDrivers_ohne_Mitarbeiter_aendert_nichts()
    {
        var vehicle = Vehicle.Create(VehicleId.New(), Truck());
        vehicle.LinkLegacyDrivers(41, 42);
        var revision = vehicle.Revision;

        var linked = vehicle.AdoptLegacyDrivers(null, Guid.Empty);

        linked.Driver.Should().BeFalse();
        linked.Deputy.Should().BeFalse();
        vehicle.DriverEmployeeId.Should().BeNull();
        vehicle.DeputyDriverEmployeeId.Should().BeNull();
        vehicle.Revision.Should().Be(revision);
    }

    [Fact]
    public void Ein_vom_Benutzer_geleerter_Fahrer_wird_nicht_wieder_uebernommen()
    {
        var driver = Guid.NewGuid();
        var deputy = Guid.NewGuid();
        var vehicle = Vehicle.Create(VehicleId.New(), Truck());
        vehicle.LinkLegacyDrivers(41, 42);
        vehicle.AdoptLegacyDrivers(driver, deputy);

        // Der Benutzer leert den Fahrer; der Stellvertreter bleibt.
        vehicle.Change(vehicle.ToData() with { DriverEmployeeId = null });

        vehicle.DriverEmployeeId.Should().BeNull();
        vehicle.DriverEmployeeLegacyId.Should().BeNull("der Benutzer hat entschieden; der alte Schlüssel entfällt");
        vehicle.DeputyDriverEmployeeLegacyId.Should().Be(42);

        // Ein erneuter Lauf der Datenübernahme.
        var linked = vehicle.AdoptLegacyDrivers(driver, deputy);

        linked.Driver.Should().BeFalse();
        linked.Deputy.Should().BeFalse();
        vehicle.DriverEmployeeId.Should().BeNull();
        vehicle.DeputyDriverEmployeeId.Should().Be(deputy);
    }

    [Fact]
    public void Ein_vom_Benutzer_geaenderter_Fahrer_verliert_den_alten_Schluessel()
    {
        var chosen = Guid.NewGuid();
        var vehicle = Vehicle.Create(VehicleId.New(), Truck());
        vehicle.LinkLegacyDrivers(41, 42);
        vehicle.AdoptLegacyDrivers(Guid.NewGuid(), null);

        // Der Benutzer wählt einen anderen Fahrer und trägt selbst einen Stellvertreter ein,
        // bevor dessen Mitarbeiter übernommen ist.
        vehicle.Change(vehicle.ToData() with { DriverEmployeeId = chosen, DeputyDriverEmployeeId = chosen });

        vehicle.DriverEmployeeId.Should().Be(chosen);
        vehicle.DriverEmployeeLegacyId.Should().BeNull();
        vehicle.DeputyDriverEmployeeLegacyId.Should().BeNull();
    }

    [Fact]
    public void Eine_Aenderung_ohne_den_Fahrer_laesst_die_alten_Schluessel_stehen()
    {
        var driver = Guid.NewGuid();
        var vehicle = Vehicle.Create(VehicleId.New(), Truck());
        vehicle.LinkLegacyDrivers(41, 42);

        // Der Mitarbeiter ist noch nicht übernommen; der Benutzer ändert inzwischen anderes.
        vehicle.Change(vehicle.ToData() with { Description = "Möbelwagen 26 t", LicenseTypes = [4] });

        vehicle.DriverEmployeeLegacyId.Should().Be(41);
        vehicle.DeputyDriverEmployeeLegacyId.Should().Be(42);
        var linked = vehicle.AdoptLegacyDrivers(driver, null);
        linked.Driver.Should().BeTrue();
        linked.Deputy.Should().BeFalse();
        vehicle.DriverEmployeeId.Should().Be(driver);

        // Auch danach: Wer den Fahrer unverändert zurückgibt, behält den Schlüssel.
        vehicle.Change(vehicle.ToData() with { Description = "Möbelwagen 32 t" });
        vehicle.DriverEmployeeLegacyId.Should().Be(41);
    }

    [Fact]
    public void ToData_liefert_die_gespeicherten_Angaben()
    {
        var source = Truck() with
        {
            Seats = "2 + 1",
            Payload = "9500",
            ExternalLength = 9.5m,
            HasMotorwaySticker = true,
            TyreFrontWinter = "315/70 R22.5",
            InspectionDate = new DateOnly(2026, 5, 4),
        };
        var vehicle = Vehicle.Create(VehicleId.New(), source);

        var data = vehicle.ToData();

        data.Seats.Should().Be("2 + 1");
        data.Payload.Should().Be("9500");
        data.ExternalLength.Should().Be(9.5m);
        data.HasMotorwaySticker.Should().BeTrue();
        data.TyreFrontWinter.Should().Be("315/70 R22.5");
        data.InspectionDate.Should().Be(new DateOnly(2026, 5, 4));
        data.LicenseTypes.Should().Equal(1, 3);

        // Aus den gelesenen Angaben entsteht wieder dasselbe Fahrzeug.
        var copy = Vehicle.Create(VehicleId.New(), data);
        copy.ToData().Should().BeEquivalentTo(data, options => options.ComparingRecordsByMembers());
    }
}

public sealed class VehicleLeaveTests
{
    private static readonly VehicleId Truck = VehicleId.New();
    private static readonly DateOnly Day = new(2026, 11, 16);

    [Fact]
    public void Create_ohne_Zeiten_gilt_den_ganzen_Tag()
    {
        var leave = VehicleLeave.Create(VehicleLeaveId.New(), Truck, 1, Day, null, null, legacyId: 9);

        leave.VehicleId.Should().Be(Truck);
        leave.LeaveType.Should().Be(1);
        leave.Date.Should().Be(Day);
        leave.IsWholeDay.Should().BeTrue();
        leave.LegacyId.Should().Be(9);
    }

    [Fact]
    public void Create_verlangt_Id_und_Fahrzeug()
    {
        var withoutId = () => VehicleLeave.Create(VehicleLeaveId.Empty, Truck, 1, Day, null, null);
        var withoutVehicle = () => VehicleLeave.Create(VehicleLeaveId.New(), VehicleId.Empty, 1, Day, null, null);

        withoutId.Should().Throw<ArgumentException>();
        withoutVehicle.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Change_uebernimmt_Grund_Tag_und_Zeiten()
    {
        var leave = VehicleLeave.Create(VehicleLeaveId.New(), Truck, 1, Day, null, null);

        leave.Change(3, Day.AddDays(1), new TimeOnly(7, 30), new TimeOnly(12, 0));

        leave.LeaveType.Should().Be(3);
        leave.Date.Should().Be(Day.AddDays(1));
        leave.TimeFrom.Should().Be(new TimeOnly(7, 30));
        leave.TimeTo.Should().Be(new TimeOnly(12, 0));
        leave.IsWholeDay.Should().BeFalse();
    }

    [Fact]
    public void Change_lehnt_nur_eine_der_beiden_Zeiten_ab()
    {
        var leave = VehicleLeave.Create(VehicleLeaveId.New(), Truck, 1, Day, null, null);

        var act = () => leave.Change(1, Day, new TimeOnly(8, 0), null);

        act.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("employee.vehicle_leave.time_incomplete");
    }

    [Theory]
    [InlineData(12, 12)]
    [InlineData(12, 8)]
    public void Change_lehnt_ein_Ende_ab_das_nicht_nach_dem_Beginn_liegt(int fromHour, int toHour)
    {
        var leave = VehicleLeave.Create(VehicleLeaveId.New(), Truck, 1, Day, null, null);

        var act = () => leave.Change(1, Day, new TimeOnly(fromHour, 0), new TimeOnly(toHour, 0));

        act.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("employee.vehicle_leave.time_order");
    }

    [Fact]
    public void Change_lehnt_negativen_Grund_und_fehlenden_Tag_ab()
    {
        var leave = VehicleLeave.Create(VehicleLeaveId.New(), Truck, 1, Day, null, null);

        var negativeType = () => leave.Change(-1, Day, null, null);
        var withoutDay = () => leave.Change(1, default, null, null);

        negativeType.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("employee.vehicle_leave.type_invalid");
        withoutDay.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("employee.vehicle_leave.date_missing");
        leave.LeaveType.Should().Be(1);
        leave.Date.Should().Be(Day);
    }
}
