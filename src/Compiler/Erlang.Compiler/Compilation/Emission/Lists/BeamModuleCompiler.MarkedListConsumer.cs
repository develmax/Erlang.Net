using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record CheckedFoldResult(
            Expr.Call Fold,
            Expr.Call? Project,
            Atom Flag,
            Term Extra,
            Expr.Call Exact,
            long Count,
            Expr.Call Short,
            Atom Other,
            long Upper,
            Expr.Binary? Deficit,
            Expr.Call Fill,
            Term Seed,
            Expr.Call Raise,
            Term Outer,
            Term Inner,
            Term Reason
        );

        private CheckedFoldResult? ReadCheckedFoldResult(
            Expr.Case decision,
            Erlang.Pattern.Variable? head,
            Erlang.Pattern.Variable tail,
            Erlang.Pattern.Variable[] parameters,
            bool sharedFlag
        )
        {
            if (decision.Value is not Expr.Call
                {
                    Arguments: [
                    Expr.Variable cursor, Expr.Literal { Value: Atom flag }, var initial, var last
                ]
                } fold
                || cursor.Name != tail.Name || !TryFoldSourceConstant(last, out var extra)
                || !HasOrdinaryClosedTryTarget(fold) || ReadMarkedListFold(localFunctions[(fold.Function, 4)]) is not { } plan
                || plan.Collect is not { Module: ListModuleNames.Module, Function: ListModuleNames.Flatten, Arguments.Count: 1 }
                || !NeverReturns(plan.Reject, []) || flag.Name != (sharedFlag ? plan.Seen.Name : plan.Initial.Name))
            {
                return null;
            }

            Expr.Call? project = null;
            if (head is null)
            {
                if (!IsNilExpression(initial))
                {
                    return null;
                }
            }
            else if (initial is Expr.List { Items: [Expr.Call convert], Tail: null } && HasOrdinaryClosedTryTarget(convert)
                && MatchesVariables(convert.Arguments, head))
            {
                project = convert;
            }
            else
            {
                return null;
            }

            if (decision.Clauses is not [
                {
                    Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom exactFlag }, Erlang.Pattern.Variable a] }],
                    Guard: Expr.Binary
                    {
                        Operator: ErlangOperators.NumericEqual or ErlangOperators.ExactEqual,
                        Left: Expr.Call exact, Right: Expr.Literal { Value: Integer required }
                    },
                    Body: Expr.Variable result
                },
                {
                    Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom other }, Erlang.Pattern.Variable b] }],
                    Guard: Expr.Binary { Left: Expr.Call length, Right: Expr.Literal { Value: Integer upper } } compare,
                    Body: var build
                },
                {
                    Patterns: [Erlang.Pattern.Tuple { Items: [var finalFlag, Erlang.Pattern.Variable c] }], Guard: null,
                    Body: Expr.Call
                    {
                        Function: AutoImportNames.Throw, Arguments: [
                        Expr.Tuple
                        {
                            Items: [Expr.Literal outer, Expr.Tuple
                            {
                                Items: [
                            Expr.Literal inner, Expr.Tuple { Items: [Expr.Literal reason, ..] } payload
                        ]
                            }]
                        }
                    ]
                    } raise
                }]
                || exactFlag.Name != flag.Name || other.Name != plan.Seen.Name || !owner.ResolvesErlangBif(raise)
                || !DistinctBindings([.. parameters, a]) || !DistinctBindings([.. parameters, b]) || !DistinctBindings([.. parameters, c])
                || !IsUnaryBif(exact, AutoImportNames.Length, a) || !IsUnaryBif(length, AutoImportNames.Length, b)
                || a.Name != result.Name || TermOrderLowerBound(required) is not long count || count <= 0 || count > ListLengthTypeMaximum
                || TermOrderLowerBound(upper) is not long limit || limit <= 0 || limit > ListLengthTypeMaximum)
            {
                return null;
            }

            Expr.Binary? deficit = null;
            Expr.Call fill;
            Term seed;
            if (sharedFlag)
            {
                if (compare.Operator != ErlangOperators.Less || count != limit
                    || finalFlag is not Erlang.Pattern.Literal { Value: Atom seen } || seen.Name != plan.Seen.Name
                    || !MatchesVariables(payload.Items.Skip(1).ToArray(), c)
                    || build is not Expr.Binary { Operator: ErlangOperators.Append } merge
                    || (head is null ? merge.Left : merge.Right) is not Expr.Variable saved || saved.Name != b.Name
                    || (head is null ? merge.Right : merge.Left) is not Expr.Call
                    {
                        Arguments: [
                        Expr.Binary
                        {
                            Operator: ErlangOperators.Minus, Left: Expr.Literal { Value: Integer target }, Right: var measure
                        } delta, var pad
                    ]
                    } generate || !BindActionCall(ref generate)
                    || target.Value != count || !IsUnaryBif(measure, AutoImportNames.Length, b) || !TryFoldSourceConstant(pad, out seed))
                {
                    return null;
                }

                deficit = delta;
                fill = generate;
                limit--;
            }
            else
            {
                if (compare.Operator != ErlangOperators.LessOrEqual || finalFlag is not Erlang.Pattern.Variable dynamicFlag
                    || !DistinctBindings([.. parameters, c, dynamicFlag]) || !MatchesVariables(payload.Items.Skip(1).ToArray(), dynamicFlag, c)
                    || build is not Expr.Call { Arguments: [Expr.Variable input, var init] } transform
                    || !HasOrdinaryClosedTryTarget(transform) || input.Name != b.Name || !TryFoldSourceConstant(init, out seed))
                {
                    return null;
                }

                fill = transform;
            }

            return new CheckedFoldResult(
                fold,
                project,
                flag,
                extra,
                exact,
                count,
                length,
                other,
                limit,
                deficit,
                fill,
                seed,
                raise,
                outer.Value,
                inner.Value,
                reason.Value
            );
        }

        private bool TryEmitCheckedFoldResults(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Patterns: [Erlang.Pattern.List
                    {
                        Items: [Erlang.Pattern.Literal { Value: Atom first }, Erlang.Pattern.Literal { Value: Atom second }],
                        Tail: Erlang.Pattern.Variable suffix
                    }], Guard: null,
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.List { Items: [Erlang.Pattern.Variable head], Tail: Erlang.Pattern.Variable rest },
                            Value: Expr.Call reverseTail
                        }, Expr.Case prefix
                    ]
                    }
                },
                {
                    Patterns: [Erlang.Pattern.Variable input], Guard: null, Body: Expr.Case
                    {
                        Value: Expr.Call reverseAll, Clauses: [
                        {
                            Patterns: [Erlang.Pattern.List
                            {
                                Items: [Erlang.Pattern.Literal { Value: Atom left }, Erlang.Pattern.Literal { Value: Atom right }],
                                Tail: Erlang.Pattern.Variable cursor
                            }], Guard: null, Body: Expr.Case postfix
                        },
                        {
                            Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Variable item], Tail: Erlang.Pattern.Variable remaining }],
                            Guard: null, Body: Expr.Case general
                        }
                    ]
                    }
                }]
                || !DistinctBindings(suffix, head, rest) || !DistinctBindings(input, cursor) || !DistinctBindings(input, item, remaining)
                || !IsListReverse(reverseTail) || !MatchesVariables(reverseTail.Arguments, suffix)
                || !IsListReverse(reverseAll) || !MatchesVariables(reverseAll.Arguments, input)
                || ReadCheckedFoldResult(
                    prefix,
                    head,
                    rest,
                    [suffix, head, rest],
                    true
                ) is not { } before
                || ReadCheckedFoldResult(
                    postfix,
                    null,
                    cursor,
                    [input, cursor],
                    true
                ) is not { } after
                || ReadCheckedFoldResult(
                    general,
                    item,
                    remaining,
                    [input, item, remaining],
                    false
                ) is not { } ordinary)
            {
                return false;
            }

            int fillBefore = Label();
            int other = Label();
            int success = Label();
            int shortList = Label();
            int fillAfter = Label();
            int plain = Label();
            int unchanged = Label();
            int invalid = Label();
            int prefixFailure = Label();
            int emptySuffix = Label();
            int postfixFailure = Label();
            int emptyInput = Label();
            EmitProjectList(
                0,
                1,
                2,
                other
            );
            EmitProjectionTest(ExactEqualTest, 1, other);
            owner.LiteralOperand(first);
            EmitProjectList(
                2,
                1,
                2,
                other
            );
            EmitProjectionTest(ExactEqualTest, 1, other);
            owner.LiteralOperand(second);
            Reverse(reverseTail, 3, emptySuffix);
            Collect(before, CallLocation(reverseTail, location));
            Extract(before, prefixFailure);
            CompareCount(
                ExactNotEqualTest,
                success,
                0,
                before.Count
            );
            Extend(before, fillBefore, true);
            Mark(other);
            Reverse(reverseAll, 1, emptyInput);
            EmitProjectionTest(ExactEqualTest, 0, plain);
            owner.LiteralOperand(left);
            owner.Op(IsNonemptyList, LabelTag, plain);
            owner.Operand(YRegisterTag, 0);
            owner.Op(GetList, YRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            owner.Operand(XRegisterTag, 2);
            EmitProjectionTest(ExactEqualTest, 1, plain);
            owner.LiteralOperand(right);
            Collect(after, CallLocation(reverseAll, location));
            Extract(after, postfixFailure);
            CompareCount(
                ExactEqualTest,
                shortList,
                0,
                after.Count
            );
            Mark(success);
            ReloadOutgoingY(0, 0);
            owner.EmitFrameReturn(1);
            Mark(shortList);
            Extend(after, fillAfter, false);
            Mark(plain);
            Collect(ordinary, default);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitTuplePart(0, 1, 0);
            EmitProjectionTest(ExactEqualTest, 1, unchanged);
            owner.LiteralOperand(ordinary.Other);
            owner.EmitCallLine(ordinary.Short, default);
            EmitMeasuredList(
                0,
                2,
                0,
                2
            );
            CompareCount(
                IsGreaterOrEqual,
                invalid,
                2,
                ordinary.Upper
            );
            owner.EmitConstant(ordinary.Seed, 1);
            EmitProtectedProjectionTail(ordinary.Fill, 1, location);
            Mark(unchanged);
            owner.EmitCallLine(ordinary.Exact, default);
            EmitMeasuredList(
                0,
                2,
                0,
                2
            );
            CompareCount(
                ExactEqualTest,
                invalid,
                2,
                ordinary.Count
            );
            owner.EmitFrameReturn(1);
            Mark(invalid);
            Reject(ordinary, true);
            Mark(prefixFailure);
            owner.EmitLine(CallLocation(before.Fold, location));
            owner.Op(CaseEnd, XRegisterTag, 0);
            Mark(emptySuffix);
            owner.EmitLine(CallLocation(reverseTail, location));
            owner.Op(BadMatch, AtomTag, NilAtomIndex);
            Mark(postfixFailure);
            owner.EmitLine(CallLocation(after.Fold, location));
            owner.Op(CaseEnd, XRegisterTag, 0);
            Mark(emptyInput);
            owner.EmitLine(CallLocation(reverseAll, location));
            owner.Op(CaseEnd, AtomTag, NilAtomIndex);

            return true;

            void Reverse(Expr.Call reverse, int live, int fail)
            {
                EmitFrameAllocation(live, 1);
                EmitFrameInitialization(0, 1);
                if (live > 1)
                {
                    owner.MoveToX0(XRegisterTag, 2);
                }

                EmitBranchCall(reverse, location);
                owner.EmitNonemptyList(0, fail);
                owner.EmitListParts(
                    0,
                    XRegisterTag,
                    0,
                    YRegisterTag,
                    0
                );
            }

            void Collect(CheckedFoldResult action, BeamSourceLocation previous)
            {
                if (action.Project is { } project)
                {
                    previous = EmitBranchCall(project, previous);
                    EmitOwnedRecordHeap(ConsHeapWords, 1);
                    EmitFormatCons(
                        XRegisterTag,
                        0,
                        null,
                        0,
                        2
                    );
                }

                owner.EmitConstant(action.Flag, 1);
                owner.EmitConstant(action.Extra, 3);
                if (action.Project is null)
                {
                    owner.MoveToX0(XRegisterTag, 2);
                    owner.EmitConstant(Nil.Value, 2);
                }
                else
                {
                    ReloadOutgoingY(0, 0);
                }

                EmitFrameInitialization(0, 1);
                EmitBranchCall(action.Fold, previous);
            }

            void Extract(CheckedFoldResult action, int fail)
            {
                owner.Op(IsTaggedTuple, LabelTag, fail);
                owner.EmitTypedRegister(0, TupleTypeBits);
                owner.Operand(BeamWire.UnsignedTag, 2);
                owner.LiteralOperand(action.Flag);
                owner.Op(GetTupleElement, XRegisterTag, 0);
                owner.Operand(BeamWire.UnsignedTag, 1);
                owner.Operand(YRegisterTag, 0);
                owner.EmitCallLine(action.Exact, default);
                owner.Op(GcBifOne, LabelTag, 0);
                owner.Operand(BeamWire.UnsignedTag, 0);
                owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, AutoImportNames.Length, 1));
                owner.EmitTypedRegister(0, ProperListTypeBits, registerTag: YRegisterTag);
                owner.Operand(XRegisterTag, 0);
            }

            void CompareCount(
                byte opcode,
                int failure,
                int source,
                long count
            )
            {
                owner.Op(opcode, LabelTag, failure);
                if (opcode == IsGreaterOrEqual)
                {
                    owner.LiteralOperand(Term.I(count));
                }

                owner.EmitTypedRegister(
                    source,
                    IntegerTypeBits,
                    0,
                    ListLengthTypeMaximum
                );
                if (opcode != IsGreaterOrEqual)
                {
                    owner.LiteralOperand(Term.I(count));
                }
            }

            void Extend(CheckedFoldResult action, int fail, bool prepend)
            {
                CompareCount(
                    IsGreaterOrEqual,
                    fail,
                    0,
                    action.Upper
                );
                var current = EmitLocatedOperator(action.Deficit!, default);
                EmitCheckedArithmetic(ErlangOperators.Minus, 1);
                owner.LiteralOperand(Term.I(action.Count));
                owner.EmitTypedRegister(
                    0,
                    IntegerTypeBits,
                    0,
                    action.Upper
                );
                owner.Operand(XRegisterTag, 0);
                owner.EmitConstant(action.Seed, 1);
                EmitBranchCall(action.Fill, current);
                if (prepend)
                {
                    ReloadOutgoingY(0, 1);
                }
                else
                {
                    owner.MoveRegister(
                        XRegisterTag,
                        0,
                        XRegisterTag,
                        1
                    );
                    ReloadOutgoingY(0, 0);
                }

                EmitAppendTail(1);
                Mark(fail);
                Reject(action, false);
            }

            void Reject(CheckedFoldResult action, bool includeFlag)
            {
                EmitOwnedRecordHeap(includeFlag ? 10 : 9, includeFlag ? 2 : 0);
                owner.EmitTupleHeader(XRegisterTag, includeFlag ? 3 : 2);
                owner.LiteralOperand(action.Reason);
                if (includeFlag)
                {
                    owner.Operand(XRegisterTag, 1);
                }

                owner.Operand(includeFlag ? XRegisterTag : YRegisterTag, 0);
                foreach (var tag in new[] { action.Inner, action.Outer })
                {
                    owner.EmitTupleHeader(XRegisterTag, 2);
                    owner.LiteralOperand(tag);
                    owner.Operand(XRegisterTag, 0);
                }

                EmitBranchTail(action.Raise, 1, default);
            }
        }
    }
}
