using FluentAssertions;
using Helios.Modules.Project.Domain.DossierSteps;

namespace Helios.Modules.Project.Tests.DossierSteps;

/// <summary>Entscheidungstabelle der Schritte (Entwurf «Dossier», Abschnitt 4.2).</summary>
public sealed class DossierChecklistRulesTests
{
    private static int _next;

    private static ChecklistRunStep Step(
        int sortOrder,
        bool required = false,
        bool userInput = false,
        bool done = false,
        bool notNeeded = false,
        Guid? pointId = null) =>
        new(
            Guid.CreateVersion7(),
            sortOrder,
            pointId ?? Guid.Parse($"00000000-0000-0000-0000-{Interlocked.Increment(ref _next):D12}"),
            required,
            userInput,
            done,
            notNeeded);

    private static ChecklistRunStepState StateOf(IReadOnlyList<ChecklistRunStepState> states, ChecklistRunStep step) =>
        states.Single(state => state.StepId == step.StepId);

    // ---- Reihenfolge -----------------------------------------------------

    [Fact]
    public void InOrder_sortiert_nach_Sortierung_dann_nach_Id_des_Punktes()
    {
        var lowPoint = Guid.Parse("00000000-0000-0000-0000-000000000001");
        var highPoint = Guid.Parse("00000000-0000-0000-0000-000000000002");
        var third = Step(30);
        var secondHigh = Step(20, pointId: highPoint);
        var secondLow = Step(20, pointId: lowPoint);
        var first = Step(10);

        var ordered = DossierChecklistRules.InOrder([third, secondHigh, first, secondLow]);

        ordered.Should().Equal(first, secondLow, secondHigh, third);
    }

    // ---- Entscheidungstabelle --------------------------------------------

    [Fact]
    public void Nicht_zwingender_Schritt_ist_frei_und_seine_Aktion_frei_ohne_Benutzereingabe()
    {
        var step = Step(1);

        var state = DossierChecklistRules.Evaluate([step]).Single();

        state.Should().Be(new ChecklistRunStepState(step.StepId, CanSetDone: true, IsActionEnabled: true, IsInChain: false));
    }

    [Fact]
    public void Nicht_zwingender_Schritt_mit_Benutzereingabe_gibt_die_Aktion_erst_nach_erledigt_frei()
    {
        var open = Step(1, userInput: true);
        var done = Step(2, userInput: true, done: true);

        var states = DossierChecklistRules.Evaluate([open, done]);

        StateOf(states, open).Should().Be(new ChecklistRunStepState(open.StepId, true, false, false));
        StateOf(states, done).Should().Be(new ChecklistRunStepState(done.StepId, true, true, false));
    }

    [Fact]
    public void Erster_zwingender_Schritt_der_Kette_ist_frei()
    {
        var optional = Step(1, done: false);
        var first = Step(2, required: true, userInput: true);

        var state = StateOf(DossierChecklistRules.Evaluate([optional, first]), first);

        state.Should().Be(new ChecklistRunStepState(first.StepId, CanSetDone: true, IsActionEnabled: true, IsInChain: true));
    }

    [Fact]
    public void Zwingender_Schritt_ist_frei_wenn_der_vorherige_der_Kette_erledigt_ist()
    {
        var first = Step(1, required: true, done: true);
        var second = Step(2, required: true);

        var state = StateOf(DossierChecklistRules.Evaluate([first, second]), second);

        state.CanSetDone.Should().BeTrue();
        state.IsActionEnabled.Should().BeTrue();
        state.IsInChain.Should().BeTrue();
    }

    [Fact]
    public void Zwingender_Schritt_ist_gesperrt_wenn_der_vorherige_der_Kette_nicht_erledigt_ist()
    {
        var first = Step(1, required: true);
        var second = Step(2, required: true);

        var state = StateOf(DossierChecklistRules.Evaluate([first, second]), second);

        state.Should().Be(new ChecklistRunStepState(second.StepId, CanSetDone: false, IsActionEnabled: false, IsInChain: true));
    }

    [Fact]
    public void Nicht_zwingende_Schritte_unterbrechen_die_Kette_nicht()
    {
        var first = Step(1, required: true);
        var optional = Step(2, done: true);
        var second = Step(3, required: true);

        var state = StateOf(DossierChecklistRules.Evaluate([first, optional, second]), second);

        state.CanSetDone.Should().BeFalse("der vorherige Schritt der Kette ist der erste, und der ist nicht erledigt");
    }

    [Fact]
    public void Ein_erledigter_spaeterer_Schritt_gibt_einen_gesperrten_nicht_frei()
    {
        // Folge einer Inkonsistenz (z. B. «nicht benötigt» wieder zurückgenommen): massgebend ist
        // allein der unmittelbar vorherige Schritt der Kette.
        var first = Step(1, required: true);
        var second = Step(2, required: true, done: true);
        var third = Step(3, required: true);

        var states = DossierChecklistRules.Evaluate([first, second, third]);

        StateOf(states, second).CanSetDone.Should().BeFalse();
        StateOf(states, third).CanSetDone.Should().BeTrue("der vorherige Schritt der Kette ist erledigt");
    }

    [Fact]
    public void Nicht_benoetigter_zwingender_Schritt_verlaesst_die_Kette_und_verhaelt_sich_wie_ein_nicht_zwingender()
    {
        var first = Step(1, required: true, userInput: true, notNeeded: true);
        var second = Step(2, required: true);

        var states = DossierChecklistRules.Evaluate([first, second]);

        StateOf(states, first).Should().Be(new ChecklistRunStepState(first.StepId, true, false, false));
        StateOf(states, second).Should().Be(
            new ChecklistRunStepState(second.StepId, true, true, true),
            "der erste Schritt steht nicht mehr in der Kette, der zweite ist jetzt ihr erster");
    }

    [Fact]
    public void Kette_ueberspringt_nicht_benoetigte_Schritte_und_fragt_den_vorherigen_der_Kette()
    {
        var first = Step(1, required: true, done: true);
        var skipped = Step(2, required: true, notNeeded: true);
        var third = Step(3, required: true);
        var fourth = Step(4, required: true);

        var states = DossierChecklistRules.Evaluate([first, skipped, third, fourth]);

        StateOf(states, skipped).IsInChain.Should().BeFalse();
        StateOf(states, third).CanSetDone.Should().BeTrue("vor ihm steht in der Kette der erledigte erste Schritt");
        StateOf(states, fourth).CanSetDone.Should().BeFalse("der dritte ist nicht erledigt");
    }

    [Fact]
    public void Evaluate_liefert_je_Schritt_einen_Zustand_in_derselben_Reihenfolge()
    {
        var steps = new[] { Step(1), Step(2, required: true), Step(3, required: true) };

        var states = DossierChecklistRules.Evaluate(steps);

        states.Select(state => state.StepId).Should().Equal(steps.Select(step => step.StepId));
    }

    [Fact]
    public void Evaluate_einer_leeren_Liste_ist_leer()
    {
        DossierChecklistRules.Evaluate([]).Should().BeEmpty();
    }

    // ---- Zurücknehmen -----------------------------------------------------

    [Fact]
    public void Zuruecknehmen_eines_zwingenden_Schritts_setzt_die_folgenden_erledigten_zwingenden_zurueck()
    {
        var before = Step(1, required: true, done: true);
        var undone = Step(2, required: true, done: true);
        var optionalDone = Step(3, done: true);
        var laterDone = Step(4, required: true, done: true);
        var laterOpen = Step(5, required: true);
        var notNeededDone = Step(6, required: true, done: true, notNeeded: true);

        var reset = DossierChecklistRules.StepsToResetWhenUndone(
            [before, undone, optionalDone, laterDone, laterOpen, notNeededDone],
            undone.StepId);

        reset.Should().Equal(laterDone.StepId, notNeededDone.StepId);
    }

    [Fact]
    public void Zuruecknehmen_eines_nicht_zwingenden_Schritts_betrifft_keinen_anderen()
    {
        var undone = Step(1, done: true);
        var later = Step(2, required: true, done: true);

        DossierChecklistRules.StepsToResetWhenUndone([undone, later], undone.StepId).Should().BeEmpty();
    }

    [Fact]
    public void Zuruecknehmen_eines_unbekannten_Schritts_betrifft_keinen()
    {
        var later = Step(1, required: true, done: true);

        DossierChecklistRules.StepsToResetWhenUndone([later], Guid.NewGuid()).Should().BeEmpty();
    }

    [Fact]
    public void Nach_dem_Zuruecknehmen_ist_der_naechste_Schritt_der_Kette_gesperrt()
    {
        var first = Step(1, required: true, done: false);
        var second = Step(2, required: true, done: false);

        // Stand nach dem Zurücknehmen des ersten: der zweite ist nicht mehr frei.
        StateOf(DossierChecklistRules.Evaluate([first, second]), second).CanSetDone.Should().BeFalse();
    }
}
