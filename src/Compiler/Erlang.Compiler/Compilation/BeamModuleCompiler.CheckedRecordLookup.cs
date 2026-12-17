using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record RejectedProjection(Expr.Call Call, Atom Tag);

        private RejectedProjection? ReadRejectedProjection(
            Expr body,
            Erlang.Pattern.Variable detail,
            Erlang.Pattern.Variable record
        ) =>
            body is Expr.Call
            {
                Arguments: [Expr.Tuple
                {
                    Items: [Expr.Literal { Value: Atom tag },
                Expr.Tuple pair]
                }]
            } call
                && MatchesVariables(pair.Items, detail, record) && HasOrdinaryClosedTryTarget(call)
                ? new(call, tag)
                : null;

        private void EmitRejectedProjection(
            RejectedProjection plan,
            bool inRegister,
            BeamSourceLocation previous
        )
        {
            EmitOwnedRecordHeap(6, inRegister ? 1 : 0);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.Operand(inRegister ? XRegisterTag : YRegisterTag, 0);
            owner.Operand(YRegisterTag, 2);
            EmitWrappingPair(plan.Tag, 0);
            EmitProtectedProjectionTail(plan.Call, 3, previous);
        }

        // Restrict typed tuple projections to normal exits. A recursive
        // edge supplies no evidence by itself. Unknown leaves abandon the
        // proof, even when a different arm has a literal column.
        private bool HasAtomResultColumn(Expr.Call root, int width, int column)
        {
            var seen = new HashSet<(string, int)>();
            var pending = new Stack<Expr>();
            pending.Push(root);
            bool returned = false;
            while (pending.TryPop(out var current))
            {
                switch (current)
                {
                    case Expr.Tuple tuple when tuple.Items.Count == width && tuple.Items[column] is Expr.Literal { Value: Atom }:
                        returned = true;
                        break;
                    case Expr.Call call when HasOrdinaryClosedTryTarget(call):
                        var signature = (call.Function, call.Arguments.Count);
                        if (seen.Add(signature))
                        {
                            Push(localFunctions[signature].Clauses);
                        }
                        break;
                    case Expr.Sequence { Items.Count: > 0 } sequence:
                        pending.Push(sequence.Items[^1]);
                        break;
                    case Expr.Block block:
                        pending.Push(block.Body);
                        break;
                    case Expr.Case decision:
                        Push(decision.Clauses);
                        break;
                    case Expr.If alternatives:
                        Push(alternatives.Clauses);
                        break;
                    default:
                        return false;
                }
            }

            return returned;

            void Push(IReadOnlyList<Clause> clauses)
            {
                foreach (var clause in clauses)
                {
                    pending.Push(clause.Body);
                }
            }
        }

        // Factor the common record pattern while keeping guard failure
        // separate from a failing update. The former tries the next row.
        private bool TryEmitGatedFieldForward(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || !CanUseEntryTypeFacts() || function.IsInlineFailure
                || owner.receiveScratchRegisters is not null || function.Clauses is not [
                {
                    Guard: { } guard, Patterns: [Pattern.Variable first, var shape, Pattern.Variable data, Pattern.Variable key, var config],
                    Body: Expr.Call { Arguments: [_, _, _, Expr.Variable name, _, _] } forward
                },
                {
                    Guard: null, Patterns: [var ignored, var retry, Pattern.Variable body, Pattern.Variable lookup, Pattern.Variable source],
                    Body: Expr.Case
                    {
                        Value: Expr.Call query, Clauses: [
                        { Guard: null, Patterns: [Pattern.Tuple { Items: [Pattern.Literal { Value: Atom skip }, var a, var b] }], Body: var stop },
                        {
                            Guard: null, Patterns: [Pattern.Tuple { Items: [Pattern.Variable kind, Pattern.Variable dest, Pattern.Variable receiver] }],
                            Body: Expr.Sequence
                            {
                                Items: [
                                  Expr.Match { Pattern: Pattern.Variable format, Value: var choice },
                                  Expr.Call
                                {
                                    Arguments: [Expr.Variable target, Expr.Variable template, Expr.List
                                    {
                                        Tail: null, Items: [Expr.Call { Arguments: [Expr.Variable secondName, _, _] } convert]
                                    }]
                                } consume
                              ]
                            }
                        }
                        ]
                    }
                },
                {
                    Guard: null, Patterns: [Pattern.Variable last, var final, Pattern.Variable item, Pattern.Variable id, Pattern.Variable previous],
                    Body: Expr.Sequence
                    {
                        Items: [Expr.Match
                        {
                            Pattern: Pattern.Variable next,
                            Value: Expr.RecordUpdate { Value: Expr.Variable basis, Fields: [{ Index: var field, Value: Expr.Literal { Value: Atom replacement } }] } update
                        } assignment, Expr.Call { Arguments: [_, _, _, Expr.Variable lastName, _, _] } terminal]
                    }
                }
                ]
                || ReadEventRecord(final) is not { Alias: { } record, Fields.Count: 1 } row
                || !row.Fields.TryGetValue(lastName.Name, out int projection)
                || ReadEventRecord(config) is not { Alias: { } state, Fields.Count: 1 } settings
                || settings.Tag.Name != update.Name || settings.Count != update.Arity || settings.Fields.Single().Value != field
                || basis.Name != previous.Name || !IsEffectWildcard(a) || !IsEffectWildcard(b)
                || !ReadPrefix(
                    shape,
                    name,
                    out var left,
                    out int position,
                    out var gate
                )
                || !ReadPrefix(
                    retry,
                    secondName,
                    out var right,
                    out int otherPosition,
                    out var same
                )
                || position != otherPosition || !gate.Equals(same)
                || !DistinctBindings(
                    first,
                    left,
                    data,
                    key,
                    state,
                    new Pattern.Variable(name.Name),
                    new Pattern.Variable(settings.Fields.Single().Key)
                )
                || !DistinctBindings(
                    last,
                    record,
                    item,
                    id,
                    previous,
                    next,
                    new Pattern.Variable(lastName.Name)
                )
                || !MatchesVariables(
                    forward.Arguments,
                    left,
                    key,
                    state,
                    new Pattern.Variable(name.Name),
                    data,
                    first
                )
                || !MatchesVariables(
                    terminal.Arguments,
                    record,
                    id,
                    next,
                    new Pattern.Variable(lastName.Name),
                    item,
                    last
                )
                || !HasOrdinaryClosedTryTarget(forward) || !HasOrdinaryClosedTryTarget(terminal)
                || !MatchesVariables(
                    query.Arguments,
                    right,
                    lookup,
                    source
                ) || !HasAtomResultColumn(query, 3, 1)
                || !MatchesVariables(
                    convert.Arguments,
                    new Pattern.Variable(secondName.Name),
                    kind,
                    body
                )
                || target.Name != receiver.Name || template.Name != format.Name || !TryFoldSourceConstant(stop, out var early)
                || !ReadColumnChoice(
                    choice,
                    kind,
                    dest,
                    out var tag,
                    out var column,
                    out var yes,
                    out var no
                ) || tag.Equals(skip)
                || !TryResolveOrdinaryCallTarget(convert, out var mapper) || !TryResolveOrdinaryCallTarget(consume, out var sink)
                || !HasCheckedRecordEdge(
                    function,
                    1,
                    row.Tag.Name,
                    row.Count
                ))
            {
                return false;
            }

            var bindings = new HashSet<string>();
            if (!BindOnce(
                bindings,
                right,
                body,
                lookup,
                source,
                kind,
                dest,
                receiver,
                format,
                new Pattern.Variable(secondName.Name)
            )
                || !(IsEffectWildcard(ignored) || ignored is Pattern.Variable unused && bindings.Add(unused.Name)))
            {
                return false;
            }

            var keys = new List<Atom>();
            if (!ReadAtomGuardKeys(guard, settings.Fields.Single().Key, keys) || keys.Count < 2 || keys.Distinct().Count() != keys.Count)
            {
                return false;
            }

            int direct = Label();
            int retryRow = Label();
            int high = Label();
            int low = Label();
            int fallback = Label();
            int join = Label();
            int change = Label();
            int invalid = Label();
            owner.EmitTuplePart(1, position, 5);
            owner.EmitTuplePart(1, projection, 6);
            EmitColumnComparison(5, gate, change);
            EmitDetailRecordTest(
                4,
                settings.Count,
                settings.Tag,
                retryRow
            );
            owner.EmitTuplePart(4, field, 5);
            owner.Op(SelectValue, XRegisterTag, 5);
            owner.EmitMembershipSelectTable(retryRow, keys.Order(AtomDispatchOrder).Select(k => ((Term)k, direct)).ToArray());
            Mark(direct);
            Forward(forward);

            Mark(retryRow);
            EmitFrameAllocation(7, 4);
            EmitFrameInitialization(0, 2);
            SaveOutgoingX(6, 2);
            SaveOutgoingX(2, 3);
            owner.MoveRegister(
                XRegisterTag,
                4,
                XRegisterTag,
                2
            );
            owner.MoveToX0(XRegisterTag, 1);
            owner.MoveRegister(
                XRegisterTag,
                3,
                XRegisterTag,
                1
            );
            var at = EmitBranchCall(query, location);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitTuplePart(
                0,
                2,
                1,
                outputTag: YRegisterTag
            );
            bool skipFirst = AtomDispatchOrder.Compare(skip, tag) > 0;
            owner.EmitAtomSelection(
                1,
                fallback,
                skipFirst ? tag.Name : skip.Name,
                low,
                skipFirst ? skip.Name : tag.Name,
                high
            );
            Mark(high);
            EmitChoice(skipFirst);
            Mark(low);
            EmitChoice(!skipFirst);
            Mark(fallback);
            owner.EmitConstant(no, 0, YRegisterTag);
            Mark(join);
            ReloadOutgoingY(3, 2);
            ReloadOutgoingY(2, 0);
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                3
            );
            owner.MoveRegister(
                YRegisterTag,
                1,
                YRegisterTag,
                2
            );
            EmitRangeTrim(2, 2);
            at = EmitBranchCall(convert with { Module = mapper }, at);
            EmitOwnedRecordHeap(ConsHeapWords, 1);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 2);
            ReloadOutgoingY(1, 1);
            ReloadOutgoingY(0, 0);
            EmitPreparedFrameTail(new EntryCall(
                consume,
                sink,
                [],
                []
            ), at, 2);

            Mark(change);
            EmitDetailRecordTest(
                4,
                settings.Count,
                settings.Tag,
                invalid
            );
            EmitOwnedRecordHeap(settings.Count + 1, 7);
            owner.Op(UpdateRecord, AtomTag, owner.Intern(ReuseRecordUpdateHint));
            owner.Operand(BeamWire.UnsignedTag, settings.Count);
            owner.EmitTypedRegister(4, TupleTypeBits);
            owner.Operand(XRegisterTag, 4);
            owner.instructions.WriteByte(ExtendedListOperand);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.Operand(BeamWire.UnsignedTag, field + 1);
            owner.LiteralOperand(replacement);
            Forward(terminal);
            Mark(invalid);
            if (assignment.SourceLine > 0)
            {
                owner.EmitLine(new(assignment.PreprocessorFile ?? location.File, assignment.SourceLine));
            }
            owner.Op(BadRecord, XRegisterTag, 4);

            return true;

            bool ReadPrefix(
                Pattern candidate,
                Expr.Variable value,
                out Pattern.Variable alias,
                out int test,
                out Atom literal
            )
            {
                alias = null!;
                test = 0;
                literal = null!;
                if (candidate is not AliasPattern binding || !TryReadPatternAlias(binding, out alias, out var inner)
                    || inner is not Pattern.Tuple tuple || tuple.Items.Count != row.Count || !HasTupleTag(tuple, out var nameTag)
                    || !nameTag.Equals(row.Tag) || tuple.Items[projection] is not Pattern.Variable variable || variable.Name != value.Name)
                {
                    return false;
                }

                for (int i = 1; i < tuple.Items.Count; i++)
                {
                    if (i == projection || IsEffectWildcard(tuple.Items[i]))
                    {
                        continue;
                    }

                    if (test != 0 || tuple.Items[i] is not Pattern.Literal { Value: Atom expected })
                    {
                        return false;
                    }

                    test = i;
                    literal = expected;
                }

                return test != 0;
            }

            void Forward(Expr.Call call)
            {
                owner.Op(Swap, XRegisterTag, 2);
                owner.Operand(XRegisterTag, 4);
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    5
                );
                owner.MoveToX0(XRegisterTag, 1);
                owner.MoveRegister(
                    XRegisterTag,
                    3,
                    XRegisterTag,
                    1
                );
                owner.MoveRegister(
                    XRegisterTag,
                    6,
                    XRegisterTag,
                    3
                );
                EmitTerminalCallTail(
                    call,
                    null,
                    false,
                    0
                );
            }

            void EmitChoice(bool immediate)
            {
                if (immediate)
                {
                    owner.EmitConstant(early, 0);
                    owner.EmitFrameReturn(4);

                    return;
                }

                owner.EmitTuplePart(0, 1, 0);
                owner.EmitAtomTest(
                    0,
                    column.Name,
                    fallback,
                    AtomTypeBits
                );
                owner.EmitConstant(yes, 0, YRegisterTag);
                owner.Op(Jump, LabelTag, join);
            }
        }

        private bool TryEmitRetainedColumnChoice(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || !CanUseEntryTypeFacts() || function.IsInlineFailure
                || owner.receiveScratchRegisters is not null || function.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.Variable input, Pattern.Variable key, var shape,
                        Pattern.Variable context, Pattern.Variable data, Pattern.Variable time],
                    Body: Expr.Case
                    {
                        Value: Expr.Call query, Clauses: [
                        { Guard: null, Patterns: [Pattern.Tuple { Items: [Pattern.Literal { Value: Atom skip }, var a, var b] }], Body: var stop },
                        {
                            Guard: null, Patterns: [Pattern.Tuple { Items: [Pattern.Variable kind, Pattern.Variable dest, Pattern.Variable receiver] }],
                            Body: Expr.Case
                            {
                                Value: Expr.Call convert, Clauses: [
                                {
                                    Patterns: [Pattern.Literal { Value: Nil } or Pattern.List { Items.Count: 0, Tail: null }],
                                    Guard: Expr.GuardAlternatives
                                    {
                                        Items: [
                                Expr.Binary
                                        {
                                            Operator: ErlangOperators.ExactEqual or ErlangOperators.NumericEqual,
                                            Left: Expr.RecordAccess { Value: Expr.Variable root } access, Right: Expr.Literal { Value: Atom left }
                                        },
                                Expr.Binary
                                        {
                                            Operator: ErlangOperators.ExactEqual or ErlangOperators.NumericEqual,
                                            Left: Expr.RecordAccess again, Right: Expr.Literal { Value: Atom right }
                                        }
                              ]
                                    }, Body: var ignored
                                },
                                {
                                    Guard: null, Patterns: [Pattern.Variable result],
                                    Body: Expr.Sequence
                                    {
                                        Items: [
                                  Expr.Match { Pattern: Pattern.Variable format, Value: var choice },
                                  Expr.Call
                                        {
                                            Arguments: [Expr.Variable target, Expr.Variable template, Expr.List
                                            {
                                                Tail: null, Items: [Expr.Call { Arguments: [_, _, Expr.Variable field, _] } head,
                                          Expr.Call title, Expr.Variable text]
                                            }]
                                        } consume
                              ]
                                    }
                                }
                          ]
                            }
                        }
                    ]
                    }
                }]
                || !IsEffectWildcard(a) || !IsEffectWildcard(b)
                || ReadEventRecord(shape) is not { Alias: { } state, Fields.Count: 1 } row
                || !row.Fields.TryGetValue(field.Name, out int position)
                || !DistinctBindings(
                    input,
                    key,
                    state,
                    context,
                    data,
                    time,
                    kind,
                    dest,
                    receiver,
                    result,
                    format
                )
                || new[] { input, key, context, data, time, kind, dest, receiver, result, format }.Any(x => x.Name == field.Name)
                || !MatchesVariables(
                    query.Arguments,
                    input,
                    key,
                    state
                ) || !MatchesVariables(
                    convert.Arguments,
                    context,
                    kind,
                    data
                )
                || !MatchesVariables(
                    head.Arguments,
                    context,
                    kind,
                    new Pattern.Variable(field.Name),
                    time
                )
                || !MatchesVariables(
                    title.Arguments,
                    kind,
                    new Pattern.Variable(field.Name),
                    input
                )
                || target.Name != receiver.Name || template.Name != format.Name || text.Name != result.Name
                || root.Name != input.Name || !SameField(access, again) || left.Equals(right)
                || !TryFoldSourceConstant(stop, out var early) || !TryFoldSourceConstant(ignored, out var other) || !early.Equals(other)
                || !ReadColumnChoice(
                    choice,
                    kind,
                    dest,
                    out var tag,
                    out var column,
                    out var yes,
                    out var no
                ) || tag.Equals(skip)
                || !TryResolveOrdinaryCallTarget(query, out var source) || !HasAtomResultColumn(query, 3, 1)
                || !TryResolveOrdinaryCallTarget(convert, out var mapper) || !TryResolveOrdinaryCallTarget(head, out var first)
                || !TryResolveOrdinaryCallTarget(title, out var second) || !TryResolveOrdinaryCallTarget(consume, out var sink)
                || !HasCheckedRecordEdge(
                    function,
                    0,
                    access.Name,
                    access.Arity
                )
                || !HasCheckedRecordEdge(
                    function,
                    2,
                    row.Tag.Name,
                    row.Count
                ))
            {
                return false;
            }

            int accepted = Label();
            int proceed = Label();
            int fallback = Label();
            int join = Label();
            EmitFrameAllocation(6, 8);
            EmitFrameInitialization(0, 3);
            SaveOutgoingX(5, 3);
            SaveOutgoingX(4, 4);
            SaveOutgoingX(3, 5);
            SaveOutgoingX(2, 6);
            SaveOutgoingX(0, 7);
            var at = EmitBranchCall(query with { Module = source }, location);
            owner.EmitTuplePart(
                0,
                0,
                2,
                outputTag: YRegisterTag
            );
            SaveOutgoingX(0, 1);
            EmitColumnComparison(
                2,
                skip,
                accepted,
                ExactNotEqualTest,
                YRegisterTag
            );
            ReloadOutgoingY(2, 1);
            ReloadOutgoingY(4, 2);
            EmitFrameInitialization(4, 5);
            ReloadOutgoingY(5, 0);
            at = EmitBranchCall(convert with { Module = mapper }, at);
            SaveOutgoingX(0, 4);
            owner.EmitNilTest(XRegisterTag, 0, proceed);
            EmitSavedRecordField(7, access.Index, 0);
            Compare(left, 1);
            Compare(right, 0);
            owner.EmitAtomTest(
                1,
                ErlangBooleanAtoms.False,
                accepted,
                AtomTypeBits
            );
            owner.EmitAtomTest(
                0,
                ErlangBooleanAtoms.True,
                proceed,
                AtomTypeBits
            );
            Mark(accepted);
            owner.EmitConstant(early, 0);
            owner.EmitFrameReturn(8);

            Mark(proceed);
            EmitColumnComparison(
                2,
                tag,
                fallback,
                ExactEqualTest,
                YRegisterTag
            );
            EmitSavedRecordField(1, 1, 0);
            owner.EmitAtomTest(
                0,
                column.Name,
                fallback,
                AtomTypeBits
            );
            owner.EmitConstant(yes, 0, YRegisterTag);
            owner.Op(Jump, LabelTag, join);
            Mark(fallback);
            owner.EmitConstant(no, 0, YRegisterTag);
            Mark(join);

            // Keep the reply for its last projection. The record itself
            // dies at this join, so its field can reuse the same slot.
            EmitSavedTuplePart(
                6,
                position,
                YRegisterTag,
                6
            );
            ReloadOutgoingY(2, 1);
            ReloadOutgoingY(3, 3);
            ReloadOutgoingY(6, 2);
            ReloadOutgoingY(5, 0);
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                5
            );
            owner.MoveRegister(
                YRegisterTag,
                1,
                YRegisterTag,
                3
            );
            EmitRangeTrim(2, 6);
            at = EmitBranchCall(head with { Module = first }, at);
            ReloadOutgoingY(0, 3);
            ReloadOutgoingY(4, 1);
            ReloadOutgoingY(5, 2);
            SaveOutgoingX(0, 5);
            owner.MoveRegister(
                YRegisterTag,
                1,
                YRegisterTag,
                4
            );
            EmitRangeTrim(2, 4);
            owner.MoveToX0(XRegisterTag, 3);
            at = EmitBranchCall(title with { Module = second }, at);
            EmitOwnedRecordHeap(3 * ConsHeapWords, 1);
            EmitBranchCons(() => owner.Operand(YRegisterTag, 0), null, 1);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), 1, 0);
            EmitBranchCons(() => owner.Operand(YRegisterTag, 3), 0, 2);
            EmitSavedRecordField(2, 2, 0);
            ReloadOutgoingY(1, 1);
            EmitPreparedFrameTail(new EntryCall(
                consume,
                sink,
                [],
                []
            ), at, 4);

            return true;

            void Compare(Atom atom, int destination) =>
                EmitTotalBinaryBif(
                    ErlangOperators.ExactEqual,
                    () => owner.Operand(XRegisterTag, 0),
                    () => owner.LiteralOperand(atom),
                    destination
                );
        }

        private static bool ReadColumnChoice(
            Expr expression,
            Pattern.Variable first,
            Pattern.Variable second,
            out Atom key,
            out Atom column,
            out Term selected,
            out Term fallback
        )
        {
            key = column = null!;
            selected = fallback = null!;
            if (expression is not Expr.If
                {
                    Clauses: [
                    { Guard: Expr.Binary { Operator: ErlangOperators.AndAlso, Left: var a, Right: var b }, Body: var yes },
                    { Guard: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }, Body: var no }
            ]
                })
            {
                return false;
            }

            var keys = new List<Atom>();
            if (a is not Expr.Binary || b is not Expr.Binary
                || !ReadAtomGuardKeys(a, first.Name, keys) || keys.Count != 1
                || !ReadAtomGuardKeys(b, second.Name, keys) || keys.Count != 2
                || !TryFoldSourceConstant(yes, out selected) || !TryFoldSourceConstant(no, out fallback))
            {
                return false;
            }

            key = keys[0];
            column = keys[1];

            return true;
        }

        private bool TryEmitExcludedTupleColumns(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || !CanUseEntryTypeFacts() || function.IsInlineFailure
                || owner.receiveScratchRegisters is not null || function.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.Variable time, var shape, Pattern.Variable data, Pattern.Variable key, Pattern.Variable table],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match { Pattern: Pattern.Variable mode, Value: var initial },
                        Expr.Case
                        {
                            Value: Expr.Call query, Clauses: [
                            { Guard: { } guard, Patterns: [Pattern.Tuple { Items: [Pattern.Variable checkedKey, var a, var b] }], Body: var stop },
                            {
                                Guard: null, Patterns: [Pattern.Tuple { Items: [Pattern.Variable kind, Pattern.Variable dest, Pattern.Variable receiver] }],
                                Body: Expr.Sequence
                                {
                                    Items: [
                                  Expr.Match { Pattern: Pattern.Variable format, Value: var choice },
                                  Expr.Call
                                    {
                                        Arguments: [Expr.Variable target, Expr.Variable template, Expr.List
                                        {
                                            Tail: null, Items: [Expr.Call
                                            {
                                                Arguments: [Expr.Variable name, Expr.Variable type,
                                          Expr.Variable label, Expr.Variable stamp, var suffix]
                                            } head, Expr.Call title, Expr.Call detail]
                                        }]
                                    } consume
                              ]
                                }
                            }
                        ]
                        }
                    ]
                    }
                }]
                || !IsEffectWildcard(a) || !IsEffectWildcard(b)
                || ReadEventRecord(shape) is not { Alias: { } record, Fields.Count: 1 } row
                || !row.Fields.TryGetValue(name.Name, out int field)
                || !DistinctBindings(
                    time,
                    record,
                    data,
                    key,
                    table,
                    mode,
                    checkedKey
                )
                || !DistinctBindings(
                    time,
                    record,
                    data,
                    key,
                    table,
                    mode,
                    kind,
                    dest,
                    receiver,
                    format
                )
                || new[] { time, data, key, table, mode, checkedKey, kind, dest, receiver, format }.Any(x => x.Name == name.Name)
                || !MatchesVariables(
                    query.Arguments,
                    record,
                    key,
                    table
                )
                || type.Name != kind.Name || label.Name != mode.Name || stamp.Name != time.Name
                || !MatchesVariables(
                    title.Arguments,
                    kind,
                    mode,
                    record
                ) || !MatchesVariables(detail.Arguments, kind, data)
                || target.Name != receiver.Name || template.Name != format.Name
                || !TryFoldSourceConstant(initial, out var constant) || !TryFoldSourceConstant(suffix, out var extra)
                || !TryFoldSourceConstant(stop, out var early)
                || !ReadColumnChoice(
                    choice,
                    kind,
                    dest,
                    out var excluded,
                    out _,
                    out _,
                    out var remaining
                )
                || !TryResolveOrdinaryCallTarget(query, out var source) || !HasFixedTupleCallResult(query, 3)
                || !TryResolveOrdinaryCallTarget(head, out var first) || !TryResolveOrdinaryCallTarget(title, out var second)
                || !TryResolveOrdinaryCallTarget(detail, out var last) || !TryResolveOrdinaryCallTarget(consume, out var sink)
                || !HasCheckedRecordEdge(
                    function,
                    1,
                    row.Tag.Name,
                    row.Count
                ))
            {
                return false;
            }

            // On the fallthrough the leading column cannot equal a key
            // accepted by the guard. The second column is then dead.
            var keys = new List<Atom>();
            if (!ReadAtomGuardKeys(guard, checkedKey.Name, keys) || !keys.Contains(excluded)
                || keys.Count < 2 || keys.Distinct().Count() != keys.Count)
            {
                return false;
            }

            int accepted = Label();
            int rejected = Label();
            EmitFrameAllocation(5, 5);
            EmitFrameInitialization(0, 2);
            SaveOutgoingX(2, 2);
            SaveOutgoingX(1, 3);
            SaveOutgoingX(0, 4);
            owner.MoveRegister(
                XRegisterTag,
                4,
                XRegisterTag,
                2
            );
            owner.MoveToX0(XRegisterTag, 1);
            owner.MoveRegister(
                XRegisterTag,
                3,
                XRegisterTag,
                1
            );
            var at = EmitBranchCall(query with { Module = source }, location);
            owner.EmitTuplePart(
                0,
                0,
                1,
                outputTag: YRegisterTag
            );
            owner.EmitTuplePart(
                0,
                2,
                0,
                outputTag: YRegisterTag
            );
            owner.Op(SelectValue, YRegisterTag, 1);
            owner.EmitMembershipSelectTable(rejected, keys.Order(AtomDispatchOrder).Select(k => ((Term)k, accepted)).ToArray());
            Mark(accepted);
            owner.EmitConstant(early, 0);
            owner.EmitFrameReturn(5);

            Mark(rejected);
            EmitSavedRecordField(3, field, 0);
            ReloadOutgoingY(4, 3);
            owner.EmitConstant(constant, 2);
            owner.EmitConstant(extra, 4);
            ReloadOutgoingY(1, 1);
            EmitFrameInitialization(4, 5);
            at = EmitBranchCall(head with { Module = first }, at);
            ReloadOutgoingY(1, 1);
            SaveOutgoingX(0, 4);
            ReloadOutgoingY(3, 2);
            owner.MoveToX0(XRegisterTag, 1);
            owner.EmitConstant(constant, 1);
            EmitFrameInitialization(3, 4);
            at = EmitBranchCall(title with { Module = second }, at);
            ReloadOutgoingY(1, 2);
            SaveOutgoingX(0, 3);
            ReloadOutgoingY(2, 1);
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                2
            );
            EmitRangeTrim(2, 3);
            owner.MoveToX0(XRegisterTag, 2);
            at = EmitBranchCall(detail with { Module = last }, at);
            EmitOwnedRecordHeap(3 * ConsHeapWords, 1);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 0);
            EmitBranchCons(() => owner.Operand(YRegisterTag, 1), 0, 0);
            EmitBranchCons(() => owner.Operand(YRegisterTag, 2), 0, 2);
            owner.EmitConstant(remaining, 1);
            ReloadOutgoingY(0, 0);
            EmitPreparedFrameTail(new EntryCall(
                consume,
                sink,
                [],
                []
            ), at, 3);

            return true;
        }

        private static bool IsLookupFallback(
            Expr expression,
            Erlang.Pattern.Variable key,
            Term first,
            Term second
        ) =>
            expression is Expr.Tuple { Items: [Expr.Literal head, Expr.Literal middle, Expr.Variable value] }
                && head.Value.Equals(first) && middle.Value.Equals(second) && value.Name == key.Name;

        private bool TryEmitNestedLookupFallback(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || !CanUseEntryTypeFacts() || function.IsInlineFailure
                || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input, Erlang.Pattern.Variable key, Erlang.Pattern.Variable context],
                    Body: Expr.Case
                    {
                        Value: Expr.Call { Arguments: [Expr.Variable lookupKey, Expr.RecordAccess { Value: Expr.Variable root } table] } query,
                        Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom missing }],
                            Body: Expr.Tuple { Items: [Expr.Literal { Value: Atom initial }, Expr.Literal { Value: Atom mode }, Expr.RecordAccess value] }
                        },
                        { Guard: null, Patterns: [Erlang.Pattern.Variable rows], Body: Expr.Case decision }
                        ]
                    }
                }]
                || lookupKey.Name != key.Name || root.Name != context.Name || !SameRecord(table, value)
                || decision.Value is not Expr.Call
                {
                    Arguments: [Expr.RecordAccess { Value: Expr.Variable subject } field, Expr.Variable contents]
                } lookup || subject.Name != input.Name || contents.Name != rows.Name
                || decision.Clauses is not [
                { Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom skip }, var any] }], Body: var ignored },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable kind, Erlang.Pattern.Variable item] }],
                    Body: Expr.Tuple { Items: [Expr.Variable returned, Expr.Literal { Value: Atom chosen }, Expr.Call join] }
                },
                { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom absent }], Body: var empty }
                ]
                || !IsEffectWildcard(any) || !DistinctBindings(
                    input,
                    key,
                    context,
                    rows,
                    kind,
                    item
                )
                || returned.Name != kind.Name || !MatchesVariables(join.Arguments, input, item)
                || !IsLookupFallback(
                    ignored,
                    key,
                    initial,
                    mode
                ) || !IsLookupFallback(
                    empty,
                    key,
                    initial,
                    mode
                )
                || !TryResolveOrdinaryCallTarget(query, out var source)
                || !TryResolveOrdinaryCallTarget(lookup, out var consumer)
                || !TryResolveOrdinaryCallTarget(join, out var target)
                || !HasCheckedRecordEdge(
                    function,
                    0,
                    field.Name,
                    field.Arity
                ))
            {
                return false;
            }

            int found = Label();
            int scalar = Label();
            int fallback = Label();
            int invalid = Label();
            int badRecord = Label();
            owner.EmitRecordTest(
                badRecord,
                XRegisterTag,
                2,
                new Atom(table.Name),
                table.Arity
            );
            EmitFrameAllocation(function.Arity, 3);
            SaveOutgoingX(2, 0);
            SaveOutgoingX(1, 1);
            SaveOutgoingX(0, 2);
            owner.EmitTuplePart(2, table.Index, 1);
            ReloadOutgoingY(1, 0);
            var afterQuery = EmitBranchCall(query with { Module = source }, location);
            EmitColumnComparison(0, missing, found);
            EmitOwnedRecordHeap(4, 0);
            EmitSavedRecordField(0, value.Index, 0);
            EmitFallback(XRegisterTag, 0);

            // The context is dead at the second call. Reuse its slot for
            // the discriminant, leaving the selector intact on failure.
            Mark(found);
            EmitSavedRecordField(2, field.Index, 1);
            owner.Op(Swap, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            EmitFrameInitialization(0, 1);
            var afterLookup = EmitBranchCall(lookup with { Module = consumer }, afterQuery);
            owner.Op(IsTuple, LabelTag, scalar);
            owner.Operand(XRegisterTag, 0);
            owner.Op(TestArity, LabelTag, invalid);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.EmitTuplePart(
                0,
                0,
                0,
                outputTag: YRegisterTag
            );
            EmitColumnComparison(
                0,
                skip,
                fallback,
                ExactNotEqualTest,
                YRegisterTag
            );
            owner.EmitTuplePart(0, 1, 1);
            ReloadOutgoingY(2, 0);
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                2
            );
            EmitRangeTrim(2, 1);
            EmitBranchCall(join with { Module = target }, afterLookup);
            EmitOwnedRecordHeap(4, 1);
            owner.EmitTupleHeader(XRegisterTag, 3);
            owner.Operand(YRegisterTag, 0);
            owner.LiteralOperand(chosen);
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(1);

            Mark(scalar);
            EmitColumnComparison(0, absent, invalid);
            Mark(fallback);
            EmitOwnedRecordHeap(4, 0);
            EmitFallback(YRegisterTag, 1);
            EmitBinaryCaseFailure(decision, invalid, 0);
            Mark(badRecord);
            if (table.SourceLine > 0)
            {
                owner.EmitLine(new(table.PreprocessorFile ?? location.File, table.SourceLine));
            }
            owner.Op(BadRecord, XRegisterTag, 2);

            return true;

            void EmitFallback(int tag, int register)
            {
                owner.EmitTupleHeader(XRegisterTag, 3);
                owner.LiteralOperand(initial);
                owner.LiteralOperand(mode);
                owner.Operand(tag, register);
                owner.EmitFrameReturn(3);
            }
        }

        // Factor the common prefix {Tag,{Key,...}} once. The selector must
        // survive a failed key comparison for case_clause. Only the last
        // column has both a bound-value test and an absorbing variable arm.
        private bool TryEmitCheckedRecordLookup(FunctionDefinition function, int failure)
        {
            if (TryEmitGatedFieldForward(function))
            {
                return true;
            }

            if (TryEmitRetainedColumnChoice(function))
            {
                return true;
            }

            if (TryEmitExcludedTupleColumns(function))
            {
                return true;
            }

            if (TryEmitNestedLookupFallback(function))
            {
                return true;
            }

            if (!CanEmitClosedTryTuple(function) || !CanUseEntryTypeFacts() || function.IsInlineFailure
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Variable input, var shape,
                    Erlang.Pattern.Variable context],
                        Body: Expr.Case
                        {
                            Value: Expr.Call query, Clauses: [
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Tuple
                                {
                                    Items: [Erlang.Pattern.Literal { Value: Atom found },
                            Erlang.Pattern.Variable key]
                                }], Body: Expr.Case
                                {
                                    Value: Expr.Call
                                    {
                                        Arguments: [
                                Expr.Variable search, var position, Expr.Variable table]
                                    } lookup
                                } inner
                            },
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Tuple
                                {
                                    Items: [Erlang.Pattern.Literal { Value: Atom failed },
                            Erlang.Pattern.Variable detail]
                                }], Body: var reject
                            }]
                        } outer
                    }]
                || ReadEventRecord(shape) is not { Alias: { } record, Fields.Count: 2 } entry
                || found.Equals(failed) || !MatchesVariables(query.Arguments, input)
                || !TryResolveOrdinaryCallTarget(query, out var source)
                || search.Name != key.Name || table.Name != context.Name || !TryFoldSourceConstant(position, out var literal)
                || !TryResolveOrdinaryCallTarget(lookup, out var consumer)
                || ReadRejectedProjection(reject, detail, record) is not { } discarded
                || inner.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Tuple
                    {
                        Items: [
                        Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Tuple
                        {
                            Items: [
                            Erlang.Pattern.Variable first, Erlang.Pattern.Variable expected]
                        }]
                    }], Body: Expr.Variable result
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Tuple
                    {
                        Items: [
                        Erlang.Pattern.Literal alternate, Erlang.Pattern.Tuple
                        {
                            Items: [
                            Erlang.Pattern.Variable second, Erlang.Pattern.Variable actual]
                        }]
                    }], Body: var mismatch
                },
                { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom absent }], Body: var empty }]
                || !tag.Equals(alternate.Value) || first.Name != key.Name || second.Name != key.Name
                || !entry.Fields.TryGetValue(expected.Name, out int comparison)
                || !entry.Fields.TryGetValue(result.Name, out int returned) || comparison == returned
                || !DistinctBindings(
                    input,
                    context,
                    record,
                    key,
                    detail,
                    actual
                )
                || new[] { input, context, key, detail, actual }.Any(binding => entry.Fields.ContainsKey(binding.Name))
                || ReadRejectedProjection(mismatch, actual, record) is not { } wrong
                || ReadRejectedProjection(empty, key, record) is not { } missing)
            {
                return false;
            }

            if (!HasProvenRecordInput(
                function,
                1,
                entry.Tag.Name,
                entry.Count
            ))
            {
                EmitDetailRecordTest(
                    1,
                    entry.Count,
                    entry.Tag,
                    failure
                );
            }

            int success = Label();
            int unequal = Label();
            int scalar = Label();
            int error = Label();
            int badInner = Label();
            int badOuter = Label();
            EmitFrameAllocation(function.Arity, 3);
            EmitFrameInitialization(0, 1);
            SaveOutgoingX(2, 1);
            SaveOutgoingX(1, 2);
            var afterQuery = EmitBranchCall(query with
            {
                Module = source
            }, location);
            EmitTupleShapeTest(
                XRegisterTag,
                0,
                2,
                badOuter
            );
            owner.EmitTuplePart(0, 0, 1);
            owner.Op(GetTupleElement, XRegisterTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 1);
            owner.Operand(YRegisterTag, 0);
            if (AtomDispatchOrder.Compare(failed, found) < 0)
            {
                owner.EmitAtomSelection(
                    1,
                    badOuter,
                    failed.Name,
                    error,
                    found.Name,
                    success
                );
            }
            else
            {
                owner.EmitAtomSelection(
                    1,
                    badOuter,
                    found.Name,
                    success,
                    failed.Name,
                    error
                );
            }

            Mark(success);
            owner.EmitConstant(literal, 1);
            ReloadOutgoingY(1, 2);
            EmitFrameInitialization(1, 2);
            ReloadOutgoingY(0, 0);
            var afterLookup = EmitBranchCall(lookup with
            {
                Module = consumer
            }, afterQuery);
            owner.Op(IsTuple, LabelTag, scalar);
            owner.Operand(XRegisterTag, 0);
            EmitDetailRecordTest(
                0,
                2,
                tag,
                badInner,
                TupleTypeBits
            );
            owner.EmitTuplePart(0, 1, 1);
            EmitTupleShapeTest(
                XRegisterTag,
                1,
                2,
                badInner
            );
            owner.EmitTuplePart(1, 0, 2);
            EmitReceiveCompare(
                2,
                0,
                badInner,
                false
            );
            owner.EmitTuplePart(1, 1, 0);
            EmitSavedRecordField(2, comparison, 1);
            owner.EmitRegisterEquality(0, 1, unequal);
            EmitSavedRecordField(2, returned, 0);
            owner.EmitFrameReturn(3);
            Mark(unequal);
            EmitRejectedProjection(wrong, true, afterLookup);
            Mark(scalar);
            EmitColumnComparison(0, absent, badInner);
            EmitRejectedProjection(missing, false, afterLookup);
            Mark(error);
            EmitRejectedProjection(discarded, false, afterQuery);
            if (inner.SourceLine == lookup.SourceLine && inner.PreprocessorFile == lookup.PreprocessorFile)
            {
                EmitBooleanCaseFailure(badInner, null);
            }
            else
            {
                EmitBinaryCaseFailure(inner, badInner, 0);
            }
            EmitBinaryCaseFailure(outer, badOuter, 0);

            return true;
        }
    }
}
