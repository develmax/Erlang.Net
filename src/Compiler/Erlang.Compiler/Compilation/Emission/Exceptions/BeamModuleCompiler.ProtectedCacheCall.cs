using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // A successful whereis/1 constrains the actual argument to
        // atoms. Follow that fact into an immediately captured thunk,
        // without crossing any binding which could shadow the input.
        private bool HasCheckedAtomCapture(FunctionDefinition target)
        {
            return HasOnlyLocalCalls(
                target,
                target.Arity,
                (caller, edge) =>
            {
                if (edge.Arguments[0] is Expr.Literal { Value: Atom })
                {
                    return true;
                }

                if (edge.Arguments[0] is not Expr.Variable value)
                {
                    return false;
                }

                return caller.Clauses.Any(clause =>
                    clause.Body is Expr.Case
                    {
                        Value: Expr.Call
                        {
                            Function: AutoImportNames.Whereis, DynamicRemote: false,
                            Arguments: [Expr.Variable input]
                        } lookup,
                        Clauses: var arms
                    }
                    && input.Name == value.Name && owner.ResolvesErlangBif(lookup)
                    && arms.Any(row => row.Body is Expr.Sequence sequence && sequence.Items.Any(item =>
                        item is Expr.Match
                        {
                            Value: Expr.Call
                            {
                                Arguments: [Expr.Fun
                                {
                                    SelfName: null, Clauses: [{ Patterns.Count: 0, Guard: null, Body: var body }]
                                }]
                            }
                        } && ReferenceEquals(edge, body))));
            }
            );
        }

        // Separate the identity clause before placing a try frame. Only
        // the protected expression can reach the catch. An unmatched of
        // result must raise try_clause after removing the handler.
        private bool TryEmitProtectedIdentity(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || owner.receiveScratchRegisters is not null
                || function.Clauses is not [
                {
                    Guard: null, Patterns: [AliasPattern alias, Pattern.Variable pass], Body: Expr.Call direct
                },
                {
                    Guard: null, Patterns: [Pattern.Variable input, Pattern.Variable peer],
                    Body: Expr.Try
                    {
                        After: null, Body: Expr.Call { DynamicRemote: false, Arguments: [Expr.Variable key, Expr.Call self] } call,
                        Clauses: [{ Guard: null, Patterns: [Pattern.Literal expected], Body: Expr.Call accepted }],
                        Catches: [
                            {
                                Guard: null, Patterns: [Pattern.Tuple { Items: [var kind, var reason, var stack] }],
                                Body: Expr.Sequence
                                {
                                    Items: [
                                Expr.Binary
                                    {
                                        Operator: ErlangOperators.Send, Left: Expr.Variable destination,
                                        Right: Expr.Tuple { Items: [Expr.Call sender, Expr.Literal tag] }
                                    } send,
                                Expr.Call { DynamicRemote: false, Arguments: [Expr.Literal value] } fail]
                                }
                            }]
                    }
                }]
                || !TryReadPatternAlias(alias, out var name, out var shape)
                || shape is not Pattern.Literal { Value: Atom bypass }
                || !DistinctBindings(name, pass) || !DistinctBindings(input, peer)
                || !MatchesVariables(direct.Arguments, name, pass) || !MatchesVariables(accepted.Arguments, input, peer)
                || destination.Name != peer.Name || key.Name != input.Name
                || !IsReceiverSelf(self) || !IsReceiverSelf(sender)
                || !IsWildcard(kind) || !IsWildcard(reason) || !IsWildcard(stack)
                || !TryResolveOrdinaryCallTarget(direct, out var directModule)
                || !TryResolveOrdinaryCallTarget(accepted, out var acceptedModule)
                || !TryResolveOrdinaryCallTarget(call, out _) && !(call.Function == AutoImportNames.Register && owner.ResolvesErlangBif(call))
                || !owner.ResolvesErlangBif(fail) || !BeamTrimBifs.IsExit(ErlangModuleNames.Module, fail.Function, 1))
            {
                return false;
            }

            int protect = Label();
            int caught = Label();
            int unexpected = Label();
            int type = ReadAtomEntryType(function, 0);
            if (type == 0 && !owner.IsDeclaredNative((function.Name, function.Arity)) && HasCheckedAtomCapture(function))
            {
                type = AtomTypeBits;
            }
            Atom? survivor = null;
            bool single = type == AtomTypeBits && HasOnlyLocalCalls(
                function,
                2,
                (_, edge) =>
            {
                if (edge.Arguments[0] is not Expr.Literal { Value: Atom literal })
                {
                    return false;
                }
                if (bypass.Equals(literal))
                {
                    return true;
                }

                survivor ??= literal;

                return survivor.Equals(literal);
            }
            ) && survivor is not null;
            int handler = single ? 1 : 2;
            int slots = handler + 1;
            owner.EmitAtomTest(
                0,
                bypass.Name,
                protect,
                type
            );
            if (directModule is not null)
            {
                owner.EmitCallLine(direct, location);
            }
            EmitTerminalCallTail(
                direct,
                directModule,
                false,
                0
            );

            Mark(protect);
            EmitFrameAllocation(2, slots);
            SaveOutgoingX(1, 0);
            if (!single)
            {
                SaveOutgoingX(0, 1);
            }
            EmitReceiverSelf(1);
            owner.Op(TryEnter, YRegisterTag, handler);
            owner.Operand(LabelTag, caught);
            if (single)
            {
                owner.EmitConstant(survivor!, 0);
            }
            var protectedAt = EmitBranchCall(call, location);
            owner.Op(TryEnd, YRegisterTag, handler);
            owner.Op(ExactEqualTest, LabelTag, unexpected);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(expected.Value);
            ReloadOutgoingY(0, 1);
            if (single)
            {
                owner.EmitConstant(survivor!, 0);
            }
            else
            {
                ReloadOutgoingY(1, 0);
            }
            if (acceptedModule is not null)
            {
                owner.EmitCallLine(accepted, protectedAt);
            }
            EmitTerminalCallTail(
                accepted,
                acceptedModule,
                true,
                slots
            );

            Mark(caught);
            owner.Op(TryCase, YRegisterTag, handler);
            EmitOwnedRecordHeap(3, 0);
            EmitReceiverSelf(0);
            owner.EmitTupleHeader(XRegisterTag, 2, 1);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(tag.Value);
            ReloadOutgoingY(0, 0);
            EmitRangeTrim(slots, 0);
            EmitMessageSource(send, protectedAt);
            owner.EmitConstant(value.Value, 0);
            owner.EmitCallLine(fail, owner.lastEmittedLine);
            EmitTerminalCallTail(
                fail,
                ErlangModuleNames.Module,
                true,
                0
            );
            Mark(unexpected);
            owner.EmitLine(protectedAt);
            owner.Op(TryCaseEnd, XRegisterTag, 0);

            return true;
        }

        private bool TryEmitProtectedCacheCall(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Body: Expr.Try
                    {
                        After: null, Body: Expr.Call { Module: not null, DynamicRemote: false } call,
                        Catches: [
                            {
                                Guard: null, Patterns: [Pattern.Tuple
                                {
                                    Items: [
                        Pattern.Variable { Name: VariableScopeNames.Wildcard },
                        Pattern.Variable { Name: VariableScopeNames.Wildcard },
                        Pattern.Variable { Name: VariableScopeNames.Wildcard }
                    ]
                                }], Body: var fallback
                            }]
                    } attempt
                } clause] || !HasUnconditionalParameters(clause) || call.Arguments.Count != function.Arity)
            {
                return false;
            }

            var parameters = clause.Patterns.Cast<Pattern.Variable>().ToArray();
            ConstructorStep? construction = null;
            for (int index = 0; index < parameters.Length; index++)
            {
                if (call.Arguments[index] is Expr.Variable variable && variable.Name == parameters[index].Name)
                {
                    continue;
                }

                if (index != 1 || function.Arity != 2 || parameters[index].Name == VariableScopeNames.Wildcard
                    || !TryReadConstructor(
                        call.Arguments[index],
                        new Dictionary<string, (Term? Constant, ConstructorStep? Step)>(StringComparer.Ordinal)
                        {
                            [parameters[index].Name] = (null, null)
                        },
                        out var argument
                    ) || argument.Step is null)
                {
                    return false;
                }

                construction = argument.Step;
            }

            bool constantFallback = AttributeLiteral.TryNormalizeConstant(fallback, out Term fallbackValue);
            int saved = fallback is Expr.Variable savedArgument
                ? Array.FindIndex(parameters, parameter => parameter.Name == savedArgument.Name) : -1;
            if (attempt.Clauses is [
                {
                    Guard: null, Patterns: [Pattern.List
                    {
                        Tail: null, Items: [Pattern.Tuple
                        {
                            Items: [
                    Pattern.Variable key, Pattern.Variable value
                ]
                        }]
                    }], Body: Expr.Variable found
                },
                { Guard: null, Patterns: [var empty], Body: var absent }
            ] && function.Arity == 2 && construction is null && key.Name == parameters[1].Name
                && found.Name == value.Name && DistinctBindings(parameters[0], parameters[1], value)
                && IsEmptyListPattern(empty) && constantFallback
                && AttributeLiteral.TryNormalizeConstant(absent, out Term absentValue))
            {
                EmitProtectedKeyLookup(call, absentValue, fallbackValue);

                return true;
            }

            if (attempt.Clauses is not [{ Guard: null, Patterns: [Pattern.Variable result], Body: Expr.Variable returned }]
                || result.Name == VariableScopeNames.Wildcard || result.Name != returned.Name
                || parameters.Any(parameter => parameter.Name == result.Name)
                || (!constantFallback && saved < 0) || (construction is not null && saved >= 0))
            {
                return false;
            }

            int caught = Label();
            int token = saved < 0 ? 0 : 1;
            int slots = token + 1;
            if (construction is null)
            {
                owner.Op(Allocate, BeamWire.UnsignedTag, slots);
                owner.Operand(BeamWire.UnsignedTag, function.Arity);
            }
            else
            {
                EmitProtectedArgumentConstruction(construction);
            }

            if (saved >= 0)
            {
                owner.MoveRegister(
                    XRegisterTag,
                    saved,
                    YRegisterTag,
                    0
                );
            }

            EmitProtectedCacheInvocation(call, caught, token);
            owner.EmitFrameReturn(slots);
            Mark(caught);
            owner.Op(TryCase, YRegisterTag, token);
            if (constantFallback)
            {
                owner.EmitConstant(fallbackValue, 0);
            }
            else
            {
                Load(0);
            }

            owner.EmitFrameReturn(slots);

            return true;
        }

        private void EmitProtectedCacheInvocation(Expr.Call call, int caught, int token)
        {
            owner.Op(TryEnter, YRegisterTag, token);
            owner.Operand(LabelTag, caught);
            owner.EmitCallLine(call, location);
            owner.EmitStaticRemoteCall(call);
            owner.Op(TryEnd, YRegisterTag, token);
        }

        private void EmitProtectedKeyLookup(Expr.Call call, Term absent, Term fallback)
        {
            int empty = Label();
            int caught = Label();
            int unmatched = Label();
            owner.Op(Allocate, BeamWire.UnsignedTag, 2);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.MoveRegister(
                XRegisterTag,
                1,
                YRegisterTag,
                0
            );
            EmitProtectedCacheInvocation(call, caught, 1);
            EmitSingletonKeyProjection(empty, unmatched, 0);
            owner.EmitFrameReturn(2);
            Mark(empty);
            owner.EmitNilTest(XRegisterTag, 0, unmatched);
            owner.EmitConstant(absent, 0);
            owner.EmitFrameReturn(2);
            Mark(caught);
            owner.Op(TryCase, YRegisterTag, 1);
            owner.EmitConstant(fallback, 0);
            owner.EmitFrameReturn(2);
            Mark(unmatched);
            owner.EmitLine(CallLocation(call, location));
            owner.Op(TryCaseEnd, XRegisterTag, 0);
        }

        private void EmitProtectedArgumentConstruction(ConstructorStep construction)
        {
            var steps = new Stack<ConstructorStep>();
            int heap = 0;
            for (ConstructorStep? step = construction; step is not null; step = step.Input)
            {
                steps.Push(step);
                heap += step.HeapWords;
            }

            owner.Op(AllocateHeap, BeamWire.UnsignedTag, 1);
            owner.Operand(BeamWire.UnsignedTag, heap);
            owner.Operand(BeamWire.UnsignedTag, 2);
            foreach (var step in steps)
            {
                if (step.IsTuple)
                {
                    owner.EmitTupleHeader(XRegisterTag, step.Operands.Length, 1);
                }
                else
                {
                    owner.instructions.WriteByte(PutList);
                }

                foreach (var operand in step.Operands)
                {
                    if (operand is null)
                    {
                        owner.Operand(XRegisterTag, 1);
                    }
                    else
                    {
                        owner.LiteralOperand(operand);
                    }
                }

                if (!step.IsTuple)
                {
                    owner.Operand(XRegisterTag, 1);
                }
            }
        }
    }
}
