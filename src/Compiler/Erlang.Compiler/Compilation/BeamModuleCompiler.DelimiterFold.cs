using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool HasComparedColumn(FunctionDefinition target, int position)
        {
            bool seeded = false;

            return HasOnlyLocalCalls(
                target,
                target.Arity,
                (caller, call) =>
            {
                if (owner.IsDeclaredNative((caller.Name, caller.Arity)))
                {
                    return false;
                }

                var source = call.Arguments[position];
                if (IsBooleanResult(source, true) || source is Expr.Binary
                    {
                        Operator: ErlangOperators.ExactEqual
                    or ErlangOperators.ExactNotEqual or ErlangOperators.NumericEqual or ErlangOperators.NumericNotEqual
                    })
                {
                    seeded = true;

                    return true;
                }

                return caller.Name == target.Name && caller.Arity == target.Arity
                    && source is Expr.Variable input
                    && caller.Clauses.FirstOrDefault(row => HasUnshadowedInvocation(row, call)) is { } arm
                    && arm.Patterns[position] is Erlang.Pattern.Variable bound && !IsWildcard(bound) && input.Name == bound.Name;
            }
            ) && seeded;
        }

        private static bool ReadNegativeLiteralFilter(Expr filter, Erlang.Pattern.Variable flag, out Term literal)
        {
            literal = null!;

            return filter is Expr.ListComprehension
            {
                Items: [var item], Qualifiers: [
                ComprehensionQualifier.Filter { Expression: Expr.Unary { Operator: ErlangOperators.Not, Operand: Expr.Variable input } }]
            }
                && input.Name == flag.Name && TryFoldSourceConstant(item, out literal);
        }

        private bool TryEmitDelimiterFold(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || function.Arity != 3
                || function.Clauses.Count != 10 || function.Clauses.Any(row => row.Guard is not null))
            {
                return false;
            }

            var rows = function.Clauses;
            if (ReadClosedListPattern(rows[0].Patterns[0]) is not Cons
                {
                    Head: Integer separator,
                    Tail: Cons { Head: Integer repeated, Tail: Nil } single
                }
                || !separator.Equals(repeated)
                || rows[0].Patterns[1] is not Erlang.Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.False } }
                || rows[0].Patterns[2] is not Erlang.Pattern.Variable || !ReadSkip(rows[0], out var duplicate)
                || rows[1] is not
                {
                    Patterns: [Erlang.Pattern.List
                    {
                        Items: [Erlang.Pattern.Variable input, Erlang.Pattern.Literal { Value: Integer last }],
                        Tail: null
                    }, Erlang.Pattern.Variable test, Erlang.Pattern.Variable param],
                    Body: Expr.List
                    {
                        Tail: null, Items: [
                        Expr.Case
                        {
                            Value: Expr.Variable source, Clauses: [
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Tuple
                                {
                                    Items: [Erlang.Pattern.Literal { Value: Atom tag },
                                Erlang.Pattern.Variable member]
                                }], Body: Expr.Call convert
                            },
                            { Guard: null, Patterns: [var ignored], Body: Expr.Variable intact }]
                        }, var wrapped]
                    }
                }
                || !separator.Equals(last) || !DistinctBindings(
                    input,
                    test,
                    param,
                    member
                )
                || !IndependentVariables(
                    [ignored],
                    input,
                    test,
                    param
                ) || !MatchesVariables(convert.Arguments, param, member)
                || !HasOrdinaryClosedTryTarget(convert) || source.Name != input.Name || intact.Name != input.Name
                || !ReadNegativeLiteralFilter(wrapped, test, out var extra)
                || !single.Equals(ReadClosedListPattern(rows[2].Patterns[0]))
                || rows[2].Patterns is not [_, Erlang.Pattern.Variable flag, var drop]
                || !IndependentVariables([drop], flag) || IsWildcard(flag)
                || !ReadNegativeLiteralFilter(rows[2].Body, flag, out var optional)
                || rows[3].Patterns is not [Erlang.Pattern.List { Items: [var element], Tail: null },
                    Erlang.Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } yes }, var unused]
                || !IndependentVariables([element, unused]) || !ReadSkip(rows[3], out var dangling)
                || rows[4].Patterns is not [Erlang.Pattern.List
                {
                    Items: [Erlang.Pattern.Literal { Value: Integer token }],
                    Tail: { } skip
                }, var x, var y]
                || !separator.Equals(token) || !IndependentVariables([skip, x, y]) || !ReadSkip(rows[4], out var leading)
                || leading.Call.Function != duplicate.Call.Function || !leading.Value.Equals(duplicate.Value))
            {
                return false;
            }

            if (rows[5] is not
                {
                    Patterns: [Erlang.Pattern.List
                    {
                        Items: [Erlang.Pattern.Tuple
                        {
                            Items: [
                        Erlang.Pattern.Literal { Value: Atom key }, Erlang.Pattern.Variable field]
                        }], Tail: Erlang.Pattern.Variable firstRest
                    },
                        Erlang.Pattern.Variable firstFlag, Erlang.Pattern.Variable firstContext],
                    Body: Expr.List { Items: [Expr.Call map], Tail: Expr.Call one }
                }
                || !tag.Equals(key) || !DistinctBindings(
                    field,
                    firstRest,
                    firstFlag,
                    firstContext
                )
                || !MatchesVariables(map.Arguments, firstContext, field) || !HasOrdinaryClosedTryTarget(map)
                || !MatchesVariables(
                    one.Arguments,
                    firstRest,
                    firstFlag,
                    firstContext
                ) || !HasOrdinaryClosedTryTarget(one)
                || rows[6] is not
                {
                    Patterns: [Erlang.Pattern.List
                    {
                        Items: [Erlang.Pattern.Variable left, Erlang.Pattern.Literal { Value: Integer gap },
                        Erlang.Pattern.Variable right], Tail: Erlang.Pattern.Variable secondRest
                    },
                        Erlang.Pattern.Variable secondFlag, Erlang.Pattern.Variable secondContext],
                    Body: Expr.List { Items: [Expr.Variable a, var insert, Expr.Variable b], Tail: Expr.Call two }
                }
                || !DistinctBindings(
                    left,
                    right,
                    secondRest,
                    secondFlag,
                    secondContext
                )
                || !TryFoldSourceConstant(insert, out var middle) || left.Name != a.Name || right.Name != b.Name
                || !MatchesVariables(
                    two.Arguments,
                    secondRest,
                    secondFlag,
                    secondContext
                ) || !HasOrdinaryClosedTryTarget(two)
                || rows[7] is not
                {
                    Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Variable head], Tail: Erlang.Pattern.Variable thirdRest },
                        Erlang.Pattern.Variable thirdFlag, Erlang.Pattern.Variable thirdContext],
                    Body: Expr.List { Items: [Expr.Variable retained], Tail: Expr.Call three }
                }
                || !DistinctBindings(
                    head,
                    thirdRest,
                    thirdFlag,
                    thirdContext
                ) || head.Name != retained.Name
                || !MatchesVariables(
                    three.Arguments,
                    thirdRest,
                    thirdFlag,
                    thirdContext
                ) || !HasOrdinaryClosedTryTarget(three)
                || rows[8] is not
                {
                    Patterns: [AliasPattern alias,
                    Erlang.Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.False } }, var unusedLast], Body: Expr.Variable result
                }
                || !TryReadPatternAlias(alias, out var empty, out var nil) || !IsEmptyListPattern(nil)
                || !IndependentVariables([unusedLast], empty) || IsWildcard(empty) || result.Name != empty.Name
                || rows[9].Patterns is not [var end, Erlang.Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } },
                    Erlang.Pattern.Variable] || !IsEmptyListPattern(end) || !ReadSkip(rows[9], out var missing)
                || !HasComparedColumn(function, 1))
            {
                return false;
            }

            int pair = Label();
            int identity = Label();
            int merged = Label();
            int attach = Label();
            int trailing = Label();
            int unit = Label();
            int plain = Label();
            int many = Label();
            int scalar = Label();
            int invalid = Label();
            int range = Label();
            int passthrough = Label();
            int exhausted = Label();
            int absent = Label();
            owner.EmitNonemptyList(0, exhausted);
            owner.EmitListParts(
                0,
                XRegisterTag,
                3,
                XRegisterTag,
                0
            );
            EmitColumnComparison(3, separator, pair);
            EmitColumnComparison(0, single, trailing);
            EmitColumnComparison(1, yes, invalid);

            Mark(pair);
            EmitColumnComparison(0, single, trailing);
            EmitFrameAllocation(4, 2);
            SaveOutgoingX(3, 0);
            SaveOutgoingX(1, 1);
            owner.Op(IsTaggedTuple, LabelTag, identity);
            owner.Operand(XRegisterTag, 3);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.LiteralOperand(tag);
            owner.EmitTuplePart(3, 1, 1);
            EmitFrameInitialization(0, 1);
            owner.MoveToX0(XRegisterTag, 2);
            EmitBranchCall(convert, location);
            JumpTo(merged);
            Mark(identity);
            ReloadOutgoingY(0, 0);
            Mark(merged);
            EmitColumnComparison(
                1,
                yes,
                attach,
                tag: YRegisterTag
            );
            EmitOwnedRecordHeap(ConsHeapWords, 1);
            EmitFormattingSingleton(XRegisterTag, 0, new Cons(Nil.Value, Nil.Value));
            owner.EmitFrameReturn(2);
            Mark(attach);
            EmitOwnedRecordHeap(ConsHeapWords, 1);
            EmitFormattingSingleton(XRegisterTag, 0, new Cons(new Cons(extra, Nil.Value), Nil.Value));
            owner.EmitFrameReturn(2);

            Mark(trailing);
            EmitColumnComparison(3, separator, plain);
            owner.EmitNilTest(XRegisterTag, 0, many);
            EmitColumnComparison(1, yes, unit);
            owner.EmitLiteralReturn(Nil.Value);
            Mark(unit);
            owner.EmitLiteralReturn(new Cons(optional, Nil.Value));
            Mark(plain);
            owner.EmitNilTest(XRegisterTag, 0, many);
            EmitColumnComparison(1, yes, many);
            Reject(dangling);

            Mark(many);
            owner.Op(IsTuple, LabelTag, scalar);
            owner.Operand(XRegisterTag, 3);
            EmitProvenTupleTag(
                3,
                key,
                2,
                range
            );
            EmitFrameAllocation(4, 3);
            SaveOutgoingX(0, 0);
            SaveOutgoingX(2, 1);
            SaveOutgoingX(1, 2);
            owner.EmitTuplePart(3, 1, 1);
            owner.MoveToX0(XRegisterTag, 2);
            var at = EmitBranchCall(map, location);
            ReloadOutgoingY(0, 3);
            ReloadOutgoingY(2, 1);
            SaveOutgoingX(0, 2);
            ReloadOutgoingY(1, 2);
            EmitRangeTrim(2, 1);
            owner.MoveToX0(XRegisterTag, 3);
            EmitBranchCall(one, at);
            EmitOwnedRecordHeap(ConsHeapWords, 1);
            EmitDigitCons(YRegisterTag, 0);
            owner.EmitFrameReturn(1);

            Mark(scalar);
            EmitColumnComparison(3, separator, range);
            Mark(invalid);
            Reject(leading);
            Mark(range);
            owner.EmitNonemptyList(0, passthrough);
            owner.EmitListParts(
                0,
                XRegisterTag,
                4,
                XRegisterTag,
                5
            );
            EmitColumnComparison(4, gap, passthrough);
            owner.EmitNonemptyList(5, passthrough);
            EmitFrameAllocation(6, 2);
            SaveOutgoingX(3, 1);
            owner.EmitListParts(
                5,
                YRegisterTag,
                0,
                XRegisterTag,
                0
            );
            EmitBranchCall(two, location);
            EmitOwnedRecordHeap(3 * ConsHeapWords, 1);
            EmitDigitCons(YRegisterTag, 0);
            EmitFormattingCons(() => owner.LiteralOperand(middle));
            EmitDigitCons(YRegisterTag, 1);
            owner.EmitFrameReturn(2);

            Mark(passthrough);
            EmitFrameAllocation(4, 1);
            SaveOutgoingX(3, 0);
            EmitBranchCall(three, location);
            EmitOwnedRecordHeap(ConsHeapWords, 1);
            EmitDigitCons(YRegisterTag, 0);
            owner.EmitFrameReturn(1);
            Mark(exhausted);
            owner.EmitNilTest(XRegisterTag, 0, failure);
            EmitColumnComparison(1, yes, absent);
            Reject(missing);
            Mark(absent);
            owner.instructions.WriteByte(Return);

            return true;

            bool ReadSkip(Clause row, out (Expr.Call Call, Term Value) resultPair)
            {
                if (row.Body is Expr.Call { Arguments: [var item] } call && HasOrdinaryClosedTryTarget(call)
                    && TryFoldSourceConstant(item, out var value))
                {
                    resultPair = (call, value);

                    return true;
                }

                resultPair = default;

                return false;
            }

            void Reject((Expr.Call Call, Term Value) rejected)
            {
                owner.EmitConstant(rejected.Value, 0);
                EmitPreparedTail(rejected.Call, location);
            }
        }
    }
}
