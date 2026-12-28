namespace Erlang.Tests;

internal static class CallTypeOtpTestNames
{
    internal const string Integers = "runtime/call-types/integer-range-through-bounds";
    internal const string Signed = "runtime/call-types/negative-divisor-limit";
    internal const string Short = "runtime/call-types/spawn-request-arity-limit";
    internal const string Improper = "runtime/call-types/improper-list-falls-through-guard";
    internal const string Index = "runtime/call-types/keyfind-tuple-index-limit";
    internal const string Predicate = "runtime/call-types/boolean-external-function";
    internal const string Record = "runtime/call-types/record-set-closure";
    internal const string Projection = "runtime/call-types/zip-list-and-cons-callbacks";
    internal const string Update = "runtime/call-types/tuple-update-preserves-source";
    internal const string Types = "types";
    internal const string Succeeds = "will_succeed";
    internal const string Arithmetic = "arith_type";
    internal const string Divide = "div";
    internal const string Yes = "yes";
    internal const string Maybe = "maybe";
    internal const string Erlang = "erlang";
    internal const string Spawn = "spawn_request";
    internal const string Reference = "reference";
    internal const string BoolTest = "is_boolean";
    internal const string RecordTest = "is_record";
    internal const string Owner = "mod";
    internal const string Left = "left";
    internal const string Right = "right";
    internal const string ConsType = "t_cons";
    internal const string UnionType = "t_union";
    internal const string Zip = "zip";
    internal const string Find = "keyfind";
    internal const string Set = "setelement";
    internal const int UpperIndex = (1 << 24) - 2;
    internal const int MaximumRequest = 5;
}
