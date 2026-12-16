using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitProtectedReplyEnvelopes(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || owner.receiveScratchRegisters is not null
                || function.Clauses is not [{ Guard: null } row] || !HasUnconditionalParameters(row)
                || function.Arity >= FirstReservedXRegister)
            {
                return false;
            }

            return TryAwaitEnvelope(row) || TryDispatchEnvelope(row);
        }

        private bool TryAwaitEnvelope(Clause row)
        {
            if (row.Body is not Expr.Try
                {
                    After: null,
                    Body: Expr.Call { Arguments: [Expr.Literal target, Expr.List { Tail: null, Items: [Expr.Call self, ..] values }] } start,
                    Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable key] }],
                            Body: Expr.Receive
                            {
                                Clauses: [{ Guard: null, Patterns: [AliasPattern alias], Body: Expr.Variable returned }],
                                Timeout: Expr.Literal { Value: Integer interval }, After: Expr.Tuple expired
                            }
                        }],
                    Catches: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple
                            {
                                Items: [
                                Erlang.Pattern.Literal { Value: Atom category },
                                Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom reason }, var ignored] },
                                var trace]
                            }], Body: var fallback
                        }]
                } attempt
                || !IsReceiverSelf(self) || !BindActionCall(ref start)
                || !TryReadPatternAlias(alias, out var whole, out var shape) || returned.Name != whole.Name
                || !IsWildcard(ignored) || !IsWildcard(trace) || !TryFoldSourceConstant(fallback, out var recovered)
                || interval.Value.Sign <= 0 || interval.Value > uint.MaxValue || row.Patterns.Count == 0)
            {
                return false;
            }

            var inputs = row.Patterns.Cast<Erlang.Pattern.Variable>().ToArray();
            if (!DistinctBindings([.. inputs, key, whole]) || !MatchesVariables(values.Skip(1).ToArray(), inputs))
            {
                return false;
            }

            // A unique tuple path to the equality test lets the scan keep the
            // unmodified message in X0 and recycle the sole scratch register.
            var path = new List<(int Width, int Index)>();
            while (shape is Erlang.Pattern.Tuple tuple)
            {
                var interesting = Enumerable.Range(0, tuple.Items.Count).Where(i => !IsWildcard(tuple.Items[i])).ToArray();
                if (interesting is not [int index])
                {
                    return false;
                }

                path.Add((tuple.Items.Count, index));
                shape = tuple.Items[index];
            }

            if (path.Count == 0 || shape is not Erlang.Pattern.Variable compared || compared.Name != key.Name)
            {
                return false;
            }

            var results = new List<Action>();
            foreach (var field in expired.Items)
            {
                if (field is Expr.Variable variable && variable.Name == key.Name)
                {
                    results.Add(() => owner.Operand(YRegisterTag, 0));
                }
                else if (TryFoldSourceConstant(field, out var value))
                {
                    results.Add(() => owner.LiteralOperand(value));
                }
                else
                {
                    return false;
                }
            }

            int scan = Label();
            int skip = Label();
            int wait = Label();
            int caught = Label();
            int rethrow = Label();
            int invalid = Label();
            int count = inputs.Length;
            EmitFrameAllocation(count, 1, values.Count * ConsHeapWords);
            EmitReceiverSelf(count);
            for (int index = count - 1; index >= 0; --index)
            {
                EmitFormatCons(
                    XRegisterTag,
                    index,
                    index == count - 1 ? null : XRegisterTag,
                    index + 1,
                    index
                );
            }

            EmitFormatCons(
                XRegisterTag,
                count,
                XRegisterTag,
                0,
                1
            );
            owner.Op(TryEnter, YRegisterTag, 0);
            owner.Operand(LabelTag, caught);
            owner.EmitConstant(target.Value, 0);
            EmitBranchCall(start, location);
            owner.Op(TryEnd, YRegisterTag, 0);
            EmitDetailRecordTest(
                0,
                2,
                tag,
                invalid
            );
            SaveReplyField(1, 0);
            Mark(scan);
            owner.Op(LoopReceive, LabelTag, wait);
            owner.Operand(XRegisterTag, 0);
            int carrier = 0;
            foreach (var (width, index) in path)
            {
                owner.EmitTupleCheck(carrier, width, skip);
                owner.EmitTuplePart(carrier, index, 1);
                carrier = 1;
            }

            EmitSavedKeyComparison(skip, 0);
            owner.instructions.WriteByte(RemoveMessage);
            owner.EmitFrameReturn(1);
            Mark(skip);
            owner.Op(LoopReceiveEnd, LabelTag, scan);
            Mark(wait);
            owner.Op(WaitTimeout, LabelTag, scan);
            owner.LiteralOperand(interval);
            owner.instructions.WriteByte(ReceiveTimeout);
            EmitOwnedRecordHeap(results.Count + 1, 0);
            owner.EmitTupleHeader(XRegisterTag, results.Count);
            foreach (var emit in results)
            {
                emit();
            }

            owner.EmitFrameReturn(1);
            Mark(caught);
            owner.Op(TryCase, YRegisterTag, 0);
            owner.EmitAtomTest(
                0,
                category.Name,
                rethrow,
                AtomTypeBits
            );
            EmitDetailRecordTest(
                1,
                2,
                reason,
                rethrow
            );
            owner.EmitConstant(recovered, 0);
            owner.EmitFrameReturn(1);
            Mark(rethrow);
            owner.Op(Raise, XRegisterTag, 2);
            owner.Operand(XRegisterTag, 1);
            EmitEnvelopeFailure(invalid, attempt);

            return true;
        }

        private void EmitEnvelopeFailure(int label, Expr.Try expression)
        {
            Mark(label);
            if (expression.SourceLine > 0)
            {
                owner.EmitLine(new(expression.PreprocessorFile ?? location.File, expression.SourceLine));
            }

            owner.Op(TryCaseEnd, XRegisterTag, 0);
        }

        private bool TryDispatchEnvelope(Clause row)
        {
            if (row.Patterns is not [Erlang.Pattern.Variable receiver, .., Erlang.Pattern.Variable context] inputs
                || IsWildcard(receiver) || IsWildcard(context) || !IndependentVariables(inputs)
                || row.Body is not Expr.Sequence
                {
                    Items: [
                        Expr.Match
                    {
                        Pattern: Erlang.Pattern.Variable message,
                        Value: Expr.Try
                        {
                            Body: Expr.Call prepare, After: null,
                            Clauses: [var first, var second], Catches: [var caughtRow]
                        } attempt
                    },
                        Expr.Case
                    {
                        Value: Expr.Variable subject, Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple
                            {
                                Items: [Erlang.Pattern.Literal { Value: Atom accepted },
                                        Erlang.Pattern.Tuple { Items: [var sender, Erlang.Pattern.Variable value] }]
                            }],
                            Body: Expr.Sequence { Items: [Expr.Binary success, Expr.Call use, Expr.Literal returned] }
                        },
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple
                            {
                                Items: [Erlang.Pattern.Literal { Value: Atom rejected },
                                        Erlang.Pattern.Tuple { Items: [var origin, var reason] }]
                            }],
                            Body: Expr.Binary error
                        }]
                    }]
                }
                || message.Name != subject.Name || accepted.Equals(rejected) || !IsWildcard(sender)
                || !IsWildcard(origin) || !IsWildcard(reason) || IsWildcard(message) || IsWildcard(value)
                || !IndependentVariables(inputs, message, value)
                || !SendsBoundEnvelope(success, receiver, message) || !SendsBoundEnvelope(error, receiver, message)
                || !MatchesVariables(use.Arguments, value, context) || !HasConstantReplyResult(use, returned.Value)
                || first is not
                {
                    Guard: null, Patterns: [Erlang.Pattern.Tuple
                    {
                        Items: [
                        Erlang.Pattern.Literal { Value: Atom a }, Erlang.Pattern.Variable aValue]
                    }]
                }
                || second is not
                {
                    Guard: null, Patterns: [Erlang.Pattern.Tuple
                    {
                        Items: [
                        Erlang.Pattern.Literal { Value: Atom b }, Erlang.Pattern.Variable bValue]
                    }]
                }
                || !accepted.Equals(a) || !rejected.Equals(b)
                || caughtRow is not
                {
                    Guard: null, Patterns: [Erlang.Pattern.Tuple
                    {
                        Items: [
                        Erlang.Pattern.Variable category, Erlang.Pattern.Variable caught, var trace]
                    }]
                }
                || !IsWildcard(trace) || !IndependentVariables(inputs, category, caught)
                || !WrapsCurrentProcess(first.Body, a, aValue)
                || !WrapsCurrentProcess(second.Body, b, bValue)
                || !WrapsCurrentProcess(caughtRow.Body, b, caught)
                || prepare.Arguments.Count > FirstReservedXRegister
                || ReadEntryCall(prepare, inputs.Cast<Erlang.Pattern.Variable>().Select(p => p.Name).ToArray()) is not { } entry)
            {
                return false;
            }

            int left = Label();
            int right = Label();
            int handler = Label();
            int join = Label();
            int other = Label();
            int invalid = Label();
            EmitFrameAllocation(inputs.Count, 3);
            SaveOutgoingX(inputs.Count - 1, 0);
            SaveOutgoingX(0, 1);
            owner.Op(TryEnter, YRegisterTag, 2);
            owner.Operand(LabelTag, handler);
            EmitEntryCall(entry);
            owner.Op(TryEnd, YRegisterTag, 2);
            owner.EmitTupleCheck(0, 2, invalid);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitTuplePart(0, 1, 2);
            if (TermOrder.Compare(a, b, exact: true) < 0)
            {
                owner.EmitAtomSelection(
                    1,
                    invalid,
                    a.Name,
                    left,
                    b.Name,
                    right
                );
            }
            else
            {
                owner.EmitAtomSelection(
                    1,
                    invalid,
                    b.Name,
                    right,
                    a.Name,
                    left
                );
            }

            Mark(left);
            EmitEnvelope(a, 2);
            JumpTo(join);
            Mark(right);
            EmitEnvelope(b, 2);
            JumpTo(join);
            Mark(handler);
            owner.Op(TryCase, YRegisterTag, 2);
            EmitEnvelope(b, 1);
            Mark(join);

            // The two protected alternatives and the catch all produce
            // {Tag,{self(),Payload}}. Only the outer discriminant remains.
            owner.EmitTuplePart(
                2,
                0,
                0,
                YRegisterTag
            );
            owner.EmitAtomTest(0, accepted.Name, other);
            ReloadOutgoingY(2, 1);
            ReloadOutgoingY(1, 0);
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                1
            );
            EmitRangeTrim(1, 2);
            EmitMessageSource(success, location);
            owner.EmitTuplePart(
                1,
                1,
                0,
                YRegisterTag
            );
            owner.EmitTuplePart(0, 1, 0);
            ReloadOutgoingY(0, 1);
            EmitProtectedProjectionTail(use, 2, location);
            Mark(other);
            ReloadOutgoingY(2, 1);
            ReloadOutgoingY(1, 0);
            EmitMessageSource(error, location);
            owner.EmitFrameReturn(3);
            EmitEnvelopeFailure(invalid, attempt);

            return true;

            bool WrapsCurrentProcess(Expr body, Atom tag, Erlang.Pattern.Variable from) =>
                body is Expr.Tuple { Items: [Expr.Literal head, Expr.Tuple { Items: [Expr.Call self, Expr.Variable payload] }] }
                && tag.Equals(head.Value) && IsReceiverSelf(self) && from.Name == payload.Name && !IsWildcard(from)
                && IndependentVariables(inputs, message, from);

            void EmitEnvelope(Atom tag, int payload)
            {
                EmitOwnedRecordHeap(6, payload + 1);
                EmitReceiverSelf(0);
                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.Operand(XRegisterTag, 0);
                owner.Operand(XRegisterTag, payload);
                EmitMatchedPair(tag, 0);
                SaveOutgoingX(0, 2);
            }
        }

        private static bool SendsBoundEnvelope(Expr.Binary send, Erlang.Pattern.Variable receiver, Erlang.Pattern.Variable message) =>
            send is { Operator: ErlangOperators.Send, Left: Expr.Variable to, Right: Expr.Variable value }
            && to.Name == receiver.Name && value.Name == message.Name;

        private bool HasConstantReplyResult(Expr.Call use, Term result)
        {
            var signature = (use.Function, use.Arguments.Count);
            if (!HasOrdinaryClosedTryTarget(use))
            {
                return false;
            }

            return localFunctions[signature].Clauses.All(row => IsResult(row.Body));

            bool IsResult(Expr expression) => expression switch
            {
                Expr.Sequence { Items: [.., var last] } => IsResult(last),
                Expr.Receive { After: null, Timeout: null } receive =>
                    receive.Clauses.Count > 0 && receive.Clauses.All(branch => IsResult(branch.Body)),
                Expr.Literal literal => result.Equals(literal.Value),
                _ => false
            };
        }
    }
}
