using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // On a proven proper list both the empty and matching head
        // produce nil for a prefix. The suffix variant returns the tail.
        private bool TryEmitBoundedDelimiterWalk(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                { Guard: null, Patterns: [var unused, Erlang.Pattern.List { Items: [], Tail: null }], Body: var empty },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable needle,
                    Erlang.Pattern.List { Items: [Erlang.Pattern.Variable repeated], Tail: { } rest }], Body: var found
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable delimiter,
                    Erlang.Pattern.List { Items: [var head], Tail: Erlang.Pattern.Variable tail }], Body: var step
                }]
                || unused is not (Erlang.Pattern.Variable or Erlang.Pattern.Any)
                || !TryFoldSourceConstant(empty, out var nil) || nil is not Nil
                || IsWildcard(needle) || needle.Name != repeated.Name || !DistinctBindings(delimiter, tail)
                || !entries.TryGetValue((function.Name, 2), out int entry))
            {
                return false;
            }

            bool prefix = step is Expr.List;
            Expr.Call recurse;
            if (prefix && step is Expr.List { Items: [Expr.Variable emitted], Tail: Expr.Call cons }
                && head is Erlang.Pattern.Variable item && DistinctBindings(delimiter, tail, item)
                && emitted.Name == item.Name && (IsWildcard(rest) || rest is Erlang.Pattern.Any)
                && TryFoldSourceConstant(found, out var stop) && stop is Nil)
            {
                recurse = cons;
            }
            else if (step is Expr.Call skip && (IsWildcard(head) || head is Erlang.Pattern.Any)
                && rest is Erlang.Pattern.Variable suffix && DistinctBindings(needle, suffix)
                && found is Expr.Variable output && output.Name == suffix.Name)
            {
                recurse = skip;
            }
            else
            {
                return false;
            }

            var signature = (function.Name, function.Arity);
            if (!IsThreadEdge(recurse, function) || !MatchesVariables(recurse.Arguments, delimiter, tail)
                || owner.ReadResultAlternatives() is not { } facts
                || facts.ReadIntegerRange(signature, 0) is not { } key || key.Lower != key.Upper
                || facts.ReadListElements(signature, 1) is not { } range)
            {
                return false;
            }

            int end = Label();
            int retry = prefix ? end : Label();
            EmitProjectList(
                1,
                2,
                1,
                end
            );
            owner.Op(prefix ? ExactNotEqualTest : ExactEqualTest, LabelTag, retry);
            owner.EmitTypedRegister(
                2,
                IntegerTypeBits,
                range.Lower,
                range.Upper
            );
            owner.LiteralOperand(Term.I(key.Lower));
            if (prefix)
            {
                EmitFrameAllocation(3, 1);
                SaveOutgoingX(2, 0);
                EmitBranchCall(recurse, location);
                EmitOwnedRecordHeap(ConsHeapWords, 1);
                EmitBranchCons(() => owner.Operand(YRegisterTag, 0), 0, 0);
                owner.EmitFrameReturn(1);
            }
            else
            {
                owner.MoveToX0(XRegisterTag, 1);
                owner.instructions.WriteByte(Return);
                Mark(retry);
                EmitTailLocal(owner.LocalCallTarget(function.Name, 2, entry), 2, null);
            }
            Mark(end);
            owner.EmitConstant(Nil.Value, 0);
            owner.instructions.WriteByte(Return);

            return true;
        }
    }
}
