using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private Action? PlanExtendedTupleCall(Clause row, out int width)
        {
            width = 0;
            if (row is not
                {
                    Guard: null, Patterns: [Erlang.Pattern.Tuple shape],
                    Body: Expr.Call { Arguments: [Expr.Tuple { Items: [.., var added] } tuple] } call
                }
                || tuple.Items.Count != shape.Items.Count + 1 || shape.Items.Count < 1
                || shape.Items.Count >= FirstReservedXRegister - 1 || !IndependentVariables(shape.Items)
                || shape.Items.Any(IsWildcard) || !MatchesVariables(
                    tuple.Items.SkipLast(1).ToArray(),
                    shape.Items.Cast<Erlang.Pattern.Variable>().ToArray()
                )
                || !TryFoldSourceConstant(added, out var constant) || !TryResolveOrdinaryCallTarget(call, out _))
            {
                return null;
            }

            width = shape.Items.Count;

            return () =>
            {
                EmitOwnedRecordHeap(tuple.Items.Count + 1, 1);
                for (int i = 0; i < shape.Items.Count; i++)
                {
                    owner.EmitTuplePart(0, i, (i + 1) % shape.Items.Count);
                }
                owner.EmitTupleHeader(XRegisterTag, tuple.Items.Count, 0);
                for (int i = 0; i < shape.Items.Count; i++)
                {
                    owner.Operand(XRegisterTag, (i + 1) % shape.Items.Count);
                }
                owner.LiteralOperand(constant);
                EmitPreparedTail(call, location);
            };
        }

        // Monitoring creates a fresh reference. A receive marker is valid only
        // when the whole receive rejects messages lacking that exact reference.
        private Action? PlanCorrelatedTupleWait(Clause row, out int width)
        {
            width = 0;
            if (!owner.ReceiveOptimizationEnabled || row is not
                {
                    Guard: null, Patterns: [Erlang.Pattern.Tuple fields], Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable name, Value: Expr.Call { Arguments: [var prefix, ..] } build
                        },
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable target, Value: Expr.Call resolve
                        },
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable reference, Value: Expr.Call
                            {
                                Function: AutoImportNames.Monitor, Arguments: [Expr.Literal { Value: Atom kind }, Expr.Variable monitored]
                            } monitor
                        },
                        Expr.Match { Pattern: Erlang.Pattern.Variable saved, Value: Expr.Call effect },
                        Expr.Receive
                        {
                            Timeout: null, After: null, Clauses: [
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Tuple
                                {
                                    Items: [Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable correlated, ..] items
                                }], Body: Expr.Variable answer
                            }]
                        }]
                    }
                }
                || fields.Items.Count < 2 || fields.Items.Count >= FirstReservedXRegister - 1
                || !IndependentVariables(fields.Items) || fields.Items.Any(IsWildcard) || !items.Skip(2).All(IsWildcard)
                || !DistinctBindings([.. fields.Items.Cast<Erlang.Pattern.Variable>(), name, target, reference, saved])
                || monitored.Name != target.Name || correlated.Name != reference.Name || saved.Name != answer.Name
                || !MatchesVariables(resolve.Arguments, name) || !TryFoldSourceConstant(prefix, out var first)
                || !TryResolveOrdinaryCallTarget(build, out _) || !TryResolveOrdinaryCallTarget(resolve, out _)
                || !owner.ResolvesErlangBif(monitor) || !TryResolveOrdinaryCallTarget(effect, out _))
            {
                return null;
            }

            var parameters = fields.Items.Cast<Erlang.Pattern.Variable>().ToArray();
            if (!MatchesVariables(build.Arguments.Skip(1).ToArray(), parameters) || !MatchesVariables(effect.Arguments, parameters))
            {
                return null;
            }

            width = parameters.Length;

            return () =>
            {
                int refSlot = parameters.Length;
                int resultSlot = refSlot - 1;
                int frame = refSlot + 1;
                EmitFrameAllocation(1, frame);
                EmitFrameInitialization(0, 1);
                for (int i = 0; i < parameters.Length; i++)
                {
                    SaveRequestField(0, i, refSlot - i);
                }
                for (int i = parameters.Length; i > 0; i--)
                {
                    Load(frame - i, i);
                }
                owner.EmitConstant(first, 0);
                var at = EmitBranchCall(build, location);
                at = EmitBranchCall(resolve, at);
                owner.Op(ReceiveMarkerReserve, YRegisterTag, 0);
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    1
                );
                owner.EmitConstant(kind, 0);
                at = EmitBranchCall(monitor, at);
                owner.Op(ReceiveMarkerBind, YRegisterTag, 0);
                owner.Operand(XRegisterTag, 0);

                // The first argument and the new reference form a parallel
                // copy cycle. Break it with the first free outgoing X slot.
                // Keep the independent load between the two cycle moves.
                // beam_block checks adjacency before sorting stack loads.
                Load(refSlot, parameters.Length);
                for (int i = 1; i < parameters.Length - 1; i++)
                {
                    Load(refSlot - i, i);
                }
                SaveOutgoingX(0, refSlot);
                Load(1, parameters.Length - 1);
                EmitFrameInitialization(0, refSlot);
                owner.MoveToX0(XRegisterTag, parameters.Length);
                EmitBranchCall(effect, at);
                SaveOutgoingX(0, resultSlot);
                owner.Op(ReceiveMarkerUse, YRegisterTag, refSlot);

                int scan = Label();
                int retry = Label();
                int wait = Label();
                Mark(scan);
                owner.Op(LoopReceive, LabelTag, wait);
                owner.Operand(XRegisterTag, 0);
                EmitDetailRecordTest(
                    0,
                    items.Count,
                    tag,
                    retry
                );
                owner.EmitTuplePart(0, 1, 0);
                EmitReceiveCompare(
                    0,
                    refSlot,
                    retry,
                    true
                );
                owner.Op(ReceiveMarkerClear, YRegisterTag, refSlot);
                owner.instructions.WriteByte(RemoveMessage);
                Load(resultSlot);
                owner.EmitFrameReturn(frame);
                EmitWaitEdges(scan, retry, wait);
            };
        }

        private bool TryEmitTupleWaitAndLookup(FunctionDefinition function, int failure)
        {
            if (recursiveClosure is not null || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || owner.IsDeclaredNative((function.Name, function.Arity))
                || function.Clauses is not [var extend, var awaitReply,
                {
                    Patterns: [Erlang.Pattern.Variable input], Body: Expr.Case
                    {
                        Value: Expr.Call source, Clauses: [
                        { Guard: null, Patterns: [Erlang.Pattern.Tuple pair], Body: Expr.Sequence sequence },
                        { Guard: null, Patterns: [Erlang.Pattern.Variable original], Body: Expr.Variable returned }]
                    }
                } guarded]
                || !DistinctBindings(input, original) || returned.Name != original.Name
                || ReadConjunctiveEntryTests(guarded) is not { } tests || ReadSharedLookupSeries(
                    input,
                    source,
                    pair,
                    sequence.Items
                ) is not { } series
                || PlanExtendedTupleCall(extend, out int small) is not { } padding
                || PlanCorrelatedTupleWait(awaitReply, out int large) is not { } wait || small >= large)
            {
                return false;
            }

            int longer = Label();
            int shorter = Label();
            int last = Label();
            int rejected = Label();
            owner.EmitTupleArityDispatch(last, [(small, shorter), (large, longer)]);
            Mark(longer);
            wait();
            Mark(shorter);
            padding();

            Mark(last);
            foreach (var (opcode, inputRegister) in tests)
            {
                EmitProjectionTest(opcode, inputRegister, failure);
            }
            EmitSharedLookupSeries(series, rejected, false);
            Mark(rejected);
            owner.EmitFrameReturn(series.Steps.Count - 1);

            return true;
        }
    }
}
