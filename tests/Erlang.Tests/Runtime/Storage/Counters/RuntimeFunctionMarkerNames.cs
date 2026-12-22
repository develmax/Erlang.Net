namespace Erlang.Tests;

internal static class RuntimeFunctionMarkerNames
{
    internal const string Module = "counter_function364";
    internal const string Make = "make";
    internal const string Source = "-module(counter_function364). -export([make/1]). make(N)->fun(X)->N+X end.";
    internal const string Descriptor = "HasRuntimeLocalTransferDescriptor";
    internal const string FunctionGate = "gate";
    internal const string BeamModule = "beam_fixture_closure";
    internal const string BeamSuffix = ".beam";
    internal const string Separator = ".";
    internal const string BeamHash = "FD49A3886DB38D91D5C65D92C16C03A637E5F12F8BDA5239F9DDAB907111C82C";
    internal const string Failure = "Genuine source/BEAM descriptor transfer or opaque Host metadata distinction failed.";
    internal const string Refused = "A local function has no admitted source or BEAM reconstruction descriptor.";
    internal const int Seed = 5;
    internal const int Argument = 7;
    internal const int Result = 12;
}
