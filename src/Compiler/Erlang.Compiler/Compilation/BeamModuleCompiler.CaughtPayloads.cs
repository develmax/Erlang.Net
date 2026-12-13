using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record FormattedThrow(
            Expr.Call Format,
            Term Text,
            Expr.Call Throw,
            Atom Tag
        );

        private FormattedThrow? ReadFormattedThrow(Clause arm, Erlang.Pattern.Variable argument, IReadOnlyList<Erlang.Pattern> parameters)
        {
            if (arm.Body is not Expr.Sequence
                {
                    Items: [
                    Expr.Match
                    {
                        Pattern: Erlang.Pattern.Variable bound, Value: Expr.Call
                        {
                            Arguments: [
                        Expr.Literal text, Expr.List { Tail: null, Items: [Expr.Variable payload] }]
                        } format
                    },
                    Expr.Call
                    {
                        Function: AutoImportNames.Throw, Arguments: [Expr.Tuple
                        {
                            Items: [
                        Expr.Literal { Value: Atom tag }, Expr.Variable result]
                        }]
                    } raise]
                }
                || IsWildcard(argument) || IsWildcard(bound) || !IndependentVariables(parameters, argument, bound)
                || payload.Name != argument.Name || result.Name != bound.Name
                || !TryResolveOrdinaryCallTarget(format, out _) || !owner.ResolvesErlangBif(raise)
                || ReadStackFreeThrow(raise) is not null)
            {
                return null;
            }

            return new(
                format,
                text.Value,
                raise,
                tag
            );
        }

        private bool TryEmitCaughtPayloadDispatch(FunctionDefinition function)
        {
            if (recursiveClosure is not null || function.Clauses is not [{ Guard: null, Patterns: var parameters } clause]
                || !IndependentVariables(parameters) || ReadEntryCaughtApply(clause) is not { Survivors.Count: 0 } plan
                || plan.Decision.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Tuple
                    {
                        Items: [
                        Erlang.Pattern.Literal { Value: Atom success }, Erlang.Pattern.Variable answer]
                    }], Body: Expr.Variable returned
                },
                    .., { Guard: null, Patterns: [Erlang.Pattern.Variable other] } fallback]
                || IsWildcard(answer) || returned.Name != answer.Name || !IndependentVariables(parameters, answer)
                || ReadFormattedThrow(fallback, other, parameters) is not { } last)
            {
                return false;
            }

            var arms = new SortedDictionary<Atom, FormattedThrow?>(Comparer<Atom>.Create(CompareAtoms)) { [success] = null };
            foreach (var arm in plan.Decision.Clauses.Skip(1).SkipLast(1))
            {
                if (arm is not
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Tuple
                        {
                            Items: [
                        Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable value]
                        }]
                    }
                    || ReadFormattedThrow(arm, value, parameters) is not { } error || !arms.TryAdd(tag, error))
                {
                    return false;
                }
            }

            if (arms.Count < 2)
            {
                return false;
            }

            int handler = Label();
            var tags = arms.Keys.Reverse().Select(tag => (Tag: tag, Label: Label())).ToArray();
            int reject = Label();
            EmitFrameAllocation(parameters.Count, 1);
            EnterCatch(0, handler);
            owner.EmitOrderedTailMoves(plan.Moves, plan.Constants);
            owner.EmitCallLine(plan.Call, location);
            owner.Op(DynamicApply, BeamWire.UnsignedTag, plan.Arity);
            EndCatch(0, handler);
            EmitTupleArityGuard(0, 2, reject);
            EmitRegisterCaseTagSelection(tags.Reverse().ToArray(), reject, payloadRegister: 2);
            foreach (var (tag, label) in tags)
            {
                Mark(label);
                if (arms[tag] is { } error)
                {
                    EmitFailure(error, 2);
                }
                else
                {
                    owner.MoveToX0(XRegisterTag, 2);
                    owner.EmitFrameReturn(1);
                }
            }
            Mark(reject);
            EmitFailure(last, 0);

            return true;

            void EmitFailure(FormattedThrow error, int input)
            {
                EmitOwnedRecordHeap(ConsHeapWords, input + 1);
                EmitBranchCons(() => owner.Operand(XRegisterTag, input), null, 1);
                owner.EmitConstant(error.Text, 0);
                var at = EmitBranchCall(error.Format, CallLocation(plan.Call, location));
                EmitOwnedRecordHeap(3, 1);
                EmitLookupTag(error.Tag, 0);
                EmitBranchTail(error.Throw, 1, at);
            }
        }
    }
}
