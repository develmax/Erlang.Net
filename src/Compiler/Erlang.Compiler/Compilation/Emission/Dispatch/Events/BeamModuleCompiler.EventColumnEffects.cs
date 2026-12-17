using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private Action? ReadProjectedEventEffect(ProjectedEventVariant row, DelayedEventFailures cold)
        {
            if (row.Record is not { } state || row.Row.Body is not Expr.Sequence
                {
                    Items: [.., Expr.Call effect,
                    Expr.Tuple { Items: [Expr.Literal reply, var returned] }]
                } body
                || !TryResolveOrdinaryCallTarget(effect, out _))
            {
                return null;
            }

            int? changed = null;
            if (returned is Expr.RecordUpdate
                {
                    Fields: [
                        {
                            Index: var field, Value: Expr.Tuple
                            {
                                Items: [Expr.Variable a, Expr.Variable b]
                            }
                        }]
                } update && IsProjectedUpdate(update, state)
                && row.Fields is [var first, var second] && a.Name == first && b.Name == second)
            {
                changed = field;
            }
            else if (returned is not Expr.Variable same || same.Name != row.State.Name)
            {
                return null;
            }

            if (body.Items.Count == 2 && effect.Arguments is [var input, var option]
                && ProjectedEventInput(input, state) is int receiver && TryFoldSourceConstant(option, out var constant))
            {
                return () =>
                {
                    int slots = changed.HasValue ? 3 : 1;
                    EmitFrameAllocation(changed.HasValue ? 5 : 2, slots);
                    Save(slots);
                    owner.EmitTuplePart(1, receiver, 0);
                    owner.EmitConstant(constant, 1);
                    EmitBranchCall(effect, location);
                    Finish();
                };
            }

            if (effect.Arguments is not [var x, var y, var action] || ProjectedEventInput(x, state) is not int target
                || ProjectedEventInput(y, state) is not int extra)
            {
                return null;
            }

            Expr.Fun callback;
            Action? prelude = null;
            if (body.Items.Count == 2 && action is Expr.Fun direct)
            {
                callback = direct;
            }
            else if (body.Items is [.., Expr.Match { Pattern: Erlang.Pattern.Variable binding, Value: Expr.Fun bound }, _, _]
                && action is Expr.Variable value && value.Name == binding.Name
                && BindOnce(row.Row.Patterns.SelectMany(Semantics.Variables).ToHashSet(StringComparer.Ordinal), binding))
            {
                callback = bound;
                if (body.Items.Count == 4 && !changed.HasValue && body.Items[0] is Expr.Case
                    {
                        Value: Expr.Call { Arguments: [] } query, Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple
                            {
                                Items: [var unused,
                            Erlang.Pattern.Literal { Value: Atom marker }]
                            }], Body: Expr.Call output
                        },
                        { Guard: null, Patterns: [var any], Body: Expr.Literal }]
                    }
                    && IsWildcard(unused) && IsWildcard(any) && TryResolveOrdinaryCallTarget(query, out _)
                    && TryResolveOrdinaryCallTarget(output, out _))
                {
                    var constants = new List<(int, Term)>();
                    for (int i = 0; i < output.Arguments.Count; i++)
                    {
                        if (!TryFoldSourceConstant(output.Arguments[i], out var arg))
                        {
                            return null;
                        }

                        constants.Add((i, arg));
                    }

                    prelude = () =>
                    {
                        int skip = Label();
                        var at = EmitBranchCall(query, location);
                        EmitTupleArityGuard(0, 2, skip);
                        owner.EmitTuplePart(0, 1, 0);
                        owner.EmitAtomTest(0, marker.Name, skip);
                        owner.EmitOrderedTailMoves([], constants);
                        EmitBranchCall(output, at);
                        Mark(skip);
                    };
                }
                else if (body.Items.Count != 3)
                {
                    return null;
                }
            }
            else
            {
                return null;
            }

            var captured = row.Fields.Length == 0 ? new List<string>() : new List<string>
            {
                row.State.Name,
                row.Fields[1],
                row.Fields[0]
            };
            var fields = state.Fields.Where(pair => pair.Value != target && pair.Value != extra)
                .OrderBy(pair => pair.Value).ToArray();
            if (changed.HasValue)
            {
                if (fields.Length != 2)
                {
                    return null;
                }

                captured.AddRange(fields.Reverse().Select(pair => pair.Key));
            }

            if (!HasOrderedEventCaptures(
                row,
                callback,
                [],
                captured.ToArray()
            )
                || prelude is not null && row.Fields.Length != 2)
            {
                return null;
            }

            return () =>
            {
                if (prelude is not null)
                {
                    EmitFrameAllocation(5, 3);
                    Save(3);
                    prelude();
                    owner.EmitClosureAllocation(captured.Count, 0, 1);
                    EmitEventCapture(
                        callback,
                        2,
                        XRegisterTag,
                        (row.State.Name, YRegisterTag, 2),
                        (row.Fields[1], YRegisterTag, 1),
                        (row.Fields[0], YRegisterTag, 0)
                    );
                    EmitSavedRecordField(2, target, 0);
                    EmitSavedRecordField(2, extra, 1);
                    EmitRangeTrim(2, 1);
                }
                else
                {
                    int slots = changed.HasValue ? 3 : 1;
                    owner.Op(AllocateHeap, BeamWire.UnsignedTag, slots);
                    owner.EmitClosureHeap(captured.Count, captured.Count == 0 ? 2 : 5, 1);
                    Save(slots);
                    if (changed.HasValue)
                    {
                        owner.EmitTuplePart(1, fields[0].Value, 0);
                        owner.EmitTuplePart(1, fields[1].Value, 1);
                        EmitEventCapture(
                            callback,
                            2,
                            XRegisterTag,
                            (row.State.Name, YRegisterTag, 2),
                            (row.Fields[1], XRegisterTag, 2),
                            (row.Fields[0], XRegisterTag, 4),
                            (fields[1].Key, XRegisterTag, 1),
                            (fields[0].Key, XRegisterTag, 0)
                        );
                        EmitSavedRecordField(2, target, 0);
                        EmitSavedRecordField(2, extra, 1);
                    }
                    else
                    {
                        if (captured.Count == 0)
                        {
                            EmitOrderedCapture(callback, 2);
                        }
                        else
                        {
                            EmitEventCapture(
                                callback,
                                2,
                                XRegisterTag,
                                (row.State.Name, XRegisterTag, 1),
                                (row.Fields[1], XRegisterTag, 2),
                                (row.Fields[0], XRegisterTag, 4)
                            );
                        }

                        owner.EmitTuplePart(1, target, 0);
                        owner.EmitTuplePart(1, extra, 1);
                    }
                }

                EmitBranchCall(effect, location);
                Finish();
            };

            void Save(int slots)
            {
                if (slots == 3)
                {
                    SaveOutgoingX(4, 0);
                    SaveOutgoingX(2, 1);
                }

                SaveOutgoingX(1, slots - 1);
            }

            void Finish()
            {
                if (changed is not int index)
                {
                    EmitProjectedEventReply(reply.Value, 1);

                    return;
                }

                EmitOwnedRecordHeap(state.Count + 7, 0);
                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.Operand(YRegisterTag, 0);
                owner.Operand(YRegisterTag, 1);
                EmitStackRecordUpdate(
                    state.Count,
                    2,
                    false,
                    (index, XRegisterTag, 0, TupleTypeBits)
                );
                EmitMatchPair(reply.Value);
                owner.EmitFrameReturn(3);
            }
        }

        private sealed record EventOptionConstructor(
            Expr.Call Call,
            Erlang.Pattern.Variable Binding,
            Term Argument,
            Term Key,
            Expr.FunctionReference Option,
            int Entry
        );

        private Action? ReadSharedCallbackEvent(ProjectedEventVariant row, DelayedEventFailures cold)
        {
            if (row.Record is not { Fields.Count: 1 } state || row.Fields.Length != 0
                || row.Row.Body is not Expr.Sequence
                {
                    Items: [
                    Expr.Match { Pattern: Erlang.Pattern.Variable ownerValue, Value: Expr.Call { Arguments: [] } create },
                    Expr.Match { Pattern: Erlang.Pattern.Variable left, Value: Expr.Call first },
                    Expr.Match { Pattern: Erlang.Pattern.Variable right, Value: Expr.Call second },
                    Expr.Match { Pattern: Erlang.Pattern.Variable closure, Value: Expr.Fun callback },
                    var a, var b,
                    Expr.Match
                    {
                        Pattern: Erlang.Pattern.Variable combined, Value: Expr.Call
                        {
                            Arguments: [
                        Expr.Variable input, Expr.List
                            {
                                Tail: null, Items: [
                            Expr.Tuple { Items: [Expr.Literal objectKey, Expr.Variable objectValue] },
                            Expr.Tuple { Items: [Expr.Literal extraKey, Expr.Variable original] }]
                            }]
                        } join
                    },
                    Expr.Case { Value: Expr.Call query } choice,
                    Expr.Tuple { Items: [Expr.Literal reply, var returned] }]
                }
                || !MatchesVariables(first.Arguments, ownerValue) || !MatchesVariables(second.Arguments, ownerValue)
                || original.Name != left.Name || !MatchesVariables(query.Arguments, combined)
                || !ReadBooleanBranches(choice, out var yes, out var no)
                || yes is not Expr.Sequence
                {
                    Items: [
                    Expr.Match { Pattern: Erlang.Pattern.Variable local, Value: Expr.Call { Arguments: [] } get },
                    Expr.Call { Arguments: [Expr.Fun worker] } start]
                }
                || no is not Expr.Sequence { Items: [Expr.Call notify, Expr.Call close] }
                || !MatchesVariables(close.Arguments, combined)
                || !(returned is Expr.RecordUpdate { Fields.Count: 0 } update && IsProjectedUpdate(update, state)
                    || returned is Expr.Variable same && same.Name == row.State.Name))
            {
                return null;
            }

            var setup = Read(a);
            var duplicate = Read(b);
            var names = row.Row.Patterns.SelectMany(Semantics.Variables).ToHashSet(StringComparer.Ordinal);
            var member = state.Fields.Single();
            if (setup is null || duplicate is null || input.Name != setup.Binding.Name || objectValue.Name != duplicate.Binding.Name
                || !BindOnce(
                    names,
                    ownerValue,
                    left,
                    right,
                    closure,
                    setup.Binding,
                    duplicate.Binding,
                    combined,
                    local
                )
                || !HasOrderedEventCaptures(
                    row,
                    callback,
                    [ownerValue.Name, left.Name, right.Name],
                    [member.Key, right.Name]
                )
                || !HasOrderedEventCaptures(
                    row,
                    worker,
                    names.ToArray(),
                    [row.State.Name, local.Name, combined.Name]
                )
                || new[] { create, first, second, join, query, get, start, notify, close }
                    .Any(call => !TryResolveOrdinaryCallTarget(call, out _)))
            {
                return null;
            }

            var constants = new List<(int, Term)>();
            for (int i = 0; i < notify.Arguments.Count; i++)
            {
                if (!TryFoldSourceConstant(notify.Arguments[i], out var argument))
                {
                    return null;
                }

                constants.Add((i, argument));
            }

            return () =>
            {
                EmitFrameAllocation(2, 3);
                EmitFrameInitialization(0, 2);
                SaveOutgoingX(1, 2);
                var at = EmitBranchCall(create, location);
                SaveOutgoingX(0, 1);
                at = EmitBranchCall(first, at);
                owner.Op(Swap, YRegisterTag, 1);
                owner.Operand(XRegisterTag, 0);
                at = EmitBranchCall(second, at);

                // Coalesce heap reservations up to the next call. The shared
                // callback lives through both constructors. Its slot becomes
                // the first result's home after the second argument load.
                const int optionWords = 3 + ConsHeapWords;
                owner.EmitClosureAllocation(2 + optionWords, 1, 2);
                EmitSavedRecordField(2, member.Value, 1);
                EmitEventCapture(
                    callback,
                    0,
                    YRegisterTag,
                    (member.Key, XRegisterTag, 1),
                    (right.Name, XRegisterTag, 0)
                );
                BuildOption(setup, 0);
                owner.EmitConstant(setup.Argument, 0);
                at = EmitBranchCall(setup.Call, at);
                owner.EmitClosureAllocation(optionWords, 1, 1);
                BuildOption(duplicate, 1);
                SaveOutgoingX(0, 0);
                owner.EmitConstant(duplicate.Argument, 0);
                at = EmitBranchCall(duplicate.Call, at);
                EmitOwnedRecordHeap(2 * optionWords, 1);
                owner.EmitTupleHeader(XRegisterTag, 2, 1);
                owner.LiteralOperand(extraKey.Value);
                owner.Operand(YRegisterTag, 1);
                EmitWindowSingleton(XRegisterTag, 1, 1);
                EmitMatchPair(objectKey.Value);
                EmitBranchCons(() => owner.Operand(XRegisterTag, 0), 1, 1);
                ReloadOutgoingY(0, 0);
                ClearDetailSlots(0, 1);
                at = EmitBranchCall(join, at);
                SaveOutgoingX(0, 1);
                at = EmitBranchCall(query, at);
                int ok = Label();
                int rejected = Label();
                int done = Label();
                int invalid = cold.Add(() => EmitCaseEnd(CaseSourceLocation(choice)));
                EmitTagPair(
                    0,
                    Term.A(ErlangBooleanAtoms.True),
                    ok,
                    Term.A(ErlangBooleanAtoms.False),
                    rejected,
                    invalid
                );
                Mark(ok);
                var prior = EmitBranchCall(get, at);
                owner.EmitClosureAllocation(3, 1, 1);
                EmitEventCapture(
                    worker,
                    0,
                    XRegisterTag,
                    (row.State.Name, YRegisterTag, 2),
                    (local.Name, XRegisterTag, 0),
                    (combined.Name, YRegisterTag, 1)
                );
                ClearDetailSlots(1);
                EmitBranchCall(start, prior);
                JumpTo(done);
                Mark(rejected);
                owner.EmitOrderedTailMoves([], constants);
                prior = EmitBranchCall(notify, at);
                ReloadOutgoingY(1, 0);
                ClearDetailSlots(1);
                EmitBranchCall(close, prior);
                Mark(done);
                EmitProjectedEventReply(reply.Value, 3);
            };

            EventOptionConstructor? Read(Expr expression) =>
                expression is Expr.Match
                {
                    Pattern: Erlang.Pattern.Variable bound, Value: Expr.Call
                    {
                        Arguments: [
                    var parameter, Expr.Variable supplied, Expr.List
                        {
                            Tail: null, Items: [
                        Expr.Tuple { Items: [Expr.Literal key, Expr.FunctionReference reference] }]
                        }]
                    } call
                }
                && supplied.Name == closure.Name && entries.TryGetValue((reference.Name, reference.Arity), out int entry)
                && TryFoldSourceConstant(parameter, out var value) && TryResolveOrdinaryCallTarget(call, out _)
                    ? new(
                        call,
                        bound,
                        value,
                        key.Value,
                        reference,
                        entry
                    ) : null;

            void BuildOption(EventOptionConstructor plan, int register)
            {
                owner.EmitDeclaredFunctionReference(plan.Option, plan.Entry, register);
                owner.EmitTupleHeader(XRegisterTag, 2, register);
                owner.LiteralOperand(plan.Key);
                owner.Operand(XRegisterTag, register);
                EmitWindowSingleton(XRegisterTag, register, 2);
                ReloadOutgoingY(0, 1);
            }
        }
    }
}
