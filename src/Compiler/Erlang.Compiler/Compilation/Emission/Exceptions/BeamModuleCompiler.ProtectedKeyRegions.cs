using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record ProtectedKey(Expr.Call Read, Term Table, Atom Absent);

        private static ProtectedKey? ReadProtectedKey(Expr value, Erlang.Pattern.Variable input, params Erlang.Pattern.Variable[] outer)
        {
            if (value is not Expr.Try
                {
                    After: null,
                    Body: Expr.Call { Module: not null, DynamicRemote: false, Arguments: [var source, Expr.Variable key] } call,
                    Clauses: [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.List
                        {
                            Tail: null, Items: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable expected, Erlang.Pattern.Variable projected] }]
                        }],
                        Body: Expr.Variable result
                    },
                    { Guard: null, Patterns: [var empty], Body: Expr.Literal { Value: Atom absent } }
                    ],
                    Catches: [
                    { Guard: null, Patterns: [Erlang.Pattern.Tuple { Items.Count: 3 } catchAll], Body: Expr.Literal fallback }
                    ]
                }
                || !catchAll.Items.All(IsEffectWildcard) || !absent.Equals(fallback.Value)
                || key.Name != input.Name || key.Name != expected.Name || result.Name != projected.Name
                || !DistinctBindings([input, projected, .. outer]) || !IsEmptyListPattern(empty)
                || !AttributeLiteral.TryNormalizeConstant(source, out var table))
            {
                return null;
            }

            return new(call, table, absent);
        }

        // Keep X0 intact until every list, tuple, tail and equality test has succeeded.
        private void EmitSingletonKeyProjection(int empty, int unmatched, int slot)
        {
            owner.EmitNonemptyList(0, empty);
            owner.EmitListParts(
                0,
                XRegisterTag,
                1,
                XRegisterTag,
                2
            );
            owner.EmitTupleCheck(1, 2, unmatched);
            owner.EmitNilTest(XRegisterTag, 2, unmatched);
            owner.EmitTuplePart(1, 0, 2);
            owner.Op(ExactEqualTest, LabelTag, unmatched);
            owner.Operand(XRegisterTag, 2);
            owner.Operand(YRegisterTag, slot);
            owner.EmitTuplePart(1, 1, 0);
        }

        private void EmitProtectedLookupRegion(
            ProtectedKey read,
            int slot,
            int token,
            BeamSourceLocation previous,
            bool keyInX0 = true,
            Action<int>? onFound = null,
            Action? otherwise = null,
            Action? failures = null
        )
        {
            int empty = Label();
            int caught = Label();
            int missing = otherwise is null ? 0 : Label();
            int unmatched = Label();
            owner.Op(TryEnter, YRegisterTag, token);
            owner.Operand(LabelTag, caught);
            owner.MoveRegister(
                keyInX0 ? XRegisterTag : YRegisterTag,
                keyInX0 ? 0 : slot,
                XRegisterTag,
                1
            );
            owner.EmitConstant(read.Table, 0);
            owner.EmitCallLine(read.Read, previous);
            owner.EmitStaticRemoteCall(read.Read);
            owner.Op(TryEnd, YRegisterTag, token);
            EmitSingletonKeyProjection(empty, unmatched, slot);
            if (onFound is null)
            {
                owner.EmitFrameReturn(token + 1);
            }
            else
            {
                owner.Op(ExactNotEqualTest, LabelTag, missing);
                owner.Operand(XRegisterTag, 0);
                owner.LiteralOperand(read.Absent);
                onFound(missing);
            }

            Mark(empty);
            owner.EmitNilTest(XRegisterTag, 0, unmatched);
            if (otherwise is null)
            {
                owner.EmitConstant(read.Absent, 0);
                owner.EmitFrameReturn(token + 1);
            }
            else
            {
                owner.Op(Jump, LabelTag, missing);
            }

            Mark(caught);
            owner.Op(TryCase, YRegisterTag, token);
            if (otherwise is null)
            {
                owner.EmitConstant(read.Absent, 0);
                owner.EmitFrameReturn(token + 1);
            }
            else
            {
                Mark(missing);
                otherwise();
            }

            failures?.Invoke();
            Mark(unmatched);
            owner.EmitLine(CallLocation(read.Read, previous));
            owner.Op(TryCaseEnd, XRegisterTag, 0);
        }

        private bool TryEmitProtectedLookupRegions(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [{ Guard: null } row])
            {
                return false;
            }

            if (row.Patterns is [Erlang.Pattern.Variable key] && ReadProtectedKey(row.Body, key) is { } lookup)
            {
                EmitBranchFrame(1, 0, 1);
                EmitProtectedLookupRegion(
                    lookup,
                    0,
                    1,
                    location
                );

                return true;
            }

            return TryEmitCheckedLookupEffects(row) || TryEmitFallbackLookupTails(row);
        }

        private bool TryEmitCheckedLookupEffects(Clause row)
        {
            if (row.Patterns is not [Erlang.Pattern.Variable key, Erlang.Pattern.Variable compare] || !DistinctBindings(key, compare)
                || row.Body is not Expr.Sequence
                {
                    Items: [
                        Expr.Case
                    {
                        Value: var value, Clauses: [
                        { Guard: null, Patterns: [Erlang.Pattern.Literal absent], Body: Expr.Literal },
                        { Guard: null, Patterns: [Erlang.Pattern.Variable bound], Body: Expr.Sequence { Items.Count: > 0 } block }
                            ]
                    } choice, Expr.Call { Arguments: [Expr.Variable last] } finish
                    ]
                }
                || ReadProtectedKey(value, key, compare) is not { } lookup || !lookup.Absent.Equals(absent.Value)
                || bound.Name != compare.Name || last.Name != compare.Name
                || !TryResolveOrdinaryCallTarget(finish, out var module))
            {
                return false;
            }

            var checks = new List<(EntryCall Plan, Atom Expected)>();
            foreach (var item in block.Items)
            {
                if (item is not Expr.Match { Pattern: Erlang.Pattern.Literal { Value: Atom expected }, Value: Expr.Call call }
                    || ReadEntryCall(call, [], [compare.Name, key.Name]) is not { } plan)
                {
                    return false;
                }

                checks.Add((plan, expected));
            }

            var positions = new Stack<(int Target, BeamSourceLocation At)>();
            int mismatch = Label();
            EmitBranchFrame(2, 0, 1);
            EmitProtectedLookupRegion(
                lookup,
                1,
                2,
                location,
                true,
                missing =>
                {
                    owner.Op(ExactEqualTest, LabelTag, mismatch);
                    owner.Operand(XRegisterTag, 0);
                    owner.Operand(YRegisterTag, 0);
                    int lastKey = checks.FindLastIndex(step => step.Plan.SavedInputs?.Any(move => move.Source == 1) == true);
                    var at = CallLocation(lookup.Read, location);
                    for (int index = 0; index < checks.Count; index++)
                    {
                        var (step, expected) = checks[index];
                        owner.EmitOrderedTailMoves(
                            step.Moves,
                            step.Constants,
                            step.SavedInputs,
                            index == lastKey ? [1] : null
                        );
                        at = EmitBranchCall(step.Call with { Module = step.Module }, at);
                        int failed = Label();
                        positions.Push((failed, at));
                        owner.EmitAtomTest(0, expected.Name, failed);
                    }

                    owner.Op(Jump, LabelTag, missing);
                },
                () =>
                {
                    ReloadOutgoingY(0, 0);
                    EmitPreparedFrameTail(new EntryCall(
                        finish,
                        module,
                        [],
                        []
                    ), location, 3);
                },
                () =>
                {
                    foreach (var (target, at) in positions)
                    {
                        Mark(target);
                        owner.EmitLine(at);
                        owner.Op(BadMatch, XRegisterTag, 0);
                    }

                    Mark(mismatch);
                    EmitCaseEnd(CaseSourceLocation(choice));
                }
            );

            return true;
        }

        private bool TryEmitFallbackLookupTails(Clause row)
        {
            if (row.Patterns is not [AliasPattern alias, Erlang.Pattern.Variable second, Erlang.Pattern.Variable third]
                || !TryReadPatternAlias(alias, out var whole, out var product)
                || product is not Erlang.Pattern.Tuple outer || !ReadOnlyField(outer, out int first, out var outerTag)
                || outer.Items[first] is not Erlang.Pattern.Tuple inner || !ReadOnlyField(inner, out int field, out var innerTag)
                || inner.Items[field] is not Erlang.Pattern.Variable key
                || row.Body is not Expr.Case
                {
                    Value: Expr.Call test,
                    Clauses: [
                    {
                        Guard: null,
                        Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable state] }],
                        Body: Expr.Tuple { Items: [Expr.Literal same, Expr.Variable result] }
                    },
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom other }],
                        Body: Expr.Case
                        {
                            Value: var value,
                            Clauses: [
                            { Guard: null, Patterns: [Erlang.Pattern.Literal absent], Body: Expr.Call fallback },
                            { Guard: null, Patterns: [Erlang.Pattern.Variable bound], Body: Expr.Call found }
                                ]
                        }
                    }
                    ]
                }
                || !DistinctBindings(
                    whole,
                    second,
                    third,
                    key,
                    state
                )
                || !DistinctBindings(
                    whole,
                    second,
                    third,
                    key,
                    bound
                )
                || !tag.Equals(same.Value) || result.Name != state.Name
                || !MatchesVariables(
                    test.Arguments,
                    key,
                    second,
                    third,
                    whole
                )
                || !HasOrdinaryClosedTryTarget(test) || !HasOnlyExpectedPairOrAtom(test, tag, other)
                || ReadProtectedKey(
                    value,
                    key,
                    whole,
                    second,
                    third
                ) is not { } lookup || !lookup.Absent.Equals(absent.Value))
            {
                return false;
            }

            string[] saved = [key.Name, third.Name, second.Name, whole.Name];
            if (ReadEntryCall(fallback, [], saved) is not { } missing
                || ReadEntryCall(found, [bound.Name], saved) is not { } present)
            {
                return false;
            }

            int failure = owner.nextLabel - 2;
            int search = Label();
            owner.EmitRecordTest(
                failure,
                XRegisterTag,
                0,
                outerTag,
                outer.Items.Count
            );
            owner.EmitTuplePart(0, first, 3);
            owner.EmitRecordTest(
                failure,
                XRegisterTag,
                3,
                innerTag,
                inner.Items.Count
            );
            EmitFrameAllocation(4, 5);
            EmitFrameInitialization(4, 5);
            for (int i = 2; i >= 0; i--)
            {
                SaveOutgoingX(i, 3 - i);
            }
            EmitRangeProjection(3, field, 0);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                3
            );
            ReloadOutgoingY(0, 0);
            var at = EmitBranchCall(test, location);
            owner.Op(IsTuple, LabelTag, search);
            owner.EmitTypedRegister(0, AtomTypeBits | TupleTypeBits);
            owner.EmitFrameReturn(5);
            Mark(search);
            EmitProtectedLookupRegion(
                lookup,
                0,
                4,
                at,
                false,
                _ => Tail(present),
                () => Tail(missing)
            );

            return true;

            void Tail(EntryCall tail)
            {
                owner.EmitOrderedTailMoves(tail.Moves, tail.Constants, tail.SavedInputs);
                EmitPreparedFrameTail(tail, CallLocation(lookup.Read, at), 5);
            }
        }
    }
}
