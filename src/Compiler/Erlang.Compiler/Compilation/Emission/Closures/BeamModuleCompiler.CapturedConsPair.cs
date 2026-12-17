using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // The suffix of the inner cons can be any term. Preserve the
        // converted head and suffix independently across the recursive
        // call, then reserve both cons cells together on the return edge.
        private bool TryEmitCapturedConsPair(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure
                || function.Clauses is not [
                {
                    Guard: null,
                    Patterns: [
                            Erlang.Pattern.List { Items: [Erlang.Pattern.Variable item], Tail: Erlang.Pattern.Variable tail },
                            Erlang.Pattern.Variable table, Erlang.Pattern.Variable capture],
                    Body: Expr.List
                    {
                        Items: [Expr.List
                        {
                            Items: [Expr.Call head],
                            Tail: Expr.Call
                            {
                                Arguments: [
                                        Expr.Binary
                                {
                                    Operator: ErlangOperators.Plus or ErlangOperators.Minus or ErlangOperators.Multiply,
                                    Left: Expr.Variable cursor, Right: Expr.Literal { Value: Integer amount }
                                } index, Expr.Variable lookup]
                            } suffix
                        }],
                        Tail: Expr.Call recursion
                    }
                },
                {
                    Guard: null, Patterns: [var stop, var unused, var ignore],
                    Body: Expr.Literal { Value: Nil }
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable bad, var other, var extra],
                    Body: Expr.Call
                    {
                        Module: ErlangModuleNames.Module, Function: AutoImportNames.Error, DynamicRemote: false,
                        Arguments: [Expr.Tuple
                        {
                            Items: [
                                Expr.Literal { Value: Atom { Name: ErlangErrorReasons.BadGenerator } }, Expr.Variable rejected]
                        }]
                    } error
                }]
                || !DistinctBindings(
                    item,
                    tail,
                    table,
                    capture
                ) || !IsEmptyListPattern(stop)
                || !IsEffectWildcard(unused) || !IsEffectWildcard(ignore) || !IsEffectWildcard(other) || !IsEffectWildcard(extra)
                || IsWildcard(bad) || rejected.Name != bad.Name
                || !IsThreadEdge(recursion, function) || !MatchesVariables(
                    recursion.Arguments,
                    tail,
                    table,
                    capture
                )
                || !MatchesVariables(head.Arguments, capture) || lookup.Name != table.Name || cursor.Name != item.Name
                || !TryResolveOrdinaryCallTarget(head, out _) || !TryResolveOrdinaryCallTarget(suffix, out _))
            {
                return false;
            }

            int done = Label();
            owner.EmitNonemptyList(0, done);
            EmitFrameAllocation(3, 4);
            SaveOutgoingX(2, 2);
            SaveOutgoingX(1, 3);
            owner.EmitListParts(
                0,
                YRegisterTag,
                1,
                YRegisterTag,
                0
            );
            owner.MoveToX0(XRegisterTag, 2);
            var at = EmitBranchCall(head, location);

            // X0 stays live through arithmetic. Reuse the item slot only
            // once the last potentially failing arithmetic use has finished.
            owner.EmitArithmeticLine(index.SourceLine, ref at);
            owner.Op(GcBifTwo, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 1);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, index.Operator, 2));
            owner.Operand(YRegisterTag, 1);
            owner.LiteralOperand(amount);
            owner.Operand(XRegisterTag, 1);
            SaveOutgoingX(0, 1);
            ReloadOutgoingY(3, 2);
            owner.MoveToX0(XRegisterTag, 1);
            owner.MoveRegister(
                XRegisterTag,
                2,
                XRegisterTag,
                1
            );
            at = EmitBranchCall(suffix, at);

            ReloadOutgoingY(0, 3);
            ReloadOutgoingY(3, 1);
            SaveOutgoingX(0, 3);
            ReloadOutgoingY(2, 2);
            owner.MoveRegister(
                YRegisterTag,
                1,
                YRegisterTag,
                2
            );
            EmitRangeTrim(2, 2);
            owner.MoveToX0(XRegisterTag, 3);
            owner.EmitArithmeticLine(location.Line, ref at);
            owner.EmitFieldCall(3, entries[(function.Name, 3)]);
            EmitOwnedRecordHeap(2 * ConsHeapWords, 1);
            owner.Op(PutList, YRegisterTag, 0);
            owner.Operand(YRegisterTag, 1);
            owner.Operand(XRegisterTag, 1);
            EmitDigitCons(XRegisterTag, 1);
            owner.EmitFrameReturn(2);
            owner.EmitMappingEnd(done, Label(), error.IsListGeneratorSourceFailure && error.SourceLine > 0
                ? CallLocation(error, location) : null);

            return true;
        }
    }
}
