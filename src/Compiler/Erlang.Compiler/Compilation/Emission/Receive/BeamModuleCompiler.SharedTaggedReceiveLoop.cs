using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    // A compact entry can take a different emission path from its
    // recursive callee. Require actual writable initializers as well as
    // the source-level ownership proof before serializing private_append.
    private readonly HashSet<(string Name, int Arity)> requiredReceiveSeeds = [];
    private readonly HashSet<(string Name, int Arity)> emittedReceiveSeeds = [];

    private sealed partial class GeneralEmitter
    {
        private sealed record ReceiveSeed(
            TerminalConstructionPlan Arguments,
            Expr.Call Create,
            Expr.Call Effect,
            Expr.Call Start
        );

        private sealed record ReceiveFold(
            Atom ContinueTag,
            Atom StopTag,
            Term Special,
            Expr.Call Repeat,
            Expr.Bits Append,
            TerminalConstructionPlan Exact,
            TerminalConstructionPlan Default
        );

        internal bool TryEmitBinaryReceiveFold(FunctionDefinition function)
        {
            if (!owner.SsaTypeInferenceEnabled || owner.ModuleOptimizationDisabled || recursiveClosure is not null
                || function.IsInlineFailure || owner.IsDeclaredNative((function.Name, function.Arity)))
            {
                return false;
            }

            var seed = ReadReceiveSeed(function);
            var worker = function;
            if (seed is not null && !localFunctions.TryGetValue((seed.Start.Function, 2), out worker))
            {
                return false;
            }

            if (ReadReceiveFold(worker) is not { } loop || !entries.TryGetValue((worker.Name, 2), out int entry)
                || owner.IsDeclaredNative((worker.Name, 2)) || worker.IsInlineFailure)
            {
                return false;
            }

            // beam_ssa_destructive_update requires exclusive ownership on
            // every incoming edge. The recursive edge consumes the old
            // buffer exactly once and no other clause recurs.
            var sources = new List<(string Name, int Arity)>();
            bool tupleKey = true;
            if (!HasOnlyLocalCalls(
                worker,
                2,
                (caller, call) =>
            {
                if (ReferenceEquals(call, loop.Repeat))
                {
                    return true;
                }

                if (ReadReceiveSeed(caller) is not { } source || !ReferenceEquals(source.Start, call))
                {
                    return false;
                }

                sources.Add((caller.Name, caller.Arity));
                tupleKey &= owner.OnLoadFunction is null && HasTupleResult([source.Create], null);

                return true;
            }
            ) || sources.Count == 0)
            {
                return false;
            }

            if (seed is not null)
            {
                EmitFrameAllocation(seed.Arguments.Live, 1, seed.Arguments.HeapWords);
                EmitFrameInitialization(0, 1);
                EmitTerminalConstructions(seed.Arguments, heapReserved: true);
                var previous = EmitBranchCall(seed.Create, location);
                SaveOutgoingX(0, 0);
                EmitBranchCall(seed.Effect, previous);
                EmitWritableSeed(0);
                owner.emittedReceiveSeeds.Add((function.Name, function.Arity));
                EmitTailLocal(owner.LocalCallTarget(worker.Name, 2, entry), 2, 1);
            }
            else
            {
                owner.requiredReceiveSeeds.UnionWith(sources);
                EmitReceiveFold(loop, entry, tupleKey);
            }

            return true;
        }

        private ReceiveSeed? ReadReceiveSeed(FunctionDefinition function)
        {
            if (function.IsInlineFailure || owner.IsDeclaredNative((function.Name, function.Arity))
                || function.Clauses is not [
                {
                    Guard: null,
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match { Pattern: Pattern.Variable options, Value: var value } setup,
                            Expr.Match { Pattern: Pattern.Variable key, Value: Expr.Call create },
                            Expr.Call { Arguments: [Expr.Variable operand] } effect,
                            Expr.Call
                        {
                            Module: null, DynamicRemote: false, Arguments: [
                                Expr.Variable argument, Expr.Bits { Segments.Count: 0 }]
                        } start]
                    } body
                } clause]
                || !HasUnconditionalParameters(clause) || !AttributeLiteral.TryNormalizeConstant(value, out _)
                || !DistinctBindings(options, key) || operand.Name != key.Name || argument.Name != key.Name
                || !TryResolveOrdinaryCallTarget(create, out var target)
                    && !(create.Function == AutoImportNames.OpenPort && owner.ResolvesErlangBif(create))
                || !TryResolveOrdinaryCallTarget(effect, out var action)
                    && !IsDirectStateBif(effect, AutoImportNames.Unlink, key.Name))
            {
                return null;
            }

            string[] parameters = clause.Patterns.Cast<Pattern.Variable>().Select(p => p.Name).ToArray();
            if (parameters.Contains(key.Name) || parameters.Contains(options.Name))
            {
                return null;
            }

            // Group the simultaneous call operands for the existing heap
            // scheduler. The final tuple describes the argument vector and
            // is never materialized at run time.
            var operands = body with { Items = [setup, new Expr.Tuple(create.Arguments)] };
            if (LowerTerminalCaseArm(
                null,
                operands,
                parameters,
                pureConstructionOnly: true
            ) is not
            { Calls.Length: 0, Constructions: [_, .., { Cons: false } vector] } plan
                || vector.Result != plan.Result.Value)
            {
                return null;
            }

            var homes = Enumerable.Range(0, parameters.Length).ToDictionary(i => i, i => ((int)XRegisterTag, i));
            if (PlanTerminalConstructions(
                plan.Constructions[..^1],
                vector.Inputs,
                homes,
                preferArguments: true
            ) is not { } schedule)
            {
                return null;
            }

            // Fall back if any operand still needs a parallel move.
            for (int i = 0; i < vector.Inputs.Length; i++)
            {
                if (vector.Inputs[i].Value is not int id
                    || !schedule.Schedule.Any(pair => pair.Operation.Result == id && pair.Register == i))
                {
                    return null;
                }
            }

            return new(
                schedule,
                create with { Module = owner.ResolvesErlangBif(create) ? ErlangModuleNames.Module : target },
                effect with { Module = owner.ResolvesErlangBif(effect) ? ErlangModuleNames.Module : action },
                start
            );
        }

        private ReceiveFold? ReadReceiveFold(FunctionDefinition worker)
        {
            if (worker.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.Variable key, Pattern.Variable accumulator],
                    Body: Expr.Receive { Timeout: null, After: null, Clauses: [var step, var exact, var fallback] }
                }]
                || !DistinctBindings(key, accumulator)
                || !ReadRow(
                    step,
                    key.Name,
                    out var more,
                    out var item
                ) || item is not Pattern.Variable chunk
                || !ReadRow(
                    exact,
                    key.Name,
                    out var stop,
                    out var special
                ) || special is not Pattern.Literal literal
                || !ReadRow(
                    fallback,
                    key.Name,
                    out var retry,
                    out var last
                ) || last is not Pattern.Variable code
                || !retry.Equals(stop) || more.Equals(stop)
                || !DistinctBindings(key, accumulator, chunk) || !DistinctBindings(key, accumulator, code)
                || step.Body is not Expr.Call
                {
                    Module: null, DynamicRemote: false, Arguments: [
                        Expr.Variable same, Expr.Bits { Segments: [var prefix, var suffix] } bits]
                } repeat
                || repeat.Function != worker.Name || same.Name != key.Name
                || !IsFoldSource(prefix, accumulator.Name) || !IsFoldSource(suffix, chunk.Name)
                || ReadResult(exact.Body, VariableScopeNames.Wildcard, accumulator.Name) is not { } first
                || ReadResult(fallback.Body, code.Name, accumulator.Name) is not { } other)
            {
                return null;
            }

            return new(
                more,
                stop,
                literal.Value,
                repeat,
                bits,
                first,
                other
            );

            static bool ReadRow(
                Clause row,
                string keyName,
                out Atom tag,
                out Erlang.Pattern field
            )
            {
                if (row is
                    {
                        Guard: null, Patterns: [Pattern.Tuple
                        {
                            Items: [
                    Pattern.Variable input, Pattern.Tuple { Items: [Pattern.Literal { Value: Atom atom }, var payload] }]
                        }]
                    }
                    && input.Name == keyName)
                {
                    tag = atom;
                    field = payload;

                    return true;
                }

                tag = null!;
                field = null!;

                return false;
            }

            TerminalConstructionPlan? ReadResult(Expr result, string payload, string state)
            {
                if (LowerTerminalCaseArm(
                    null,
                    result,
                    [payload, state],
                    pureConstructionOnly: true
                )
                    is not { Calls.Length: 0, Constructions: [.., var final] } arm || final.Result != arm.Result.Value)
                {
                    return null;
                }

                var homes = new Dictionary<int, (int Tag, int Register)> { [0] = (XRegisterTag, 0), [1] = (YRegisterTag, 0) };

                return PlanTerminalConstructions(arm.Constructions, [arm.Result], homes)
                    is { Schedule: [.., { Register: 0 }] } scheduled ? scheduled : null;
            }
        }

        private void EmitReceiveFold(ReceiveFold loop, int entry, bool tupleKey)
        {
            const int frame = 2;
            int scan = Label();
            int first = Label();
            int alternative = Label();
            int last = Label();
            int retry = Label();
            int wait = Label();
            bool appendFirst = TermOrder.Compare(loop.ContinueTag, loop.StopTag, exact: true) > 0;
            EmitBranchFrame(frame, 0);
            Mark(scan);
            owner.Op(LoopReceive, LabelTag, wait);
            owner.Operand(XRegisterTag, 0);
            ReadPair(1);
            ReadPair(2);
            EmitLiteralBranches(
                2,
                retry,
                (loop.ContinueTag, appendFirst ? first : last),
                (loop.StopTag, appendFirst ? alternative : first)
            );

            Mark(first);
            if (appendFirst)
            {
                Append();
                Mark(alternative);
                Finish(last);
            }
            else
            {
                Finish(alternative);
                Mark(last);
                Append();
            }

            Mark(retry);
            owner.Op(LoopReceiveEnd, LabelTag, scan);
            Mark(wait);
            owner.Op(Wait, LabelTag, scan);

            void ReadPair(int head)
            {
                owner.Op(IsTuple, LabelTag, retry);
                owner.Operand(XRegisterTag, 0);
                owner.Op(TestArity, LabelTag, retry);
                owner.Operand(XRegisterTag, 0);
                owner.Operand(BeamWire.UnsignedTag, 2);
                owner.EmitTuplePart(0, 0, head);
                owner.EmitTuplePart(0, 1, 0);
            }

            void MatchKey()
            {
                owner.Op(ExactEqualTest, LabelTag, retry);
                owner.Operand(XRegisterTag, 1);
                if (tupleKey)
                {
                    owner.EmitTypedRegister(1, TupleTypeBits, registerTag: YRegisterTag);
                }
                else
                {
                    owner.Operand(YRegisterTag, 1);
                }
            }

            void Finish(int otherwise)
            {
                owner.Op(ExactEqualTest, LabelTag, otherwise);
                owner.Operand(XRegisterTag, 0);
                owner.LiteralOperand(loop.Special);
                Complete(loop.Exact);
                Mark(otherwise);
                Complete(loop.Default);
            }

            void Complete(TerminalConstructionPlan result)
            {
                MatchKey();
                EmitOwnedRecordHeap(result.HeapWords, result.Live);
                owner.instructions.WriteByte(RemoveMessage);
                EmitTerminalConstructions(result, heapReserved: true);
                owner.EmitFrameReturn(frame);
            }

            void Append()
            {
                MatchKey();
                owner.instructions.WriteByte(RemoveMessage);
                var at = location;
                owner.EmitArithmeticLine(loop.Append.SourceLine, ref at);
                owner.BeginBinaryConstruction(
                    0,
                    1,
                    BitSyntaxDefaults.BinaryUnit,
                    1,
                    2
                );
                EmitFoldSegment(
                    BinaryPrivateAppendSegment,
                    1,
                    YRegisterTag,
                    0,
                    true
                );
                EmitFoldSegment(
                    BitSegmentTypes.Binary,
                    2,
                    XRegisterTag,
                    0,
                    false
                );
                ReloadOutgoingY(1, 0);
                EmitTailLocal(entry, 2, frame);
            }
        }

        private bool TryEmitSharedTaggedReceiveLoop(FunctionDefinition function)
        {
            if (owner.ModuleOptimizationDisabled || !owner.SsaTypeInferenceEnabled || function.Arity != 2
                || !entries.TryGetValue((function.Name, 2), out int entry)
                || function.Clauses is not
                [
                    {
                        Guard: null, Patterns: [Pattern.Variable key, Pattern.Variable state],
                        Body: Expr.Receive
                        {
                            Timeout: null, After: null, Clauses:
                            [
                            {
                                Guard: null, Patterns: [AliasPattern alias], Body: Expr.Sequence
                                {
                                    Items: [Expr.Call effect, Expr.Call repeat]
                                }
                            },
                            {
                                Guard: null, Patterns: [Pattern.Tuple terminal], Body: Expr.Sequence
                                {
                                    Items: [Expr.Call finish, Expr.Call exit]
                                }
                            }
                            ]
                        }
                    }
                ]
                || !TryReadPatternAlias(alias, out var message, out var shape)
                || !DistinctBindings(key, state, message)
                || shape is not Pattern.Tuple
                {
                    Items: [Pattern.Literal { Value: Atom continuingTag }, _, ..]
                } continuing
                || terminal.Items is not [Pattern.Literal { Value: Atom terminalTag }, Pattern.Variable bound, ..]
                || continuingTag.Equals(terminalTag) || continuing.Items.Count != terminal.Items.Count
                || bound.Name != key.Name
                || !FreshFields(continuing.Items.Skip(1), message.Name)
                || !FreshFields(terminal.Items.Skip(2), message.Name)
                || repeat is not { Module: null, DynamicRemote: false, Arguments: [Expr.Variable nextKey, Expr.Variable nextState] }
                || repeat.Function != function.Name || nextKey.Name != key.Name || nextState.Name != state.Name
                || effect.Arguments is not [Expr.Variable receiver, var format, Expr.List { Items: [Expr.Variable argument], Tail: null }]
                || receiver.Name != state.Name || argument.Name != message.Name
                || !AttributeLiteral.TryNormalizeConstant(format, out Term marker)
                || !TryResolveOrdinaryCallTarget(effect, out string? effectModule)
                || finish.Arguments is not [Expr.Variable retained] || retained.Name != state.Name
                || !TryResolveOrdinaryCallTarget(finish, out string? finishModule)
                || exit is not
                {
                    DynamicRemote: false, Function: AutoImportNames.Error or AutoImportNames.Exit or AutoImportNames.Throw,
                    Arguments: [var reason]
                }
                || !owner.ResolvesErlangBif(exit)
                || !AttributeLiteral.TryNormalizeConstant(reason, out Term result))
            {
                return false;
            }

            const int stateSlot = 0;
            const int keySlot = 1;
            const int frame = 2;
            int scan = Label();
            int stop = Label();
            int keep = Label();
            int retry = Label();
            int wait = Label();

            EmitFrameAllocation(2, frame);
            owner.MoveRegister(
                XRegisterTag,
                1,
                YRegisterTag,
                stateSlot
            );
            owner.MoveRegister(
                XRegisterTag,
                0,
                YRegisterTag,
                keySlot
            );
            Mark(scan);
            owner.Op(LoopReceive, LabelTag, wait);
            owner.Operand(XRegisterTag, 0);
            owner.Op(IsTuple, LabelTag, retry);
            owner.Operand(XRegisterTag, 0);
            owner.Op(TestArity, LabelTag, retry);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(BeamWire.UnsignedTag, continuing.Items.Count);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitTuplePart(0, 1, 2);
            EmitAritySelect(1, 2, retry);
            var targets = new[] { (Tag: continuingTag, Label: keep), (Tag: terminalTag, Label: stop) };
            foreach (var target in targets.OrderBy(pair => pair.Tag, Comparer<Atom>.Create((left, right) =>
                TermOrder.Compare(left, right, exact: true))))
            {
                owner.LiteralOperand(target.Tag);
                owner.Operand(LabelTag, target.Label);
            }

            // Reverse postorder puts the later constructor arm first.
            Mark(stop);
            owner.Op(ExactEqualTest, LabelTag, retry);
            owner.Operand(XRegisterTag, 2);
            owner.Operand(YRegisterTag, keySlot);
            owner.instructions.WriteByte(RemoveMessage);
            owner.MoveToX0(YRegisterTag, stateSlot);
            owner.Op(TrimFrame, BeamWire.UnsignedTag, frame);
            owner.Operand(BeamWire.UnsignedTag, 0);
            owner.EmitCallLine(finish, location);
            Call(finishModule, finish.Function, 1);
            owner.EmitConstant(result, 0);
            owner.EmitCallLine(exit, CallLocation(finish, location));
            owner.Op(TailExternalCallWithFrame, BeamWire.UnsignedTag, 1);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, exit.Function, 1));
            owner.Operand(BeamWire.UnsignedTag, 0);

            Mark(keep);
            owner.Op(TestHeap, BeamWire.UnsignedTag, 2);
            owner.Operand(BeamWire.UnsignedTag, 1);
            owner.instructions.WriteByte(RemoveMessage);
            owner.Op(PutList, XRegisterTag, 0);
            owner.LiteralOperand(Nil.Value);
            owner.Operand(XRegisterTag, 2);
            owner.EmitConstant(marker, 1);
            owner.MoveToX0(YRegisterTag, stateSlot);
            owner.EmitCallLine(effect, location);
            Call(effectModule, effect.Function, 3);
            owner.MoveRegister(
                YRegisterTag,
                stateSlot,
                XRegisterTag,
                1
            );
            owner.MoveToX0(YRegisterTag, keySlot);
            owner.Op(TailLocalCallWithFrame, BeamWire.UnsignedTag, 2);
            owner.Operand(LabelTag, entry);
            owner.Operand(BeamWire.UnsignedTag, frame);

            Mark(retry);
            owner.Op(LoopReceiveEnd, LabelTag, scan);
            Mark(wait);
            owner.Op(Wait, LabelTag, scan);

            return true;

            bool FreshFields(IEnumerable<Pattern> fields, string aliasName)
            {
                var names = new HashSet<string>(StringComparer.Ordinal) { key.Name, state.Name, aliasName };

                return fields.All(field => field is Erlang.Pattern.Any or Pattern.Variable { Name: VariableScopeNames.Wildcard }
                    || field is Pattern.Variable variable && names.Add(variable.Name));
            }
        }
    }
}
