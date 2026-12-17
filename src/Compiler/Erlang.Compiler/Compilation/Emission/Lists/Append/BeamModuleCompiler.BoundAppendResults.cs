using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record BoundAppend(
            Expr.Binary Source,
            Term[] Prefix,
            int? Slot,
            Term? Literal
        );
        private sealed record BoundAppendResult(BoundAppend[] Pieces, Term? Last, Term[] Wrappers);

        // Fold single-assignment literals without evaluating dynamic operands.
        // Each other operand must be an already evaluated, single-use value.
        private static bool AddLiteralBindings(
            IEnumerable<Expr> items, Dictionary<string, Term> literals, HashSet<string> names
        )
        {
            foreach (var item in items)
            {
                if (item is not Expr.Match { Pattern: Erlang.Pattern.Variable key, Value: var expression }
                    || !BindOnce(names, key) || ReadSequenceConstant(expression, literals) is not { } value)
                {
                    return false;
                }

                literals.Add(key.Name, value);
            }

            return true;
        }

        private static BoundAppendResult? ReadBoundAppend(
            Expr expression,
            Dictionary<string, Term> literals,
            Dictionary<string, int> slots,
            string? current = null
        )
        {
            var wrappers = new List<Term>();
            while (expression is Expr.Tuple { Items: [var tag, var inner] }
                && ReadSequenceConstant(tag, literals) is { } literal)
            {
                wrappers.Add(literal);
                expression = inner;
            }

            var pieces = new List<BoundAppend>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            while (expression is Expr.Binary { Operator: ErlangOperators.Append } join)
            {
                expression = join.Right;
                if (ReadSequenceConstant(join.Left, literals) is { } constant)
                {
                    pieces.Add(new(
                        join,
                        [],
                        null,
                        constant
                    ));
                    continue;
                }

                var prefix = new List<Term>();
                Expr operand = join.Left;
                if (operand is Expr.List { Tail: { } tail } list)
                {
                    foreach (var item in list.Items)
                    {
                        if (ReadSequenceConstant(item, literals) is not { } value)
                        {
                            return null;
                        }

                        prefix.Add(value);
                    }

                    operand = tail;
                }

                if (operand is not Expr.Variable source || !seen.Add(source.Name))
                {
                    return null;
                }

                if (source.Name == current)
                {
                    pieces.Add(new(
                        join,
                        prefix.ToArray(),
                        null,
                        null
                    ));
                }
                else if (slots.TryGetValue(source.Name, out int slot))
                {
                    pieces.Add(new(
                        join,
                        prefix.ToArray(),
                        slot,
                        null
                    ));
                }
                else
                {
                    return null;
                }
            }

            if (pieces.Count == 0 || pieces.SkipLast(1).Any(p => p.Slot is null && p.Literal is null))
            {
                return null;
            }

            Term? last = ReadSequenceConstant(expression, literals);
            if (last is null && (expression is not Expr.Variable right || right.Name != current || seen.Contains(right.Name)))
            {
                return null;
            }

            return new(pieces.ToArray(), last, wrappers.ToArray());
        }

        private void EmitBoundAppend(BoundAppendResult plan, int frame, BeamSourceLocation previous)
        {
            int removed = 0;
            Term[] prefix = [];
            for (int i = plan.Pieces.Length - 1; i >= 0; i--)
            {
                var part = plan.Pieces[i];
                if (i + 1 == plan.Pieces.Length && plan.Last is { } last)
                {
                    owner.EmitConstant(last, 1);
                }
                else if (prefix.Length != 0)
                {
                    EmitAppendPrefixInX1(prefix);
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

                if (part.Literal is { } value)
                {
                    owner.EmitConstant(value, 0);
                }
                else if (part.Slot is int slot)
                {
                    ReloadOutgoingY(slot - removed, 0);
                    // Only a dead contiguous prefix can be trimmed. A dead slot
                    // above a live predecessor must be cleared in place.
                    int next = plan.Pieces.Take(i).Min(piece => piece.Slot) ?? frame;
                    if (next > slot)
                    {
                        EmitRangeTrim(next - removed, frame - next);
                        removed = next;
                    }

                    if (slot >= removed)
                    {
                        EmitFrameInitialization(slot - removed, slot - removed + 1);
                    }
                }

                owner.EmitArithmeticLine(part.Source.SourceLine, ref previous);
                EmitAppend();
                prefix = part.Prefix;
            }

            int words = prefix.Length * ConsHeapWords + plan.Wrappers.Length * 3;
            if (words != 0)
            {
                EmitOwnedRecordHeap(words, 1);
            }

            foreach (var item in prefix.Reverse())
            {
                EmitBranchCons(() => owner.LiteralOperand(item), 0, 0);
            }

            foreach (var tag in plan.Wrappers.Reverse())
            {
                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.LiteralOperand(tag);
                owner.Operand(XRegisterTag, 0);
            }

            owner.EmitFrameReturn(frame - removed);
        }

        private Action? ReadBoundAppendSequence(Expr expression)
        {
            if (expression is not Expr.Sequence { Items: [_, .., var result] } sequence)
            {
                return null;
            }

            var names = new HashSet<string>(StringComparer.Ordinal);
            var literals = new Dictionary<string, Term>(StringComparer.Ordinal);
            var calls = new List<(string Name, EntryCall Entry)>();
            foreach (var step in sequence.Items.SkipLast(1))
            {
                if (step is Expr.Match { Pattern: Erlang.Pattern.Variable input, Value: Expr.Call query }
                    && ReadEntryCall(query, []) is { } prepared && BindOnce(names, input))
                {
                    calls.Add((input.Name, prepared));
                }
                else if (!AddLiteralBindings([step], literals, names))
                {
                    return null;
                }
            }

            if (calls.Count is 0 or > BeamWire.MaximumArity)
            {
                return null;
            }

            int frame = calls.Count - 1;
            var slots = calls.Take(frame).Select((pair, i) => (pair.Name, Slot: frame - 1 - i))
                .ToDictionary(pair => pair.Name, pair => pair.Slot, StringComparer.Ordinal);
            if (ReadBoundAppend(
                result,
                literals,
                slots,
                calls[^1].Name
            ) is not { } plan)
            {
                return null;
            }

            return () =>
            {
                EmitFrameAllocation(0, frame);
                EmitFrameInitialization(0, frame);
                var at = location;
                for (int i = 0; i < calls.Count; i++)
                {
                    var call = calls[i].Entry;
                    EmitEntryCall(call, at);
                    at = CallLocation(call.Call, at);
                    if (i < frame)
                    {
                        SaveOutgoingX(0, frame - 1 - i);
                    }
                }

                EmitBoundAppend(plan, frame, at);
            };
        }

        private bool TryEmitBoundAppendResult(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [{ Guard: null, Patterns: [], Body: var expression }]
                || ReadBoundAppendSequence(expression) is not { } emit)
            {
                return false;
            }

            emit();

            return true;
        }
    }
}
