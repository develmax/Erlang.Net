using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // A recursive key carried unchanged through every back-edge and
        // supplied by identical closed seeds can be tested as a tuple tag.
        // Keep the original signature, including its function_clause path.
        private bool TryEmitInvariantPairSearch(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || !CanUseEntryTypeFacts()
                || function.Clauses is not [
                { Guard: null, Patterns: [var nil, var absent, Erlang.Pattern.Variable fallback], Body: Expr.Variable empty },
                {
                    Guard: null, Patterns: [
                        Erlang.Pattern.List
                    {
                        Items: [Erlang.Pattern.Tuple
                        {
                            Items: [
                            Erlang.Pattern.Variable compared, Erlang.Pattern.Variable payload]
                        }],
                        Tail: Erlang.Pattern.Variable unused
                    },
                        Erlang.Pattern.Variable key, Erlang.Pattern.Variable ignored], Body: Expr.Variable returned
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.List
                    {
                        Items: [Erlang.Pattern.Variable skipped],
                        Tail: Erlang.Pattern.Variable tail
                    }, Erlang.Pattern.Variable forwarded, Erlang.Pattern.Variable retained],
                    Body: Expr.Call recur
                }]
                || !IsEmptyListPattern(nil) || IsWildcard(fallback) || !IndependentVariables([absent, fallback])
                || empty.Name != fallback.Name || compared.Name != key.Name || payload.Name != returned.Name
                || !DistinctBindings(key, payload) || !IndependentVariables([unused, ignored], key, payload)
                || !DistinctBindings(tail, forwarded, retained) || !IndependentVariables(
                    [skipped],
                    tail,
                    forwarded,
                    retained
                )
                || !HasOrdinaryClosedTryTarget(recur) || recur.Function != function.Name
                || !MatchesVariables(
                    recur.Arguments,
                    tail,
                    forwarded,
                    retained
                )
                || ReadClosedArgumentAtom(function, 1) is not { } tag)
            {
                return false;
            }

            int skip = Label();
            int done = Label();
            owner.EmitNonemptyList(0, done);
            owner.EmitListParts(
                0,
                XRegisterTag,
                function.Arity,
                XRegisterTag,
                0
            );
            EmitDetailRecordTest(
                function.Arity,
                2,
                tag,
                skip
            );
            owner.EmitTuplePart(function.Arity, 1, 0);
            owner.instructions.WriteByte(Return);
            Mark(skip);
            EmitPreparedTail(recur, location);
            Mark(done);
            owner.EmitNilTest(XRegisterTag, 0, failure);
            owner.MoveToX0(XRegisterTag, 2);
            owner.instructions.WriteByte(Return);

            return true;
        }

        // The non-tuple alternative cannot match a failed nested pair. Test
        // the bound key before reusing the selector, then move the surviving
        // payload into the dying input slot to compact the frame.
        private bool TryEmitCheckedPairEffect(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure
                || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input,
                    Erlang.Pattern.Variable expected], Body: Expr.Case
                    {
                        Value: Expr.Call read, Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple
                            {
                                Items: [
                            Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Tuple
                                {
                                    Items: [
                                Erlang.Pattern.Variable key, Erlang.Pattern.Variable result]
                                }]
                            }],
                            Body: Expr.Sequence
                            {
                                Items: [Expr.Match
                                {
                                    Pattern: Erlang.Pattern.Literal accepted,
                                    Value: Expr.Call effect
                                } check, Expr.Variable returned]
                            }
                        },
                        { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom absent }], Body: var empty }
                    ]
                    } decision
                }]
                || !DistinctBindings(input, expected, result) || key.Name != expected.Name || returned.Name != result.Name
                || !MatchesVariables(read.Arguments, input) || !MatchesVariables(effect.Arguments, input)
                || !TryResolveOrdinaryCallTarget(read, out var query) || !TryResolveOrdinaryCallTarget(effect, out var update)
                || !TryFoldSourceConstant(empty, out var fallback))
            {
                return false;
            }

            int type = ReadAtomEntryType(function, 1);
            int scalar = Label();
            int failed = Label();
            int invalid = Label();
            EmitFrameAllocation(function.Arity, 3);
            EmitFrameInitialization(0, 1);
            SaveOutgoingX(1, 1);
            SaveOutgoingX(0, 2);
            var at = EmitBranchCall(read with
            {
                Module = query
            }, location);
            owner.Op(IsTuple, LabelTag, scalar);
            owner.Operand(XRegisterTag, 0);
            EmitDetailRecordTest(
                0,
                2,
                tag,
                invalid,
                TupleTypeBits
            );
            owner.EmitTuplePart(0, 1, 1);
            EmitTupleShapeTest(
                XRegisterTag,
                1,
                2,
                invalid
            );
            owner.EmitTuplePart(1, 0, 2);
            owner.Op(GetTupleElement, XRegisterTag, 1);
            owner.Operand(BeamWire.UnsignedTag, 1);
            owner.Operand(YRegisterTag, 0);
            owner.Op(ExactEqualTest, LabelTag, invalid);
            owner.Operand(XRegisterTag, 2);
            if (type == AtomTypeBits)
            {
                owner.EmitTypedRegister(1, type, registerTag: YRegisterTag);
            }
            else
            {
                owner.Operand(YRegisterTag, 1);
            }
            ReloadOutgoingY(2, 0);
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                2
            );
            EmitRangeTrim(2, 1);
            var checkedAt = EmitBranchCall(effect with
            {
                Module = update
            }, at);
            EmitColumnComparison(0, accepted.Value, failed);
            ReloadOutgoingY(0, 0);
            owner.EmitFrameReturn(1);
            Mark(scalar);
            EmitColumnComparison(0, absent, invalid);
            owner.EmitConstant(fallback, 0);
            owner.EmitFrameReturn(3);
            EmitTaggedCallMatchFailure(
                check,
                failed,
                checkedAt,
                checkedAt
            );
            EmitBinaryCaseFailure(decision, invalid, 0);

            return true;
        }
    }
}
