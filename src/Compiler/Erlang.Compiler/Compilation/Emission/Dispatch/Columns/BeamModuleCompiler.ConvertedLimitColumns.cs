using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool IsUnreachableMeasuredArm(AtomCallSites.Site site)
        {
            if (site.InNestedScope
                || site.Clause.Body is not Expr.Sequence
                {
                    Items: [
                    Expr.Sequence
                    {
                        Items: [
                        Expr.Match { Value: Expr.Call { Function: AutoImportNames.Length, Arguments.Count: 1 } measure },
                        Expr.Case choice
                    ]
                    } step, ..
                ]
                }
                || !owner.ResolvesErlangBif(measure)
                || !choice.Clauses.Any(arm => ReferenceEquals(arm.Body, site.Call)))
            {
                return false;
            }

            List<Erlang.Pattern.Variable> inputs = [];
            if (!site.Clause.Patterns.All(Collect)
                || ReadInlineValueChoice(step, inputs.ToArray(), false) is not { } selected)
            {
                return false;
            }

            // The match evaluates length before dispatch. A failure leaves
            // the expression; otherwise only the integer arm is reachable.
            return !ReferenceEquals(selected.Integer, site.Call);

            bool Collect(Pattern pattern)
            {
                switch (pattern)
                {
                    case Erlang.Pattern.Variable variable:
                        inputs.Add(variable);

                        return true;
                    case Erlang.Pattern.Literal:
                        return true;
                    case Erlang.Pattern.List list:
                        return list.Items.All(Collect) && (list.Tail is null || Collect(list.Tail));
                    case Erlang.Pattern.Tuple tuple:
                        return tuple.Items.All(Collect);
                    default:
                        return false;
                }
            }
        }

        private bool TryEmitConvertedLimits(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Guard: null,
                    Patterns: [Erlang.Pattern.Variable text, Erlang.Pattern.Variable low, Erlang.Pattern.Variable high, Erlang.Pattern.Variable line],
                    Body: Expr.Case
                    {
                        Value: Expr.Binary
                        {
                            Operator: ErlangOperators.Greater, Left: Expr.Call length, Right: Expr.Literal { Value: Integer cutoff }
                        }
                    } selection
                }]
                || !DistinctBindings(
                    text,
                    low,
                    high,
                    line
                ) || !IsUnaryBif(length, AutoImportNames.Length, text)
                || cutoff.Value < 0 || cutoff.Value >= ListLengthTypeMaximum
                || !ReadBooleanBranches(selection, out var over, out var parse)
                || ReadBoundRejection(
                    over,
                    line,
                    text,
                    high
                ) is not { } large
                || parse is not Expr.Case
                {
                    Value: Expr.Catch { Operand: Expr.Call decode },
                    Clauses: [
                    {
                        Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom marker }, Erlang.Pattern.Variable detail] }],
                        Guard: null, Body: Expr.Call
                        {
                            Arguments: [
                                Expr.Variable context, Expr.Tuple { Items: [Expr.Literal reason, Expr.Variable original] }
                            ]
                        } reject
                    },
                    { Patterns: [Erlang.Pattern.Variable value], Guard: var guard, Body: var convert }
                    ]
                }
                || !IsUnaryBif(decode, AutoImportNames.ListToInteger, text)
                || !IndependentVariables(
                    [],
                    text,
                    low,
                    high,
                    line,
                    detail
                )
                || !HasOrdinaryClosedTryTarget(reject) || context.Name != line.Name || original.Name != text.Name
                || !DistinctBindings(
                    text,
                    low,
                    high,
                    line,
                    value
                ) || !IsUnaryBif(guard, AutoImportNames.IsInteger, value)
                || ReadForwardedLimits(
                    convert,
                    value,
                    low,
                    high,
                    line
                ) is not { } plan
                || ReadForwardedColumnBounds(function, 1, skipImpossible: true) is not { } minimum
                || minimum.Lower != minimum.Upper
                || ReadForwardedColumnBounds(function, 2, skipImpossible: true) is not { } maximum)
            {
                return false;
            }

            int shortInput = Label();
            int completed = Label();
            int check = Label();
            int above = Label();
            int below = Label();
            int bad = Label();
            owner.EmitCallLine(length, location);
            EmitReductionLength(
                0,
                4,
                0,
                1
            );
            owner.Op(IsGreaterOrEqual, LabelTag, shortInput);
            owner.EmitTypedRegister(
                1,
                IntegerTypeBits,
                0,
                ListLengthTypeMaximum
            );
            owner.LiteralOperand(Term.I((long)cutoff.Value + 1));
            EmitForwardedRejection(
                large,
                false,
                null,
                minimum.Lower
            );
            Mark(shortInput);
            EmitFrameAllocation(4, 4);
            SaveOutgoingX(3, 0);
            SaveOutgoingX(2, 1);
            SaveOutgoingX(0, 2);
            owner.Op(CatchEnter, YRegisterTag, 3);
            owner.Operand(LabelTag, completed);
            owner.EmitCallLine(decode, CallLocation(length, location));
            owner.Op(ExternalCall, BeamWire.UnsignedTag, 1);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, decode.Function, 1));
            Mark(completed);
            owner.Op(CatchEnd, YRegisterTag, 3);
            EmitProjectionTest(IsTaggedTuple, 0, check);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.LiteralOperand(marker);
            EmitOwnedRecordHeap(3, 0);
            owner.EmitTupleHeader(XRegisterTag, 2, 1);
            owner.LiteralOperand(reason.Value);
            owner.Operand(YRegisterTag, 2);
            ReloadOutgoingY(0, 0);
            EmitProtectedProjectionTail(reject, 4, location);
            Mark(check);
            EmitProjectionTest(IsInteger, 0, bad);
            EmitForwardedMinimum(minimum, below);
            EmitForwardedMaximum(
                minimum.Lower,
                maximum,
                above,
                saved: true
            );
            owner.EmitFrameReturn(4);
            Mark(above);
            EmitForwardedRejection(
                plan.Large,
                false,
                null,
                minimum.Lower,
                saved: true
            );
            Mark(below);
            EmitForwardedRejection(
                plan.Small,
                true,
                null,
                minimum.Lower,
                saved: true
            );
            Mark(bad);
            owner.EmitLine(CallLocation(decode, location));
            owner.Op(CaseEnd, XRegisterTag, 0);

            return true;
        }
    }
}
