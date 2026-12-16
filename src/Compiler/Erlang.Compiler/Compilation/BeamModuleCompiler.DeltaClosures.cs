using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record BoundedDelta(
            Expr.Call Read,
            Expr.Call Convert,
            Expr.Binary Difference,
            Integer Floor
        );

        private BoundedDelta? ReadBoundedDelta(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable baseValue, Value: Expr.Call
                            {
                                Arguments: [
                            Expr.Call { Arguments.Count: 0 } read]
                            } convert
                        },
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable value, Value: Expr.Binary
                            {
                                Operator: ErlangOperators.Minus,
                                Left: Expr.Variable source, Right: Expr.Variable right
                            } difference
                        },
                        Expr.If
                        {
                            Clauses: [
                            {
                                Guard: Expr.Binary
                                {
                                    Operator: ErlangOperators.Greater, Left: Expr.Variable compared,
                                    Right: Expr.Literal { Value: Integer minimum }
                                }, Body: Expr.Variable same
                            },
                            { Guard: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }, Body: Expr.Literal lower }]
                        }]
                    }
                }]
                || !DistinctBindings(input, baseValue, value) || input.Name != source.Name || right.Name != baseValue.Name
                || compared.Name != value.Name || same.Name != value.Name || !minimum.Equals(lower.Value)
                || !TryResolveOrdinaryCallTarget(read, out _) || !TryResolveOrdinaryCallTarget(convert, out _)
                || owner.IsDeclaredNative((function.Name, function.Arity)))
            {
                return null;
            }

            return new(
                read,
                convert,
                difference,
                minimum
            );
        }

        private bool TryEmitBoundedDelta(FunctionDefinition function)
        {
            if (recursiveClosure is not null || !CanUseEntryTypeFacts() || ReadBoundedDelta(function) is not { } plan)
            {
                return false;
            }

            int floor = Label();
            EmitFrameAllocation(1, 1);
            SaveOutgoingX(0, 0);
            var at = EmitBranchCall(plan.Read, location);
            at = EmitBranchCall(plan.Convert, at);
            owner.EmitArithmeticLine(plan.Difference.SourceLine, ref at);
            owner.Op(GcBifTwo, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 1);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, plan.Difference.Operator, 2));
            owner.Operand(YRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            owner.Op(IsLess, LabelTag, floor);
            owner.LiteralOperand(plan.Floor);
            owner.EmitTypedRegister(0, NumberTypeBits);
            owner.EmitFrameReturn(1);
            Mark(floor);
            owner.EmitConstant(plan.Floor, 0);
            owner.EmitFrameReturn(1);

            return true;
        }

        private long? ReadCapturedDeltaBound(FunctionDefinition function, int parameter)
        {
            long? bound = null;
            bool known = HasOnlyLocalCalls(
                function,
                function.Arity,
                (caller, invocation) =>
            {
                if (invocation.Arguments[parameter] is not Expr.Variable input)
                {
                    return false;
                }

                var expressions = LocalFunctionEntries.ClauseExpressions(caller.Clauses).SelectMany(LocalFunctionEntries.Walk).ToArray();
                var scopes = expressions.OfType<Expr.Fun>().Where(closure => LocalFunctionEntries.Walk(closure)
                    .Any(site => ReferenceEquals(site, invocation))).ToArray();
                if (scopes is not [Expr.Fun { SelfName: null, Clauses: [{ Guard: null, Patterns.Count: 0 }] } scope]
                    || !ClosureCaptures.Capture(scope, new Dictionary<string, Term>(StringComparer.Ordinal)
                    { [input.Name] = Nil.Value }).ContainsKey(input.Name))
                {
                    return false;
                }

                foreach (var branch in expressions.OfType<Expr.Case>())
                {
                    if (branch.Value is Expr.Call { Module: null, DynamicRemote: false, Arguments.Count: 1 } read
                        && localFunctions.TryGetValue((read.Function, 1), out var local) && ReadBoundedDelta(local) is { } plan
                        && TermOrderLowerBound(plan.Floor) is long minimum
                        && branch.Clauses.Any(row => row.Patterns is [Erlang.Pattern.Variable name]
                            && !IsWildcard(name) && input.Name == name.Name && HasUnshadowedInvocationOfClosure(row, scope)))
                    {
                        bound = bound.HasValue ? Math.Min(bound.Value, minimum) : minimum;

                        return true;
                    }
                }

                return false;
            }
            );

            return known ? bound : null;

            static bool HasUnshadowedInvocationOfClosure(Clause row, Expr.Fun closure)
            {
                var body = LocalFunctionEntries.Walk(row.Body).ToArray();

                return body.Any(item => ReferenceEquals(item, closure))
                    && !body.Any(item => item is Expr.ListComprehension or Expr.BinaryComprehension or Expr.MapComprehension
                        && LocalFunctionEntries.Walk(item).Any(nested => ReferenceEquals(nested, closure)));
            }
        }

        private bool TryEmitScaledEffect(FunctionDefinition function)
        {
            if (recursiveClosure is not null || !CanUseEntryTypeFacts() || function.Clauses is not [
                {
                    Guard: null, Patterns: [var ignored, Erlang.Pattern.Variable size, Erlang.Pattern.Variable arg],
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Call
                        {
                            Arguments: [Expr.Binary
                            {
                                Operator: ErlangOperators.Multiply, Left: Expr.Variable input,
                                Right: Expr.Literal { Value: Integer multiplier }
                            } scale]
                        } wait,
                            Expr.Case
                        {
                            Value: Expr.Variable selector, Clauses: [
                            { Patterns: [Erlang.Pattern.Variable test], Body: Expr.Call { Arguments: [var constant] } effect } first,
                            { Guard: null, Patterns: [var other], Body: Expr.Literal }]
                        },
                            Expr.Call { Arguments.Count: 0 } finish]
                    }
                }]
                || !DistinctBindings(size, arg, test) || !IndependentVariables(
                    [ignored],
                    size,
                    arg,
                    test
                )
                || !IsWildcard(other) || input.Name != size.Name || selector.Name != arg.Name
                || !AttributeLiteral.TryNormalizeConstant(constant, out var value)
                || !TryResolveOrdinaryCallTarget(wait, out _) || !TryResolveOrdinaryCallTarget(effect, out _)
                || !TryResolveOrdinaryCallTarget(finish, out _) || ReadNumericGuardChoices(first.Guard, test) is not { } choices)
            {
                return false;
            }

            long? lower = ReadCapturedDeltaBound(function, 1);
            int accepted = Label();
            int end = Label();
            var at = location;
            owner.EmitArithmeticLine(scale.SourceLine, ref at);
            owner.Op(GcBifTwo, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 3);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, scale.Operator, 2));
            if (lower.HasValue)
            {
                owner.EmitTypedRegister(1, NumberTypeBits, lower: lower);
            }
            else
            {
                owner.Operand(XRegisterTag, 1);
            }
            owner.LiteralOperand(multiplier);
            owner.Operand(XRegisterTag, 0);
            EmitFrameAllocation(3, 1);
            SaveOutgoingX(2, 0);
            at = EmitBranchCall(wait, at);
            for (int i = 0; i < choices.Length; ++i)
            {
                bool last = i == choices.Length - 1;
                bool exact = choices[i] is Atom or Nil;
                owner.Op(last ? exact ? ExactEqualTest : NumericEqualTest : exact ? ExactNotEqualTest : NumericNotEqualTest,
                    LabelTag, last ? end : accepted);
                owner.Operand(YRegisterTag, 0);
                owner.LiteralOperand(choices[i]);
            }

            Mark(accepted);
            owner.EmitSlotKills([0]);
            owner.EmitConstant(value, 0);
            EmitBranchCall(effect, at);
            Mark(end);
            EmitBranchTail(finish, 1, at);

            return true;
        }

        private bool TryEmitSelectedClosures(FunctionDefinition function, int failure)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || function.Clauses.Count < 2 || function.Arity < 2)
            {
                return false;
            }

            var rows = new Dictionary<Atom, Action>();
            foreach (var row in function.Clauses)
            {
                if (row is not { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom key }, ..] }
                    || row.Patterns.Skip(1).Any(pattern => pattern is not Erlang.Pattern.Variable)
                    || !DistinctBindings(row.Patterns.Skip(1).Cast<Erlang.Pattern.Variable>().ToArray()))
                {
                    return false;
                }

                var registers = row.Patterns.Skip(1).Cast<Erlang.Pattern.Variable>().Select((item, i) => (item.Name, Index: i + 1))
                    .ToDictionary(pair => pair.Name, pair => pair.Index, StringComparer.Ordinal);
                Expr.Fun closure;
                Expr.Call invoke;
                if (row.Body is Expr.Call { Arguments: [Expr.Fun direct] } run)
                {
                    closure = direct;
                    invoke = run;
                }
                else if (row.Body is Expr.Sequence
                {
                    Items: [
                        Expr.Match { Pattern: Erlang.Pattern.Variable binding, Value: Expr.Fun value },
                        Expr.Call { Arguments: [Expr.Variable argument] } apply]
                }
                    && !IsWildcard(binding) && binding.Name == argument.Name && !registers.ContainsKey(binding.Name))
                {
                    closure = value;
                    invoke = apply;
                }
                else
                {
                    return false;
                }
                if (closure.SelfName is not null || !TryResolveOrdinaryCallTarget(invoke, out _) || rows.ContainsKey(key))
                {
                    return false;
                }

                var bindings = registers.Keys.ToDictionary(name => name, _ => (Term)Nil.Value, StringComparer.Ordinal);
                var captures = ClosureCaptures.Capture(closure, bindings);
                if (captures.Count + closure.Clauses[0].Patterns.Count > BeamWire.MaximumArity || captures.Count == 0)
                {
                    return false;
                }
                int live = captures.Keys.Max(name => registers[name]) + 1;
                // The select table and make_fun instruction order are independent
                // of definition order. For single-clause value groups the Core
                // match fold visits the annotated rows in reverse order, then
                // prepends each local definition (beam_core_to_ssa:umatch_list).
                // ReadGuardedClosureDefinitionOrder feeds a LIFO work list.
                int definitionOrder = function.Clauses.Count - rows.Count - 1;
                rows.Add(
                    key,
                    () =>
                {
                    owner.EmitClosureAllocation(captures.Count, live, 1);
                    EmitGeneralClosure(closure, heapChecked: true, captureRegisters: registers);
                    owner.coreDefinitionOrdinals.TryAdd(owner.closures[^1].Name, definitionOrder);
                    EmitPreparedTail(invoke, location);
                }
                );
            }

            var branches = rows.OrderByDescending(row => row.Key, Comparer<Atom>.Create(CompareAtoms))
                .Select(row => (row.Key, row.Value, Target: Label())).ToArray();
            owner.EmitMembershipSelect(0, failure, branches.Reverse().Select(row => ((Term)row.Key, row.Target)));
            foreach (var branch in branches)
            {
                Mark(branch.Target);
                branch.Value();
            }

            return true;
        }

        private bool TryEmitCaughtReply(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is { SelfName: not null } or { GuardFailure: not null } || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable first, Erlang.Pattern.Variable second],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Call { Arguments.Count: 0 } effect,
                        Expr.Case
                        {
                            Value: Expr.Catch { Operand: Expr.Call { Arguments: [Expr.Variable input] } read }, Clauses: [
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Tuple
                                {
                                    Items: [
                                Erlang.Pattern.Literal { Value: Atom key }, Erlang.Pattern.Variable captured]
                                }], Body: Expr.Call failed
                            },
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Variable value],
                                Body: Expr.Binary
                                {
                                    Operator: ErlangOperators.Send, Left: Expr.Variable target,
                                    Right: Expr.Tuple
                                    {
                                        Items: [Expr.Call { Function: AutoImportNames.Self, Arguments.Count: 0 } self,
                                        Expr.Variable same]
                                    }
                                } send
                            }]
                        }]
                    }
                }]
                || !DistinctBindings(first, second, captured) || !DistinctBindings(first, second, value)
                || !MatchesVariables(failed.Arguments, captured) || value.Name != same.Name
                || input.Name == target.Name || input.Name != first.Name && input.Name != second.Name
                || target.Name != first.Name && target.Name != second.Name
                || !owner.ResolvesErlangBif(self) || !TryResolveOrdinaryCallTarget(effect, out _)
                || !TryResolveOrdinaryCallTarget(read, out _) || !TryResolveOrdinaryCallTarget(failed, out _, allowControlTransfer: true))
            {
                return false;
            }

            int source = input.Name == first.Name ? 0 : 1;
            int complete = Label();
            int reply = Label();
            EmitFrameAllocation(2, 3);
            EmitFrameInitialization(2, 3);
            SaveOutgoingX(source, 0);
            SaveOutgoingX(1 - source, 1);
            var at = EmitBranchCall(effect, location);
            owner.Op(CatchEnter, YRegisterTag, 2);
            owner.Operand(LabelTag, complete);
            ReloadOutgoingY(0, 0);
            owner.EmitSlotKills([0]);
            at = EmitBranchCall(read, at);
            Mark(complete);
            owner.Op(CatchEnd, YRegisterTag, 2);
            owner.EmitRecordTest(
                reply,
                XRegisterTag,
                0,
                key,
                2
            );
            owner.EmitTuplePart(0, 1, 0);
            EmitBranchTail(failed, 3, at);
            Mark(reply);
            EmitOwnedRecordHeap(3, 1);
            EmitZeroGuardBif(self.Function, 1);
            owner.EmitTupleHeader(XRegisterTag, 2, 1);
            owner.Operand(XRegisterTag, 1);
            owner.Operand(XRegisterTag, 0);
            ReloadOutgoingY(1, 0);
            EmitMessageSource(send, at);
            owner.EmitFrameReturn(3);

            return true;
        }
    }
}
