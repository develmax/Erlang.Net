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
            if (plan.Dispatch.Clauses[1] is not
                {
                    Patterns: [Erlang.Pattern.Literal { Value: Integer nestedForm }, Erlang.Pattern.Variable nestedTag,
                    Erlang.Pattern.Variable nestedBytes, _, Erlang.Pattern.Variable nestedTail],
                    Body: Expr.Tuple
                    {
                        Items: [Expr.Tuple { Items: [Expr.Variable nestedId, Expr.Call nestedRun] }, Expr.Variable nestedEnd]
                    }
                } || !nestedForm.Equals(first) || !DistinctBindings(
                    nestedTag,
                    nestedBytes,
                    nested,
                    nestedTail
                )
                || nestedId.Name != nestedTag.Name || nestedEnd.Name != nestedTail.Name
                || !HasOrdinaryClosedTryTarget(nestedRun) || !MatchesVariables(nestedRun.Arguments, nested, nestedBytes))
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
            if (plan.Open)
            {
                int ordinary = Label();
                owner.EmitNonemptyList(3, ordinary);
                owner.EmitListParts(
                    3,
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    5
                );
                owner.EmitNilTest(XRegisterTag, 5, ordinary);
                owner.Op(IsList, LabelTag, ordinary);
                owner.Operand(XRegisterTag, 0);
                EmitNested(nestedRun, true);
                Mark(ordinary);
            }
            EmitNested(run, false);

            void EmitNested(Expr.Call invoke, bool unwrapped)
            {
                EmitFrameAllocation(5, 2);
                SaveOutgoingX(4, 0);
                SaveOutgoingX(1, 1);
                owner.MoveRegister(
                    XRegisterTag,
                    2,
                    XRegisterTag,
                    1
                );
                if (!unwrapped)
                {
                    owner.MoveToX0(XRegisterTag, 3);
                }
                EmitBranchCall(invoke, location);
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
            }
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

            if (plan.Select.Clauses[1].Body is not Expr.Call { Module: null, DynamicRemote: false } unwrap
                || unwrap.Function != plan.Select.Name || !MatchesVariables(unwrap.Arguments, outer, singleton))
            {
                return false;
            }
            if (plan.Open)
            {
                if (!emit)
                {
                    return true;
                }

                int failure = owner.nextLabel - 2;
                int consider = Label();
                int advance = Label();
                int emptyList = Label();
                owner.EmitNonemptyList(1, emptyList);
                owner.EmitListParts(
                    1,
                    XRegisterTag,
                    2,
                    XRegisterTag,
                    1
                );
                owner.EmitTupleCheck(2, 2, consider);
                owner.EmitTuplePart(2, 1, 3);
                owner.Op(ExactEqualTest, LabelTag, consider);
                owner.Operand(XRegisterTag, 3);
                owner.EmitTypedRegister(0, IntegerTypeBits);
                EmitOwnedRecordHeap(3, 3);
                owner.EmitTuplePart(2, 0, 0);
                owner.EmitTagMatchTuple(0, (XRegisterTag, 0), (XRegisterTag, 1));
                owner.instructions.WriteByte(Return);
                Mark(consider);
                owner.EmitNilTest(XRegisterTag, 1, advance);
                owner.Op(IsList, LabelTag, advance);
                owner.Operand(XRegisterTag, 2);
                owner.MoveRegister(
                    XRegisterTag,
                    2,
                    XRegisterTag,
                    1
                );
                EmitRegisterTailTarget(unwrap, 2, location);
                Mark(advance);
                EmitRegisterTailTarget(recur, 2, location);
                Mark(emptyList);
                owner.EmitNilTest(XRegisterTag, 1, failure);
                owner.EmitLiteralReturn(missing);

                return true;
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

            if (plan.Open)
            {
                return ReadOpenBranches();
            }

            bool ReadOpenBranches()
            {
                if (plan.Stream.Clauses[0] is not
                    {
                        Guard: { } singletonGuard,
                        Patterns: [_, Erlang.Pattern.Variable buffer],
                        Body: Expr.Call unwrap
                    }
                    || !TryReadPatternAlias(singleton, out var wrapped, out _)
                    || inner is not Erlang.Pattern.List { Items: [Erlang.Pattern.Variable head], Tail: null }
                    || !DistinctBindings(wrapped, head, buffer)
                    || !IsDirectStateBif(singletonGuard, AutoImportNames.IsList, head.Name)
                    || !HasOrdinaryClosedTryTarget(unwrap) || unwrap.Function != plan.Stream.Name
                    || !MatchesVariables(unwrap.Arguments, wrapped, buffer)
                    || decision.Clauses is not [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom raw }, var discard] }],
                        Body: Expr.Sequence
                        {
                            Items: [
                                    Expr.Match
                            {
                                Pattern: Erlang.Pattern.Variable length,
                                Value: Expr.Binary
                                {
                                    Operator: ErlangOperators.Minus,
                                    Left: Expr.Call full, Right: Expr.Call restSize
                                } difference
                            },
                                    Expr.Match
                            {
                                Pattern: BitPattern
                                {
                                    Segments: [
                                    {
                                        Value: Erlang.Pattern.Variable bytesOut,
                                        Specification: { Type: BitSegmentTypes.Binary, Unit: BitSyntaxDefaults.BinaryUnit, Size: Expr.Variable width }
                                    }, var suffixField
                                            ]
                                },
                                Value: Expr.Variable source
                            } cut, Expr.Variable output
                                ]
                        }
                    },
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom recursive }, Erlang.Pattern.Variable nested] }],
                        Body: Expr.Sequence
                        {
                            Items: [
                                    Expr.Match
                            {
                                Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable child, Erlang.Pattern.Variable sameTail] },
                                Value: Expr.Call descend
                            } verify,
                                    Expr.Tuple pair
                                ]
                        }
                    },
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom parts }, var unusedPart] }],
                        Body: Expr.List { Items: [Expr.Tuple { Items: [Expr.Variable partId, Expr.Call part] }], Tail: null }
                    },
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom absentKey }],
                        Body: Expr.Sequence
                        {
                            Items: [
                                    Expr.Match
                            {
                                Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable element, var unusedTail] },
                                Value: Expr.Call defaultRead
                            },
                                    Expr.Variable selected
                                ]
                        }
                    }
                    ] || !IsWildcard(discard) || !IsWildcard(unusedPart) || !IsWildcard(unusedTail)
                    || !DistinctBindings(
                        list,
                        binary,
                        key,
                        form,
                        tag,
                        value,
                        remainder,
                        length,
                        bytesOut
                    )
                    || !DistinctBindings(
                        list,
                        binary,
                        key,
                        form,
                        tag,
                        value,
                        remainder,
                        nested,
                        child
                    )
                    || !DistinctBindings(
                        list,
                        binary,
                        key,
                        form,
                        tag,
                        value,
                        remainder,
                        element
                    )
                    || !ReadsBytes(full, binary) || !ReadsBytes(restSize, remainder)
                    || width.Name != length.Name || source.Name != binary.Name || output.Name != bytesOut.Name
                    || !IsBinaryTail(suffixField, remainder.Name) || sameTail.Name != remainder.Name
                    || !MatchesVariables(pair.Items, tag, child) || !MatchesVariables(descend.Arguments, nested, value)
                    || !HasOrdinaryClosedTryTarget(descend) || descend.Function != plan.Primitive.Name
                    || partId.Name != tag.Name || !MatchesVariables(part.Arguments, value) || !HasOrdinaryClosedTryTarget(part)
                    || !missing.Equals(absentKey) || element.Name != selected.Name
                    || !HasOrdinaryClosedTryTarget(defaultRead) || defaultRead.Function != plan.Plain.Name
                    || !MatchesVariables(defaultRead.Arguments, binary)
                    || !HasOnlyLocalCalls(
                        plan.Stream,
                        2,
                        (caller, target) =>
                        ReferenceEquals(target, unwrap) || ReferenceEquals(target, next) || ReferenceEquals(target, again)
                        || ReferenceEquals(target, recur) || ReferenceEquals(target, skip)
                        || caller.Name == plan.Dispatch.Name && caller.Arity == plan.Dispatch.Arity
                            && (ReferenceEquals(target, plan.StreamInput) || caller.Clauses[1].Body is Expr.Tuple
                            { Items: [Expr.Tuple { Items: [_, Expr.Call call] }, _] } && ReferenceEquals(call, target))
                    ))
                {
                    return false;
                }

                var guards = new HashSet<Atom>();
                foreach (var test in alternatives.Items)
                {
                    if (test is not Expr.Binary { Operator: ErlangOperators.ExactEqual, Right: Expr.Literal { Value: Atom option } }
                        || !guards.Add(option))
                    {
                        return false;
                    }
                }
                if (guards.Count < 2 || new[] { raw, recursive, parts }.Distinct().Count() != 3)
                {
                    return false;
                }
                if (!emit)
                {
                    return true;
                }

                int failure = owner.nextLabel - 2;
                int inspect = Label();
                int populated = Label();
                int readHeader = Label();
                int noSelection = Label();
                int simple = Label();
                int ordinary = Label();
                int skipped = Label();
                int exhausted = Label();
                int invalidCut = Label();
                int invalidPair = Label();
                int invalidChoice = Label();
                owner.EmitNonemptyList(0, inspect);
                owner.EmitListParts(
                    0,
                    XRegisterTag,
                    2,
                    XRegisterTag,
                    3
                );
                owner.EmitNonemptyList(2, inspect);
                owner.EmitListParts(
                    2,
                    XRegisterTag,
                    4,
                    XRegisterTag,
                    5
                );
                owner.EmitNilTest(XRegisterTag, 5, inspect);
                owner.EmitNilTest(XRegisterTag, 3, inspect);
                owner.Op(IsList, LabelTag, inspect);
                owner.Operand(XRegisterTag, 4);
                owner.MoveToX0(XRegisterTag, 2);
                EmitPreparedTail(unwrap, location);

                Mark(inspect);
                owner.Op(ExactEqualTest, LabelTag, populated);
                Payload(XRegisterTag, 1);
                owner.LiteralOperand(new BitString([]));
                owner.EmitLiteralReturn(Nil.Value);
                Mark(populated);
                owner.EmitNonemptyList(0, exhausted);
                owner.EmitListParts(
                    0,
                    XRegisterTag,
                    2,
                    XRegisterTag,
                    3
                );
                owner.Op(IsTuple, LabelTag, simple);
                owner.Operand(XRegisterTag, 2);
                owner.Op(TestArity, LabelTag, ordinary);
                owner.Operand(XRegisterTag, 2);
                owner.Operand(BeamWire.UnsignedTag, 2);
                owner.EmitTuplePart(2, 0, 4);
                owner.EmitMembershipSelect(4, ordinary, guards.OrderBy(t => t, MapKeyOrder).Select(t => ((Term)t, readHeader)));
                Mark(readHeader);
                EmitBranchFrame(2, 1);
                owner.MoveToX0(XRegisterTag, 1);
                var previous = EmitBranchCall(parse, location);
                EmitRangeProjection(0, 1, 0);
                ReloadOutgoingY(0, 2);
                ReloadOutgoingY(2, 1);
                SaveOutgoingX(0, 2);
                owner.MoveToX0(XRegisterTag, 2);
                previous = EmitBranchCall(choose, previous);
                TupleTest(0, noSelection);
                owner.EmitTuplePart(
                    2,
                    2,
                    1,
                    YRegisterTag
                );
                owner.Op(GetTupleElement, YRegisterTag, 2);
                owner.Operand(BeamWire.UnsignedTag, 3);
                owner.Operand(YRegisterTag, 2);
                owner.EmitTuplePart(0, 0, 2);
                var branches = new[] { raw, recursive, parts }.OrderByDescending(t => t, MapKeyOrder)
                    .Select(t => (Key: (Term)t, Target: Label())).ToArray();
                owner.EmitMembershipSelect(2, invalidChoice, branches.Reverse());
                foreach (var (selector, target) in branches)
                {
                    Mark(target);
                    if (selector.Equals(raw))
                    {
                        var origin = previous;
                        Measure(
                            full,
                            1,
                            0,
                            ref origin
                        );
                        Measure(
                            restSize,
                            2,
                            1,
                            ref origin
                        );
                        owner.EmitArithmeticLine(difference.SourceLine, ref origin);
                        owner.BeginBerArithmetic(difference.Operator, 2);
                        owner.EmitTypedRegister(
                            0,
                            IntegerTypeBits,
                            0,
                            MaximumBitSize
                        );
                        owner.EmitTypedRegister(
                            1,
                            IntegerTypeBits,
                            0,
                            MaximumBitSize
                        );
                        owner.Operand(XRegisterTag, 0);
                        owner.Op(StartBinaryMatchKnown, AtomTag, owner.Intern("no_fail"));
                        owner.Operand(BeamWire.UnsignedTag, 1);
                        owner.Operand(YRegisterTag, 1);
                        owner.Operand(XRegisterTag, 1);
                        owner.Op(GetBinarySegment, LabelTag, invalidCut);
                        owner.EmitMatchContext(1);
                        owner.Operand(BeamWire.UnsignedTag, 2);
                        owner.EmitTypedRegister(
                            0,
                            IntegerTypeBits,
                            -MaximumBitSize,
                            MaximumBitSize
                        );
                        owner.Operand(BeamWire.UnsignedTag, BitSyntaxDefaults.BinaryUnit);
                        owner.Operand(BeamWire.UnsignedTag, 0);
                        owner.Operand(XRegisterTag, 0);
                        owner.Op(GetBinaryTail, XRegisterTag, 1);
                        owner.Operand(XRegisterTag, 1);
                        owner.Operand(BeamWire.UnsignedTag, 2);
                        owner.Op(ExactEqualTest, LabelTag, invalidCut);
                        // bs_get_tail materializes a binary after a byte-stride extraction and a /binary tail.
                        // The other operand is the fourth output proven by ReadDirectiveHeader.
                        owner.EmitTypedRegister(1, MatchableTypeBits, unit: BitSyntaxDefaults.BinaryUnit);
                        owner.EmitTypedRegister(
                            2,
                            MatchableTypeBits,
                            registerTag: YRegisterTag,
                            unit: BitSyntaxDefaults.BinaryUnit
                        );
                        owner.EmitFrameReturn(3);
                    }
                    else if (selector.Equals(parts))
                    {
                        owner.MoveRegister(
                            YRegisterTag,
                            0,
                            YRegisterTag,
                            2
                        );
                        EmitRangeTrim(2, 1);
                        owner.MoveToX0(XRegisterTag, 1);
                        EmitBranchCall(part, previous);
                        EmitOwnedRecordHeap(3 + ConsHeapWords, 1);
                        owner.EmitTagMatchTuple(0, (YRegisterTag, 0), (XRegisterTag, 0));
                        EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 0);
                        owner.EmitFrameReturn(1);
                    }
                    else
                    {
                        owner.EmitTuplePart(0, 1, 0);
                        owner.MoveRegister(
                            YRegisterTag,
                            0,
                            YRegisterTag,
                            1
                        );
                        EmitRangeTrim(1, 2);
                        EmitBranchCall(descend, previous);
                        TupleTest(0, invalidPair);
                        owner.EmitTuplePart(0, 1, 1);
                        owner.Op(ExactEqualTest, LabelTag, invalidPair);
                        Payload(XRegisterTag, 1);
                        owner.EmitTypedRegister(
                            1,
                            MatchableTypeBits,
                            registerTag: YRegisterTag,
                            unit: BitSyntaxDefaults.BinaryUnit
                        );
                        EmitOwnedRecordHeap(3, 1);
                        owner.EmitTuplePart(0, 0, 0);
                        owner.EmitTagMatchTuple(0, (YRegisterTag, 0), (XRegisterTag, 0));
                        owner.EmitFrameReturn(2);
                    }
                }
                Mark(noSelection);
                ReloadOutgoingY(1, 0);
                EmitRangeTrim(3, 0);
                EmitBranchCall(defaultRead, previous);
                owner.EmitTuplePart(0, 0, 0);
                owner.EmitFrameReturn(0);

                Mark(simple);
                owner.EmitAtomTest(2, plan.Scalar.Name, ordinary);
                PlainResult(plain, next, true);
                Mark(ordinary);
                EmitFrameAllocation(4, 2, ConsHeapWords);
                SaveOutgoingX(3, 0);
                SaveOutgoingX(1, 1);
                EmitBranchCons(() => owner.Operand(XRegisterTag, 2), null, 0);
                previous = EmitBranchCall(read, location);
                TupleTest(0, skipped);
                EmitRangeProjection(0, 0, 1);
                owner.EmitTuplePart(0, 1, 1);
                ReloadOutgoingY(0, 0);
                EmitRangeTrim(1, 1);
                ConsResult(recur, previous);
                Mark(skipped);
                ReloadOutgoingY(1, 1);
                ReloadOutgoingY(0, 0);
                EmitProtectedProjectionTail(skip, 2, previous);
                Mark(exhausted);
                owner.EmitNilTest(XRegisterTag, 0, failure);
                PlainResult(primitive, again, false);
                EmitColumnMatchFailure(
                    invalidCut,
                    cut,
                    YRegisterTag,
                    1
                );
                EmitColumnMatchFailure(
                    invalidPair,
                    verify,
                    XRegisterTag,
                    0
                );
                EmitBinaryCaseFailure(decision, invalidChoice, 0);

                return true;

                bool ReadsBytes(Expr.Call measure, Erlang.Pattern.Variable input) =>
                    measure.Function == AutoImportNames.ByteSize && MatchesVariables(measure.Arguments, input)
                    && !measure.DynamicRemote && owner.ResolvesErlangBif(measure);

                void Payload(int type, int index) =>
                    owner.EmitTypedRegister(
                        index,
                        TupleTypeBits | MatchableTypeBits,
                        registerTag: type,
                        unit: BitSyntaxDefaults.BinaryUnit
                    );

                void Measure(
                    Expr.Call measure,
                    int slot,
                    int dest,
                    ref BeamSourceLocation current
                )
                {
                    owner.EmitCallLine(measure, current);
                    current = CallLocation(measure, current);
                    EmitSizeInstruction(measure.Function, failure: 0, live: dest);
                    if (slot == 1)
                    {
                        Payload(YRegisterTag, slot);
                    }
                    else
                    {
                        owner.EmitTypedRegister(
                            slot,
                            MatchableTypeBits,
                            registerTag: YRegisterTag,
                            unit: BitSyntaxDefaults.BinaryUnit
                        );
                    }
                    owner.Operand(XRegisterTag, dest);
                }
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
