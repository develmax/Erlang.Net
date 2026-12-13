using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitMessagePaths(FunctionDefinition function, int failure)
        {
            if (owner.ModuleOptimizationDisabled || !owner.SsaTypeInferenceEnabled || recursiveClosure is not null
                || owner.receiveScratchRegisters is not null)
            {
                return false;
            }

            if (function.Clauses is [{ Guard: null } clause]
                && (TryEmitClosedTupleKey(function, clause) || TryEmitBoundBifTuple(clause)
                    || TryEmitCheckedWait(clause) || TryEmitCorrelatedWait(clause)))
            {
                return true;
            }

            return TryEmitPairedAnnouncement(function, failure) || TryEmitPairRetry(function)
                || TryEmitTaggedConstruction(function, failure) || TryEmitMessageMatrix(function, failure);
        }

        private void EmitPreparedTail(Expr.Call call, BeamSourceLocation previous)
        {
            int arity = call.Arguments.Count;
            if (call.Module is null && entries.TryGetValue((call.Function, arity), out int entry))
            {
                EmitTailLocal(owner.LocalCallTarget(call.Function, arity, entry), arity, null);

                return;
            }

            owner.EmitCallLine(call, previous);
            owner.Op(TailExternalCall, BeamWire.UnsignedTag, arity);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(call.Module ?? owner.ResolveExternalModule(call.Function, arity)!, call.Function, arity));
        }

        private void EmitNullaryValue(Expr.Call call, int destination)
        {
            owner.Op(BifZero, BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, call.Function, 0));
            owner.Operand(XRegisterTag, destination);
        }

        private bool IsImmediateBif(Expr expression) =>
            expression is Expr.Call { DynamicRemote: false, Function: AutoImportNames.Node or AutoImportNames.Self, Arguments: [] } call
            && owner.ResolvesErlangBif(call);

        private void EmitMessagePair(
            Atom tag,
            int kind,
            int input,
            int destination = 1
        )
        {
            owner.EmitTupleHeader(XRegisterTag, 2, destination);
            owner.LiteralOperand(tag);
            owner.Operand(kind, input);
        }

        private void EmitMessageSource(Expr.Binary send, BeamSourceLocation previous)
        {
            owner.EmitArithmeticLine(send.SourceLine, ref previous);
            owner.instructions.WriteByte(Send);
        }

        private bool TryEmitClosedTupleKey(FunctionDefinition function, Clause clause)
        {
            if (clause.Patterns is not [Pattern.Variable key, ..] || clause.Body is not Expr.Call
                {
                    Arguments: [
                Expr.Tuple { Items: [Expr.Literal prefix, Expr.Variable first] }, ..]
                } call
                || first.Name != key.Name || !TryResolveOrdinaryCallTarget(call, out _)
                || call.Arguments.Count != function.Arity || !clause.Patterns.All(p => p is Erlang.Pattern.Variable)
                || !DistinctBindings(clause.Patterns.Cast<Pattern.Variable>().ToArray())
                || !clause.Patterns.Skip(1).Cast<Pattern.Variable>().Select(p => p.Name)
                    .SequenceEqual(call.Arguments.Skip(1).Select(arg => (arg as Expr.Variable)?.Name))
                || owner.ReadResultAlternatives()?.ReadOnlyAtoms((function.Name, function.Arity), 0) is not { Count: 1 } atoms)
            {
                return false;
            }

            owner.EmitConstant(new TupleTerm([prefix.Value, atoms.Single()]), 0);
            EmitPreparedTail(call, location);

            return true;
        }

        private bool TryEmitBoundBifTuple(Clause clause)
        {
            if (clause.Body is not Expr.Sequence
                {
                    Items: [
                Expr.Match { Pattern: Pattern.Variable binding, Value: Expr.Call bif },
                Expr.Call { Arguments: [Expr.Tuple tuple] } tail]
                } || !IsImmediateBif(bif)
                || !TryResolveOrdinaryCallTarget(tail, out _) || !clause.Patterns.All(p => p is Erlang.Pattern.Variable)
                || !DistinctBindings([.. clause.Patterns.Cast<Pattern.Variable>(), binding]))
            {
                return false;
            }

            var names = clause.Patterns.Cast<Pattern.Variable>().Select(p => p.Name).Append(binding.Name).ToList();
            if (tuple.Items.Any(x => x is not Expr.Literal && (x is not Expr.Variable v || !names.Contains(v.Name))))
            {
                return false;
            }

            EmitOwnedRecordHeap(tuple.Items.Count + 1, clause.Patterns.Count);
            EmitNullaryValue(bif, clause.Patterns.Count);
            owner.EmitTupleHeader(XRegisterTag, tuple.Items.Count);
            foreach (var item in tuple.Items)
            {
                if (item is Expr.Literal literal)
                {
                    owner.LiteralOperand(literal.Value);
                }
                else
                {
                    owner.Operand(XRegisterTag, names.IndexOf(((Expr.Variable)item).Name));
                }
            }

            EmitPreparedTail(tail, location);

            return true;
        }

        private bool TryEmitPairRetry(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.Tuple { Items: [Pattern.Variable key, Pattern.Variable value] }, Pattern.Variable arg],
                    Body: Expr.Call
                    {
                        Arguments: [Expr.Variable first, Expr.Literal module, Expr.Literal method, Expr.List
                        {
                            Tail: null,
                            Items: [Expr.Tuple { Items: [Expr.Literal prefix, Expr.Literal tag, Expr.Variable field, Expr.Variable last] }]
                        }]
                    } call
                },
                {
                    Guard: null, Patterns: [Pattern.Variable input, Pattern.Variable other],
                    Body: Expr.Call
                    {
                        Module: null, DynamicRemote: false, Arguments: [
                        Expr.Tuple { Items: [Expr.Call bif, Expr.Variable forwarded] }, Expr.Variable remaining]
                    } retry
                }]
                || !DistinctBindings(key, value, arg) || !DistinctBindings(input, other)
                || key.Name != first.Name || field.Name != value.Name || last.Name != arg.Name
                || !IsImmediateBif(bif) || forwarded.Name != input.Name || remaining.Name != other.Name
                || retry.Function != function.Name || !TryResolveOrdinaryCallTarget(call, out _))
            {
                return false;
            }

            int otherwise = Label();
            EmitTupleShapeTest(
                XRegisterTag,
                0,
                2,
                otherwise
            );
            EmitOwnedRecordHeap(7, 2);
            owner.EmitTuplePart(0, 1, 2);
            owner.EmitTupleHeader(XRegisterTag, 4, 1);
            owner.LiteralOperand(prefix.Value);
            owner.LiteralOperand(tag.Value);
            owner.Operand(XRegisterTag, 2);
            owner.Operand(XRegisterTag, 1);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 1), null, 3);
            owner.EmitTuplePart(0, 0, 0);
            owner.EmitConstant(method.Value, 2);
            owner.EmitConstant(module.Value, 1);
            EmitPreparedTail(call, location);
            Mark(otherwise);
            EmitOwnedRecordHeap(3, 2);
            EmitNullaryValue(bif, 2);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.Operand(XRegisterTag, 2);
            owner.Operand(XRegisterTag, 0);
            EmitPreparedTail(retry, location);

            return true;
        }

        private bool TryEmitPairedAnnouncement(FunctionDefinition function, int failure)
        {
            if (function.Clauses is not [..,
                {
                    Guard: null, Patterns: [var head, Pattern.Variable reference, Pattern.Variable ownerId],
                    Body: Expr.Sequence sequence
                }] || sequence.Items is not [
                    Expr.Binary
                {
                    Operator: ErlangOperators.Send, Left: Expr.Variable receiver,
                    Right: Expr.Tuple { Items: [Expr.Literal { Value: Atom tag }, Expr.Call bif] }
                } send,
                    Expr.Call { Arguments: [Expr.Literal key, Expr.Tuple { Items: [Expr.Literal { Value: Atom wrapped }, Expr.Variable input] }] } store,
                    Expr.Call { Arguments: [Expr.Variable parent] } observe, ..]
                || !IsImmediateBif(bif) || input.Name != reference.Name || parent.Name != ownerId.Name
                || !TryResolveOrdinaryCallTarget(store, out _) || !TryResolveOrdinaryCallTarget(observe, out _))
            {
                return false;
            }

            Atom? resultTag = null;
            Term? constant = null;
            Expr.Call finish;
            if (sequence.Items is [_, _, _, Expr.Call final, Expr.Literal done])
            {
                finish = final;
                constant = done.Value;
            }
            else if (sequence.Items is [_, _, _, Expr.Tuple { Items: [Expr.Literal { Value: Atom wrapper }, Expr.Call last] }])
            {
                finish = last;
                resultTag = wrapper;
            }
            else
            {
                return false;
            }

            if (finish.Arguments is not [Expr.Variable destination] || destination.Name != receiver.Name
                || !TryResolveOrdinaryCallTarget(finish, out _))
            {
                return false;
            }

            int empty = 0;
            if (function.Clauses.Count == 1 && head is Pattern.Variable direct
                && direct.Name == receiver.Name && DistinctBindings(direct, reference, ownerId))
            {
                EmitFrameAllocation(3, 3, 3);
                SaveOutgoingX(2, 0);
                SaveOutgoingX(1, 1);
                SaveOutgoingX(0, 2);
            }
            else if (function.Clauses is [
            {
                Guard: null, Patterns: [var nil, var one, var two],
                Body: Expr.Call { Arguments: [Expr.Literal] } reject
            }, _]
                && IsEmptyListPattern(nil) && IsWildcard(one) && IsWildcard(two)
                && head is Pattern.List { Tail: null, Items: [Pattern.Tuple { Items: [var ignored, Pattern.Variable projected] }] }
                && IsWildcard(ignored) && projected.Name == receiver.Name && DistinctBindings(projected, reference, ownerId)
                && TryResolveOrdinaryCallTarget(reject, out _))
            {
                empty = Label();
                owner.EmitNonemptyList(0, empty);
                owner.Op(GetList, XRegisterTag, 0);
                owner.Operand(XRegisterTag, 3);
                owner.Operand(XRegisterTag, 4);
                EmitTupleShapeTest(
                    XRegisterTag,
                    3,
                    2,
                    failure
                );
                owner.Op(IsNil, LabelTag, failure);
                owner.Operand(XRegisterTag, 4);
                EmitFrameAllocation(4, 3, 3);
                SaveOutgoingX(2, 1);
                SaveOutgoingX(1, 2);
            }
            else
            {
                return false;
            }

            EmitNullaryValue(bif, 0);
            EmitMessagePair(tag, XRegisterTag, 0);
            if (empty != 0)
            {
                SaveRequestField(3, 1, 0);
            }

            ReloadOutgoingY(empty == 0 ? 2 : 0, 0);
            EmitMessageSource(send, location);
            EmitOwnedRecordHeap(3, 0);
            int consumed = empty == 0 ? 1 : 2;
            EmitMessagePair(wrapped, YRegisterTag, consumed);
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                consumed
            );
            TrimConsumedInput(2);
            owner.EmitConstant(key.Value, 0);
            var at = EmitBranchCall(store, new BeamSourceLocation(location.File, send.SourceLine));
            ReloadOutgoingY(0, 0);
            TrimConsumedInput(1);
            at = EmitBranchCall(observe, at);
            ReloadOutgoingY(0, 0);
            TrimConsumedInput(0);
            EmitBranchCall(finish, at);
            if (resultTag is not null)
            {
                EmitOwnedRecordHeap(3, 1);
                EmitResultWrapper(resultTag, XRegisterTag, 0);
            }
            else
            {
                owner.EmitConstant(constant!, 0);
            }

            owner.EmitFrameReturn();
            if (empty != 0)
            {
                Mark(empty);
                owner.Op(IsNil, LabelTag, failure);
                owner.Operand(XRegisterTag, 0);
                var call = (Expr.Call)function.Clauses[0].Body;
                owner.EmitConstant(((Expr.Literal)call.Arguments[0]).Value, 0);
                EmitPreparedTail(call, location);
            }

            return true;
        }

        private bool TryEmitEntryConstructedSend(Clause clause, int functionInfo)
        {
            if (clause is not
                {
                    Guard: null,
                    Patterns:
                    [
                        Pattern.Tuple { Items: [Pattern.Variable field, Pattern.Variable receiver] },
                        Pattern.Variable input
                    ],
                    Body: Expr.Sequence
                    {
                        Items: [Expr.Binary { Operator: ErlangOperators.Send, Left: Expr.Variable destination } send, var result]
                    }
                }
                || receiver.Name != destination.Name
                || field.Name == receiver.Name || field.Name == input.Name || receiver.Name == input.Name
                || receiver.Name == VariableScopeNames.Wildcard
                || LocalFunctionEntries.Walk(send.Right).OfType<Expr.Variable>().Any(value => value.Name == receiver.Name)
                || !AttributeLiteral.TryNormalizeConstant(result, out Term continuation))
            {
                return false;
            }

            const int tupleRegister = 0;
            const int inputRegister = 1;
            const int fieldRegister = 2;
            var inputs = new Dictionary<string, int>(StringComparer.Ordinal) { [receiver.Name] = tupleRegister };
            if (field.Name != VariableScopeNames.Wildcard)
            {
                inputs.Add(field.Name, fieldRegister);
            }

            if (input.Name != VariableScopeNames.Wildcard)
            {
                inputs.Add(input.Name, inputRegister);
            }

            if (ReadCallArgumentConstructions(
                [destination, send.Right],
                result: -1,
                saved: new Dictionary<string, int>(),
                inputs: inputs,
                preserveX0: true
            ) is not { } plan || plan.Live != fieldRegister + 1)
            {
                return false;
            }

            // The tuple lives in X0 until the message is ready. Only then replace it with the receiver.
            EmitTupleShapeTest(
                XRegisterTag,
                tupleRegister,
                2,
                functionInfo
            );
            EmitFrameAllocation(2, 0, plan.Constructions.Sum(item => item.HeapWords));
            owner.Op(GetTupleElement, XRegisterTag, tupleRegister);
            owner.Operand(BeamWire.UnsignedTag, 0);
            owner.Operand(XRegisterTag, fieldRegister);
            EmitCallArgumentConstructions(plan, -1, heapChecked: true);
            owner.EmitTupleElement(1, tupleRegister);
            var sendLocation = location;
            owner.EmitArithmeticLine(send.SourceLine, ref sendLocation);
            owner.instructions.WriteByte(Send);
            owner.EmitConstant(continuation, 0);
            owner.EmitFrameReturn();

            return true;
        }
    }
}
