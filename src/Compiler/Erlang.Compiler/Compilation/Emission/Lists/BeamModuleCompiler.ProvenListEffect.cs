using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // A discarded list effect still visits every element. When every
        // producer cell is known to be a tuple of this arity, the relaxed
        // pattern has no possible skip edge. The element effect must precede
        // the tail transfer and may still raise.
        private bool TryEmitProvenTupleEffect(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || !function.IsRecursiveListMapper || function.IsStrictRecursiveListMapper
                || !function.HasProvenRecursiveTupleInput || function.HasNilTerminatedMapperResult
                || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.List
                    {
                        Items: [Erlang.Pattern.Tuple fields],
                        Tail: Erlang.Pattern.Variable tail
                    }, Erlang.Pattern.Variable captured],
                    Body: Expr.Sequence { Items: [Expr.Call action, Expr.Call { Module: null, DynamicRemote: false } recur] }
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.List { Items: [var skip], Tail: Erlang.Pattern.Variable rest },
                        Erlang.Pattern.Variable repeat], Body: Expr.Call { Module: null, DynamicRemote: false } retry
                },
                { Guard: null, Patterns: [Erlang.Pattern.Variable empty, var unused], Body: Expr.Variable returned }]
                || !IsWildcard(skip) || !IsWildcard(unused) || empty.Name != returned.Name
                || !DistinctBindings(captured, tail) || !DistinctBindings(repeat, rest) || !IndependentVariables(fields.Items, tail, captured)
                || fields.Items.Count == 0 || fields.Items.Count + 1 > BeamWire.MaximumArity || fields.Items.Any(IsWildcard)
                || !MatchesVariables(action.Arguments, [captured, .. fields.Items.Cast<Erlang.Pattern.Variable>()])
                || !TryResolveOrdinaryCallTarget(action, out _) || !MatchesVariables(recur.Arguments, tail, captured)
                || !MatchesVariables(retry.Arguments, rest, repeat) || retry.Function != function.Name || recur.Function != function.Name
                || !entries.TryGetValue((function.Name, 2), out int entry))
                return false;

            int done = Label();
            owner.EmitNonemptyList(0, done);
            EmitFrameAllocation(2, 2);
            SaveOutgoingX(1, 1);
            owner.EmitListParts(
                0,
                XRegisterTag,
                0,
                YRegisterTag,
                0
            );
            for (int i = 0; i < fields.Items.Count; i++)
                owner.EmitTuplePart(0, i, i + 1);

            ReloadOutgoingY(1, 0);
            EmitBranchCall(action, location);
            ReloadOutgoingY(1, 1);
            ReloadOutgoingY(0, 0);
            owner.Op(TailLocalCallWithFrame, BeamWire.UnsignedTag, 2);
            owner.Operand(LabelTag, entry);
            owner.Operand(BeamWire.UnsignedTag, 2);
            Mark(done);
            owner.instructions.WriteByte(Return);

            return true;
        }
    }
}
