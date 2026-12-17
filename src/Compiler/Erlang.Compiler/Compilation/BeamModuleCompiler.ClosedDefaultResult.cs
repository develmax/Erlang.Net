using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // Keep one source register live through creation of a closed
        // default callback. Save it only if the continuation needs it.
        private Func<int, BeamSourceLocation>? PlanClosedDefaultCall(Expr.Call call, Erlang.Pattern.Variable source)
        {
            if (IsWildcard(source) || !BindActionCall(ref call) || call.Arguments.Count >= FirstReservedXRegister)
            {
                return null;
            }

            var constants = new List<(int Destination, Term Value)>();
            Expr.Fun? callback = null;
            int closureSlot = -1;
            int forwarded = -1;
            for (int i = 0; i < call.Arguments.Count; i++)
            {
                var argument = call.Arguments[i];
                if (argument is Expr.Fun { SelfName: null, Clauses: [{ Patterns.Count: 0 }] } closure
                    && callback is null && HasNoLiveCaptures(closure, [source]))
                {
                    callback = closure;
                    closureSlot = i;
                }
                else if (argument is Expr.Variable input && input.Name == source.Name && forwarded < 0)
                {
                    forwarded = i;
                }
                else if (TryFoldSourceConstant(argument, out var value))
                {
                    constants.Add((i, value));
                }
                else
                {
                    return null;
                }
            }

            if (callback is null || closureSlot <= 0 || forwarded <= 0)
            {
                return null;
            }

            return slots =>
            {
                owner.Op(AllocateHeap, BeamWire.UnsignedTag, slots);
                owner.EmitClosureHeap(0, 1, 1);
                if (slots != 0)
                {
                    SaveOutgoingX(0, 0);
                }

                EmitGeneralClosure(callback, heapChecked: true, destination: closureSlot);
                owner.EmitOrderedTailMoves([(forwarded, 0)], constants);

                return EmitBranchCall(call, location);
            };
        }

        private bool TryEmitClosedDefaultResult(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || owner.receiveScratchRegisters is not null
                || function.Clauses is not [{ Guard: null, Patterns: [Erlang.Pattern.Variable input], Body: var body }])
            {
                return false;
            }

            if (body is Expr.Binary
                {
                    Operator: ErlangOperators.ExactEqual or ErlangOperators.ExactNotEqual
                        or ErlangOperators.NumericEqual or ErlangOperators.NumericNotEqual,
                    Left: var literal, Right: Expr.Call fetch
                } comparison && TryFoldSourceConstant(literal, out var expected)
                && PlanClosedDefaultCall(fetch, input) is { } prepare)
            {
                prepare(0);
                EmitTotalBinaryBif(comparison.Operator, () => owner.Operand(XRegisterTag, 0), () => owner.LiteralOperand(expected));
                owner.EmitFrameReturn(0);

                return true;
            }

            if (body is not Expr.Sequence
                {
                    Items: [
                        Expr.Match { Pattern: Erlang.Pattern.Tuple fields, Value: Expr.Call lookup } binding,
                        Expr.Case
                    {
                        Value: Expr.Call { Arguments: [Expr.Variable a, Expr.Variable b, Expr.Variable original] } select,
                        Clauses: [
                        {
                            Guard: null,
                            Patterns: [Erlang.Pattern.Tuple
                            {
                                Items: [Erlang.Pattern.Literal { Value: Atom success },
                                            Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable left, Erlang.Pattern.Variable right] }]
                            }],
                            Body: Expr.Sequence
                            {
                                Items: [
                                            Expr.Match { Pattern: Erlang.Pattern.Tuple result, Value: Expr.Call update } match,
                                            Expr.Variable chosen]
                            }
                        },
                        { Guard: null, Patterns: [AliasPattern alias], Body: Expr.Variable same }]
                    }]
                }
                || !TryReadPatternAlias(alias, out var error, out var shape)
                || shape is not Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom rejected }, var skip] }
                || !IsEffectWildcard(skip) || success.Equals(rejected) || IsWildcard(error) || same.Name != error.Name
                || !IndependentVariables(fields.Items, input, error)
                || !IndependentVariables(
                    fields.Items.Concat(result.Items),
                    input,
                    left,
                    right
                )
                || !DistinctBindings(input, left, right) || !MatchesVariables(
                    update.Arguments,
                    right,
                    left,
                    input
                )
                || original.Name != input.Name || Field(fields, a) is not int first || Field(fields, b) is not int second
                || first >= second || Field(result, chosen) is not int output
                || !BindActionCall(ref select) || !BindActionCall(ref update)
                || PlanClosedDefaultCall(lookup, input) is not { } produce)
            {
                return false;
            }

            int found = Label();
            int unchanged = Label();
            int badOutput = Label();
            int badCase = Label();
            int badInput = Label();
            var at = produce(1);
            owner.EmitTupleCheck(0, fields.Items.Count, badInput);
            owner.EmitTuplePart(0, first, 1);
            owner.EmitTuplePart(0, second, 0);
            owner.EmitOrderedTailMoves([(0, 1), (1, 0)], [], [(2, 0)]);
            at = EmitBranchCall(select, at);
            owner.EmitTupleCheck(0, 2, badCase);
            owner.EmitTuplePart(0, 0, 1);
            EmitLiteralBranches(
                1,
                badCase,
                (success, found),
                (rejected, unchanged)
            );
            Mark(found);
            // Keep X0 intact until every nested match has succeeded.
            owner.EmitTuplePart(0, 1, 1);
            owner.EmitTupleCheck(1, 2, badCase);
            owner.EmitTuplePart(1, 0, 0);
            owner.EmitTuplePart(1, 1, 1);
            owner.EmitOrderedTailMoves([(0, 1), (1, 0)], [], [(2, 0)]);
            EmitRangeTrim(1, 0);
            EmitBranchCall(update, at);
            owner.EmitTupleCheck(0, result.Items.Count, badOutput);
            owner.EmitTuplePart(0, output, 0);
            owner.EmitFrameReturn(0);
            Mark(unchanged);
            owner.EmitFrameReturn(1);
            EmitBinaryDetailBadMatch(badOutput, match, update);
            EmitBooleanCaseFailure(badCase, at);
            EmitBinaryDetailBadMatch(badInput, binding, lookup);

            return true;

            static int? Field(Erlang.Pattern.Tuple tuple, Expr.Variable read)
            {
                for (int i = 0; i < tuple.Items.Count; i++)
                {
                    if (tuple.Items[i] is Erlang.Pattern.Variable field && !IsWildcard(field) && field.Name == read.Name)
                    {
                        return i;
                    }
                }

                return null;
            }
        }
    }
}
