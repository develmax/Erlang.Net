using System.Reflection;

namespace Erlang.Tests;

internal static class EtsCompiledTestNames
{
    internal const string BasicTest = "HOST/ets-compiled419/authentic-resource-run-and-registry-rollback";
    internal const string CanonicalTest = "HOST/ets-compiled419/native-guards-independent-of-host-overrides";
    internal const string TrapTest = "HOST/ets-compiled419/residual-native-arguments-after4000-trap";
    internal const string OwnerTest = "HOST/ets-compiled419/foreign-canceled-closed-resource-authority";
    internal const string LifetimeTest = "HOST/ets-compiled419/real-program-literal-roots-retire-on-close";
    internal const string Module = "ets", Compile = "match_spec_compile", IsCompiled = "is_compiled_ms", Run = "match_spec_run_r";
    internal const string Wildcard = "_", Whole = "$_", Variable = "$1", Const = "const", Tail = "compiled_tail419", TupleOnly = "tuple_only";
    internal const string Runtime = "erlang", IntegerPredicate = "is_integer", True = "true", False = "false", Badarg = "badarg";
    internal const string Functions = "functions", Failure = "Native compiled match specification control failed";
    internal const BindingFlags Members = BindingFlags.Instance | BindingFlags.NonPublic;
    internal const int TrapRows = 4000;
}
