using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // Discharging the tuple check requires an alias of an exact tuple
        // at each call. Stop at scope boundaries that can rebind the name.
        private bool HasTupleAliasInputs(FunctionDefinition function, int width) =>
            HasOnlyLocalCalls(
                function,
                1,
                (caller, call) => call.Arguments is [Expr.Variable argument]
                && caller.Clauses.Any(row => row.Patterns.Any(p => AliasOfTuple(p, argument.Name, width))
                    && ContainsDirectUse(row.Body, call))
            );

        private static bool AliasOfTuple(Pattern pattern, string name, int width) =>
            pattern switch
            {
                AliasPattern alias => TryReadPatternAlias(alias, out var variable, out var shape)
                    && !IsWildcard(variable) && variable.Name == name && shape is Erlang.Pattern.Tuple tuple && tuple.Items.Count == width,
                Erlang.Pattern.Tuple tuple => tuple.Items.Any(item => AliasOfTuple(item, name, width)),
                Erlang.Pattern.List list => list.Items.Any(item => AliasOfTuple(item, name, width)),
                _ => false
            };

        private static bool ContainsDirectUse(Expr expression, Expr.Call target) =>
            ReferenceEquals(expression, target) || expression switch
            {
                Expr.Sequence sequence => sequence.Items.Any(item => ContainsDirectUse(item, target)),
                Expr.Match match => ContainsDirectUse(match.Value, target),
                Expr.Case decision => decision.Clauses.Any(row => ContainsDirectUse(row.Body, target)),
                Expr.Call call => call.Arguments.Any(item => ContainsDirectUse(item, target)),
                Expr.List list => list.Items.Any(item => ContainsDirectUse(item, target)),
                Expr.Tuple tuple => tuple.Items.Any(item => ContainsDirectUse(item, target)),
                _ => false
            };

        private void EmitMeasuredList(
            int failure,
            int live,
            int input,
            int output
        )
        {
            owner.Op(GcBifOne, LabelTag, failure);
            owner.Operand(BeamWire.UnsignedTag, live);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, AutoImportNames.Length, 1));
            owner.EmitTypedRegister(input, ProperListTypeBits);
            owner.Operand(XRegisterTag, output);
        }

        private bool TryEmitBoundedListCatch(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable tag, Erlang.Pattern.Variable context, Erlang.Pattern.Variable input] }],
                    Guard: Expr.Binary
                    {
                        Operator: ErlangOperators.AndAlso, Left: Expr.Binary
                        {
                            Operator: ErlangOperators.LessOrEqual, Left: var first, Right: Expr.Literal { Value: Integer high }
                        }, Right: Expr.Binary
                        {
                            Operator: ErlangOperators.Greater, Left: var second, Right: Expr.Literal { Value: Integer low }
                        }
                    },
                    Body: Expr.Case
                    {
                        Value: Expr.Catch { Operand: Expr.Call action },
                        Clauses: [
                        {
                            Patterns: [Erlang.Pattern.Variable success],
                            Guard: Expr.Binary
                            {
                                Operator: ErlangOperators.AndAlso, Left: var type, Right: Expr.Binary
                                {
                                    Operator: ErlangOperators.ExactEqual, Left: var measured, Right: Expr.Literal { Value: Integer required }
                                }
                            },
                            Body: Expr.Variable result
                        },
                        {
                            Patterns: [Erlang.Pattern.Variable error], Guard: null,
                            Body: Expr.Call
                            {
                                Arguments: [Expr.Variable retained, Expr.Tuple
                                {
                                    Items: [Expr.Literal reason, Expr.Variable original, Expr.Variable caught]
                                }]
                            } reject
                        }
                        ]
                    }
                }]
                || !IndependentVariables(
                    [],
                    tag,
                    context,
                    input,
                    success
                ) || !IndependentVariables(
                    [],
                    tag,
                    context,
                    input,
                    error
                )
                || IsWildcard(context) || IsWildcard(input) || IsWildcard(success) || IsWildcard(error)
                || !IsUnaryBif(first, AutoImportNames.Length, input) || !IsUnaryBif(second, AutoImportNames.Length, input)
                || TermOrderLowerBound(high) is not long upper || upper > ListLengthTypeMaximum
                || TermOrderLowerBound(low) is not long lower || lower < 0 || lower >= upper
                || !HasOrdinaryClosedTryTarget(action) || !MatchesVariables(action.Arguments, input)
                || !IsUnaryBif(type, AutoImportNames.IsList, success) || !IsUnaryBif(measured, AutoImportNames.Length, success)
                || required.Value < 0 || required.Value > ListLengthTypeMaximum || result.Name != success.Name
                || !HasOrdinaryClosedTryTarget(reject) || retained.Name != context.Name
                || original.Name != input.Name || caught.Name != error.Name)
            {
                return false;
            }

            if (!HasTupleAliasInputs(function, 3))
            {
                owner.EmitTupleCheck(0, 3, failure);
            }

            int done = Label();
            int invalid = Label();
            owner.EmitTuplePart(0, 1, 1);
            owner.EmitTuplePart(0, 2, 2);
            EmitReductionLength(
                failure,
                3,
                2,
                3
            );
            owner.Op(IsGreaterOrEqual, LabelTag, failure);
            owner.LiteralOperand(high);
            owner.EmitTypedRegister(
                3,
                IntegerTypeBits,
                0,
                ListLengthTypeMaximum
            );
            owner.Op(IsGreaterOrEqual, LabelTag, failure);
            owner.EmitTypedRegister(
                3,
                IntegerTypeBits,
                0,
                upper
            );
            owner.LiteralOperand(Term.I(lower + 1));
            EmitFrameAllocation(3, 3);
            SaveOutgoingX(1, 0);
            SaveOutgoingX(2, 1);
            owner.Op(CatchEnter, YRegisterTag, 2);
            owner.Operand(LabelTag, done);
            owner.MoveToX0(XRegisterTag, 2);
            EmitBranchCall(action, location);
            Mark(done);
            owner.Op(CatchEnd, YRegisterTag, 2);
            EmitProjectionTest(IsList, 0, invalid);
            EmitMeasuredList(
                invalid,
                1,
                0,
                1
            );
            owner.Op(ExactEqualTest, LabelTag, invalid);
            owner.EmitTypedRegister(
                1,
                IntegerTypeBits,
                0,
                ListLengthTypeMaximum
            );
            owner.LiteralOperand(required);
            owner.EmitFrameReturn(3);
            Mark(invalid);
            EmitOwnedRecordHeap(4, 1);
            owner.EmitTupleHeader(XRegisterTag, 3, 1);
            owner.LiteralOperand(reason.Value);
            owner.Operand(YRegisterTag, 1);
            owner.Operand(XRegisterTag, 0);
            ReloadOutgoingY(0, 0);
            EmitProtectedProjectionTail(reject, 3, location);

            return true;
        }
    }
}
