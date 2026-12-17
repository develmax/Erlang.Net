using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // Destructure both proper list lengths before constructing a frame.
        // Keep X0 intact for case_clause, then retain only the head and the
        // final tagged value across the call that converts that head.
        private bool TryEmitCheckedListFields(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input],
                    Body: Expr.Case
                    {
                        Value: Expr.Variable source, Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Variable key, Erlang.Pattern.Variable value], Tail: null }],
                            Body: Expr.Sequence
                            {
                                Items: [
                                Expr.Match
                                {
                                    Pattern: Erlang.Pattern.Tuple
                                    {
                                        Items: [Erlang.Pattern.Literal { Value: Atom a },
                                    Erlang.Pattern.Variable extracted, ..]
                                    } tuple,
                                    Value: Expr.Call
                                    {
                                        Arguments: [Expr.Binary
                                        {
                                            Operator: ErlangOperators.Append,
                                            Left: Expr.Variable first, Right: var ending
                                        } join]
                                    } parse
                                } firstMatch,
                                Expr.Match
                                {
                                    Pattern: Erlang.Pattern.Tuple
                                    {
                                        Items: [Erlang.Pattern.Literal { Value: Atom b },
                                    Erlang.Pattern.Variable decoded]
                                    }, Value: var final
                                } secondMatch,
                                Expr.Tuple { Items: [var left, Expr.Variable right] }]
                            }
                        },
                        {
                            Guard: null, Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Variable single], Tail: null }],
                            Body: Expr.Tuple { Items: [var convert, var fallback] }
                        }]
                    } choice
                }]
                || source.Name != input.Name || !DistinctBindings(
                    input,
                    key,
                    value,
                    extracted,
                    decoded
                )
                || !DistinctBindings(input, single) || !tuple.Items.Skip(2).All(IsEffectWildcard)
                || value.Name != first.Name || !TryFoldSourceConstant(ending, out var suffix)
                || !TryResolveOrdinaryCallTarget(parse, out var module)
                || ReadProjectionChain(final, extracted.Name) is not { } chain
                || right.Name != decoded.Name || ReadProjectionChain(left, key.Name) is not { } longer
                || ReadProjectionChain(convert, single.Name) is not { } shorter
                || !TryFoldSourceConstant(fallback, out var terminal))
            {
                return false;
            }

            int one = Label();
            int secondFail = Label();
            int firstFail = Label();
            int bad = Label();
            owner.EmitNonemptyList(0, bad);
            owner.EmitListParts(
                0,
                XRegisterTag,
                1,
                XRegisterTag,
                2
            );
            owner.EmitNonemptyList(2, one);
            owner.EmitListParts(
                2,
                XRegisterTag,
                3,
                XRegisterTag,
                2
            );
            owner.EmitNilTest(XRegisterTag, 2, bad);
            EmitFrameAllocation(4, 2);
            EmitFrameInitialization(0, 1);
            SaveOutgoingX(1, 1);
            owner.EmitConstant(suffix, 1);
            owner.MoveToX0(XRegisterTag, 3);
            var at = location;
            owner.EmitArithmeticLine(join.SourceLine, ref at);
            EmitAppend();
            var checkedAt = EmitBranchCall(parse with { Module = module }, at);
            owner.EmitRecordTest(
                firstFail,
                XRegisterTag,
                0,
                a,
                tuple.Items.Count
            );
            owner.EmitTuplePart(0, 1, 0);
            var convertedAt = EmitProjectionChain(chain, checkedAt);
            SaveOutgoingX(0, 0);
            owner.EmitRecordTest(
                secondFail,
                XRegisterTag,
                0,
                b,
                2
            );
            ReloadOutgoingY(1, 0);
            EmitFrameInitialization(1, 2);
            EmitProjectionChain(longer, convertedAt);
            EmitOwnedRecordHeap(3, 1);
            EmitSavedRecordField(0, 1, 1);
            owner.EmitTagMatchTuple(0, (XRegisterTag, 0), (XRegisterTag, 1));
            owner.EmitFrameReturn(2);

            Mark(one);
            owner.EmitNilTest(XRegisterTag, 2, bad);
            EmitFrameAllocation(2, 0);
            owner.MoveToX0(XRegisterTag, 1);
            var end = EmitProjectionChain(shorter);
            EmitOwnedRecordHeap(3, 1);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(terminal);
            owner.EmitFrameReturn(0);
            EmitTaggedCallMatchFailure(
                secondMatch,
                secondFail,
                convertedAt,
                end,
                forceLine: true
            );
            EmitTaggedCallMatchFailure(
                firstMatch,
                firstFail,
                checkedAt,
                convertedAt,
                forceLine: true
            );
            Mark(bad);
            EmitCaseEnd(CaseSourceLocation(choice));

            return true;
        }
    }
}
