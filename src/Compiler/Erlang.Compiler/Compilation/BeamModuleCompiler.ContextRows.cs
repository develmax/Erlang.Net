using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitProjectedContextRows(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null
                || function.IsInlineFailure || owner.IsDeclaredNative((function.Name, function.Arity)))
            {
                return false;
            }

            if (TryEmitImmediateTupleTail(function))
                return true;

            if (function.Arity is not (2 or 3) || function.Clauses.Count == 0
                || ReadProjectedFallback(function.Clauses[^1]) is not { } fallback)
            {
                return false;
            }

            var prefix = function.Clauses.SkipLast(1).ToArray();
            if (prefix.Length == 0)
            {
                fallback();

                return true;
            }

            if (function.Arity == 2 && prefix.Length == 1 && ReadProjectedNotification(prefix[0]) is { } notification)
            {
                int alternate = Label();
                notification(alternate);
                Mark(alternate);
            }
            else if (function.Arity != 3 || !TryEmitProjectedRequests(prefix))
            {
                return false;
            }

            fallback();

            return true;
        }

        private bool TryEmitImmediateTupleTail(FunctionDefinition function)
        {
            if (function.Arity is < 1 or > 8 || function.Clauses is not
                [{ Guard: null, Body: Expr.Call { Arguments: [Expr.Variable receiver, var payload] } send } clause]
                || !IndependentVariables(clause.Patterns)
                || clause.Patterns[0] is not Erlang.Pattern.Variable target || target.Name != receiver.Name || IsWildcard(target))
            {
                return false;
            }

            if (function.Arity == 1 && send is { DynamicRemote: false, Function: AutoImportNames.Exit }
                && owner.ResolvesErlangBif(send) && payload is Expr.Literal reason)
            {
                EmitFrameAllocation(1, 0);
                owner.EmitConstant(reason.Value, 1);
                EmitBranchTail(send, 0, location);

                return true;
            }

            if (payload is not Expr.Tuple tuple || !TryResolveOrdinaryCallTarget(send, out _))
                return false;

            Expr.Call? immediate = null;
            var fields = new List<Action>();
            foreach (var item in tuple.Items)
            {
                if (item is Expr.Literal literal)
                {
                    fields.Add(() => owner.LiteralOperand(literal.Value));
                }
                else if (immediate is null && item is Expr.Call call && IsImmediateBif(call))
                {
                    immediate = call;
                    fields.Add(() => owner.Operand(XRegisterTag, function.Arity));
                }
                else if (item is Expr.Variable variable && variable.Name != VariableScopeNames.Wildcard)
                {
                    int index = Array.FindIndex(clause.Patterns.Cast<Erlang.Pattern.Variable>().ToArray(), p => p.Name == variable.Name);
                    if (index < 0)
                        return false;

                    fields.Add(() => owner.Operand(XRegisterTag, index));
                }
                else
                {
                    return false;
                }
            }

            if (immediate is null)
                return false;

            EmitOwnedRecordHeap(fields.Count + 1, function.Arity);
            EmitNullaryValue(immediate, function.Arity);
            owner.EmitTupleHeader(XRegisterTag, fields.Count, 1);
            foreach (var field in fields)
                field();

            EmitPreparedTail(send, location);

            return true;
        }

        private Action? ReadProjectedFallback(Clause other)
        {
            if (other.Guard is not null || !IndependentVariables(other.Patterns)
                || other.Body is not Expr.Sequence
                {
                    Items:
                    [
                        Expr.Call
                    {
                        Arguments:
                            [
                                Expr.Literal category,
                                Expr.Tuple { Items: [Expr.Literal tag, var value, Expr.List { Tail: null } context] }
                            ]
                    } effect,
                        Expr.Tuple result
                    ]
                }
                || !TryResolveOrdinaryCallTarget(effect, out _))
            {
                return null;
            }

            var inputs = other.Patterns.Cast<Erlang.Pattern.Variable>().ToArray();
            int n = inputs.Length;
            if (!DistinctBindings(inputs) || !MatchesVariables(context.Items, inputs[..^1])
                || result.Items.Count < 2 || result.Items[^1] is not Expr.Variable kept || kept.Name != inputs[^1].Name
                || result.Items.SkipLast(1).Any(item => item is not Expr.Literal))
            {
                return null;
            }

            var indices = new Stack<(Expr.Call Call, Term Index)>();
            while (value is Expr.Call
                {
                    Function: AutoImportNames.Element, DynamicRemote: false, Arguments: [Expr.Literal index, var tuple]
                } projection && owner.ResolvesErlangBif(projection))
            {
                indices.Push((projection, index.Value));
                value = tuple;
            }

            if (value is not Expr.Call { DynamicRemote: false, Arguments: [Expr.Call bif, Expr.Literal key] } query
                || !IsImmediateBif(bif)
                || !(query.Function == AutoImportNames.ProcessInfo && owner.ResolvesErlangBif(query)
                    || TryResolveOrdinaryCallTarget(query, out _)))
            {
                return null;
            }

            return () =>
            {
                EmitFrameAllocation(n, n);
                for (int i = n - 1; i >= 0; i--)
                    SaveOutgoingX(i, n - 1 - i);

                EmitNullaryValue(bif, 0);
                owner.EmitConstant(key.Value, 1);
                var site = EmitBranchCall(query, location);
                foreach (var (projection, index) in indices)
                {
                    owner.EmitCallLine(projection, site);
                    site = CallLocation(projection, site);
                    EmitElementInstruction(0);
                    owner.LiteralOperand(index);
                    owner.Operand(XRegisterTag, 0);
                    owner.Operand(XRegisterTag, 0);
                }

                EmitOwnedRecordHeap(4 + 2 * (n - 1), 1);
                for (int i = 1; i < n; i++)
                    EmitFormatCons(
                        YRegisterTag,
                        i,
                        i == 1 ? null : XRegisterTag,
                        1,
                        1
                    );

                owner.EmitTupleHeader(XRegisterTag, 3, 1);
                owner.LiteralOperand(tag.Value);
                owner.Operand(XRegisterTag, 0);
                owner.Operand(XRegisterTag, 1);
                owner.MoveRegister(
                    YRegisterTag,
                    0,
                    YRegisterTag,
                    n - 1
                );
                EmitRangeTrim(n - 1, 1);
                owner.EmitConstant(category.Value, 0);
                EmitBranchCall(effect, site);
                EmitOwnedRecordHeap(result.Items.Count + 1, 0);
                owner.EmitTupleHeader(XRegisterTag, result.Items.Count);
                foreach (var item in result.Items.SkipLast(1).Cast<Expr.Literal>())
                    owner.LiteralOperand(item.Value);

                owner.Operand(YRegisterTag, 0);
                owner.EmitFrameReturn(1);
            };
        }

        private Action<int>? ReadProjectedNotification(Clause clause)
        {
            if (clause is not
                {
                    Guard: null,
                    Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom tag }, ..] } tuple, Erlang.Pattern.Variable state],
                    Body: Expr.Sequence { Items: [Expr.Call action, Expr.Tuple { Items: [Expr.Literal status, Expr.Variable kept] }] }
                }
                || IsWildcard(state) || state.Name != kept.Name || !TryResolveOrdinaryCallTarget(action, out _)
                || tuple.Items.Skip(1).Any(p => p is not (Erlang.Pattern.Literal { Value: Atom } or Erlang.Pattern.Variable))
                || !IndependentVariables(tuple.Items.Skip(1).OfType<Erlang.Pattern.Variable>(), state)
                || action.Arguments.Count is not (1 or 2))
            {
                return null;
            }

            var fields = new List<int>();
            foreach (var arg in action.Arguments)
            {
                if (arg is not Expr.Variable variable || variable.Name == VariableScopeNames.Wildcard)
                    return null;

                int field = Array.FindIndex(tuple.Items.ToArray(), p => p is Erlang.Pattern.Variable v && v.Name == variable.Name);
                if (field < 1)
                    return null;

                fields.Add(field);
            }

            return failure =>
            {
                EmitDetailRecordTest(
                    0,
                    tuple.Items.Count,
                    tag,
                    failure
                );
                for (int field = 1; field < tuple.Items.Count; field++)
                {
                    if (tuple.Items[field] is Erlang.Pattern.Literal { Value: Atom atom })
                    {
                        owner.EmitTuplePart(0, field, 2);
                        owner.EmitAtomTest(2, atom.Name, failure);
                    }
                }

                EmitFrameAllocation(2, 1);
                SaveOutgoingX(1, 0);
                if (fields.Count == 1)
                {
                    owner.EmitTuplePart(0, fields[0], 0);
                }
                else
                {
                    owner.EmitTuplePart(0, fields[0], 1);
                    owner.EmitTuplePart(0, fields[1], 0);
                    owner.Op(Swap, XRegisterTag, 0);
                    owner.Operand(XRegisterTag, 1);
                }

                EmitBranchCall(action, location);
                EmitOwnedRecordHeap(3, 0);
                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.LiteralOperand(status.Value);
                owner.Operand(YRegisterTag, 0);
                owner.EmitFrameReturn(1);
            };
        }

        private bool TryEmitProjectedRequests(Clause[] rows)
        {
            var atoms = new SortedDictionary<Atom, CallbackArm>(Comparer<Atom>.Create(CompareAtoms));
            var groups = new SortedDictionary<int, SortedDictionary<Atom, CallbackArm>>();
            foreach (var row in rows)
            {
                if (row is not { Guard: null, Patterns: [var key, Erlang.Pattern.Variable from, var state] })
                    return false;

                if (key is Erlang.Pattern.Literal { Value: Atom atom })
                {
                    if (ReadScalarRequest(row.Body, from, state) is not { } scalar || !atoms.TryAdd(atom, scalar))
                        return false;
                }
                else if (key is Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom tag }, ..] } tuple
                    && tuple.Items.Count is >= 2 and <= 8 && state is Erlang.Pattern.Variable whole
                    && !IsWildcard(whole) && IndependentVariables(tuple.Items.Skip(1), whole, from))
                {
                    var vars = tuple.Items.Skip(1).Cast<Erlang.Pattern.Variable>().ToArray();
                    if (vars.Any(IsWildcard) || ReadStructuredRequest(
                        row.Body,
                        whole,
                        from,
                        vars
                    ) is not { } arm)
                        return false;

                    if (!groups.TryGetValue(tuple.Items.Count, out var cases))
                    {
                        cases = new(Comparer<Atom>.Create(CompareAtoms));
                        groups.Add(tuple.Items.Count, cases);
                    }

                    if (!cases.TryAdd(tag, arm))
                        return false;
                }
                else
                {
                    return false;
                }
            }

            if (atoms.Count < 2 || groups.Count == 1 || groups.Values.Any(tags => tags.Count < 2))
                return false;

            var starts = new Dictionary<int, int>();
            var arms = new Dictionary<CallbackArm, int>();
            foreach (var (width, tags) in groups.Reverse())
            {
                starts[width] = Label();
                foreach (var arm in tags.Values.Reverse())
                {
                    arms.Add(arm, Label());
                    owner.nextLabel += arm.InnerCount;
                }
            }

            int scalarLabel = groups.Count == 0 ? 0 : Label();
            foreach (var arm in atoms.Values.Reverse())
                arms.Add(arm, Label());

            int fallback = Label();
            if (groups.Count != 0)
            {
                owner.EmitTupleArityDispatch(fallback, groups.Keys.Select(w => (w, starts[w])).ToArray(), typeFailure: scalarLabel);
                foreach (var (width, tags) in groups.Reverse())
                {
                    Mark(starts[width]);
                    for (int index = 0; index < width; index++)
                        owner.EmitTuplePart(0, index, 3 + index);

                    EmitAtomMatrixSelection(3, fallback, tags.Select(t => (t.Key, arms[t.Value])));
                    foreach (var arm in tags.Values.Reverse())
                    {
                        Mark(arms[arm]);
                        arm.Emit(arms[arm] + 1, fallback);
                    }
                }

                Mark(scalarLabel);
            }

            EmitAtomMatrixSelection(0, fallback, atoms.Select(t => (t.Key, arms[t.Value])));
            foreach (var arm in atoms.Values.Reverse())
            {
                Mark(arms[arm]);
                arm.Emit(0, fallback);
            }

            Mark(fallback);

            return true;
        }

        private CallbackArm? ReadScalarRequest(Expr body, Erlang.Pattern.Variable from, Erlang.Pattern state)
        {
            if (body is not Expr.Tuple { Items: [Expr.Literal status, var value, Expr.Variable kept] })
                return null;

            if (state is Erlang.Pattern.Variable whole && !IsWildcard(whole) && whole.Name != from.Name
                && kept.Name == whole.Name && value is Expr.Variable returned && returned.Name == whole.Name)
            {
                return new(
                    0,
                    0,
                    (_, _) =>
                {
                    EmitOwnedRecordHeap(4, 3);
                    owner.EmitTupleHeader(XRegisterTag, 3);
                    owner.LiteralOperand(status.Value);
                    owner.Operand(XRegisterTag, 2);
                    owner.Operand(XRegisterTag, 2);
                    owner.instructions.WriteByte(BeamEmissionFormat.Return);
                }
                );
            }

            if (ReadEventRecord(state) is not { Alias: { } alias } record || alias.Name == from.Name
                || kept.Name != alias.Name || record.Fields.ContainsKey(from.Name)
                || value is not Expr.Call { Arguments: [Expr.Variable input] } call
                || !TryResolveOrdinaryCallTarget(call, out _) || !record.Fields.TryGetValue(input.Name, out int field))
            {
                return null;
            }

            return new(
                0,
                0,
                (_, fallback) =>
            {
                EmitDetailRecordTest(
                    2,
                    record.Count,
                    record.Tag,
                    fallback
                );
                EmitFrameAllocation(3, 1);
                SaveOutgoingX(2, 0);
                owner.EmitTuplePart(2, field, 0);
                EmitBranchCall(call, location);
                EmitProjectedReply(
                    status.Value,
                    XRegisterTag,
                    0,
                    0,
                    1
                );
            }
            );
        }

        private void EmitProjectedReply(
            Term status,
            int tag,
            int value,
            int state,
            int slots
        )
        {
            EmitOwnedRecordHeap(4, tag == XRegisterTag ? value + 1 : 0);
            owner.EmitTupleHeader(XRegisterTag, 3);
            owner.LiteralOperand(status);
            owner.Operand(tag, value);
            owner.Operand(YRegisterTag, state);
            owner.EmitFrameReturn(slots);
        }

        private CallbackArm? ReadStructuredRequest(
            Expr body,
            Erlang.Pattern.Variable state,
            Erlang.Pattern.Variable from,
            Erlang.Pattern.Variable[] fields
        )
        {
            if (body is Expr.Tuple { Items: [Expr.Literal status, Expr.Call query, Expr.Variable kept] }
                && kept.Name == state.Name && TryResolveOrdinaryCallTarget(query, out _) && MatchesVariables(query.Arguments, fields))
            {
                return new(
                    0,
                    0,
                    (_, _) =>
                {
                    EmitFrameAllocation(4 + fields.Length, 1);
                    SaveOutgoingX(2, 0);
                    for (int i = fields.Length - 1; i >= 0; i--)
                        owner.MoveRegister(
                            XRegisterTag,
                            i + 4,
                            XRegisterTag,
                            i
                        );

                    EmitBranchCall(query, location);
                    EmitProjectedReply(
                        status.Value,
                        XRegisterTag,
                        0,
                        0,
                        1
                    );
                }
                );
            }

            if (fields.Length != 2 || body is not Expr.Sequence
                {
                    Items:
                    [
                        Expr.Match
                    {
                        Pattern: Erlang.Pattern.Variable binding,
                        Value: Expr.Call { Arguments: [Expr.Literal table, Expr.Tuple row] } predicate
                    },
                        Expr.Binary
                    {
                        Operator: ErlangOperators.AndAlso,
                        Left: Expr.Variable condition,
                        Right: Expr.Call { Arguments: [Expr.Literal kind, Expr.Variable argument] } then
                    },
                        Expr.Tuple { Items: [Expr.Literal reply, Expr.Variable result, Expr.Variable retained] }
                    ]
                }
                || IsWildcard(binding) || binding.Name == state.Name || binding.Name == from.Name || fields.Any(field => field.Name == binding.Name)
                || !TryResolveOrdinaryCallTarget(predicate, out _) || !MatchesVariables(row.Items, fields)
                || condition.Name != binding.Name || result.Name != binding.Name || retained.Name != state.Name
                || argument.Name != fields[0].Name || !(TryResolveOrdinaryCallTarget(then, out _) || then.Function == AutoImportNames.Monitor && owner.ResolvesErlangBif(then)))
            {
                return null;
            }

            return new(
                3,
                0,
                (positive, _) =>
            {
                int negative = positive + 1;
                int invalid = negative + 1;
                EmitFrameAllocation(6, 3, 3);
                EmitFrameInitialization(0, 1);
                SaveOutgoingX(4, 1);
                SaveOutgoingX(2, 2);
                owner.EmitTupleHeader(XRegisterTag, 2, 1);
                owner.Operand(XRegisterTag, 4);
                owner.Operand(XRegisterTag, 5);
                owner.EmitConstant(table.Value, 0);
                var site = EmitBranchCall(predicate, location);
                SaveOutgoingX(0, 0);
                EmitBooleanSelector(positive, negative, invalid);
                owner.MoveRegister(
                    YRegisterTag,
                    1,
                    XRegisterTag,
                    1
                );
                EmitFrameInitialization(1, 2);
                owner.EmitConstant(kind.Value, 0);
                EmitBranchCall(then, site);
                Mark(negative);
                EmitProjectedReply(
                    reply.Value,
                    YRegisterTag,
                    0,
                    2,
                    3
                );
                Mark(invalid);
                EmitOwnedRecordHeap(3, 0);
                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.LiteralOperand(Term.A(ErlangErrorReasons.BadArgument));
                owner.Operand(YRegisterTag, 0);
                owner.Op(TailExternalCallWithFrame, BeamWire.UnsignedTag, 1);
                owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, AutoImportNames.Error, 1));
                owner.Operand(BeamWire.UnsignedTag, 3);
            }
            );
        }
    }
}
