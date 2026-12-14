using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record BoundedAtomResult(
            EntryCall Producer,
            Expr.Call Bound,
            Integer Limit,
            Atom Other
        );

        private BoundedAtomResult? ReadBoundedAtomResult(FunctionDefinition function)
        {
            if (function.Arity != 0 || function.IsInlineFailure || !CanEmitClosedTryTuple(function)
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: [], Body: Expr.Case
                        {
                            Value: Expr.Call source,
                            Clauses: [
                            {
                                Guard: { } guard, Patterns: [Erlang.Pattern.Variable input], Body: Expr.Call
                                {
                                    DynamicRemote: false, Function: AutoImportNames.Max or AutoImportNames.Min,
                                    Arguments: [Expr.Literal { Value: Integer limit }, Expr.Variable used]
                                } bound
                            },
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom sentinel }],
                                Body: Expr.Literal fallback
                            }]
                        }
                    }]
                || IsWildcard(input) || used.Name != input.Name || !IsUnaryBif(guard, AutoImportNames.IsInteger, input)
                || !owner.ResolvesErlangBif(bound) || !sentinel.Equals(fallback.Value)
                || limit.Value < BeamBinaryExtractRangeLimits.MinimumEncodedInteger || limit.Value > BeamBinaryExtractRangeLimits.MaximumEncodedInteger
                || ReadEntryCall(source, []) is not { } producer)
            {
                return null;
            }

            return new(
                producer,
                bound,
                limit,
                sentinel
            );
        }

        private bool TryEmitBoundedAtomResult(FunctionDefinition function)
        {
            if (ReadBoundedAtomResult(function) is { } result)
            {
                int scalar = Label();
                int failure = Label();
                EmitFrameAllocation(0, 0);
                EmitEntryCall(result.Producer);
                owner.Op(IsInteger, LabelTag, scalar);
                owner.Operand(XRegisterTag, 0);
                owner.Op(BifTwo, LabelTag, 0);
                owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, result.Bound.Function, 2));
                owner.LiteralOperand(result.Limit);
                owner.EmitTypedRegister(0, IntegerTypeBits);
                owner.Operand(XRegisterTag, 0);
                owner.EmitFrameReturn(0);
                Mark(scalar);
                EmitColumnComparison(0, result.Other, failure);
                owner.EmitFrameReturn(0);
                Mark(failure);
                owner.Op(CaseEnd, XRegisterTag, 0);

                return true;
            }

            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || function.Arity != 1
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Variable item], Body: Expr.Case
                        {
                            Value: Expr.Call { Arguments.Count: 0 } read, Clauses: [
                            { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom marker }], Body: Expr.Variable same },
                            { Guard: null, Patterns: [Erlang.Pattern.Variable value], Body: Expr.Call consume }]
                        }
                    }]
                || !DistinctBindings(item, value) || same.Name != item.Name || !MatchesVariables(consume.Arguments, item, value)
                || !TryResolveOrdinaryCallTarget(consume, out var module) || !HasOrdinaryClosedTryTarget(read)
                || ReadBoundedAtomResult(localFunctions[(read.Function, 0)]) is not { } provider || !marker.Equals(provider.Other))
            {
                return false;
            }

            // Only successful normal returns contribute to the union. A rejected case
            // escapes in the provider before the result is compared here.
            int next = Label();
            EmitFrameAllocation(1, 1);
            SaveOutgoingX(0, 0);
            var at = EmitBranchCall(read, location);
            owner.Op(ExactEqualTest, LabelTag, next);
            bool floor = provider.Bound.Function == AutoImportNames.Max;
            long threshold = (long)provider.Limit.Value;
            owner.EmitTypedRegister(
                0,
                AtomTypeBits | IntegerTypeBits,
                floor ? threshold : null,
                floor ? null : threshold
            );
            owner.LiteralOperand(marker);
            ReloadOutgoingY(0, 0);
            owner.EmitFrameReturn(1);
            Mark(next);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            ReloadOutgoingY(0, 0);
            EmitProtectedProjectionTail(consume with
            {
                Module = module
            }, 1, at);

            return true;
        }
    }
}
