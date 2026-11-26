namespace Helios.Shared.Application.Business;

/// <summary>
/// Die drei Zuständigen eines Geschäftsbelegs, wie sie zwischen den Modulen heissen
/// (Geschäftskern-Vertrag, Regel K-5).
/// </summary>
/// <remarks>
/// Im eigenen Modell darf ein Modul die Felder anders nennen (Offerte: <c>ClerkUserId</c>;
/// Auftrag: <c>ExternalUserId</c>, <c>AccountManagerUserId</c>). Über die Modulgrenze geht
/// immer dieser Datensatz. Er trägt nur Ids: Namen holt jedes Modul über einen eigenen Port.
/// </remarks>
/// <param name="ResponsibleUserId">Sachbearbeiter; <c>null</c>, wenn keiner gesetzt ist.</param>
/// <param name="ConsultantUserId">Berater oder Vermittler; <c>null</c>, wenn keiner gesetzt ist.</param>
/// <param name="SalesUserId">Verkäufer; <c>null</c>, wenn keiner gesetzt ist.</param>
public sealed record BusinessResponsibles(Guid? ResponsibleUserId, Guid? ConsultantUserId, Guid? SalesUserId);
