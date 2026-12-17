using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // Factor tagged pairs by arity and atom. When a branch consumes
        // the original pair, project its payload only in branches using it.
        private bool TryEmitPairRecordProjection(FunctionDefinition function, int failure)
        {
            if (recursiveClosure is not null || function.Arity != 2 || function.Clauses.Count < 3
                || function.Clauses[0] is not
                {
                    Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom identity }, Erlang.Pattern.Variable original],
                    Body: Expr.Variable same
                }
                || IsWildcard(original) || original.Name != same.Name
                || function.Clauses[1].Body is not Expr.RecordUpdate { Name: var record, Arity: var width })
            {
                return false;
            }

            var keys = new SortedDictionary<Atom, (int Index, bool Whole)>(AtomDispatchOrder);
            foreach (var row in function.Clauses.Skip(1))
            {
                if (row is not
                    {
                        Guard: null, Patterns: [var pattern, Erlang.Pattern.Variable input],
                        Body: Expr.RecordUpdate { Value: Expr.Variable source, Fields: [{ Value: Expr.Variable value } field] } write
                    }
                    || input.Name != source.Name || write.Name != record || write.Arity != width)
                {
                    return false;
                }

                Erlang.Pattern.Variable? retained = null;
                if (pattern is AliasPattern alias && !TryReadPatternAlias(alias, out retained, out pattern))
                {
                    return false;
                }

                if (pattern is not Erlang.Pattern.Tuple
                    { Items: [Erlang.Pattern.Literal { Value: Atom key }, Erlang.Pattern.Variable payload] }
                    || !(retained is null ? DistinctBindings(input, payload) : DistinctBindings(input, payload, retained))
                    || value.Name != (retained ?? payload).Name || !keys.TryAdd(key, (field.Index, retained is not null)))
                {
                    return false;
                }
            }

            if (!HasFreshFoldEntries(
                function,
                1,
                record,
                width,
                []
            ))
            {
                return false;
            }

            int scalar = Label();
            owner.Op(IsTuple, LabelTag, scalar);
            owner.Operand(XRegisterTag, 0);
            owner.Op(TestArity, LabelTag, failure);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.EmitTuplePart(0, 0, 2);
            var labels = keys.Keys.Reverse().ToDictionary(key => key, _ => Label());
            owner.EmitMembershipSelect(2, failure, keys.Keys.Select(key => ((Term)key, labels[key])));
            foreach (var (key, value) in keys.Reverse())
            {
                Mark(labels[key]);
                EmitOwnedRecordHeap(width + 1, 2);
                if (!value.Whole)
                {
                    owner.EmitTuplePart(0, 1, 0);
                }

                EmitFoldRecordSet(
                    width,
                    1,
                    0,
                    value.Index,
                    () =>
                {
                    if (value.Whole)
                    {
                        owner.EmitTypedRegister(0, TupleTypeBits);
                    }
                    else
                    {
                        owner.Operand(XRegisterTag, 0);
                    }
                }
                );
                owner.instructions.WriteByte(Return);
            }

            Mark(scalar);
            owner.EmitAtomTest(0, identity.Name, failure);
            owner.MoveToX0(XRegisterTag, 1);
            owner.instructions.WriteByte(Return);

            return true;
        }

        private bool TryEmitGuardedRecordProjection(FunctionDefinition function)
        {
            if (recursiveClosure is not null || function.Clauses is not [
                {
                    Patterns: [Erlang.Pattern.Variable input],
                    Guard: Expr.Binary
                    {
                        Operator: ErlangOperators.AndAlso,
                        Left: Expr.Call
                        {
                            Function: AutoImportNames.IsRecord, Arguments: [
                            Expr.Variable variable, Expr.Literal { Value: Atom tag }, Expr.Literal { Value: Integer width }]
                        } type,
                        Right: var condition
                    },
                    Body: Expr.RecordConstruction { Wildcard: null } construct
                },
                {
                    Patterns: [Erlang.Pattern.Variable original], Guard: null,
                    Body: Expr.Call { Arguments: [var position, Expr.Tuple { Items: [var reason, Expr.Variable argument] }] } reject
                }]
                || !owner.ResolvesErlangBif(type) || input.Name != variable.Name || IsWildcard(input)
                || ReadFoldGuard(condition) is not { } guard || width.Value != guard.Access.Arity
                || !IsFoldField(
                    guard.Access,
                    input.Name,
                    tag.Name,
                    guard.Access.Arity
                )
                || IsWildcard(original) || argument.Name != original.Name || !HasOrdinaryClosedTryTarget(reject)
                || !TryFoldSourceConstant(position, out var line) || !TryFoldSourceConstant(reason, out var error)
                || RecordExpressions.Create(construct).Items is not [Expr.Literal kind, ..] fields
                || fields.Count < 2 || fields.Count > FirstReservedXRegister)
            {
                return false;
            }

            var projections = fields.Skip(1).OfType<Expr.RecordAccess>().ToArray();
            if (projections.Length != fields.Count - 1
                || projections.Any(p => !IsFoldField(
                    p,
                    input.Name,
                    tag.Name,
                    guard.Access.Arity
                )))
            {
                return false;
            }

            int failed = Label();
            EmitDetailRecordTest(
                0,
                guard.Access.Arity,
                tag,
                failed
            );
            owner.EmitTuplePart(0, guard.Access.Index, 1);
            owner.EmitAtomTest(1, guard.Empty.Name, failed);
            EmitOwnedRecordHeap(fields.Count + 1, 1);
            for (int i = 0; i < projections.Length; i++)
            {
                owner.EmitTuplePart(0, projections[i].Index, (i + 1) % projections.Length);
            }

            owner.EmitTupleHeader(XRegisterTag, fields.Count);
            owner.LiteralOperand(kind.Value);
            for (int i = 0; i < projections.Length; i++)
            {
                owner.Operand(XRegisterTag, (i + 1) % projections.Length);
            }

            owner.instructions.WriteByte(Return);
            Mark(failed);
            EmitOwnedRecordHeap(3, 1);
            owner.EmitTupleHeader(XRegisterTag, 2, 1);
            owner.LiteralOperand(error);
            owner.Operand(XRegisterTag, 0);
            owner.EmitConstant(line, 0);
            EmitPreparedTail(reject, location);

            return true;
        }

        // Share the cursor's pair decomposition across all tags. Literal
        // constraints on remaining arguments are tested after dispatch.
        private bool TryEmitKeyedProductFold(FunctionDefinition function, int failure)
        {
            int head = function.Arity;
            if (recursiveClosure is not null || head < 3 || head + 2 >= FirstReservedXRegister
                || function.Clauses.Count < 3
                || function.Clauses[^1] is not
                {
                    Guard: null, Patterns: [var nil, ..], Body: Expr.RecordConstruction { Wildcard: null } result
                } terminal
                || !IsEmptyListPattern(nil))
            {
                return false;
            }

            var args = terminal.Patterns.Skip(1).OfType<Erlang.Pattern.Variable>().ToArray();
            if (args.Length != head - 1 || !DistinctBindings(args))
            {
                return false;
            }

            int slots = args.Length - 1;
            var tuple = RecordExpressions.Create(result);
            var parts = new List<Action>();
            Expr.Call? reverse = null;
            foreach (var item in tuple.Items)
            {
                if (item is Expr.Variable variable && Array.FindIndex(args, v => v.Name == variable.Name) is var index
                    && index >= 0 && index < slots)
                {
                    parts.Add(() => owner.Operand(YRegisterTag, slots - 1 - index));
                }
                else if (reverse is null && item is Expr.Call call && IsListReverse(call)
                    && MatchesVariables(call.Arguments, args[^1]))
                {
                    reverse = call;
                    parts.Add(() => owner.Operand(XRegisterTag, 0));
                }
                else if (TryFoldSourceConstant(item, out var constant))
                {
                    parts.Add(() => owner.LiteralOperand(constant));
                }
                else
                {
                    return false;
                }
            }

            if (reverse is null)
            {
                return false;
            }

            var dispatch = new SortedDictionary<Atom, Action>(AtomDispatchOrder);
            foreach (var row in function.Clauses.SkipLast(1))
            {
                if (row is not
                    {
                        Guard: null, Patterns: [Erlang.Pattern.List
                        {
                            Items: [
                            Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom key }, Erlang.Pattern.Variable item] }],
                            Tail: Erlang.Pattern.Variable tail
                        }, ..],
                        Body: Expr.Call { Arguments: [Expr.Variable next, ..] } edge
                    }
                    || next.Name != tail.Name || !HasOrdinaryClosedTryTarget(edge)
                    || edge.Function != function.Name || edge.Arguments.Count != head
                    || !DistinctBindings([.. row.Patterns.Skip(1).OfType<Erlang.Pattern.Variable>(), item, tail]))
                {
                    return false;
                }

                int changed = -1;
                Atom? empty = null;
                for (int i = 1; i < head; i++)
                {
                    if (row.Patterns[i] is Erlang.Pattern.Variable parameter
                        && edge.Arguments[i] is Expr.Variable kept && kept.Name == parameter.Name)
                    {
                        continue;
                    }

                    if (changed >= 0)
                    {
                        return false;
                    }

                    changed = i;
                    if (row.Patterns[i] is Erlang.Pattern.Literal { Value: Atom marker }
                        && edge.Arguments[i] is Expr.Variable set && set.Name == item.Name)
                    {
                        empty = marker;
                    }
                    else if (row.Patterns[i] is not Erlang.Pattern.Variable list || edge.Arguments[i] is not Expr.List
                    { Items: [Expr.Variable appended], Tail: Expr.Variable rest }
                        || appended.Name != item.Name || rest.Name != list.Name)
                    {
                        return false;
                    }
                }

                if (changed < 0 || !dispatch.TryAdd(
                    key,
                    () =>
                {
                    if (empty is null)
                    {
                        EmitOwnedRecordHeap(ConsHeapWords, head + 2);
                        EmitBranchCons(() => owner.Operand(XRegisterTag, head), changed, changed);
                    }
                    else
                    {
                        owner.EmitAtomTest(changed, empty.Name, failure);
                        owner.MoveRegister(
                            XRegisterTag,
                            head,
                            XRegisterTag,
                            changed
                        );
                    }

                    owner.MoveToX0(XRegisterTag, head + 1);
                    EmitPreparedTail(edge, location);
                }
                ))
                {
                    return false;
                }
            }

            int end = Label();
            owner.EmitNonemptyList(0, end);
            owner.EmitListParts(
                0,
                XRegisterTag,
                head,
                XRegisterTag,
                head + 1
            );
            owner.EmitTupleCheck(head, 2, failure);
            owner.EmitTuplePart(head, 0, head + 2);
            owner.EmitTuplePart(head, 1, head);
            var labels = dispatch.Keys.Reverse().ToDictionary(key => key, _ => Label());
            owner.EmitMembershipSelect(head + 2, failure, dispatch.Keys.Select(key => ((Term)key, labels[key])));
            foreach (var (key, emit) in dispatch.Reverse())
            {
                Mark(labels[key]);
                emit();
            }

            Mark(end);
            owner.EmitNilTest(XRegisterTag, 0, failure);
            EmitFrameAllocation(head, slots);
            for (int i = 0; i < slots; i++)
            {
                SaveOutgoingX(slots - i, i);
            }

            owner.MoveToX0(XRegisterTag, head - 1);
            EmitBranchCall(reverse, location);
            EmitOwnedRecordHeap(parts.Count + 1, 1);
            owner.EmitTupleHeader(XRegisterTag, parts.Count);
            foreach (var part in parts)
            {
                part();
            }

            owner.EmitFrameReturn(slots);

            return true;
        }
    }
}
