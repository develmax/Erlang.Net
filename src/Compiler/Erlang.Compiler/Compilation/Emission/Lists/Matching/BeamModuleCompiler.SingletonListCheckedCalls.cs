using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitOptionalSingletonJoin(FunctionDefinition function)
        {
            if (recursiveClosure is not null || owner.receiveScratchRegisters is not null || owner.ModuleOptimizationDisabled
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: [], Body: Expr.Sequence
                        {
                            Items: [
                    Expr.Match
                            {
                                Pattern: Pattern.Variable joined, Value: Expr.Case
                                {
                                    Value: Expr.Call { Arguments: [Expr.Literal input] } query,
                                    Clauses: [
                                    {
                                        Guard: null, Patterns: [Pattern.Tuple
                                        {
                                            Items: [Pattern.Literal { Value: Atom tag },
                                Pattern.List { Tail: null, Items: [var singleton] }]
                                        }],
                                        Body: var reused
                                    },
                                    { Guard: null, Patterns: [Pattern.Variable { Name: VariableScopeNames.Wildcard } or Erlang.Pattern.Any], Body: var empty }
                        ]
                                }
                            },
                    Expr.Case
                            {
                                Value: Expr.Call
                                {
                                    Arguments: [
                        Expr.Binary
                                    {
                                        Operator: ErlangOperators.Append, Left: var prefix, Right: Expr.Binary
                                        {
                                            Operator: ErlangOperators.Append,
                                            Left: Expr.Variable middle, Right: Expr.List { Tail: null, Items: [Expr.Call { Arguments.Count: 0 } append] }
                                        }
                                    },
                        Expr.Literal key
                    ]
                                } inspect, Clauses: [
                                { Guard: null, Patterns: [Pattern.Tuple tuple], Body: Expr.Variable selected },
                                { Guard: null, Patterns: [Pattern.Variable other], Body: Expr.Variable fallback }
                    ]
                            }
                ]
                        }
                    }] || UnwrapResultPattern(singleton, out var alias) is not Pattern.List { Tail: null, Items: [Pattern.Variable head] }
                || !DistinctBindings(joined, head, other) || joined.Name != middle.Name
                || alias is not null && !DistinctBindings(joined, head, alias)
                || !(reused is Expr.List { Tail: null, Items: [Expr.Variable item] } && item.Name == head.Name
                    || reused is Expr.Variable original && original.Name == alias?.Name)
                || !IsNilExpression(empty) || fallback.Name != other.Name || !HasTupleTag(tuple, out var result)
                || !AttributeLiteral.TryNormalizeConstant(prefix, out var literal) || literal is not Cons { Tail: Nil } start
                || !TryResolveOrdinaryCallTarget(query, out var first) || !TryResolveOrdinaryCallTarget(append, out var second)
                || !TryResolveOrdinaryCallTarget(inspect, out var last))
            {
                return false;
            }

            int projection = -1;
            for (int i = 1; i < tuple.Items.Count; i++)
            {
                if (tuple.Items[i] is not Erlang.Pattern.Variable variable)
                {
                    return false;
                }
                if (variable.Name == VariableScopeNames.Wildcard)
                {
                    continue;
                }
                if (variable.Name != selected.Name || joined.Name == selected.Name || projection >= 0)
                {
                    return false;
                }
                projection = i;
            }

            if (projection < 0)
            {
                return false;
            }

            int none = Label();
            int join = Label();
            int unchanged = Label();
            EmitFrameAllocation(0, 1);
            EmitFrameInitialization(0, 1);
            owner.EmitConstant(input.Value, 0);
            owner.EmitCallLine(query, location);
            Call(first, query.Function, 1);
            owner.EmitRecordTest(
                none,
                XRegisterTag,
                0,
                tag,
                2
            );
            owner.EmitTuplePart(0, 1, 0);
            owner.Op(IsNonemptyList, LabelTag, none);
            owner.Operand(XRegisterTag, 0);
            owner.Op(GetList, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            owner.Operand(XRegisterTag, 0);
            owner.Op(IsNonemptyList, LabelTag, none);
            owner.Operand(XRegisterTag, 1);
            owner.Op(GetTail, XRegisterTag, 1);
            owner.Operand(XRegisterTag, 2);
            owner.Op(IsNil, LabelTag, none);
            owner.Operand(XRegisterTag, 2);
            owner.Op(IsNil, LabelTag, none);
            owner.Operand(XRegisterTag, 0);
            SaveOutgoingX(1, 0);
            JumpTo(join);
            Mark(none);
            owner.EmitConstant(Nil.Value, 0, YRegisterTag);
            Mark(join);
            owner.EmitLine(CallLocation(append, location));
            Call(second, append.Function, 0);
            EmitOwnedRecordHeap(2, 1);
            EmitListCell(
                XRegisterTag,
                0,
                AtomTag,
                NilAtomIndex
            );
            owner.MoveToX0(YRegisterTag, 0);
            EmitFrameInitialization(0, 1);
            Call(ErlangModuleNames.Module, ErlangOperators.Append, 2);
            EmitOwnedRecordHeap(2, 1);
            owner.instructions.WriteByte(PutList);
            owner.LiteralOperand(start.Head);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            owner.EmitConstant(key.Value, 1);
            owner.EmitCallLine(inspect, CallLocation(append, location));
            Call(last, inspect.Function, 2);
            owner.EmitRecordTest(
                unchanged,
                XRegisterTag,
                0,
                result,
                tuple.Items.Count
            );
            owner.EmitTuplePart(0, projection, 0);
            owner.EmitFrameReturn(1);
            Mark(unchanged);
            owner.EmitFrameReturn(1);

            return true;
        }

        private bool TryEmitSharedPairValue(FunctionDefinition function)
        {
            if (recursiveClosure is not null || owner.receiveScratchRegisters is not null || owner.ModuleOptimizationDisabled
                || function.Clauses is not [{ Guard: null } clause])
            {
                return false;
            }

            if (clause.Patterns is [] && clause.Body is Expr.Sequence
                {
                    Items: [
                    Expr.Match
                    {
                        Pattern: Pattern.Tuple { Items: [Pattern.Literal { Value: Atom key }, Pattern.Variable field] },
                        Value: Expr.Call { Arguments.Count: 0 } source
                    },
                    Expr.Case
                    {
                        Value: Expr.Call { Arguments: [Expr.Literal option] } query,
                        Clauses: [
                        { Guard: null, Patterns: [var blank], Body: Expr.Variable unchanged },
                        {
                            Guard: null, Patterns: [Pattern.Variable other], Body: Expr.Binary
                            {
                                Operator: ErlangOperators.Append,
                                Left: Expr.Variable left, Right: Expr.Binary
                                {
                                    Operator: ErlangOperators.Append,
                                    Left: Expr.Literal { Value: Cons { Tail: Nil } literal }, Right: Expr.Variable right
                                }
                            } append
                        }
                        ]
                    }
                ]
                } && DistinctBindings(field, other) && IsEmptyListPattern(blank) && field.Name == unchanged.Name
                && left.Name == field.Name && right.Name == other.Name
                && TryResolveOrdinaryCallTarget(source, out var first) && TryResolveOrdinaryCallTarget(query, out var second))
            {
                // Both successors consume the same field. Delay extraction
                // through the intervening call and materialize it at the fork.
                int add = Label();
                int badMatch = Label();
                EmitFrameAllocation(0, 1);
                EmitFrameInitialization(0, 1);
                owner.EmitCallLine(source, location);
                Call(first, source.Function, 0);
                SaveOutgoingX(0, 0);
                owner.EmitRecordTest(
                    badMatch,
                    XRegisterTag,
                    0,
                    key,
                    2
                );
                owner.EmitConstant(option.Value, 0);
                owner.EmitCallLine(query, CallLocation(source, location));
                Call(second, query.Function, 1);
                EmitSavedRecordField(0, 1, 1);
                owner.Op(IsNil, LabelTag, add);
                owner.Operand(XRegisterTag, 0);
                owner.MoveToX0(XRegisterTag, 1);
                owner.EmitFrameReturn(1);
                Mark(add);
                EmitOwnedRecordHeap(2, 2);
                owner.instructions.WriteByte(PutList);
                owner.LiteralOperand(literal.Head);
                owner.Operand(XRegisterTag, 0);
                owner.Operand(XRegisterTag, 0);
                owner.Op(Swap, XRegisterTag, 0);
                owner.Operand(XRegisterTag, 1);
                var at = CallLocation(query, location);
                owner.EmitArithmeticLine(append.SourceLine, ref at);
                owner.Op(TailExternalCallWithFrame, BeamWire.UnsignedTag, 2);
                owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, append.Operator, 2));
                owner.Operand(BeamWire.UnsignedTag, 1);
                EmitResultFailure(
                    badMatch,
                    CallLocation(source, location),
                    BadMatch,
                    0
                );

                return true;
            }

            if (clause.Patterns is not [Pattern.Variable input] || input.Name == VariableScopeNames.Wildcard
                || clause.Body is not Expr.Case { Value: Expr.Call inspect, Clauses: [{ Guard: null } success, { Guard: null } fallback] }
                || !TryResolveOrdinaryCallTarget(inspect, out var module))
            {
                return false;
            }

            if (inspect.Arguments is [Expr.Variable argument] && argument.Name == input.Name
                && success is
                {
                    Patterns: [Pattern.Tuple { Items: [Pattern.Literal { Value: Atom tag }, Pattern.Tuple nested] }],
                    Body: Expr.Tuple { Items: [Expr.Literal { Value: Atom found }, Expr.Variable projected] }
                }
                && fallback is
                {
                    Patterns: [Pattern.Variable { Name: VariableScopeNames.Wildcard } or Erlang.Pattern.Any],
                    Body: Expr.Tuple { Items: [Expr.Literal { Value: Atom missing }, Expr.Variable original] }
                }
                && original.Name == input.Name && HasTupleTag(nested, out var inner))
            {
                var names = new HashSet<string>(StringComparer.Ordinal) { input.Name };
                int index = -1;
                for (int i = 1; i < nested.Items.Count; i++)
                {
                    if (nested.Items[i] is not Erlang.Pattern.Variable name
                        || name.Name != VariableScopeNames.Wildcard && !names.Add(name.Name))
                    {
                        return false;
                    }

                    if (name.Name == projected.Name && name.Name != VariableScopeNames.Wildcard)
                    {
                        index = i;
                    }
                }

                if (index < 0)
                {
                    return false;
                }

                int fail = Label();
                Invoke(1);
                owner.EmitRecordTest(
                    fail,
                    XRegisterTag,
                    0,
                    tag,
                    2
                );
                owner.EmitTuplePart(0, 1, 0);
                owner.EmitRecordTest(
                    fail,
                    XRegisterTag,
                    0,
                    inner,
                    nested.Items.Count
                );
                EmitOwnedRecordHeap(3, 1);
                owner.EmitTuplePart(0, index, 0);
                EmitResultWrapper(found, XRegisterTag, 0);
                owner.EmitFrameReturn(1);
                Mark(fail);
                EmitOwnedRecordHeap(3, 0);
                EmitResultWrapper(missing, YRegisterTag, 0);
                owner.EmitFrameReturn(1);

                return true;
            }

            if (inspect.Arguments.Count != 0
                || success is not
                {
                    Patterns: [Pattern.Tuple { Items: [Pattern.Literal { Value: Atom reason }, Pattern.Variable payload] } pair],
                    Body: Expr.Call
                    {
                        Function: AutoImportNames.Exit or AutoImportNames.Throw or AutoImportNames.Error,
                        Arguments: [Expr.Tuple reconstructed]
                    } abort
                }
                || !ReturnsMatchedTuple(pair, reconstructed)
                || !TryResolveOrdinaryCallTarget(abort, out var resolved, allowControlTransfer: true) || resolved != ErlangModuleNames.Module
                || fallback is not
                {
                    Patterns: [Pattern.Variable alias], Body: Expr.Call
                    {
                        Module: null, DynamicRemote: false,
                        Arguments: [Expr.Variable value, Expr.Variable retained]
                    } tail
                }
                || !DistinctBindings(input, payload) || !DistinctBindings(input, alias)
                || alias.Name != value.Name || retained.Name != input.Name || !entries.TryGetValue((tail.Function, 2), out int entry))
            {
                return false;
            }

            int next = Label();
            Invoke(0);
            owner.EmitRecordTest(
                next,
                XRegisterTag,
                0,
                reason,
                2
            );
            owner.EmitCallLine(abort, CallLocation(inspect, location));
            EmitCheckedDecoderExit(abort, 1);
            Mark(next);
            ReloadOutgoingY(0, 1);
            EmitTailLocal(owner.LocalCallTarget(tail.Function, 2, entry), 2, 1);

            return true;

            void Invoke(int arity)
            {
                EmitFrameAllocation(1, 1);
                SaveOutgoingX(0, 0);
                owner.EmitCallLine(inspect, location);
                Call(module, inspect.Function, arity);
            }
        }

        private bool TryEmitSingletonTupleListReturns(FunctionDefinition function)
        {
            if (owner.ModuleOptimizationDisabled || !owner.SsaTypeInferenceEnabled || function.Arity != 1
                || function.Clauses is not
                [
                { Guard: null, Patterns: [var emptyPattern], Body: var emptyBody },
                { Guard: null, Patterns: [AliasPattern singleton], Body: Expr.Variable returned },
                {
                    Guard: null,
                    Patterns: [Pattern.Variable input],
                    Body: Expr.Call fallback
                }
                ]
                || ListEntryTest(emptyPattern) != IsNil
                || !AttributeLiteral.TryNormalizeConstant(emptyBody, out Term empty) || empty is not Nil
                || !TryReadPatternAlias(singleton, out var alias, out var shape)
                || alias.Name == VariableScopeNames.Wildcard || returned.Name != alias.Name
                || shape is not Pattern.List
                {
                    Items: [Pattern.Tuple { Items.Count: > 0 } tuple], Tail: null
                }
                || tuple.Items.Any(item => item is not global::Erlang.Pattern.Variable)
                || !DistinctBindings([alias, .. tuple.Items.Cast<Pattern.Variable>()
                    .Where(field => field.Name != VariableScopeNames.Wildcard)])
                || input.Name == VariableScopeNames.Wildcard
                || ReadEntryCallChain(fallback, [input.Name]) is not { } chain)
            {
                return false;
            }

            // Both fast paths return the original X0. The checked head and
            // suffix only occupy scratch registers, including on every retry.
            int nonCons = Label();
            int continueCall = Label();
            owner.EmitNonemptyList(0, nonCons);
            owner.EmitListParts(
                0,
                XRegisterTag,
                1,
                XRegisterTag,
                2
            );
            owner.EmitTupleCheck(1, tuple.Items.Count, continueCall);
            owner.EmitNilTest(XRegisterTag, 2, continueCall);
            owner.instructions.WriteByte(Return);

            Mark(nonCons);
            owner.EmitNilTest(XRegisterTag, 0, continueCall);
            owner.instructions.WriteByte(Return);

            Mark(continueCall);
            EmitEntryCallChain(
                chain.First,
                [input.Name],
                chain.Continuation,
                chain.RelocateBeforeTrim
            );

            return true;
        }

        private bool TryEmitSingletonListCheckedCalls(FunctionDefinition function, int functionInfo)
        {
            if (function.Clauses is not [
                {
                    Patterns: [Pattern.Variable input], Body: Expr.Call
                    { Module: null, DynamicRemote: false, Arguments: [Expr.List { Items: [Expr.Variable wrapped], Tail: null }] } forward
                } first,
                {
                    Guard: null, Patterns: [Pattern.List { Items: [Pattern.Variable head], Tail: null }],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match { Pattern: Pattern.Variable binding, Value: Expr.Call read },
                        Expr.Case
                        {
                            Value: Expr.Call check, Clauses: [
                            {
                                Guard: null, Patterns: [Pattern.Literal accepted], Body: Expr.Case
                                {
                                    Value: Expr.Call open, Clauses: [
                                    {
                                        Guard: null, Patterns: [Pattern.Literal ready],
                                        Body: Expr.Sequence { Items: [Expr.Call finish, Expr.Literal success] }
                                    },
                                    { Guard: null, Patterns: [Pattern.Variable rejected], Body: Expr.Variable returned }
                                ]
                                }
                            },
                            { Guard: null, Patterns: [Pattern.Variable other], Body: var failure }
                        ]
                        }
                    ]
                    }
                }
            ] || !DistinctBindings(head, binding, rejected) || returned.Name != rejected.Name
                || other.Name == head.Name || other.Name == binding.Name
                || first.Guard is not Expr.Call { Function: AutoImportNames.IsAtom }
                || ReadEntryTypeGuard(first, first.Guard) != (IsAtom, 0)
                || wrapped.Name != input.Name || forward.Function != function.Name
                || ReadRegisterTailList(first, forward) is not { } list
                || read.Arguments is not [Expr.Variable readInput] || readInput.Name != head.Name
                || check.Arguments is not [Expr.Variable checkedInput] || checkedInput.Name != binding.Name
                || finish.Arguments is not [Expr.Variable finalInput] || finalInput.Name != binding.Name
                || !AttributeLiteral.TryNormalizeConstant(failure, out Term failureValue)
                || open.Arguments.Count != 0
                || ReadEntryCall(read, [VariableScopeNames.Wildcard, head.Name]) is not { } producer
                || ReadEntryCall(check, [binding.Name]) is not { } checkCall
                || ReadEntryCall(open, []) is not { } openCall
                || ReadEntryCall(finish, [binding.Name]) is not { } finishCall)
            {
                return false;
            }

            int listEntry = Label();
            int openFailure = Label();
            int checkFailure = Label();
            owner.Op(IsAtom, LabelTag, listEntry);
            owner.Operand(XRegisterTag, 0);
            EmitRegisterTailList(forward, list);

            Mark(listEntry);
            owner.EmitNonemptyList(0, functionInfo);
            owner.EmitListParts(
                0,
                XRegisterTag,
                1,
                XRegisterTag,
                2
            );
            owner.Op(IsNil, LabelTag, functionInfo);
            owner.Operand(XRegisterTag, 2);
            EmitGeneralFrame(2, slots: 1);
            EmitEntryCall(producer);
            owner.MoveRegister(
                XRegisterTag,
                0,
                YRegisterTag,
                0
            );

            var previous = CallLocation(read, location);
            EmitEntryCall(checkCall, previous);
            EmitResultTest(accepted.Value, checkFailure);
            previous = CallLocation(check, previous);
            EmitEntryCall(openCall, previous);
            EmitResultTest(ready.Value, openFailure);
            previous = CallLocation(open, previous);
            Load(0);
            owner.Op(TrimFrame, BeamWire.UnsignedTag, 1);
            owner.Operand(BeamWire.UnsignedTag, 0);
            EmitEntryCall(finishCall, previous);
            owner.EmitConstant(success.Value, 0);
            owner.EmitFrameReturn(0);
            Mark(openFailure);
            owner.EmitFrameReturn(1);
            Mark(checkFailure);
            owner.EmitConstant(failureValue, 0);
            owner.EmitFrameReturn(1);

            return true;

            void EmitResultTest(Term value, int target)
            {
                owner.Op(ExactEqualTest, LabelTag, target);
                owner.Operand(XRegisterTag, 0);
                owner.LiteralOperand(value);
            }
        }
    }
}
