using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool ReadDirectiveDispatch(DirectiveFamily plan, bool emit)
        {
            if (plan.Dispatch.Clauses is not [
                {
                    Guard: null, Patterns: [AliasPattern code, Erlang.Pattern.Variable tag, Erlang.Pattern.Variable data, Erlang.Pattern.Variable input, var ignore],
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match
                        {
                            Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable a, Erlang.Pattern.Variable b] },
                            Value: Expr.Call { Arguments: [Expr.Variable x, Expr.Variable y, var seed] } recurse
                        },
                            Expr.Tuple
                        {
                            Items: [Expr.Tuple { Items: [Expr.Variable name, Expr.Variable result] }, Expr.Variable suffix]
                        }
                        ]
                    }
                },
                { Guard: { } guard, Patterns: [_, _, _, Erlang.Pattern.List { Items: [Erlang.Pattern.Variable nested], Tail: null }, _] },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Integer first }, Erlang.Pattern.Variable left, Erlang.Pattern.Variable bytes,
                        Erlang.Pattern.Variable list, Erlang.Pattern.Variable right],
                    Body: Expr.Tuple
                    {
                        Items: [Expr.Tuple { Items: [Expr.Variable described, Expr.Call run] }, Expr.Variable returned]
                    }
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Integer zero }, Erlang.Pattern.Variable kind, Erlang.Pattern.Variable plain,
                        Erlang.Pattern.Variable skipped, Erlang.Pattern.Variable tail],
                    Body: Expr.Tuple { Items: [Expr.Tuple pair, Expr.Variable end] }
                }
            ] || !TryReadPatternAlias(code, out var form, out var marker)
                || marker is not Erlang.Pattern.Literal { Value: Integer extended } || extended.Value != 2
                || !IsWildcard(ignore) || !DistinctBindings(
                    form,
                    tag,
                    data,
                    input,
                    a,
                    b
                )
                || x.Name != input.Name || y.Name != data.Name || !IsNilExpression(seed)
                || tag.Name != name.Name || result.Name != a.Name || suffix.Name != b.Name
                || !IsDirectStateBif(guard, AutoImportNames.IsList, nested.Name)
                || !DistinctBindings(
                    left,
                    bytes,
                    list,
                    right
                ) || first.Value != 1 || described.Name != left.Name
                || !MatchesVariables(run.Arguments, list, bytes) || returned.Name != right.Name
                || !DistinctBindings(kind, plain, tail) || !IndependentVariables([kind, plain, skipped, tail])
                || zero.Value != 0 || !MatchesVariables(pair.Items, kind, plain) || end.Name != tail.Name)
            {
                return false;
            }
            if (!emit)
            {
                return true;
            }

            int nestedInput = Label();
            int direct = Label();
            int other = Label();
            owner.EmitMembershipSelect(
                0,
                other,
                [(zero, direct), (first, nestedInput)],
                IntegerTypeBits,
                (0, 2)
            );
            Mark(nestedInput);
            EmitFrameAllocation(5, 2);
            SaveOutgoingX(4, 0);
            SaveOutgoingX(1, 1);
            owner.MoveRegister(
                XRegisterTag,
                2,
                XRegisterTag,
                1
            );
            owner.MoveToX0(XRegisterTag, 3);
            EmitBranchCall(run, location);
            EmitOwnedRecordHeap(6, 1);
            EmitPair(
                YRegisterTag,
                1,
                XRegisterTag,
                0
            );
            EmitPair(
                XRegisterTag,
                0,
                YRegisterTag,
                0
            );
            owner.EmitFrameReturn(2);
            Mark(direct);
            EmitOwnedRecordHeap(6, 5);
            EmitPair(
                XRegisterTag,
                1,
                XRegisterTag,
                2
            );
            EmitPair(
                XRegisterTag,
                0,
                XRegisterTag,
                4
            );
            owner.instructions.WriteByte(Return);
            Mark(other);
            EmitFrameAllocation(4, 1);
            SaveOutgoingX(1, 0);
            owner.MoveRegister(
                XRegisterTag,
                2,
                XRegisterTag,
                1
            );
            owner.EmitConstant(Nil.Value, 2);
            owner.MoveToX0(XRegisterTag, 3);
            EmitBranchCall(recurse, location);
            EmitOwnedRecordHeap(6, 1);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitTuplePart(0, 1, 0);
            EmitPair(
                YRegisterTag,
                0,
                XRegisterTag,
                1,
                1
            );
            EmitPair(
                XRegisterTag,
                1,
                XRegisterTag,
                0
            );
            owner.EmitFrameReturn(1);

            return true;

            void EmitPair(
                int tag1,
                int leftSlot,
                int tag2,
                int rightSlot,
                int register = 0
            )
            {
                owner.EmitTupleHeader(XRegisterTag, 2, register);
                owner.Operand(tag1, leftSlot);
                owner.Operand(tag2, rightSlot);
            }
        }

        private bool ReadDirectiveSelection(DirectiveFamily plan, bool emit)
        {
            if (plan.Select.Clauses is not [
                {
                    Guard: null, Patterns: [
                        Erlang.Pattern.Variable key, Erlang.Pattern.List
                    {
                        Items: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable name, Erlang.Pattern.Variable compare] }],
                        Tail: Erlang.Pattern.Variable rest
                    }
                    ], Body: Expr.Tuple selected
                },
                {
                    Guard: { } guard, Patterns: [Erlang.Pattern.Variable outer, Erlang.Pattern.List { Items: [Erlang.Pattern.Variable singleton], Tail: null }]
                },
                {
                    Guard: null, Patterns: [
                        Erlang.Pattern.Variable input, Erlang.Pattern.List { Items: [Erlang.Pattern.Variable ignored], Tail: Erlang.Pattern.Variable remaining }
                    ],
                    Body: Expr.Call { Module: null, DynamicRemote: false } recur
                },
                { Guard: null, Patterns: [var any, var empty], Body: Expr.Literal { Value: Atom missing } }
            ] || !DistinctBindings(key, name, rest) || key.Name != compare.Name || !MatchesVariables(selected.Items, name, rest)
                || !DistinctBindings(outer, singleton) || !IsDirectStateBif(guard, AutoImportNames.IsList, singleton.Name)
                || !IndependentVariables([input, ignored, remaining]) || !DistinctBindings(input, remaining)
                || recur.Function != plan.Select.Name || !MatchesVariables(recur.Arguments, input, remaining)
                || !IsWildcard(any) || !IsEmptyListPattern(empty))
            {
                return false;
            }

            var values = plan.Inputs.OfType<Cons>().Select(cell => cell.Head).OfType<TupleTerm>().Select(t => t.Items[1]).ToArray();
            var integers = values.OfType<Integer>().Select(i => i.Value).ToArray();
            if (integers.Length == 0 || !values.Any(v => v is Cons) || integers.Min() < long.MinValue || integers.Max() > long.MaxValue)
            {
                return false;
            }
            if (!emit)
            {
                return true;
            }

            int step = Label();
            int done = Label();
            owner.EmitNonemptyList(1, done);
            owner.EmitListParts(
                1,
                XRegisterTag,
                2,
                XRegisterTag,
                1
            );
            owner.Op(IsTuple, LabelTag, step);
            owner.EmitTypedRegister(2, AtomTypeBits | TupleTypeBits);
            owner.EmitTuplePart(2, 1, 3);
            owner.Op(ExactEqualTest, LabelTag, step);
            owner.EmitTypedRegister(
                3,
                ConsTypeBits | IntegerTypeBits,
                (long)integers.Min(),
                (long)integers.Max()
            );
            owner.EmitTypedRegister(0, IntegerTypeBits);
            EmitOwnedRecordHeap(3, 3);
            owner.EmitTuplePart(2, 0, 0);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            owner.instructions.WriteByte(Return);
            Mark(step);
            EmitRegisterTailTarget(recur, 2, location);
            Mark(done);
            owner.EmitLiteralReturn(missing);

            return true;
        }

        private static bool IsDirectiveCons(
            Expr expression,
            string function,
            string head,
            string tail,
            string? input,
            out Expr.Call call
        )
        {
            call = null!;
            if (expression is not Expr.List
                {
                    Items: [Expr.Variable value],
                    Tail: Expr.Call
                    {
                        DynamicRemote: false, Module: null, Arguments: [var first, Expr.Variable second]
                    } recur
                } || recur.Function != function || value.Name != head || second.Name != tail
                || (input is null ? !IsNilExpression(first) : first is not Expr.Variable variable || variable.Name != input))
            {
                return false;
            }
            call = recur;

            return true;
        }

        private bool ReadDirectiveStream(DirectiveFamily plan, bool emit)
        {
            if (plan.Stream.Clauses is not [
                { Patterns: [Erlang.Pattern.List { Items: [AliasPattern singleton], Tail: null }, _] },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable, BitPattern { Segments.Count: 0 } or Erlang.Pattern.Literal { Value: BitString { BitLength: 0 } }],
                    Body: var zero
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.List { Tail: Erlang.Pattern.Variable rest }, Erlang.Pattern.Variable bytes],
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match { Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable first, Erlang.Pattern.Variable second] }, Value: Expr.Call plain },
                            var prefix
                        ]
                    }
                },
                {
                    Guard: Expr.GuardAlternatives alternatives, Patterns: [AliasPattern alias, Erlang.Pattern.Variable binary],
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match
                        {
                            Pattern: Erlang.Pattern.Tuple
                            {
                                Items: [Erlang.Pattern.Variable form, Erlang.Pattern.Variable tag, Erlang.Pattern.Variable value, Erlang.Pattern.Variable remainder]
                            }, Value: Expr.Call parse
                        },
                            Expr.Case { Value: Expr.Call choose } decision
                        ]
                    }
                },
                {
                    Guard: null, Patterns: [
                        Erlang.Pattern.List { Items: [Erlang.Pattern.Variable item], Tail: Erlang.Pattern.Variable tail }, Erlang.Pattern.Variable original
                    ],
                    Body: Expr.Case
                    {
                        Value: Expr.Call
                        {
                            Arguments: [Expr.List { Items: [Expr.Variable supplied], Tail: null }, Expr.Variable feed]
                        } read,
                        Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable decoded, Erlang.Pattern.Variable suffix] }],
                            Body: var success
                        },
                        { Guard: null, Body: Expr.Call { DynamicRemote: false, Module: null } skip }
                        ]
                    }
                },
                {
                    Guard: null, Patterns: [var empty, Erlang.Pattern.Variable remaining],
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match
                        {
                            Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable a, Erlang.Pattern.Variable b] },
                            Value: Expr.Call { DynamicRemote: false, Module: null } primitive
                        }, var end
                        ]
                    }
                }
            ] || !TryReadPatternAlias(singleton, out _, out var inner) || inner is not Erlang.Pattern.List
                || !IsNilExpression(zero) || !DistinctBindings(
                    rest,
                    bytes,
                    first,
                    second
                ) || !MatchesVariables(plain.Arguments, bytes)
                || !IsDirectiveCons(
                    prefix,
                    plan.Stream.Name,
                    first.Name,
                    second.Name,
                    rest.Name,
                    out var next
                )
                || !TryReadPatternAlias(alias, out var list, out var shape)
                || shape is not Erlang.Pattern.List
                {
                    Items: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable key, var any] }], Tail: { } ignored
                } || !IsWildcard(any) || !IsWildcard(ignored)
                || !DistinctBindings(
                    list,
                    binary,
                    key,
                    form,
                    tag,
                    value,
                    remainder
                )
                || !MatchesVariables(parse.Arguments, binary) || !MatchesVariables(choose.Arguments, tag, list)
                || alternatives.Items.Any(guard => guard is not Expr.Binary { Left: Expr.Variable selector } || selector.Name != key.Name)
                || !DistinctBindings(
                    item,
                    tail,
                    original,
                    decoded,
                    suffix
                )
                || item.Name != supplied.Name || feed.Name != original.Name
                || !IsDirectiveCons(
                    success,
                    plan.Stream.Name,
                    decoded.Name,
                    suffix.Name,
                    tail.Name,
                    out var recur
                )
                || !MatchesVariables(skip.Arguments, tail, original) || skip.Function != plan.Stream.Name
                || !IsEmptyListPattern(empty) || !DistinctBindings(remaining, a, b) || !MatchesVariables(primitive.Arguments, remaining)
                || primitive.Function != plan.Plain.Name || !IsDirectiveCons(
                    end,
                    plan.Stream.Name,
                    a.Name,
                    b.Name,
                    null,
                    out var again
                )
                || plan.Select.Clauses[^1].Body is not Expr.Literal { Value: Atom missing })
            {
                return false;
            }

            Expr.Call? project = null;
            Expr.Call? fallback = null;
            var reachable = plan.Inputs.OfType<Cons>().Select(t => t.Head).OfType<TupleTerm>().Select(t => t.Items[0]).ToHashSet();
            foreach (var row in decision.Clauses)
            {
                if (row.Guard is not null)
                {
                    return false;
                }
                if (row.Patterns is [Erlang.Pattern.Literal { Value: Atom atom }] && atom.Equals(missing)
                    && row.Body is Expr.Sequence
                    {
                        Items: [
                            Expr.Match
                        {
                            Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable name, var unused] },
                            Value: Expr.Call { DynamicRemote: false, Module: null } call
                        },
                            Expr.Variable output
                        ]
                    } && fallback is null && IsWildcard(unused) && name.Name == output.Name
                    && DistinctBindings(
                        name,
                        list,
                        binary,
                        key,
                        form,
                        tag,
                        value,
                        remainder
                    )
                    && call.Function == plan.Plain.Name && MatchesVariables(call.Arguments, binary))
                {
                    fallback = call;
                    continue;
                }
                if (row.Patterns is not [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom alternative }, var other] }])
                {
                    return false;
                }
                if (!reachable.Contains(alternative))
                {
                    continue;
                }
                if (!alternative.Equals(plan.Selected) || project is not null || !IsWildcard(other)
                    || row.Body is not Expr.List
                    {
                        Tail: null, Items: [Expr.Tuple { Items: [Expr.Variable id, Expr.Call convert] }]
                    } || id.Name != tag.Name || !MatchesVariables(convert.Arguments, value) || !HasOrdinaryClosedTryTarget(convert))
                {
                    return false;
                }
                project = convert;
            }
            if (project is null || fallback is null)
            {
                return false;
            }
            if (!emit)
            {
                return true;
            }

            int nonempty = Label();
            int absent = Label();
            int general = Label();
            int bypass = Label();
            int direct = Label();
            int final = Label();
            int rejected = Label();
            owner.Op(ExactEqualTest, LabelTag, nonempty);
            owner.EmitTypedRegister(1, MatchableTypeBits, unit: BitSyntaxDefaults.BinaryUnit);
            owner.LiteralOperand(new BitString([]));
            owner.EmitLiteralReturn(Nil.Value);
            Mark(nonempty);
            owner.EmitNonemptyList(0, final);
            owner.EmitListParts(
                0,
                XRegisterTag,
                2,
                XRegisterTag,
                3
            );
            TupleTest(2, direct);
            owner.EmitTuplePart(2, 0, 4);
            owner.EmitAtomTest(
                4,
                plan.Selected.Name,
                general,
                AtomTypeBits
            );
            EmitBranchFrame(2, 2);
            owner.MoveToX0(XRegisterTag, 1);
            var at = EmitBranchCall(parse, location);
            EmitRangeProjection(0, 1, 1);
            EmitRangeProjection(0, 2, 0);
            ReloadOutgoingY(3, 1);
            owner.EmitSlotKills([3]);
            ReloadOutgoingY(1, 0);
            at = EmitBranchCall(choose, at);
            TupleTest(0, absent);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitAtomTest(1, plan.Selected.Name, rejected);
            ReloadOutgoingY(0, 0);
            owner.MoveRegister(
                YRegisterTag,
                1,
                YRegisterTag,
                3
            );
            EmitRangeTrim(3, 1);
            EmitBranchCall(project, at);
            EmitOwnedRecordHeap(3 + ConsHeapWords, 1);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.Operand(YRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 0);
            owner.EmitFrameReturn(1);
            Mark(absent);
            ReloadOutgoingY(2, 0);
            EmitRangeTrim(4, 0);
            EmitBranchCall(fallback, at);
            owner.EmitTuplePart(0, 0, 0);
            owner.EmitFrameReturn(0);

            Mark(general);
            EmitFrameAllocation(4, 2, ConsHeapWords);
            SaveOutgoingX(3, 0);
            SaveOutgoingX(1, 1);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 2), null, 0);
            at = EmitBranchCall(read, location);
            TupleTest(0, bypass);
            EmitRangeProjection(0, 0, 1);
            owner.EmitTuplePart(0, 1, 1);
            ReloadOutgoingY(0, 0);
            EmitRangeTrim(1, 1);
            ConsResult(recur, at);
            Mark(bypass);
            ReloadOutgoingY(1, 1);
            ReloadOutgoingY(0, 0);
            EmitPreparedFrameTail(new EntryCall(
                skip,
                null,
                [],
                []
            ), at, 2);
            Mark(direct);
            PlainResult(plain, next, true);
            Mark(final);
            PlainResult(primitive, again, false);
            Mark(rejected);
            EmitCaseEnd(CaseSourceLocation(decision));

            return true;

            void TupleTest(int register, int miss)
            {
                owner.Op(IsTuple, LabelTag, miss);
                owner.EmitTypedRegister(register, AtomTypeBits | TupleTypeBits);
            }

            void PlainResult(Expr.Call producer, Expr.Call receiver, bool saveTail)
            {
                EmitFrameAllocation(saveTail ? 4 : 2, saveTail ? 2 : 1);
                EmitFrameInitialization(0, 1);
                if (saveTail)
                {
                    SaveOutgoingX(3, 1);
                }
                owner.MoveToX0(XRegisterTag, 1);
                var previous = EmitBranchCall(producer, location);
                EmitRangeProjection(0, 0, 0);
                owner.EmitTuplePart(0, 1, 1);
                if (saveTail)
                {
                    ReloadOutgoingY(1, 0);
                    owner.MoveRegister(
                        YRegisterTag,
                        0,
                        YRegisterTag,
                        1
                    );
                    EmitRangeTrim(1, 1);
                }
                else
                {
                    owner.EmitConstant(Nil.Value, 0);
                }
                ConsResult(receiver, previous);
            }

            void ConsResult(Expr.Call loop, BeamSourceLocation previous)
            {
                EmitBranchCall(loop, previous);
                EmitOwnedRecordHeap(ConsHeapWords, 1);
                EmitBranchCons(() => owner.Operand(YRegisterTag, 0), 0, 0);
                owner.EmitFrameReturn(1);
            }
        }
    }
}
