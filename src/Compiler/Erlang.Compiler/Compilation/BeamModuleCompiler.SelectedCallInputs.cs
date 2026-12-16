using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // Two alternatives share their producer, but each projection
        // still runs. Keep the first result in the retired source slot.
        private bool TryEmitSelectedCallInputs(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: [], Body: Expr.Sequence
                        {
                            Items: [
                        Expr.Match { Pattern: Erlang.Pattern.Variable source, Value: Expr.Call producer },
                        Expr.Match { Pattern: Erlang.Pattern.Variable left, Value: var first },
                        Expr.Match { Pattern: Erlang.Pattern.Variable right, Value: var second },
                        Expr.Match { Pattern: Erlang.Pattern.Variable module, Value: Expr.Call resolve },
                        Expr.Match { Pattern: Erlang.Pattern.Variable selected, Value: Expr.Case { Value: Expr.Call test } choice },
                        Expr.Case
                            {
                                Value: Expr.Call check, Clauses: [
                                {
                                    Patterns: [Erlang.Pattern.Literal accepted], Guard: null,
                                    Body: Expr.Sequence
                                    {
                                        Items: [
                                    Expr.Call
                                        {
                                            Arguments: [Expr.Variable target, Expr.Literal { Value: Atom method },
                                        Expr.List { Items: [], Tail: null }]
                                        } apply,
                                    var success]
                                    }
                                },
                                { Patterns: [Erlang.Pattern.Variable fallback], Guard: null, Body: var failed }]
                            }]
                        }
                    }]
                || !DistinctBindings(
                    source,
                    left,
                    right,
                    module,
                    selected
                )
                || !IsWildcard(fallback) || module.Name != target.Name || !IsApplyBif(apply)
                || !TryFoldSourceConstant(success, out var normal) || !TryFoldSourceConstant(failed, out var error)
                || !ReadBooleanBranches(choice, out var yes, out var no)
                || yes is not Expr.Variable positive || no is not Expr.Variable negative
                || positive.Name != left.Name || negative.Name != right.Name
                || !MatchesVariables(test.Arguments, left) || !MatchesVariables(check.Arguments, selected)
                || !BindColumnCall(ref test) || !BindColumnCall(ref check)
                || ReadEntryCall(producer, []) is not { } start
                || ReadResolvedCallback(resolve) is not { } callback
                || ReadProjection(first, source) is not { } a || ReadProjection(second, source) is not { } b)
            {
                return false;
            }

            const int frame = 3;
            const int kept = 2;
            const int alternative = 1;
            const int receiver = 0;
            int takeFirst = Label();
            int takeSecond = Label();
            int join = Label();
            int reject = Label();
            int invalid = Label();
            EmitFrameAllocation(0, frame);
            EmitFrameInitialization(0, frame);
            EmitEntryCall(start);
            SaveOutgoingX(0, kept);
            var at = CallLocation(start.Call, location);
            Project(a);
            owner.Op(Swap, YRegisterTag, kept);
            owner.Operand(XRegisterTag, 0);
            Project(b);
            SaveOutgoingX(0, alternative);
            EmitEntryCall(callback, at);
            SaveOutgoingX(0, receiver);
            ReloadOutgoingY(kept, 0);
            at = EmitBranchCall(test, CallLocation(callback.Call, at));
            EmitAtomMatrixSelection(0, invalid,
                [(Term.A(ErlangBooleanAtoms.False), takeSecond), (Term.A(ErlangBooleanAtoms.True), takeFirst)]);
            Mark(takeFirst);
            ReloadOutgoingY(kept, 0);
            JumpTo(join);
            Mark(takeSecond);
            ReloadOutgoingY(alternative, 0);
            Mark(join);
            owner.EmitSlotKills([alternative, kept]);
            at = EmitBranchCall(check, at);
            EmitColumnComparison(0, accepted.Value, reject);
            owner.EmitConstant(method, 1);
            ReloadOutgoingY(receiver, 0);
            EmitRangeTrim(frame, 0);
            owner.EmitCallLine(apply, at);
            owner.Op(DynamicApply, BeamWire.UnsignedTag, 0);
            owner.EmitConstant(normal, 0);
            owner.EmitFrameReturn();
            Mark(reject);
            owner.EmitConstant(error, 0);
            owner.EmitFrameReturn(frame);
            EmitBinaryCaseFailure(choice, invalid, 0);

            return true;

            EntryCall? ReadResolvedCallback(Expr.Call call)
            {
                if (call is { Function: AutoImportNames.ListToExistingAtom, Arguments: [var name] }
                    && owner.ResolvesErlangBif(call) && TryFoldSourceConstant(name, out var value))
                {
                    return new EntryCall(
                        call,
                        ErlangModuleNames.Module,
                        [],
                        [(0, value)]
                    );
                }

                return ReadEntryCall(call, []);
            }

            void Project((Expr.Call Inner, Expr.Call Outer, Term Tail) plan)
            {
                at = EmitBranchCall(plan.Inner, at);
                EmitOwnedRecordHeap(ConsHeapWords, 1);
                owner.Op(PutList, XRegisterTag, 0);
                owner.LiteralOperand(plan.Tail);
                owner.Operand(XRegisterTag, 0);
                at = EmitBranchCall(plan.Outer, at);
            }

            (Expr.Call Inner, Expr.Call Outer, Term Tail)? ReadProjection(Expr value, Erlang.Pattern.Variable input)
            {
                if (value is not Expr.Call { Arguments: [Expr.List { Items: [Expr.Call inner, ..], Tail: null } list] } outer
                    || !MatchesVariables(inner.Arguments, input)
                    || !BindColumnCall(ref inner) || !BindColumnCall(ref outer)
                    || !TryFoldSourceConstant(new Expr.List(list.Items.Skip(1).ToArray(), null), out var tail))
                {
                    return null;
                }

                return (inner, outer, tail);
            }
        }
    }
}
