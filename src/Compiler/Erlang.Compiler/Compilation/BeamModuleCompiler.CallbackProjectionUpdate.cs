using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private readonly HashSet<(string Name, int Arity)> freshRecordConsumers = [];
    private readonly HashSet<(string Name, int Arity)> recordRelays = [];
    private readonly HashSet<(string Name, int Arity)> transferredRecordFolds = [];
    private readonly HashSet<(string Name, int Arity)> transferredRecordTails = [];

    // beam_ssa_destructive_update requires a unique, dying source. Even
    // when all source calls supply an update, lowering can eliminate one
    // or retain its input. Verify every emitted edge before changing hints.
    private byte[]? TransferUpdatedRecords(ReadOnlyMemory<byte> code, int labelCount, bool freshOnly = false)
    {
        if ((freshOnly ? freshRecordConsumers.Count == 0 : transferredRecordFolds.Count == 0 && transferredRecordTails.Count == 0)
            || !atoms.TryGetValue(ReuseRecordUpdateHint, out int reuse)
            || DecodeLateAtomicProjectionSlots(code, labelCount) is not { Body: var body })
        {
            return null;
        }

        var patches = new SortedDictionary<int, string>();
        var candidates = freshOnly ? freshRecordConsumers : transferredRecordFolds.Concat(transferredRecordTails);
        foreach (var (name, arity) in candidates)
        {
            if (!atoms.TryGetValue(name, out int atom))
            {
                continue;
            }

            for (int info = 0; info + 2 < body.Count; info++)
            {
                if (body[info] is not { Definition.Opcode: FunctionInfo, Operands: [_, var function, var count] }
                    || function.Value != atom || count.Value != arity
                    || body[info + 1] is not { Definition.Opcode: Label, Operands: [var entry] })
                {
                    continue;
                }

                int update = info + 2;
                while (update < body.Count && body[update].Definition.Opcode is not (UpdateRecord or FunctionInfo))
                {
                    update++;
                }

                if (update + 2 >= body.Count || body[update] is not
                    {
                        Definition.Opcode: UpdateRecord,
                        Operands: [var hint, var width, { Kind: BeamOperandParameters.Y, Value.IsZero: true }, _, ..]
                    } || hint.Value != reuse)
                {
                    continue;
                }

                bool tail = transferredRecordTails.Contains((name, arity));
                int exit = update + 1;
                if (freshOnly && body[exit].Definition.Opcode == PutTuple)
                {
                    exit++;
                }
                if (tail ? !TransfersUpdatedTuple(body, update)
                    : exit + 1 >= body.Count || body[exit].Definition.Opcode != Deallocate || body[exit + 1].Definition.Opcode != Return)
                {
                    continue;
                }

                var sources = new List<int>();
                bool fresh = false;
                for (int call = 0; call < body.Count; call++)
                {
                    if (body[call] is not
                        {
                            Definition.Opcode: LocalCall or TailLocalCall or TailLocalCallWithFrame,
                            Operands: [_, var target, ..]
                        } || target.Value != entry.Value)
                    {
                        continue;
                    }

                    if ((tail || freshOnly) && call > 0 && body[call - 1] is
                        {
                            Definition.Opcode: PutTuple,
                            Operands: [{ Kind: BeamOperandParameters.X } destination, var size, ..]
                        } && size.Value == width.Value && destination.Value == (freshOnly ? arity - 1 : 0))
                    {
                        fresh = true;
                        continue;
                    }

                    if (freshOnly && IsFreshRelay(body, call, (int)width.Value))
                    {
                        fresh = true;
                        continue;
                    }

                    int producer = freshOnly ? -1 : FindTransferredUpdate(body, call, arity - 1);
                    if (producer < 0 || body[producer].Operands[1].Value != width.Value
                        || body[producer].Operands[0].Value != reuse)
                    {
                        fresh = false;
                        sources.Clear();
                        break;
                    }

                    sources.Add(body[producer].Offset);
                }

                if (fresh || sources.Count != 0)
                {
                    foreach (int offset in sources)
                    {
                        patches[offset] = CopyFreshRecordUpdateHint;
                    }

                    patches[body[update].Offset] = UniqueRecordUpdateHint;
                }
            }
        }

        if (patches.Count == 0)
        {
            return null;
        }

        using var output = new MemoryStream(code.Length);
        int copied = 0;
        foreach (var (offset, hint) in patches)
        {
            int start = offset + 1;
            output.Write(code.Span[copied..start]);
            var cursor = new BeamCursor(code[start..]);
            _ = BeamCompactReader.Read(cursor);
            BeamCompactWriter.Write(output, AtomTag, Intern(hint));
            copied = start + cursor.Position;
        }

        output.Write(code.Span[copied..]);

        return output.ToArray();
    }

    // The lookup keeps its record private in Y0 until the tail edge.
    // An indirect call or a shared input at any predecessor rules out inplace.
    private bool IsFreshRelay(IReadOnlyList<BeamInstruction> body, int call, int width)
    {
        if (recordRelays.Count == 0 || call < 2 || body[call].Definition.Opcode != TailLocalCallWithFrame
            || body[call - 1] is not
            {
                Definition.Opcode: Move, Operands: [
                { Kind: BeamOperandParameters.Y, Value.IsZero: true },
                { Kind: BeamOperandParameters.X, Value.IsOne: true }]
            })
        {
            return false;
        }

        int info = call - 2;
        while (info >= 0 && body[info].Definition.Opcode != FunctionInfo)
        {
            info--;
        }
        if (info < 0 || body[info].Operands is not [_, var function, var arity]
            || body[info + 1] is not { Definition.Opcode: Label, Operands: [var entry] }
            || !recordRelays.Any(relay => relay.Arity == arity.Value
                && atoms.TryGetValue(relay.Name, out int atom) && function.Value == atom))
        {
            return false;
        }

        bool found = false;
        for (int index = 1; index < body.Count; index++)
        {
            if (body[index] is not
                {
                    Definition.Opcode: LocalCall or TailLocalCall or TailLocalCallWithFrame,
                    Operands: [_, var target, ..]
                } || target.Value != entry.Value)
            {
                continue;
            }

            if (body[index - 1] is not
                {
                    Definition.Opcode: PutTuple, Operands: [{ Kind: BeamOperandParameters.X } result, var size, ..]
                } || result.Value != arity.Value - 1 || size.Value != width)
            {
                return false;
            }
            found = true;
        }

        return found;
    }

    private static bool TransfersUpdatedTuple(IReadOnlyList<BeamInstruction> body, int update)
    {
        // The source dies here only if the entire successful suffix
        // projects into X registers and transfers the frame immediately.
        int end = update + 1;
        while (end < body.Count && body[end].Definition.Opcode is GetTupleElement or Swap or Line
            && body[end].Operands.All(operand => operand.Kind != BeamOperandParameters.Y))
        {
            end++;
        }

        return end < body.Count && body[end].Definition.Opcode is TailLocalCallWithFrame or TailExternalCallWithFrame;
    }

    private static int FindTransferredUpdate(IReadOnlyList<BeamInstruction> body, int call, int argument)
    {
        // Backtrack through parallel moves only. A second read, a stack
        // store, or an intervening branch invalidates the transfer proof.
        int register = argument;
        var reads = Enumerable.Range(0, argument).ToHashSet();
        for (int index = call - 1; index >= 0; index--)
        {
            if (body[index].Definition.Opcode is Line or InitYRegisters)
            {
                continue;
            }

            if (body[index] is { Definition.Opcode: UpdateRecord, Operands: [_, _, _, var result, ..] })
            {
                return result.Kind == BeamOperandParameters.X && result.Value == register && !reads.Contains(register)
                    ? index
                    : -1;
            }

            if (body[index] is not { Definition.Opcode: Move, Operands: [var from, { Kind: BeamOperandParameters.X } to] })
            {
                break;
            }

            if (to.Value == register)
            {
                if (from.Kind != BeamOperandParameters.X || reads.Contains(register))
                {
                    break;
                }

                register = (int)from.Value;
            }
            else if (reads.Remove((int)to.Value) && from.Kind == BeamOperandParameters.X)
            {
                reads.Add((int)from.Value);
            }
        }

        return -1;
    }

    private sealed partial class GeneralEmitter
    {
        private bool TryEmitProjectedCallbackPipeline(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || owner.receiveScratchRegisters is not null
                || function.Clauses is not [
                {
                    Guard: null, Patterns: [
                        Erlang.Pattern.Literal { Value: Atom active },
                        Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable left, Erlang.Pattern.Variable right] },
                        Erlang.Pattern.Variable state],
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match { Pattern: Erlang.Pattern.Variable binding, Value: var build },
                            Expr.Call
                        {
                            Arguments: [Expr.FunctionReference callback, Expr.Variable initial,
                                    Expr.Call { Arguments: [Expr.Call producer] } transform]
                        } invoke]
                    }
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom idle }, var ignored, Erlang.Pattern.Variable passthrough],
                    Body: Expr.Variable same
                }]
                || active.Equals(idle) || !IsEffectWildcard(ignored) || passthrough.Name != same.Name
                || initial.Name != state.Name || !DistinctBindings(
                    left,
                    right,
                    state,
                    binding
                )
                || !entries.TryGetValue((callback.Name, callback.Arity), out int entry)
                || !BindColumnCall(ref invoke) || !BindColumnCall(ref producer) || !BindColumnCall(ref transform)
                || producer.Arguments.OfType<Expr.Variable>().Count(v => v.Name == binding.Name) != 1
                || producer.Arguments.Any(arg => arg is not Expr.Literal && arg is not Expr.Variable)
                || producer.Arguments.OfType<Expr.Variable>().Any(v => v.Name != binding.Name))
            {
                return false;
            }

            // Plan the constructor independently of the outgoing arguments.
            // A field register is available once its last operand has been
            // read. No variable may refer to the saved accumulator here.
            var fields = new Dictionary<string, int>(StringComparer.Ordinal)
            {
                [left.Name] = 0,
                [right.Name] = 1
            };
            if (ReadCallArgumentConstructions(
                [build],
                result: -1,
                saved: new Dictionary<string, int>(),
                inputs: fields
            ) is not { Moves.Count: 0, Loads.Count: 0, Constants.Count: 0 } plan)
            {
                return false;
            }

            // beam_ssa_codegen emits atom alternatives in reverse key order.
            bool activeFirst = TermOrder.Compare(active, idle, exact: true) > 0;
            int first = Label();
            int last = Label();
            owner.EmitMembershipSelect(
                0,
                failure,
                [(activeFirst ? idle : active, last), (activeFirst ? active : idle, first)]
            );
            Mark(first);
            if (!activeFirst)
            {
                EmitPassthrough();
                Mark(last);
            }

            if (!owner.HasTuplePairEntryFact((function.Name, function.Arity), 1))
            {
                EmitTupleShapeTest(
                    XRegisterTag,
                    1,
                    2,
                    failure
                );
            }

            owner.Op(AllocateHeap, BeamWire.UnsignedTag, 2);
            owner.EmitClosureHeap(plan.Constructions.Sum(item => item.HeapWords), function.Arity, 1);
            SaveOutgoingX(2, 1);
            owner.EmitTuplePart(1, 0, 0);
            owner.EmitTuplePart(1, 1, 1);
            EmitCallArgumentConstructions(plan, -1, heapChecked: true);
            owner.EmitDeclaredFunctionReference(
                callback,
                entry,
                0,
                YRegisterTag
            );

            int destination = producer.Arguments.TakeWhile(arg => arg is Expr.Literal).Count();
            if (destination != 0)
            {
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    destination
                );
            }

            foreach (int register in IndependentCallMoveOrder(producer.Arguments.Count))
            {
                if (producer.Arguments[register] is Expr.Literal value)
                {
                    owner.EmitConstant(value.Value, register);
                }
            }

            var at = EmitBranchCall(producer, location);
            at = EmitBranchCall(transform, at);
            ReloadOutgoingY(1, 1);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                2
            );
            ReloadOutgoingY(0, 0);
            EmitProtectedProjectionTail(invoke, 2, at);
            if (activeFirst)
            {
                Mark(last);
                EmitPassthrough();
            }

            return true;

            void EmitPassthrough()
            {
                owner.MoveRegister(
                    XRegisterTag,
                    2,
                    XRegisterTag,
                    0
                );
                owner.instructions.WriteByte(Return);
            }
        }

        private bool TryEmitSelectedCallbackResult(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || function.Clauses is not [
                {
                    Guard: null, Patterns: [var ignored, Erlang.Pattern.Variable value, var selector],
                    Body: Expr.Tuple
                    {
                        Items: [Expr.Literal tag, Expr.Call
                        {
                            Arguments: [Expr.FunctionReference callback, Expr.Variable initial, Expr.Call producer]
                        } invoke]
                    }
                },
                {
                    Guard: null, Patterns: [var first, Erlang.Pattern.Variable other, var last],
                    Body: Expr.Tuple { Items: [Expr.Literal alternate, Expr.Variable keep] }
                }]
                || !Unconstrained(ignored, value) || !Unconstrained(first, other, last)
                || initial.Name != value.Name || keep.Name != other.Name
                || ReadClosedListTree(selector) is not { } choice
                || !entries.TryGetValue((callback.Name, callback.Arity), out int entry)
                || !BindColumnCall(ref invoke) || !BindColumnCall(ref producer))
            {
                return false;
            }

            var constants = new List<Term>();
            foreach (var argument in producer.Arguments)
            {
                if (!TryFoldSourceConstant(argument, out var constant))
                {
                    return false;
                }

                constants.Add(constant);
            }

            // Only the successful edge needs a frame. The callback and
            // accumulator both die as the next call consumes its inputs.
            int fallback = Label();
            owner.Op(ExactEqualTest, LabelTag, fallback);
            owner.Operand(XRegisterTag, 2);
            owner.LiteralOperand(choice);
            owner.Op(AllocateHeap, BeamWire.UnsignedTag, 2);
            owner.EmitClosureHeap(0, 2, 1);
            SaveOutgoingX(1, 1);
            owner.EmitDeclaredFunctionReference(
                callback,
                entry,
                0,
                YRegisterTag
            );
            for (int register = constants.Count - 1; register >= 0; register--)
            {
                owner.EmitConstant(constants[register], register);
            }

            var at = EmitBranchCall(producer, location);
            ReloadOutgoingY(1, 1);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                2
            );
            ReloadOutgoingY(0, 0);
            EmitRangeTrim(2, 0);
            EmitBranchCall(invoke, at);
            EmitResult(tag.Value, 0);
            owner.EmitFrameReturn(0);
            Mark(fallback);
            EmitResult(alternate.Value, 1);
            owner.instructions.WriteByte(Return);

            return true;

            void EmitResult(Term marker, int register)
            {
                EmitOwnedRecordHeap(3, register + 1);
                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.LiteralOperand(marker);
                owner.Operand(XRegisterTag, register);
            }

            static bool Unconstrained(params Pattern[] patterns) =>
                IndependentVariables(patterns.Where(p => !IsEffectWildcard(p)));
        }

        private bool TryEmitConditionalRecordUpdate(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input, var alias],
                    Body: Expr.Case
                    {
                        Value: Expr.Call { Arguments: [Expr.Variable key, Expr.Variable field] } predicate,
                        Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.False } }],
                            Body: Expr.Sequence
                            {
                                Items: [
                                    Expr.Call { Arguments: [Expr.Literal { Value: Atom kind }, Expr.Variable argument] } effect,
                                    Expr.RecordUpdate
                                {
                                    Value: Expr.Variable original,
                                    Fields: [{ Value: Expr.Call { Arguments: [Expr.Variable next, Expr.Variable prior] } replace } changed]
                                } update]
                            }
                        },
                        { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }], Body: Expr.Variable keep }]
                    } decision
                }]
                || ReadSelectedRecordAlias(alias, update.Name, update.Arity) is not { Item: Erlang.Pattern.Variable value } record
                || record.Field != changed.Index || !DistinctBindings(input, record.State, value)
                || original.Name != record.State.Name || keep.Name != original.Name
                || key.Name != input.Name || next.Name != input.Name || argument.Name != input.Name
                || field.Name != value.Name || prior.Name != value.Name
                || !BindColumnCall(ref predicate) || !BindColumnCall(ref effect) || !BindColumnCall(ref replace))
            {
                return false;
            }

            // Read the selected field while the original argument is still
            // in X1. All three roots survive the predicate, while only the
            // record survives the replacement call on the false branch.
            int positive = Label();
            int negative = Label();
            int invalid = Label();
            owner.EmitRecordTest(
                failure,
                XRegisterTag,
                1,
                Term.A(update.Name),
                update.Arity
            );
            EmitFrameAllocation(2, 3);
            SaveOutgoingX(1, 1);
            SaveOutgoingX(0, 2);
            owner.Op(GetTupleElement, XRegisterTag, 1);
            owner.Operand(BeamWire.UnsignedTag, record.Field);
            owner.Operand(YRegisterTag, 0);
            ReloadOutgoingY(0, 1);
            var at = EmitBranchCall(predicate, location);
            EmitBooleanSelector(positive, negative, invalid);
            ReloadOutgoingY(1, 0);
            owner.EmitFrameReturn(3);
            Mark(negative);
            ReloadOutgoingY(2, 1);
            owner.EmitConstant(kind, 0);
            var after = EmitBranchCall(effect, at);
            ReloadOutgoingY(0, 1);
            ReloadOutgoingY(2, 0);
            owner.MoveRegister(
                YRegisterTag,
                1,
                YRegisterTag,
                2
            );
            EmitRangeTrim(2, 1);
            EmitBranchCall(replace, after);
            EmitOwnedRecordHeap(update.Arity + 1, 1);
            EmitStackRecordUpdate(
                update.Arity,
                0,
                update.Arity < RecordUpdateArityLimit,
                (record.Field, XRegisterTag, 0, 0)
            );
            owner.EmitFrameReturn(1);
            EmitBooleanCaseFailure(invalid, CaseSourceLocation(decision) ?? at);

            return true;
        }

        private bool TryEmitCheckedMapInsertion(FunctionDefinition function)
        {
            if (!owner.SsaTypeInferenceEnabled || owner.ModuleOptimizationDisabled || owner.OnLoadFunction is not null
                || recursiveClosure is not (null or { CaptureCount: 0, GuardFailure: null, SelfName: null })
                || !ReadCheckedMapInsertion(
                    function.Clauses,
                    out var check,
                    out var expected,
                    out var value
                ))
            {
                return false;
            }

            // A successful is_map_key proves the map on both boolean edges.
            // Keep the BIF in the body so a bad map still raises at the check.
            int absent = Label();
            owner.EmitCallLine(check, location);
            owner.Op(BifTwo, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, AutoImportNames.IsMapKey, 2));
            owner.Operand(XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            owner.Operand(XRegisterTag, 2);
            owner.EmitAtomTest(2, ErlangBooleanAtoms.True, absent);
            if (expected)
            {
                EmitInsert();
                Mark(absent);
                owner.Op(BadMatch, AtomTag, owner.Intern(ErlangBooleanAtoms.False));
            }
            else
            {
                owner.Op(BadMatch, AtomTag, owner.Intern(ErlangBooleanAtoms.True));
                Mark(absent);
                EmitInsert();
            }

            return true;

            void EmitInsert()
            {
                EmitMapInstruction(
                    false,
                    0,
                    1,
                    2,
                    1
                );
                owner.Operand(XRegisterTag, 0);
                owner.LiteralOperand(value);
                owner.instructions.WriteByte(Return);
            }
        }

        private bool ReadCheckedMapInsertion(
            IReadOnlyList<Clause> clauses,
            out Expr.Call check,
            out bool expected,
            out Term value
        )
        {
            check = null!;
            expected = false;
            value = null!;
            if (clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable key, Erlang.Pattern.Variable map],
                    Body: Expr.Sequence
                    {
                        Items: [
                    Expr.Match
                        {
                            Pattern: Erlang.Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.True or ErlangBooleanAtoms.False } desired },
                            Value: Expr.Call { DynamicRemote: false, Arguments: [Expr.Variable tested, Expr.Variable source] } test
                        },
                    Expr.Call
                        {
                            Module: MapModuleNames.Module, Function: MapModuleNames.Put, DynamicRemote: false,
                            Arguments: [Expr.Variable inserted, var replacement, Expr.Variable target]
                        }
                ]
                    }
                }] || !DistinctBindings(key, map) || tested.Name != key.Name || inserted.Name != key.Name
                || source.Name != map.Name || target.Name != map.Name
                || test.Function != AutoImportNames.IsMapKey || !owner.ResolvesErlangBif(test)
                || !TryFoldSourceConstant(replacement, out var constant))
            {
                return false;
            }

            check = test;
            expected = desired.Name == ErlangBooleanAtoms.True;
            value = constant;

            return true;
        }

        private bool TryEmitIndependentRecordFold(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || owner.receiveScratchRegisters is not null
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Variable input, var carrier],
                        Body: Expr.Sequence
                        {
                            Items: [
                        Expr.Match
                            {
                                Pattern: Erlang.Pattern.Variable result, Value: Expr.Call
                                {
                                    Module: ListModuleNames.Module, Function: ListModuleNames.FoldLeft or ListModuleNames.FoldRight,
                                    DynamicRemote: false,
                                    Arguments: [Expr.Fun { SelfName: null } callback, Expr.Variable initial, Expr.Variable values]
                                } fold
                            },
                        Expr.RecordUpdate
                            {
                                Value: Expr.Variable original,
                                Fields: [{ Value: Expr.Variable returned } changed]
                            } update
                    ]
                        }
                    }]
                || ReadSelectedRecordAlias(carrier, update.Name, update.Arity) is not { Item: Erlang.Pattern.Variable field } record
                || !DistinctBindings(
                    input,
                    record.State,
                    field,
                    result
                )
                || original.Name != record.State.Name || record.Field != changed.Index
                || initial.Name != field.Name || values.Name != input.Name || returned.Name != result.Name
                || !ReadCheckedMapInsertion(
                    callback.Clauses,
                    out _,
                    out _,
                    out _
                ))
            {
                return false;
            }

            var bindings = new Dictionary<string, Term>(StringComparer.Ordinal)
            {
                [input.Name] = Nil.Value,
                [record.State.Name] = Nil.Value,
                [field.Name] = Nil.Value
            };
            if (ClosureCaptures.Capture(callback, bindings).Count != 0)
            {
                return false;
            }

            // beam_call_types:lists_fold_type_1 joins the initial value with
            // the callback result unless a successful fold must iterate.
            bool nonempty = HasOnlyLocalCalls(function, function.Arity, ExcludesEmptyFold);
            if (!HasProvenRecordInput(
                function,
                1,
                update.Name,
                update.Arity
            ))
            {
                owner.EmitRecordTest(
                    failure,
                    XRegisterTag,
                    1,
                    Term.A(update.Name),
                    update.Arity
                );
            }
            else
            {
                // The parameter proof excludes exports and indirect calls.
                // Check the final instructions at every direct call. A new
                // tuple built straight into the argument has no other owner.
                owner.freshRecordConsumers.Add((function.Name, function.Arity));
            }

            owner.Op(AllocateHeap, BeamWire.UnsignedTag, 1);
            owner.EmitClosureHeap(0, 2, 1);
            SaveOutgoingX(1, 0);
            EmitGeneralClosure(callback, heapChecked: true, destination: 1);
            owner.EmitTuplePart(
                0,
                record.Field,
                2,
                YRegisterTag
            );
            owner.Op(Swap, XRegisterTag, 2);
            owner.Operand(XRegisterTag, 1);
            owner.Op(Swap, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 2);
            EmitBranchCall(fold, location);
            EmitOwnedRecordHeap(update.Arity + 1, 1);
            EmitStackRecordUpdate(
                update.Arity,
                0,
                update.Arity < RecordUpdateArityLimit,
                (record.Field, XRegisterTag, 0, nonempty ? MapTypeBits : 0)
            );
            owner.EmitFrameReturn(1);

            return true;
        }

        private static bool ExcludesEmptyFold(FunctionDefinition caller, Expr.Call call)
        {
            if (call.Arguments[0] is Expr.List { Items.Count: > 0 })
            {
                return true;
            }

            if (call.Arguments[0] is not Expr.Variable argument
                || caller.Clauses.FirstOrDefault(row => HasUnshadowedInvocation(row, call)) is not { } clause)
            {
                return false;
            }

            foreach (var choice in LocalFunctionEntries.Walk(clause.Body).OfType<Expr.Case>())
            {
                bool excluded = false;
                foreach (var branch in choice.Clauses)
                {
                    if (excluded && branch.Patterns is [Erlang.Pattern.Variable binding]
                        && binding.Name == argument.Name && !IsWildcard(binding) && HasUnshadowedInvocation(branch, call))
                    {
                        return true;
                    }
                    if (branch.Guard is null && branch.Patterns is [var pattern] && IsEmptyListPattern(pattern))
                    {
                        excluded = true;
                    }
                }
            }

            return false;
        }

        private bool TryEmitProjectedRecordFold(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || owner.receiveScratchRegisters is not null
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Variable argument, var carrier],
                        Body: Expr.RecordUpdate
                        {
                            Value: Expr.Variable original,
                            Fields: [
                            {
                                Value: Expr.Call
                                {
                                    Arguments: [Expr.Fun { SelfName: null } callback, Expr.Variable initial, Expr.Variable values]
                                } fold
                            } changed]
                        } update
                    }]
                || ReadSelectedRecordAlias(carrier, update.Name, update.Arity) is not { Item: Erlang.Pattern.Variable field } record
                || !DistinctBindings(argument, record.State, field)
                || original.Name != record.State.Name || record.Field != changed.Index
                || initial.Name != field.Name || values.Name != field.Name
                || !BindColumnCall(ref fold) || HasNestedDefinitions(callback))
            {
                return false;
            }

            var bindings = new Dictionary<string, Term>(StringComparer.Ordinal)
            {
                [argument.Name] = Nil.Value,
                [record.State.Name] = Nil.Value,
                [field.Name] = Nil.Value
            };
            var captures = ClosureCaptures.Capture(callback, bindings);
            if (captures.Count != 1 || !captures.ContainsKey(argument.Name))
            {
                return false;
            }

            // Only the projected field and the independent capture escape.
            // The checked record itself dies at its terminal update.
            if (!HasProvenRecordInput(
                function,
                1,
                update.Name,
                update.Arity
            ))
            {
                owner.EmitRecordTest(
                    failure,
                    XRegisterTag,
                    1,
                    Term.A(update.Name),
                    update.Arity
                );
            }
            else if (HasOnlyLocalCalls(function, function.Arity, (caller, call) =>
                TransfersDyingRecord(caller, call, update)))
            {
                owner.transferredRecordFolds.Add((function.Name, function.Arity));
            }

            EmitProjectedRecordFold(
                function,
                fold,
                callback,
                update,
                record.Field,
                new Dictionary<string, int>(StringComparer.Ordinal) { [argument.Name] = 0 }
            );

            return true;
        }

        private static bool TransfersDyingRecord(FunctionDefinition caller, Expr.Call call, Expr.RecordUpdate target)
        {
            if (call.Arguments[^1] is not Expr.RecordUpdate { Value: Expr.Variable source } producer
                || producer.Name != target.Name || producer.Arity != target.Arity
                || caller.Clauses.FirstOrDefault(row => HasUnshadowedInvocation(row, call)) is not { } clause
                || !clause.Patterns.SelectMany(Semantics.Variables).Contains(source.Name))
            {
                return false;
            }

            return LocalFunctionEntries.Walk(clause.Body).OfType<Expr.Variable>().Count(v => v.Name == source.Name) == 1;
        }

        private void EmitProjectedRecordFold(
            FunctionDefinition function,
            Expr.Call fold,
            Expr.Fun callback,
            Expr.RecordUpdate update,
            int field,
            Dictionary<string, int> registers
        )
        {
            int source = function.Arity - 1;
            owner.Op(AllocateHeap, BeamWire.UnsignedTag, 1);
            owner.EmitClosureHeap(registers.Count, function.Arity, 1);
            SaveOutgoingX(source, 0);
            EmitGeneralClosure(callback, heapChecked: true, captureRegisters: registers);
            owner.EmitTuplePart(source, field, 2);
            owner.MoveRegister(
                XRegisterTag,
                2,
                XRegisterTag,
                1
            );
            EmitBranchCall(fold, location);
            EmitOwnedRecordHeap(update.Arity + 1, 1);
            EmitStackRecordUpdate(
                update.Arity,
                0,
                update.Arity < RecordUpdateArityLimit,
                (field, XRegisterTag, 0, 0)
            );
            owner.EmitFrameReturn(1);
        }

        private bool TryEmitRecordFoldAlternative(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Guard: null, Patterns: [var ignored, Erlang.Pattern.Literal { Value: Atom absent }, Erlang.Pattern.Variable passthrough],
                    Body: Expr.Variable unchanged
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable argument, AliasPattern branch, var carrier],
                    Body: Expr.RecordUpdate
                    {
                        Value: Expr.Variable original, Fields: [
                        {
                            Value: Expr.Call
                            {
                                Arguments: [Expr.Fun { SelfName: null } callback, Expr.Variable initial, Expr.Variable values]
                            } fold
                        } changed]
                    } update
                }] || !IsEffectWildcard(ignored) || unchanged.Name != passthrough.Name
                || !TryReadPatternAlias(branch, out var pair, out var shape)
                || shape is not Erlang.Pattern.Tuple tuple || !tuple.Items.All(IsEffectWildcard)
                || ReadSelectedRecordAlias(carrier, update.Name, update.Arity) is not { Item: Erlang.Pattern.Variable field } record
                || !DistinctBindings(
                    argument,
                    pair,
                    record.State,
                    field
                )
                || original.Name != record.State.Name || record.Field != changed.Index
                || initial.Name != field.Name || values.Name != field.Name
                || !BindColumnCall(ref fold) || HasNestedDefinitions(callback))
            {
                return false;
            }

            var bindings = new Dictionary<string, Term>(StringComparer.Ordinal)
            {
                [argument.Name] = Nil.Value,
                [pair.Name] = Nil.Value,
                [record.State.Name] = Nil.Value,
                [field.Name] = Nil.Value
            };
            var captures = ClosureCaptures.Capture(callback, bindings);
            if (captures.Count != 2 || !captures.ContainsKey(argument.Name) || !captures.ContainsKey(pair.Name))
            {
                return false;
            }

            // Tuple and atom alternatives are disjoint. Delay the frame
            // until the tuple and record checks have both succeeded.
            int fallback = Label();
            EmitProjectionTest(IsTuple, 1, fallback);
            owner.Op(TestArity, LabelTag, failure);
            owner.Operand(XRegisterTag, 1);
            owner.Operand(BeamWire.UnsignedTag, tuple.Items.Count);
            owner.EmitRecordTest(
                failure,
                XRegisterTag,
                2,
                Term.A(update.Name),
                update.Arity
            );
            EmitProjectedRecordFold(
                function,
                fold,
                callback,
                update,
                record.Field,
                new Dictionary<string, int>(StringComparer.Ordinal)
                {
                    [argument.Name] = 0,
                    [pair.Name] = 1
                }
            );
            Mark(fallback);
            owner.EmitAtomTest(1, absent.Name, failure);
            owner.MoveRegister(
                XRegisterTag,
                2,
                XRegisterTag,
                0
            );
            owner.instructions.WriteByte(Return);

            return true;
        }

        // A closed callback does not clobber X1 at make_fun3. Keep the
        // producer's X0 through the record check and exchange it with the
        // projection only after the access succeeds. The effect may throw,
        // so the update remains strictly after it.
        private bool TryEmitCallbackProjectionUpdate(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable state, Erlang.Pattern.Variable data],
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable result, Value: Expr.Call
                            {
                                Arguments: [Expr.Fun { SelfName: null } callback, Expr.Variable input]
                            } producer
                        },
                            Expr.Call
                        {
                            Arguments: [
                                    Expr.RecordAccess { Value: Expr.Variable source } projection,
                                    Expr.Variable value]
                        } effect,
                            Expr.RecordUpdate
                        {
                            Value: Expr.Variable target, Fields: [{ Value: Expr.Variable replacement } field]
                        } update]
                    }
                }]
                || !DistinctBindings(state, data, result) || source.Name != state.Name || target.Name != state.Name
                || input.Name != data.Name || replacement.Name != data.Name || value.Name != result.Name
                || projection.Name != update.Name || projection.Arity != update.Arity
                || projection.Index <= 0 || projection.Index >= update.Arity || field.Index <= 0 || field.Index >= update.Arity
                || !BindColumnCall(ref producer) || !BindColumnCall(ref effect) || HasNestedDefinitions(callback))
            {
                return false;
            }

            var environment = new Dictionary<string, Term>(StringComparer.Ordinal)
            {
                [state.Name] = Nil.Value,
                [data.Name] = Nil.Value
            };
            if (ClosureCaptures.Capture(callback, environment).Count != 0)
            {
                return false;
            }

            int bad = Label();
            owner.Op(AllocateHeap, BeamWire.UnsignedTag, 2);
            owner.EmitClosureHeap(0, 2, 1);
            SaveOutgoingX(1, 0);
            SaveOutgoingX(0, 1);
            EmitGeneralClosure(callback, heapChecked: true);
            var at = EmitBranchCall(producer, location);
            owner.EmitRecordTest(
                bad,
                YRegisterTag,
                1,
                Term.A(projection.Name),
                projection.Arity
            );
            owner.EmitTuplePart(
                1,
                projection.Index,
                1,
                YRegisterTag
            );
            owner.Op(Swap, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            at = EmitBranchCall(effect, at);
            EmitOwnedRecordHeap(update.Arity + 1, 0);
            EmitStackRecordUpdate(
                update.Arity,
                1,
                update.Arity < RecordUpdateArityLimit,
                (field.Index, YRegisterTag, 0, 0)
            );
            owner.EmitFrameReturn(2);
            Mark(bad);
            if (projection.SourceLine > 0 && projection.SourceLine != at.Line)
            {
                owner.EmitLine(new BeamSourceLocation(projection.PreprocessorFile ?? location.File, projection.SourceLine));
            }

            owner.Op(BadRecord, YRegisterTag, 1);

            return true;
        }
    }
}
