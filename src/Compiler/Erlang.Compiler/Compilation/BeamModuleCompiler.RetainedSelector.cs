using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private static bool HasFreshIdentityExit(Clause clause, params Erlang.Pattern.Variable[] bound) =>
            clause is { Guard: null, Patterns: [Erlang.Pattern.Variable name], Body: Expr.Variable value }
            && name.Name == value.Name && !IsWildcard(name) && bound.All(binding => binding.Name != name.Name);

        // Keep a call result live on the unmatched edge. A successful rewrite and an
        // unchanged result have separate exits in beam_ssa_codegen's return blocks.
        private bool TryEmitTaggedResultConstant(FunctionDefinition function)
        {
            if (recursiveClosure is not null || function.Clauses is not [
                {
                    Guard: null, Patterns: var inputs, Body: Expr.Case
                    {
                        Value: Expr.Call invoke, Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple
                            { Items: [Erlang.Pattern.Literal { Value: Atom tag }, ..] } tuple], Body: var replacement
                        },
                        var fallback]
                    }
                }]
                || !IndependentVariables(inputs) || inputs.Any(IsWildcard)
                || !IndependentVariables(tuple.Items.Skip(1), inputs.Cast<Erlang.Pattern.Variable>().ToArray())
                || !TryResolveOrdinaryCallTarget(invoke, out var callee)
                || !TryFoldSourceConstant(replacement, out var value))
            {
                return false;
            }

            var arguments = inputs.Cast<Erlang.Pattern.Variable>().ToArray();
            if (!MatchesVariables(invoke.Arguments, arguments) || !HasFreshIdentityExit(fallback, arguments))
            {
                return false;
            }

            int keep = Label();
            EmitFrameAllocation(arguments.Length, 0);
            EmitBranchCall(invoke with
            {
                Module = callee
            }, location);
            EmitDetailRecordTest(
                0,
                tuple.Items.Count,
                tag,
                keep
            );
            owner.EmitConstant(value, 0);
            owner.EmitFrameReturn(0);
            Mark(keep);
            owner.EmitFrameReturn(0);

            return true;
        }

        // A sentinel returns before any frame is required. All input values span the
        // selector, but the final one dies at lookup and all die on the effect edge.
        private bool TryEmitLookupAfterSelector(FunctionDefinition function)
        {
            if (recursiveClosure is not null || function.Arity < 2 || function.Clauses is not [
                { Guard: null, Patterns: var shortcuts, Body: var shortcut },
                {
                    Guard: null, Patterns: var inputs, Body: Expr.Case
                    { Value: Expr.Call { Arguments: [Expr.Variable source] } selector } test
                }]
                || !IndependentVariables(inputs) || inputs.Any(IsWildcard)
                || !TryFoldSourceConstant(shortcut, out var immediate)
                || !ReadBooleanBranches(test, out var enabled, out var disabled)
                || enabled is not Expr.Sequence
                {
                    Items: [
                    Expr.Match
                    {
                        Pattern: Erlang.Pattern.Variable bound, Value: Expr.Call
                        { Arguments: [var key, Expr.Variable selected, var defaultValue] } lookup
                    },
                    Expr.Call next]
                }
                || disabled is not Expr.Sequence { Items: [Expr.Call { Arguments: [var argument] } effect, var result] }
                || !TryResolveOrdinaryCallTarget(selector, out var selectorModule)
                || !TryResolveOrdinaryCallTarget(lookup, out var lookupModule)
                || !TryResolveOrdinaryCallTarget(next, out var target)
                || !TryResolveOrdinaryCallTarget(effect, out var effectModule)
                || !TryFoldSourceConstant(result, out var constant)
                || !TryFoldSourceConstant(key, out var name) || !TryFoldSourceConstant(defaultValue, out var missing)
                || !TryFoldSourceConstant(argument, out var value))
            {
                return false;
            }

            int column = shortcuts.ToList().FindIndex(item => item is Erlang.Pattern.Literal);
            var arguments = inputs.Cast<Erlang.Pattern.Variable>().ToArray();
            int size = arguments.Length;
            if (column < 0 || shortcuts[column] is not Erlang.Pattern.Literal { Value: Atom sentinel }
                || !IndependentVariables(shortcuts.Where((_, index) => index != column))
                || source.Name != arguments[^1].Name || selected.Name != source.Name
                || !DistinctBindings([bound, .. arguments])
                || !MatchesVariables(next.Arguments, [bound, .. arguments[..^1]]))
            {
                return false;
            }

            int enter = Label();
            int present = Label();
            int absent = Label();
            int failure = Label();
            owner.EmitAtomTest(
                column,
                sentinel.Name,
                enter,
                ReadAtomEntryType(function, column)
            );
            owner.EmitLiteralReturn(immediate);
            Mark(enter);
            EmitBranchFrame(size, 0);
            owner.MoveToX0(XRegisterTag, size - 1);
            var at = EmitBranchCall(selector with
            {
                Module = selectorModule
            }, location);
            EmitBooleanSelector(present, absent, failure);
            ReloadOutgoingY(0, 1);
            owner.EmitConstant(missing, 2);
            EmitRangeTrim(1, size - 1);
            owner.EmitConstant(name, 0);
            var read = EmitBranchCall(lookup with
            {
                Module = lookupModule
            }, at);
            for (int i = size - 1; i > 0; --i)
            {
                ReloadOutgoingY(size - 1 - i, i);
            }

            EmitRetiredBranch(next with
            {
                Module = target
            }, size - 1, read);
            Mark(absent);
            EmitRangeTrim(size, 0);
            owner.EmitConstant(value, 0);
            EmitBranchCall(effect with
            {
                Module = effectModule
            }, at);
            owner.EmitConstant(constant, 0);
            owner.EmitFrameReturn(0);
            EmitBooleanCaseFailure(failure, CaseSourceLocation(test));

            return true;
        }
    }
}
