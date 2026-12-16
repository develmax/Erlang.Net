using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private MessageAction? ReadStateQuery(StateReceiver loop, Erlang.Pattern.Variable from, Expr body)
        {
            if (body is Expr.Call relay && MatchesVariables(
                relay.Arguments,
                from,
                loop.Parent,
                loop.State.Alias!
            )
                && HasOrdinaryClosedTryTarget(relay))
            {
                return new(
                    0,
                    false,
                    () =>
                {
                    owner.MoveToX0(XRegisterTag, 1);
                    owner.instructions.WriteByte(RemoveMessage);
                    ReloadOutgoingY(MailboxFrame.State, 2);
                    ReloadOutgoingY(MailboxFrame.Parent, 1);
                    EmitProtectedProjectionTail(relay, MailboxFrame.Size, location);
                }
                );
            }

            if (body is not Expr.Sequence { Items: [.., var tail] and var steps })
            {
                return null;
            }

            if (steps is [Expr.Match
                {
                    Pattern: Erlang.Pattern.Variable result, Value: Expr.Case
                    {
                        Value: Expr.RecordAccess field,
                        Clauses:
                    [
                    { Guard: null, Patterns: [var absent], Body: var defaultValue },
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Variable other],
                        Body: Expr.Tuple { Items: [Expr.Literal tag, Expr.Variable same] }
                    }
                    ]
                    }
                }, Expr.Binary
                {
                    Operator: ErlangOperators.Send, Left: Expr.Variable receiver,
                    Right: Expr.Tuple { Items: [Expr.Literal reply, Expr.Variable value] }
                } send, _]
                && loop.Fresh(from, result, other) && receiver.Name == from.Name && value.Name == result.Name
                && ReadBoundProjection(field, loop.State) is int column && other.Name == same.Name && loop.Repeats(tail)
                && TryFoldSourceConstant(defaultValue, out var missing)
                && (IsEmptyListPattern(absent) || absent is Erlang.Pattern.Literal { Value: Atom }))
            {
                return new(
                    0,
                    false,
                    () =>
                {
                    int alternative = Label();
                    int join = Label();
                    owner.MoveToX0(XRegisterTag, 1);
                    owner.instructions.WriteByte(RemoveMessage);
                    EmitSavedRecordField(MailboxFrame.State, column, 1);
                    int type = ReadMailboxFieldDomain(loop, column);
                    owner.Op(IsEmptyListPattern(absent) ? IsNil : ExactEqualTest, LabelTag, alternative);
                    if (type != 0)
                    {
                        owner.EmitTypedRegister(1, type);
                    }
                    else
                    {
                        owner.Operand(XRegisterTag, 1);
                    }

                    if (!IsEmptyListPattern(absent))
                    {
                        owner.LiteralOperand(((Erlang.Pattern.Literal)absent).Value);
                    }

                    owner.EmitConstant(missing, 1);
                    JumpTo(join);
                    Mark(alternative);
                    EmitOwnedRecordHeap(3, 2);
                    EmitMailboxEnvelope(tag.Value, 1);
                    Mark(join);
                    EmitOwnedRecordHeap(3, 2);
                    EmitMailboxEnvelope(reply.Value, 1);
                    CompactMailboxState();
                    EmitMailboxSend(send, location);
                    EmitStateRecurrence(loop, 2);
                }
                );
            }

            if (steps is not [Expr.Binary { Operator: ErlangOperators.Send, Left: Expr.Variable to } response, .., _]
                || to.Name != from.Name)
            {
                return null;
            }

            if (steps.Count == 2 && response.Right is Expr.Tuple
                {
                    Items: [Expr.Literal prefix,
                Expr.Call { Arguments: [Expr.Variable handle] } fetch]
                }
                && handle.Name == loop.Resource && HasOrdinaryClosedTryTarget(fetch) && loop.Repeats(tail))
            {
                return new(
                    1,
                    false,
                    () =>
                {
                    SaveOutgoingX(1, MailboxFrame.Catch);
                    owner.instructions.WriteByte(RemoveMessage);
                    ReloadOutgoingY(MailboxFrame.Resource, 0);
                    EmitRangeTrim(MailboxFrame.State, 3);
                    var previous = EmitBranchCall(fetch, location);
                    EmitOwnedRecordHeap(3, 1);
                    EmitMailboxEnvelope(prefix.Value, 0);
                    ReloadOutgoingY(2, 0);
                    CompactMailboxState(MailboxFrame.State);
                    EmitMailboxSend(response, previous);
                    EmitStateRecurrence(loop, 2);
                }
                );
            }

            if (!TryFoldSourceConstant(response.Right, out var ack) || loop.Transition(tail) is not { } update
                || !TryFoldSourceConstant(update.Value, out var initial))
            {
                return null;
            }

            if (steps.Count == 2)
            {
                return new(
                    0,
                    false,
                    () =>
                {
                    owner.MoveToX0(XRegisterTag, 1);
                    owner.instructions.WriteByte(RemoveMessage);
                    owner.EmitConstant(ack, 1);
                    CompactMailboxState();
                    EmitMailboxSend(response, location);
                    EmitStateRecurrence(loop, 2, update);
                }
                );
            }

            if (steps.Count != 4 || UnwrapWildcardMatch(steps[1]) is not Expr.Call
                { Arguments: [Expr.Variable channel, var reset] } clear || channel.Name != loop.Resource
                || UnwrapWildcardMatch(steps[2]) is not Expr.Call { Arguments: [Expr.Variable resource] } confirm
                || resource.Name != loop.Resource || !HasOrdinaryClosedTryTarget(clear) || !HasOrdinaryClosedTryTarget(confirm)
                || !TryFoldSourceConstant(reset, out var replacement) || !initial.Equals(replacement))
            {
                return null;
            }

            return new(
                0,
                false,
                () =>
            {
                owner.MoveToX0(XRegisterTag, 1);
                owner.instructions.WriteByte(RemoveMessage);
                owner.EmitConstant(ack, 1);
                var previous = location;
                owner.EmitArithmeticLine(response.SourceLine, ref previous);
                owner.instructions.WriteByte(Send);
                owner.EmitConstant(replacement, 1);
                ReloadOutgoingY(MailboxFrame.Resource, 0);
                previous = EmitBranchCall(clear, previous);
                ReloadOutgoingY(MailboxFrame.Resource, 0);
                CompactMailboxState();
                EmitBranchCall(confirm, previous);
                EmitStateRecurrence(loop, 2, update);
            }
            );
        }

        private void EmitMailboxEnvelope(Term tag, int source)
        {
            owner.EmitTupleHeader(XRegisterTag, 2, 1);
            owner.LiteralOperand(tag);
            owner.Operand(XRegisterTag, source);
        }

        // Propagate field types only along private, visible calls. Follow
        // aliases through unchanged updates and include initial values.
        private int ReadMailboxFieldDomain(StateReceiver loop, int field)
        {
            var pending = new Stack<(FunctionDefinition Function, int Parameter)>();
            var seen = new HashSet<(string Name, int Arity, int Parameter)>();
            pending.Push((loop.Function, 1));
            int types = 0;
            bool seeded = false;
            while (pending.TryPop(out var next))
            {
                if (!seen.Add((next.Function.Name, next.Function.Arity, next.Parameter)))
                {
                    continue;
                }

                if (!HasOnlyLocalCalls(
                    next.Function,
                    next.Function.Arity,
                    (caller, call) =>
                {
                    var argument = call.Arguments[next.Parameter];
                    if (argument is Expr.RecordConstruction created && created.Definition.Name == loop.State.Tag.Name
                        && created.Definition.Fields.Count + 1 == loop.State.Count)
                    {
                        seeded = true;

                        return Include(RecordExpressions.Create(created).Items[field], null);
                    }

                    if (argument is Expr.RecordUpdate change && change.Name == loop.State.Tag.Name && change.Arity == loop.State.Count)
                    {
                        if (change.Fields.LastOrDefault(item => item.Index == field) is { } set)
                        {
                            return Include(set.Value, set);
                        }

                        argument = change.Value;
                    }

                    var clause = caller.Clauses.FirstOrDefault(candidate => HasUnshadowedInvocation(candidate, call));
                    if (argument is Expr.Variable copy && clause is not null)
                    {
                        for (int i = 0; i < clause.Patterns.Count; i++)
                        {
                            if (clause.Patterns[i] is Erlang.Pattern.Variable variable && variable.Name == copy.Name
                                || ReadEventRecord(clause.Patterns[i])?.Alias?.Name == copy.Name)
                            {
                                pending.Push((caller, i));

                                return true;
                            }
                        }
                    }

                    return false;
                }
                ))
                {
                    return 0;
                }
            }

            return seeded ? types : 0;

            bool Include(Expr expression, RecordUpdateField? update)
            {
                if (update is not null && loop.Refinements.TryGetValue(update, out int known))
                {
                    types |= known;

                    return true;
                }

                if (!TryFoldSourceConstant(expression, out var value) || value is not (Nil or Atom))
                {
                    return false;
                }

                types |= value is Nil ? ProperListTypeBits : AtomTypeBits;

                return true;
            }
        }
    }
}
