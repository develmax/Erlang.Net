using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record EventMapCell(Atom Key, Erlang.Pattern Value);

        private sealed record EventMapRow(
            Atom Record,
            Erlang.Pattern Selector,
            Erlang.Pattern Data,
            Erlang.Pattern.Variable State,
            EventMapCell[] Fields,
            Expr? Guard,
            Expr Body,
            HashSet<string> Inputs
        )
        {
            public bool Fresh(params Erlang.Pattern.Variable[] values) =>
                DistinctBindings(values) && values.All(value => !Inputs.Contains(value.Name));

            public bool GuardKeys(out Atom[] keys)
            {
                keys = [];
                var atoms = new List<Atom>();
                if (Selector is not Erlang.Pattern.Variable variable || IsWildcard(variable) || Guard is null
                    || !ReadAtomGuardKeys(Guard, variable.Name, atoms) || atoms.Count < 2 || atoms.Distinct().Count() != atoms.Count)
                {
                    return false;
                }
                keys = atoms.OrderBy(a => a, Comparer<Atom>.Create(CompareAtoms)).ToArray();

                return true;
            }
        }

        private static EventMapRow? ReadEventMapRow(Clause clause)
        {
            if (clause.Patterns is not [Erlang.Pattern.Tuple
                {
                    Items: [
                    Erlang.Pattern.Literal { Value: Atom record }, var selector, var unused, var payload]
                }, var source]
                || !IsWildcard(unused) || selector is not (Erlang.Pattern.Literal { Value: Atom } or Erlang.Pattern.Variable))
            {
                return null;
            }

            var fields = new SortedDictionary<Atom, EventMapCell>(Comparer<Atom>.Create(CompareAtoms));
            Erlang.Pattern.Variable? state = source as Erlang.Pattern.Variable;
            if (source is AliasPattern alias)
            {
                if (!TryReadPatternAlias(alias, out state, out var shape) || shape is not MapPattern { Fields.Count: > 0 } map)
                {
                    return null;
                }
                foreach (var field in map.Fields)
                {
                    if (field.Key is not Expr.Literal { Value: Atom key } || !fields.TryAdd(key, new(key, field.Value)))
                    {
                        return null;
                    }
                }
            }
            var names = new HashSet<string>(StringComparer.Ordinal);
            if (state is null || IsWildcard(state) || !Add(state) || !Add(selector) || !Add(payload)
                || !fields.Values.All(field => Add(field.Value)))
            {
                return null;
            }

            return new(
                record,
                selector,
                payload,
                state,
                fields.Values.ToArray(),
                clause.Guard,
                clause.Body,
                names
            );

            bool Add(Erlang.Pattern pattern) => pattern switch
            {
                Erlang.Pattern.Literal => true,
                Erlang.Pattern.Variable variable => IsWildcard(variable) || names.Add(variable.Name),
                Erlang.Pattern.Tuple tuple => tuple.Items.All(Add),
                _ => false
            };
        }

        private sealed record EventColumnWrite(Atom Key, Expr Value, Expr.Call Call);

        private static EventColumnWrite? ReadEventColumnWrite(Expr item, Erlang.Pattern.Variable original) =>
            item is Expr.Call
            {
                Module: MapModuleNames.Module, Function: MapModuleNames.Put, DynamicRemote: false,
                Arguments: [Expr.Literal { Value: Atom key }, var value, Expr.Variable source]
            } call && source.Name == original.Name
                ? new(key, value, call) : null;

        private sealed record EventLog(Expr.Call Call, Term Text);

        private EventLog? ReadEventLog(Expr item, Erlang.Pattern.Variable device, params Erlang.Pattern.Variable[] values) =>
            item is Expr.Call { Arguments: [Expr.Variable target, Expr.Literal text, Expr.List { Tail: null } args] } call
                && target.Name == device.Name && !IsWildcard(device) && values.All(v => !IsWildcard(v))
                && MatchesVariables(args.Items, values) && TryResolveOrdinaryCallTarget(call, out _)
                ? new(call, text.Value) : null;

        private void EmitColumnRead(
            EventMapRow row,
            int register,
            int miss,
            int? nonMap = null
        )
        {
            EmitMapTest(1, nonMap ?? miss);
            EmitKnownMapFields(
                XRegisterTag,
                1,
                miss,
                row.Fields.Select((field, i) => (field.Key, XRegisterTag, register + i)).ToArray()
            );
        }

        private void EmitColumnWrite(
            int sourceTag,
            int register,
            int live,
            params (Atom Key, Action Value)[] writes
        )
        {
            owner.Op(PutMapAssoc, LabelTag, 0);
            owner.Operand(sourceTag, register);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(BeamWire.UnsignedTag, live);
            owner.instructions.WriteByte(ExtendedListOperand);
            owner.Operand(BeamWire.UnsignedTag, 2 * writes.Length);
            foreach (var field in writes)
            {
                owner.LiteralOperand(field.Key);
                field.Value();
            }
        }

        private void EmitProjectedReturn(Term prefix, int frame, int? saved = null)
        {
            EmitOwnedRecordHeap(3, saved.HasValue ? 0 : 1);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(prefix);
            owner.Operand(saved.HasValue ? YRegisterTag : XRegisterTag, saved ?? 0);
            owner.EmitFrameReturn(frame);
        }

        private Action? PlanSingleEventWrite(EventMapRow row, int? fallback = null)
        {
            if (row is not { Fields: [], Guard: null, Body: Expr.Tuple { Items: [Expr.Literal prefix, var item] } }
                || ReadEventColumnWrite(item, row.State) is not { Value: Expr.Variable variable } update)
            {
                return null;
            }

            if (!fallback.HasValue && row.Data is Erlang.Pattern.Variable field && !IsWildcard(field) && field.Name == variable.Name)
            {
                return () =>
                {
                    EmitFrameAllocation(4, 0);
                    owner.MoveRegister(
                        XRegisterTag,
                        1,
                        XRegisterTag,
                        2
                    );
                    owner.MoveRegister(
                        XRegisterTag,
                        3,
                        XRegisterTag,
                        1
                    );
                    owner.EmitConstant(update.Key, 0);
                    EmitBranchCall(update.Call, location);
                    EmitProjectedReturn(prefix.Value, 0);
                };
            }
            if (fallback is not int miss || row.Data is not Erlang.Pattern.Tuple
                {
                    Items: [Erlang.Pattern.Variable,
                    Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom key }, Erlang.Pattern.Variable data, var any] }]
                }
                || IsWildcard(data) || data.Name != variable.Name || !IsWildcard(any))
            {
                return null;
            }

            return () =>
            {
                owner.EmitRecordTest(
                    miss,
                    XRegisterTag,
                    5,
                    key,
                    3
                );
                EmitFrameAllocation(6, 0);
                owner.EmitTuplePart(5, 1, 0);
                owner.MoveRegister(
                    XRegisterTag,
                    1,
                    XRegisterTag,
                    2
                );
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    1
                );
                owner.EmitConstant(update.Key, 0);
                EmitBranchCall(update.Call, location);
                EmitProjectedReturn(prefix.Value, 0);
            };
        }

        private Action? PlanEventMapFallback(EventMapRow row, int failure)
        {
            if (row is not
                {
                    Guard: null, Selector: Erlang.Pattern.Variable selector, Data: Erlang.Pattern.Variable data,
                    Fields: [{ Value: Erlang.Pattern.Variable device }], Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match { Pattern: Erlang.Pattern.Variable list, Value: var values },
                        Expr.Case
                        {
                            Value: Expr.Call { Module: ListModuleNames.Module, Function: ListModuleNames.Member, DynamicRemote: false } member,
                            Clauses: [{ Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.False } }], Body: var effect },
                            { Guard: null, Patterns: [var any], Body: Expr.Literal }]
                        }, var result]
                    }
                }
                || !row.Fresh(list) || !MatchesVariables(member.Arguments, selector, list) || !TryFoldSourceConstant(values, out var items)
                || !IsWildcard(any) || ReadEventLog(
                    effect,
                    device,
                    selector,
                    data
                ) is not { } call
                || ReadStateEventResult(result, row.State) is not { } key)
            {
                return null;
            }

            return () =>
            {
                int skipped = Label();
                EmitColumnRead(row, 4, failure);
                EmitFrameAllocation(5, 4);
                SaveOutgoingX(4, 0);
                SaveOutgoingX(2, 1);
                SaveOutgoingX(3, 2);
                SaveOutgoingX(1, 3);
                owner.EmitConstant(items, 1);
                owner.MoveToX0(XRegisterTag, 2);
                var at = EmitBranchCall(member, location);
                owner.Op(ExactNotEqualTest, LabelTag, skipped);
                owner.Operand(XRegisterTag, 0);
                owner.LiteralOperand(Term.A(ErlangBooleanAtoms.True));
                EmitOwnedRecordHeap(2 * ConsHeapWords, 0);
                EmitBranchCons(() => owner.Operand(YRegisterTag, 2), null, 0);
                EmitBranchCons(() => owner.Operand(YRegisterTag, 1), 0, 2);
                owner.EmitConstant(call.Text, 1);
                ReloadOutgoingY(0, 0);
                owner.EmitSlotKills([0, 1, 2]);
                EmitBranchCall(call.Call, at);
                Mark(skipped);
                EmitProjectedReturn(key, 4, 3);
            };
        }

        private Action? PlanProjectedPair(EventMapRow[] rows, int alternate, int scalar)
        {
            if (rows is not [
                {
                    Data: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable first, Erlang.Pattern.Literal { Value: Atom key }] },
                    Guard: null, Fields: [{ Value: Erlang.Pattern.Variable device }, { Value: Erlang.Pattern.Variable saved }],
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable selected, Value: Expr.Case
                            {
                                Value: Expr.Variable subject, Clauses: [
                                { Guard: null, Patterns: [Erlang.Pattern.Literal special], Body: Expr.Literal replacement },
                                { Guard: null, Patterns: [var any], Body: Expr.Sequence { Items: [var report, Expr.Variable same] } }]
                            }
                        },
                            Expr.Match { Pattern: Erlang.Pattern.Variable temp, Value: var edit },
                            Expr.Match { Pattern: Erlang.Pattern.Variable result, Value: var next }, var returned]
                    }
                } a,
                {
                    Data: Erlang.Pattern.Tuple
                    {
                        Items: [Erlang.Pattern.Variable x, Erlang.Pattern.Tuple
                        {
                            Items: [
                            Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable y, var skipped]
                        }]
                    },
                    Fields: [{ Value: Erlang.Pattern.Variable target }, { Value: Erlang.Pattern.Literal expected }],
                    Guard: Expr.Binary { Operator: ErlangOperators.ExactNotEqual, Left: Expr.Variable checkedX, Right: Expr.Literal excluded },
                    Body: Expr.Sequence
                    {
                        Items: [var notify, Expr.Match { Pattern: Erlang.Pattern.Variable middle, Value: var change },
                            Expr.Tuple { Items: [Expr.Literal secondKey, var following] }]
                    }
                } b,
                {
                    Data: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable left, Erlang.Pattern.Variable right] },
                    Fields: [{ Value: Erlang.Pattern.Variable sink }, { Value: Erlang.Pattern.Literal flag }],
                    Guard: Expr.Binary
                    {
                        Operator: ErlangOperators.AndAlso, Left: Expr.Call { Function: AutoImportNames.IsAtom } guard,
                        Right: Expr.Binary { Operator: ErlangOperators.ExactNotEqual, Left: Expr.Variable check, Right: Expr.Literal skip }
                    },
                    Body: Expr.Sequence { Items: [var observe, Expr.Tuple { Items: [Expr.Literal thirdKey, var final] }] }
                } c,
                    var d]
                || !IsWildcard(any) || !IsWildcard(skipped) || !a.Fresh(selected, temp, result) || !b.Fresh(middle)
                || !owner.ResolvesErlangBif(guard) || !MatchesVariables(guard.Arguments, right) || check.Name != right.Name || IsWildcard(right)
                || subject.Name != first.Name || same.Name != first.Name || checkedX.Name != x.Name
                || ReadEventLog(report, device, first) is not { } l1 || ReadEventLog(notify, target, x) is not { } l2
                || ReadEventLog(observe, sink, left) is not { } l3 || ReadStateEventResult(returned, result) is not { } firstKey
                || ReadEventColumnWrite(edit, a.State) is not { Value: Expr.Variable av } aw || av.Name != selected.Name
                || ReadEventColumnWrite(next, temp) is not { Value: Expr.Variable ak } ax || ak.Name != saved.Name || IsWildcard(saved)
                || ReadEventColumnWrite(change, b.State) is not { Value: Expr.Variable bv } bw || bv.Name != x.Name
                || ReadEventColumnWrite(following, middle) is not { Value: Expr.Variable bk } bx || bk.Name != y.Name || IsWildcard(y)
                || ReadEventColumnWrite(final, c.State) is not { Value: Expr.Variable cv } cw || cv.Name != left.Name
                || PlanSingleEventWrite(d, alternate) is not { } leaf || aw.Key.Equals(ax.Key) || bw.Key.Equals(bx.Key))
            {
                return null;
            }

            return () =>
            {
                int plain = Label();
                int emit = Label();
                int merge = Label();
                int general = Label();
                int nested = Label();
                owner.Op(IsTuple, LabelTag, scalar);
                owner.Operand(XRegisterTag, 3);
                owner.Op(TestArity, LabelTag, alternate);
                owner.Operand(XRegisterTag, 3);
                owner.Operand(BeamWire.UnsignedTag, 2);
                owner.EmitTuplePart(3, 0, 4);
                owner.EmitTuplePart(3, 1, 5);
                owner.Op(IsTuple, LabelTag, plain);
                owner.Operand(XRegisterTag, 5);
                EmitTypedEventTag(tag, 3, general);
                EmitColumnRead(
                    b,
                    6,
                    general,
                    nested
                );
                MatchFlag(7, expected.Value, general);
                owner.Op(ExactNotEqualTest, LabelTag, general);
                owner.Operand(XRegisterTag, 4);
                owner.LiteralOperand(excluded.Value);
                EmitFrameAllocation(7, 3, ConsHeapWords);
                SaveOutgoingX(4, 0);
                SaveOutgoingX(5, 1);
                SaveOutgoingX(1, 2);
                Log(l2, XRegisterTag, 4);
                owner.EmitTuplePart(
                    1,
                    1,
                    0,
                    YRegisterTag
                );
                EmitColumnWrite(
                    YRegisterTag,
                    2,
                    1,
                    (bw.Key, () => owner.Operand(YRegisterTag, 0)),
                    (bx.Key, () => owner.Operand(XRegisterTag, 0))
                );
                EmitProjectedReturn(secondKey.Value, 3);
                Mark(plain);
                owner.EmitAtomTest(5, key.Name, general);
                EmitColumnRead(
                    a,
                    6,
                    general,
                    nested
                );
                EmitFrameAllocation(8, 3);
                SaveOutgoingX(7, 0);
                SaveOutgoingX(4, 1);
                SaveOutgoingX(1, 2);
                MatchFlag(4, special.Value, emit);
                owner.EmitConstant(replacement.Value, 0);
                JumpTo(merge);
                Mark(emit);
                EmitOwnedRecordHeap(ConsHeapWords, 7);
                Log(l1, YRegisterTag, 1);
                ReloadOutgoingY(1, 0);
                Mark(merge);
                EmitColumnWrite(
                    YRegisterTag,
                    2,
                    1,
                    (aw.Key, () => owner.Operand(XRegisterTag, 0)),
                    (ax.Key, () => owner.Operand(YRegisterTag, 0))
                );
                EmitProjectedReturn(firstKey, 3);
                Mark(general);
                EmitColumnRead(c, 6, nested);
                MatchFlag(7, flag.Value, nested);
                owner.Op(IsAtom, LabelTag, nested);
                owner.Operand(XRegisterTag, 5);
                owner.Op(ExactNotEqualTest, LabelTag, alternate);
                owner.EmitTypedRegister(5, AtomTypeBits);
                owner.LiteralOperand(skip.Value);
                EmitFrameAllocation(7, 2, ConsHeapWords);
                SaveOutgoingX(4, 0);
                SaveOutgoingX(1, 1);
                Log(l3, XRegisterTag, 4);
                EmitColumnWrite(
                    YRegisterTag,
                    1,
                    0,
                    (cw.Key, () => owner.Operand(YRegisterTag, 0))
                );
                EmitProjectedReturn(thirdKey.Value, 2);
                Mark(nested);
                leaf();
            };

            void MatchFlag(int register, Term literal, int miss)
            {
                owner.Op(ExactEqualTest, LabelTag, miss);
                owner.Operand(XRegisterTag, register);
                owner.LiteralOperand(literal);
            }

            void Log(EventLog log, int sourceTag, int register)
            {
                EmitBranchCons(() => owner.Operand(sourceTag, register), null, 2);
                owner.EmitConstant(log.Text, 1);
                owner.MoveToX0(XRegisterTag, 6);
                EmitBranchCall(log.Call, location);
            }
        }

        private void EmitTypedEventTag(Atom key, int width, int miss)
        {
            owner.Op(IsTaggedTuple, LabelTag, miss);
            owner.EmitTypedRegister(5, TupleTypeBits);
            owner.Operand(BeamWire.UnsignedTag, width);
            owner.LiteralOperand(key);
        }
    }
}
