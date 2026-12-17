using FluentValidation;
using Helios.Modules.Warehouse.Domain.Wms.Devices;
using Helios.Modules.Warehouse.Domain.Wms.Devices.Rules;

namespace Helios.Modules.Warehouse.Application.Wms.Devices.Setup;

/// <summary>Felder einer Barcode-Regel (Entwurf 3.3); Pflicht, Längen und Bereich prüft auch die Domäne.</summary>
public sealed class SaveBarcodeRuleValidator : AbstractValidator<SaveBarcodeRule>
{
    public SaveBarcodeRuleValidator()
    {
        RuleFor(command => command.Id).NotEqual(Guid.Empty).WithMessage("Die Regel ist ungültig.");
        RuleFor(command => command.ExpectedVersion)
            .NotEqual(ScannerSetupLimits.NoVersion)
            .When(command => command.Id is not null)
            .WithMessage("Beim Ändern ist die Versionsmarke Pflicht.");
        RuleFor(command => command.Pattern)
            .Must(pattern => !string.IsNullOrWhiteSpace(pattern))
            .WithMessage("Die Kennung ist ein Pflichtfeld.");
        RuleFor(command => command.Pattern)
            .Must(pattern => (pattern ?? string.Empty).Trim().Length <= BarcodeRule.PatternMaxLength)
            .WithMessage($"Die Kennung darf höchstens {BarcodeRule.PatternMaxLength} Zeichen lang sein.");
        RuleFor(command => command.Note)
            .Must(note => (note ?? string.Empty).Trim().Length <= BarcodeRule.NoteMaxLength)
            .WithMessage($"Die Bemerkung darf höchstens {BarcodeRule.NoteMaxLength} Zeichen lang sein.");
        RuleFor(command => command.SortOrder)
            .InclusiveBetween(0, BarcodeRule.MaxSortOrder)
            .WithMessage($"Die Reihenfolge muss zwischen 0 und {BarcodeRule.MaxSortOrder} liegen.");
        RuleFor(command => command.MatchKind).IsInEnum().WithMessage("Die Art der Regel ist unbekannt.");
        RuleFor(command => command.Transform).IsInEnum().WithMessage("Die Umformung ist unbekannt.");
    }
}

/// <summary>Eine Barcode-Regel mit der Versionsmarke des gelesenen Stands.</summary>
public sealed class DeleteBarcodeRuleValidator : AbstractValidator<DeleteBarcodeRule>
{
    public DeleteBarcodeRuleValidator()
    {
        RuleFor(command => command.Id).NotEmpty().WithMessage("Die Regel ist ein Pflichtfeld.");
        RuleFor(command => command.ExpectedVersion).NotEqual(ScannerSetupLimits.NoVersion).WithMessage("Beim Löschen ist die Versionsmarke Pflicht.");
    }
}

/// <summary>Code der Probe; die Länge nach der Bereinigung prüft der Handler (WR-S10).</summary>
public sealed class TestBarcodeRulesValidator : AbstractValidator<TestBarcodeRules>
{
    /// <summary>Höchstlänge vor der Bereinigung (Leer- und Steuerzeichen fallen weg).</summary>
    public const int MaxRawLength = 4 * ScanText.MaxLength;

    public TestBarcodeRulesValidator()
    {
        RuleFor(query => query.Code)
            .Must(code => !string.IsNullOrWhiteSpace(code))
            .WithMessage("Der Code ist ein Pflichtfeld.");
        RuleFor(query => query.Code)
            .MaximumLength(MaxRawLength)
            .WithMessage($"Der Code darf höchstens {ScanText.MaxLength} Zeichen lang sein.");
    }
}

/// <summary>Blättern und Funktion der offenen Scanlisten.</summary>
public sealed class ListOpenScanDraftsValidator : AbstractValidator<ListOpenScanDrafts>
{
    public ListOpenScanDraftsValidator()
    {
        RuleFor(query => query.Function).IsInEnum().When(query => query.Function is not null).WithMessage("Die Funktion ist unbekannt.");
        RuleFor(query => query.Page)
            .InclusiveBetween(1, ScannerSetupLimits.MaxPage)
            .WithMessage($"Die Seite muss zwischen 1 und {ScannerSetupLimits.MaxPage} liegen.");
        RuleFor(query => query.PageSize)
            .InclusiveBetween(1, ScannerSetupLimits.MaxPageSize)
            .WithMessage($"Die Seitengrösse muss zwischen 1 und {ScannerSetupLimits.MaxPageSize} liegen.");
    }
}

/// <summary>Eine offene Scanliste.</summary>
public sealed class DiscardOpenScanDraftValidator : AbstractValidator<DiscardOpenScanDraft>
{
    public DiscardOpenScanDraftValidator()
    {
        RuleFor(command => command.Id).NotEmpty().WithMessage("Die Scanliste ist ein Pflichtfeld.");
    }
}

/// <summary>Blättern der gesperrten Etappen ohne Scanliste.</summary>
public sealed class ListLockedScanTasksValidator : AbstractValidator<ListLockedScanTasks>
{
    public ListLockedScanTasksValidator()
    {
        RuleFor(query => query.Page)
            .InclusiveBetween(1, ScannerSetupLimits.MaxPage)
            .WithMessage($"Die Seite muss zwischen 1 und {ScannerSetupLimits.MaxPage} liegen.");
        RuleFor(query => query.PageSize)
            .InclusiveBetween(1, ScannerSetupLimits.MaxPageSize)
            .WithMessage($"Die Seitengrösse muss zwischen 1 und {ScannerSetupLimits.MaxPageSize} liegen.");
    }
}

/// <summary>Etappe und Richtung der Freigabe.</summary>
public sealed class ReleaseScanTaskLockValidator : AbstractValidator<ReleaseScanTaskLock>
{
    public ReleaseScanTaskLockValidator()
    {
        RuleFor(command => command.TaskId).NotEmpty().WithMessage("Die Etappe ist ein Pflichtfeld.");
        RuleFor(command => command.Direction).IsInEnum().WithMessage("Die Richtung ist unbekannt.");
    }
}
