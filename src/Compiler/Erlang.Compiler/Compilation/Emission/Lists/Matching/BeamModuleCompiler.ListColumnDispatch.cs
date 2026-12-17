using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record ColumnListCall(Expr.Call Call, Term[] Prefix, IReadOnlyList<Expr> Values);

        private ColumnListCall? ReadColumnList(Expr body, int prefixCount, int size)
        {
            if (body is not Expr.Call call || call.Arguments.Count != prefixCount + 1
                || call.Arguments[^1] is not Expr.List { Tail: null } list || list.Items.Count != size
                || !TryResolveOrdinaryCallTarget(call, out _))
            {
                return null;
            }
            var prefix = new Term[prefixCount];
            for (int i = 0; i < prefixCount; ++i)
            {
                if (!AttributeLiteral.TryNormalizeConstant(call.Arguments[i], out var value))
                {
                    return null;
                }
                prefix[i] = value;
            }

            return new(call, prefix, list.Items);
        }

        private void EmitColumnList(ColumnListCall call, params (int Tag, int Index)[] registers)
        {
            int? tail = null;
            for (int i = registers.Length - 1; i >= 0; --i)
            {
                var source = registers[i];
                int target = i == 0 ? call.Prefix.Length : 1;
                EmitBranchCons(() => owner.Operand(source.Tag, source.Index), tail, target);
                tail = target;
            }
            for (int i = call.Prefix.Length - 1; i >= 0; --i)
            {
                owner.EmitConstant(call.Prefix[i], i);
            }
        }

        private sealed record DefaultSelection(
            Expr.Call Call,
            Atom[] Keys,
            Term Default,
            Erlang.Pattern.Variable Value,
            Expr Hit
        );

        private DefaultSelection? ReadDefaultSelection(Expr body, Erlang.Pattern.Variable input, params Erlang.Pattern.Variable[] visible)
        {
            var keys = new List<Atom>();
            if (body is not Expr.Case
                {
                    Value: Expr.Call { Arguments: [Expr.Literal, Expr.Variable source] } read,
                    Clauses: [
                    { Patterns: [Erlang.Pattern.Variable test], Guard: Expr.GuardAlternatives guard, Body: Expr.Literal fallback },
                    { Patterns: [Erlang.Pattern.Variable result], Guard: null, Body: var found }]
                }
                || input.Name != source.Name || !DistinctBindings([input, .. visible, test]) || !DistinctBindings([input, .. visible, result])
                || !TryResolveOrdinaryCallTarget(read, out _) || !ReadAtomGuardKeys(guard, test.Name, keys)
                || keys.Count < 2 || keys.Distinct().Count() != keys.Count)
            {
                return null;
            }
            keys.Sort(CompareAtoms);

            return new(
                read,
                keys.ToArray(),
                fallback.Value,
                result,
                found
            );
        }

        private void EmitDefaultSelection(
            DefaultSelection plan,
            int target,
            int otherwise,
            int done
        )
        {
            int selected = Label();
            owner.EmitMembershipSelect(0, otherwise, plan.Keys.Select(key => ((Term)key, selected)));
            Mark(selected);
            owner.EmitConstant(plan.Default, target);
            JumpTo(done);
            Mark(Label());
        }

        private sealed record SearchListColumn(
            Expr.Call Read,
            Atom Tag,
            Expr.Call Convert,
            ColumnListCall Apply
        );

        private (List<SearchListColumn> Rows, Term Default)? ReadSearchListColumns(
            Expr body,
            Erlang.Pattern.Variable input,
            Erlang.Pattern.Variable shared,
            params Erlang.Pattern.Variable[] visible
        )
        {
            var rows = new List<SearchListColumn>();
            while (body is Expr.Case
                {
                    Value: Expr.Call { Arguments: [Expr.Literal, Expr.Literal, Expr.Variable source] } read,
                    Clauses: [
                    {
                        Patterns: [Erlang.Pattern.Tuple
                        {
                            Items: [Erlang.Pattern.Literal { Value: Atom tag },
                        Erlang.Pattern.Tuple { Items: [var skip, Erlang.Pattern.Variable item] }]
                        }], Guard: null, Body: var hit
                    },
                    { Patterns: [var any], Guard: null, Body: var rest }]
                })
            {
                if (!IsWildcard(skip) || !IsWildcard(any) || !DistinctBindings([input, shared, .. visible, item]) || source.Name != input.Name
                    || ReadColumnList(hit, 1, 2) is not { Values: [Expr.Call transform, Expr.Variable same] } call
                    || !MatchesVariables(transform.Arguments, item) || same.Name != shared.Name
                    || !TryResolveOrdinaryCallTarget(read, out _) || !TryResolveOrdinaryCallTarget(transform, out _))
                {
                    return null;
                }
                rows.Add(new(
                    read,
                    tag,
                    transform,
                    call
                ));
                body = rest;
            }

            return rows.Count > 0 && body is Expr.Literal fallback ? (rows, fallback.Value) : null;
        }

        private long? ReadDeltaFloor(Expr.Call call) =>
            call is { Module: null, DynamicRemote: false, Arguments.Count: 1 } && localFunctions.TryGetValue((call.Function, 1), out var local)
                && ReadBoundedDelta(local) is { } plan ? TermOrderLowerBound(plan.Floor) : null;

        private sealed record ColumnRatio(
            Expr.Call Convert,
            Expr.Binary Product,
            Expr.Binary Divide,
            long? Minimum
        );

        private ColumnRatio? ReadColumnRatio(
            Expr body,
            Expr.Call source,
            Erlang.Pattern.Variable numerator,
            Erlang.Pattern.Variable denominator
        )
        {
            if (body is not Expr.Call
                {
                    Function: AutoImportNames.Trunc, Arguments: [
                    Expr.Binary
                    {
                        Operator: ErlangOperators.Multiply, Left: Expr.Binary
                        {
                            Operator: ErlangOperators.Divide,
                            Left: Expr.Variable first, Right: Expr.Variable second
                        } divide,
                        Right: Expr.Literal { Value: Integer scale }
                    } product]
                } conversion
                || first.Name != numerator.Name || second.Name != denominator.Name || !owner.ResolvesErlangBif(conversion)
                || !scale.TryToDouble(out _))
            {
                return null;
            }

            return new(
                conversion,
                product,
                divide,
                ReadDeltaFloor(source)
            );
        }

        private void EmitColumnRatio(ColumnRatio ratio, int slot, ref BeamSourceLocation at)
        {
            owner.EmitArithmeticLine(ratio.Divide.SourceLine, ref at);
            EmitDivisionInput(
                ratio.Divide.Left,
                0,
                () =>
            {
                if (ratio.Minimum is long minimum)
                {
                    owner.EmitTypedRegister(0, NumberTypeBits, lower: minimum);
                }
                else
                {
                    owner.Operand(XRegisterTag, 0);
                }
            }
            );
            EmitDivisionInput(ratio.Divide.Right, 1, () => owner.Operand(YRegisterTag, slot));
            owner.Op(FloatDivide, LabelTag, 0);
            EmitFloatRegister(0);
            EmitFloatRegister(1);
            EmitFloatRegister(0);
            owner.EmitArithmeticLine(ratio.Product.SourceLine, ref at);
            EmitDivisionInput(ratio.Product.Right, 1, () => owner.LiteralOperand(((Expr.Literal)ratio.Product.Right).Value));
            EmitFloatArithmeticResult(FloatMultiply, 1, 1);
            EmitUnaryGc(ratio.Convert.Function, 2);
            owner.EmitTypedRegister(1, FloatTypeBits);
            owner.Operand(XRegisterTag, 1);
        }

        private sealed record ListColumnRow(
            Atom Outer,
            Atom Inner,
            Erlang.Pattern.Variable[] Fields,
            Expr Body
        );

        private static ListColumnRow? ReadListColumnRow(Clause row, Erlang.Pattern.Variable input, int count)
        {
            if (row is not
                {
                    Guard: null, Patterns: [Erlang.Pattern.Tuple
                    {
                        Items: [
                    Erlang.Pattern.Literal { Value: Atom outer }, Erlang.Pattern.Tuple
                        {
                            Items: [var skip,
                        Erlang.Pattern.List { Items: [Erlang.Pattern.Tuple fields], Tail: null }]
                        }]
                    }]
                }
                || !IsWildcard(skip) || fields.Items.Count != count + 1 || fields.Items[0] is not Erlang.Pattern.Literal { Value: Atom inner })
            {
                return null;
            }
            var tail = fields.Items.Skip(1).ToArray();

            return IndependentVariables(tail, input) && !tail.Any(IsWildcard)
                ? new(
                    outer,
                    inner,
                    tail.Cast<Erlang.Pattern.Variable>().ToArray(),
                    row.Body
                ) : null;
        }

        private static List<Expr.Binary>? ReadColumnAppend(Expr item, params Erlang.Pattern.Variable[] pieces)
        {
            var appends = new List<Expr.Binary>();
            for (int i = 0; i < pieces.Length - 1; ++i)
            {
                if (item is not Expr.Binary { Operator: ErlangOperators.Append, Left: Expr.Variable left } append || left.Name != pieces[i].Name)
                {
                    return null;
                }
                appends.Add(append);
                item = append.Right;
            }

            appends.Reverse();

            return item is Expr.Variable right && right.Name == pieces[^1].Name ? appends : null;
        }

        private void EmitListColumnTest(ListColumnRow row, int invalid)
        {
            owner.EmitTuplePart(
                2,
                0,
                2,
                YRegisterTag
            );
            owner.EmitAtomTest(2, row.Inner.Name, invalid);
            owner.EmitNilTest(XRegisterTag, 1, invalid);
        }

        private BeamSourceLocation EmitListColumnRead(Expr.Call read, BeamSourceLocation at, bool initial = false)
        {
            owner.EmitConstant(((Expr.Literal)read.Arguments[1]).Value, 1);
            owner.MoveRegister(
                initial ? XRegisterTag : YRegisterTag,
                initial ? 0 : 3,
                XRegisterTag,
                2
            );
            owner.EmitConstant(((Expr.Literal)read.Arguments[0]).Value, 0);

            return EmitBranchCall(read, at);
        }

        private void EmitSearchListColumns(List<SearchListColumn> rows, Term fallback, BeamSourceLocation at)
        {
            int join = owner.nextLabel + rows.Count;
            for (int i = 0; i < rows.Count; ++i)
            {
                int miss = Label();
                var row = rows[i];
                at = EmitListColumnRead(row.Read, at);
                if (i == 0)
                {
                    owner.Op(GetTupleElement, YRegisterTag, 2);
                    owner.Operand(BeamWire.UnsignedTag, 1);
                    owner.Operand(YRegisterTag, 1);
                }
                owner.EmitRecordTest(
                    miss,
                    XRegisterTag,
                    0,
                    row.Tag,
                    2
                );
                owner.EmitTuplePart(0, 1, 0);
                owner.EmitTupleCheck(0, 2, miss);
                owner.EmitTuplePart(0, 1, 0);
                var inner = EmitBranchCall(row.Convert, at);
                EmitOwnedRecordHeap(2 * ConsHeapWords, 1);
                EmitColumnList(row.Apply, (XRegisterTag, 0), (YRegisterTag, 1));
                EmitBranchCall(row.Apply.Call, inner);
                SaveOutgoingX(0, 0);
                JumpTo(join);
                Mark(miss);
            }
            owner.EmitConstant(fallback, 0, YRegisterTag);
            Mark(Label());
        }

        private bool TryEmitListColumnDispatch(FunctionDefinition function)
        {
            if (recursiveClosure is not null || !CanUseEntryTypeFacts() || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input], Body: Expr.Case
                    {
                        Value: Expr.Call { Arguments: [Expr.Literal, Expr.Literal, Expr.Variable source] } read, Clauses: [
                        { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom missed }], Body: Expr.Literal empty },
                            var shortClause, var longClause]
                    } choice
                }]
                || IsWildcard(input) || input.Name != source.Name || !TryResolveOrdinaryCallTarget(read, out _)
                || ReadListColumnRow(shortClause, input, 2) is not { } small || ReadListColumnRow(longClause, input, 3) is not { } large
                || !small.Outer.Equals(large.Outer) || ReadColumnList(small.Body, 2, 2) is not { } direct
                || !MatchesVariables(direct.Values, small.Fields) || large.Body is not Expr.Sequence
                {
                    Items: [
                    Expr.Match { Pattern: Erlang.Pattern.Variable a, Value: var search },
                    Expr.Match { Pattern: Erlang.Pattern.Variable b, Value: var second },
                    Expr.Match { Pattern: Erlang.Pattern.Variable value, Value: Expr.Call compute },
                    Expr.Match { Pattern: Erlang.Pattern.Variable c, Value: var third },
                    Expr.Match { Pattern: Erlang.Pattern.Variable d, Value: var optional }, var combined]
                }
                || !DistinctBindings([input, .. large.Fields, a, b, c, d, value])
                || ReadSearchListColumns(
                    search,
                    input,
                    large.Fields[0],
                    large.Fields[1],
                    large.Fields[2]
                ) is not { } chain
                || ReadColumnList(second, 1, 1) is not { } single || !MatchesVariables(single.Values, large.Fields[2])
                || !MatchesVariables(compute.Arguments, large.Fields[1]) || !TryResolveOrdinaryCallTarget(compute, out _)
                || ReadColumnList(third, 1, 2) is not { Values: [Expr.Variable same, var scaled] } pair || same.Name != value.Name
                || ReadColumnRatio(
                    scaled,
                    compute,
                    value,
                    large.Fields[0]
                ) is not { } ratio
                || ReadDefaultSelection(optional, input, [.. large.Fields, a, b, value, c]) is not { } select
                || ReadColumnList(select.Hit, 1, 1) is not { } alternate || !MatchesVariables(alternate.Values, select.Value)
                || ReadColumnList(combined, 2, 1) is not { } output || ReadColumnAppend(
                    output.Values[0],
                    a,
                    b,
                    c,
                    d
                ) is not { } appends)
            {
                return false;
            }

            int longer = Label();
            int shorter = owner.nextLabel + chain.Rows.Count + 1 + 3;
            int absent = shorter + 1;
            int invalid = absent + 1;
            EmitFrameAllocation(1, 4);
            EmitFrameInitialization(0, 3);
            SaveOutgoingX(0, 3);
            var at = EmitListColumnRead(read, location, initial: true);
            owner.Op(IsTuple, LabelTag, absent);
            owner.Operand(XRegisterTag, 0);
            owner.Op(IsTaggedTuple, LabelTag, invalid);
            owner.EmitTypedRegister(0, TupleTypeBits);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.LiteralOperand(large.Outer);
            owner.EmitTuplePart(0, 1, 1);
            owner.EmitTupleCheck(1, 2, invalid);
            owner.EmitTuplePart(1, 1, 1);
            owner.EmitNonemptyList(1, invalid);
            owner.EmitListParts(
                1,
                YRegisterTag,
                2,
                XRegisterTag,
                1
            );
            owner.EmitTupleArityDispatch(
                invalid,
                [(small.Fields.Length + 1, shorter), (large.Fields.Length + 1, longer)],
                2,
                YRegisterTag
            );

            Mark(longer);
            EmitListColumnTest(large, invalid);
            EmitSearchListColumns(chain.Rows, chain.Default, at);
            EmitOwnedRecordHeap(ConsHeapWords, 0);
            owner.EmitTuplePart(
                2,
                3,
                0,
                YRegisterTag
            );
            EmitColumnList(single, (XRegisterTag, 0));
            var here = EmitBranchCall(single.Call, at);
            owner.EmitTuplePart(
                2,
                2,
                1,
                YRegisterTag
            );
            SaveOutgoingX(0, 2);
            owner.MoveToX0(XRegisterTag, 1);
            here = EmitBranchCall(compute, here);
            EmitColumnRatio(ratio, 1, ref here);
            EmitOwnedRecordHeap(2 * ConsHeapWords, 2);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 1), null, 1);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), 1, 1);
            owner.EmitSlotKills([1]);
            owner.EmitConstant(pair.Prefix[0], 0);
            here = EmitBranchCall(pair.Call, here);
            ReloadOutgoingY(3, 1);
            SaveOutgoingX(0, 3);
            owner.EmitConstant(((Expr.Literal)select.Call.Arguments[0]).Value, 0);
            here = EmitBranchCall(select.Call, here);
            EmitDefaultSelection(
                select,
                1,
                owner.nextLabel + 1,
                owner.nextLabel + 2
            );
            EmitOwnedRecordHeap(ConsHeapWords, 1);
            EmitColumnList(alternate, (XRegisterTag, 0));
            EmitBranchCall(alternate.Call, here);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            Mark(Label());
            int[] slots = [3, 2, 0];
            for (int i = 0; i < appends.Count; ++i)
            {
                if (i > 0)
                {
                    owner.MoveRegister(
                        XRegisterTag,
                        0,
                        XRegisterTag,
                        1
                    );
                }
                ReloadOutgoingY(slots[i], 0);
                if (i == appends.Count - 1)
                {
                    EmitRangeTrim(4, 0);
                }
                else
                {
                    owner.EmitSlotKills([slots[i]]);
                }
                owner.EmitArithmeticLine(appends[i].SourceLine, ref here);
                Call(ErlangModuleNames.Module, ErlangOperators.Append, 2);
            }
            EmitOwnedRecordHeap(ConsHeapWords, 1);
            EmitColumnList(output, (XRegisterTag, 0));
            EmitBranchTail(output.Call, 0, here);

            Mark(Label());
            EmitListColumnTest(small, invalid);
            EmitOwnedRecordHeap(2 * ConsHeapWords, 0);
            owner.EmitTuplePart(
                2,
                1,
                0,
                YRegisterTag
            );
            owner.EmitTuplePart(
                2,
                2,
                1,
                YRegisterTag
            );
            EmitColumnList(direct, (XRegisterTag, 0), (XRegisterTag, 1));
            EmitBranchTail(direct.Call, 4, at);
            Mark(Label());
            owner.EmitAtomTest(0, missed.Name, invalid);
            owner.EmitConstant(empty.Value, 0);
            owner.EmitFrameReturn(4);
            Mark(Label());
            EmitCaseEnd(CaseSourceLocation(choice));

            return true;
        }
    }
}
