using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    // These projections have one local producer. The match table proves
    // the tag from the width and consumes the union on the failure edge.
    private readonly HashSet<int> widthSelectedClosures = [];

    private sealed partial class GeneralEmitter
    {
        private bool TryEmitCapturedSeedTransfer(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || owner.IsDeclaredNative((function.Name, function.Arity)) || function.Clauses is not [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Variable list, Erlang.Pattern.Variable unused, Erlang.Pattern.Variable context],
                        Body: Expr.Call { Arguments: [Expr.Fun { SelfName: null } callback, var seed, Expr.Variable source] } dispatch
                    }]
                || !DistinctBindings(list, context) || !IndependentVariables([unused], list, context) || source.Name != list.Name
                || !TryFoldSourceConstant(seed, out var value) || !TryResolveOrdinaryCallTarget(dispatch, out _))
                return false;

            var names = function.Clauses[0].Patterns.Cast<Erlang.Pattern.Variable>().Where(name => !IsWildcard(name));
            var available = names.ToDictionary(name => name.Name, _ => (Term)Nil.Value, StringComparer.Ordinal);
            if (ClosureCaptures.Capture(callback, available).Keys.ToArray() is not [var capture] || capture != context.Name)
                return false;

            owner.EmitClosureAllocation(1, 3, 1);
            EmitGeneralClosure(
                callback,
                heapChecked: true,
                destination: 1,
                captureRegisters: new Dictionary<string, int> { [capture] = 2 }
            );
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                2
            );
            owner.MoveToX0(XRegisterTag, 1);
            owner.EmitConstant(value, 1);
            EmitPreparedTail(dispatch, location);

            return true;
        }

        // Width alone implies the tag only when every normal return of this
        // width carries the same literal. Unknown values force a tagged test.
        private bool IsTagImpliedByWidth(Expr.Call call, int width, Atom tag)
        {
            if (call.Module is not null || call.DynamicRemote || !localFunctions.TryGetValue((call.Function, call.Arguments.Count), out var target)
                || owner.IsDeclaredNative((target.Name, target.Arity)))
                return false;

            return target.Clauses.All(row => Terminal(row.Body));

            bool Terminal(Expr expression) => expression switch
            {
                Expr.Sequence { Items.Count: > 0 } sequence => Terminal(sequence.Items[^1]),
                Expr.Block block => Terminal(block.Body),
                Expr.Case selection => selection.Clauses.All(row => Terminal(row.Body)),
                Expr.If selection => selection.Clauses.All(row => Terminal(row.Body)),
                Expr.Tuple tuple => tuple.Items.Count != width || tuple.Items[0] is Expr.Literal literal && literal.Value.Equals(tag),
                Expr.Literal scalar => scalar.Value is not TupleTerm,
                _ => false
            };
        }

        private bool TryEmitCarriedTupleProjection(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not { SelfName: null, CaptureCount: 1, GuardFailure: not null }
                || owner.receiveScratchRegisters is not null || function.IsInlineFailure || function.Clauses is not [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable left, Erlang.Pattern.Variable right] },
                        Erlang.Pattern.Variable state, Erlang.Pattern.Variable capture],
                        Body: Expr.Case
                        {
                            Value: Expr.Variable selector, Clauses: [
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Literal expected], Body: Expr.Case
                                {
                                    Value: Expr.Call check, Clauses: [
                                    {
                                        Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom tag }, ..] } fields],
                                        Body: Expr.Tuple { Items: [Expr.Tuple { Items: [Expr.Tuple original, Expr.Tuple payload] }, var next] }
                                    },
                                    { Guard: null, Patterns: [Erlang.Pattern.Variable rejected], Body: var failure }]
                                }
                            },
                            { Guard: null, Patterns: [Erlang.Pattern.Variable stopped], Body: var other }]
                        }
                    }]
                || !DistinctBindings(
                    left,
                    right,
                    state,
                    capture
                ) || selector.Name != state.Name || !MatchesVariables(
                    check.Arguments,
                    left,
                    right,
                    capture
                )
                || !TryResolveOrdinaryCallTarget(check, out _) || !MatchesVariables(original.Items, left, right)
                || !IndependentVariables(
                    [rejected],
                    left,
                    right,
                    state,
                    capture
                ) || !IndependentVariables(
                    [stopped],
                    left,
                    right,
                    state,
                    capture
                )
                || fields.Items.Count < 2 || fields.Items.Count >= FirstReservedXRegister
                || !IndependentVariables(
                    fields.Items.Skip(1),
                    left,
                    right,
                    state,
                    capture
                ) || fields.Items.Skip(1).Any(IsWildcard)
                || !MatchesVariables(payload.Items, fields.Items.Skip(1).Cast<Erlang.Pattern.Variable>().ToArray())
                || !TryFoldSourceConstant(next, out var accepted) || !TryFoldSourceConstant(failure, out var bad)
                || !TryFoldSourceConstant(other, out var stop))
                return false;

            int width = fields.Items.Count;
            bool implied = IsTagImpliedByWidth(check, width, tag);
            if (implied)
            {
                owner.widthSelectedClosures.Add(owner.nextLabel - 1);
            }

            int miss = Label();
            int inactive = Label();
            int invalid = Label();
            EmitTupleArityGuard(0, 2, invalid);
            owner.Op(ExactEqualTest, LabelTag, inactive);
            owner.Operand(XRegisterTag, 1);
            owner.LiteralOperand(expected.Value);
            EmitFrameAllocation(3, 1);
            SaveOutgoingX(0, 0);
            owner.EmitTuplePart(0, 0, 0);
            owner.EmitTuplePart(
                0,
                1,
                1,
                YRegisterTag
            );
            EmitBranchCall(check, location);
            if (implied)
                EmitTupleArityGuard(0, width, miss);
            else
                EmitDetailRecordTest(
                    0,
                    width,
                    tag,
                    miss
                );

            EmitOwnedRecordHeap(width + 6, 1);
            for (int i = 1; i < width; i++)
                owner.EmitTuplePart(0, i, i % (width - 1));

            owner.EmitTupleHeader(XRegisterTag, width - 1);
            for (int i = 1; i < width; i++)
                owner.Operand(XRegisterTag, i % (width - 1));

            owner.EmitTagMatchTuple(0, (YRegisterTag, 0), (XRegisterTag, 0));
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(accepted);
            owner.EmitFrameReturn(1);
            Mark(miss);
            owner.EmitConstant(bad, 0);
            owner.EmitFrameReturn(1);
            Mark(inactive);
            owner.EmitConstant(stop, 0);
            owner.instructions.WriteByte(Return);
            Mark(invalid);
            EmitClosureFailureCall(2);

            return true;
        }
    }
}
