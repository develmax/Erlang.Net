using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private Action? ReadPreparedPairList(
            Expr.List list,
            string computed,
            Dictionary<string, int> slots,
            int destination
        )
        {
            if (list.Items is not [
                    Expr.Tuple { Items: [Expr.Literal { Value: Atom tag }, Expr.Variable field] }, ..]
                || field.Name != computed || destination < 1)
            {
                return null;
            }

            var prefix = new List<Term>();
            foreach (var item in list.Items.Skip(1))
            {
                if (!TryFoldSourceConstant(item, out var literal))
                {
                    return null;
                }

                prefix.Add(literal);
            }
            prefix.Reverse();

            if (list.Tail is Expr.Variable rest && slots.TryGetValue(rest.Name, out int tail))
            {
                // The constructed pair consumes X0. Build the constant cells
                // first in X1, walking backwards from the still-live tail.
                return () =>
                {
                    EmitOwnedRecordHeap(3 + ConsHeapWords * list.Items.Count, 1);
                    int source = tail;
                    int sourceTag = YRegisterTag;
                    foreach (var item in prefix)
                    {
                        owner.instructions.WriteByte(PutList);
                        owner.LiteralOperand(item);
                        owner.Operand(sourceTag, source);
                        owner.Operand(XRegisterTag, 1);
                        sourceTag = XRegisterTag;
                        source = 1;
                    }
                    EmitWrappingPair(tag, 0);
                    owner.Op(PutList, XRegisterTag, 0);
                    owner.Operand(sourceTag, source);
                    owner.Operand(XRegisterTag, destination);
                };
            }

            Term suffix = Nil.Value;
            if (list.Tail is not null && !TryFoldSourceConstant(list.Tail, out suffix))
            {
                return null;
            }

            foreach (var item in prefix)
            {
                suffix = new Cons(item, suffix);
            }

            return () =>
            {
                EmitOwnedRecordHeap(3 + ConsHeapWords, 1);
                EmitWrappingPair(tag, 0);
                owner.Op(PutList, XRegisterTag, 0);
                owner.LiteralOperand(suffix);
                owner.Operand(XRegisterTag, destination);
            };
        }

        private static Expr.Call? ReadPairAppendCall(Expr expression) => expression switch
        {
            Expr.Binary { Operator: ErlangOperators.Append } append => ReadLocatedAppend(append),
            Expr.Call { Module: ErlangModuleNames.Module, Function: ErlangOperators.Append, DynamicRemote: false, Arguments.Count: 2 } call => call,
            _ => null
        };

        private Action<BeamSourceLocation>? PlanPairConsExit(
            IReadOnlyList<Expr> steps,
            Erlang.Pattern.Variable[] bound,
            Dictionary<string, int> slots,
            Expr.Call producer
        )
        {
            if (steps is not [..,
                Expr.Match
                {
                    Pattern: Erlang.Pattern.Variable list,
                    Value: Expr.List { Items: [Expr.Variable head], Tail: Expr.Variable tail }
                },
                Expr.Call { Arguments: [Expr.Variable key, var second] } finish]
                || !DistinctBindings([.. bound, list]) || !slots.TryGetValue(head.Name, out int member)
                || key.Name != bound[^2].Name || !TryResolveOrdinaryCallTarget(finish, out _))
            {
                return null;
            }

            int size = slots.Count;
            string value = bound[^1].Name;
            if (steps.Count == 2 && second is Expr.Variable argument && argument.Name == list.Name && tail.Name == value)
            {
                return previous =>
                {
                    var live = new Dictionary<string, int>(StringComparer.Ordinal) { [head.Name] = member };
                    int frame = CompactCallSlots(live, size);
                    var at = EmitBranchCall(producer, previous);
                    EmitOwnedRecordHeap(ConsHeapWords, 1);
                    owner.EmitTuplePart(0, 1, 1);
                    EmitBranchCons(() => owner.Operand(YRegisterTag, live[head.Name]), 1, 1);
                    owner.EmitTuplePart(0, 0, 0);
                    EmitRetiredBranch(finish, frame, at);
                };
            }

            if (steps is not [Expr.Match { Pattern: Erlang.Pattern.Variable middle, Value: var join }, _, _]
                || !DistinctBindings([.. bound, list, middle]) || middle.Name != tail.Name
                || ReadPairAppendCall(join) is not { Arguments: [Expr.Variable first, Expr.Variable right] } append
                || first.Name != value || !slots.TryGetValue(right.Name, out int before)
                || ReadPairAppendCall(second) is not { Arguments: [Expr.Variable prepended, Expr.Variable after] } extend
                || prepended.Name != list.Name || !slots.TryGetValue(after.Name, out int last)
                || before == member || last == member || last == before)
            {
                return null;
            }

            int[] expired = Enumerable.Range(0, size).Where(i => i != before && i != member && i != last).ToArray();
            if (expired.Length == 0)
            {
                return null;
            }

            // Both appends may raise. Do not reassociate them. The first
            // component is needed after both calls, so retain the whole pair
            // and sink the projection into the final argument setup.
            return previous =>
            {
                owner.EmitSlotKills(expired);
                var at = EmitBranchCall(producer, previous);
                owner.EmitTuplePart(0, 1, 1);
                int kept = expired[^1];
                SaveOutgoingX(0, kept);
                Load(before, 2);
                owner.MoveToX0(XRegisterTag, 1);
                owner.MoveRegister(
                    XRegisterTag,
                    2,
                    XRegisterTag,
                    1
                );
                owner.EmitSlotKills([before]);
                at = EmitBranchCall(append, at);
                EmitOwnedRecordHeap(ConsHeapWords, 1);
                EmitBranchCons(() => owner.Operand(YRegisterTag, member), 0, 0);
                Load(last, 1);
                var live = new Dictionary<string, int>(StringComparer.Ordinal) { [key.Name] = kept };
                int frame = CompactCallSlots(live, size);
                at = EmitBranchCall(extend, at);
                EmitSavedRecordField(live[key.Name], 0, 1);
                owner.Op(Swap, XRegisterTag, 0);
                owner.Operand(XRegisterTag, 1);
                EmitRetiredBranch(finish, frame, at);
            };
        }

        private bool TryEmitPreparedPairCalls(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || owner.receiveScratchRegisters is not null
                || function.Arity >= FirstReservedXRegister || function.Clauses is not [
                    {
                        Guard: null, Patterns: var parameters, Body: Expr.Sequence
                        {
                            Items: [
                        Expr.Match { Pattern: Erlang.Pattern.Variable computed, Value: Expr.Call initial },
                        Expr.Match
                            {
                                Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable key, Erlang.Pattern.Variable value] },
                                Value: Expr.Call { Arguments: [.., Expr.List options] } producer
                            }, ..] items
                        }
                    }]
                || !IndependentVariables(parameters) || parameters.Any(IsWildcard)
                || initial.Arguments.Count >= FirstReservedXRegister || producer.Arguments.Count >= FirstReservedXRegister
                || !HasOrdinaryClosedTryTarget(producer) || !HasFixedTupleCallResult(producer, 2))
            {
                return false;
            }

            Erlang.Pattern.Variable[] bound = [.. parameters.Cast<Erlang.Pattern.Variable>(), computed, key, value];
            string[] inputs = parameters.Cast<Erlang.Pattern.Variable>().Select(variable => variable.Name).ToArray();
            string[] stored = inputs.Reverse().ToArray();
            var slots = stored.Select((name, i) => (name, i)).ToDictionary(item => item.name, item => item.i, StringComparer.Ordinal);
            int destination = producer.Arguments.Count - 1;
            if (!DistinctBindings(bound) || ReadEntryCall(initial, inputs) is not { } prepare
                || ReadEntryCall(
                    producer,
                    [],
                    stored,
                    preparedOperand: destination
                ) is not { } invoke
                || ReadPreparedPairList(
                    options,
                    computed.Name,
                    slots,
                    destination
                ) is not { } build
                || PlanPairConsExit(
                    items.Skip(2).ToArray(),
                    bound,
                    slots,
                    producer
                ) is not { } continuation)
            {
                return false;
            }

            EmitBranchFrame(function.Arity, 0);
            EmitEntryCall(prepare);
            build();
            owner.EmitOrderedTailMoves(invoke.Moves, invoke.Constants, invoke.SavedInputs);
            continuation(CallLocation(initial, location));

            return true;
        }
    }
}
