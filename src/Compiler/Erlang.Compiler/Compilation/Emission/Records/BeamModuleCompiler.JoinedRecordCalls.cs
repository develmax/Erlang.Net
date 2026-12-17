using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitConditionalConstruction(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns.Count: 0, Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match { Pattern: Erlang.Pattern.Variable mode, Value: Expr.Call select },
                        Expr.Case { Value: Expr.Variable variable } decision]
                    }
                }]
                || !ReadBooleanBranches(decision, out var yes, out var no)
                || yes is not Expr.Sequence
                {
                    Items: [
                    Expr.Match { Pattern: Erlang.Pattern.Variable first, Value: Expr.Call left },
                    Expr.Match { Pattern: Erlang.Pattern.Variable second, Value: Expr.Call right },
                    Expr.Case
                    {
                        Value: Expr.Call { Module: null, DynamicRemote: false, Arguments: [Expr.Variable a, Expr.Variable b] } check,
                        Clauses: [
                        { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom success }], Body: Expr.Call { Arguments: [var on] } enter },
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom error }, Erlang.Pattern.Variable reason] }],
                            Body: Expr.Tuple
                            {
                                Items: [Expr.Literal { Value: Atom outer },
                                    Expr.Tuple { Items: [Expr.Literal { Value: Atom inner }, Expr.Variable forwarded] }]
                            }
                        }]
                    }]
                }
                || no is not Expr.Call { Arguments: [var off] } skip
                || !DistinctBindings(
                    mode,
                    first,
                    second,
                    reason
                ) || mode.Name != variable.Name || first.Name != a.Name
                || second.Name != b.Name || reason.Name != forwarded.Name
                || !TryResolveOrdinaryCallTarget(select, out _) || !TryResolveOrdinaryCallTarget(left, out _)
                || !TryResolveOrdinaryCallTarget(right, out _) || !TryResolveOrdinaryCallTarget(enter, out _)
                || !TryResolveOrdinaryCallTarget(skip, out _) || ReadConstantArguments(select.Arguments) is not { } keys
                || ReadConstantArguments(left.Arguments) is not { } args || ReadConstantArguments(right.Arguments) is not { } extra
                || !HasOnlyProjectionOutcomes(check, [success], [error])
                || ReadProjectionFields(on) is not { } active || ReadProjectionFields(off) is not { } idle)
            {
                return false;
            }

            var slots = new Dictionary<string, int> { [first.Name] = 1, [second.Name] = 0 };
            var enabled = ReadFields(active, ErlangBooleanAtoms.True, slots);
            var disabled = ReadFields(idle, ErlangBooleanAtoms.False, []);
            if (enabled is null || disabled is null || CaseSourceLocation(decision) is not { } source)
            {
                return false;
            }

            int positive = Label();
            int forward = Label();
            int negative = Label();
            int invalid = Label();
            EmitFrameAllocation(0, 2);
            EmitFrameInitialization(0, 2);
            var at = EmitLiteralInvocation(select, keys, location);
            EmitBooleanSelector(positive, negative, invalid);
            var current = EmitLiteralInvocation(left, args, at);
            SaveOutgoingX(0, 1);
            current = EmitLiteralInvocation(right, extra, current);
            SaveOutgoingX(0, 0);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            Load(1);
            current = EmitBranchCall(check, current);
            owner.Op(IsTuple, LabelTag, forward);
            owner.EmitTypedRegister(0, LocalAtomOrTupleType);
            EmitOwnedRecordHeap(6, 1);
            owner.EmitTuplePart(0, 1, 0);
            EmitWrappingPair(inner, 0);
            EmitWrappingPair(outer, 0);
            owner.EmitFrameReturn(2);
            Mark(forward);
            EmitFields(enabled);
            EmitConstructionTail(enter, current);
            Mark(negative);
            EmitFields(disabled);
            EmitConstructionTail(skip, at);
            Mark(invalid);
            EmitCaseEnd(source);

            return true;

            void EmitConstructionTail(Expr.Call call, BeamSourceLocation previous)
            {
                if (call.Module is null && entries.TryGetValue((call.Function, 1), out int entry))
                {
                    EmitTailLocal(owner.LocalCallTarget(call.Function, 1, entry), 1, 2);

                    return;
                }

                EmitBranchTail(call, 2, previous);
            }

            (Term? Literal, int Slot)[]? ReadFields(IReadOnlyList<Expr> fields, string flag, Dictionary<string, int> saved)
            {
                var plan = new List<(Term?, int)>();
                foreach (var field in fields)
                {
                    if (field is Expr.Variable value && value.Name == mode.Name)
                    {
                        plan.Add((new Atom(flag), -1));
                    }
                    else if (field is Expr.Variable loaded && saved.TryGetValue(loaded.Name, out int slot))
                    {
                        plan.Add((null, slot));
                    }
                    else if (AttributeLiteral.TryNormalizeConstant(field, out Term literal))
                    {
                        plan.Add((literal, -1));
                    }
                    else
                    {
                        return null;
                    }
                }

                return plan.ToArray();
            }

            void EmitFields((Term? Literal, int Slot)[] fields)
            {
                EmitOwnedRecordHeap(fields.Length + 1, 0);
                owner.EmitTupleHeader(XRegisterTag, fields.Length);
                foreach (var field in fields)
                {
                    if (field.Literal is { } literal)
                    {
                        owner.LiteralOperand(literal);
                    }
                    else
                    {
                        owner.Operand(YRegisterTag, field.Slot);
                    }
                }
            }
        }

        // Passing a fresh construction directly to a private callee leaves the caller with
        // no other reference to the tuple. Never infer uniqueness from the record tag alone.
        private bool HasFreshRecordInputs(FunctionDefinition function, Expr.RecordUpdate update)
        {
            var signature = (function.Name, function.Arity);
            var sites = owner.atomCallSites ??= IndexAtomCallSites();

            return !owner.exportedFunctions.Contains(signature) && !sites.Indirect.Contains(signature)
                && sites.Direct.TryGetValue(signature, out var calls) && calls.Count != 0
                && calls.All(site => !site.InNestedScope && site.Call.Arguments is [Expr.RecordConstruction { Wildcard: null } record]
                    && record.Definition.Name == update.Name && record.Definition.Fields.Count + 1 == update.Arity
                    && record.Fields.Any(field => field.Value is Expr.Variable));
        }

        private bool TryEmitJoinedRecordCall(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input], Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match { Pattern: Erlang.Pattern.Variable saved, Value: Expr.Call create },
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable result, Value: Expr.Case
                            {
                                Value: Expr.Call select,
                                Clauses: [
                                {
                                    Guard: null, Patterns: [Erlang.Pattern.Tuple
                                    {
                                        Items: [
                                    Erlang.Pattern.Literal { Value: Atom kind }, Erlang.Pattern.Literal { Value: Atom key }, var unused]
                                    }],
                                    Body: Expr.Sequence
                                    {
                                        Items: [
                                      Expr.Match { Pattern: Erlang.Pattern.Variable binding, Value: Expr.Call replace },
                                      Expr.Tuple
                                        {
                                            Items: [Expr.Literal first, Expr.Literal second,
                                          Expr.List { Items: [Expr.Variable one], Tail: null }]
                                        }]
                                    }
                                },
                                { Guard: null, Patterns: [Erlang.Pattern.Variable other], Body: Expr.Variable fallback }]
                            }
                        },
                        Expr.Tuple
                        {
                            Items: [Expr.Literal { Value: Atom tag }, Expr.RecordUpdate
                            {
                                Value: Expr.Variable source, Fields: [{ Value: Expr.Variable left } a, { Value: Expr.Variable right } b]
                            } update]
                        }]
                    }
                }]
                || !DistinctBindings(
                    input,
                    saved,
                    result,
                    binding
                ) || !DistinctBindings(
                    input,
                    saved,
                    result,
                    other
                )
                || !IsWildcard(unused) || source.Name != input.Name || other.Name != fallback.Name || binding.Name != one.Name
                || !kind.Equals(first.Value) || !key.Equals(second.Value) || left.Name != saved.Name || right.Name != result.Name
                || a.Index >= b.Index || !TryResolveOrdinaryCallTarget(create, out _) || !TryResolveOrdinaryCallTarget(select, out _)
                || !TryResolveOrdinaryCallTarget(replace, out _) || ReadConstantArguments(create.Arguments) is not { } args
                || ReadConstantArguments(select.Arguments) is not { } keys || ReadConstantArguments(replace.Arguments) is not { } extra
                || !HasFreshRecordInputs(function, update))
            {
                return false;
            }

            int keep = Label();
            int join = Label();
            EmitFrameAllocation(1, 3);
            EmitFrameInitialization(0, 2);
            SaveOutgoingX(0, 2);
            var at = EmitLiteralInvocation(create, args, location);
            SaveOutgoingX(0, 1);
            at = EmitLiteralInvocation(select, keys, at);
            SaveOutgoingX(0, 0);
            owner.EmitRecordTest(
                keep,
                XRegisterTag,
                0,
                kind,
                3
            );
            owner.EmitTuplePart(0, 1, 0);
            owner.EmitAtomTest(0, key.Name, keep);
            EmitReplacementTriple(
                replace,
                extra,
                first.Value,
                second.Value,
                at
            );
            JumpTo(join);
            Mark(keep);
            Load(0);
            Mark(join);
            EmitOwnedRecordHeap(update.Arity + 1 + 3, 1);
            EmitOwnedRecordUpdate(
                update.Arity,
                YRegisterTag,
                2,
                0,
                [(a.Index, YRegisterTag, 1, null), (b.Index, XRegisterTag, 0, null)],
                unique: true
            );
            EmitWrappingPair(tag, 0);
            owner.EmitFrameReturn(3);

            return true;
        }

        private void EmitReplacementTriple(
            Expr.Call call,
            Term[] args,
            Term first,
            Term second,
            BeamSourceLocation at
        )
        {
            for (int i = args.Length - 1; i > 0; --i)
            {
                owner.EmitConstant(args[i], i);
            }

            EmitFrameInitialization(0, 1);
            if (args.Length != 0)
            {
                owner.EmitConstant(args[0], 0);
            }

            EmitBranchCall(call, at);
            EmitOwnedRecordHeap(ConsHeapWords + 4, 1);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 0);
            owner.EmitTupleHeader(XRegisterTag, 3);
            owner.LiteralOperand(first);
            owner.LiteralOperand(second);
            owner.Operand(XRegisterTag, 0);
        }
    }
}
