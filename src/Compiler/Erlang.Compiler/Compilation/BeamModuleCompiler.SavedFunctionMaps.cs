using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record SavedFunctionMap(
            Dictionary<Atom, Term?> Fields,
            Expr.FunctionReference Reference,
            int Entry,
            int Words,
            List<(bool Tuple, Term?[] Fields)> Steps
        );

        private SavedFunctionMap? ReadSavedFunctionMap(Expr item)
        {
            if (item is not Expr.Map { Base: null } map)
            {
                return null;
            }

            var fields = new Dictionary<Atom, Term?>();
            SavedFunctionMap? plan = null;
            foreach (var field in map.Fields)
            {
                if (field is not { Exact: false, Key: Expr.Literal { Value: Atom key } } || !fields.TryAdd(key, null))
                {
                    return null;
                }

                if (TryFoldSourceConstant(field.Value, out var constant))
                {
                    fields[key] = constant;
                }
                else if (plan is null && ReadFunctionContainer(field.Value) is { } container
                    && LocalFunctionEntries.Walk(field.Value).OfType<Expr.FunctionReference>().ToArray() is [var reference]
                    && entries.TryGetValue((reference.Name, reference.Arity), out int entry))
                {
                    plan = new(
                        fields,
                        reference,
                        entry,
                        container.Words,
                        container.Steps
                    );
                }
                else
                {
                    return null;
                }
            }

            return plan;
        }

        // Map construction can collect. Keep the completed maps on the stack,
        // but sink pure cons cells past the calls producing their sibling list.
        private bool TryEmitSavedFunctionMaps(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Guard: null, Patterns: [], Body: Expr.Map
                    {
                        Base: null, Fields: [
                        { Exact: false, Key: Expr.Literal { Value: Atom first }, Value: Expr.List { Tail: null } rows },
                        { Exact: false, Key: Expr.Literal { Value: Atom second }, Value: Expr.List { Tail: null, Items: [.., var expression] } other }
                    ]
                    }
                }]
                || first.Equals(second))
            {
                return false;
            }

            var maps = new List<SavedFunctionMap>();
            var values = new List<(Term? Literal, int Dynamic)>();
            int cells = 0;
            foreach (var item in rows.Items)
            {
                if (TryFoldSourceConstant(item, out var literal))
                {
                    values.Add((literal, -1));
                }
                else if (ReadSavedFunctionMap(item) is { } plan)
                {
                    values.Add((null, maps.Count));
                    maps.Add(plan);
                    cells = values.Count;
                }
                else
                {
                    return false;
                }
            }

            if (maps.Count == 0)
            {
                return false;
            }

            var before = new List<Term>();
            foreach (var item in other.Items.SkipLast(1))
            {
                if (!TryFoldSourceConstant(item, out var literal))
                {
                    return false;
                }
                before.Add(literal);
            }

            var calls = new List<Expr.Call>();
            var pieces = new List<(Expr.Call Append, Term? Constant, Term[] Prefix, int Dynamic)>();
            while (expression is Expr.Binary { Operator: ErlangOperators.Append } append)
            {
                if (append.Left is Expr.Call { Arguments.Count: 0 } call && BindColumnCall(ref call))
                {
                    pieces.Add((FoldAppendCall(append), null, [], calls.Count));
                    calls.Add(call);
                }
                else if (TryFoldSourceConstant(append.Left, out var constant))
                {
                    pieces.Add((FoldAppendCall(append), constant, ReadFoldedListMapperPrefix(append.Left), -1));
                }
                else
                {
                    return false;
                }

                expression = append.Right;
            }

            if (calls.Count < 2 || pieces[^1].Constant is not null || !TryFoldSourceConstant(expression, out var suffix))
            {
                return false;
            }

            int temporary = calls.Count - 1;
            int frame = maps.Count + temporary;
            for (int i = 0; i < maps.Count; i++)
            {
                var plan = maps[i];
                if (i == 0)
                {
                    owner.Op(AllocateHeap, BeamWire.UnsignedTag, frame);
                    owner.EmitClosureHeap(plan.Words, 0, 1);
                    EmitFrameInitialization(0, frame);
                }
                else
                {
                    owner.EmitClosureAllocation(plan.Words, 0, 1);
                }
                owner.EmitDeclaredFunctionReference(plan.Reference, plan.Entry, 0);
                owner.EmitFunctionContainer(plan.Steps, 0);
                EmitNewColumnMap(
                    YRegisterTag,
                    frame - i - 1,
                    1,
                    plan.Fields.Select(field =>
                    (field.Key, field.Value, 0))
                );
            }

            var at = location;
            for (int i = 0; i < calls.Count; i++)
            {
                at = EmitBranchCall(calls[i], at);
                if (i < temporary)
                {
                    SaveOutgoingX(0, temporary - i - 1);
                }
            }

            owner.EmitConstant(suffix, 1);
            at = EmitBranchCall(pieces[^1].Append, at);
            for (int i = pieces.Count - 2; i >= 0; i--)
            {
                var part = pieces[i];
                if (part.Prefix.Length > 0)
                {
                    bool toArgument = i > 0 && pieces[i - 1].Constant is null;
                    EmitOwnedRecordHeap(part.Prefix.Length * ConsHeapWords, 1);
                    for (int j = part.Prefix.Length - 1; j >= 0; j--)
                    {
                        EmitBranchCons(() => owner.LiteralOperand(part.Prefix[j]), 0, j == 0 && toArgument ? 1 : 0);
                    }
                    if (!toArgument)
                    {
                        continue;
                    }

                    part = pieces[--i];
                }
                else
                {
                    owner.MoveRegister(
                        XRegisterTag,
                        0,
                        XRegisterTag,
                        1
                    );
                }

                if (part.Constant is { } literal)
                {
                    owner.EmitConstant(literal, 0);
                }
                else
                {
                    ReloadOutgoingY(temporary - part.Dynamic - 1, 0);
                    if (part.Dynamic == 0)
                    {
                        EmitRangeTrim(temporary, maps.Count);
                    }
                }
                at = EmitBranchCall(part.Append, at);
            }

            EmitOwnedRecordHeap((cells + other.Items.Count) * ConsHeapWords, 1);
            for (int i = cells - 1; i >= 0; i--)
            {
                owner.instructions.WriteByte(PutList);
                if (values[i].Literal is { } value)
                {
                    owner.LiteralOperand(value);
                }
                else
                {
                    owner.Operand(YRegisterTag, maps.Count - 1 - values[i].Dynamic);
                }
                if (i == cells - 1)
                {
                    owner.LiteralOperand(Cons.From(values.Skip(cells).Select(field => field.Literal!)));
                }
                else
                {
                    owner.Operand(XRegisterTag, 1);
                }
                owner.Operand(XRegisterTag, 1);
            }

            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 0);
            for (int i = before.Count - 1; i >= 0; i--)
            {
                EmitBranchCons(() => owner.LiteralOperand(before[i]), 0, 0);
            }

            EmitNewColumnMap(
                XRegisterTag,
                0,
                2,
                [(first, null, 1), (second, null, 0)]
            );
            owner.EmitFrameReturn(maps.Count);

            return true;
        }

        private void EmitNewColumnMap(
            int destinationTag,
            int destination,
            int live,
            IEnumerable<(Atom Key, Term? Constant, int Register)> entriesToWrite
        )
        {
            var fields = entriesToWrite.OrderBy(field => field.Key, Comparer<Atom>.Create(
                (left, right) => TermOrder.Compare(left, right, exact: true))).ToArray();
            owner.Op(PutMapAssoc, LabelTag, 0);
            owner.LiteralOperand(new MapTerm([]));
            owner.Operand(destinationTag, destination);
            owner.Operand(BeamWire.UnsignedTag, live);
            owner.instructions.WriteByte(ExtendedListOperand);
            owner.Operand(BeamWire.UnsignedTag, fields.Length * 2);
            foreach (var field in fields)
            {
                owner.LiteralOperand(field.Key);
                if (field.Constant is { } literal)
                {
                    owner.LiteralOperand(literal);
                }
                else
                {
                    owner.Operand(XRegisterTag, field.Register);
                }
            }
        }
    }
}
