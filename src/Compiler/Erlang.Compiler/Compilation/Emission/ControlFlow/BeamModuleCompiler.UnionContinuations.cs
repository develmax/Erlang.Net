using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private Action? ReadUnionContinuation(Expr body, Erlang.Pattern.Variable input)
        {
            // A short circuit returns the tested boolean or evaluates its right
            // operand. Only the latter can contribute a non-boolean normal exit.
            var parts = new List<Expr>();
            Split(body);
            if (parts is [Expr.Binary { Operator: ErlangOperators.ExactNotEqual, Left: Expr.Variable first, Right: var empty },
                    Expr.Call test, Expr.Call { Arguments: [var marker, var index, Expr.Variable list] } tail]
                && first.Name == input.Name && list.Name == input.Name && IsNilExpression(empty)
                && MatchesVariables(test.Arguments, input) && TryFoldSourceConstant(marker, out var key)
                && TryFoldSourceConstant(index, out var position) && TryResolveOrdinaryCallTarget(test, out _)
                && TryResolveOrdinaryCallTarget(tail, out _) && BooleanChain(test, []))
            {
                return () =>
                {
                    int nonempty = Label();
                    int no = Label();
                    EmitProjectionTest(IsNil, 0, nonempty);
                    owner.EmitConstant(Term.A(ErlangBooleanAtoms.False), 0);
                    owner.instructions.WriteByte(Return);
                    Mark(nonempty);
                    EmitFrameAllocation(1, 1);
                    SaveOutgoingX(0, 0);
                    var at = EmitBranchCall(test, location);
                    owner.Op(ExactEqualTest, LabelTag, no);
                    owner.Operand(XRegisterTag, 0);
                    owner.LiteralOperand(Term.A(ErlangBooleanAtoms.True));
                    owner.EmitConstant(position, 1);
                    ReloadOutgoingY(0, 2);
                    owner.EmitConstant(key, 0);
                    EmitProtectedProjectionTail(tail, 1, at);
                    Mark(no);
                    owner.EmitConstant(Term.A(ErlangBooleanAtoms.False), 0);
                    owner.EmitFrameReturn(1);
                };
            }

            if (body is not Expr.Case
                {
                    Value: Expr.Call { Arguments: [Expr.Variable record, var constant] } lookup, Clauses: [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Literal missing], Body: Expr.Case
                        {
                            Value: Expr.Call retrieve, Clauses: [
                            { Guard: null, Patterns: [Erlang.Pattern.Literal stop], Body: var unchanged },
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Variable data], Body: Expr.Case
                                {
                                    Value: Expr.Call inspect, Clauses: [
                                    {
                                        Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable a, Erlang.Pattern.Variable b] }],
                                        Body: Expr.Call pair
                                    },
                                    { Guard: null, Patterns: [Erlang.Pattern.Variable c], Body: Expr.Call scalar }]
                                }
                            }]
                        }
                    },
                    { Guard: null, Patterns: [Erlang.Pattern.Variable result], Body: Expr.Variable returned }]
                }
                || record.Name != input.Name || !TryFoldSourceConstant(constant, out var field)
                || !DistinctBindings(input, result) || returned.Name != result.Name || !DistinctBindings(
                    input,
                    data,
                    a,
                    b
                )
                || !DistinctBindings(input, data, c) || !MatchesVariables(retrieve.Arguments, input)
                || !TryFoldSourceConstant(unchanged, out var direct) || TermOrder.Compare(stop.Value, direct, exact: true) != 0
                || !MatchesVariables(inspect.Arguments, input) || !MatchesVariables(
                    pair.Arguments,
                    data,
                    a,
                    b
                )
                || !MatchesVariables(scalar.Arguments, data, c)
                || !new[] { lookup, retrieve, inspect, pair, scalar }.All(call => TryResolveOrdinaryCallTarget(call, out _)))
                return null;

            return () =>
            {
                int single = Label();
                int done = Label();
                EmitFrameAllocation(1, 2);
                EmitFrameInitialization(0, 1);
                SaveOutgoingX(0, 1);
                owner.EmitConstant(field, 1);
                var at = EmitBranchCall(lookup, location);
                owner.Op(ExactEqualTest, LabelTag, done);
                owner.Operand(XRegisterTag, 0);
                owner.LiteralOperand(missing.Value);
                ReloadOutgoingY(1, 0);
                at = EmitBranchCall(retrieve, at);
                SaveOutgoingX(0, 0);
                owner.Op(ExactNotEqualTest, LabelTag, done);
                owner.Operand(XRegisterTag, 0);
                owner.LiteralOperand(stop.Value);
                ReloadOutgoingY(1, 0);
                ClearDetailSlots(1);
                at = EmitBranchCall(inspect, at);
                EmitTupleArityGuard(0, 2, single);
                owner.EmitTuplePart(0, 0, 1);
                owner.EmitTuplePart(0, 1, 2);
                ReloadOutgoingY(0, 0);
                EmitProtectedProjectionTail(pair, 2, at);
                Mark(single);
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    1
                );
                ReloadOutgoingY(0, 0);
                EmitProtectedProjectionTail(scalar, 2, at);
                Mark(done);
                owner.EmitFrameReturn(2);
            };

            void Split(Expr value)
            {
                if (value is Expr.Binary { Operator: ErlangOperators.AndAlso } both)
                {
                    Split(both.Left);
                    Split(both.Right);
                }
                else
                    parts.Add(value);
            }
        }

        private bool BooleanChain(Expr result, HashSet<(string, int)> explored)
        {
            if (result is Expr.Binary { Operator: ErlangOperators.AndAlso or ErlangOperators.OrElse } shortCircuit)
                return BooleanChain(shortCircuit.Right, explored);

            if (result is Expr.Call { Module: null, DynamicRemote: false } call
                && localFunctions.TryGetValue((call.Function, call.Arguments.Count), out var definition))
            {
                var key = (definition.Name, definition.Arity);

                return !owner.IsDeclaredNative(key)
                    && (!explored.Add(key) || definition.Clauses.All(row => BooleanChain(row.Body, explored)));
            }

            return HasBooleanExit(result, []);
        }
    }
}
