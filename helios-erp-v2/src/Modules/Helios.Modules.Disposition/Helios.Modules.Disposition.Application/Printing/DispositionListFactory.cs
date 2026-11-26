namespace Helios.Modules.Disposition.Application.Printing;

/// <summary>
/// Wählt zur Liste ihre Fabrik (Entwurf Disposition 5.6). Reine Funktion: Jede Fabrik liest nur,
/// was in <see cref="DispositionListData"/> steht, filtert und ordnet wie die Prozedur des Originals
/// und ändert nichts.
/// </summary>
public static class DispositionListFactory
{
    /// <summary>Baut das Druckdokument der Liste.</summary>
    /// <exception cref="ArgumentOutOfRangeException">Die Liste gibt es nicht.</exception>
    public static DispositionListDocument Build(DispositionListData data)
    {
        ArgumentNullException.ThrowIfNull(data);
        return data.Kind switch
        {
            DispositionListKind.ProposalAll or DispositionListKind.ProposalTimed or DispositionListKind.ProposalUntimed => ProposalListFactory.Build(data),
            DispositionListKind.DefinitiveDay => DefinitiveDayListFactory.Build(data),
            DispositionListKind.OrderList => OrderListFactory.Build(data),
            DispositionListKind.Wishes => WishListFactory.Build(data),
            DispositionListKind.LoadUnload => LoadUnloadListFactory.Build(data),
            DispositionListKind.DefinitiveByEmployee => EmployeeAssignmentListFactory.Build(data),
            DispositionListKind.DefinitiveByResourceDay => ResourceDayListFactory.Build(data),
            _ => throw new ArgumentOutOfRangeException(nameof(data), data.Kind, "Diese Liste gibt es nicht."),
        };
    }
}
