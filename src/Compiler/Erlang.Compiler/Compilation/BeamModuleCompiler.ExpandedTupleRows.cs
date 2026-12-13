using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitAdjacentPairs(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.List
                    {
                        Items: [
                        AliasPattern alias, Pattern.Tuple { Items: [Pattern.Literal { Value: Atom second }, Pattern.Variable b] }
                    ], Tail: Pattern.Variable tail
                    }, Pattern.Variable pairs, Pattern.Variable acc],
                    Body: Expr.Call
                    {
                        Module: null, DynamicRemote: false, Arguments: [
                        Expr.List { Items: [Expr.Variable first], Tail: Expr.Variable rest },
                        Expr.List { Items: [Expr.Tuple { Items: [Expr.Variable left, Expr.Variable right] }], Tail: Expr.Variable prior },
                        Expr.Variable same
                    ]
                    } reduce
                },
                {
                    Guard: null, Patterns: [
                        Pattern.List { Items: [Pattern.Variable head], Tail: Pattern.Variable next }, Pattern.Variable keys, Pattern.Variable saved
                    ], Body: Expr.Call
                    {
                        Module: null, DynamicRemote: false, Arguments: [
                        Expr.Variable remaining, Expr.Variable unchanged,
                        Expr.List { Items: [Expr.Variable current], Tail: Expr.Variable previous }
                    ]
                    } advance
                },
                {
                    Guard: null, Patterns: [var nil, Pattern.Variable table, Pattern.Variable rows],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match { Pattern: Pattern.Variable bound, Value: Expr.Call { Arguments: [Expr.Variable entriesArg] } convert },
                        Expr.Call { Arguments: [Expr.Variable values, var seed, Expr.Variable data, Expr.Fun callback] } finish
                    ]
                    }
                }
            ] || !TryReadPatternAlias(alias, out var original, out var shape)
                || shape is not Pattern.Tuple { Items: [Pattern.Literal { Value: Atom tag }, Pattern.Variable a] }
                || !DistinctBindings(
                    original,
                    a,
                    b,
                    tail,
                    pairs,
                    acc
                ) || !DistinctBindings(
                    head,
                    next,
                    keys,
                    saved
                )
                || !DistinctBindings(table, rows, bound) || !IsEmptyListPattern(nil) || !IsNilExpression(seed)
                || original.Name != first.Name || tail.Name != rest.Name || left.Name != b.Name || right.Name != a.Name
                || prior.Name != pairs.Name || same.Name != acc.Name || reduce.Function != function.Name || advance.Function != function.Name
                || next.Name != remaining.Name || unchanged.Name != keys.Name || current.Name != head.Name || previous.Name != saved.Name
                || entriesArg.Name != table.Name || values.Name != rows.Name || bound.Name != data.Name
                || !TryResolveOrdinaryCallTarget(convert, out var source) || !TryResolveOrdinaryCallTarget(finish, out var target)
                || ReadUsedEntryParameters(new Clause([table, rows, bound], null, callback)) is not { Count: 0 })
            {
                return false;
            }

            int info = owner.nextLabel - 2;
            int keep = Label();
            int end = Label();
            owner.EmitNonemptyList(0, end);
            owner.EmitListParts(
                0,
                XRegisterTag,
                3,
                XRegisterTag,
                0
            );
            owner.EmitRecordTest(
                keep,
                XRegisterTag,
                3,
                tag,
                2
            );
            owner.EmitNonemptyList(0, keep);
            owner.EmitListParts(
                0,
                XRegisterTag,
                4,
                XRegisterTag,
                5
            );
            owner.EmitRecordTest(
                keep,
                XRegisterTag,
                4,
                second,
                2
            );
            EmitOwnedRecordHeap(3 + 2 * ConsHeapWords, 6);
            owner.EmitTuplePart(4, 1, 0);
            owner.EmitTuplePart(3, 1, 4);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 3), 5, 3);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(XRegisterTag, 4);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), 1, 1);
            owner.MoveToX0(XRegisterTag, 3);
            EmitRegisterTailTarget(reduce, 3);
            Mark(keep);
            EmitOwnedRecordHeap(ConsHeapWords, 4);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 3), 2, 2);
            EmitRegisterTailTarget(advance, 3);
            Mark(end);
            owner.EmitNilTest(XRegisterTag, 0, info);
            EmitFrameAllocation(3, 1);
            owner.MoveRegister(
                XRegisterTag,
                2,
                YRegisterTag,
                0
            );
            owner.MoveToX0(XRegisterTag, 1);
            EmitEntryCall(new EntryCall(
                convert,
                source,
                [],
                []
            ));
            owner.instructions.WriteByte(TestHeap);
            owner.EmitClosureHeap(0, 1, 1);
            EmitGeneralClosure(callback, heapChecked: true, destination: 3);
            owner.EmitConstant(Nil.Value, 1);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                2
            );
            owner.MoveToX0(YRegisterTag, 0);
            EmitPreparedFrameTail(new EntryCall(
                finish,
                target,
                [],
                []
            ), CallLocation(convert, location), 1);

            return true;
        }

        private bool TryEmitExpandingPrefixes(FunctionDefinition function, List<RewriteRow> rows, Action fallback)
        {
            if (rows.Any(row => row.Clause.Guard is not null) || !rows.Any(row => row.Clause.Body is Expr.List { Items.Count: > 1 }))
            {
                return false;
            }

            int skip = -1;
            bool needsSkip = false;

            return EmitRewriteWidths(
                rows,
                1,
                ReadWidth,
                fallback
            );

            Action? ReadWidth(RewriteLabels labels, RewriteRow[] group)
            {
                int width = group[0].Tuple.Items.Count;
                if (group is [var one] && one.Clause is
                    {
                        Patterns: [Pattern.List { Items: [Pattern.Tuple { }], Tail: Pattern.Variable input }], Body: Expr.Call next
                    } && one.Tuple.Items.Skip(1).All(IsWildcard) && Self(next, input))
                {
                    if (skip != -1 || group[0].Tuple.Items.Count != rows.Min(row => row.Tuple.Items.Count))
                    {
                        return null;
                    }
                    skip = labels.Reserve();

                    return () =>
                    {
                        owner.EmitTuplePart(1, 0, 2);
                        owner.EmitAtomTest(2, one.Tag.Name, labels.Failure);
                        Mark(skip);
                        EmitRegisterTailTarget(next, 1);
                    };
                }

                var dispatch = ReadRewriteKeys(
                    labels,
                    2,
                    group.GroupBy(row => row.Tag),
                    alternatives => alternatives is [var single] ? Expand(single, labels) : ReadRepeated(alternatives, labels)
                );
                if (dispatch is null || width == rows.Min(row => row.Tuple.Items.Count) && needsSkip)
                {
                    return null;
                }

                return () =>
                {
                    for (int i = 0; i < width; i++)
                    {
                        owner.EmitTuplePart(1, i, i + 2);
                    }
                    dispatch();
                };
            }

            bool Self(Expr.Call call, Pattern.Variable rest) =>
                call is { Module: null, DynamicRemote: false, Arguments: [Expr.Variable variable] }
                && call.Function == function.Name && !IsWildcard(rest) && rest.Name == variable.Name;

            Action? ReadRepeated(RewriteRow[] group, RewriteLabels labels)
            {
                if (group is not [var first, var second] || first.Clause is not
                    {
                        Patterns: [Pattern.List
                        {
                            Items: [AliasPattern alias, Pattern.Tuple
                            {
                                Items: [
                        Pattern.Literal { Value: Atom op }, Pattern.Variable x, Pattern.Variable y
                    ]
                            }], Tail: Pattern.Variable tail
                        }],
                        Body: Expr.Call
                        {
                            Module: null, DynamicRemote: false, Arguments: [
                        Expr.List { Items: [Expr.Variable head], Tail: Expr.Variable rest }
                    ]
                        } again
                    } || !TryReadPatternAlias(alias, out var whole, out _)
                    || first.Tuple.Items is not [_, Pattern.Literal filter, var any, Pattern.List
                    {
                        Items: [Pattern.Variable left, Pattern.Variable right], Tail: null
                    }] || !IsWildcard(any) || !DistinctBindings(
                        whole,
                        tail,
                        left,
                        right
                    )
                    || x.Name != right.Name || y.Name != left.Name || head.Name != whole.Name || rest.Name != tail.Name
                    || again.Function != function.Name || second.Clause is not
                    {
                        Patterns: [Pattern.List { Items: [Pattern.Tuple { }], Tail: Pattern.Variable following }], Body: Expr.Call advance
                    } || second.Tuple.Items is not [_, Pattern.Literal key, var ignored, Pattern.List
                    {
                        Items: [Pattern.Variable a, Pattern.Variable b], Tail: null
                    }] || !key.Value.Equals(filter.Value) || !IsWildcard(ignored) || a.Name != b.Name
                    || !DistinctBindings(a, following) || !Self(advance, following))
                {
                    return null;
                }

                int compare = labels.Reserve();
                needsSkip = true;

                return () =>
                {
                    CheckRewriteLiteral(3, filter.Value, labels.Failure);
                    owner.EmitNonemptyList(5, labels.Failure);
                    owner.EmitListParts(
                        5,
                        XRegisterTag,
                        2,
                        XRegisterTag,
                        3
                    );
                    owner.EmitNonemptyList(3, labels.Failure);
                    owner.EmitListParts(
                        3,
                        XRegisterTag,
                        4,
                        XRegisterTag,
                        3
                    );
                    owner.EmitNilTest(XRegisterTag, 3, labels.Failure);
                    owner.EmitNonemptyList(0, compare);
                    owner.EmitListParts(
                        0,
                        XRegisterTag,
                        3,
                        XRegisterTag,
                        5
                    );
                    owner.EmitRecordTest(
                        compare,
                        XRegisterTag,
                        3,
                        op,
                        3
                    );
                    owner.EmitTuplePart(3, 1, 6);
                    owner.EmitRegisterEquality(6, 4, compare);
                    owner.EmitTuplePart(3, 2, 3);
                    owner.EmitRegisterEquality(3, 2, compare);
                    EmitOwnedRecordHeap(ConsHeapWords, 6);
                    EmitBranchCons(() => owner.Operand(XRegisterTag, 1), 5, 0);
                    EmitRegisterTailTarget(again, 1);
                    Mark(compare);
                    owner.EmitRegisterEquality(4, 2, labels.Failure);
                    JumpTo(skip);
                };
            }


            Action? Expand(RewriteRow row, RewriteLabels labels)
            {
                if (row.Clause.Patterns is not [Pattern.List { Items: [Pattern.Tuple { }], Tail: Pattern.Variable tail }])
                {
                    return null;
                }
                var vars = row.Tuple.Items.Skip(1).OfType<Pattern.Variable>().ToArray();
                if (vars.Length != row.Tuple.Items.Count - 1 || !DistinctBindings([tail, .. vars]))
                {
                    return null;
                }
                if (row.Clause.Body is Expr.If
                    {
                        Clauses: [
                        { Guard: Expr.Binary { Operator: ErlangOperators.ExactEqual, Left: Expr.Variable first, Right: Expr.Variable second }, Body: var yes },
                        { Guard: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }, Body: var no }
                ]
                    })
                {
                    int left = Array.FindIndex(vars, variable => variable.Name == first.Name);
                    int right = Array.FindIndex(vars, variable => variable.Name == second.Name);
                    if (left < 0 || right < 0 || ReadBody(yes) is not { } accept || ReadBody(no) is not { } reject)
                    {
                        return null;
                    }
                    int mismatch = labels.Reserve();

                    return () =>
                    {
                        owner.EmitRegisterEquality(3 + left, 3 + right, mismatch);
                        accept();
                        Mark(mismatch);
                        reject();
                    };
                }

                return ReadBody(row.Clause.Body);

                Action? ReadBody(Expr body)
                {
                    if (body is not Expr.List { Items.Count: > 0, Tail: Expr.Call recurse } list || !Self(recurse, tail))
                    {
                        return null;
                    }
                    var operands = new List<Action>();
                    int heap = list.Items.Count * ConsHeapWords;
                    foreach (var item in list.Items.Reverse())
                    {
                        if (AttributeLiteral.TryNormalizeConstant(item, out var value))
                        {
                            operands.Add(() => EmitBranchCons(() => owner.LiteralOperand(value), 0, 0));
                        }
                        else if (ReadEntryConstructedArgument(item, 1, vars.Select(v => v.Name).ToArray()) is { IsTuple: true } tuple)
                        {
                            heap += tuple.HeapWords;
                            operands.Add(() =>
                            {
                                owner.EmitTupleHeader(XRegisterTag, tuple.Operands.Length, 1);
                                foreach (var (slot, literal) in tuple.Operands)
                                {
                                    if (slot is int index)
                                    {
                                        owner.Operand(YRegisterTag, index);
                                    }
                                    else
                                    {
                                        owner.LiteralOperand(literal!);
                                    }
                                }
                                EmitBranchCons(() => owner.Operand(XRegisterTag, 1), 0, 0);
                            });
                        }
                        else
                        {
                            return null;
                        }
                    }

                    return () =>
                    {
                        EmitFrameAllocation(3 + vars.Length, vars.Length);
                        for (int i = 0; i < vars.Length; i++)
                        {
                            owner.MoveRegister(
                                XRegisterTag,
                                i + 3,
                                YRegisterTag,
                                i
                            );
                        }
                        EmitEntryCall(new EntryCall(
                            recurse,
                            null,
                            [],
                            []
                        ));
                        EmitOwnedRecordHeap(heap, 1);
                        foreach (var emit in operands)
                        {
                            emit();
                        }
                        owner.EmitFrameReturn(vars.Length);
                    };
                }
            }
        }

        private bool TryEmitExpandedTupleRows(FunctionDefinition function)
        {
            if (function.Clauses.Count < 4 || function.Clauses[^1] is not
                {
                    Guard: null, Patterns: [Pattern.Variable input], Body: Expr.Variable other
                } || IsWildcard(input) || input.Name != other.Name || function.Clauses[^2] is not
                {
                    Guard: null, Patterns: [Pattern.Literal { Value: Atom literal }], Body: var built
                } || !AttributeLiteral.TryNormalizeConstant(built, out var replacement))
            {
                return false;
            }

            var rows = new List<RewriteRow>();
            foreach (var clause in function.Clauses.SkipLast(2))
            {
                if (clause is not { Guard: null, Patterns: [var pattern] })
                {
                    return false;
                }
                if (pattern is AliasPattern wrapper && TryReadPatternAlias(wrapper, out _, out var shape))
                {
                    pattern = shape;
                }
                if (pattern is not Pattern.Tuple { Items.Count: >= 3 } tuple)
                {
                    return false;
                }
                var first = tuple.Items[0];
                if (first is AliasPattern alias && TryReadPatternAlias(alias, out _, out var key))
                {
                    first = key;
                }
                if (first is not Pattern.Literal { Value: Atom tag })
                {
                    return false;
                }
                rows.Add(new(clause, tuple, tag));
            }

            return EmitRewriteWidths(
                rows,
                0,
                ReadWidth,
                () => owner.instructions.WriteByte(Return),
                nonTuple: failure =>
                {
                    owner.EmitAtomTest(0, literal.Name, failure);
                    owner.EmitConstant(replacement, 0);
                    owner.instructions.WriteByte(Return);
                }
            );

            Action? ReadWidth(RewriteLabels labels, RewriteRow[] group)
            {
                var arms = new List<(Atom Key, int Target, Action Emit)>();
                RewriteRow? shared = null;
                int sharedTarget = -1;
                foreach (var row in group.OrderByDescending(row => row.Tag, AtomDispatchOrder))
                {
                    if (arms.Any(arm => arm.Key.Equals(row.Tag)))
                    {
                        return null;
                    }
                    if (shared is not null && SameAlias(shared, row))
                    {
                        arms.Add((row.Tag, sharedTarget, arms.First(arm => arm.Target == sharedTarget).Emit));

                        continue;
                    }
                    int target = labels.Reserve();
                    var emit = row.Clause.Patterns[0] is AliasPattern alias
                        ? ReadPairComparison(
                            labels,
                            function,
                            row,
                            alias
                        ) : ReadConstruction(labels, row);
                    if (emit is null)
                    {
                        return null;
                    }
                    if (row.Tuple.Items[0] is AliasPattern)
                    {
                        shared = row;
                        sharedTarget = target;
                    }
                    arms.Add((row.Tag, target, emit));
                }
                if (arms.Count < 2)
                {
                    return null;
                }

                return () =>
                {
                    for (int index = 0; index < group[0].Tuple.Items.Count; index++)
                    {
                        owner.EmitTuplePart(0, index, index + 1);
                    }
                    EmitAtomMatrixSelection(1, labels.Failure, arms.AsEnumerable().Reverse().Select(arm => (arm.Key, arm.Target)));
                    foreach (var arm in arms.DistinctBy(arm => arm.Target))
                    {
                        Mark(arm.Target);
                        arm.Emit();
                    }
                };

                static bool SameAlias(RewriteRow a, RewriteRow b) =>
                    a.Clause.Patterns[0] is Pattern.Tuple && b.Clause.Patterns[0] is Pattern.Tuple
                    && a.Tuple.Items[0] is AliasPattern p && b.Tuple.Items[0] is AliasPattern q
                    && TryReadPatternAlias(p, out var left, out _) && TryReadPatternAlias(q, out var right, out _)
                    && left.Name == right.Name && a.Tuple.Items.Skip(1).SkipLast(1).SequenceEqual(b.Tuple.Items.Skip(1).SkipLast(1))
                    && a.Tuple.Items[^1] is Pattern.Tuple x && b.Tuple.Items[^1] is Pattern.Tuple y && x.Items.SequenceEqual(y.Items)
                    && a.Clause.Body is Expr.Tuple u && b.Clause.Body is Expr.Tuple v && u.Items.SequenceEqual(v.Items);
            }

            Action? ReadConstruction(RewriteLabels labels, RewriteRow row)
            {
                var fields = new List<(Pattern Field, int Register)>();
                var pending = new List<(int Register, int Field, int Output)>();
                var tests = new List<Action>();
                int width = row.Tuple.Items.Count;
                if (row.Tuple.Items[0] is AliasPattern alias && TryReadPatternAlias(alias, out var key, out _))
                {
                    fields.Add((key, 1));
                }
                for (int i = 1; i < width; i++)
                {
                    int register = i + 1;
                    switch (row.Tuple.Items[i])
                    {
                        case Pattern.Variable variable:
                            fields.Add((variable, register));
                            break;
                        case Pattern.Literal constant:
                            tests.Add(() => CheckRewriteLiteral(register, constant.Value, labels.Failure));
                            break;
                        case Pattern.Tuple { Items: [Pattern.Literal { Value: Atom tag }, Pattern.Variable field] } when register == width:
                            fields.Add((field, 0));
                            tests.Add(() => owner.EmitRecordTest(
                                labels.Failure,
                                XRegisterTag,
                                register,
                                tag,
                                2
                            ));
                            pending.Add((register, 1, 0));
                            break;
                        case Pattern.List { Items: [Pattern.Variable head], Tail: null }
                            when register == width && fields.All(pair => pair.Register > 2):
                            fields.Add((head, 1));
                            tests.Add(() =>
                            {
                                owner.EmitNonemptyList(register, labels.Failure);
                                owner.EmitListParts(
                                    register,
                                    XRegisterTag,
                                    1,
                                    XRegisterTag,
                                    2
                                );
                                owner.EmitNilTest(XRegisterTag, 2, labels.Failure);
                            });
                            break;
                        default:
                            return null;
                    }
                }

                if (ReadMatrixTupleResult(
                    new(
                        [],
                        row.Tuple,
                        row.Tuple,
                        row.Clause.Body
                    ),
                    fields,
                    pending,
                    includeList: true
                ) is not { } result)
                {
                    return null;
                }

                return () =>
                {
                    foreach (var test in tests)
                    {
                        test();
                    }
                    result();
                };
            }
        }

        private Action? ReadPairComparison(
            RewriteLabels labels,
            FunctionDefinition function,
            RewriteRow row,
            AliasPattern alias
        )
        {
            if (!TryReadPatternAlias(alias, out var original, out _)
                || row.Tuple.Items is not [
                    Pattern.Literal { }, Pattern.Variable selector, Pattern.Variable before, Pattern.List
                {
                    Items: [Pattern.Variable a, Pattern.Variable b], Tail: null
                }, Pattern.Variable after
                ] || !DistinctBindings(
                    original,
                    selector,
                    before,
                    a,
                    b,
                    after
                )
                || row.Clause.Body is not Expr.Case { Value: Expr.Variable kind, Clauses: [_, _, ..] } decision
                || kind.Name != selector.Name || decision.Clauses[^1] is not
                {
                    Guard: null, Patterns: [var wildcard], Body: Expr.Variable fallback
                } || !IsWildcard(wildcard) || fallback.Name != original.Name)
            {
                return null;
            }

            var choices = new List<(Atom Tag, Clause Clause)>();
            foreach (var arm in decision.Clauses.SkipLast(1))
            {
                if (arm is not { Guard: null, Patterns: [Pattern.Literal { Value: Atom tag }] })
                {
                    return null;
                }
                choices.Add((tag, arm));
            }
            if (ReadRewriteKeys(
                labels,
                2,
                choices.GroupBy(choice => choice.Tag),
                group =>
                group.Length == 1 ? ReadArm(group[0].Clause.Body) : null
            ) is not { } dispatch)
            {
                return null;
            }

            return () =>
            {
                owner.EmitNonemptyList(4, labels.Failure);
                owner.EmitListParts(
                    4,
                    XRegisterTag,
                    1,
                    XRegisterTag,
                    4
                );
                owner.EmitNonemptyList(4, labels.Failure);
                owner.EmitListParts(
                    4,
                    XRegisterTag,
                    6,
                    XRegisterTag,
                    4
                );
                owner.EmitNilTest(XRegisterTag, 4, labels.Failure);
                dispatch();
            };

            bool Result(Expr expression, out Term operation, out Expr.List list)
            {
                if (expression is Expr.Tuple
                    {
                        Items: [
                    Expr.Literal tag, Expr.Literal value, Expr.Variable prior,
                    Expr.List { Items.Count: 2, Tail: null } operands, Expr.Variable following
                ]
                    } && row.Tag.Equals(tag.Value) && prior.Name == before.Name && following.Name == after.Name)
                {
                    operation = value.Value;
                    list = operands;

                    return true;
                }
                operation = null!;
                list = null!;

                return false;
            }

            void Finish(Term operation, Expr.Call? recurse)
            {
                owner.EmitTupleHeader(XRegisterTag, 5);
                owner.LiteralOperand(row.Tag);
                owner.LiteralOperand(operation);
                owner.Operand(XRegisterTag, 3);
                owner.Operand(XRegisterTag, 0);
                owner.Operand(XRegisterTag, 5);
                if (recurse is not null)
                {
                    EmitRegisterTailTarget(recurse, 1);
                }
                else
                {
                    owner.instructions.WriteByte(Return);
                }
            }

            Action? ReadArm(Expr body)
            {
                if (body is Expr.Case nested)
                {
                    return ReadPairShapes(nested);
                }

                Expr.Call? recurse = null;
                if (body is Expr.Call { Module: null, DynamicRemote: false, Arguments: [var argument] } call
                    && call.Function == function.Name)
                {
                    recurse = call;
                    body = argument;
                }
                if (!Result(body, out var op, out var pair)
                    || pair.Items is not [Expr.Variable left, Expr.Variable right] || left.Name != b.Name || right.Name != a.Name)
                {
                    return null;
                }

                return () =>
                {
                    EmitOwnedRecordHeap(6 + 2 * ConsHeapWords, 7);
                    EmitBranchCons(() => owner.Operand(XRegisterTag, 1), null, 0);
                    EmitBranchCons(() => owner.Operand(XRegisterTag, 6), 0, 0);
                    Finish(op, recurse);
                };
            }

            Action? ReadPairShapes(Expr.Case nested)
            {
                if (nested.Value is not Expr.List { Items: [Expr.Variable first, Expr.Variable second], Tail: null }
                    || first.Name != a.Name || second.Name != b.Name || nested.Clauses.Count < 3
                    || nested.Clauses[^1] is not
                    {
                        Guard: null, Patterns: [Pattern.List { Items: [var x, var y], Tail: null }], Body: Expr.Variable unchanged
                    } || !IsWildcard(x) || !IsWildcard(y) || unchanged.Name != original.Name)
                {
                    return null;
                }

                var shapes = new List<(int Width, Action Body)>();
                foreach (var branch in nested.Clauses.SkipLast(1))
                {
                    if (branch is not { Guard: null, Patterns: [Pattern.List { Items: [var left, var right], Tail: null }] }
                        || !Result(branch.Body, out var operation, out var pair))
                    {
                        return null;
                    }
                    bool onLeft = left is AliasPattern;
                    if ((onLeft ? left : right) is not AliasPattern wrapper
                        || !TryReadPatternAlias(wrapper, out var full, out var shape)
                        || shape is not Pattern.Tuple compound || !ReadOnlyField(compound, out int field, out var outer)
                        || compound.Items[field] is not Pattern.Tuple type || !HasTupleTag(type, out var nestedTag)
                        || !type.Items.Skip(1).All(IsWildcard) || compound.Items.Count == 2
                        || (onLeft ? right : left) is not Pattern.Tuple
                        {
                            Items: [
                            Pattern.Literal { Value: Atom integer }, Pattern.Variable n
                        ]
                        } || !DistinctBindings(
                            original,
                            selector,
                            before,
                            a,
                            b,
                            after,
                            full,
                            n
                        )
                        || pair.Items[onLeft ? 1 : 0] is not Expr.Variable kept || kept.Name != full.Name
                        || pair.Items[onLeft ? 0 : 1] is not Expr.Tuple
                        {
                            Items: [
                            Expr.Literal tag, Expr.Binary
                            {
                                Operator: ErlangOperators.Plus or ErlangOperators.Minus,
                                Left: Expr.Variable variable, Right: Expr.Literal { Value: Integer step }
                            } arithmetic
                        ]
                        } || variable.Name != n.Name || !tag.Value.Equals(integer))
                    {
                        return null;
                    }

                    int arity = onLeft ? compound.Items.Count : 2;
                    if (shapes.Any(test => test.Width == arity))
                    {
                        return null;
                    }
                    shapes.Add((arity, () =>
                    {
                        owner.EmitTuplePart(1, 0, 2);
                        owner.EmitAtomTest(2, onLeft ? outer.Name : integer.Name, labels.Failure);
                        if (!onLeft)
                        {
                            owner.EmitRecordTest(
                                labels.Failure,
                                XRegisterTag,
                                6,
                                outer,
                                compound.Items.Count
                            );
                        }
                        owner.EmitTuplePart(onLeft ? 1 : 6, field, 2);
                        owner.EmitRecordTest(
                            labels.Failure,
                            XRegisterTag,
                            2,
                            nestedTag,
                            type.Items.Count
                        );
                        if (onLeft)
                        {
                            owner.EmitRecordTest(
                                labels.Failure,
                                XRegisterTag,
                                6,
                                integer,
                                2
                            );
                        }
                        owner.EmitTuplePart(onLeft ? 6 : 1, 1, 0);
                        int live = onLeft ? 6 : 7;
                        EmitRegisterArithmetic(
                            new RegisterArithmeticPlan([
                            new RegisterArithmeticStep(
                                arithmetic,
                                new(0),
                                new(-1, step),
                                live,
                                0
                            )
                        ], [], new HashSet<int>()),
                            location
                        );
                        EmitOwnedRecordHeap(6 + 3 + 2 * ConsHeapWords, live);
                        if (onLeft)
                        {
                            EmitBranchCons(() => owner.Operand(XRegisterTag, 1), null, 1);
                        }
                        owner.EmitTupleHeader(XRegisterTag, 2);
                        owner.LiteralOperand(integer);
                        owner.Operand(XRegisterTag, 0);
                        EmitBranchCons(() => owner.Operand(XRegisterTag, 0), onLeft ? 1 : null, 0);
                        if (!onLeft)
                        {
                            EmitBranchCons(() => owner.Operand(XRegisterTag, 6), 0, 0);
                        }
                        Finish(operation, null);
                    }
                    ));
                }

                var table = shapes.OrderByDescending(item => item.Width)
                    .Select(item => (item.Width, item.Body, Target: labels.Reserve())).ToArray();

                return () =>
                {
                    owner.EmitTupleArityDispatch(labels.Failure, table.Reverse().Select(item => (item.Width, item.Target)).ToArray(), 1);
                    foreach (var branch in table)
                    {
                        Mark(branch.Target);
                        branch.Body();
                    }
                };
            }
        }
    }
}
