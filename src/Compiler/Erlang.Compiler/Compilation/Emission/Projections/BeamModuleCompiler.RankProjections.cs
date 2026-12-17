using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record RankFold(
            Expr.Call Convert,
            Expr.Call Check,
            Expr.Call Measure,
            Expr.Call Combine,
            Expr.Call Replace,
            Expr.Call Keep
        );

        private RankFold? ReadRankFold(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.List
                    {
                        Items: [Erlang.Pattern.Tuple
                        {
                            Items: [
                            Erlang.Pattern.Variable item, Erlang.Pattern.Variable source, Erlang.Pattern.Variable id]
                        }],
                        Tail: Erlang.Pattern.Variable tail
                    }, Erlang.Pattern.Variable context, Erlang.Pattern.Variable acc],
                    Body: Expr.Case { Value: Expr.Call { Arguments: [Expr.Variable first, Expr.Variable second, Expr.Call convert] } check } choice
                },
                { Guard: null, Patterns: [var nil, Erlang.Pattern.Variable unused, Erlang.Pattern.Variable last], Body: Expr.Variable returned }]
                || !DistinctBindings(
                    item,
                    source,
                    id,
                    tail,
                    context,
                    acc
                ) || !IsEmptyListPattern(nil)
                || !IndependentVariables([unused], last) || IsWildcard(last) || last.Name != returned.Name
                || context.Name != first.Name || item.Name != second.Name || !MatchesVariables(convert.Arguments, source)
                || !ReadBooleanBranches(choice, out var yes, out var no) || !BooleanChain(check, [])
                || yes is not Expr.Call
                {
                    Arguments: [Expr.Variable rest, Expr.Variable input,
                    Expr.Call
                    {
                        Arguments: [Expr.Call { Function: AutoImportNames.Length } length, Expr.Variable value,
                        Expr.Variable key, Expr.Variable previous]
                    } combine]
                } replace || no is not Expr.Call keep
                || rest.Name != tail.Name || input.Name != context.Name || !MatchesVariables(
                    keep.Arguments,
                    tail,
                    context,
                    acc
                )
                || !owner.ResolvesErlangBif(length) || !MatchesVariables(length.Arguments, item)
                || value.Name != item.Name || key.Name != id.Name || previous.Name != acc.Name
                || !new[] { convert, check, combine, replace, keep }.All(call => TryResolveOrdinaryCallTarget(call, out _)))
                return null;

            return new(
                convert,
                check,
                length,
                combine,
                replace,
                keep
            );
        }

        private static Atom? ReadLexicographicUpdate(FunctionDefinition function)
        {
            if (function.Clauses is not [
                { Guard: null, Patterns: [.., Erlang.Pattern.Literal { Value: Atom empty }] } initial,
                {
                    Patterns: [.., Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable old, _, _] } previous],
                    Guard: Expr.Binary { Operator: ErlangOperators.Greater, Left: Expr.Variable left, Right: Expr.Variable right }
                } larger,
                {
                    Patterns: [.., var previousPattern],
                    Guard: Expr.Binary
                    {
                        Operator: ErlangOperators.NumericEqual or ErlangOperators.ExactEqual,
                        Left: Expr.Variable fresh, Right: Expr.Variable saved
                    },
                    Body: Expr.If
                    {
                        Clauses: [
                        {
                            Guard: Expr.Binary { Operator: ErlangOperators.Greater, Left: Expr.Variable x, Right: Expr.Variable y },
                            Body: var replace
                        },
                        { Guard: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }, Body: var retain }]
                    }
                } equal,
                { Guard: null, Patterns: [.., Erlang.Pattern.Variable fallback] variables, Body: Expr.Variable result }]
                || function.Arity != 4 || !IndependentVariables(variables) || IsWildcard(fallback) || result.Name != fallback.Name
                || !Identity(initial.Patterns, initial.Body, out _) || !Identity(larger.Patterns, larger.Body, out var high)
                || !Identity(equal.Patterns, replace, out var next) || !ReadPrior(
                    previousPattern,
                    retain,
                    next,
                    out var low
                )
                || !IndependentVariables(previous.Items, high)
                || IsWildcard(old) || left.Name != high[0].Name || right.Name != old.Name
                || fresh.Name != next[0].Name || saved.Name != low[0].Name || x.Name != next[1].Name || y.Name != low[1].Name)
                return null;

            return empty;

            static bool ReadPrior(
                Erlang.Pattern pattern,
                Expr body,
                Erlang.Pattern.Variable[] inputs,
                out Erlang.Pattern.Variable[] fields
            )
            {
                fields = [];
                if (pattern is AliasPattern alias)
                {
                    if (!TryReadPatternAlias(alias, out var bound, out pattern) || IsWildcard(bound)
                        || body is not Expr.Variable returned || returned.Name != bound.Name)
                    {
                        return false;
                    }

                    inputs = [.. inputs, bound];
                }
                else if (pattern is not Erlang.Pattern.Tuple direct || !Identity(direct.Items, body, out _))
                {
                    return false;
                }

                if (pattern is not Erlang.Pattern.Tuple { Items.Count: 3 } tuple || !IndependentVariables(tuple.Items, inputs))
                {
                    return false;
                }

                fields = tuple.Items.Cast<Erlang.Pattern.Variable>().ToArray();

                return DistinctBindings(fields);
            }

            static bool Identity(IReadOnlyList<Erlang.Pattern> parameters, Expr body, out Erlang.Pattern.Variable[] values)
            {
                values = parameters.Take(3).OfType<Erlang.Pattern.Variable>().ToArray();

                return values.Length == 3 && parameters.Count is 3 or 4 && DistinctBindings(values)
                    && body is Expr.Tuple tuple && MatchesVariables(tuple.Items, values);
            }
        }

        // Every successful length/1 proves both a bounded integer and the list
        // it measured. Keep that correlation when replacing the entire row, or
        // when preserving the accumulator from a previous recursive edge.
        private bool HasRankInvariant(
            FunctionDefinition fold,
            RankFold plan,
            FunctionDefinition update,
            Atom seed
        )
        {
            if (!HasOrdinaryClosedTryTarget(plan.Replace) || !HasOrdinaryClosedTryTarget(plan.Keep)
                || plan.Replace.Function != fold.Name || plan.Keep.Function != fold.Name
                || !HasOrdinaryClosedTryTarget(plan.Combine) || plan.Combine.Function != update.Name)
                return false;

            bool seeded = false;

            return HasOnlyLocalCalls(
                fold,
                fold.Arity,
                (_, call) =>
            {
                if (ReferenceEquals(call, plan.Replace) || ReferenceEquals(call, plan.Keep))
                    return true;

                if (call.Arguments[2] is not Expr.Literal constant || !seed.Equals(constant.Value))
                    return false;

                seeded = true;

                return true;
            }
            ) && seeded;
        }

        private bool TryEmitLexicographicUpdate(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || ReadLexicographicUpdate(function) is not { } seed
                || !HasOnlyLocalCalls(
                    function,
                    function.Arity,
                    (parent, site) =>
                    ReadRankFold(parent) is { } plan && ReferenceEquals(site, plan.Combine)
                    && HasRankInvariant(
                        parent,
                        plan,
                        function,
                        seed
                    )
                ))
                return false;

            int keep = Label();
            int replace = Label();
            owner.Op(IsTuple, LabelTag, replace);
            owner.EmitTypedRegister(3, AtomTypeBits | TupleTypeBits);
            owner.EmitTuplePart(3, 0, 4);
            owner.Op(IsGreaterOrEqual, LabelTag, replace);
            owner.EmitTypedRegister(
                4,
                IntegerTypeBits,
                0,
                ListLengthTypeMaximum
            );
            owner.EmitTypedRegister(
                0,
                IntegerTypeBits,
                0,
                ListLengthTypeMaximum
            );
            owner.Op(ExactEqualTest, LabelTag, keep);
            owner.EmitTypedRegister(
                0,
                IntegerTypeBits,
                0,
                ListLengthTypeMaximum
            );
            owner.EmitTypedRegister(
                4,
                IntegerTypeBits,
                0,
                ListLengthTypeMaximum
            );
            owner.EmitTuplePart(3, 1, 4);
            owner.Op(IsGreaterOrEqual, LabelTag, replace);
            owner.EmitTypedRegister(4, ProperListTypeBits);
            owner.EmitTypedRegister(1, ProperListTypeBits);
            Mark(keep);
            owner.MoveToX0(XRegisterTag, 3);
            owner.instructions.WriteByte(Return);
            Mark(replace);
            EmitOwnedRecordHeap(4, 3);
            owner.EmitTagMatchTuple(
                0,
                (XRegisterTag, 0),
                (XRegisterTag, 1),
                (XRegisterTag, 2)
            );
            owner.instructions.WriteByte(Return);

            return true;
        }

        private bool TryEmitRankFold(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || ReadRankFold(function) is not { } plan)
                return false;

            int done = Label();
            int skip = Label();
            owner.EmitNonemptyList(0, done);
            owner.EmitListParts(
                0,
                XRegisterTag,
                3,
                XRegisterTag,
                4
            );
            EmitTupleArityGuard(3, 3, failure);
            EmitFrameAllocation(5, 5);
            EmitFrameInitialization(0, 1);
            SaveOutgoingX(3, 1);
            SaveOutgoingX(4, 2);
            SaveOutgoingX(2, 3);
            SaveOutgoingX(1, 4);
            owner.EmitTuplePart(3, 1, 0);
            var at = EmitBranchCall(plan.Convert, location);
            owner.Op(GetTupleElement, YRegisterTag, 1);
            owner.Operand(BeamWire.UnsignedTag, 0);
            owner.Operand(YRegisterTag, 0);
            ReloadOutgoingY(0, 1);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                2
            );
            ReloadOutgoingY(4, 0);
            at = EmitBranchCall(plan.Check, at);
            owner.Op(ExactEqualTest, LabelTag, skip);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(Term.A(ErlangBooleanAtoms.True));
            owner.EmitCallLine(plan.Measure, at);
            owner.Op(GcBifOne, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 0);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, AutoImportNames.Length, 1));
            owner.Operand(YRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            EmitSavedRecordField(1, 2, 2);
            ReloadOutgoingY(0, 1);
            ReloadOutgoingY(3, 3);
            owner.MoveRegister(
                YRegisterTag,
                2,
                YRegisterTag,
                3
            );
            EmitRangeTrim(3, 2);
            var next = EmitBranchCall(plan.Combine, CallLocation(plan.Measure, at));
            ReloadOutgoingY(1, 1);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                2
            );
            ReloadOutgoingY(0, 0);
            EmitProtectedProjectionTail(plan.Replace, 2, next);
            Mark(skip);
            ReloadOutgoingY(3, 2);
            ReloadOutgoingY(4, 1);
            ReloadOutgoingY(2, 0);
            EmitProtectedProjectionTail(plan.Keep, 5, at);
            Mark(done);
            EmitProjectionTest(IsNil, 0, failure);
            owner.MoveToX0(XRegisterTag, 2);
            owner.instructions.WriteByte(Return);

            return true;
        }

        private bool TryEmitRankProjection(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Variable key, Erlang.Pattern.Variable list], Body: Expr.Case
                        {
                            Value: Expr.Call { Arguments: [Expr.Variable a, Expr.Variable b, Expr.Literal { Value: Atom seed }] } fold,
                            Clauses: [
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [var unused, var dropped, Erlang.Pattern.Literal chosen] }],
                                Body: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }
                            },
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Variable wildcard],
                                Body: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.False } }
                            }]
                        }
                    }]
                || !IndependentVariables([unused, dropped], key, list) || !DistinctBindings(key, list) || !IsWildcard(wildcard)
                || a.Name != list.Name || b.Name != key.Name || !HasOrdinaryClosedTryTarget(fold)
                || !localFunctions.TryGetValue((fold.Function, 3), out var worker) || ReadRankFold(worker) is not { } plan
                || !localFunctions.TryGetValue((plan.Combine.Function, 4), out var update)
                || !seed.Equals(ReadLexicographicUpdate(update)) || !HasRankInvariant(
                    worker,
                    plan,
                    update,
                    seed
                ))
                return false;

            int other = Label();
            EmitFrameAllocation(2, 0);
            owner.EmitConstant(seed, 2);
            owner.Op(Swap, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            EmitBranchCall(fold, location);
            owner.Op(IsTuple, LabelTag, other);
            owner.EmitTypedRegister(0, AtomTypeBits | TupleTypeBits);
            owner.EmitTuplePart(0, 2, 0);
            EmitGuardValueEquality(0, chosen.Value, 0);
            owner.EmitFrameReturn(0);
            Mark(other);
            owner.EmitConstant(Term.A(ErlangBooleanAtoms.False), 0);
            owner.EmitFrameReturn(0);

            return true;
        }
    }
}
