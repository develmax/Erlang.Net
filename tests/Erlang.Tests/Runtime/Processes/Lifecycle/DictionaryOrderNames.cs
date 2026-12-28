namespace Erlang.Tests;

internal static class DictionaryOrderNames
{
    internal const string UpdatesCase = "runtime/process-dictionary/boxed-immediate-transitions";
    internal const string AtomTableCase = "runtime/process-dictionary/active-atom-table";
    internal const string TransitionModule = "dictionary_transition";
    internal const string Replace = "replace";
    internal const int TransitionRows = 60;
    internal const string GuestExecution = "OwnedExecutionEnabled683";
    internal const string Undefined = "undefined";
    internal const string Reused = "reused";
    internal const string Collected = "true";
    internal static readonly string[] ProbeAtoms =
    [
        "dictionary_probe_atom_a", "dictionary_probe_atom_b", "dictionary_probe_atom_c", "dictionary_probe_atom_d",
        "dictionary_probe_atom_e", "dictionary_probe_atom_f", "dictionary_probe_atom_g", "dictionary_probe_atom_h"
    ];
}
