using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record FactoryMap(
            Expr.Fun[] Callbacks,
            SortedDictionary<Atom, Expr> Fields,
            Term[] Prefix,
            string Captured,
            Dictionary<string, int> Slots
        );

        private static FactoryMap? ReadFactoryMap(
            Expr.Map dictionary,
            Erlang.Pattern.Variable map,
            Expr.Tuple output,
            Erlang.Pattern.Variable captured,
            Erlang.Pattern.Variable[] saved,
            int firstSlot
        )
        {
            if (dictionary.Base is not null || !DistinctBindings([captured, map, .. saved])
                || output.Items is not [.., Expr.Variable result] || result.Name != map.Name)
            {
                return null;
            }

            var prefix = new List<Term>();
            foreach (var item in output.Items.SkipLast(1))
            {
                if (!AttributeLiteral.TryNormalizeConstant(item, out var constant))
                {
                    return null;
                }

                prefix.Add(constant);
            }

            var scope = saved.Append(captured).ToDictionary(p => p.Name, _ => (Term)Nil.Value);
            var slots = saved.Select((item, offset) => (item.Name, Slot: offset + firstSlot))
                .ToDictionary(pair => pair.Name, pair => pair.Slot);
            var callbacks = new List<Expr.Fun>();
            var fields = new SortedDictionary<Atom, Expr>(MapKeyOrder);
            foreach (var field in dictionary.Fields)
            {
                if (field.Exact || field.Key is not Expr.Literal { Value: Atom key } || !fields.TryAdd(key, field.Value))
                {
                    return null;
                }

                if (field.Value is Expr.Fun { SelfName: null } callback)
                {
                    var captures = ClosureCaptures.Capture(callback, scope);
                    if (captures.Count != 1 || !captures.ContainsKey(captured.Name))
                    {
                        return null;
                    }
                    callbacks.Add(callback);
                }
                else if (!(field.Value is Expr.Variable value && slots.ContainsKey(value.Name))
                    && !AttributeLiteral.TryNormalizeConstant(field.Value, out _))
                {
                    return null;
                }
            }

            return callbacks.Count == 2
                ? new FactoryMap(
                    callbacks.ToArray(),
                    fields,
                    prefix.ToArray(),
                    captured.Name,
                    slots
                )
                : null;
        }

        private void EmitFactoryMap(
            FactoryMap plan,
            bool extract,
            int frame,
            int firstOrdinal
        )
        {
            int count = plan.Callbacks.Length;
            owner.EmitClosureAllocation(count, extract ? 1 : 0, count);
            var saved = variables;
            variables = new(StringComparer.Ordinal);
            Dictionary<string, int>? captures = null;
            if (extract)
            {
                owner.EmitTuplePart(0, 1, 0);
                captures = new(StringComparer.Ordinal) { [plan.Captured] = 0 };
            }
            else
            {
                variables.Add(plan.Captured, 0);
            }

            int Destination(int index) => extract ? count - 1 - index : index;

            for (int index = 0; index < count; index++)
            {
                var callback = plan.Callbacks[index];
                EmitGeneralClosure(
                    callback with { CoreOrdinal = callback.CoreOrdinal ?? firstOrdinal + index },
                    heapChecked: true,
                    destination: Destination(index),
                    captureRegisters: captures
                );
                // Tuple alternatives can be selected before earlier scalar
                // clauses. The lifted bodies still follow Core ordinals.
                owner.coreDefinitionOrdinals[owner.closures[^1].Name] = callback.CoreOrdinal ?? firstOrdinal + index;
            }

            variables = saved;
            EmitMapInstruction(
                false,
                0,
                null,
                count,
                plan.Fields.Count
            );
            foreach (var (key, value) in plan.Fields)
            {
                owner.LiteralOperand(key);
                if (value is Expr.Fun callback)
                {
                    int index = Array.FindIndex(plan.Callbacks, fun => ReferenceEquals(fun, callback));
                    owner.Operand(XRegisterTag, Destination(index));
                }
                else if (value is Expr.Variable variable)
                {
                    owner.Operand(YRegisterTag, plan.Slots[variable.Name]);
                }
                else
                {
                    AttributeLiteral.TryNormalizeConstant(value, out var constant);
                    owner.LiteralOperand(constant);
                }
            }
            EmitOwnedRecordHeap(plan.Prefix.Length + 2, 1);
            owner.EmitTupleHeader(XRegisterTag, plan.Prefix.Length + 1);
            foreach (var item in plan.Prefix)
            {
                owner.LiteralOperand(item);
            }
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(frame);
        }

        private bool TryEmitProtectedFactoryMap(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Tuple
                    {
                        Items: [
                        Erlang.Pattern.Variable a, Erlang.Pattern.Variable b, Erlang.Pattern.List
                        {
                            Items: [Erlang.Pattern.Literal { Value: Atom atom }], Tail: null
                        }
                    ]
                    }],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable first,
                            Value: Expr.Call { Arguments: [Expr.Literal, Expr.Variable src] } effect
                        },
                        Expr.Match { Pattern: Erlang.Pattern.Variable context, Value: Expr.Call { Arguments.Count: 0 } create },
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Literal { Value: Atom expected },
                            Value: Expr.Call { Arguments: [Expr.Variable variable, ..] } initialize
                        },
                        Expr.Match { Pattern: Erlang.Pattern.Variable direct, Value: Expr.Map dictionary },
                        Expr.Tuple tuple
                    ]
                    }
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Tuple
                    {
                        Items: [
                        Erlang.Pattern.Variable x, Erlang.Pattern.Variable y, Erlang.Pattern.List
                        {
                            Items: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable option] }],
                            Tail: null
                        }
                    ]
                    }],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable second,
                            Value: Expr.Call { Arguments: [Expr.Literal, Expr.Variable input] } setup
                        },
                        Expr.Try
                        {
                            After: null, Body: Expr.Call { Arguments: [Expr.Literal, Expr.Variable parameters] } acquire,
                            Clauses: [
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Tuple
                                {
                                    Items: [
                                        Erlang.Pattern.Literal { Value: Atom accepted }, Erlang.Pattern.Variable handle
                                    ]
                                }],
                                Body: Expr.Sequence
                                {
                                    Items: [
                                        Expr.Match { Pattern: Erlang.Pattern.Variable guarded, Value: Expr.Map protectedMap },
                                        Expr.Tuple wrapped
                                    ]
                                }
                            }
                            ],
                            Catches: [{ Guard: null, Patterns: [Erlang.Pattern.Tuple { Items.Count: 3 } caught], Body: var recovery }]
                        } attempt
                    ]
                    }
                }
            ] || !caught.Items.All(IsEffectWildcard) || !AttributeLiteral.TryNormalizeConstant(recovery, out var reason)
                || src.Name != a.Name || input.Name != x.Name || variable.Name != context.Name || parameters.Name != option.Name
                || !DistinctBindings(
                    x,
                    y,
                    option,
                    second,
                    handle,
                    guarded
                )
                || initialize.Arguments.Skip(1).Any(arg => !AttributeLiteral.TryNormalizeConstant(arg, out _))
                || !TryResolveOrdinaryCallTarget(effect, out var directModule) || !TryResolveOrdinaryCallTarget(setup, out var setupModule)
                || !TryResolveOrdinaryCallTarget(create, out var createModule)
                || !TryResolveOrdinaryCallTarget(acquire, out var acquireModule)
                || ReadEntryCall(initialize, [context.Name]) is not { } validate
                || ReadFactoryMap(
                    dictionary,
                    direct,
                    tuple,
                    context,
                    [first, a, b],
                    1
                ) is not { } ordinary
                || protectedMap.Fields.Any(field => field.Value is Expr.Fun callback
                    && ClosureCaptures.Capture(callback, new Dictionary<string, Term> { [option.Name] = Nil.Value }).Count != 0)
                || ReadFactoryMap(
                    protectedMap,
                    guarded,
                    wrapped,
                    handle,
                    [second, x, y],
                    0
                ) is not { } guardedPlan)
            {
                return false;
            }

            int info = owner.nextLabel - 2;
            int handler = Label();
            int scalar = Label();
            int badCase = Label();
            int badMatch = Label();
            EmitTupleArityGuard(0, 3, info);
            owner.EmitTuplePart(0, 2, 1);
            owner.EmitNonemptyList(1, info);
            owner.EmitTuplePart(0, 0, 2);
            owner.EmitTuplePart(0, 1, 3);
            owner.EmitListParts(
                1,
                XRegisterTag,
                4,
                XRegisterTag,
                1
            );
            owner.Op(IsTuple, LabelTag, scalar);
            owner.Operand(XRegisterTag, 4);
            owner.Op(IsTaggedTuple, LabelTag, info);
            owner.EmitTypedRegister(4, TupleTypeBits);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.LiteralOperand(tag);
            owner.EmitNilTest(XRegisterTag, 1, info);

            BeamSourceLocation Begin(Expr.Call call, string? module, int live)
            {
                EmitFrameAllocation(live, 4);
                int saved = live - 2;
                int firstSlot = 4 - saved;
                EmitFrameInitialization(0, firstSlot);
                for (int index = 0; index < saved; index++)
                {
                    owner.MoveRegister(
                        XRegisterTag,
                        2 + index,
                        YRegisterTag,
                        firstSlot + index
                    );
                }
                owner.MoveRegister(
                    XRegisterTag,
                    2,
                    XRegisterTag,
                    1
                );
                owner.EmitConstant(((Expr.Literal)call.Arguments[0]).Value, 0);
                EmitEntryCall(new EntryCall(
                    call,
                    module,
                    [],
                    []
                ), owner.lastEmittedLine);
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    YRegisterTag,
                    firstSlot - 1
                );

                return CallLocation(call, location);
            }

            var previous = Begin(setup, setupModule, 5);
            EmitSavedRecordField(3, 1, 1);
            owner.Op(TryEnter, YRegisterTag, 3);
            owner.Operand(LabelTag, handler);
            owner.EmitConstant(((Expr.Literal)acquire.Arguments[0]).Value, 0);
            EmitEntryCall(new EntryCall(
                acquire,
                acquireModule,
                [],
                []
            ), previous);
            owner.Op(TryEnd, YRegisterTag, 3);
            owner.EmitRecordTest(
                badCase,
                XRegisterTag,
                0,
                accepted,
                2
            );
            EmitFactoryMap(
                guardedPlan,
                true,
                4,
                ordinary.Callbacks.Length
            );
            Mark(handler);
            owner.Op(TryCase, YRegisterTag, 3);
            owner.EmitConstant(reason, 0);
            owner.EmitFrameReturn(4);

            Mark(scalar);
            owner.EmitAtomTest(4, atom.Name, info);
            owner.EmitNilTest(XRegisterTag, 1, info);
            previous = Begin(effect, directModule, 4);
            EmitEntryCall(new EntryCall(
                create,
                createModule,
                [],
                []
            ), previous);
            owner.MoveRegister(
                XRegisterTag,
                0,
                YRegisterTag,
                0
            );
            EmitEntryCall(validate, CallLocation(create, previous));
            owner.EmitAtomTest(0, expected.Name, badMatch);
            EmitFactoryMap(
                ordinary,
                false,
                4,
                0
            );
            Mark(badCase);
            owner.EmitLine(new BeamSourceLocation(attempt.PreprocessorFile, attempt.SourceLine));
            owner.Op(TryCaseEnd, XRegisterTag, 0);
            Mark(badMatch);
            owner.EmitLine(CallLocation(initialize, location));
            owner.Op(BadMatch, XRegisterTag, 0);

            return true;
        }
    }
}
