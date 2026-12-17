using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed class ReplyAlternatives
        {
            public SortedDictionary<Atom, Term> Values { get; } = new(AtomDispatchOrder);

            public (Atom Input, Atom Output)? Projection { get; set; }

            public bool Identity { get; set; }
        }

        private sealed record BoundReplyMatrix(
            Expr.Call Read,
            Term[] Prefix,
            Atom[] Pending,
            SortedDictionary<Atom, ReplyAlternatives> Direct,
            SortedDictionary<Atom, ReplyAlternatives> Messages,
            int Width,
            int Reference,
            (int Column, Atom? Test)[] Fields
        );

        private BoundReplyMatrix? ReadBoundReplyMatrix(FunctionDefinition function)
        {
            if (owner.ModuleOptimizationDisabled || !owner.SsaTypeInferenceEnabled || recursiveClosure is not null
                || function.Arity == 0 || function.Clauses is not
                [
                {
                    Guard: null, Body: Expr.Case { Value: Expr.Call read, Clauses: var cases }
                } clause] || !HasUnconditionalParameters(clause) || read.Arguments.Count != function.Arity
                || !TryResolveOrdinaryCallTarget(read, out var target))
            {
                return null;
            }

            var parameters = clause.Patterns.Cast<Erlang.Pattern.Variable>().ToArray();
            if (parameters.Any(IsWildcard) || !MatchesVariables(read.Arguments.SkipLast(1).ToArray(), parameters[..^1]))
            {
                return null;
            }

            // v3_core can expose a fixed list prefix as ++ or as cons cells.
            var prefix = new List<Term>();
            Expr last = read.Arguments[^1];
            if (last is Expr.Binary { Operator: ErlangOperators.Append, Left: Expr.List { Tail: null } literals } append)
            {
                if (!AddPrefix(literals))
                {
                    return null;
                }

                last = append.Right;
            }
            else if (last is Expr.List { Tail: { } tail } cons)
            {
                if (!AddPrefix(cons))
                {
                    return null;
                }

                last = tail;
            }

            if (last is not Expr.Variable argument || argument.Name != parameters[^1].Name)
            {
                return null;
            }

            bool Fresh(string name) => name != VariableScopeNames.Wildcard && parameters.All(variable => variable.Name != name);

            var direct = new SortedDictionary<Atom, ReplyAlternatives>(AtomDispatchOrder);
            var messages = new SortedDictionary<Atom, ReplyAlternatives>(AtomDispatchOrder);
            var pending = new List<Atom>();
            string? reference = null;
            Expr.Receive? receive = null;
            foreach (var row in cases)
            {
                if (row is not { Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: var columns }] })
                {
                    return null;
                }

                if (columns is [Erlang.Pattern.Literal { Value: Atom tag }, var detail])
                {
                    if (!direct.TryGetValue(tag, out var group))
                    {
                        direct.Add(tag, group = new());
                    }

                    if (group.Identity)
                    {
                        return null;
                    }

                    if (detail is Erlang.Pattern.Literal { Value: Atom key } && TryFoldSourceConstant(row.Body, out var result)
                        && group.Values.TryAdd(key, result))
                    {
                        continue;
                    }

                    if (detail is not Erlang.Pattern.Variable bound || !Fresh(bound.Name)
                        || row.Body is not Expr.Tuple { Items: [Expr.Literal { Value: Atom same }, Expr.Variable preserved] }
                        || !same.Equals(tag) || preserved.Name != bound.Name)
                    {
                        return null;
                    }

                    group.Identity = true;
                    continue;
                }

                if (columns.Count <= 2 || receive is not null || columns[^1] is not Erlang.Pattern.Variable ticket
                    || !Fresh(ticket.Name) || row.Body is not Expr.Receive { Timeout: null, After: null } wait)
                {
                    return null;
                }

                foreach (var column in columns.SkipLast(1))
                {
                    if (column is not Erlang.Pattern.Literal { Value: Atom test })
                    {
                        return null;
                    }

                    pending.Add(test);
                }

                reference = ticket.Name;
                receive = wait;
            }

            if (direct.Count < 2 || receive is null || receive.Clauses.Count == 0)
            {
                return null;
            }

            int width = receive.Clauses[0].Patterns is [Erlang.Pattern.Tuple tuple] ? tuple.Items.Count : 0;
            if (width < 3 || width >= FirstReservedXRegister)
            {
                return null;
            }

            // Only project shared columns. The comparison with the captured
            // reference is retained at every leaf before remove_message.
            (int Column, Atom? Test)[]? fields = null;
            foreach (var row in receive.Clauses)
            {
                if (row is not { Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: var columns }] }
                    || columns.Count != width || columns[0] is not Erlang.Pattern.Literal { Value: Atom key })
                {
                    return null;
                }

                var checks = new List<(int Column, Atom? Test)>();
                for (int column = 1; column < width - 1; column++)
                {
                    if (IsWildcard(columns[column]))
                    {
                        continue;
                    }

                    if (columns[column] is Erlang.Pattern.Literal { Value: Atom atom })
                    {
                        checks.Add((column, atom));
                    }
                    else if (columns[column] is Erlang.Pattern.Variable variable && variable.Name == reference)
                    {
                        checks.Add((column, null));
                    }
                    else
                    {
                        return null;
                    }
                }

                fields ??= checks.ToArray();
                if (checks.Count(check => check.Test is null) != 1 || !fields.SequenceEqual(checks))
                {
                    return null;
                }

                if (!messages.TryGetValue(key, out var group))
                {
                    messages.Add(key, group = new());
                }

                if (columns[^1] is Erlang.Pattern.Literal { Value: Atom status } && TryFoldSourceConstant(row.Body, out var result)
                    && group.Values.TryAdd(status, result))
                {
                    continue;
                }

                if (group.Projection is not null || columns[^1] is not Erlang.Pattern.Tuple
                    {
                        Items: [Erlang.Pattern.Literal { Value: Atom input }, Erlang.Pattern.Variable value]
                    } || !Fresh(value.Name) || value.Name == reference
                    || row.Body is not Expr.Tuple { Items: [Expr.Literal { Value: Atom output }, Expr.Variable payload] }
                    || payload.Name != value.Name)
                {
                    return null;
                }

                group.Projection = (input, output);
            }

            if (fields is null || messages.Count < 2 || messages.Values.Any(group => group.Values.Count == 0))
            {
                return null;
            }

            return new(
                read with { Module = target },
                prefix.ToArray(),
                pending.ToArray(),
                direct,
                messages,
                width,
                2 + Array.FindIndex(fields, field => field.Test is null),
                fields
            );

            bool AddPrefix(Expr.List list)
            {
                foreach (var item in list.Items)
                {
                    if (!TryFoldSourceConstant(item, out var value))
                    {
                        return false;
                    }

                    prefix.Add(value);
                }

                return true;
            }
        }

        private bool TryEmitBoundReplyMatrix(FunctionDefinition function)
        {
            if (ReadBoundReplyMatrix(function) is not { } plan)
            {
                return false;
            }

            const int token = 0;
            const int frame = 1;
            int arity = function.Arity;
            var flow = new CursorFlow();
            var pending = new CursorBlock { Incoming = true };
            var scan = new CursorBlock { Incoming = true };
            var retry = new CursorBlock(() => owner.Op(LoopReceiveEnd, LabelTag, scan.Label)) { Incoming = true };
            var wait = new CursorBlock(() => owner.Op(Wait, LabelTag, scan.Label)) { Incoming = true };
            var pair = new CursorBlock { Incoming = true };
            var invalid = new CursorBlock(() => owner.Op(CaseEnd, XRegisterTag, 0)) { Incoming = true };
            flow.Place(new(() =>
            {
                EmitFrameAllocation(arity, frame, plan.Prefix.Length * ConsHeapWords);
                EmitFrameInitialization(0, frame);
                foreach (var item in plan.Prefix.Reverse())
                {
                    EmitBranchCons(() => owner.LiteralOperand(item), arity - 1, arity - 1);
                }

                EmitBranchCall(plan.Read, location);
                owner.EmitTupleArityDispatch(invalid.Label, [(2, pair.Label), (plan.Pending.Length + 1, pending.Label)]);
            }));

            pending.Emit = () =>
            {
                for (int column = 0; column < plan.Pending.Length; column++)
                {
                    owner.EmitTuplePart(0, column, 1);
                    owner.EmitAtomTest(1, plan.Pending[column].Name, invalid.Label);
                }

                owner.Op(GetTupleElement, XRegisterTag, 0);
                owner.Operand(BeamWire.UnsignedTag, plan.Pending.Length);
                owner.Operand(YRegisterTag, token);
            };
            flow.Place(pending);
            PlaceRows(
                scan,
                plan.Messages,
                retry,
                receive: true
            );
            flow.Place(retry);
            flow.Place(wait);
            PlaceRows(
                pair,
                plan.Direct,
                invalid,
                receive: false
            );
            flow.Place(invalid);

            return flow.Write(this);

            void PlaceRows(
                CursorBlock start,
                SortedDictionary<Atom, ReplyAlternatives> groups,
                CursorBlock reject,
                bool receive
            )
            {
                var entries = groups.Select(item => (Key: (Term)item.Key, Row: item.Value, Entry: new CursorBlock { Incoming = true }))
                    .ToArray();
                var shared = new List<(Term Value, CursorBlock Exit)>();
                bool hoist = !receive && groups.Values.All(group => group.Values.Count != 0);
                int detail = receive ? 0 : hoist ? 2 : 1;
                start.Emit = () =>
                {
                    if (receive)
                    {
                        owner.Op(LoopReceive, LabelTag, wait.Label);
                        owner.Operand(XRegisterTag, 0);
                        owner.EmitTupleCheck(0, plan.Width, reject.Label);
                    }

                    owner.EmitTuplePart(0, 0, 1);
                    if (receive)
                    {
                        for (int index = 0; index < plan.Fields.Length; index++)
                        {
                            owner.EmitTuplePart(0, plan.Fields[index].Column, index + 2);
                        }

                        owner.EmitTuplePart(0, plan.Width - 1, detail);
                    }
                    else if (hoist)
                    {
                        owner.EmitTuplePart(0, 1, detail);
                    }

                    owner.EmitMembershipSelect(1, reject.Label, entries.Select(item => (item.Key, item.Entry.Label)));
                };
                flow.Place(start);
                foreach (var (_, row, entry) in entries.Reverse())
                {
                    if (row.Values.Count == 0)
                    {
                        entry.Emit = () => owner.EmitFrameReturn(frame);
                        flow.Place(entry);
                        continue;
                    }

                    var atoms = entry;
                    var fallback = row.Identity ? new CursorBlock(() => owner.EmitFrameReturn(frame)) { Incoming = true } : reject;
                    if (row.Projection is { } nested)
                    {
                        atoms = new CursorBlock { Incoming = true };
                        entry.Emit = () =>
                        {
                            EmitColumns();
                            owner.Op(IsTuple, LabelTag, atoms.Label);
                            owner.Operand(XRegisterTag, detail);
                            owner.Op(IsTaggedTuple, LabelTag, reject.Label);
                            owner.EmitTypedRegister(detail, TupleTypeBits);
                            owner.Operand(BeamWire.UnsignedTag, 2);
                            owner.LiteralOperand(nested.Input);
                            MatchReference();
                            EmitOwnedRecordHeap(3, 1);
                            owner.EmitTuplePart(detail, 1, 0);
                            owner.instructions.WriteByte(RemoveMessage);
                            owner.EmitTagMatchTuple(0, (AtomTag, owner.Intern(nested.Output.Name)), (XRegisterTag, 0));
                            owner.EmitFrameReturn(frame);
                        };
                        flow.Place(entry);
                    }

                    var arms = row.Values.Select(item => (Key: (Term)item.Key, Exit: Share(item.Value))).ToArray();
                    atoms.Emit = () =>
                    {
                        if (atoms == entry)
                        {
                            EmitColumns();
                        }

                        if (arms.Length > 1)
                        {
                            owner.EmitMembershipSelect(detail, fallback.Label, arms.Select(arm => (arm.Key, arm.Exit.Label)));
                        }
                        else
                        {
                            owner.EmitAtomTest(detail, ((Atom)arms[0].Key).Name, fallback.Label);
                            if (atoms.Next != arms[0].Exit)
                            {
                                JumpTo(arms[0].Exit.Label);
                            }
                        }
                    };
                    flow.Place(atoms);
                    foreach (var exit in arms.Reverse().Select(arm => arm.Exit).Distinct())
                    {
                        exit.Incoming |= arms.Length > 1;
                        flow.Place(exit);
                    }

                    if (row.Identity)
                    {
                        flow.Place(fallback);
                    }
                }

                void EmitColumns()
                {
                    if (!receive)
                    {
                        if (!hoist)
                        {
                            owner.EmitTuplePart(0, 1, detail);
                        }

                        return;
                    }

                    for (int index = 0; index < plan.Fields.Length; index++)
                    {
                        if (plan.Fields[index].Test is { } test)
                        {
                            owner.EmitAtomTest(index + 2, test.Name, reject.Label);
                        }
                    }
                }

                void MatchReference()
                {
                    owner.Op(ExactEqualTest, LabelTag, reject.Label);
                    owner.Operand(XRegisterTag, plan.Reference);
                    owner.Operand(YRegisterTag, token);
                }

                CursorBlock Share(Term result)
                {
                    var found = shared.FirstOrDefault(item => TermOrder.Compare(item.Value, result, exact: true) == 0);
                    if (found.Exit is not null)
                    {
                        return found.Exit;
                    }

                    var block = new CursorBlock(() =>
                    {
                        if (receive)
                        {
                            MatchReference();
                            owner.instructions.WriteByte(RemoveMessage);
                        }

                        owner.EmitConstant(result, 0);
                        owner.EmitFrameReturn(frame);
                    });
                    shared.Add((result, block));

                    return block;
                }
            }
        }
    }
}
