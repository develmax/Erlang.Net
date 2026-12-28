namespace Erlang.Tests;

internal static class BeamExceptionProjectionNames
{
    internal const string Admits = "runtime/beam-exception-projection/triple-to-typed-registers";
    internal const string Shape = "runtime/beam-exception-projection/deny-observable-triple";
    internal const string Slots = "runtime/beam-exception-projection/deny-invalid-target-slots";
    internal const string Executes = "runtime/beam-exception-projection/values-and-cooked-traces";
    internal const string Module = "trace_projection";
    internal const string Function = "run";
    internal const string Image = "Erlang.Tests.Resources.Beam.trace_projection.beam";
    internal const string Oracle = "Erlang.Tests.Resources.Beam.trace_projection.etf";
    internal const string ImageHash = "5967811249B4902192FB03E73627C80E440B5CF7B4EAA30AD459CEF0C733E0B1";
    internal const string OracleHash = "AF2ACBD0FD8CED9F7F508D1A1AC19F900DACE925E4ADC931205EA705F0B732CA";
    internal const string Failure = "Invalid BEAM exception projection.";
    internal const int FrameSlots = 3;
    internal const int CaseCount = 16;
    internal const int ClassOffset = 3;
    internal const int ReasonOffset = 4;
    internal const int TraceOffset = 5;
    internal const int HeapOffset = -1;
    internal const int CheckOffset = 1;
    internal const int ArityOffset = 2;
    internal static readonly TimeSpan Deadline = TimeSpan.FromSeconds(20);
}
