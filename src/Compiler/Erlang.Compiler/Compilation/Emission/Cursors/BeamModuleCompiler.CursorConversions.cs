using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record CaughtCursor(
            EntryCall[] Convert,
            byte Test,
            Erlang.Pattern.Variable Result,
            Expr Body,
            CursorFault Failure
        );

        private CaughtCursor? ReadCaughtCursor(
            Expr expression,
            Erlang.Pattern.Variable item,
            Erlang.Pattern.Variable start,
            HashSet<string> names
        )
        {
            if (expression is not Expr.Case
                {
                    Value: Expr.Catch { Operand: Expr.Call call }, Clauses: [
                    { Guard: Expr.Call guard, Patterns: [Erlang.Pattern.Variable value], Body: var success },
                    { Guard: null, Patterns: [var ignored], Body: var fail }
                    ]
                }
                || !AcceptsFreshDiscards(names, ignored) || !BindOnce(names, value)
                || guard.Function is not (AutoImportNames.IsFloat or AutoImportNames.IsAtom)
                || !IsDirectStateBif(guard, guard.Function, value.Name)
                || ReadCursorFault(fail, start) is not { } fault)
            {
                return null;
            }

            EntryCall[]? chain = ReadProjectionChain(call, item.Name);
            if (chain is null && call is { Function: AutoImportNames.ListToFloat, DynamicRemote: false, Arguments: [var argument] }
                && owner.ResolvesErlangBif(call))
            {
                EntryCall[]? inner = argument is Expr.Variable same && same.Name == item.Name ? [] : ReadProjectionChain(argument, item.Name);
                if (inner is not null)
                {
                    chain = [.. inner, new EntryCall(
                        call,
                        ErlangModuleNames.Module,
                        [],
                        []
                    )];
                }
            }

            return chain is null ? null :
                new(
                    chain,
                    guard.Function == AutoImportNames.IsFloat ? IsFloat : IsAtom,
                    value,
                    success,
                    fault
                );
        }

        private BeamSourceLocation EmitCaughtCursor(
            CaughtCursor plan,
            int handler,
            int failed,
            BeamSourceLocation previous,
            int input = 0,
            bool save = false
        )
        {
            int finish = Label();
            owner.Op(CatchEnter, YRegisterTag, handler);
            owner.Operand(LabelTag, finish);
            if (input != 0)
            {
                owner.MoveToX0(XRegisterTag, input);
            }
            var at = EmitProjectionChain(plan.Convert, previous);
            Mark(finish);
            owner.Op(CatchEnd, YRegisterTag, handler);
            if (save)
            {
                SaveOutgoingX(0, handler);
            }
            owner.Op(plan.Test, LabelTag, failed);
            owner.Operand(save ? YRegisterTag : XRegisterTag, save ? handler : 0);

            return at;
        }

        private static (long Low, long High)? ReadCursorInterval(Expr? guard, Erlang.Pattern.Variable variable)
        {
            if (guard is null || PredicateConjuncts(guard).ToArray() is not [var first, var second]
                || ReadInclusiveListIntegerBound(first, variable.Name, true) is not long low
                || ReadInclusiveListIntegerBound(second, variable.Name, false) is not long high || low > high)
            {
                return null;
            }

            return (low, high);
        }

        private void EmitCursorInterval(int input, (long Low, long High) bounds, int failure)
        {
            owner.Op(IsGreaterOrEqual, LabelTag, failure);
            owner.Operand(XRegisterTag, input);
            owner.LiteralOperand(Term.I(bounds.Low));
            owner.Op(IsGreaterOrEqual, LabelTag, failure);
            owner.LiteralOperand(Term.I(bounds.High));
            owner.EmitTypedRegister(input, AnyTypeBits, lower: bounds.Low);
        }

        private sealed record CursorFinish(EntryCall[]? Chain, CaughtCursor? Protected, CursorToken Token);

        private CursorFinish? ReadCursorFinish(Clause row)
        {
            if (row is not
                {
                    Guard: null, Patterns: [
                        Erlang.Pattern.Variable input, Erlang.Pattern.Variable run, Erlang.Pattern.Variable stack,
                        Erlang.Pattern.Variable start, Erlang.Pattern.Variable position
                    ]
                } || !DistinctBindings(
                    input,
                    run,
                    stack,
                    start,
                    position
                ))
            {
                return null;
            }

            var names = row.Patterns.Cast<Erlang.Pattern.Variable>().Select(variable => variable.Name).ToHashSet(StringComparer.Ordinal);
            if (row.Body is Expr.Sequence
                {
                    Items: [
                Expr.Match { Pattern: Erlang.Pattern.Variable value, Value: var convert }, var tail
            ]
                } && BindOnce(names, value) && ReadProjectionChain(convert, run.Name) is { } chain
                && ReadCursorToken(
                    tail,
                    input,
                    stack,
                    start,
                    position,
                    value
                ) is { } plain)
            {
                return new(chain, null, plain);
            }

            if (ReadCaughtCursor(
                row.Body,
                run,
                start,
                names
            ) is not { } caught
                || ReadCursorToken(
                    caught.Body,
                    input,
                    stack,
                    start,
                    position,
                    caught.Result
                ) is not { } token)
            {
                return null;
            }

            return new(null, caught, token);
        }

        private void EmitCursorFinish(CursorFinish finish)
        {
            int slots = finish.Protected is null ? 4 : 5;
            EmitFrameAllocation(5, slots);
            SaveOutgoingX(4, 0);
            SaveOutgoingX(3, 1);
            SaveOutgoingX(2, 2);
            SaveOutgoingX(0, 3);
            if (finish.Protected is { } caught)
            {
                int failed = Label();
                EmitCaughtCursor(
                    caught,
                    4,
                    failed,
                    location,
                    input: 1
                );
                EmitCursorToken(finish.Token, slots, false);
                Mark(failed);
                EmitCursorFault(caught.Failure, 1, slots);
            }
            else
            {
                owner.MoveToX0(XRegisterTag, 1);
                EmitProjectionChain(finish.Chain!);
                EmitCursorToken(finish.Token, slots, false);
            }
        }

        private bool TryEmitIntervalCursorProduct(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Patterns: [
                        Erlang.Pattern.List { Items: [.., Erlang.Pattern.Variable ch], Tail: Erlang.Pattern.Variable rest } list,
                        Erlang.Pattern.Variable current, Erlang.Pattern.Variable stack, Erlang.Pattern.Variable start, Erlang.Pattern.Variable position
                    ]
                } row,
                var fallback
            ] || list.Items.Count is not (1 or 2) || !DistinctBindings(
                ch,
                rest,
                current,
                stack,
                start,
                position
            )
                || ReadCursorInterval(row.Guard, ch) is not { } range)
            {
                return false;
            }

            var names = new HashSet<string>([ch.Name, rest.Name, current.Name, stack.Name, start.Name, position.Name], StringComparer.Ordinal);
            if (ReadCursorProduct(
                row.Body,
                rest,
                position,
                names
            ) is not
            {
                Seed: { Items: [Expr.Variable first, ..], Tail: Expr.Variable previous }
            } product || first.Name != ch.Name || previous.Name != current.Name || product.Seed.Items.Count != list.Items.Count)
            {
                return false;
            }

            int missing;
            if (list.Items is [Erlang.Pattern.Literal { Value: Integer prefix }, _]
                && product.Seed.Items[1] is Expr.Literal inserted && prefix.Equals(inserted.Value)
                && ReadCursorProductTail(product, stack, start) is { } next
                && ReadCursorFinish(fallback) is { } finish)
            {
                missing = Label();
                owner.EmitNonemptyList(0, missing);
                owner.EmitListParts(
                    0,
                    XRegisterTag,
                    5,
                    XRegisterTag,
                    6
                );
                owner.Op(ExactEqualTest, LabelTag, missing);
                owner.Operand(XRegisterTag, 5);
                owner.LiteralOperand(prefix);
                owner.EmitNonemptyList(6, missing);
                owner.EmitListParts(
                    6,
                    XRegisterTag,
                    5,
                    XRegisterTag,
                    6
                );
                EmitCursorInterval(5, range, missing);
                EmitFrameAllocation(7, 2, 2 * ConsHeapWords);
                SaveOutgoingX(3, 0);
                SaveOutgoingX(2, 1);
                EmitBranchCons(() => owner.LiteralOperand(prefix), 1, 0);
                EmitBranchCons(() => owner.Operand(XRegisterTag, 5), 0, 1);
                owner.MoveRegister(
                    XRegisterTag,
                    4,
                    XRegisterTag,
                    2
                );
                owner.MoveToX0(XRegisterTag, 6);
                EmitCursorProductTail(product.Read, next);
                Mark(missing);
                EmitCursorFinish(finish);

                return true;
            }

            if (list.Items.Count != 1 || fallback is not { Guard: null, Patterns: [_, _, _, _, Erlang.Pattern.Variable index] }
                || !IndependentVariables(fallback.Patterns) || IsWildcard(index)
                || ReadCursorFault(fallback.Body, index) is not { } reject
                || ReadCaughtCursor(
                    product.Next,
                    product.Stack,
                    start,
                    names
                ) is not { } caught
                || ReadCursorToken(
                    caught.Body,
                    product.Rest,
                    stack,
                    start,
                    product.End,
                    caught.Result
                ) is not { } token)
            {
                return false;
            }

            missing = Label();
            int failed = Label();
            owner.EmitNonemptyList(0, missing);
            owner.EmitListParts(
                0,
                XRegisterTag,
                5,
                XRegisterTag,
                0
            );
            EmitCursorInterval(5, range, missing);
            EmitFrameAllocation(6, 4, ConsHeapWords);
            owner.EmitSlotKills([0, 3]);
            SaveOutgoingX(3, 1);
            SaveOutgoingX(2, 2);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 5), 1, 1);
            owner.MoveRegister(
                XRegisterTag,
                4,
                XRegisterTag,
                2
            );
            var at = EmitBranchCall(product.Read, location);
            SaveOutgoingX(0, 0);
            owner.EmitTuplePart(0, 0, 0);
            EmitCaughtCursor(
                caught,
                3,
                failed,
                at
            );
            EmitCursorToken(token, 4, true);
            Mark(failed);
            EmitCursorFault(caught.Failure, 1, 4);
            Mark(missing);
            EmitCursorFault(reject, 4, 0);

            return true;
        }

        private bool TryEmitLiteralCursorFinish(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses.Count < 3
                || ReadCursorFinish(function.Clauses[^1]) is not { } finish)
            {
                return false;
            }

            var cases = new Dictionary<Integer, Expr.Call>();
            foreach (var row in function.Clauses.SkipLast(1))
            {
                if (row is not
                    {
                        Guard: null, Patterns: [
                            Erlang.Pattern.List { Items: [Erlang.Pattern.Literal { Value: Integer key }], Tail: Erlang.Pattern.Variable suffix },
                            Erlang.Pattern.Variable run, Erlang.Pattern.Variable stack, Erlang.Pattern.Variable start, Erlang.Pattern.Variable last
                        ],
                        Body: Expr.Call
                        {
                            Arguments: [
                            Expr.Variable rest, Expr.List { Items: [Expr.Literal value], Tail: Expr.Variable old },
                            Expr.Variable saved, Expr.Variable from, Expr.Variable to
                        ]
                        } tail
                    }
                    || !DistinctBindings(
                        suffix,
                        run,
                        stack,
                        start,
                        last
                    ) || suffix.Name != rest.Name || !value.Value.Equals(key)
                    || old.Name != run.Name || saved.Name != stack.Name || from.Name != start.Name || to.Name != last.Name
                    || !HasOrdinaryClosedTryTarget(tail) || !cases.TryAdd(key, tail))
                {
                    return false;
                }
            }

            var arms = cases.OrderByDescending(p => p.Key.Value).Select(p => (p.Key, p.Value, Target: Label())).ToArray();
            int end = Label();
            owner.EmitNonemptyList(0, end);
            owner.EmitListParts(
                0,
                XRegisterTag,
                5,
                XRegisterTag,
                6
            );
            owner.EmitMembershipSelect(5, end, arms.Reverse().Select(p => ((Term)p.Key, p.Target)));
            foreach (var (item, tail, target) in arms)
            {
                Mark(target);
                EmitOwnedRecordHeap(ConsHeapWords, 7);
                EmitBranchCons(() => owner.LiteralOperand(item), 1, 1);
                owner.MoveToX0(XRegisterTag, 6);
                EmitRegisterTailTarget(tail, 5);
            }
            Mark(end);
            EmitCursorFinish(finish);

            return true;
        }
    }
}
