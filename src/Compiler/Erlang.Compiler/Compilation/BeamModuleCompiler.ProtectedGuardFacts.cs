using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record ProtectedLengthGuard(
            Expr.Call Measure,
            Atom Category,
            Atom Reason,
            Term Caught,
            Term Rejected
        );

        // is_list also accepts improper cons cells. Retain the protected
        // length operation even when the successful result is ignored.
        private ProtectedLengthGuard? ReadProtectedLengthGuard(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Patterns: [Erlang.Pattern.Variable input, Erlang.Pattern.Variable value], Guard: { } test,
                    Body: Expr.Try
                    {
                        After: null, Body: Expr.Call measure,
                        Clauses: [{ Guard: null, Patterns: [var unused], Body: Expr.Variable kept }],
                        Catches: [
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Tuple
                                {
                                    Items: [
                            Erlang.Pattern.Literal { Value: Atom category },
                            Erlang.Pattern.Literal { Value: Atom reason }, var trace]
                                }], Body: var caught
                            }]
                    }
                },
                { Guard: null, Patterns: [var first, var second], Body: var rejected }]
                || !DistinctBindings(input, value) || kept.Name != value.Name || !IsWildcard(unused)
                || !IsWildcard(first) || !IsWildcard(second) || !IsWildcard(trace)
                || !IsUnaryBif(test, AutoImportNames.IsList, input)
                || !IsUnaryBif(measure, AutoImportNames.Length, input)
                || !TryFoldSourceConstant(caught, out var failure) || !TryFoldSourceConstant(rejected, out var fallback))
            {
                return null;
            }

            return new(
                measure,
                category,
                reason,
                failure,
                fallback
            );
        }

        private bool TryEmitProtectedLengthGuard(FunctionDefinition function)
        {
            if (ReadProtectedLengthGuard(function) is not { } plan)
            {
                return false;
            }

            int handler = Label();
            int propagate = Label();
            int rejected = Label();
            EmitProjectionTest(IsList, 0, rejected);
            EmitFrameAllocation(2, 1);
            owner.Op(TryEnter, YRegisterTag, 0);
            owner.Operand(LabelTag, handler);
            owner.EmitCallLine(plan.Measure, location);
            EmitMeasuredList(
                0,
                2,
                0,
                0
            );
            owner.Op(TryEnd, YRegisterTag, 0);
            owner.MoveToX0(XRegisterTag, 1);
            owner.EmitFrameReturn(1);
            Mark(handler);
            owner.Op(TryCase, YRegisterTag, 0);
            owner.EmitAtomTest(
                0,
                plan.Category.Name,
                propagate,
                AtomTypeBits
            );
            owner.EmitAtomTest(1, plan.Reason.Name, propagate);
            owner.EmitConstant(plan.Caught, 0);
            owner.EmitFrameReturn(1);
            Mark(propagate);
            owner.Op(Raise, XRegisterTag, 2);
            owner.Operand(XRegisterTag, 1);
            Mark(rejected);
            owner.EmitConstant(plan.Rejected, 0);
            owner.instructions.WriteByte(Return);

            return true;
        }

        // A wrapper which supplies [] on success and returns atoms on
        // both failure edges yields exactly the atom-or-nil union.
        private bool TryEmitCheckedNilSubstitution(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input],
                    Body: Expr.Case
                    {
                        Value: Expr.Call call, Clauses: [
                        { Patterns: [var empty], Guard: null, Body: var substitute },
                        { Patterns: [Erlang.Pattern.Variable other], Guard: null, Body: Expr.Variable result }]
                    }
                }]
                || !DistinctBindings(input, other) || other.Name != result.Name || !IsEmptyListPattern(empty)
                || !MatchesVariables(call.Arguments, input) || !HasOrdinaryClosedTryTarget(call)
                || localFunctions[(call.Function, 1)].Clauses is not [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Variable item],
                        Body: Expr.Call { Arguments: [Expr.Variable source, var fallback] } wrapper
                    }]
                || item.Name != source.Name || IsWildcard(item) || !IsNilExpression(fallback)
                || !HasOrdinaryClosedTryTarget(wrapper)
                || ReadProtectedLengthGuard(localFunctions[(wrapper.Function, 2)]) is not { Caught: Atom, Rejected: Atom }
                || !TryFoldSourceConstant(substitute, out var replacement))
            {
                return false;
            }

            int unchanged = Label();
            EmitFrameAllocation(1, 0);
            EmitBranchCall(call, location);
            owner.Op(IsNil, LabelTag, unchanged);
            owner.EmitTypedRegister(0, AtomTypeBits | (ProperListTypeBits & ~ConsTypeBits));
            owner.EmitConstant(replacement, 0);
            owner.EmitFrameReturn(0);
            Mark(unchanged);
            owner.EmitFrameReturn(0);

            return true;
        }
    }
}
