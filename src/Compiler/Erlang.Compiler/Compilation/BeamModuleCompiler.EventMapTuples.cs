using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private static Erlang.Pattern.Variable[]? ReadSplitColumns(Erlang.Pattern source)
        {
            if (source is not Erlang.Pattern.Tuple
                {
                    Items: [Erlang.Pattern.Variable a, Erlang.Pattern.Variable b,
                    Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable c, Erlang.Pattern.Variable d] }]
                }
                || !DistinctBindings(
                    a,
                    b,
                    c,
                    d
                ))
            {
                return null;
            }

            return [a, b, c, d];
        }

        private void EmitSplitColumns(int source, int target, int failure)
        {
            owner.EmitTupleCheck(source, 3, failure);
            owner.EmitTuplePart(source, 2, target);
            owner.EmitTupleCheck(target, 2, failure);
        }

        private bool IsThreadedCall(Expr.Call call, params object?[] expected)
        {
            if (call.Arguments.Count != expected.Length || !TryResolveOrdinaryCallTarget(call, out _))
            {
                return false;
            }
            for (int i = 0; i < expected.Length; ++i)
            {
                bool valid = expected[i] switch
                {
                    Erlang.Pattern.Variable variable => !IsWildcard(variable) && call.Arguments[i] is Expr.Variable item && item.Name == variable.Name,
                    Term literal => call.Arguments[i] is Expr.Literal constant && constant.Value.Equals(literal),
                    null => call.Arguments[i] is Expr.Literal,
                    _ => false
                };
                if (!valid)
                {
                    return false;
                }
            }

            return true;
        }

        private void EmitDispatchKeys(
            int register,
            IEnumerable<Atom> keys,
            int pass,
            int miss
        ) =>
            owner.EmitMembershipSelect(register, miss, keys.Select(key => ((Term)key, pass)));

        private Action? PlanColumnDelta(EventMapRow row, int miss, int guarded)
        {
            var others = new List<Atom>();
            if (row is not
                {
                    Selector: Erlang.Pattern.Variable selector, Data: Erlang.Pattern.Tuple
                    {
                        Items: [
                    Erlang.Pattern.Variable source, Erlang.Pattern.Literal { Value: Atom key }, Erlang.Pattern.Variable data]
                    },
                    Fields: [{ Value: Erlang.Pattern.Variable device }, { Value: Erlang.Pattern.Variable item }, var before, var after],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match { Pattern: Erlang.Pattern.Variable temp, Value: var change },
                        Expr.Match { Pattern: Erlang.Pattern.Variable state, Value: var edit },
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable result, Value: Expr.Case
                            {
                                Value: Expr.Variable tag, Clauses: [
                                { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom choice }], Body: Expr.Call first },
                                { Guard: { } guard, Patterns: [Erlang.Pattern.Variable rest], Body: Expr.Call second }]
                            }
                        },
                        Expr.Call { Arguments: [Expr.Variable target, Expr.Literal format, Expr.List { Tail: null, Items.Count: 4 } list] } print,
                        var returned]
                    }
                }
                || !row.GuardKeys(out var keys) || !row.Fresh(
                    temp,
                    state,
                    result,
                    rest
                ) || selector.Name != tag.Name
                || !ReadAtomGuardKeys(guard, rest.Name, others) || !keys.Contains(choice) || !keys.Where(k => !k.Equals(choice)).All(others.Contains)
                || ReadSplitColumns(before.Value) is not { } x || ReadSplitColumns(after.Value) is not { } y
                || ReadEventColumnWrite(change, row.State) is not { Value: Expr.Literal a } one
                || ReadEventColumnWrite(edit, temp) is not { Value: Expr.Literal b } two || one.Key.Equals(two.Key)
                || !IsThreadedCall(
                    first,
                    source,
                    item,
                    key,
                    data,
                    null,
                    state
                ) || !IsThreadedCall(
                    second,
                    source,
                    item,
                    key,
                    null,
                    data,
                    state
                )
                || IsWildcard(device) || target.Name != device.Name || !TryResolveOrdinaryCallTarget(print, out _)
                || ReadStateEventResult(returned, result) is not { } prefix)
            {
                return null;
            }
            var differences = new List<Expr.Binary>();
            foreach (var expression in list.Items)
            {
                int i = differences.Count;
                if (expression is not Expr.Binary { Operator: ErlangOperators.Minus, Left: Expr.Variable l, Right: Expr.Variable r } difference
                    || l.Name != y[i].Name || r.Name != x[i].Name)
                {
                    return null;
                }
                differences.Add(difference);
            }

            return () =>
            {
                int pass = Label();
                int other = Label();
                int join = Label();
                owner.EmitTupleCheck(3, 3, miss);
                owner.EmitTuplePart(3, 1, 4);
                owner.EmitAtomTest(4, key.Name, miss);
                EmitColumnRead(row, 4, miss);
                EmitSplitColumns(6, 8, miss);
                EmitSplitColumns(7, 9, miss);
                EmitDispatchKeys(
                    2,
                    keys,
                    pass,
                    guarded
                );
                Mark(pass);
                EmitFrameAllocation(10, 6);
                EmitFrameInitialization(0, 1);
                SaveOutgoingX(9, 1);
                SaveOutgoingX(8, 2);
                SaveOutgoingX(4, 3);
                SaveOutgoingX(6, 4);
                SaveOutgoingX(7, 5);
                EmitColumnWrite(
                    XRegisterTag,
                    1,
                    6,
                    (one.Key, () => owner.LiteralOperand(a.Value)),
                    (two.Key, () => owner.LiteralOperand(b.Value))
                );
                owner.EmitTuplePart(3, 0, 1);
                owner.EmitTuplePart(3, 2, 3);
                owner.EmitAtomTest(
                    2,
                    choice.Name,
                    other,
                    AtomTypeBits
                );
                owner.EmitConstant(((Expr.Literal)first.Arguments[4]).Value, 4);
                Invoke(first);
                JumpTo(join);
                Mark(other);
                owner.MoveRegister(
                    XRegisterTag,
                    3,
                    XRegisterTag,
                    4
                );
                owner.EmitConstant(((Expr.Literal)second.Arguments[3]).Value, 3);
                Invoke(second);
                Mark(join);
                var at = location;
                for (int i = 0; i < differences.Count; ++i)
                {
                    owner.EmitTuplePart(
                        i < 2 ? 5 : 1,
                        i % 2,
                        i,
                        YRegisterTag
                    );
                    owner.EmitTuplePart(
                        i < 2 ? 4 : 2,
                        i % 2,
                        i + 1,
                        YRegisterTag
                    );
                    owner.EmitArithmeticLine(differences[i].SourceLine, ref at);
                    EmitCheckedArithmetic(differences[i].Operator, i + 2);
                    owner.Operand(XRegisterTag, i);
                    owner.Operand(XRegisterTag, i + 1);
                    owner.Operand(XRegisterTag, i);
                }
                EmitOwnedRecordHeap(differences.Count * ConsHeapWords, differences.Count);
                int? tail = null;
                for (int i = differences.Count - 1; i >= 0; --i)
                {
                    EmitBranchCons(() => owner.Operand(XRegisterTag, i), tail, i == 0 ? 2 : i);
                    tail = i;
                }
                owner.EmitConstant(format.Value, 1);
                ReloadOutgoingY(3, 0);
                owner.MoveRegister(
                    YRegisterTag,
                    0,
                    YRegisterTag,
                    5
                );
                EmitRangeTrim(5, 1);
                EmitBranchCall(print, at);
                EmitProjectedReturn(prefix, 1, 0);
            };

            void Invoke(Expr.Call call)
            {
                owner.EmitConstant(key, 2);
                owner.Op(Swap, XRegisterTag, 5);
                owner.Operand(XRegisterTag, 1);
                owner.Op(Swap, XRegisterTag, 0);
                owner.Operand(XRegisterTag, 5);
                EmitBranchCall(call, location);
                SaveOutgoingX(0, 0);
            }
        }

        private Action? PlanColumnTuples(EventMapRow[] rows, int miss)
        {
            if (rows is not [
                {
                    Selector: Erlang.Pattern.Literal { Value: Atom selector },
                    Data: Erlang.Pattern.Tuple
                    {
                        Items: [Erlang.Pattern.Variable first, Erlang.Pattern.Variable subject,
                            Erlang.Pattern.Literal { Value: Atom a }]
                    }, Fields: [{ Value: Erlang.Pattern.Variable value }],
                    Guard: Expr.Call { Function: AutoImportNames.IsAtom } g1, Body: Expr.Tuple { Items: [Expr.Literal k1, Expr.Call c1] }
                } x,
                {
                    Data: Erlang.Pattern.Tuple
                    {
                        Items: [Erlang.Pattern.Variable, Erlang.Pattern.Variable second,
                            Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable left, Erlang.Pattern.Variable right] }]
                    },
                    Fields: [{ Value: Erlang.Pattern.Variable arg1 }, { Value: Erlang.Pattern.Variable arg0 }],
                    Guard: Expr.Call { Function: AutoImportNames.IsAtom } g2, Body: Expr.Tuple { Items: [Expr.Literal k2, Expr.Call c2] }
                } y,
                {
                    Data: Erlang.Pattern.Tuple
                    {
                        Items: [Erlang.Pattern.Variable,
                            Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable third, var b, var c] },
                            Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable extra] }]
                    },
                    Fields: [{ Value: Erlang.Pattern.Variable argB }, { Value: Erlang.Pattern.Variable argA }],
                    Body: Expr.Tuple { Items: [Expr.Literal k3, Expr.Call c3] }
                } z,
                {
                    Data: Erlang.Pattern.Tuple
                    {
                        Items: [Erlang.Pattern.Variable,
                            Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable fourth, var d, var e] },
                            Erlang.Pattern.Literal { Value: Atom last }]
                    }, Fields: []
                } immediate,
                {
                    Data: Erlang.Pattern.Variable data, Guard: null, Fields: [{ Value: Erlang.Pattern.Variable device }],
                    Body: Expr.Sequence { Items: [var report, var result] }
                } general]
                || !rows.All(row => row.Selector is Erlang.Pattern.Literal key && key.Value.Equals(selector))
                || !IsWildcard(b) || !IsWildcard(c) || !IsWildcard(d) || !IsWildcard(e)
                || !owner.ResolvesErlangBif(g1) || !MatchesVariables(g1.Arguments, subject)
                || !owner.ResolvesErlangBif(g2) || !MatchesVariables(g2.Arguments, second)
                || !(z with { Selector = third }).GuardKeys(out var accepted)
                || !(immediate with { Selector = fourth }).GuardKeys(out var direct)
                || !IsThreadedCall(
                    c1,
                    first,
                    value,
                    subject,
                    a,
                    null,
                    x.State
                )
                || !IsThreadedCall(
                    c2,
                    arg0,
                    arg1,
                    second,
                    left,
                    right,
                    y.State
                )
                || !IsThreadedCall(
                    c3,
                    argA,
                    argB,
                    third,
                    tag,
                    extra,
                    z.State
                )
                || ReadStateEventResult(immediate.Body, immediate.State) is not { } returned
                || ReadEventLog(report, device, data) is not { } log || ReadStateEventResult(result, general.State) is not { } prefix)
            {
                return null;
            }

            return () =>
            {
                int scalar = Label();
                int nested = Label();
                int invoke = Label();
                int simple = Label();
                int finish = Label();
                int fallback = Label();
                owner.EmitAtomTest(2, selector.Name, miss);
                owner.EmitTupleCheck(3, 3, fallback);
                owner.EmitTuplePart(3, 1, 4);
                owner.EmitTuplePart(3, 2, 5);
                owner.Op(IsTuple, LabelTag, scalar);
                owner.Operand(XRegisterTag, 5);
                owner.Op(TestArity, LabelTag, nested);
                owner.Operand(XRegisterTag, 5);
                owner.Operand(BeamWire.UnsignedTag, 2);
                EmitColumnRead(y, 6, nested);
                owner.Op(IsAtom, LabelTag, nested);
                owner.Operand(XRegisterTag, 4);
                EmitFrameAllocation(8, 0);
                owner.EmitTuplePart(5, 0, 3);
                owner.EmitTuplePart(5, 1, 0);
                Invoke(c2, k2.Value);
                Mark(scalar);
                owner.EmitAtomTest(5, a.Name, nested);
                EmitColumnRead(x, 6, nested);
                owner.Op(IsAtom, LabelTag, nested);
                owner.Operand(XRegisterTag, 4);
                EmitFrameAllocation(7, 0);
                owner.EmitTuplePart(3, 0, 0);
                owner.EmitConstant(a, 3);
                owner.MoveRegister(
                    XRegisterTag,
                    4,
                    XRegisterTag,
                    2
                );
                owner.EmitConstant(((Expr.Literal)c1.Arguments[4]).Value, 4);
                owner.MoveRegister(
                    XRegisterTag,
                    1,
                    XRegisterTag,
                    5
                );
                owner.MoveRegister(
                    XRegisterTag,
                    6,
                    XRegisterTag,
                    1
                );
                EmitBranchCall(c1, location);
                EmitProjectedReturn(k1.Value, 0);
                Mark(nested);
                owner.EmitTupleCheck(4, 3, fallback);
                owner.EmitTuplePart(4, 0, 4);
                owner.Op(IsTuple, LabelTag, simple);
                owner.Operand(XRegisterTag, 5);
                EmitTypedEventTag(tag, 2, fallback);
                EmitColumnRead(
                    z,
                    6,
                    fallback,
                    miss
                );
                EmitDispatchKeys(
                    4,
                    accepted,
                    invoke,
                    fallback
                );
                Mark(invoke);
                EmitFrameAllocation(8, 0);
                owner.EmitTuplePart(5, 1, 0);
                owner.EmitConstant(tag, 3);
                Invoke(c3, k3.Value);
                Mark(simple);
                owner.EmitAtomTest(5, last.Name, fallback);
                EmitDispatchKeys(
                    4,
                    direct,
                    finish,
                    fallback
                );
                Mark(finish);
                EmitStateEventResult(returned, 1, 0);
                Mark(fallback);
                EmitColumnRead(general, 4, miss);
                EmitFrameAllocation(5, 1, ConsHeapWords);
                SaveOutgoingX(1, 0);
                EmitBranchCons(() => owner.Operand(XRegisterTag, 3), null, 2);
                owner.EmitConstant(log.Text, 1);
                owner.MoveToX0(XRegisterTag, 4);
                EmitBranchCall(log.Call, location);
                EmitProjectedReturn(prefix, 1, 0);
            };

            void Invoke(Expr.Call call, Term key)
            {
                owner.MoveRegister(
                    XRegisterTag,
                    4,
                    XRegisterTag,
                    2
                );
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    4
                );
                owner.MoveRegister(
                    XRegisterTag,
                    1,
                    XRegisterTag,
                    5
                );
                owner.MoveRegister(
                    XRegisterTag,
                    6,
                    XRegisterTag,
                    1
                );
                owner.MoveToX0(XRegisterTag, 7);
                EmitBranchCall(call, location);
                EmitProjectedReturn(key, 0);
            }
        }

        private Action? PlanGuardedTuplePair(
            EventMapRow x,
            EventMapRow y,
            Atom merged,
            int join,
            int miss
        )
        {
            if (x is not
                {
                    Fields: [], Data: Erlang.Pattern.Tuple
                    {
                        Items: [Erlang.Pattern.Variable left,
                    Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable a, Erlang.Pattern.Variable b] }, Erlang.Pattern.Variable last]
                    },
                    Body: Expr.Tuple { Items: [Expr.Literal tag, Expr.Call first] }
                }
                || y is not
                {
                    Fields: [], Data: Erlang.Pattern.Tuple
                    {
                        Items: [
                    Erlang.Pattern.Variable start, Erlang.Pattern.Variable middle, Erlang.Pattern.Variable end]
                    },
                    Body: Expr.Tuple { Items: [Expr.Literal key, Expr.Call second] }
                }
                || !x.GuardKeys(out var keys) || !y.GuardKeys(out var equivalent) || !keys.SequenceEqual(equivalent)
                || keys.Contains(merged) || !IsThreadedCall(
                    first,
                    left,
                    b,
                    a,
                    null,
                    last,
                    x.State
                )
                || !IsThreadedCall(
                    second,
                    start,
                    null,
                    middle,
                    null,
                    end,
                    y.State
                ))
            {
                return null;
            }

            return () =>
            {
                int nested = Label();
                int plain = Label();
                int direct = Label();
                int scalar = Label();
                owner.EmitTupleCheck(3, 3, scalar);
                for (int i = 0; i < 3; ++i)
                {
                    owner.EmitTuplePart(3, i, 4 + i);
                }
                owner.EmitTupleCheck(5, 2, plain);
                Select(nested);
                Mark(nested);
                EmitFrameAllocation(7, 0);
                owner.EmitTuplePart(5, 0, 2);
                owner.EmitTuplePart(5, 1, 0);
                owner.EmitConstant(((Expr.Literal)first.Arguments[3]).Value, 3);
                owner.MoveRegister(
                    XRegisterTag,
                    1,
                    XRegisterTag,
                    5
                );
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    1
                );
                CallProjected(first, tag.Value);
                Mark(plain);
                Select(direct);
                Mark(direct);
                EmitFrameAllocation(7, 0);
                owner.EmitConstant(((Expr.Literal)second.Arguments[3]).Value, 3);
                owner.MoveRegister(
                    XRegisterTag,
                    5,
                    XRegisterTag,
                    2
                );
                owner.MoveRegister(
                    XRegisterTag,
                    1,
                    XRegisterTag,
                    5
                );
                owner.EmitConstant(((Expr.Literal)second.Arguments[1]).Value, 1);
                CallProjected(second, key.Value);
                Mark(scalar);
                owner.EmitAtomTest(2, merged.Name, miss);
            };

            void Select(int label)
            {
                var table = keys.Append(merged).OrderBy(atom => atom, Comparer<Atom>.Create(CompareAtoms))
                    .Select(atom => ((Term)atom, atom.Equals(merged) ? join : label));
                owner.EmitMembershipSelect(2, miss, table);
            }

            void CallProjected(Expr.Call call, Term prefix)
            {
                owner.MoveToX0(XRegisterTag, 4);
                owner.MoveRegister(
                    XRegisterTag,
                    6,
                    XRegisterTag,
                    4
                );
                EmitBranchCall(call, location);
                EmitProjectedReturn(prefix, 0);
            }
        }
    }
}
