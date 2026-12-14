using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record SeedOperation(
            Erlang.Pattern.Variable Capture,
            Expr.Call Acquire,
            Expr.Call? Configure,
            Atom Test,
            Term Argument,
            Term? Fallback,
            Expr Map,
            Expr Return
        );

        private SeedOperation? ReadSeedOperation(Expr.Sequence body, Erlang.Pattern.Variable parameter)
        {
            if (body.Items is [
                _, Expr.Match { Pattern: Erlang.Pattern.Variable capture, Value: Expr.Call { Arguments.Count: 0 } acquire },
                Expr.Match
                {
                    Pattern: Erlang.Pattern.Literal { Value: Atom expected },
                    Value: Expr.Call { Arguments: [Expr.Variable first, var setting, Expr.Variable third] } configure
                }, var map, var exit
            ]
                && first.Name == capture.Name && third.Name == parameter.Name
                && AttributeLiteral.TryNormalizeConstant(setting, out var argument)
                && TryResolveOrdinaryCallTarget(acquire, out var source) && TryResolveOrdinaryCallTarget(configure, out var target))
            {
                return new(
                    capture,
                    acquire with { Module = source },
                    configure with { Module = target },
                    expected,
                    argument,
                    null,
                    map,
                    exit
                );
            }

            if (body.Items is [
                _, Expr.Try
                {
                    After: null, Body: Expr.Call { Arguments: [var prefix, Expr.Variable option] } create,
                    Clauses: [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable field] }],
                        Body: Expr.Sequence { Items: [var build, var finish] }
                    }
                    ],
                    Catches: [{ Guard: null, Patterns: [Erlang.Pattern.Tuple { Items.Count: 3 } catchAll], Body: var reject }]
                }
            ]
                && option.Name == parameter.Name && catchAll.Items.All(IsEffectWildcard)
                && AttributeLiteral.TryNormalizeConstant(prefix, out var before) && AttributeLiteral.TryNormalizeConstant(reject, out var failure)
                && TryResolveOrdinaryCallTarget(create, out var module))
            {
                return new(
                    field,
                    create with { Module = module },
                    null,
                    tag,
                    before,
                    failure,
                    build,
                    finish
                );
            }

            return null;
        }

        private bool TryEmitClosureMapSeed(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable first, Erlang.Pattern.Variable second, Erlang.Pattern.Variable third],
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match { Pattern: Erlang.Pattern.Variable handle, Value: Expr.Call { Arguments: [var prefix, Expr.Variable input] } prepare }, ..
                        ]
                    } sequence
                }
            ]
                || input.Name != first.Name || !TryResolveOrdinaryCallTarget(prepare, out var setup)
                || !AttributeLiteral.TryNormalizeConstant(prefix, out var before)
                || ReadSeedOperation(sequence, third) is not { } operation
                || operation.Map is not Expr.Match { Pattern: Erlang.Pattern.Variable output, Value: Expr.Map { Base: null } map }
                || operation.Return is not Expr.Tuple { Items: [Expr.Literal a, Expr.Literal b, Expr.Variable result] }
                || result.Name != output.Name || !DistinctBindings(
                    first,
                    second,
                    third,
                    handle,
                    operation.Capture,
                    output
                ))
            {
                return false;
            }

            // In a protected acquire only the success payload is captured. Keep the pair
            // until the callback group needs its projection. The handler is then dead.
            bool guarded = operation.Fallback is not null;
            int sourceSlot = guarded ? 1 : 2;
            int closureSlot = guarded ? 4 : 0;
            var saved = new Dictionary<string, int>(StringComparer.Ordinal)
            {
                [first.Name] = sourceSlot + 2,
                [second.Name] = sourceSlot + 1,
                [handle.Name] = sourceSlot - 1
            };
            var scope = new[] { first, second, third, handle, operation.Capture }
                .ToDictionary(p => p.Name, _ => (Term)Nil.Value, StringComparer.Ordinal);
            var values = new Dictionary<Atom, (int Tag, int Register, Term? Literal)>();
            var callbacks = new List<(Atom Key, Expr.Fun Closure)>();
            Expr.Fun? early = null;
            Expr.Call? producer = null;
            foreach (var field in map.Fields)
            {
                if (field.Exact || field.Key is not Expr.Literal { Value: Atom key } || values.ContainsKey(key))
                {
                    return false;
                }

                switch (field.Value)
                {
                    case Expr.Variable arg when saved.TryGetValue(arg.Name, out int slot):
                        values.Add(key, (YRegisterTag, slot, null));
                        break;
                    case Expr.Fun { SelfName: null, Clauses.Count: > 0 } fun:
                        var captured = ClosureCaptures.Capture(fun, scope);
                        if (producer is null && early is null && captured.Count == 0)
                        {
                            early = fun;
                            values.Add(key, (YRegisterTag, closureSlot, null));
                        }
                        else if (producer is not null && captured.Count == 1 && captured.ContainsKey(operation.Capture.Name)
                            && fun.Clauses[0].Patterns.Count < BeamWire.MaximumArity)
                        {
                            callbacks.Add((key, fun));
                            values.Add(key, (XRegisterTag, callbacks.Count, null));
                        }
                        else
                        {
                            return false;
                        }
                        break;
                    case Expr.Call { Arguments.Count: 0 } call when early is not null && producer is null
                        && TryResolveOrdinaryCallTarget(call, out var module):
                        producer = call with { Module = module };
                        values.Add(key, (XRegisterTag, 0, null));
                        break;
                    default:
                        if (!AttributeLiteral.TryNormalizeConstant(field.Value, out var constant))
                        {
                            return false;
                        }
                        values.Add(key, (0, 0, constant));
                        break;
                }
            }

            if (producer is null || early is null || callbacks.Count == 0 || callbacks.Count >= FirstReservedXRegister)
            {
                return false;
            }

            int failed = Label();
            int caught = guarded ? Label() : 0;
            EmitFrameAllocation(3, 5);
            if (guarded)
            {
                owner.EmitSlotKills([0, 4]);
            }
            else
            {
                EmitFrameInitialization(0, 2);
            }

            for (int i = 0; i < 3; i++)
            {
                SaveOutgoingX(2 - i, sourceSlot + i);
            }
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            owner.EmitConstant(before, 0);
            var at = EmitBranchCall(prepare with { Module = setup }, location);
            SaveOutgoingX(0, sourceSlot - 1);
            if (guarded)
            {
                owner.Op(TryEnter, YRegisterTag, closureSlot);
                owner.Operand(LabelTag, caught);
                ReloadOutgoingY(sourceSlot, 1);
                EmitFrameInitialization(sourceSlot, sourceSlot + 1);
                owner.EmitConstant(operation.Argument, 0);
                at = EmitBranchCall(operation.Acquire, at);
                SaveOutgoingX(0, sourceSlot);
                owner.Op(TryEnd, YRegisterTag, closureSlot);
                owner.EmitRecordTest(
                    failed,
                    XRegisterTag,
                    0,
                    operation.Test,
                    2
                );
            }
            else
            {
                at = EmitBranchCall(operation.Acquire, at);
                ReloadOutgoingY(sourceSlot, 2);
                SaveOutgoingX(0, sourceSlot);
                owner.EmitConstant(operation.Argument, 1);
                at = EmitBranchCall(operation.Configure!, at);
                owner.EmitAtomTest(0, operation.Test.Name, failed);
            }

            var afterAcquire = at;
            var previous = variables;
            var previousOrder = entryCaptureOrder;
            try
            {
                variables = new(StringComparer.Ordinal);
                entryCaptureOrder = new Dictionary<string, int>(StringComparer.Ordinal) { [operation.Capture.Name] = 0 };
                owner.EmitClosureAllocation(0, 0, 1);
                EmitGeneralClosure(
                    early,
                    heapChecked: true,
                    destination: closureSlot,
                    destinationTag: YRegisterTag
                );
                EmitBranchCall(producer, at);
                owner.EmitClosureAllocation(callbacks.Count, 1, callbacks.Count);
                Dictionary<string, int>? registers = null;
                if (guarded)
                {
                    EmitSavedRecordField(sourceSlot, 1, 1);
                    registers = new(StringComparer.Ordinal) { [operation.Capture.Name] = 1 };
                }
                else
                {
                    variables.Add(operation.Capture.Name, sourceSlot);
                }

                for (int i = 0; i < callbacks.Count; i++)
                {
                    var (key, closure) = callbacks[i];
                    int destination = guarded ? (i + 1) % callbacks.Count + 1 : i + 1;
                    EmitGeneralClosure(
                        closure,
                        heapChecked: true,
                        destination: destination,
                        captureRegisters: registers
                    );
                    values[key] = (XRegisterTag, destination, null);
                }
            }
            finally
            {
                variables = previous;
                entryCaptureOrder = previousOrder;
            }

            EmitMapInstruction(
                false,
                0,
                null,
                callbacks.Count + 1,
                values.Count
            );
            foreach (var (key, field) in values.OrderBy(p => p.Key, MapKeyOrder))
            {
                owner.LiteralOperand(key);
                if (field.Literal is { } constant)
                {
                    owner.LiteralOperand(constant);
                }
                else
                {
                    owner.Operand(field.Tag, field.Register);
                }
            }

            EmitOwnedRecordHeap(4, 1);
            owner.EmitTupleHeader(XRegisterTag, 3);
            owner.LiteralOperand(a.Value);
            owner.LiteralOperand(b.Value);
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(5);
            if (guarded)
            {
                Mark(caught);
                owner.Op(TryCase, YRegisterTag, closureSlot);
                owner.EmitConstant(operation.Fallback!, 0);
                owner.EmitFrameReturn(5);
            }

            Mark(failed);
            owner.EmitLine(afterAcquire);
            owner.Op(guarded ? TryCaseEnd : BadMatch, XRegisterTag, 0);

            return true;
        }
    }
}
