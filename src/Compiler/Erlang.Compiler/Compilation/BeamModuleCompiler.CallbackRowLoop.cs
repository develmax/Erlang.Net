using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // A closed spine of tagged rows permits deferred field reads and
        // call_fun2 safe only after proving both callback arities for each
        // element of every incoming list. Tails preserve this invariant.
        private bool HasCallbackRowInputs(
            FunctionDefinition function,
            Expr.Call recurrence,
            EventRecord row,
            int action,
            int consumer
        )
        {
            bool seeded = false;

            return HasOnlyLocalCalls(
                function,
                1,
                (caller, site) =>
                {
                    if (ReferenceEquals(site, recurrence))
                    {
                        return true;
                    }

                    if (!HasKnownArgumentBinding(
                        caller,
                        site,
                        0,
                        IsRowList
                    ))
                    {
                        return false;
                    }

                    seeded = true;

                    return true;
                }
            ) && seeded;

            bool IsRowList(Expr expression) =>
                expression is Expr.List { Tail: null } list && list.Items.All(item =>
                    ReadProviderTuple(item) is { Items: [Expr.Literal { Value: Atom tag }, ..] } tuple
                    && tag.Equals(row.Tag) && tuple.Items.Count == row.Count
                    && IsCallback(tuple.Items[action], 0) && IsCallback(tuple.Items[consumer], 1));

            static bool IsCallback(Expr e, int arity) =>
                e is Expr.Fun { Clauses.Count: > 0 } callback
                && callback.Clauses.All(clause => clause.Patterns.Count == arity);
        }

        private bool TryEmitCallbackRowLoop(FunctionDefinition function)
        {
            if (function.Arity != 1 || !CanEmitClosedTryTuple(function) || function.IsInlineFailure
                || function.Clauses is not [
                { Guard: null, Patterns: [var empty], Body: var end },
                {
                    Guard: null, Patterns: [Erlang.Pattern.List { Items: [var head], Tail: Erlang.Pattern.Variable tail }],
                    Body: Expr.Sequence
                    {
                        Items: [
                                Expr.Call { Arguments: [var prefix, Expr.List { Tail: null } list] } initial,
                                Expr.Case
                        {
                            Value: Expr.Apply
                            {
                                Function: Expr.Variable consumer,
                                Arguments: [Expr.Catch
                                {
                                    Operand: Expr.Apply { Function: Expr.Variable action, Arguments.Count: 0 } invoke
                                }]
                            } consume
                        } decision,
                                Expr.Call recur]
                    }
                }]
                || !IsEmptyListPattern(empty) || !TryFoldSourceConstant(end, out var result)
                || ReadEventRecord(head) is not { Alias: null } record || IsWildcard(tail) || record.Fields.ContainsKey(tail.Name)
                || list.Items.Count == 0 || list.Items.Count >= FirstReservedXRegister
                || !record.Fields.TryGetValue(action.Name, out int run) || !record.Fields.TryGetValue(consumer.Name, out int inspect)
                || run == inspect || !BindColumnCall(ref initial) || !TryFoldSourceConstant(prefix, out var opening)
                || !HasOrdinaryClosedTryTarget(recur) || recur.Function != function.Name || !MatchesVariables(recur.Arguments, tail)
                || decision.Clauses.Count < 2)
            {
                return false;
            }

            var columns = new List<int>();
            foreach (var field in list.Items)
            {
                if (field is not Expr.Variable read || !record.Fields.TryGetValue(read.Name, out int index))
                {
                    return false;
                }

                columns.Add(index);
            }

            var alternatives = new SortedDictionary<Atom, (Term Prefix, Expr.Call Call)>(AtomDispatchOrder);
            foreach (var arm in decision.Clauses)
            {
                if (arm is not
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Tuple
                        {
                            Items: [Erlang.Pattern.Literal { Value: Atom key }, Erlang.Pattern.Variable value]
                        }]
                    }
                    || IsWildcard(value) || record.Fields.ContainsKey(value.Name) || value.Name == tail.Name)
                {
                    return false;
                }

                var effect = arm.Body is Expr.Sequence { Items: [var first, Expr.Literal] } ? first : arm.Body;
                if (effect is not Expr.Call { Arguments: [var template, Expr.List { Items: [Expr.Variable read], Tail: null }] } call
                    || value.Name != read.Name || !TryFoldSourceConstant(template, out var message) || !BindColumnCall(ref call)
                    || !alternatives.TryAdd(key, (message, call)))
                {
                    return false;
                }
            }

            if (!HasCallbackRowInputs(
                function,
                recur,
                record,
                run,
                inspect
            ))
            {
                return false;
            }

            int handler = Label();
            var arms = alternatives.Select(pair => (pair.Key, pair.Value, Entry: Label())).ToArray();
            int resume = Label();
            int done = Label();
            int invalid = Label();

            owner.EmitNonemptyList(0, done);
            EmitFrameAllocation(1, 3, columns.Count * ConsHeapWords);
            EmitFrameInitialization(2, 3);
            owner.EmitListParts(
                0,
                YRegisterTag,
                1,
                YRegisterTag,
                0
            );
            for (int i = 0; i < columns.Count; i++)
            {
                owner.EmitTuplePart(
                    1,
                    columns[i],
                    i,
                    YRegisterTag
                );
            }

            for (int i = columns.Count - 1; i >= 0; i--)
            {
                EmitFormatCons(
                    XRegisterTag,
                    i,
                    i + 1 == columns.Count ? null : XRegisterTag,
                    i + 1,
                    Math.Max(i, 1)
                );
            }

            owner.EmitConstant(opening, 0);
            var previous = EmitBranchCall(initial, location);

            // Only the inner call is protected. Keep the row until the
            // consumer has been extracted, then kill its slot before the call.
            owner.EmitTuplePart(
                1,
                run,
                0,
                YRegisterTag
            );
            EnterCatch(2, handler);
            EmitKnownCallback(invoke, previous);
            EndCatch(2, handler);
            owner.EmitTuplePart(
                1,
                inspect,
                1,
                YRegisterTag
            );
            owner.EmitSlotKills([1]);
            EmitKnownCallback(consume with
            {
                SourceLine = Math.Max(consume.SourceLine, decision.SourceLine)
            }, location);

            EmitTupleArityGuard(0, 2, invalid);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitTuplePart(0, 1, 2);
            EmitAtomMatrixSelection(1, invalid, arms.Select(arm => (arm.Key, arm.Entry)));
            for (int i = arms.Length - 1; i >= 0; i--)
            {
                var arm = arms[i];
                Mark(arm.Entry);
                EmitOwnedRecordHeap(ConsHeapWords, 3);
                EmitFormatCons(
                    XRegisterTag,
                    2,
                    null,
                    0,
                    1
                );
                owner.EmitConstant(arm.Value.Prefix, 0);
                EmitBranchCall(arm.Value.Call, location);
                if (i > 0)
                {
                    JumpTo(resume);
                }
            }

            Mark(resume);
            ReloadOutgoingY(0, 0);
            EmitProtectedProjectionTail(recur, 3, location);
            Mark(done);
            owner.EmitConstant(result, 0);
            owner.instructions.WriteByte(Return);
            EmitBinaryCaseFailure(decision, invalid, 0);

            return true;
        }
    }
}
