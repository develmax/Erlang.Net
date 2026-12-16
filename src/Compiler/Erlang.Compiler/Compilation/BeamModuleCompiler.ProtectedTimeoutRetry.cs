using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitProtectedTimeoutRetry(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable previous, Erlang.Pattern.Variable context],
                    Body: Expr.Try
                    {
                        Body: Expr.Call protect, After: null, Clauses: [
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Variable next],
                                Body: Expr.Receive
                                {
                                    Timeout: Expr.RecordAccess { Value: Expr.Variable config } read, After: Expr.Call retry,
                                    Clauses: [{ Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom stop }], Body: var done },
                                    {
                                        Guard: null, Patterns: [Erlang.Pattern.Tuple
                                        {
                                            Items: [Erlang.Pattern.Literal { Value: Atom request },
                                            Erlang.Pattern.Variable recipient]
                                        }], Body: Expr.Sequence { Items: [Expr.Call report, Expr.Call resume] }
                                    },
                                    {
                                        Guard: null, Patterns: [Erlang.Pattern.Tuple
                                        {
                                            Items: [Erlang.Pattern.Literal { Value: Atom change },
                                            _, .., Erlang.Pattern.Variable replacement]
                                        } tuple], Body: Expr.Call restore
                                    }]
                                }
                            }],
                        Catches: [
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Tuple
                                {
                                    Items: [Erlang.Pattern.Literal { Value: Atom kind },
                                Erlang.Pattern.Literal { Value: Atom reason }, Erlang.Pattern.Variable trace]
                                }],
                                Body: Expr.Receive
                                {
                                    Timeout: Expr.Literal { Value: Integer zero },
                                    Clauses: [{ Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom signal }], Body: var result }],
                                    After: Expr.Call
                                    {
                                        Module: ErlangModuleNames.Module, Function: ErlangRaiseBifNames.Raise, DynamicRemote: false,
                                        Arguments: [Expr.Literal error, Expr.Literal why, Expr.Variable stack]
                                    } raise
                                }
                            }]
                    }
                }]
                || !DistinctBindings(
                    previous,
                    context,
                    next,
                    recipient
                ) || !DistinctBindings(previous, context, trace)
                || !DistinctBindings(
                    previous,
                    context,
                    next,
                    replacement
                ) || !IndependentVariables(
                    tuple.Items.Skip(1).SkipLast(1),
                    previous,
                    context,
                    next,
                    replacement
                )
                || !zero.Value.IsZero || !signal.Equals(stop) || !error.Value.Equals(kind) || !why.Value.Equals(reason) || stack.Name != trace.Name
                || !TryFoldSourceConstant(done, out var terminal) || !TryFoldSourceConstant(result, out var other) || !terminal.Equals(other)
                || read.SourceLine <= 0 || config.Name != context.Name || !MatchesVariables(protect.Arguments, previous, context)
                || !MatchesVariables(
                    report.Arguments,
                    recipient,
                    next,
                    previous,
                    context
                ) || !MatchesVariables(resume.Arguments, next, context)
                || !MatchesVariables(restore.Arguments, next, replacement) || !MatchesVariables(retry.Arguments, next, context)
                || new[] { protect, report, resume, restore, retry }.Any(call => !TryResolveOrdinaryCallTarget(call, out _)))
            {
                return false;
            }

            int scan = Label();
            int update = Label();
            int readRequest = Label();
            int atom = Label();
            int skip = Label();
            int wait = Label();
            int handler = Label();
            int again = Label();
            int complete = Label();
            int advance = Label();
            int timeout = Label();
            int propagate = Label();
            int bad = Label();
            EmitBranchFrame(2, 1, 1);
            owner.Op(TryEnter, YRegisterTag, 3);
            owner.Operand(LabelTag, handler);
            var at = EmitBranchCall(protect, location);
            SaveOutgoingX(0, 0);
            owner.Op(TryEnd, YRegisterTag, 3);
            owner.EmitRecordTest(
                bad,
                YRegisterTag,
                1,
                Term.A(read.Name),
                read.Arity
            );
            EmitSavedTupleField(
                YRegisterTag,
                1,
                read.Index,
                3
            );
            Mark(scan);
            owner.Op(LoopReceive, LabelTag, wait);
            owner.Operand(XRegisterTag, 0);
            owner.EmitTupleArityDispatch(skip, [(2, readRequest), (tuple.Items.Count, update)], typeFailure: atom);
            Mark(update);
            Accept(change);
            owner.EmitTuplePart(0, tuple.Items.Count - 1, 1);
            ReloadOutgoingY(0, 0);
            EmitRetiredBranch(restore, 4, at);
            Mark(readRequest);
            Accept(request);
            owner.EmitTuplePart(0, 1, 0);
            ReloadOutgoingY(0, 1);
            ReloadOutgoingY(1, 3);
            ReloadOutgoingY(2, 2);
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                3
            );
            owner.MoveRegister(
                YRegisterTag,
                1,
                YRegisterTag,
                2
            );
            EmitRangeTrim(2, 2);
            var reported = EmitBranchCall(report, at);
            ReloadOutgoingY(0, 1);
            ReloadOutgoingY(1, 0);
            EmitRetiredBranch(resume, 2, reported);
            Mark(atom);
            owner.Op(ExactNotEqualTest, LabelTag, complete);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(stop);
            Mark(skip);
            owner.Op(LoopReceiveEnd, LabelTag, scan);
            Mark(wait);
            owner.Op(WaitTimeout, LabelTag, scan);
            owner.Operand(YRegisterTag, 3);
            owner.instructions.WriteByte(ReceiveTimeout);
            ReloadOutgoingY(1, 1);
            ReloadOutgoingY(0, 0);
            EmitRetiredBranch(retry, 4, at);

            Mark(handler);
            EmitCaughtClass(3, kind, propagate);
            owner.EmitAtomTest(1, reason.Name, propagate);
            owner.MoveToX0(XRegisterTag, 2);
            owner.instructions.WriteByte(BuildStacktrace);
            SaveOutgoingX(0, 3);
            Mark(again);
            owner.Op(LoopReceive, LabelTag, timeout);
            owner.Operand(XRegisterTag, 0);
            owner.EmitAtomTest(0, signal.Name, advance);
            Mark(complete);
            owner.instructions.WriteByte(RemoveMessage);
            owner.EmitConstant(terminal, 0);
            owner.EmitFrameReturn(4);
            Mark(advance);
            owner.Op(LoopReceiveEnd, LabelTag, again);
            Mark(timeout);
            owner.instructions.WriteByte(ReceiveTimeout);
            owner.EmitConstant(reason, 1);
            ReloadOutgoingY(3, 2);
            owner.EmitConstant(kind, 0);
            owner.EmitCallLine(raise, location);
            owner.Op(TailExternalCallWithFrame, BeamWire.UnsignedTag, 3);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, raise.Function, 3));
            owner.Operand(BeamWire.UnsignedTag, 4);
            EmitPropagatedCatch(propagate);
            Mark(bad);
            owner.EmitLine(new(read.PreprocessorFile ?? location.File, read.SourceLine));
            owner.Op(BadRecord, YRegisterTag, 1);

            return true;

            void Accept(Atom tag)
            {
                owner.EmitTuplePart(0, 0, 1);
                owner.EmitAtomTest(1, tag.Name, skip);
                owner.instructions.WriteByte(RemoveMessage);
            }
        }
    }
}
