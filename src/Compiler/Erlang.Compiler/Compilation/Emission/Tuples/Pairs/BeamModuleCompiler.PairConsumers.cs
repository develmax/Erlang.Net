using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitPairConsumers(FunctionDefinition function, int failure)
        {
            if (recursiveClosure is not null)
            {
                return false;
            }
            if (function.Clauses.Count != 1)
            {
                return TryEmitSelectiveListEffect(function, failure);
            }

            var row = function.Clauses[0];
            if (row.Guard is not null || !IndependentVariables(row.Patterns))
            {
                return false;
            }

            var args = row.Patterns.Cast<Erlang.Pattern.Variable>().ToArray();
            if (!DistinctBindings(args))
            {
                return false;
            }
            if (args.Length == 1 && row.Body is Expr.Sequence { Items.Count: > 2 } sequence)
            {
                return TryEmitClosureChain(args[0], sequence);
            }

            Expr expression = row.Body;
            Expr.Call? prepare = null;
            Erlang.Pattern.Variable[] scope = args;
            var inputs = args;
            if (args.Length == 2 && expression is Expr.Sequence
                {
                    Items: [
                    Expr.Match { Pattern: Erlang.Pattern.Variable added, Value: Expr.Call { Arguments.Count: 0 } read },
                    Expr.Case choice]
                })
            {
                if (!DistinctBindings(args[0], args[1], added) || !TryResolveOrdinaryCallTarget(read, out _))
                {
                    return false;
                }

                expression = choice;
                prepare = read;
                scope = [.. args, added];
                inputs = [args[0], added, args[1]];
            }

            if (inputs.Length < 2 || expression is not Expr.Case
                {
                    Value: Expr.Call
                    { Arguments: [Expr.Literal prefix, Expr.Literal marker, ..] } produce, Clauses: [
                    { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom missing }], Body: var result },
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable first, Erlang.Pattern.Variable second] }],
                        Body: Expr.Call
                        {
                            Arguments: [Expr.Variable target, Expr.Literal format,
                                Expr.List { Items: [Expr.Variable item], Tail: null }]
                        } consume
                    }]
                } decision
                || !DistinctBindings([.. scope, first, second]) || !MatchesVariables(produce.Arguments.Skip(2).ToArray(), inputs)
                || first.Name != target.Name || second.Name != item.Name || !AttributeLiteral.TryNormalizeConstant(result, out var fallback)
                || !TryResolveOrdinaryCallTarget(produce, out _) || !TryResolveOrdinaryCallTarget(consume, out _))
            {
                return false;
            }

            int alternative = Label();
            int miss = Label();
            int size = prepare is null ? 0 : 2;
            var at = location;
            if (prepare is null)
            {
                EmitFrameAllocation(args.Length, 0);
                for (int start = args.Length - 2; start < args.Length; start++)
                {
                    for (int index = start; index >= 0; index -= 2)
                    {
                        owner.MoveRegister(
                            XRegisterTag,
                            index,
                            XRegisterTag,
                            index + 2
                        );
                        if (index == 1)
                        {
                            owner.EmitConstant(marker.Value, 1);
                        }
                    }
                }
            }
            else
            {
                EmitBranchFrame(2, 0);
                at = EmitBranchCall(prepare, at);
                ReloadOutgoingY(1, 2);
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    3
                );
                owner.EmitConstant(marker.Value, 1);
                ReloadOutgoingY(0, 4);
                owner.EmitSlotKills([0, 1]);
            }
            owner.EmitConstant(prefix.Value, 0);
            at = EmitBranchCall(produce, at);
            owner.Op(IsTuple, LabelTag, alternative);
            owner.Operand(XRegisterTag, 0);
            owner.Op(TestArity, LabelTag, miss);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 2);
            EmitOwnedRecordHeap(ConsHeapWords, 1);
            owner.EmitTuplePart(0, 1, 1);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 1), null, 2);
            owner.EmitTuplePart(0, 0, 0);
            owner.EmitConstant(format.Value, 1);
            EmitBranchTail(consume, size, at);
            Mark(alternative);
            owner.EmitAtomTest(0, missing.Name, miss);
            owner.EmitConstant(fallback, 0);
            owner.EmitFrameReturn(size);
            Mark(miss);
            EmitCaseEnd(CaseSourceLocation(decision));

            return true;
        }

        private bool TryEmitClosureChain(Erlang.Pattern.Variable input, Expr.Sequence sequence)
        {
            if (!AttributeLiteral.TryNormalizeConstant(sequence.Items[^1], out var result))
            {
                return false;
            }

            var actions = new List<(Expr.Fun Closure, Expr.Call Read, Term Key, Expr.Call Apply)>();
            foreach (var item in sequence.Items.SkipLast(1))
            {
                if (item is not Expr.Call
                    {
                        Arguments: [Expr.Fun { SelfName: null } callback,
                        Expr.Call { Arguments: [Expr.Variable source, var key] } query]
                    } apply
                    || input.Name != source.Name || !HasClosureInputs(callback, [input])
                    || !AttributeLiteral.TryNormalizeConstant(key, out var selector)
                    || !TryResolveOrdinaryCallTarget(query, out _) || !TryResolveOrdinaryCallTarget(apply, out _))
                {
                    return false;
                }

                actions.Add((callback, query, selector, apply));
            }

            owner.Op(AllocateHeap, BeamWire.UnsignedTag, 2);
            owner.EmitClosureHeap(0, 1, 1);
            SaveOutgoingX(0, 1);
            var at = location;
            for (int index = 0; index < actions.Count; index++)
            {
                var action = actions[index];
                bool last = index == actions.Count - 1;
                if (index != 0)
                {
                    owner.EmitClosureAllocation(0, 0, 1);
                }
                EmitGeneralClosure(action.Closure, heapChecked: true, destinationTag: YRegisterTag);
                owner.EmitConstant(action.Key, 1);
                if (index != 0)
                {
                    ReloadOutgoingY(1, 0);
                }
                if (last)
                {
                    owner.MoveRegister(
                        YRegisterTag,
                        0,
                        YRegisterTag,
                        1
                    );
                    EmitRangeTrim(1, 1);
                }

                at = EmitBranchCall(action.Read, at);
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    1
                );
                ReloadOutgoingY(0, 0);
                if (last)
                {
                    EmitRangeTrim(1, 0);
                }
                else
                {
                    owner.EmitSlotKills([0]);
                }
                at = EmitBranchCall(action.Apply, at);
            }

            owner.EmitConstant(result, 0);
            owner.EmitFrameReturn();

            return true;
        }

        private bool TryEmitSelectiveListEffect(FunctionDefinition function, int failure)
        {
            if (function.Clauses is not [
                { Guard: null, Patterns: [Erlang.Pattern.Variable m, Erlang.Pattern.Variable n, var empty], Body: var result },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable a, Erlang.Pattern.Variable b, Erlang.Pattern.List
                    {
                        Items: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable item] }],
                        Tail: Erlang.Pattern.Variable rest
                    }],
                    Body: Expr.Sequence { Items: [Expr.Call apply, Expr.Call { Module: null, DynamicRemote: false } loop] }
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable x, Erlang.Pattern.Variable y, Erlang.Pattern.List
                    { Items: [var any], Tail: Erlang.Pattern.Variable remaining }],
                    Body: Expr.Call { Module: null, DynamicRemote: false } skip
                }]
                || !IndependentVariables([m, n]) || !IsEmptyListPattern(empty) || !IsWildcard(any)
                || !DistinctBindings(
                    a,
                    b,
                    item,
                    rest
                ) || !DistinctBindings(x, y, remaining)
                || !MatchesVariables(
                    apply.Arguments,
                    a,
                    b,
                    item
                ) || !TryResolveOrdinaryCallTarget(apply, out _)
                || !MatchesVariables(
                    loop.Arguments,
                    a,
                    b,
                    rest
                ) || !MatchesVariables(
                    skip.Arguments,
                    x,
                    y,
                    remaining
                )
                || loop.Function != function.Name || skip.Function != function.Name
                || !entries.TryGetValue((function.Name, 3), out int entry) || !AttributeLiteral.TryNormalizeConstant(result, out var value))
            {
                return false;
            }

            int next = Label();
            int end = Label();
            owner.EmitNonemptyList(2, end);
            owner.EmitListParts(
                2,
                XRegisterTag,
                3,
                XRegisterTag,
                2
            );
            owner.EmitCatchTagTest(3, tag.Name, next);
            EmitFrameAllocation(4, 3);
            SaveOutgoingX(2, 0);
            SaveOutgoingX(1, 1);
            SaveOutgoingX(0, 2);
            owner.EmitTuplePart(3, 1, 2);
            EmitBranchCall(apply, location);
            ReloadOutgoingY(0, 2);
            ReloadOutgoingY(1, 1);
            ReloadOutgoingY(2, 0);
            EmitTailLocal(owner.LocalCallTarget(function.Name, 3, entry), 3, 3);
            Mark(next);
            EmitTailLocal(owner.LocalCallTarget(function.Name, 3, entry), 3, null);
            Mark(end);
            owner.EmitNilTest(XRegisterTag, 2, failure);
            owner.EmitConstant(value, 0);
            owner.instructions.WriteByte(BeamEmissionFormat.Return);

            return true;
        }
    }
}
