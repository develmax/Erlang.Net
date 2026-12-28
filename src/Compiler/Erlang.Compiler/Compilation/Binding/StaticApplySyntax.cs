namespace Erlang.Compiler;

internal static class StaticApplySyntax
{
    internal static Expr.Call? Lower(Expr.Call call, string? resolvedModule)
    {
        if (resolvedModule != ErlangModuleNames.Module || call.Function != ErlangBasicBifNames.Apply)
            return null;

        if (call.Arguments is [var fun, Expr.List { Tail: null } fixedArgs])
            return LowerLoadNif(fun, fixedArgs.Items, call.SourceLine);

        // OTP sys_core_fold:simplify_apply turns a literal MFA and a fixed
        // argument list into a static call. Computed targets remain indirect.
        if (call.Arguments.Count != ErlangApplyLayout.ModuleApplyArity
            || call.Arguments[ErlangApplyLayout.ModuleArgument] is not Expr.Literal { Value: Atom module }
            || call.Arguments[ErlangApplyLayout.FunctionArgument] is not Expr.Literal { Value: Atom function }
            || call.Arguments[ErlangApplyLayout.ArgumentList] is not Expr.List { Tail: null } arguments
            || arguments.Items.Count > StaticApplyParameters.MaximumDirectArguments)
            return null;

        return new Expr.Call(module.Name, function.Name, arguments.Items) { SourceLine = call.SourceLine };
    }

    internal static Expr.Call? LowerLoadNif(Expr.Apply apply) =>
        LowerLoadNif(apply.Function, apply.Arguments, apply.SourceLine);

    private static Expr.Call? LowerLoadNif(Expr fun, IReadOnlyList<Expr> arguments, int sourceLine)
    {
        // A literal external fun is represented by the parser as make_fun/3.
        // Only fold a syntactic constant with the exact arity, never a runtime fun.
        if (arguments.Count != SourceLoadNifNames.Arity || fun is not Expr.Call
            {
                Module: ErlangModuleNames.Module,
                Function: ErlangFunctionBifNames.Make,
                Arguments: [
                    Expr.Literal { Value: Atom { Name: ErlangModuleNames.Module } },
                    Expr.Literal { Value: Atom { Name: SourceLoadNifNames.Function } },
                    Expr.Literal { Value: Integer arity }
                ]
            } || arity.Value != SourceLoadNifNames.Arity)
            return null;

        return new Expr.Call(ErlangModuleNames.Module, SourceLoadNifNames.Function, arguments) { SourceLine = sourceLine };
    }
}
