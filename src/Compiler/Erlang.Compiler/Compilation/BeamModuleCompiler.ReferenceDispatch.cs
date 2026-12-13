using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool IsPrivatePairDispatch(Expr.Call call)
        {
            if (!HasOrdinaryClosedTryTarget(call))
            {
                return false;
            }

            var target = localFunctions[(call.Function, call.Arguments.Count)];

            return target.Clauses.Count > 0 && target.Clauses.All(row =>
            {
                var exit = row.Body is Expr.Sequence { Items: [.., var last] } ? last : row.Body;

                return exit is Expr.Tuple { Items.Count: 2 } or Expr.Literal { Value: TupleTerm { Items.Count: 2 } }
                    || exit is Expr.Call { DynamicRemote: false, Function: AutoImportNames.Error or AutoImportNames.Exit or AutoImportNames.Throw, Arguments.Count: 1 } abort
                        && owner.ResolvesErlangBif(abort);
            });
        }

        private bool HasTaggedReceivePath(Expr.Call tail)
        {
            var target = localFunctions[(tail.Function, tail.Arguments.Count)];
            foreach (var row in target.Clauses)
            {
                if (row.Patterns[^1] is not Erlang.Pattern.Variable reference || IsWildcard(reference))
                {
                    continue;
                }

                foreach (var invocation in LocalFunctionEntries.Walk(row.Body).OfType<Expr.Call>())
                {
                    if (invocation.Arguments.Count <= 1 || invocation.Arguments[1] is not Expr.Variable argument
                        || argument.Name != reference.Name || !HasUnshadowedInvocation(row, invocation)
                        || !HasOrdinaryClosedTryTarget(invocation))
                    {
                        continue;
                    }

                    if (localFunctions[(invocation.Function, invocation.Arguments.Count)].Clauses.Any(step =>
                        step.Patterns[1] is Erlang.Pattern.Variable token && !IsWildcard(token)
                        && step.Body is Expr.Receive
                        {
                            After: null, Timeout: null, Clauses: [
                                { Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable key, ..] }] }
                        ]
                        } && token.Name == key.Name))
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        private bool TryEmitPreparedReferenceDispatch(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input], Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable range,
                            Value: Expr.Call
                            {
                                Arguments: [
                                Expr.Literal from,
                                Expr.Binary
                                {
                                    Operator: ErlangOperators.Minus or ErlangOperators.Plus,
                                    Left: Expr.Call { Arguments: [] } size, Right: Expr.Literal { Value: Integer count }
                                } delta
                            ]
                            } enumerate
                        },
                        Expr.Match { Pattern: Erlang.Pattern.Variable defaults, Value: Expr.Map { Base: null } initial },
                        Expr.Match { Pattern: Erlang.Pattern.Variable options, Value: Expr.Call merge },
                        Expr.Match { Pattern: Erlang.Pattern.Variable flags, Value: Expr.Call calculate },
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable token,
                            Value: Expr.Call { DynamicRemote: false, Function: AutoImportNames.MakeRef, Arguments: [] } fresh
                        },
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable first, Erlang.Pattern.Variable second] },
                            Value: Expr.Call
                            {
                                Arguments: [
                                Expr.Variable source, Expr.Variable parameter, Expr.Variable refArg, var callback
                            ]
                            } dispatch
                        },
                        Expr.Call { Module: null, DynamicRemote: false } tail
                    ]
                    }
                }
            ] || !DistinctBindings(
                input,
                range,
                defaults,
                options,
                flags,
                token,
                first,
                second
            )
                || !MatchesVariables(merge.Arguments, defaults, input) || !MatchesVariables(calculate.Arguments, options)
                || !owner.ResolvesErlangBif(fresh) || source.Name != options.Name || parameter.Name != flags.Name || refArg.Name != token.Name
                || ReadExternalFunctionLiteral(callback) is not { } literal || !IsPrivatePairDispatch(dispatch)
                || !TryResolveOrdinaryCallTarget(size, out var producer) || !TryResolveOrdinaryCallTarget(enumerate, out var builder)
                || !TryResolveOrdinaryCallTarget(merge, out var combine) || !HasOrdinaryClosedTryTarget(calculate)
                || !HasOrdinaryClosedTryTarget(tail) || !HasTaggedReceivePath(tail))
            {
                return false;
            }

            bool retained = MatchesVariables(
                tail.Arguments,
                first,
                second,
                flags,
                token
            );
            Term? constant = null;
            if (!retained && (!MatchesVariables(
                tail.Arguments,
                first,
                second,
                token
            )
                    || localFunctions[(calculate.Function, 1)].Clauses is not [{ Body: Expr.Literal }]))
            {
                return false;
            }

            if (!retained)
            {
                constant = ((Expr.Literal)localFunctions[(calculate.Function, 1)].Clauses[0].Body).Value;
            }

            var entriesByKey = new SortedDictionary<Atom, Action>(MapKeyOrder);
            int frame = retained ? 3 : 2;
            int saved = frame - 1;
            int marker = frame - 2;
            EntryCall? dynamicValue = null;
            foreach (var field in initial.Fields)
            {
                if (field is not { Exact: false, Key: Expr.Literal { Value: Atom key } } || entriesByKey.ContainsKey(key))
                {
                    return false;
                }

                if (field.Value is Expr.Variable selected && selected.Name == range.Name)
                {
                    entriesByKey.Add(key, () => owner.Operand(YRegisterTag, marker));
                }
                else if (AttributeLiteral.TryNormalizeConstant(field.Value, out var term))
                {
                    entriesByKey.Add(key, () => owner.LiteralOperand(term));
                }
                else if (dynamicValue is null && field.Value is Expr.Call lookup && ReadEntryCall(lookup, []) is { } plan)
                {
                    dynamicValue = plan;
                    entriesByKey.Add(key, () => owner.Operand(XRegisterTag, 0));
                }
                else
                {
                    return false;
                }
            }

            if (dynamicValue is null)
            {
                return false;
            }

            EmitBranchFrame(1, frame - 1);
            var at = EmitBranchCall(size with { Module = producer }, location);
            owner.EmitArithmeticLine(delta.SourceLine, ref at);
            EmitCheckedArithmetic(delta.Operator, 1);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(count);
            owner.Operand(XRegisterTag, 1);
            owner.EmitConstant(from.Value, 0);
            at = EmitBranchCall(enumerate with { Module = builder }, at);
            SaveOutgoingX(0, marker);
            EmitEntryCall(dynamicValue, at);
            at = CallLocation(dynamicValue.Call, at);
            EmitMapInstruction(
                false,
                0,
                null,
                1,
                entriesByKey.Count
            );
            foreach (var (key, emit) in entriesByKey)
            {
                owner.LiteralOperand(key);
                emit();
            }

            ReloadOutgoingY(saved, 1);
            EmitFrameInitialization(marker, frame);
            at = EmitBranchCall(merge with { Module = combine }, at);
            SaveOutgoingX(0, saved);
            at = EmitBranchCall(calculate, at);
            owner.Op(ReceiveMarkerReserve, YRegisterTag, marker);
            if (retained)
            {
                SaveOutgoingX(0, 0);
            }

            Call(ErlangModuleNames.Module, fresh.Function, 0);
            owner.Op(ReceiveMarkerBind, YRegisterTag, marker);
            owner.Operand(XRegisterTag, 0);
            ReloadOutgoingY(saved, retained ? 2 : 1);
            SaveOutgoingX(0, saved);
            if (retained)
            {
                ReloadOutgoingY(0, 1);
                owner.EmitConstant(literal, 3);
                owner.Op(Swap, XRegisterTag, 0);
                owner.Operand(XRegisterTag, 2);
                owner.MoveRegister(
                    YRegisterTag,
                    0,
                    YRegisterTag,
                    marker
                );
            }
            else
            {
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    2
                );
                owner.EmitConstant(literal, 3);
                owner.MoveToX0(XRegisterTag, 1);
                owner.EmitConstant(constant!, 1);
            }

            EmitRangeTrim(1, saved);
            at = EmitBranchCall(dispatch, at);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitTuplePart(0, 1, 0);
            for (int i = 0; i < saved; i++)
            {
                ReloadOutgoingY(i, i + 2);
            }

            owner.Op(Swap, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            EmitPreparedFrameTail(new EntryCall(
                tail,
                null,
                [],
                []
            ), at, saved);

            return true;
        }
    }
}
