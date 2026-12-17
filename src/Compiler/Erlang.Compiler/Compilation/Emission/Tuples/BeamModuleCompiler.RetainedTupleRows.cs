using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record RetainedTupleRow(
            int Selector,
            Term? Equal,
            int Width,
            Expr.Call? Prepare,
            Term? Input,
            Expr.Call Start,
            Expr.Call[] Middle,
            Expr.Call Data,
            Expr.Call End,
            RetainedConsPlan List
        );

        private RetainedTupleRow? ReadRetainedTupleRow(Clause clause)
        {
            if (clause is not
                {
                    Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [var key, Erlang.Pattern.Variable data, var extra] }],
                    Body: Expr.Sequence
                    {
                        Items: [..,
                        Expr.Match { Pattern: Erlang.Pattern.Variable retained, Value: Expr.Call { Arguments: [var input] } start },
                        Expr.List { Tail: null } list]
                    } sequence
                }
                || !TryResolveOrdinaryCallTarget(start, out var startModule))
            {
                return null;
            }

            Expr.Call? prepare = null;
            Term? fixedValue = null;
            Erlang.Pattern.Variable[] fields = [];
            Term? equal = null;
            int selector;
            var names = new HashSet<string>(StringComparer.Ordinal);
            if (!BindOnce(names, data, retained))
            {
                return null;
            }

            if (key is Erlang.Pattern.Literal literal && extra is Erlang.Pattern.Variable additional
                && sequence.Items is [Expr.Match { Pattern: Erlang.Pattern.Variable converted, Value: Expr.Call init }, _, _])
            {
                if (!BindOnce(names, additional, converted)
                    || !MatchesVariables(init.Arguments, data, additional) || !TryResolveOrdinaryCallTarget(init, out var module)
                    || !TryFoldSourceConstant(input, out fixedValue))
                {
                    return null;
                }

                data = converted;
                prepare = init with { Module = module };
                selector = 1;
                equal = literal.Value;
            }
            else if (key is Erlang.Pattern.Variable source && input is Expr.Variable value && value.Name == source.Name
                && BindOnce(names, source) && sequence.Items.Count == 2)
            {
                selector = 3;
                if (extra is Erlang.Pattern.Literal match)
                {
                    equal = match.Value;
                }
                else if (extra is Erlang.Pattern.Tuple { Items.Count: > 0 } tuple
                    && tuple.Items.Count < FirstReservedXRegister && tuple.Items.Count <= BeamWire.MaximumArity && tuple.Items.All(item => item is Erlang.Pattern.Variable))
                {
                    fields = tuple.Items.Cast<Erlang.Pattern.Variable>().ToArray();
                    if (!BindOnce(names, fields))
                    {
                        return null;
                    }
                }
                else
                {
                    return null;
                }
            }
            else
            {
                return null;
            }

            var calls = new List<Expr.Call>();
            var positions = new List<int>();
            var heads = new List<(Term? Literal, int Tag, int Register)>();
            for (int i = 0; i < list.Items.Count; i++)
            {
                var item = list.Items[i];
                if (item is Expr.Variable identifier && identifier.Name == retained.Name)
                {
                    heads.Add((null, YRegisterTag, 1));
                }
                else if (item is Expr.Call call && TryResolveOrdinaryCallTarget(call, out var target))
                {
                    calls.Add(call with { Module = target });
                    positions.Add(i);
                    heads.Add(default);
                }
                else if (TryFoldSourceConstant(item, out var constant))
                {
                    heads.Add((constant, 0, 0));
                }
                else
                {
                    return null;
                }
            }

            if (calls.Count < 2 || !MatchesVariables(calls[^1].Arguments, retained)
                || !MatchesVariables(calls[^2].Arguments, data))
            {
                return null;
            }

            var middle = calls.SkipLast(2).ToArray();
            if (fields.Length == 0 && middle.Length != 0 || fields.Length > 0 &&
                (middle.Length != 2 || middle[0].Arguments.Count != 0 || !MatchesVariables(middle[1].Arguments, fields)))
            {
                return null;
            }

            // The envelope occupies Y1 until the last call; the data call
            // returns to Y0. Optional interior calls recycle the projected
            // tuple and the saved data slots. Only the final result uses X0.
            for (int i = 0; i < middle.Length; i++)
            {
                heads[positions[i]] = (null, YRegisterTag, middle.Length + 1 - i);
            }

            heads[positions[^2]] = (null, YRegisterTag, 0);
            heads[positions[^1]] = (null, XRegisterTag, 0);
            int length = heads.FindLastIndex(head => head.Literal is null) + 1;
            if (!TryFoldSourceConstant(list with { Items = list.Items.Skip(length).ToArray() }, out var tail))
            {
                return null;
            }

            var retainedList = new RetainedConsPlan(heads.Take(length).ToArray(), tail, positions[^1]);

            return new(
                selector,
                equal,
                fields.Length,
                prepare,
                fixedValue,
                start with { Module = startModule },
                middle,
                calls[^2],
                calls[^1],
                retainedList
            );
        }

        private bool TryEmitRetainedTupleRows(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Arity != 1 || function.Clauses.Count < 2)
            {
                return false;
            }

            var rows = new List<RetainedTupleRow>();
            foreach (var clause in function.Clauses)
            {
                if (ReadRetainedTupleRow(clause) is not { } row)
                {
                    return false;
                }

                rows.Add(row);
            }

            int failure = owner.nextLabel - 2;
            owner.EmitTupleCheck(0, 3, failure);
            for (int i = 0; i < 3; i++)
            {
                owner.EmitTuplePart(0, i, i + 1);
            }

            for (int index = 0; index < rows.Count; index++)
            {
                var row = rows[index];
                int next = index + 1 < rows.Count ? Label() : failure;
                if (row.Equal is { } test)
                {
                    owner.Op(ExactEqualTest, LabelTag, next);
                    owner.Operand(XRegisterTag, row.Selector);
                    owner.LiteralOperand(test);
                }
                else
                {
                    owner.EmitTupleCheck(row.Selector, row.Width, next);
                }

                var at = location;
                int frame = 2 + row.Middle.Length;
                int savedData = row.Width == 0 ? 1 : 2;
                if (row.Prepare is { } prepare)
                {
                    EmitFrameAllocation(4, frame);
                    EmitFrameInitialization(0, frame);
                    owner.MoveRegister(
                        XRegisterTag,
                        3,
                        XRegisterTag,
                        1
                    );
                    owner.MoveToX0(XRegisterTag, 2);
                    at = EmitBranchCall(prepare, at);
                    SaveOutgoingX(0, 1);
                    owner.EmitConstant(row.Input!, 0);
                }
                else
                {
                    EmitFrameAllocation(row.Width == 0 ? 3 : 4, frame);
                    EmitFrameInitialization(0, savedData);
                    SaveOutgoingX(2, savedData);
                    if (row.Width > 0)
                    {
                        SaveOutgoingX(3, frame - 1);
                    }

                    owner.MoveToX0(XRegisterTag, 1);
                }

                at = EmitBranchCall(row.Start, at);
                if (row.Width > 0)
                {
                    SaveOutgoingX(0, 1);
                    at = EmitBranchCall(row.Middle[0], at);
                    for (int j = 0; j < row.Width; j++)
                    {
                        EmitSavedRecordField(frame - 1, j, j + 1);
                    }

                    SaveOutgoingX(0, frame - 1);
                    for (int j = 0; j < row.Width; j++)
                    {
                        owner.MoveRegister(
                            XRegisterTag,
                            j + 1,
                            XRegisterTag,
                            j
                        );
                    }

                    at = EmitBranchCall(row.Middle[1], at);
                }

                owner.Op(Swap, YRegisterTag, savedData);
                owner.Operand(XRegisterTag, 0);
                at = EmitBranchCall(row.Data, at);
                SaveOutgoingX(0, 0);
                ReloadOutgoingY(1, 0);
                EmitBranchCall(row.End, at);
                EmitOwnedRecordHeap(ConsHeapWords * row.List.Heads.Length, 1);
                EmitRetainedCons(row.List);
                owner.EmitFrameReturn(frame);
                if (next != failure)
                {
                    Mark(next);
                }
            }

            return true;
        }
    }
}
