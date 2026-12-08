using FluentValidation;

namespace Helios.Modules.Warehouse.Application.CustomerStorage.Corrections;

/// <summary>Suche (R-KL-40); ob ein Kriterium gesetzt ist, prüft der Handler (Regel).</summary>
public sealed class SearchCorrectionGoodsValidator : AbstractValidator<SearchCorrectionGoods>
{
    public SearchCorrectionGoodsValidator()
    {
        RuleFor(query => query.OrderNumber)
            .GreaterThan(0)
            .When(query => query.OrderNumber is not null)
            .WithMessage("Die Auftrags-Nr. muss grösser als 0 sein.");
        RuleFor(query => query.Page)
            .LessThanOrEqualTo(GoodsCorrectionLimits.MaxPage)
            .WithMessage($"Die Seite darf höchstens {GoodsCorrectionLimits.MaxPage} sein.");
    }
}

/// <summary>Laden (R-KL-41): 1 bis 200 verschiedene Güter.</summary>
public sealed class LoadGoodsCorrectionValidator : AbstractValidator<LoadGoodsCorrection>
{
    public LoadGoodsCorrectionValidator()
    {
        RuleFor(query => query.GoodIds)
            .NotNull()
            .Must(ids => ids is { Count: > 0 and <= GoodsCorrectionLimits.MaxGoods } && ids.All(id => id != Guid.Empty) && ids.Distinct().Count() == ids.Count)
            .WithMessage($"Bitte 1 bis {GoodsCorrectionLimits.MaxGoods} verschiedene Güter wählen.");
    }
}

/// <summary>Speichern (R-KL-42): 1 bis 5000 verschiedene Journalzeilen.</summary>
public sealed class CorrectGoodsJournalValidator : AbstractValidator<CorrectGoodsJournal>
{
    public CorrectGoodsJournalValidator()
    {
        RuleFor(command => command.Rows)
            .NotNull()
            .Must(rows => rows is { Count: > 0 and <= GoodsCorrectionLimits.MaxCorrections })
            .WithMessage($"Bitte 1 bis {GoodsCorrectionLimits.MaxCorrections} Journalzeilen speichern.")
            .Must(rows => rows is null || rows.All(row => row is not null && row.Id != Guid.Empty))
            .WithMessage("Jede Zeile braucht eine Journalzeile.")
            .Must(rows => rows is null || rows.Where(row => row is not null).Select(row => row.Id).Distinct().Count() == rows.Count(row => row is not null))
            .WithMessage("Eine Journalzeile darf nur einmal vorkommen.");

        // Valuta und Textlänge prüft die Domäne (GoodsJournalEntry.Correct): ein übernommener überlanger Text bleibt
        // erlaubt, solange er nicht geändert wird.
    }
}
