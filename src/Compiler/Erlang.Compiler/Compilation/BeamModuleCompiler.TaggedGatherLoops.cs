using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool HasReferenceSeed(FunctionDefinition target, int position, int? flags = null)
        {
            if (!CanEmitClosedTryTuple(target))
            {
                return false;
            }

            return HasOnlyLocalCalls(
                target,
                target.Arity,
                (source, site) =>
            {
                if (source.Clauses is not [{ Body: Expr.Sequence sequence } row] || !HasUnshadowedInvocation(row, site)
                    || site.Arguments[position] is not Expr.Variable input)
                {
                    return false;
                }

                bool fresh = false;
                bool integral = flags is null;
                foreach (var step in sequence.Items)
                {
                    if (LocalFunctionEntries.Walk(step).Any(value => ReferenceEquals(value, site)))
                    {
                        break;
                    }

                    if (step is not Expr.Match { Pattern: Erlang.Pattern.Variable destination, Value: Expr.Call producer })
                    {
                        continue;
                    }

                    if (destination.Name == input.Name && producer is
                        { DynamicRemote: false, Function: AutoImportNames.MakeRef, Arguments: [] } && owner.ResolvesErlangBif(producer))
                    {
                        fresh = true;
                    }

                    if (flags is int index && site.Arguments[index] is Expr.Variable bits
                        && destination.Name == bits.Name && HasIntegerFoldResult(producer))
                    {
                        integral = true;
                    }
                }

                return fresh && integral;
            }
            );
        }

        private bool HasIntegerFoldResult(Expr.Call producer)
        {
            if (!HasOrdinaryClosedTryTarget(producer))
            {
                return false;
            }

            return localFunctions[(producer.Function, producer.Arguments.Count)].Clauses.All(row =>
                row.Body is Expr.Literal { Value: Integer }
                || row.Body is Expr.Call
                {
                    Module: ListModuleNames.Module, Function: ListModuleNames.FoldLeft, DynamicRemote: false,
                    Arguments: [Expr.Fun callback, Expr.Literal { Value: Integer }, _]
                } && callback.Clauses.All(clause =>
                    clause.Body is Expr.Binary { Operator: ErlangOperators.BitwiseAnd or ErlangOperators.BitwiseOr }
                        or Expr.Literal { Value: Integer }));
        }

        private bool HasGatherOrigins(FunctionDefinition function, Expr.Call recurrence, bool numeric)
        {
            bool seeded = false;
            bool valid = HasOnlyLocalCalls(
                function,
                function.Arity,
                (source, site) =>
            {
                if (ReferenceEquals(site, recurrence))
                {
                    return true;
                }

                if (source.Arity == 0 || site.Arguments[1] is not Expr.Variable refArg
                    || numeric && site.Arguments[2] is not Expr.Literal { Value: Integer }
                    || !source.Clauses.Any(row => row.Patterns[^1] is Erlang.Pattern.Variable reference
                        && reference.Name == refArg.Name && HasUnshadowedInvocation(row, site))
                    || !HasReferenceSeed(source, source.Arity - 1))
                {
                    return false;
                }

                seeded = true;

                return true;
            }
            );

            return seeded && valid;
        }

        private bool TryEmitTaggedGatherLoop(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Arity is not (3 or 4)
                || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Integer stop }, ..] finish
                } last,
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable counter, Erlang.Pattern.Variable token, ..] inputs,
                    Body: Expr.Receive
                    {
                        Timeout: null, After: null, Clauses: [
                            { Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable match, ..] } tuple], Body: var body }
                    ]
                    }
                }
            ] || !IndependentVariables(finish.Skip(1)) || !IndependentVariables(inputs) || tuple.Items.Count != function.Arity - 1
                || !IndependentVariables(tuple.Items) || match.Name != token.Name
                || !DistinctBindings([.. inputs.Cast<Erlang.Pattern.Variable>(), .. tuple.Items.Skip(1).Cast<Erlang.Pattern.Variable>()]))
            {
                return false;
            }

            int arity = function.Arity;
            bool fold = arity == 4;
            EntryCall? exit = null;
            Expr.FunctionReference? callback = null;
            int entry = 0;
            Expr.Binary? addition = null;
            Expr.Call? reduce = null;
            Expr.Call recurse;
            if (!fold)
            {
                if (finish[2] is not Erlang.Pattern.Variable baseList || IsWildcard(baseList)
                    || last.Body is not Expr.Call flush || ReadEntryCall(flush, [string.Empty, string.Empty, baseList.Name]) is not { } plan
                    || body is not Expr.Call { Arguments: [_, _, Expr.List { Tail: null, Items: [Expr.Variable received, Expr.Variable rest] }] } next
                    || received.Name != ((Erlang.Pattern.Variable)tuple.Items[1]).Name
                    || rest.Name != ((Erlang.Pattern.Variable)inputs[2]).Name)
                {
                    return false;
                }

                recurse = next;
                exit = plan;
            }
            else
            {
                if (finish is not [_, _, Erlang.Pattern.Variable total, Erlang.Pattern.Variable result]
                    || !DistinctBindings(total, result) || last.Body is not Expr.Tuple pair || !MatchesVariables(pair.Items, total, result)
                    || body is not Expr.Sequence
                    {
                        Items: [
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable binding, Value: Expr.Call
                            {
                                Arguments: [Expr.FunctionReference local, Expr.Variable state, Expr.Variable values]
                            } update
                        },
                        Expr.Call
                        {
                            Arguments: [
                            _, _, Expr.Binary { Operator: ErlangOperators.Plus, Left: Expr.Variable left, Right: Expr.Variable right } sum,
                            Expr.Variable accumulated
                        ]
                        } next
                    ]
                    } || IsWildcard(binding) || inputs.Concat(tuple.Items).OfType<Erlang.Pattern.Variable>().Any(p => p.Name == binding.Name)
                    || accumulated.Name != binding.Name || left.Name != ((Erlang.Pattern.Variable)inputs[2]).Name
                    || right.Name != ((Erlang.Pattern.Variable)tuple.Items[1]).Name
                    || state.Name != ((Erlang.Pattern.Variable)inputs[3]).Name || values.Name != ((Erlang.Pattern.Variable)tuple.Items[2]).Name
                    || !entries.TryGetValue((local.Name, local.Arity), out entry) || !TryResolveOrdinaryCallTarget(update, out var target))
                {
                    return false;
                }

                callback = local;
                addition = sum;
                reduce = update with { Module = target };
                recurse = next;
            }

            if (recurse is not
                {
                    Module: null, DynamicRemote: false, Arguments: [
                        Expr.Binary { Operator: ErlangOperators.Minus, Left: Expr.Variable index, Right: Expr.Literal { Value: Integer step } } subtract,
                        Expr.Variable reference, ..
                    ]
                } || recurse.Function != function.Name || index.Name != counter.Name || reference.Name != token.Name
                || !HasGatherOrigins(function, recurse, fold))
            {
                return false;
            }

            int continueAt = Label();
            int scan = Label();
            int retry = Label();
            int wait = Label();
            owner.Op(ExactEqualTest, LabelTag, continueAt);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(stop);
            if (fold)
            {
                EmitOwnedRecordHeap(3, arity);
            }

            owner.Op(ReceiveMarkerClear, XRegisterTag, 1);
            if (fold)
            {
                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.Operand(XRegisterTag, 2);
                owner.Operand(XRegisterTag, 3);
                owner.instructions.WriteByte(Return);
            }
            else
            {
                EmitRegisterTailCall(exit!);
            }

            Mark(continueAt);
            EmitBranchFrame(arity, fold ? 1 : 0);
            owner.Op(ReceiveMarkerUse, XRegisterTag, 1);
            Mark(scan);
            owner.Op(LoopReceive, LabelTag, wait);
            owner.Operand(XRegisterTag, 0);
            EmitTupleArityGuard(0, tuple.Items.Count, retry);
            owner.EmitTuplePart(0, 0, 1);
            EmitReceiveCompare(
                1,
                fold ? 3 : 1,
                retry,
                reference: true
            );
            var at = location;
            if (fold)
            {
                owner.EmitClosureAllocation(0, 1, 1);
                SaveOutgoingX(0, 0);
            }

            owner.instructions.WriteByte(RemoveMessage);
            if (fold)
            {
                owner.EmitDeclaredFunctionReference(callback!, entry, 0);
                EmitSavedRecordField(0, 2, 2);
                ReloadOutgoingY(1, 1);
                owner.MoveRegister(
                    YRegisterTag,
                    0,
                    YRegisterTag,
                    1
                );
                EmitRangeTrim(1, arity);
                at = EmitBranchCall(reduce!, at);
            }

            owner.EmitArithmeticLine(subtract.SourceLine, ref at);
            EmitCheckedArithmetic(subtract.Operator, 1);
            owner.Operand(YRegisterTag, arity - 1);
            owner.LiteralOperand(step);
            owner.Operand(XRegisterTag, 1);
            if (addition is { } plus)
            {
                EmitSavedRecordField(0, 1, 2);
                owner.EmitArithmeticLine(plus.SourceLine, ref at);
                EmitCheckedArithmetic(plus.Operator, 3);
                owner.EmitTypedRegister(1, NumberTypeBits, registerTag: YRegisterTag);
                owner.Operand(XRegisterTag, 2);
                owner.Operand(XRegisterTag, 2);
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    3
                );
            }
            else
            {
                EmitOwnedRecordHeap(2 * ConsHeapWords, 2);
                owner.EmitTuplePart(0, 1, 0);
                EmitBranchCons(() => owner.Operand(YRegisterTag, 0), null, 2);
                EmitBranchCons(() => owner.Operand(XRegisterTag, 0), 2, 2);
            }

            owner.MoveToX0(XRegisterTag, 1);
            ReloadOutgoingY(arity - 2, 1);
            EmitPreparedFrameTail(new EntryCall(
                recurse,
                null,
                [],
                []
            ), at, arity);
            Mark(retry);
            owner.Op(LoopReceiveEnd, LabelTag, scan);
            Mark(wait);
            owner.Op(Wait, LabelTag, scan);

            return true;
        }
    }
}
