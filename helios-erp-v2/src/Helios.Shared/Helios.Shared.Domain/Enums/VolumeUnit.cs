namespace Helios.Shared.Domain.Enums;

/// <summary>Masseinheiten für Volumina in der Umzugs- und Lagerlogistik.</summary>
public enum VolumeUnit
{
    /// <summary>Kubikmeter (Basiseinheit).</summary>
    CubicMeter = 0,

    /// <summary>Kubikfuss (0.0283168466 m³) – relevant für Übersee-Container.</summary>
    CubicFoot = 1,

    /// <summary>Liter (0.001 m³).</summary>
    Liter = 2,
}
