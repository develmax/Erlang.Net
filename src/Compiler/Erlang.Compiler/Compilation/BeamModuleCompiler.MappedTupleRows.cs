using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record MappedRowPredecessor(
            EntryCall Step,
            Expr.Fun Project,
            IReadOnlyDictionary<string, int> Captures,
            int Field
        );

        private bool TryEmitMappedTupleRows(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || owner.receiveScratchRegisters is not null || recursiveClosure is not null
                || owner.IsDeclaredNative((function.Name, function.Arity)) || function.Clauses.Count < 4
                || function.Clauses[^1] is not
                {
                    Guard: null, Patterns: [
                    var nil, Pattern.Variable final, var unused, var ignored
                ], Body: Expr.Variable returned
                } || !IsEmptyListPattern(nil) || !IsWildcard(unused) || !IsWildcard(ignored)
                || IsWildcard(final) || final.Name != returned.Name
                || function.Clauses[^2] is not
                {
                    Guard: null, Patterns: [
                    Pattern.List { Items: [Pattern.Variable head], Tail: Pattern.Variable tail },
                    Pattern.Variable accumulator, Pattern.Variable dictionary, Pattern.Variable fallback
                ], Body: Expr.Call other
                } || !DistinctBindings(
                    head,
                    tail,
                    accumulator,
                    dictionary,
                    fallback
                )
                || ReadStep(
                    other,
                    tail,
                    accumulator,
                    dictionary,
                    fallback
                ) is not Expr.Variable fallbackValue || fallbackValue.Name != head.Name)
            {
                return false;
            }

            var rows = new List<RewriteRow>();
            foreach (var clause in function.Clauses.SkipLast(2))
            {
                if (clause.Patterns is not [
                    Pattern.List { Items: [Pattern.Tuple { Items.Count: >= 2 } tuple], Tail: Pattern.Variable { } },
                    Pattern.Variable { }, Pattern.Variable { }, Pattern.Variable { }
                ] || tuple.Items.Count + 5 >= FirstReservedXRegister)
                {
                    return false;
                }
                Pattern key = tuple.Items[0];
                if (key is AliasPattern alias && TryReadPatternAlias(alias, out _, out var shape))
                {
                    key = shape;
                }
                if (key is not Pattern.Literal { Value: Atom tag })
                {
                    return false;
                }
                rows.Add(new(clause, tuple, tag));
            }

            return EmitRewriteWidths(
                rows,
                4,
                ReadWidth,
                () =>
            {
                EmitOwnedRecordHeap(ConsHeapWords, 5);
                EmitBranchCons(() => owner.Operand(XRegisterTag, 4), 1, 1);
                EmitRegisterTailTarget(other, 4);
            },
                complete: () => owner.MoveToX0(XRegisterTag, 1)
            );

            Expr? ReadStep(
                Expr.Call call,
                Pattern.Variable rest,
                Pattern.Variable acc,
                Pattern.Variable map,
                Pattern.Variable callback
            ) =>
                call is
                {
                    Module: null, DynamicRemote: false, Arguments: [
                    Expr.Variable next, Expr.List { Items: [var element], Tail: Expr.Variable previous },
                    Expr.Variable same, Expr.Variable unchanged
                ]
                } && call.Function == function.Name && next.Name == rest.Name && previous.Name == acc.Name
                && same.Name == map.Name && unchanged.Name == callback.Name ? element : null;

            Action? ReadWidth(RewriteLabels labels, RewriteRow[] group)
            {
                if (ReadRewriteKeys(
                    labels,
                    5,
                    group.GroupBy(row => row.Tag),
                    alternatives => alternatives is [var arm] ? ReadRow(labels, arm) : null
                ) is not { } dispatch)
                {
                    return null;
                }

                return () =>
                {
                    for (int i = 0; i < group[0].Tuple.Items.Count; i++)
                    {
                        owner.EmitTuplePart(4, i, i + 5);
                    }
                    dispatch();
                };
            }

            Action? ReadRow(RewriteLabels labels, RewriteRow row)
            {
                if (row.Clause.Patterns is not [
                    Pattern.List { Tail: Pattern.Variable rest }, Pattern.Variable acc, Pattern.Variable map, Pattern.Variable callback
                ])
                {
                    return null;
                }
                var names = new HashSet<string>(StringComparer.Ordinal);
                var parameters = new List<Pattern> { rest, acc, map, callback };
                if (!BindOnce(
                    names,
                    rest,
                    acc,
                    map,
                    callback
                ))
                {
                    return null;
                }
                string? aliasName = null;
                if (row.Tuple.Items[0] is AliasPattern alias)
                {
                    if (!TryReadPatternAlias(alias, out var binding, out _) || !BindOnce(names, binding))
                    {
                        return null;
                    }
                    aliasName = binding.Name;
                    parameters.Add(binding);
                }
                Expr[] statements = row.Clause.Body is Expr.Sequence sequence ? sequence.Items.ToArray() : [row.Clause.Body];
                if (statements[^1] is not Expr.Call recur || ReadStep(
                    recur,
                    rest,
                    acc,
                    map,
                    callback
                ) is not { } element)
                {
                    return null;
                }
                int width = row.Tuple.Items.Count;
                Expr.Case? found = null;
                string? foundName = null;
                string? mappedName = null;
                Expr.Call? external = null;
                if (statements is [Expr.Match { Pattern: Pattern.Variable let, Value: Expr.Tuple constructed }, _]
                    && element is Expr.Variable used && used.Name == let.Name && BindOnce(names, let))
                {
                    element = constructed;
                }
                else if (statements is [
                    Expr.Match { Pattern: Pattern.Variable stored, Value: Expr.Call effect },
                    Expr.Match { Pattern: Pattern.Variable result, Value: Expr.Case choice }, _
                ] && BindOnce(names, stored, result))
                {
                    external = effect;
                    mappedName = stored.Name;
                    found = choice;
                    foundName = result.Name;
                }
                else if (statements.Length != 1)
                {
                    return null;
                }

                if (element is not Expr.Tuple output || output.Items.Count != width
                    || !(output.Items[0] is Expr.Literal constant && row.Tag.Equals(constant.Value)
                        || output.Items[0] is Expr.Variable variable && variable.Name == aliasName))
                {
                    return null;
                }

                int key = -1;
                int replaced = -1;
                var tests = new List<(int Field, Atom Tag)>();
                string? keyName = null;
                Atom? nestedTag = null;
                for (int i = 1; i < width; i++)
                {
                    Expr built = output.Items[i];
                    if (row.Tuple.Items[i] is Pattern.Variable field && BindOnce(names, field) && built is Expr.Variable operand)
                    {
                        parameters.Add(field);
                        if (field.Name == operand.Name)
                        {
                            continue;
                        }
                        if (external is null || mappedName != operand.Name || replaced >= 0
                            || external.Arguments is not [Expr.Fun { }, Expr.Variable input] || input.Name != field.Name)
                        {
                            return null;
                        }
                        replaced = i;

                        continue;
                    }
                    if (row.Tuple.Items[i] is not Pattern.Tuple
                        {
                            Items: [
                        Pattern.Literal { Value: Atom tag }, Pattern.Variable payload
                    ]
                        } || !BindOnce(names, payload) || built is not Expr.Tuple
                        {
                            Items: [
                        Expr.Literal same, var value
                    ]
                        } || !tag.Equals(same.Value))
                    {
                        return null;
                    }
                    parameters.Add(payload);
                    tests.Add((i, tag));
                    if (value is Expr.Variable original && original.Name == payload.Name)
                    {
                        continue;
                    }
                    if (key >= 0 || (found is null ? value is not Expr.Case
                        : value is not Expr.Variable mapped || mapped.Name != foundName))
                    {
                        return null;
                    }
                    key = i;
                    keyName = payload.Name;
                    nestedTag = tag;
                    found ??= (Expr.Case)value;
                }

                if (key < 0 || nestedTag is null || found is not
                    {
                        Value: Expr.Variable subject, Clauses: [
                        {
                            Guard: null, Patterns: [
                            MapPattern { Fields: [{ Key: Expr.Variable lookup, Value: Pattern.Variable bound }] }
                        ], Body: Expr.Variable selected
                        },
                        {
                            Guard: null, Patterns: [var wildcard],
                            Body: Expr.Apply { Function: Expr.Variable fun, Arguments: [Expr.Variable argument] } apply
                        }
                    ]
                    } || !IsWildcard(wildcard) || subject.Name != map.Name || lookup.Name != keyName
                    || selected.Name != bound.Name || !BindOnce(names, bound) || fun.Name != callback.Name || argument.Name != keyName)
                {
                    return null;
                }

                Term? excluded = null;
                if (row.Clause.Guard is Expr.Binary
                    {
                        Operator: ErlangOperators.ExactNotEqual, Left: Expr.Variable checkedValue, Right: Expr.Literal guard
                    } && checkedValue.Name == keyName)
                {
                    excluded = guard.Value;
                }
                else if (row.Clause.Guard is not null)
                {
                    return null;
                }

                MappedRowPredecessor? predecessor = null;
                if (external is not null)
                {
                    if (excluded is not null || replaced != width - 1 || external.Arguments is not [Expr.Fun project, _]
                        || !TryResolveOrdinaryCallTarget(external, out var module)
                        || ReadUsedEntryParameters(new Clause(parameters, null, project)) is not { } captures
                        || !captures.IsSubsetOf([map.Name, callback.Name]))
                    {
                        return null;
                    }
                    var registers = new Dictionary<string, int>(StringComparer.Ordinal);
                    foreach (string name in captures)
                    {
                        registers.Add(name, name == map.Name ? 2 : 3);
                    }
                    predecessor = new(
                        new EntryCall(
                            external,
                            module,
                            [],
                            []
                        ),
                        project,
                        registers,
                        replaced
                    );
                }

                int missing = labels.Reserve();
                int join = labels.Reserve();

                return () =>
                {
                    foreach (var (field, tag) in tests)
                    {
                        owner.EmitRecordTest(
                            labels.Failure,
                            XRegisterTag,
                            5 + field,
                            tag,
                            2
                        );
                    }
                    if (excluded is not null)
                    {
                        owner.EmitTuplePart(5 + key, 1, 5);
                        owner.Op(ExactNotEqualTest, LabelTag, labels.Failure);
                        owner.Operand(XRegisterTag, 5);
                        owner.LiteralOperand(excluded);
                    }
                    EmitMappedRow(
                        row.Tag,
                        nestedTag,
                        width,
                        key,
                        excluded is not null,
                        predecessor,
                        apply,
                        recur,
                        missing,
                        join
                    );
                };
            }
        }

        private void EmitMappedRow(
            Atom tag,
            Atom nestedTag,
            int width,
            int key,
            bool guarded,
            MappedRowPredecessor? predecessor,
            Expr.Apply callback,
            Expr.Call recur,
            int missing,
            int join
        )
        {
            int fields = width - 2;
            int size = fields + 4;
            if (predecessor is not null)
            {
                owner.Op(AllocateHeap, BeamWire.UnsignedTag, size);
                owner.EmitClosureHeap(predecessor.Captures.Count, width + 5, 1);
            }
            else
            {
                EmitFrameAllocation(width + 5, size);
            }
            // The fields saved across the fallback call exclude the field being rebuilt. If
            // another call computes the last field first, preserve the key wrapper in that slot.
            int saved = 0;
            int keySlot = -1;
            int[] slots = new int[width];
            for (int field = 1; field < width; field++)
            {
                if (field == (predecessor?.Field ?? key))
                {
                    continue;
                }
                if (field == key)
                {
                    keySlot = saved;
                }
                slots[field] = saved;
                owner.MoveRegister(
                    XRegisterTag,
                    5 + field,
                    YRegisterTag,
                    saved++
                );
            }
            owner.MoveRegister(
                XRegisterTag,
                0,
                YRegisterTag,
                fields
            );
            for (int i = 3; i > 0; i--)
            {
                owner.MoveRegister(
                    XRegisterTag,
                    i,
                    YRegisterTag,
                    size - i
                );
            }

            int mapTag = XRegisterTag;
            int mapIndex = 2;
            int keyRegister = guarded ? 5 : 0;
            if (predecessor is not null)
            {
                EmitGeneralClosure(predecessor.Project, heapChecked: true, captureRegisters: predecessor.Captures);
                owner.MoveRegister(
                    XRegisterTag,
                    5 + predecessor.Field,
                    XRegisterTag,
                    1
                );
                EmitEntryCall(predecessor.Step);
                EmitSavedRecordField(keySlot, 1, 1);
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    YRegisterTag,
                    keySlot
                );
                slots[predecessor.Field] = keySlot;
                mapTag = YRegisterTag;
                mapIndex = size - 2;
                keyRegister = 1;
            }
            else if (!guarded)
            {
                owner.EmitTuplePart(5 + key, 1, 0);
            }

            owner.Op(IsMap, LabelTag, missing);
            owner.Operand(mapTag, mapIndex);
            owner.Op(GetMapElements, LabelTag, missing);
            owner.EmitTypedRegister(mapIndex, MapTypeBits, registerTag: mapTag);
            owner.instructions.WriteByte(ExtendedListOperand);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.Operand(XRegisterTag, keyRegister);
            owner.Operand(XRegisterTag, keyRegister == 0 ? 1 : 0);
            if (keyRegister == 0)
            {
                owner.MoveToX0(XRegisterTag, 1);
            }
            JumpTo(join);
            Mark(missing);
            if (predecessor is not null)
            {
                owner.MoveToX0(XRegisterTag, keyRegister);
                owner.MoveRegister(
                    YRegisterTag,
                    size - 3,
                    XRegisterTag,
                    1
                );
            }
            else
            {
                owner.MoveRegister(
                    XRegisterTag,
                    3,
                    XRegisterTag,
                    1
                );
                if (guarded)
                {
                    owner.MoveToX0(XRegisterTag, keyRegister);
                }
            }
            var failureLocation = callback.SourceLine > 0 ? new BeamSourceLocation(location.File, callback.SourceLine) : location;
            if (owner.lastEmittedLine != failureLocation)
            {
                owner.EmitLine(failureLocation);
            }
            owner.Op(CallFun, BeamWire.UnsignedTag, 1);

            Mark(join);
            EmitOwnedRecordHeap(3 + width + 1 + ConsHeapWords, 1);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(nestedTag);
            owner.Operand(XRegisterTag, 0);
            owner.EmitTupleHeader(XRegisterTag, width);
            owner.LiteralOperand(tag);
            for (int field = 1; field < width; field++)
            {
                owner.Operand(field == key ? XRegisterTag : YRegisterTag, field == key ? 0 : slots[field]);
            }
            owner.Op(PutList, XRegisterTag, 0);
            owner.Operand(YRegisterTag, size - 1);
            owner.Operand(XRegisterTag, 1);
            owner.EmitOrderedTailMoves([], [], [(0, fields), (2, size - 2), (3, size - 3)]);
            EmitPreparedFrameTail(new EntryCall(
                recur,
                null,
                [],
                []
            ), failureLocation, size);
        }
    }
}
