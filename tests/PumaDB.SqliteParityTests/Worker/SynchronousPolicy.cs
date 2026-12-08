using System.Text.RegularExpressions;

namespace PumaDB.SqliteParity;

public static class SynchronousPolicy
{
    // Only admitted logical ports opt in. Harness resource/fault scenarios retain
    // their original defaults. Conservative text matching may exclude additional
    // cases, but must not change explicit PRAGMAs or file/lifecycle contracts.
    public static bool Applicable(Scenario scenario) =>
        !scenario.File && !scenario.Temporary && scenario.Backend == "bcl" &&
        scenario.Steps.All(step => step.Connection == "main" &&
            step.Kind is "query" or "nonquery" or "register" or "unregister" && step.Api is null) &&
        !scenario.Steps.Any(step => Regex.IsMatch(step.Sql,
            @"(?i)\b(PRAGMA|pragma_[a-z0-9_]+|ATTACH|DETACH|VACUUM)\b"));

    public static Scenario Logical(Scenario scenario) => scenario with { LogicalSynchronization = Applicable(scenario) };
}
