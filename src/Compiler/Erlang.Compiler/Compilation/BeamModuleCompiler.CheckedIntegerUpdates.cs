using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitCheckedIntegerWrapper(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Variable a,
                        Erlang.Pattern.Variable b, Erlang.Pattern.Variable input],
                        Body: Expr.Case
                        {
                            Value: Expr.Tuple { Items: [Expr.Call test, Expr.Variable value] }, Clauses: [
                        var scalar, var pair,
                            {
                                Patterns: [Erlang.Pattern.Tuple
                                {
                                    Items: [
                            Erlang.Pattern.Literal { Value: Atom accepted }, Erlang.Pattern.Variable all]
                                }],
                                Guard: Expr.Binary
                                {
                                    Operator: ErlangOperators.AndAlso, Left: var listGuard,
                                    Right: Expr.Binary { Operator: ErlangOperators.ExactNotEqual, Left: Expr.Variable data, Right: var nil }
                                },
                                Body: Expr.Call forward
                            },
                            {
                                Guard: null, Patterns: [var other], Body: Expr.Call
                                {
                                    Arguments: [var error,
                            Expr.List { Tail: null } original]
                                } reject
                            }]
                        }
                    }]
                || !DistinctBindings(
                    a,
                    b,
                    input,
                    all
                ) || value.Name != input.Name || !MatchesVariables(test.Arguments, a, b)
                || !TryResolveOrdinaryCallTarget(test, out _) || !IsUnaryEntryTest(listGuard, AutoImportNames.IsList, all)
                || data.Name != all.Name || !IsNilExpression(nil) || !HasOrdinaryClosedTryTarget(forward)
                || !MatchesVariables(
                    forward.Arguments,
                    a,
                    b,
                    input
                ) || !IsWildcard(other)
                || !TryFoldSourceConstant(error, out var reason) || !MatchesVariables(
                    original.Items,
                    a,
                    b,
                    input
                )
                || !TryResolveOrdinaryCallTarget(reject, out _, allowControlTransfer: true))
                return false;

            if (Wrapped(scalar) is not ({ Second: null } simple, var key, var build)
                || Wrapped(pair) is not ({ Second: { } upper } two, var otherKey, var also)
                || build.Function != also.Function || TermOrder.Compare(key, otherKey, exact: true) != 0)
                return false;

            int tuple = Label();
            int wrap = Label();
            int list = Label();
            int failed = Label();
            var at = EmitPreservedPairProbe(test);
            owner.Op(ExactEqualTest, LabelTag, failed);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(accepted);
            owner.Op(IsInteger, LabelTag, tuple);
            owner.Operand(YRegisterTag, 0);
            owner.Op(IsGreaterOrEqual, LabelTag, wrap);
            owner.LiteralOperand(new Integer(simple.First.Value - 1));
            owner.EmitTypedRegister(0, IntegerTypeBits, registerTag: YRegisterTag);
            Mark(tuple);
            owner.Op(IsTuple, LabelTag, list);
            owner.Operand(YRegisterTag, 0);
            owner.Op(TestArity, LabelTag, list);
            owner.Operand(YRegisterTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 2);
            Field(0, two.First);
            Field(1, upper);
            Mark(wrap);
            EmitOwnedRecordHeap(3 + ConsHeapWords, 0);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(key);
            owner.Operand(YRegisterTag, 0);
            EmitWindowSingleton(XRegisterTag, 0, 2);
            Finish(build);
            Mark(list);
            owner.Op(IsList, LabelTag, failed);
            owner.Operand(YRegisterTag, 0);
            owner.Op(ExactNotEqualTest, LabelTag, failed);
            owner.EmitTypedRegister(0, ProperListTypeBits, registerTag: YRegisterTag);
            owner.LiteralOperand(Nil.Value);
            ReloadOutgoingY(0, 2);
            Finish(forward);
            Mark(failed);
            EmitOwnedRecordHeap(3 * ConsHeapWords, 0);
            EmitWindowSingleton(YRegisterTag, 0, 0);
            EmitDigitCons(YRegisterTag, 1);
            EmitBranchCons(() => owner.Operand(YRegisterTag, 2), 0, 1);
            owner.EmitConstant(reason, 0);
            EmitProtectedProjectionTail(reject, 3, at);

            return true;

            (IntegerArm Shape, Term Tag, Expr.Call Call)? Wrapped(Clause row)
            {
                if (row is not
                    {
                        Patterns: [Erlang.Pattern.Tuple
                        {
                            Items: [
                        Erlang.Pattern.Literal { Value: Atom sentinel }, var shape]
                        }],
                        Body: Expr.Call
                        {
                            Arguments: [Expr.Variable first, Expr.Variable second, Expr.List
                            {
                                Tail: null, Items: [Expr.Tuple { Items: [var marker, Expr.Variable wrapped] }]
                            }]
                        } call
                    }
                    || !sentinel.Equals(accepted) || !HasOrdinaryClosedTryTarget(call)
                    || first.Name != a.Name || second.Name != b.Name || !TryFoldSourceConstant(marker, out var tag)
                    || ReadIntegerArm(shape, row.Guard) is not { Value: { } bound } arm || wrapped.Name != bound.Name
                    || !DistinctBindings(
                        a,
                        b,
                        input,
                        bound
                    ))
                    return null;

                if (shape is AliasPattern alias && (!TryReadPatternAlias(alias, out _, out var raw)
                    || raw is not Erlang.Pattern.Tuple fields || !IndependentVariables(
                        fields.Items,
                        a,
                        b,
                        input,
                        bound
                    )))
                    return null;

                return (arm, tag, call);
            }

            void Field(int index, Integer floor)
            {
                EmitSavedRecordField(0, index, 0);
                EmitProjectionTest(IsInteger, 0, list);
                EmitIntegerFloor(0, floor, list);
            }

            void Finish(Expr.Call target)
            {
                ReloadOutgoingY(1, 1);
                ReloadOutgoingY(2, 0);
                EmitProtectedProjectionTail(target, 3, at);
            }
        }

        private BeamSourceLocation EmitPreservedPairProbe(Expr.Call test)
        {
            EmitFrameAllocation(3, 3);
            for (int i = 2; i >= 0; i--)
                SaveOutgoingX(i, 2 - i);

            return EmitBranchCall(test, location);
        }

        private bool TryEmitPreservedPairUpdate(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || owner.receiveScratchRegisters is not null
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Variable key,
                        Erlang.Pattern.Variable value, Erlang.Pattern.Variable source],
                        Body: Expr.Case
                        {
                            Value: Expr.Call predicate, Clauses: [
                            { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }], Body: Expr.Call remove },
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.False } }],
                                Body: Expr.Sequence
                                {
                                    Items: [
                                Expr.Match
                                    {
                                        Pattern: Erlang.Pattern.Variable result, Value: Expr.Case
                                        {
                                            Value: Expr.Call read, Clauses: [
                                            {
                                                Guard: null, Patterns: [Erlang.Pattern.Literal marker], Body: Expr.List
                                                {
                                                    Items: [Expr.Tuple pair], Tail: Expr.Variable original
                                                }
                                            },
                                            {
                                                Guard: null, Patterns: [var wildcard], Body: Expr.Call
                                                {
                                                    Arguments: [
                                        Expr.Variable target, var position, Expr.Variable collection, Expr.Tuple duplicate]
                                                } replace
                                            }]
                                        }
                                    },
                                Expr.Call finish]
                                }
                            }]
                        }
                    }]
                || !DistinctBindings(
                    key,
                    value,
                    source,
                    result
                ) || !MatchesVariables(predicate.Arguments, key, value)
                || !TryResolveOrdinaryCallTarget(predicate, out _) || !BooleanChain(predicate, [])
                || !MatchesVariables(remove.Arguments, source, key) || !MatchesVariables(read.Arguments, source, key)
                || !MatchesVariables(pair.Items, key, value) || original.Name != source.Name
                || !IsWildcard(wildcard) || target.Name != key.Name || collection.Name != source.Name
                || !TryFoldSourceConstant(position, out var index) || !MatchesVariables(duplicate.Items, key, value)
                || !MatchesVariables(finish.Arguments, result)
                || !new[] { remove, read, replace, finish }.All(call => TryResolveOrdinaryCallTarget(call, out _)))
                return false;

            int update = Label();
            int change = Label();
            int join = Label();
            var at = EmitPreservedPairProbe(predicate);
            owner.Op(ExactEqualTest, LabelTag, update);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(Term.A(ErlangBooleanAtoms.True));
            LoadSourceAndKey();
            EmitProtectedProjectionTail(remove, 3, at);
            Mark(update);
            LoadSourceAndKey();
            at = EmitBranchCall(read, at);
            owner.Op(ExactEqualTest, LabelTag, change);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(marker.Value);
            EmitOwnedRecordHeap(3 + ConsHeapWords, 0);
            owner.EmitTagMatchTuple(0, (YRegisterTag, 2), (YRegisterTag, 1));
            EmitRecordCons(YRegisterTag, 0);
            owner.Op(Jump, LabelTag, join);
            Mark(change);
            EmitOwnedRecordHeap(3, 0);
            owner.EmitTagMatchTuple(3, (YRegisterTag, 2), (YRegisterTag, 1));
            owner.EmitConstant(index, 1);
            ReloadOutgoingY(0, 2);
            ReloadOutgoingY(2, 0);
            EmitFrameInitialization(0, 3);
            at = EmitBranchCall(replace, at);
            Mark(join);
            EmitProtectedProjectionTail(finish, 3, at);

            return true;

            void LoadSourceAndKey()
            {
                ReloadOutgoingY(2, 1);
                ReloadOutgoingY(0, 0);
            }
        }
    }
}
