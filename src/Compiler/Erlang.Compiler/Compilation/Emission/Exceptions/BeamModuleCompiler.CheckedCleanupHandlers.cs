using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // try ... catch ... after has two independent handler lifetimes.
        // Every recovery arm here is a verified non-returning unary BIF.
        // Only the arm using the stack allocates a concrete stack trace.
        private bool TryEmitCheckedCleanupHandlers(FunctionDefinition function)
        {
            if (recursiveClosure is not null || owner.ModuleOptimizationDisabled || function.IsInlineFailure
                || owner.IsDeclaredNative((function.Name, function.Arity)) || function.Arity == 0 || function.Arity >= FirstReservedXRegister
                || function.Clauses is not [
                {
                    Guard: null, Body: Expr.Sequence
                    {
                        Items: [
                                Expr.Match { Pattern: Erlang.Pattern.Literal enterKey, Value: Expr.Call enter } start,
                                Expr.Try
                        {
                            Clauses: [], Catches.Count: 3,
                            After: Expr.Match { Pattern: Erlang.Pattern.Literal leaveKey, Value: Expr.Call leave } end
                        } attempt]
                    }
                } row]
                || row.Patterns.Any(p => p is not Erlang.Pattern.Variable)
                || !DistinctBindings(row.Patterns.Cast<Erlang.Pattern.Variable>().ToArray())
                || enterKey.Value is not (Atom or Integer) || leaveKey.Value is not (Atom or Integer)
                || ReadEntryCall(enter, []) is not { } setup || ReadEntryCall(leave, []) is not { } cleanup)
            {
                return false;
            }

            var parameterNames = row.Patterns.Cast<Erlang.Pattern.Variable>().Select(v => v.Name).ToArray();
            var args = new List<Expr>();
            Expr.Call? direct = null;
            if (attempt.Body is Expr.Apply apply)
            {
                args.AddRange(apply.Arguments);
                args.Add(apply.Function);
            }
            else if (attempt.Body is Expr.Call action && BindColumnCall(ref action))
            {
                args.AddRange(action.Arguments);
                direct = action;
            }
            else
            {
                return false;
            }

            int arity = function.Arity;
            var reads = new List<(int Destination, int Source)>();
            foreach (var arg in args)
            {
                int index = arg is Expr.Variable value ? Array.IndexOf(parameterNames, value.Name) : -1;
                if (index < 0)
                {
                    return false;
                }

                reads.Add((reads.Count, arity - 1 - index));
            }

            if (reads.Count != arity || reads.Select(read => read.Source).Distinct().Count() != arity)
            {
                return false;
            }

            var classes = new HashSet<Atom>();
            var ordinary = new SortedDictionary<Atom, Expr.Call>(AtomDispatchOrder);
            Expr.Call? traced = null;
            foreach (var arm in attempt.Catches)
            {
                if (arm is not
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Tuple
                        {
                            Items: [Erlang.Pattern.Literal { Value: Atom kind }, Erlang.Pattern.Variable reason,
                                Erlang.Pattern.Variable stack]
                        }],
                        Body: Expr.Call
                        {
                            Function: AutoImportNames.Exit or AutoImportNames.Throw or AutoImportNames.Error,
                            Arguments: [var argument]
                        } transfer
                    }
                    || kind.Name is not (ErlangExceptionClasses.Error or ErlangExceptionClasses.Exit or ErlangExceptionClasses.Throw)
                    || !classes.Add(kind) || !owner.ResolvesErlangBif(transfer) || IsWildcard(reason)
                    || !IndependentVariables([reason, stack], row.Patterns.Cast<Erlang.Pattern.Variable>().ToArray()))
                {
                    return false;
                }

                var raise = transfer with
                {
                    Module = ErlangModuleNames.Module
                };
                if (argument is Expr.Variable unwrapped && unwrapped.Name == reason.Name)
                {
                    ordinary.Add(kind, raise);
                }
                else if (traced is null && !IsWildcard(stack) && argument is Expr.Tuple pair
                    && MatchesVariables(pair.Items, reason, stack))
                {
                    traced = raise;
                }
                else
                {
                    return false;
                }
            }

            if (traced is null)
            {
                return false;
            }

            int inner = arity;
            int outer = inner + 1;
            int frame = outer + 1;
            int recover = Label();
            var alternatives = ordinary.Select(pair => (pair.Key, pair.Value, Entry: Label())).ToArray();
            int buildTrace = Label();
            int unwind = Label();
            int invalidReturn = Label();
            int invalidUnwind = Label();
            int invalidEntry = Label();

            EmitFrameAllocation(arity, frame);
            EmitFrameInitialization(inner, frame);
            for (int slot = 0; slot < arity; slot++)
            {
                SaveOutgoingX(arity - slot - 1, slot);
            }

            EmitEntryCall(setup);
            EmitColumnComparison(0, enterKey.Value, invalidEntry);
            owner.Op(TryEnter, YRegisterTag, outer);
            owner.Operand(LabelTag, unwind);
            owner.Op(TryEnter, YRegisterTag, inner);
            owner.Operand(LabelTag, recover);
            owner.EmitOrderedTailMoves(
                [],
                [],
                reads,
                Enumerable.Range(0, arity).ToArray()
            );
            if (direct is null)
            {
                EmitFunctionValueCallOpcode((Expr.Apply)attempt.Body);
            }
            else
            {
                EmitBranchCall(direct, CallLocation(enter, location));
            }

            // The first input's vacated home now spans the cleanup call.
            int saved = arity - 1;
            SaveOutgoingX(0, saved);
            owner.Op(TryEnd, YRegisterTag, inner);
            owner.Op(TryEnd, YRegisterTag, outer);
            EmitEntryCall(cleanup);
            EmitColumnComparison(0, leaveKey.Value, invalidReturn);
            ReloadOutgoingY(saved, 0);
            owner.EmitFrameReturn(frame);

            Mark(recover);
            owner.Op(TryCase, YRegisterTag, inner);
            SaveOutgoingX(1, inner);
            EmitAtomMatrixSelection(
                0,
                buildTrace,
                alternatives.Select(arm => (arm.Key, arm.Entry)),
                AtomTypeBits
            );
            foreach (var arm in alternatives.Reverse())
            {
                Mark(arm.Entry);
                owner.MoveToX0(XRegisterTag, 1);
                EmitBranchCall(arm.Value, location);
                JumpTo(unwind);
            }

            Mark(buildTrace);
            owner.MoveToX0(XRegisterTag, 2);
            owner.instructions.WriteByte(BuildStacktrace);
            EmitOwnedRecordHeap(3, 1);
            owner.EmitTagMatchTuple(0, (YRegisterTag, inner), (XRegisterTag, 0));
            EmitBranchCall(traced, location);

            // Resume with the raw trace from the handler's own exception.
            // A mismatching or raising cleanup supersedes that failure.
            Mark(unwind);
            owner.Op(TryCase, YRegisterTag, outer);
            SaveOutgoingX(1, inner);
            SaveOutgoingX(2, outer);
            EmitEntryCall(cleanup);
            EmitColumnComparison(0, leaveKey.Value, invalidUnwind);
            owner.Op(Raise, YRegisterTag, outer);
            owner.Operand(YRegisterTag, inner);

            var cleanupMatch = end with
            {
                SourceLine = attempt.SourceLine,
                PreprocessorFile = attempt.PreprocessorFile
            };
            EmitColumnMatchFailure(
                invalidReturn,
                cleanupMatch,
                XRegisterTag,
                0
            );
            EmitColumnMatchFailure(
                invalidUnwind,
                cleanupMatch,
                XRegisterTag,
                0
            );
            EmitColumnMatchFailure(
                invalidEntry,
                start,
                XRegisterTag,
                0
            );

            return true;
        }
    }
}
