using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitProjectedTupleConsumers(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [{ Guard: null } row]
                || row.Patterns.Any(p => p is not Erlang.Pattern.Variable)
                || !DistinctBindings(row.Patterns.Cast<Erlang.Pattern.Variable>().ToArray()))
            {
                return false;
            }

            var parameters = row.Patterns.Cast<Erlang.Pattern.Variable>().Select(p => p.Name).ToArray();
            var names = parameters.ToHashSet(StringComparer.Ordinal);
            if (row.Body is Expr.Case { Value: Expr.Catch { Operand: Expr.Call guarded } } protectedCase)
            {
                return TryEmitJoinedCatchRows(parameters, protectedCase, guarded);
            }

            var calls = new List<EntryCall>();
            var constants = new Dictionary<string, Term>(StringComparer.Ordinal);
            string[] available = parameters;
            Expr final = row.Body;
            if (final is Expr.Sequence sequence)
            {
                foreach (var item in sequence.Items.SkipLast(1))
                {
                    if (item is not Expr.Match { Pattern: Erlang.Pattern.Variable output, Value: var value } || !BindOnce(names, output))
                    {
                        return false;
                    }

                    if (value is Expr.Call step)
                    {
                        if (ReadCall(step) is not { } planned)
                        {
                            return false;
                        }
                        calls.Add(planned);
                        available = [output.Name];
                    }
                    else if (AttributeLiteral.TryNormalizeConstant(value, out var constant))
                    {
                        constants.Add(output.Name, constant);
                    }
                    else
                    {
                        return false;
                    }
                }

                final = sequence.Items[^1];
            }

            if (final is not Expr.Case
                {
                    Value: Expr.Call test,
                    Clauses: [
                    { Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [var head, Erlang.Pattern.Variable payload] }], Body: Expr.Tuple result },
                    { Guard: null, Patterns: [Erlang.Pattern.Variable fallback], Body: var otherwise }
                    ]
                }
                || ReadCall(test) is not { } last || !BindOnce(names, payload) || !DistinctBindings(fallback)
                || names.Contains(fallback.Name))
            {
                return false;
            }

            calls.Add(last);
            if (head is Erlang.Pattern.Literal { Value: Atom tag }
                && result.Items is [Expr.Literal { Value: Atom accepted }, Expr.RecordAccess { Value: Expr.Variable source } access]
                && source.Name == payload.Name && access.Index > 0 && access.Index < access.Arity
                && otherwise is Expr.Tuple { Items: [Expr.Literal { Value: Atom rejected }, Expr.Variable other] }
                && fallback.Name == other.Name)
            {
                int miss = Label();
                int invalid = Label();
                EmitCalls();
                owner.EmitRecordTest(
                    miss,
                    XRegisterTag,
                    0,
                    tag,
                    2
                );
                owner.EmitTuplePart(0, 1, 0);
                owner.EmitRecordTest(
                    invalid,
                    XRegisterTag,
                    0,
                    Term.A(access.Name),
                    access.Arity
                );
                EmitOwnedRecordHeap(3, 1);
                owner.EmitTuplePart(0, access.Index, 0);
                EmitWrappingPair(accepted, 0);
                owner.EmitFrameReturn(0);
                Mark(miss);
                EmitOwnedRecordHeap(3, 1);
                EmitWrappingPair(rejected, 0);
                owner.EmitFrameReturn(0);
                EmitProjectionRecordError(access, 0, invalid);

                return true;
            }

            if (ReadEventRecord(head) is not { Alias: { } alias, Fields.Count: 0 } record || !BindOnce(names, alias)
                || result.Items is not [Expr.Variable original, Expr.Variable forwarded, _, ..]
                || original.Name != alias.Name || forwarded.Name != payload.Name
                || otherwise is not Expr.Variable returned || returned.Name != fallback.Name)
            {
                return false;
            }

            var suffix = new List<Term>();
            foreach (var value in result.Items.Skip(2))
            {
                if (!AttributeLiteral.TryNormalizeConstant(value, out var literal))
                {
                    return false;
                }
                suffix.Add(literal);
            }

            int keep = Label();
            EmitCalls();
            EmitTupleArityGuard(0, 2, keep);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitRecordTest(
                keep,
                XRegisterTag,
                1,
                record.Tag,
                record.Count
            );
            EmitOwnedRecordHeap(result.Items.Count + 1, 2);
            owner.EmitTuplePart(0, 1, 0);
            owner.EmitTupleHeader(XRegisterTag, result.Items.Count);
            owner.Operand(XRegisterTag, 1);
            owner.Operand(XRegisterTag, 0);
            foreach (var value in suffix)
            {
                owner.LiteralOperand(value);
            }
            owner.EmitFrameReturn(0);
            Mark(keep);
            owner.EmitFrameReturn(0);

            return true;

            EntryCall? ReadCall(Expr.Call call)
            {
                var operands = call.Arguments.Select(argument => argument is Expr.Variable v && constants.TryGetValue(v.Name, out var value)
                    ? new Expr.Literal(value) : argument).ToArray();
                var plan = ReadEntryCall(call with { Arguments = operands }, available);

                return plan is not null && plan.Moves.Select(m => m.Source).Distinct().Count() == plan.Moves.Count ? plan : null;
            }

            void EmitCalls()
            {
                EmitFrameAllocation(function.Arity, 0);
                var at = location;
                foreach (var plan in calls)
                {
                    EmitEntryCall(plan, at);
                    at = CallLocation(plan.Call, at);
                }
            }
        }

        // The catch ends before the tuple tests. Distinct arities can be
        // reordered and share an exit only when the constructors and the
        // captured operand are identical on every successful test.
        private bool TryEmitJoinedCatchRows(string[] parameters, Expr.Case choice, Expr.Call call)
        {
            if (choice.Clauses.Count < 3 || choice.Clauses[^1] is not
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable value],
                    Body: Expr.Tuple { Items: [Expr.Literal { Value: Atom pass }, Expr.Variable returned] }
                }
                || !DistinctBindings(value) || value.Name != returned.Name || parameters.Contains(value.Name)
                || ReadEntryCall(call, parameters) is not { } plan
                || plan.Moves.Select(m => m.Source).Distinct().Count() != plan.Moves.Count)
            {
                return false;
            }

            var attempts = new SortedDictionary<int, List<(int Position, Term Literal)>>();
            (Atom Outer, Atom Inner, int Input)? common = null;
            foreach (var branch in choice.Clauses.SkipLast(1))
            {
                if (branch is not
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Tuple tuple],
                        Body: Expr.Tuple
                        {
                            Items: [
                                Expr.Literal { Value: Atom outer },
                                Expr.Tuple { Items: [Expr.Literal { Value: Atom inner }, Expr.Variable source] }
                            ]
                        }
                    }
                    || tuple.Items.Count == 0 || !attempts.TryAdd(tuple.Items.Count, []))
                {
                    return false;
                }

                int input = Array.IndexOf(parameters, source.Name);
                if (input < 0 || common is { } c && (!c.Outer.Equals(outer) || !c.Inner.Equals(inner) || c.Input != input))
                {
                    return false;
                }

                common = (outer, inner, input);
                var names = parameters.ToHashSet(StringComparer.Ordinal);
                for (int i = 0; i < tuple.Items.Count; i++)
                {
                    var field = tuple.Items[i];
                    if (field is Erlang.Pattern.Literal { Value: Atom or Integer } literal)
                    {
                        attempts[tuple.Items.Count].Add((i, literal.Value));
                    }
                    else if (!IsEffectWildcard(field) && !(field is Erlang.Pattern.Variable name && BindOnce(names, name)))
                    {
                        return false;
                    }
                }
            }

            if (common is not { } result)
            {
                return false;
            }

            int stop = Label();
            var blocks = attempts.Reverse().Select(row => (Width: row.Key, Tests: row.Value, Target: Label())).ToArray();
            int shared = Label();
            int other = Label();
            EmitFrameAllocation(parameters.Length, 2);
            SaveOutgoingX(result.Input, 0);
            owner.Op(CatchEnter, YRegisterTag, 1);
            owner.Operand(LabelTag, stop);
            EmitEntryCall(plan);
            Mark(stop);
            owner.Op(CatchEnd, YRegisterTag, 1);
            owner.EmitTupleArityDispatch(other, blocks.Reverse().Select(block => (block.Width, block.Target)).ToArray());
            foreach (var block in blocks)
            {
                Mark(block.Target);
                foreach (var (index, literal) in block.Tests)
                {
                    owner.EmitTuplePart(0, index, 1);
                    owner.Op(ExactEqualTest, LabelTag, other);
                    owner.Operand(XRegisterTag, 1);
                    owner.LiteralOperand(literal);
                }

                if (block.Target != blocks[^1].Target)
                {
                    JumpTo(shared);
                }
            }

            Mark(shared);
            EmitOwnedRecordHeap(6, 0);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(result.Inner);
            owner.Operand(YRegisterTag, 0);
            EmitWrappingPair(result.Outer, 0);
            owner.EmitFrameReturn(2);

            Mark(other);
            EmitOwnedRecordHeap(3, 1);
            EmitWrappingPair(pass, 0);
            owner.EmitFrameReturn(2);

            return true;
        }
    }
}
