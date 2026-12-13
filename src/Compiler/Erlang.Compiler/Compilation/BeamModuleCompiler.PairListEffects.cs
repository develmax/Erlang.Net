using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitPairListEffects(FunctionDefinition function, int failure)
        {
            if (recursiveClosure is not null || owner.receiveScratchRegisters is not null
                || function.IsInlineFailure || owner.IsDeclaredNative((function.Name, function.Arity)))
            {
                return false;
            }

            return function.Arity == 2 ? TryEmitArgumentRejection(function)
                : function.Arity == 1 && (TryEmitConditionalApply(function)
                    || TryEmitPairPrefix(function, failure) || CanUseEntryTypeFacts()
                    && (TryEmitPairConsumer(function) || TryEmitFlagProjections(function)));
        }

        private bool IsDirectExternal(Expr.Call call) =>
            call is { DynamicRemote: false, Module: not null }
            && (TryResolveOrdinaryCallTarget(call, out _) || call is { Module: ErlangModuleNames.Module }
                && (call.Function, call.Arguments.Count) is (AutoImportNames.ModuleLoaded, 1)
                    or (SequenceTraceNames.Set or SequenceTraceNames.Print or SequenceTraceNames.SystemFlag, 2));

        private bool TryEmitArgumentRejection(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Patterns: [Erlang.Pattern.Variable first, Erlang.Pattern.Variable second],
                    Guard: Expr.Call { Function: AutoImportNames.IsAtom, Arguments: [Expr.Variable subject] } test,
                    Body: Expr.Call
                    {
                        Function: AutoImportNames.Error, Arguments: [
                        var reason, Expr.List { Tail: null, Items: [Expr.Variable left, Expr.Variable right] }]
                    } raise
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable a, Erlang.Pattern.Variable b], Body: Expr.Sequence
                    { Items: [Expr.Call { Arguments: [Expr.Variable x, Expr.Variable y] } effect, var result] }
                }]
                || !DistinctBindings(first, second) || !DistinctBindings(a, b) || subject.Name != first.Name
                || left.Name != first.Name || right.Name != second.Name || a.Name != x.Name || b.Name != y.Name
                || !owner.ResolvesErlangBif(test) || !owner.ResolvesErlangBif(raise) || !IsDirectExternal(effect)
                || !AttributeLiteral.TryNormalizeConstant(reason, out Term error)
                || !AttributeLiteral.TryNormalizeConstant(result, out Term answer))
            {
                return false;
            }

            int fallback = Label();
            owner.Op(IsAtom, LabelTag, fallback);
            owner.Operand(XRegisterTag, 0);
            EmitOwnedRecordHeap(4, 2);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 1), null, 1);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), 1, 1);
            owner.EmitConstant(error, 0);
            EmitPreparedTail(raise, location);
            Mark(fallback);
            EmitFrameAllocation(2, 0);
            EmitBranchCall(effect, location);
            owner.EmitConstant(answer, 0);
            owner.EmitFrameReturn();

            return true;
        }

        private bool TryEmitConditionalApply(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [AliasPattern alias], Body: Expr.Sequence
                    {
                        Items: [
                    Expr.Case
                        {
                            Value: Expr.Call { Arguments: [Expr.Variable selector] } test, Clauses: [
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.False } }],
                                Body: Expr.Call
                                {
                                    DynamicRemote: true, Function: AutoImportNames.Apply, Module: ErlangModuleNames.Module,
                                    Arguments: [Expr.Variable target, Expr.Literal { Value: Atom method }, Expr.List
                                    {
                                        Tail: null, Items: [
                                    var prefix, Expr.Call { Function: AutoImportNames.Self or AutoImportNames.Node, Arguments: [] } self,
                                    Expr.Variable context]
                                    }]
                                } apply
                            },
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }],
                                Body: Expr.Literal
                            }]
                        } choice,
                    Expr.Call { Arguments: [var key, Expr.Variable entire] } tail]
                    }
                },
                { Guard: null, Patterns: [Erlang.Pattern.Variable input], Body: Expr.Call { Arguments: [var other, Expr.Variable pass] } direct }]
                || !TryReadPatternAlias(alias, out var original, out var shape)
                || shape is not Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable module, Erlang.Pattern.Variable state] }
                || !DistinctBindings(original, module, state) || IsWildcard(input)
                || selector.Name != module.Name || target.Name != module.Name || context.Name != state.Name
                || entire.Name != original.Name || pass.Name != input.Name
                || !owner.ResolvesErlangBif(self) || !IsDirectExternal(test) || !IsDirectExternal(tail) || !IsDirectExternal(direct)
                || !AttributeLiteral.TryNormalizeConstant(prefix, out Term first)
                || !AttributeLiteral.TryNormalizeConstant(key, out Term constant)
                || !AttributeLiteral.TryNormalizeConstant(other, out Term forwarded))
            {
                return false;
            }

            int invoke = Label();
            int join = Label();
            int fallback = Label();
            int invalid = Label();
            EmitTupleArityGuard(0, 2, fallback);
            EmitFrameAllocation(1, 2);
            SaveOutgoingX(0, 1);
            SaveRequestField(0, 0, 0);
            ReloadOutgoingY(0, 0);
            EmitBranchCall(test, location);
            owner.EmitAtomSelection(
                0,
                invalid,
                ErlangBooleanAtoms.False,
                invoke,
                ErlangBooleanAtoms.True,
                join
            );
            Mark(invoke);
            EmitNullaryValue(self, 1);
            EmitSavedTuplePart(
                1,
                1,
                XRegisterTag,
                2
            );
            ReloadOutgoingY(0, 3);
            owner.EmitConstant(method, 4);
            owner.EmitSlotKills([0]);
            owner.EmitConstant(first, 0);
            owner.EmitCallLine(apply, location);
            owner.Op(DynamicApply, BeamWire.UnsignedTag, 3);
            Mark(join);
            ReloadOutgoingY(1, 1);
            owner.EmitConstant(constant, 0);
            EmitBranchTail(tail, 2, location);
            Mark(fallback);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            owner.EmitConstant(forwarded, 0);
            EmitPreparedTail(direct, location);
            Mark(invalid);
            EmitCaseEnd(CaseSourceLocation(choice));

            return true;
        }

        private sealed record FlagProjection(Expr.Binary Operation, Integer Mask, Atom Tag);

        private static List<FlagProjection>? ReadFlagProjections(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable source],
                    Body: Expr.Sequence { Items: [_, .., Expr.List { Tail: null, Items: var pairs }] } body
                }]
                || IsWildcard(source) || pairs.Count != body.Items.Count - 1 || pairs.Count > byte.MaxValue)
            {
                return null;
            }

            var bound = new HashSet<string>(StringComparer.Ordinal) { source.Name };
            var result = new List<FlagProjection>();
            for (int i = 0; i < pairs.Count; i++)
            {
                if (body.Items[i] is not Expr.Match
                    {
                        Pattern: Erlang.Pattern.Variable saved, Value: Expr.Binary
                        {
                            Operator: ErlangOperators.Greater, Left: Expr.Binary
                            {
                                Operator: ErlangOperators.BitwiseAnd,
                                Left: Expr.Variable input, Right: Expr.Literal { Value: Integer mask }
                            } operation,
                            Right: Expr.Literal { Value: Integer zero }
                        }
                    }
                    || pairs[i] is not Expr.Tuple { Items: [Expr.Literal { Value: Atom tag }, Expr.Variable read] }
                    || source.Name != input.Name || !zero.Value.IsZero || mask.Value <= 0 || mask.Value > int.MaxValue
                    || IsWildcard(saved) || !bound.Add(saved.Name) || saved.Name != read.Name)
                {
                    return null;
                }

                result.Add(new(operation, mask, tag));
            }

            return result;
        }

        private bool TryEmitFlagProjections(FunctionDefinition function)
        {
            if (ReadFlagProjections(function) is not { } plan)
            {
                return false;
            }

            // On success the first band proves the input integer. Every
            // non-negative mask bounds the result even for negative inputs.
            var previous = location;
            for (int i = 0; i < plan.Count; i++)
            {
                var step = plan[i];
                int target = (i + 1) % plan.Count;
                owner.EmitArithmeticLine(step.Operation.SourceLine, ref previous);
                owner.Op(GcBifTwo, LabelTag, 0);
                owner.Operand(BeamWire.UnsignedTag, i + 1);
                owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, step.Operation.Operator, 2));
                if (i == 0)
                {
                    owner.Operand(XRegisterTag, 0);
                }
                else
                {
                    owner.EmitTypedRegister(0, IntegerTypeBits);
                }

                owner.LiteralOperand(step.Mask);
                owner.Operand(XRegisterTag, target);
                if (target == 0)
                {
                    EmitOwnedRecordHeap(plan.Count * (3 + ConsHeapWords), plan.Count);
                }

                owner.Op(BifTwo, LabelTag, 0);
                owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, ErlangOperators.GreaterOrEqual, 2));
                owner.EmitTypedRegister(
                    target,
                    IntegerTypeBits,
                    0,
                    (long)step.Mask.Value
                );
                owner.LiteralOperand(Term.I(1));
                owner.Operand(XRegisterTag, target);
            }

            for (int i = plan.Count - 1; i >= 0; i--)
            {
                int value = (i + 1) % plan.Count;
                owner.EmitTupleHeader(XRegisterTag, 2, value);
                owner.LiteralOperand(plan[i].Tag);
                owner.Operand(XRegisterTag, value);
                EmitBranchCons(() => owner.Operand(XRegisterTag, value), value == 0 ? null : 0, 0);
            }

            owner.instructions.WriteByte(BeamEmissionFormat.Return);

            return true;
        }

        private bool TryEmitPairPrefix(FunctionDefinition function, int failure)
        {
            if (function.Clauses is not [
                { Guard: null, Patterns: [var nil], Body: Expr.Call { Arguments: [var one, var two] } zero },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Tuple tuple], Body: Expr.Sequence
                    {
                        Items: [
                    Expr.Match { Pattern: Erlang.Pattern.Variable result, Value: Expr.Call { Arguments: [Expr.Variable mask] } decode },
                    Expr.Call
                        {
                            Module: null, DynamicRemote: false, Arguments: [Expr.List
                            {
                                Tail: Expr.Variable tail,
                                Items: [Expr.Tuple { Items: [var head, Expr.Variable first] }, Expr.Tuple
                                {
                                    Items: [
                            var nested, Expr.Tuple { Items: [Expr.Variable left, Expr.Variable right] }]
                                }]
                            }]
                        } forward]
                    }
                }]
                || !IsEmptyListPattern(nil) || !IsDirectExternal(zero) || !TryResolveOrdinaryCallTarget(decode, out _)
                || !entries.TryGetValue((forward.Function, 1), out int entry)
                || ReadIndependentFields(tuple, []) is not { } fields || IsWildcard(result) || fields.ContainsKey(result.Name)
                || tail.Name != result.Name || !fields.TryGetValue(mask.Name, out int input)
                || !fields.TryGetValue(first.Name, out int a) || !fields.TryGetValue(left.Name, out int b)
                || !fields.TryGetValue(right.Name, out int c) || a >= c || c >= b
                || !AttributeLiteral.TryNormalizeConstant(head, out Term label)
                || !AttributeLiteral.TryNormalizeConstant(nested, out Term key)
                || !AttributeLiteral.TryNormalizeConstant(one, out Term x)
                || !AttributeLiteral.TryNormalizeConstant(two, out Term y))
            {
                return false;
            }

            int empty = Label();
            owner.Op(IsTuple, LabelTag, empty);
            owner.Operand(XRegisterTag, 0);
            owner.Op(TestArity, LabelTag, failure);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(BeamWire.UnsignedTag, tuple.Items.Count);
            EmitFrameAllocation(1, 1);
            SaveOutgoingX(0, 0);
            owner.EmitTuplePart(0, input, 0);
            EmitBranchCall(decode, location);
            EmitOwnedRecordHeap(3 * 3 + 2 * ConsHeapWords, 1);
            EmitSavedTuplePart(
                0,
                a,
                XRegisterTag,
                1
            );
            EmitSavedTuplePart(
                0,
                c,
                XRegisterTag,
                2
            );
            EmitSavedTuplePart(
                0,
                b,
                XRegisterTag,
                3
            );
            owner.EmitTupleHeader(XRegisterTag, 2, 2);
            owner.Operand(XRegisterTag, 3);
            owner.Operand(XRegisterTag, 2);
            Prepend(key, 2);
            Prepend(label, 1);
            EmitTailLocal(owner.LocalCallTarget(forward.Function, 1, entry), 1, 1);
            Mark(empty);
            owner.Op(IsNil, LabelTag, failure);
            owner.Operand(XRegisterTag, 0);
            owner.EmitConstant(y, 1);
            owner.EmitConstant(x, 0);
            EmitPreparedTail(zero, location);

            return true;

            void Prepend(Term tag, int value)
            {
                owner.EmitTupleHeader(XRegisterTag, 2, value);
                owner.LiteralOperand(tag);
                owner.Operand(XRegisterTag, value);
                EmitBranchCons(() => owner.Operand(XRegisterTag, value), 0, 0);
            }
        }

        private bool TryEmitPairConsumer(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.List
                    {
                        Items: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable a, Erlang.Pattern.Variable b] }],
                        Tail: Erlang.Pattern.Variable tail
                    }], Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match { Pattern: var ignored, Value: Expr.Call { Arguments: [Expr.Variable first, Expr.Variable second] } effect },
                        Expr.Call { Module: null, DynamicRemote: false, Arguments: [Expr.Variable next] } repeat]
                    }
                },
                { Guard: null, Patterns: [var nil], Body: var constant }]
                || !DistinctBindings(a, b, tail) || a.Name != first.Name || b.Name != second.Name || !IsWildcard(ignored)
                || !IsEmptyListPattern(nil) || next.Name != tail.Name || repeat.Function != function.Name
                || !IsDirectExternal(effect) || !AttributeLiteral.TryNormalizeConstant(constant, out Term result)
                || !entries.TryGetValue((function.Name, 1), out int entry))
            {
                return false;
            }

            bool seeded = false;
            if (!HasOnlyLocalCalls(
                function,
                1,
                (caller, site) =>
            {
                if (ReferenceEquals(site, repeat))
                {
                    return true;
                }

                foreach (var row in caller.Clauses)
                {
                    if (row is
                        {
                            Body: Expr.Sequence
                            {
                                Items: [
                        Expr.Match
                                {
                                    Pattern: Erlang.Pattern.Variable suffix,
                                    Value: Expr.Call { Module: null, DynamicRemote: false, Arguments.Count: 1 } make
                                },
                        Expr.Call { Arguments: [Expr.List { Tail: Expr.Variable end, Items: var prefix }] } consumer]
                            }
                        }
                        && ReferenceEquals(site, consumer) && end.Name == suffix.Name && !IsWildcard(suffix)
                        && prefix.All(item => item is Expr.Tuple { Items.Count: 2 })
                        && localFunctions.TryGetValue((make.Function, 1), out var decode)
                        && !owner.IsDeclaredNative((make.Function, 1)) && ReadFlagProjections(decode) is not null)
                    {
                        seeded = true;

                        return true;
                    }
                }

                return false;
            }
            ) || !seeded)
            {
                return false;
            }

            int empty = Label();
            owner.Op(IsNonemptyList, LabelTag, empty);
            owner.Operand(XRegisterTag, 0);
            EmitFrameAllocation(1, 1);
            owner.Op(GetList, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(YRegisterTag, 0);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitTuplePart(0, 1, 0);
            owner.Op(Swap, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            EmitBranchCall(effect, location);
            ReloadOutgoingY(0, 0);
            EmitTailLocal(owner.LocalCallTarget(function.Name, 1, entry), 1, 1);
            Mark(empty);
            owner.EmitLiteralReturn(result);

            return true;
        }
    }
}
