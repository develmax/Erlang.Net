namespace Erlang.Tests;

internal static class SsaOtpTestNames
{
    internal const string Owners = "runtime/ssa-otp/explicit-selection-and-dependencies";
    internal const string LiteralCall = "runtime/ssa-otp/unary-binary-and-ternary-pure-builtins";
    internal const string Rejected = "runtime/ssa-otp/impure-or-unknown-builtin";
    internal const string FailureValue = "runtime/ssa-otp/pure-application-error";
    internal const string Edges = "runtime/ssa-otp/successor-and-predecessor-order";
    internal const string Dominance = "runtime/ssa-otp/back-edge-filter";
    internal const string Rename = "runtime/ssa-otp/rename-instructions-and-terminators";
    internal const string Annotations = "runtime/ssa-otp/immutable-annotations";
    internal const string Hidden = "runtime/ssa-otp/missing-block";
    internal const string Failure = "Unexpected SSA utility result";
    internal const string Variable = "b_var";
    internal const string LiteralTag = "b_literal";
    internal const string Set = "b_set";
    internal const string Branch = "b_br";
    internal const string Return = "b_ret";
    internal const string BlockTag = "b_blk";
    internal const string Bif = "bif";
    internal const string Evaluate = "eval_instr";
    internal const string Any = "any";
    internal const string Failed = "failed";
    internal const string Add = "+";
    internal const string Divide = "div";
    internal const string Absolute = "abs";
    internal const string SetElement = "setelement";
    internal const string Put = "put";
    internal const string Missing = "unknown_builtin";
    internal const string Successors = "successors";
    internal const string Predecessors = "predecessors";
    internal const string Dominators = "dominators_from_predecessors";
    internal const string RenameVariables = "rename_vars";
    internal const string AddAnnotation = "add_anno";
    internal const string Annotation = "get_anno";
    internal const string Offset = "offset";
    internal const int Selected = 12;
    internal const int Public = 36;
    internal const int Dependencies = 8;
}
