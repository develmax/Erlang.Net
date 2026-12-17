using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitIndexedEffects(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || owner.IsDeclaredNative((function.Name, function.Arity)) || function.Arity < 3 || function.Arity >= FirstReservedXRegister
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: var inputs, Body: Expr.Sequence
                        {
                            Items: [
                    Expr.Case
                            {
                                Value: Expr.Variable selector, Clauses: [..,
                                {
                                    Guard: var guard,
                                    Patterns: [Erlang.Pattern.Variable integer]
                                }]
                            } decision, var result]
                        }
                    }]
                || !IndependentVariables(inputs, integer) || inputs.Any(IsWildcard) || IsWildcard(integer)
                || !IsUnaryEntryTest(guard, AutoImportNames.IsInteger, integer) || !TryFoldSourceConstant(result, out var answer))
                return false;

            var parameters = inputs.Cast<Erlang.Pattern.Variable>().ToArray();
            int slots = parameters.Length - 1;
            int chosen = slots - 1;
            if (parameters[chosen].Name != selector.Name || decision.Clauses.Count < 3)
                return false;

            var saved = parameters.Where((_, i) => i != chosen).ToArray();
            var effects = new List<(Atom? Key, Atom Tag, Expr.Call Prepare, Expr.Call Action)>();
            foreach (var clause in decision.Clauses)
            {
                bool numeric = ReferenceEquals(clause, decision.Clauses[^1]);
                Atom? key = (clause.Patterns[0] as Erlang.Pattern.Literal)?.Value as Atom;
                if (!numeric && (key is null || clause.Guard is not null || effects.Any(row => key.Equals(row.Key)))
                    || clause.Body is not Expr.Sequence
                    {
                        Items: [Expr.Call
                        {
                            Arguments: [Expr.Variable handle, Expr.Tuple
                            {
                                Items: [Expr.Literal { Value: Atom tag }, Expr.Variable value]
                            }]
                        } prepare, Expr.Call action]
                    }
                    || handle.Name != saved[^2].Name || (numeric ? value.Name != selector.Name && value.Name != integer.Name : value.Name != saved[^1].Name)
                    || !MatchesVariables(action.Arguments, numeric ? saved : saved[..^1])
                    || !TryResolveOrdinaryCallTarget(prepare, out _) || !TryResolveOrdinaryCallTarget(action, out _))
                    return false;

                effects.Add((key, tag, prepare, action));
            }

            var branches = effects.Take(effects.Count - 1).Reverse().Select(row => (Row: row, Destination: Label())).ToArray();
            int number = Label();
            int done = Label();
            int invalid = Label();
            EmitFrameAllocation(parameters.Length, slots);
            SaveOutgoingX(slots, 0);
            for (int i = chosen - 1; i >= 0; i--)
                SaveOutgoingX(i, slots - 1 - i);

            EmitAtomMatrixSelection(
                chosen,
                number,
                branches.Select(row => (row.Row.Key!, row.Destination))
                .OrderBy(row => row.Item1, Comparer<Atom>.Create(CompareAtoms))
            );
            foreach (var (row, destination) in branches)
            {
                Mark(destination);
                Action(
                    row.Tag,
                    row.Prepare,
                    row.Action,
                    false
                );
                owner.Op(Jump, LabelTag, done);
            }

            Mark(number);
            EmitProjectionTest(IsInteger, chosen, invalid);
            Action(
                effects[^1].Tag,
                effects[^1].Prepare,
                effects[^1].Action,
                true
            );
            Mark(done);
            owner.EmitConstant(answer, 0);
            owner.EmitFrameReturn(slots);
            Mark(invalid);
            if (CaseSourceLocation(decision) is { } at)
                owner.EmitLine(at);

            owner.Op(CaseEnd, XRegisterTag, chosen);

            return true;

            void Action(
                Atom tag,
                Expr.Call prepare,
                Expr.Call action,
                bool numeric
            )
            {
                EmitOwnedRecordHeap(3, numeric ? chosen + 1 : 0);
                owner.EmitTagMatchTuple(1, (AtomTag, owner.Intern(tag.Name)), numeric ? (XRegisterTag, chosen) : (YRegisterTag, 0));
                if (!numeric)
                    ClearDetailSlots(0);

                ReloadOutgoingY(1, 0);
                var previous = EmitBranchCall(prepare, location);
                for (int slot = numeric ? 0 : 1; slot < slots; slot++)
                    ReloadOutgoingY(slot, slots - slot - 1);

                EmitFrameInitialization(numeric ? 0 : 1, slots);
                EmitBranchCall(action, previous);
            }
        }

        private bool TryEmitBoundedReadLoop(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || owner.IsDeclaredNative((function.Name, function.Arity)) || function.Clauses is not [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Variable a, Erlang.Pattern.Variable b, Erlang.Pattern.Variable state, Erlang.Pattern.Variable limit],
                        Body: Expr.Case
                        {
                            Value: Expr.Call { Arguments: [Expr.Variable handle, var query] } probe, Clauses: [
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Tuple
                                {
                                    Items: [Erlang.Pattern.Literal { Value: Atom found },
                                Erlang.Pattern.Variable value]
                                }], Body: Expr.If
                                {
                                    Clauses: [
                                    {
                                        Guard: Expr.Binary
                                        {
                                            Operator: ErlangOperators.Greater, Left: Expr.Variable position,
                                            Right: Expr.Variable bound
                                        }, Body: var exhausted
                                    },
                                    {
                                        Guard: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }, Body: Expr.Sequence
                                        {
                                            Items: [
                                        Expr.Match
                                            {
                                                Pattern: Erlang.Pattern.Variable size, Value: Expr.Call
                                                {
                                                    Arguments: [
                                            Expr.Variable from, Expr.Variable end, var step]
                                                } calculate
                                            }, Expr.Case decision]
                                        }
                                    }]
                                }
                            },
                            { Guard: null, Patterns: [Erlang.Pattern.Variable ignored], Body: var fallback }]
                        }
                    }]
                || !DistinctBindings(
                    a,
                    b,
                    state,
                    limit,
                    value,
                    size
                ) || !IndependentVariables(
                    [ignored],
                    a,
                    b,
                    state,
                    limit
                )
                || state.Name != handle.Name || position.Name != value.Name || limit.Name != bound.Name || from.Name != value.Name || end.Name != limit.Name
                || decision is not
                {
                    Value: Expr.Call read, Clauses: [
                    { Guard: null, Patterns: [Erlang.Pattern.Literal scalar], Body: var empty },
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Tuple
                        {
                            Items: [Erlang.Pattern.Literal { Value: Atom failed },
                        Erlang.Pattern.Variable discarded]
                        }], Body: var error
                    },
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Tuple
                        {
                            Items: [Erlang.Pattern.Literal { Value: Atom good },
                        Erlang.Pattern.Variable payload]
                        }], Body: Expr.Case
                        {
                            Value: Expr.Call send, Clauses: [
                            { Guard: null, Patterns: [Erlang.Pattern.Literal stop], Body: var other },
                            { Guard: null, Patterns: [Erlang.Pattern.Variable any], Body: Expr.Call again }]
                        }
                    }]
                }
                || failed.Equals(good) || scalar.Value is TupleTerm || !DistinctBindings(
                    a,
                    b,
                    state,
                    limit,
                    value,
                    size,
                    payload
                )
                || !IndependentVariables(
                    [discarded],
                    a,
                    b,
                    state,
                    limit,
                    value,
                    size
                ) || !IndependentVariables(
                    [any],
                    a,
                    b,
                    state,
                    limit,
                    value,
                    size,
                    payload
                )
                || !MatchesVariables(read.Arguments, state, size) || !MatchesVariables(
                    send.Arguments,
                    a,
                    b,
                    payload
                )
                || !MatchesVariables(
                    again.Arguments,
                    a,
                    b,
                    state,
                    limit
                )
                || !new[] { probe, calculate, read, send, again }.All(call => TryResolveOrdinaryCallTarget(call, out _))
                || !TryFoldSourceConstant(query, out var mode) || !TryFoldSourceConstant(step, out var increment) || !TryFoldSourceConstant(other, out var alternate)
                || !TryFoldSourceConstant(fallback, out var done) || !new[] { exhausted, empty, error }.All(node => TryFoldSourceConstant(node, out var term) && term.Equals(done)))
                return false;

            int process = Label();
            int loop = Label();
            int terminal = Label();
            int finish = Label();
            int invalid = Label();
            int slots = function.Arity;
            EmitFrameAllocation(slots, slots);
            for (int slot = 0; slot < slots; slot++)
                SaveOutgoingX(slots - 1 - slot, slot);

            owner.EmitConstant(mode, 1);
            owner.MoveToX0(XRegisterTag, 2);
            var at = EmitBranchCall(probe, location);
            EmitDetailRecordTest(
                0,
                2,
                found,
                finish
            );
            owner.EmitTuplePart(0, 1, 0);
            owner.Op(IsGreaterOrEqual, LabelTag, finish);
            owner.Operand(YRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            owner.EmitConstant(increment, 2);
            ReloadOutgoingY(0, 1);
            at = EmitBranchCall(calculate, at);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            ReloadOutgoingY(1, 0);
            at = EmitBranchCall(read, at);
            EmitProjectionTest(IsTuple, 0, terminal);
            owner.Op(TestArity, LabelTag, invalid);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.EmitTuplePart(0, 0, 1);
            EmitTagPair(
                1,
                failed,
                finish,
                good,
                process,
                invalid
            );
            Mark(process);
            owner.EmitTuplePart(0, 1, 2);
            ReloadOutgoingY(2, 1);
            ReloadOutgoingY(3, 0);
            at = EmitBranchCall(send, at);
            owner.Op(ExactEqualTest, LabelTag, loop);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(stop.Value);
            owner.EmitConstant(alternate, 0);
            owner.EmitFrameReturn(slots);
            Mark(loop);
            for (int slot = 0; slot < slots; slot++)
                ReloadOutgoingY(slot, slots - slot - 1);

            EmitProtectedProjectionTail(again, slots, at);
            Mark(terminal);
            owner.Op(ExactEqualTest, LabelTag, invalid);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(scalar.Value);
            Mark(finish);
            owner.EmitConstant(done, 0);
            owner.EmitFrameReturn(slots);
            Mark(invalid);
            EmitCaseEnd(CaseSourceLocation(decision));

            return true;
        }
    }
}
