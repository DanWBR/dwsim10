using System.Collections.Generic;
using DWSIM.Localization;

namespace DWSIM.Automation.FluentAPI.Diagnostics
{
    /// <summary>How much a finding matters.</summary>
    public enum DiagnosticSeverity
    {
        /// <summary>Worth knowing, but the run will proceed.</summary>
        Info,
        /// <summary>The run will proceed but the result is likely to disappoint.</summary>
        Warning,
        /// <summary>The run cannot produce a meaningful result until this is fixed.</summary>
        Blocker
    }

    /// <summary>One thing wrong, or suspicious, about a simulation.</summary>
    public sealed class Finding
    {
        public Finding(string code, DiagnosticSeverity severity, string objectTag, string message, string fix)
        {
            Code = code;
            Severity = severity;
            ObjectTag = objectTag ?? "";
            Message = message;
            Fix = fix ?? "";
        }

        /// <summary>Stable identifier, e.g. <c>VALVE_NO_KV</c>. See <see cref="DiagnosticCodes"/>.</summary>
        public string Code { get; }

        /// <summary>How much this matters.</summary>
        public DiagnosticSeverity Severity { get; }

        /// <summary>Tag of the object the finding is about, empty when it concerns the flowsheet as a whole.</summary>
        public string ObjectTag { get; }

        /// <summary>What is wrong, in one sentence.</summary>
        public string Message { get; }

        /// <summary>What to do about it, in one sentence.</summary>
        public string Fix { get; }

        /// <summary>Returns <c>"[SEVERITY] CODE (tag): message Fix: ..."</c>.</summary>
        public override string ToString()
        {
            var where = string.IsNullOrEmpty(ObjectTag) ? "" : " (" + ObjectTag + ")";
            var fix = string.IsNullOrEmpty(Fix) ? "" : " Fix: " + Fix;
            return "[" + Severity.ToString().ToUpperInvariant() + "] " + Code + where + ": " + Message + fix;
        }
    }

    /// <summary>
    /// The diagnostic codes this engine emits. Kept here so the tool catalogue, the documentation
    /// and the findings themselves cannot drift apart.
    /// </summary>
    public static class DiagnosticCodes
    {
        /// <summary>Every code, mapped to a one-line explanation.</summary>
        public static readonly IReadOnlyDictionary<string, string> All = new Dictionary<string, string>
        {
            // Readiness
            { "NO_SCHEDULE", L10n.T("The flowsheet doesn't have a dynamics schedule.") },
            { "NO_INTEGRATOR", L10n.T("The schedule doesn't have an integrator assigned.") },
            { "NO_DYNAMIC_MODE", L10n.T("Dynamic mode is off, so unit operations solve at steady state.") },
            { "NO_MONITORED_VARS", L10n.T("The integrator doesn't record any variables, so the run doesn't produce any series.") },
            { "NOT_SOLVED_STEADY_STATE", L10n.T("Some objects have never been solved; dynamics starts from an undefined state.") },
            { "NO_PROPERTY_PACKAGE", L10n.T("The flowsheet doesn't have a property package, so streams can't be flashed.") },
            { "NO_COMPOUNDS", L10n.T("The flowsheet doesn't have any compounds.") },
            { "MISSING_INITIAL_STATE", L10n.T("The schedule starts from a stored state that does not exist.") },
            { "TOO_MANY_STEPS", L10n.T("Duration divided by step gives an impractical number of steps.") },
            { "NO_PRESSURE_SPEC", L10n.T("The streams aren't specified by pressure, leaving the pressure-flow network underdetermined.") },
            { "ALL_FLOW_SPECS", L10n.T("Every stream is specified by flow, so pressure doesn't have anything to resolve against.") },
            { "VALVE_NO_KV", L10n.T("A valve doesn't have a flow coefficient, so it cannot pass a computed flow.") },
            { "VALVE_PRESSURE_DROP_MODE", L10n.T("A valve is in a pressure-drop mode, so it cannot compute its own flow.") },
            { "VALVE_OPENING_IGNORED", L10n.T("A valve passes its full Kv at any opening, so closing it doesn't do anything.") },
            { "VESSEL_NO_VOLUME", L10n.T("A vessel or tank doesn't have a volume, so it doesn't hold anything up or add any lag.") },
            { "PID_UNBOUND", L10n.T("A controller is missing its process or manipulated variable.") },
            { "PID_LIMITS_INVALID", L10n.T("A controller's output minimum is not below its maximum.") },
            { "PID_INACTIVE", L10n.T("A controller is switched off or in manual, so the loop is open.") },
            { "UNSUPPORTED_OBJECT", L10n.T("An object doesn't have a dynamic model and is solved at steady state every step.") },
            { "MODE_NOT_SUPPORTED_DYNAMIC", L10n.T("An object is in a calculation mode its dynamic model refuses, and will throw on the first step.") },
            { "PID_ZERO_SETPOINT", L10n.T("A controller's setpoint is zero, and its output is scaled by the setpoint, so the loop doesn't have any authority.") },

            // Post-run
            { "SOLVER_EXCEPTION", L10n.T("The solver raised an exception and the run stopped early.") },
            { "NAN_IN_SERIES", L10n.T("A recorded series contains NaN or infinity.") },
            { "DIVERGENT", L10n.T("A recorded series grew without bound.") },
            { "SUSTAINED_OSCILLATION", L10n.T("A series oscillates without decaying.") },
            { "MV_SATURATED", L10n.T("A controller sat at its output limit for most of the run.") },
            { "STEP_TOO_LARGE_TRANSIENT", L10n.T("A series jumps by more than half its range between adjacent steps.") },
            { "SLOW_STEP", L10n.T("Each step took more than a second of wall time.") },
            { "PID_ACTION_INVERTED", L10n.T("A controller consistently moved its output in the direction that increases the error.") },
            { "RUN_ABORTED", L10n.T("The run stopped before reaching the configured duration.") },
            { "NOT_SETTLED", L10n.T("A series had not settled by the end of the run.") }
        };
    }

}
