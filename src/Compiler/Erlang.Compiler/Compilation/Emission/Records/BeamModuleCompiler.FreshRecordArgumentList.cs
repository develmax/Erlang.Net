using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // A field of a newly allocated tuple is its initializing operand.
        // Forward only after verifying tag, width, index and binding identity;
        // an unrelated access must retain its badrecord branch and location.
        private bool TryEmitFreshRecordArgumentList(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Arity < 2 || function.Arity >= FirstReservedXRegister
                || function.Clauses is not
                [
                {
                    Guard: { } guard, Patterns: [Erlang.Pattern.Variable input, ..],
                    Body: Expr.Sequence
                    {
                        Items: [
                                Expr.Match { Pattern: Erlang.Pattern.Variable left, Value: Expr.Call first },
                                Expr.Match { Pattern: Erlang.Pattern.Variable right, Value: Expr.Call second },
                                Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable basis,
                            Value: Expr.RecordConstruction { Wildcard: null } create
                        },
                                Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable outgoing,
                            Value: Expr.List { Items: [_, .., Expr.Variable last], Tail: null } list
                        },
                                Expr.Call tail
                            ]
                    }
                } row
                ]
                || row.Patterns.Any(p => p is not Erlang.Pattern.Variable)
                || !DistinctBindings([.. row.Patterns.Cast<Erlang.Pattern.Variable>(), left, right, basis, outgoing])
                || !IsDirectStateBif(guard, AutoImportNames.IsList, input.Name) || last.Name != basis.Name)
            {
                return false;
            }

            string[] names = row.Patterns.Cast<Erlang.Pattern.Variable>().Select(p => p.Name).ToArray();
            if (ReadEntryCall(first, names) is not { Moves.Count: 0, Constants.Count: 0 } start
                || second.Arguments is not [Expr.Variable parameter, ..] || parameter.Name != names[^1]
                || second.Arguments.Skip(1).Any(item => item is Expr.Variable)
                || ReadEntryCall(second, [parameter.Name]) is not { } prepare)
            {
                return false;
            }

            // The last input and the first result have disjoint lifetimes.
            // Swapping allows the second producer to reuse its original slot.
            string[] saved = [left.Name, .. names.Skip(1).SkipLast(1).Reverse()];
            int destination = Array.FindIndex(tail.Arguments.ToArray(),
                arg => arg is Expr.Variable variable && variable.Name == outgoing.Name);
            if (destination < 1 || ReadEntryCall(
                tail,
                [],
                saved,
                preparedOperand: destination
            ) is not { } exit)
            {
                return false;
            }

            var fields = RecordExpressions.Create(create).Items;
            var contents = new List<Action>();
            foreach (var field in fields)
            {
                if (ReadOperand(field) is not { } operand)
                {
                    return false;
                }

                contents.Add(operand);
            }

            var items = new List<(Action Write, bool UsesResult)>();
            foreach (var item in list.Items.SkipLast(1))
            {
                var value = item;
                if (item is Expr.RecordAccess access)
                {
                    if (access.Value is not Expr.Variable source || source.Name != basis.Name
                        || access.Name != create.Definition.Name || access.Arity != fields.Count
                        || access.Index < 1 || access.Index >= fields.Count)
                    {
                        return false;
                    }

                    value = fields[access.Index];
                }

                if (ReadOperand(value) is not { } operand)
                {
                    return false;
                }

                items.Add((operand, value is Expr.Variable v && v.Name == right.Name));
            }

            int failure = owner.nextLabel - 2;
            owner.Op(IsList, LabelTag, failure);
            owner.Operand(XRegisterTag, 0);
            EmitFrameAllocation(function.Arity, saved.Length);
            for (int slot = 0; slot < saved.Length; slot++)
            {
                SaveOutgoingX(saved.Length - slot, slot);
            }
            EmitEntryCall(start);
            var at = CallLocation(first, location);
            owner.Op(Swap, YRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            EmitEntryCall(prepare, at);
            at = CallLocation(second, at);

            EmitOwnedRecordHeap(fields.Count + 1 + list.Items.Count * ConsHeapWords, 1);
            owner.EmitTupleHeader(XRegisterTag, fields.Count, 1);
            foreach (var write in contents)
            {
                write();
            }

            // X1 initially owns the fresh record. Preserve X0 exactly until
            // the last use of the producer, then coalesce it with the cons.
            EmitBranchCons(() => owner.Operand(XRegisterTag, 1), null, 1);
            int previous = 1;
            int lastUse = items.FindIndex(item => item.UsesResult);
            for (int index = items.Count - 1; index >= 0; index--)
            {
                int output = index == 0 ? destination : lastUse >= index ? 0 : 1;
                EmitBranchCons(items[index].Write, previous, output);
                previous = output;
            }
            owner.EmitOrderedTailMoves(exit.Moves, exit.Constants, exit.SavedInputs);
            EmitPreparedFrameTail(exit, at, saved.Length);

            return true;

            Action? ReadOperand(Expr expression)
            {
                if (expression is Expr.Variable variable)
                {
                    if (variable.Name == right.Name)
                    {
                        return () => owner.Operand(XRegisterTag, 0);
                    }

                    int slot = Array.IndexOf(saved, variable.Name);

                    return slot < 0 ? null : () => owner.Operand(YRegisterTag, slot);
                }

                return AttributeLiteral.TryNormalizeConstant(expression, out var constant)
                    ? () => owner.LiteralOperand(constant) : null;
            }
        }
    }
}
