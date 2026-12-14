using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record TimedTransfer(
            Expr.Call Release,
            Expr.Call Target,
            int Width,
            int SavedMessage,
            List<(int Source, int Destination)> Copies,
            List<(int Destination, int Source)> Restores,
            int MessageArgument
        );

        private sealed record ExpiredTransfer(
            Expr.Match Match,
            Expr.Call Convert,
            Expr.Call Build,
            List<(int? Slot, Term? Constant)> Cells,
            int CheckedSlot,
            Expr.Call Probe,
            Atom Accepted,
            Expr.Call Effect,
            List<(int Destination, Term Value)> Constants,
            Expr.Binary Reply,
            Term Payload
        );

        // Branches that match the pair carry arbitrary data. Every
        // remaining normal return must be the very same literal tuple.
        private Term? ReadUniqueTupleFallback(Expr.Call call, Atom accepted)
        {
            if (ReadClosedLocalExits(call, forwardIdentity: true) is not { } exits)
            {
                return null;
            }

            bool matched = false;
            Term? rejected = null;
            foreach (var value in exits)
            {
                if (value is Expr.Tuple { Items: [Expr.Literal { Value: Atom tag }, _] } && tag.Equals(accepted)
                    || value is Expr.Literal { Value: TupleTerm { Items: [Atom first, _] } } && first.Equals(accepted))
                {
                    matched = true;
                    continue;
                }

                if (!TryFoldSourceConstant(value, out var literal) || literal is not TupleTerm tuple
                    || tuple.Items is [Atom key, _] && key.Equals(accepted)
                    || rejected is not null && !rejected.Equals(literal))
                {
                    return null;
                }

                rejected = literal;
            }

            return matched ? rejected : null;
        }

        // Only the accepted arm can retire the timeout inputs. Lay out
        // the live tail arguments in a suffix of the current frame. Keep
        // the whole message until the effect has succeeded.
        private TimedTransfer? ReadTimedTransfer(
            Expr.Call release,
            Expr.Call tail,
            string message,
            IReadOnlyDictionary<string, int> inputs
        )
        {
            if (!IsMailboxCall(release) || !HasOrdinaryClosedTryTarget(tail)
                || tail.Arguments.Count > inputs.Count)
            {
                return null;
            }

            var required = new List<(int Destination, int Source)>();
            var occupied = new HashSet<int>();
            int received = -1;
            for (int i = 0; i < tail.Arguments.Count; i++)
            {
                if (tail.Arguments[i] is not Expr.Variable argument)
                {
                    return null;
                }
                if (argument.Name == message && received < 0)
                {
                    received = i;
                }
                else if (inputs.TryGetValue(argument.Name, out int slot) && occupied.Add(slot))
                {
                    required.Add((i, slot));
                }
                else
                {
                    return null;
                }
            }

            if (received < 0)
            {
                return null;
            }

            int width = required.Count + 1;
            int trim = inputs.Count - width;
            var free = new Stack<int>(Enumerable.Range(trim, width).Where(slot => !occupied.Contains(slot)));
            int saved = free.Pop();
            var copies = new List<(int Source, int Destination)>();
            var restores = new List<(int Destination, int Source)>();
            foreach (var (destination, slot) in required.OrderBy(item => item.Source))
            {
                int placed = slot;
                if (slot < trim)
                {
                    placed = free.Pop();
                    copies.Add((slot, placed));
                }
                restores.Add((destination, placed - trim));
            }

            return new(
                release,
                tail,
                width,
                saved,
                copies,
                restores,
                received
            );
        }

        private ExpiredTransfer? ReadExpiredTransfer(
            Expr body,
            IReadOnlyDictionary<string, int> inputs,
            string recipient
        )
        {
            if (body is not Expr.Sequence
                {
                    Items: [
                        Expr.Match
                    {
                        Pattern: Erlang.Pattern.Variable checkedName,
                        Value: Expr.Call
                        {
                            Function: AutoImportNames.ListToAtom,
                            Arguments: [Expr.Call { Arguments: [Expr.List { Items: { Count: > 0 } list, Tail: null }] } build]
                        } convert
                    } match,
                        Expr.Case
                    {
                        Value: Expr.Call { Arguments: [Expr.Variable tested] } probe,
                        Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom atom }],
                            Body: Expr.Sequence
                            {
                                Items: [Expr.Call { Arguments: [Expr.Variable first, ..] } effect, var ignored]
                            }
                        },
                        { Guard: null, Patterns: [var skip], Body: var fallback }]
                    },
                        Expr.Binary { Operator: ErlangOperators.Send, Left: Expr.Variable peer, Right: var value } send]
                }
                || !inputs.TryGetValue(checkedName.Name, out int checkedSlot)
                || tested.Name != checkedName.Name || first.Name != checkedName.Name || peer.Name != recipient
                || !owner.ResolvesErlangBif(convert) || !TryResolveOrdinaryCallTarget(build, out _)
                || !TryResolveOrdinaryCallTarget(probe, out _) || !IsMailboxCall(effect)
                || !IsWildcard(skip) || !TryFoldSourceConstant(ignored, out _) || !TryFoldSourceConstant(fallback, out _)
                || !TryFoldSourceConstant(value, out var payload))
            {
                return null;
            }

            var constants = new List<(int Destination, Term Value)>();
            foreach (var argument in effect.Arguments.Skip(1))
            {
                if (!TryFoldSourceConstant(argument, out var constant))
                {
                    return null;
                }
                constants.Add((constants.Count + 1, constant));
            }

            var cells = new List<(int? Slot, Term? Constant)>();
            foreach (var item in list)
            {
                if (item is Expr.Variable variable && inputs.TryGetValue(variable.Name, out int source))
                {
                    cells.Add((source, null));
                }
                else if (TryFoldSourceConstant(item, out var literal))
                {
                    cells.Add((null, literal));
                }
                else
                {
                    return null;
                }
            }

            return new(
                match,
                convert,
                build,
                cells,
                checkedSlot,
                probe,
                atom,
                effect,
                constants,
                send,
                payload
            );
        }

        private void EmitTimedTransfer(
            TimedTransfer success,
            int held,
            int frame,
            BeamSourceLocation at
        )
        {
            int trim = frame - success.Width;
            SaveOutgoingX(0, success.SavedMessage);
            owner.instructions.WriteByte(RemoveMessage);
            ReloadOutgoingY(held, 0);
            foreach (var (source, destination) in success.Copies)
            {
                owner.MoveRegister(
                    YRegisterTag,
                    source,
                    YRegisterTag,
                    destination
                );
            }
            if (trim > 0)
            {
                EmitRangeTrim(trim, success.Width);
            }
            EmitBranchCall(success.Release, at);
            EmitSavedRecordField(success.SavedMessage - trim, 0, success.MessageArgument);
            owner.EmitOrderedTailMoves([], [], success.Restores);
            int entry = entries[(success.Target.Function, success.Width)];
            EmitTailLocal(owner.LocalCallTarget(success.Target.Function, success.Width, entry), success.Width, success.Width);
        }

        private void EmitExpiredTransfer(
            ExpiredTransfer timeout,
            int frame,
            int recipient,
            int[] killed,
            int mismatch,
            BeamSourceLocation previous
        )
        {
            int ready = Label();
            EmitOwnedRecordHeap(timeout.Cells.Count * ConsHeapWords, 0);
            for (int i = timeout.Cells.Count - 1; i >= 0; i--)
            {
                var (slot, constant) = timeout.Cells[i];
                EmitBranchCons(
                    () =>
                {
                    if (slot is int saved)
                    {
                        owner.Operand(YRegisterTag, saved);
                    }
                    else
                    {
                        owner.LiteralOperand(constant!);
                    }
                },
                    i == timeout.Cells.Count - 1 ? null : 0,
                    0
                );
            }

            int[] discarded = Enumerable.Range(0, frame)
                .Where(slot => slot != recipient && slot != timeout.CheckedSlot && !killed.Contains(slot)).ToArray();
            if (discarded.Length != 0)
            {
                owner.EmitSlotKills(discarded);
            }
            var at = EmitBranchCall(timeout.Build, previous);
            at = EmitBranchCall(timeout.Convert, at);
            owner.Op(ExactEqualTest, LabelTag, mismatch);
            owner.EmitTypedRegister(0, AtomTypeBits);
            owner.Operand(YRegisterTag, timeout.CheckedSlot);
            at = EmitBranchCall(timeout.Probe, at);
            owner.EmitAtomTest(0, timeout.Accepted.Name, ready);
            owner.EmitOrderedTailMoves([], timeout.Constants, [(0, timeout.CheckedSlot)]);
            if (timeout.CheckedSlot != recipient)
            {
                owner.EmitSlotKills([timeout.CheckedSlot]);
            }
            EmitBranchCall(timeout.Effect, at);
            Mark(ready);
            EmitSavedLiteralReply(
                timeout.Reply,
                timeout.Payload,
                recipient,
                frame,
                at
            );
        }

        private void EmitSavedLiteralReply(
            Expr.Binary send,
            Term payload,
            int recipient,
            int frame,
            BeamSourceLocation at
        )
        {
            owner.EmitConstant(payload, 1);
            ReloadOutgoingY(recipient, 0);
            EmitMailboxSend(send, at);
            owner.EmitFrameReturn(frame);
        }

        private bool TryEmitTimedTransfer(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || !owner.ReceiveOptimizationEnabled
                || owner.receiveScratchRegisters is not null || function.Arity is < 2 or >= FirstReservedXRegister
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: var parameters,
                        Body: Expr.Sequence
                        {
                            Items: [
                        Expr.Match
                            {
                                Pattern: Erlang.Pattern.Variable retained,
                                Value: Expr.Call { Arguments: [var initial] } make
                            },
                        Expr.Case
                            {
                                Value: Expr.Call prepare, Clauses: [
                                {
                                    Guard: null, Patterns: [Erlang.Pattern.Tuple
                                    {
                                        Items: [Erlang.Pattern.Literal { Value: Atom successTag }, Erlang.Pattern.Variable detail]
                                    }],
                                    Body: Expr.Sequence
                                    {
                                        Items: [
                                        Expr.Call
                                        {
                                            Arguments: [
                                            Expr.Tuple { Items: [Expr.Literal { Value: Atom operation }, Expr.Variable argument] },
                                            var options]
                                        } start,
                                        Expr.Receive
                                        {
                                            Clauses: [
                                                {
                                                    Guard: null, Patterns: [Erlang.Pattern.Tuple
                                                    {
                                                        Items: [Erlang.Pattern.Variable message, Erlang.Pattern.Literal { Value: Atom replyTag }]
                                                    }],
                                                    Body: Expr.Sequence { Items: [Expr.Call release, Expr.Call tail] }
                                                }],
                                            Timeout: Expr.Literal { Value: Integer delay },
                                            After: { } expired
                                        }]
                                    }
                                },
                                {
                                    Guard: null, Patterns: [Erlang.Pattern.Variable other],
                                    Body: Expr.Binary
                                    {
                                        Operator: ErlangOperators.Send, Left: Expr.Variable peer,
                                        Right: Expr.Tuple { Items: [Expr.Literal { Value: Atom wrapper }, Expr.Variable returned] }
                                    } failed
                                }]
                            }]
                        }
                    }] || parameters.Any(input => input is not Erlang.Pattern.Variable))
            {
                return false;
            }

            var variables = parameters.Cast<Erlang.Pattern.Variable>().ToArray();
            var names = new HashSet<string>(StringComparer.Ordinal);
            if (!BindOnce(names, variables) || !BindOnce(
                names,
                retained,
                detail,
                message,
                other
            )
                || !TryFoldSourceConstant(initial, out var seed) || !TryResolveOrdinaryCallTarget(make, out _)
                || !IsMailboxCall(start) || argument.Name != detail.Name || !TryFoldSourceConstant(options, out var constant)
                || !MatchesVariables(release.Arguments, retained) || returned.Name != other.Name
                || delay.Value.Sign <= 0 || delay.Value > uint.MaxValue || ReadUniqueTupleFallback(prepare, successTag) is not { } rejected)
            {
                return false;
            }

            int frame = function.Arity;
            var inputs = variables.Select((input, index) => (input.Name, Slot: frame - 1 - index))
                .ToDictionary(item => item.Name, item => item.Slot, StringComparer.Ordinal);
            if (!inputs.TryGetValue(peer.Name, out int recipient)
                || ReadTimedTransfer(
                    release,
                    tail,
                    message.Name,
                    inputs
                ) is not { } accepted
                || ReadExpiredTransfer(expired, inputs, peer.Name) is not { } timeout)
            {
                return false;
            }

            // The saved result reuses an argument slot at that argument's
            // last read. Count uses on both outgoing edges before choosing
            // the slot; the timeout path can still refer to earlier inputs.
            var live = new HashSet<int> { recipient, timeout.CheckedSlot };
            foreach (var cell in timeout.Cells)
            {
                if (cell.Slot is int slot)
                {
                    live.Add(slot);
                }
            }
            foreach (var variable in tail.Arguments.OfType<Expr.Variable>())
            {
                if (inputs.TryGetValue(variable.Name, out int slot))
                {
                    live.Add(slot);
                }
            }

            var loaded = new HashSet<int>();
            var before = new List<(int Source, int Destination)>();
            var after = new List<(int Source, int Destination)>();
            int exchange = -1;
            for (int i = 0; i < prepare.Arguments.Count; i++)
            {
                if (prepare.Arguments[i] is not Expr.Variable variable)
                {
                    return false;
                }
                if (variable.Name == retained.Name && exchange < 0)
                {
                    exchange = i;
                }
                else if (inputs.TryGetValue(variable.Name, out int slot) && loaded.Add(slot))
                {
                    (exchange < 0 ? before : after).Add((slot, i));
                }
                else
                {
                    return false;
                }
            }

            int[] dead = Enumerable.Range(0, frame).Where(slot => !live.Contains(slot)).ToArray();
            if (exchange <= 0 || dead.Length == 0 || dead.Any(slot => !loaded.Contains(slot))
                || !before.Any(move => move.Source == dead[^1]) || accepted.SavedMessage == dead[^1])
            {
                return false;
            }
            int held = dead[^1];
            int[] killed = dead[..^1];
            int fallback = Label();
            int mismatch = Label();
            int loop = Label();
            int retry = Label();
            int wait = Label();
            EmitFrameAllocation(frame, frame);
            for (int i = 0; i < frame; i++)
            {
                SaveOutgoingX(frame - 1 - i, i);
            }
            owner.EmitConstant(seed, 0);
            var at = EmitBranchCall(make, location);
            foreach (var (slot, destination) in before.OrderBy(move => move.Source))
            {
                ReloadOutgoingY(slot, destination == 0 ? exchange : destination);
            }
            SaveOutgoingX(0, held);
            foreach (var (slot, destination) in after.OrderBy(move => move.Source))
            {
                ReloadOutgoingY(slot, destination);
            }
            owner.Op(Swap, XRegisterTag, 0);
            owner.Operand(XRegisterTag, exchange);
            if (killed.Length != 0)
            {
                owner.EmitSlotKills(killed);
            }

            at = EmitBranchCall(prepare, at);
            EmitDetailRecordTest(
                0,
                2,
                successTag,
                fallback,
                TupleTypeBits
            );
            EmitOwnedRecordHeap(3, 1);
            owner.EmitTuplePart(0, 1, 0);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(operation);
            owner.Operand(XRegisterTag, 0);
            owner.EmitConstant(constant, 1);
            var previous = EmitBranchCall(start, at);
            Mark(loop);
            owner.Op(LoopReceive, LabelTag, wait);
            owner.Operand(XRegisterTag, 0);
            EmitTupleArityGuard(0, 2, retry);
            owner.EmitTuplePart(0, 1, 1);
            owner.EmitAtomTest(1, replyTag.Name, retry);
            EmitTimedTransfer(
                accepted,
                held,
                frame,
                previous
            );
            Mark(retry);
            owner.Op(LoopReceiveEnd, LabelTag, loop);
            EmitLiteralWaitTimeout(loop, wait, delay);
            EmitExpiredTransfer(
                timeout,
                frame,
                recipient,
                killed,
                mismatch,
                previous
            );
            Mark(fallback);
            EmitSavedLiteralReply(
                failed,
                Term.Tuple(wrapper, rejected),
                recipient,
                frame,
                at
            );
            EmitColumnMatchFailure(
                mismatch,
                timeout.Match,
                XRegisterTag,
                0
            );

            return true;
        }
    }
}
