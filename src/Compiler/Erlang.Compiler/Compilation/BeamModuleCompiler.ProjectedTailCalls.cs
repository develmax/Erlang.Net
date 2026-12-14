using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // Carry the result of the selector across the switch. A rebuilt
        // pair equal to the selector is a return edge, including tagged
        // rows before the catch-all. Equivalent tail targets share a label.
        private bool TryEmitProjectedTailCalls(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input], Body: Expr.Case
                    {
                        Value: Expr.Call selector, Clauses: [..,
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple
                            { Items: [Erlang.Pattern.Variable tag, Erlang.Pattern.Variable value] }],
                            Body: Expr.Tuple result
                        }]
                    } decision
                }]
                || !DistinctBindings(input, tag, value) || !MatchesVariables(selector.Arguments, input)
                || !HasOrdinaryClosedTryTarget(selector) || !MatchesVariables(result.Items, tag, value))
            {
                return false;
            }

            var routes = new SortedDictionary<Atom, Expr.Call>(AtomDispatchOrder);
            var seen = new HashSet<Atom>();
            foreach (var row in decision.Clauses.SkipLast(1))
            {
                if (row is not
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Tuple
                        { Items: [Erlang.Pattern.Literal { Value: Atom key }, Erlang.Pattern.Variable field] }]
                    }
                    || !DistinctBindings(input, field) || !seen.Add(key))
                {
                    return false;
                }

                if (row.Body is Expr.Tuple { Items: [Expr.Literal literal, Expr.Variable identity] }
                    && key.Equals(literal.Value) && identity.Name == field.Name)
                {
                    continue;
                }

                if (row.Body is not Expr.Call { Arguments: [Expr.Variable payload, Expr.Literal pass] } target
                    || !HasOrdinaryClosedTryTarget(target) || payload.Name != field.Name || !key.Equals(pass.Value))
                {
                    return false;
                }

                routes.Add(key, target);
            }

            if (routes.Count < 2 || !HasTupleResult([selector], 2, requireAtomTag: true))
            {
                return false;
            }

            var blocks = routes.Reverse().GroupBy(row => row.Value.Function)
                .Select(group => (Call: group.First().Value, Entry: Label())).ToArray();
            var labels = blocks.ToDictionary(block => block.Call.Function, block => block.Entry);
            int unchanged = Label();
            EmitFrameAllocation(1, 0);
            EmitBranchCall(selector, location);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitTuplePart(0, 1, 2);
            EmitAtomMatrixSelection(
                1,
                unchanged,
                routes.Select(row => (row.Key, labels[row.Value.Function])),
                AtomTypeBits
            );
            foreach (var block in blocks)
            {
                Mark(block.Entry);
                owner.MoveToX0(XRegisterTag, 2);
                EmitTerminalCallTail(
                    block.Call,
                    null,
                    true,
                    0
                );
            }

            Mark(unchanged);
            owner.EmitFrameReturn(0);

            return true;
        }

        // A split into one or two fields can be checked without any saves.
        // Keep the original result in X0 through both exact length tests.
        private bool TryEmitShortListProduct(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input], Body: Expr.Case
                    {
                        Value: Expr.Call { Arguments: [Expr.Variable source, ..] } split, Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.List
                            {
                                Items: [Erlang.Pattern.Variable first,
                        Erlang.Pattern.Variable second], Tail: null
                            }], Body: Expr.Tuple pair
                        },
                        {
                            Guard: null, Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Variable only], Tail: null }],
                            Body: Expr.Tuple { Items: [Expr.Variable name, var fill] }
                        }]
                    } choice
                }]
                || !DistinctBindings(input, first, second) || !DistinctBindings(input, only)
                || input.Name != source.Name || !MatchesVariables(pair.Items, first, second)
                || name.Name != only.Name || !TryFoldSourceConstant(fill, out var fallback)
                || !BindColumnCall(ref split) || !ReadSplitConstants(split, out var constants))
            {
                return false;
            }

            int shortList = Label();
            int failure = Label();
            EmitFrameAllocation(1, 0);
            owner.EmitIndependentCallMoves(constants);
            EmitBranchCall(split, location);
            owner.EmitNonemptyList(0, failure);
            owner.EmitListParts(
                0,
                XRegisterTag,
                1,
                XRegisterTag,
                2
            );
            owner.EmitNonemptyList(2, shortList);
            owner.EmitListParts(
                2,
                XRegisterTag,
                3,
                XRegisterTag,
                2
            );
            Finish(4, () => owner.Operand(XRegisterTag, 3));
            Mark(shortList);
            Finish(2, () => owner.LiteralOperand(fallback));
            EmitBinaryCaseFailure(choice, failure, 0);

            return true;

            void Finish(int live, Action emitSecond)
            {
                owner.EmitNilTest(XRegisterTag, 2, failure);
                EmitOwnedRecordHeap(3, live);
                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.Operand(XRegisterTag, 1);
                emitSecond();
                owner.EmitFrameReturn(0);
            }
        }
    }
}
