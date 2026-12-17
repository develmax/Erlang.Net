using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitEventConstructors(FunctionDefinition function, int failure)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null
                || function.IsInlineFailure || owner.IsDeclaredNative((function.Name, function.Arity)))
            {
                return false;
            }

            return function.Arity switch
            {
                1 => TryEmitRetainedSetupPair(function) || TryEmitSelectedConstructors(function, failure),
                2 => TryEmitOpenedRecord(function),
                _ => false
            };
        }

        private bool TryEmitRetainedSetupPair(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Tuple
                    {
                        Items: [Erlang.Pattern.Variable input, Erlang.Pattern.Tuple
                        {
                            Items: [Erlang.Pattern.Literal { Value: Atom key }, Erlang.Pattern.Variable extra]
                        }]
                    }], Body: Expr.Case
                    {
                        Value: Expr.Call { Arguments: [Expr.Variable initial, Expr.Literal option] } produce,
                        Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple
                            {
                                Items: [Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable payload]
                            }],
                            Body: Expr.Sequence
                            {
                                Items: [
                                    Expr.Call effect, Expr.Tuple { Items: [Expr.Literal marker, Expr.Variable result] }]
                            }
                        },
                        { Guard: null, Patterns: [Erlang.Pattern.Variable other], Body: Expr.Variable unchanged }]
                    }
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable source],
                    Body: Expr.Call { Arguments: [Expr.Variable value, var empty] } fallback
                }]
                || !DistinctBindings(input, extra, payload) || !DistinctBindings(input, extra, other)
                || initial.Name != input.Name || payload.Name != result.Name || !tag.Equals(marker.Value)
                || !MatchesVariables(effect.Arguments, payload, extra) || other.Name != unchanged.Name
                || IsWildcard(source) || source.Name != value.Name || !TryFoldSourceConstant(empty, out var defaultValue)
                || !TryResolveOrdinaryCallTarget(produce, out _) || !TryResolveOrdinaryCallTarget(effect, out _)
                || !TryResolveOrdinaryCallTarget(fallback, out _))
            {
                return false;
            }

            int rejected = Label();
            int ordinary = Label();
            EmitTupleArityGuard(0, 2, ordinary);
            owner.EmitTuplePart(0, 1, 1);
            EmitDetailRecordTest(
                1,
                2,
                key,
                ordinary
            );
            EmitFrameAllocation(2, 2);
            EmitFrameInitialization(0, 1);
            SaveOutgoingX(1, 1);
            owner.EmitTuplePart(0, 0, 0);
            owner.EmitConstant(option.Value, 1);
            var at = EmitBranchCall(produce, location);
            SaveOutgoingX(0, 0);
            EmitDetailRecordTest(
                0,
                2,
                tag,
                rejected
            );
            owner.EmitTuplePart(0, 1, 0);
            owner.EmitTuplePart(
                1,
                1,
                1,
                YRegisterTag
            );
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                1
            );
            EmitRangeTrim(1, 1);
            EmitBranchCall(effect, at);
            ReloadOutgoingY(0, 0);
            owner.EmitFrameReturn(1);
            Mark(rejected);
            owner.EmitFrameReturn(2);
            Mark(ordinary);
            owner.EmitConstant(defaultValue, 1);
            EmitPreparedTail(fallback, location);

            return true;
        }

        private bool TryEmitOpenedRecord(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input, Erlang.Pattern.Variable context],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Call { Arguments: [Expr.Literal first, Expr.Literal second] } effect,
                        Expr.Case
                        {
                            Value: Expr.Call { Arguments: [Expr.Variable name, var options] } open,
                            Clauses: [
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Tuple
                                {
                                    Items: [Erlang.Pattern.Literal { Value: Atom key }, Erlang.Pattern.Variable handle]
                                }],
                                Body: Expr.Sequence
                                {
                                    Items: [
                                            Expr.Match
                                    {
                                        Pattern: Erlang.Pattern.Variable bound, Value: Expr.Call { Arguments: [] } extra
                                    },
                                            Expr.Match { Pattern: Erlang.Pattern.Variable record, Value: var product },
                                            Expr.Tuple { Items: [Expr.Literal tag, Expr.Variable result] }]
                                }
                            },
                            { Guard: null, Patterns: [Erlang.Pattern.Variable other], Body: Expr.Variable unchanged }]
                        }]
                    }
                }]
                || !DistinctBindings(
                    input,
                    context,
                    handle,
                    bound,
                    record
                ) || !DistinctBindings(input, context, other)
                || name.Name != input.Name || result.Name != record.Name || other.Name != unchanged.Name
                || !TryResolveOrdinaryCallTarget(effect, out _) && !(effect.Function == AutoImportNames.ProcessFlag && owner.ResolvesErlangBif(effect))
                || !TryResolveOrdinaryCallTarget(open, out _) || !TryResolveOrdinaryCallTarget(extra, out _)
                || !TryFoldSourceConstant(options, out var arguments) || ReadFoldTuple(product) is not { } tuple)
            {
                return false;
            }

            var sources = new Dictionary<string, (int Tag, int Index)>
            {
                [input.Name] = (YRegisterTag, 2),
                [context.Name] = (YRegisterTag, 1),
                [handle.Name] = (XRegisterTag, 1),
                [bound.Name] = (XRegisterTag, 0)
            };
            if (tuple.Items.Any(item => !TryFoldSourceConstant(item, out _)
                && (item is not Expr.Variable variable || !sources.ContainsKey(variable.Name))))
            {
                return false;
            }

            int reject = Label();
            EmitFrameAllocation(2, 3);
            EmitFrameInitialization(0, 1);
            SaveOutgoingX(1, 1);
            SaveOutgoingX(0, 2);
            owner.EmitConstant(second.Value, 1);
            owner.EmitConstant(first.Value, 0);
            var at = EmitBranchCall(effect, location);
            owner.EmitConstant(arguments, 1);
            ReloadOutgoingY(2, 0);
            at = EmitBranchCall(open, at);
            SaveOutgoingX(0, 0);
            EmitDetailRecordTest(
                0,
                2,
                key,
                reject
            );
            EmitBranchCall(extra, at);
            EmitOwnedRecordHeap(tuple.Items.Count + 4, 1);
            owner.EmitTuplePart(
                0,
                1,
                1,
                YRegisterTag
            );
            EmitPreparedProduct(
                tuple,
                sources,
                XRegisterTag,
                0
            );
            owner.EmitTupleHeader(XRegisterTag, 2, 0);
            owner.LiteralOperand(tag.Value);
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(3);
            Mark(reject);
            owner.EmitFrameReturn(3);

            return true;
        }

        private void EmitPreparedProduct(
            Expr.Tuple tuple,
            Dictionary<string, (int Tag, int Index)> sources,
            int targetTag,
            int target
        )
        {
            owner.EmitTupleHeader(targetTag, tuple.Items.Count, target);
            foreach (var expression in tuple.Items)
            {
                if (TryFoldSourceConstant(expression, out var literal))
                {
                    owner.LiteralOperand(literal);
                }
                else
                {
                    var source = sources[((Expr.Variable)expression).Name];
                    owner.Operand(source.Tag, source.Index);
                }
            }
        }

        private sealed record SelectedConstructor(
            Atom? Selector,
            List<Expr.Call> Calls,
            Expr.Tuple Product,
            Term Tag,
            Dictionary<string, (int Tag, int Index)> Sources,
            Expr.Call? Effect,
            int Slots
        );

        private SelectedConstructor? ReadSelectedConstructor(Clause row)
        {
            if (row is not
                {
                    Guard: null, Patterns: [var pattern],
                    Body: Expr.Sequence { Items: [.., Expr.Tuple { Items: [Expr.Literal tag, var result] }] } sequence
                })
            {
                return null;
            }

            Atom? selector = null;
            Erlang.Pattern.Variable? payload = null;
            if (pattern is Erlang.Pattern.Tuple
                {
                    Items: [var nil, Erlang.Pattern.Tuple
                    {
                        Items: [Erlang.Pattern.Literal { Value: Atom key }, Erlang.Pattern.Variable argument]
                    }]
                } && ReadClosedListPattern(nil) is Nil && !IsWildcard(argument))
            {
                selector = key;
                payload = argument;
            }
            else if (ReadClosedListPattern(pattern) is not Nil)
            {
                return null;
            }

            Expr.Call? effect = null;
            int count = sequence.Items.Count - 1;
            string? bound = null;
            if (payload is not null && sequence.Items is [.., Expr.Match
                {
                    Pattern: Erlang.Pattern.Variable saved, Value: var value
                }, Expr.Call apply, Expr.Tuple] && result is Expr.Variable stored)
            {
                if (stored.Name != saved.Name || IsWildcard(saved) || !MatchesVariables(apply.Arguments, saved, payload)
                    || !TryResolveOrdinaryCallTarget(apply, out _))
                {
                    return null;
                }

                effect = apply;
                bound = saved.Name;
                result = value;
                count -= 2;
            }

            if (ReadFoldTuple(result) is not { } tuple || count < (effect is null ? 1 : 2))
            {
                return null;
            }

            var calls = new List<Expr.Call>();
            var sources = new Dictionary<string, (int Tag, int Index)>();
            if (payload is not null)
            {
                sources.Add(payload.Name, (YRegisterTag, count - 1));
            }

            for (int index = 0; index < count; index++)
            {
                if (sequence.Items[index] is not Expr.Match
                    {
                        Pattern: Erlang.Pattern.Variable name, Value: Expr.Call { Arguments: [] } produce
                    }
                    || IsWildcard(name) || !TryResolveOrdinaryCallTarget(produce, out _)
                    || !sources.TryAdd(name.Name, index + 1 == count ? (XRegisterTag, 0) : (YRegisterTag, count - 2 - index)))
                {
                    return null;
                }

                calls.Add(produce);
            }

            if (bound is not null && sources.ContainsKey(bound)
                || tuple.Items.Any(item => !TryFoldSourceConstant(item, out _)
                    && (item is not Expr.Variable variable || !sources.ContainsKey(variable.Name))))
            {
                return null;
            }

            return new(
                selector,
                calls,
                tuple,
                tag.Value,
                sources,
                effect,
                count - (payload is null ? 1 : 0)
            );
        }

        private bool TryEmitSelectedConstructors(FunctionDefinition function, int failure)
        {
            if (function.Clauses.Count < 3 || ReadSelectedConstructor(function.Clauses[^1]) is not { Selector: null } empty)
            {
                return false;
            }

            var branches = new Dictionary<Atom, SelectedConstructor>();
            foreach (var row in function.Clauses.SkipLast(1))
            {
                if (ReadSelectedConstructor(row) is not { Selector: { } tag } constructor || !branches.TryAdd(tag, constructor))
                {
                    return false;
                }
            }

            var ordered = branches.OrderByDescending(item => item.Key, MapKeyOrder)
                .Select(item => (item.Key, item.Value, Entry: Label())).ToArray();
            int nil = Label();
            EmitProjectionTest(IsTuple, 0, nil);
            owner.Op(TestArity, LabelTag, failure);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.EmitTuplePart(0, 0, 1);
            EmitProjectionTest(IsNil, 1, failure);
            owner.EmitTuplePart(0, 1, 1);
            EmitTupleArityGuard(1, 2, failure);
            owner.EmitTuplePart(1, 0, 2);
            owner.EmitTuplePart(1, 1, 1);
            EmitLiteralBranches(2, failure, ordered.Select(item => ((Term)item.Key, item.Entry)).ToArray());
            foreach (var (_, plan, entry) in ordered)
            {
                Mark(entry);
                EmitConstructor(plan);
            }

            Mark(nil);
            EmitProjectionTest(IsNil, 0, failure);
            EmitConstructor(empty);

            return true;

            void EmitConstructor(SelectedConstructor plan)
            {
                EmitFrameAllocation(plan.Selector is null ? 0 : 2, plan.Slots);
                EmitFrameInitialization(0, plan.Calls.Count - 1);
                if (plan.Selector is not null)
                {
                    SaveOutgoingX(1, plan.Slots - 1);
                }

                var at = location;
                for (int index = 0; index < plan.Calls.Count; index++)
                {
                    at = EmitBranchCall(plan.Calls[index], at);
                    if (index + 1 < plan.Calls.Count)
                    {
                        SaveOutgoingX(0, plan.Calls.Count - 2 - index);
                    }
                }

                int slots = plan.Slots;
                EmitOwnedRecordHeap(plan.Product.Items.Count + (plan.Effect is null ? 4 : 1), 1);
                if (plan.Effect is { } effect)
                {
                    EmitPreparedProduct(
                        plan.Product,
                        plan.Sources,
                        YRegisterTag,
                        slots - 2
                    );
                    ReloadOutgoingY(slots - 1, 1);
                    owner.MoveRegister(
                        YRegisterTag,
                        slots - 2,
                        YRegisterTag,
                        slots - 1
                    );
                    EmitRangeTrim(slots - 1, 1);
                    ReloadOutgoingY(0, 0);
                    EmitBranchCall(effect, at);
                    EmitOwnedRecordHeap(3, 0);
                    slots = 1;
                }
                else
                {
                    EmitPreparedProduct(
                        plan.Product,
                        plan.Sources,
                        XRegisterTag,
                        0
                    );
                }

                owner.EmitTupleHeader(XRegisterTag, 2, 0);
                owner.LiteralOperand(plan.Tag);
                owner.Operand(plan.Effect is null ? XRegisterTag : YRegisterTag, 0);
                owner.EmitFrameReturn(slots);
            }
        }
    }
}
