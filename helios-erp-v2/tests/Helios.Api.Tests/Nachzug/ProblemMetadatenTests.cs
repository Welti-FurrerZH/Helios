using FluentAssertions;
using FluentResults;
using Helios.Shared.Api;
using Helios.Shared.Application.Errors;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Helios.Api.Tests.Nachzug;

/// <summary>
/// Nachzug N2, Punkt 4 (A-ablauf offen 4, gemeinsame Datei): Die Problem-Antwort gibt je Fehler neben
/// «rule» die Metadaten «lineSequences» und «orderPositionIds» weiter, damit die Maske «Rechnung» die
/// genannten Positionen markieren kann. Alle übrigen Metadaten bleiben auf dem Server.
/// </summary>
public sealed class ProblemMetadatenTests
{
    private static readonly Guid PositionA = Guid.Parse("0f3c2a61-8d1e-4b7a-9c55-1a2b3c4d7401");
    private static readonly Guid PositionB = Guid.Parse("0f3c2a61-8d1e-4b7a-9c55-1a2b3c4d7402");

    private static Dictionary<string, object?> FirstEntry(params IError[] errors)
    {
        var result = ResultProblem.ToObjectResult(Result.Fail(errors), new DefaultHttpContext());
        var problem = result.Value.Should().BeOfType<ProblemDetails>().Subject;
        var entries = problem.Extensions["errors"].Should().BeOfType<Dictionary<string, object?>[]>().Subject;
        return entries[0];
    }

    [Fact]
    public void Positionen_und_Auftragspositionen_gehen_mit_der_Regel_hinaus_andere_Metadaten_nicht()
    {
        var error = new BusinessRuleError("Position 3: Die Auftragsposition ist gelöscht.");
        error.WithMetadata(BusinessRuleError.RuleMetadataKey, "invoice.invoice.order_positions_changed");
        error.WithMetadata(ResultProblem.LineSequencesMetadataKey, new[] { 3, 5 });
        error.WithMetadata(ResultProblem.OrderPositionIdsMetadataKey, new[] { PositionA, PositionB });
        error.WithMetadata("command", "MarkInvoiced");
        error.WithMetadata("entityType", "OrderPosition");

        var entry = FirstEntry(error);

        entry["rule"].Should().Be("invoice.invoice.order_positions_changed");
        entry["lineSequences"].Should().BeEquivalentTo(new[] { 3, 5 });
        entry["orderPositionIds"].Should().BeEquivalentTo(new[] { PositionA, PositionB });
        entry.Keys.Should().BeEquivalentTo("code", "message", "rule", "lineSequences", "orderPositionIds");
    }

    [Fact]
    public void Ein_anderer_Wert_unter_diesen_Namen_geht_nicht_hinaus()
    {
        var error = new BusinessRuleError("Eine Regel ist verletzt.");
        error.WithMetadata(ResultProblem.LineSequencesMetadataKey, "3, 5");
        error.WithMetadata(ResultProblem.OrderPositionIdsMetadataKey, new { Secret = "x" });

        var entry = FirstEntry(error);

        entry.Keys.Should().BeEquivalentTo("code", "message");
    }

    [Fact]
    public void Die_Namen_entsprechen_den_Metadaten_der_Rechnung()
    {
        ResultProblem.LineSequencesMetadataKey.Should().Be("lineSequences");
        ResultProblem.OrderPositionIdsMetadataKey.Should().Be("orderPositionIds");
    }
}
