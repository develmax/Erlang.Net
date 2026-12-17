using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // A forwarded formal has a singleton value only when every
        // incoming local edge ends at the same literal. Escaped, exported,
        // shadowed or cyclic sources do not supply that proof.
        private Term? ReadForwardedEntryConstant(FunctionDefinition function, int index)
        {
            Term? known = null;

            return HasClosedRelayedInputs(function, index, Accept) ? known : null;

            bool Accept(FunctionDefinition _, Expr.Call site, int column)
            {
                if (!TryFoldSourceConstant(site.Arguments[column], out var value)
                    || value is not (Atom or Nil or Integer) || known is not null && !known.Equals(value))
                {
                    return false;
                }

                known = value;

                return true;
            }
        }

        private static Expr DiscardedEffect(Expr body) =>
            body is Expr.Match match && IsWildcard(match.Pattern) ? match.Value : body;

        private static bool ReadsForwardedConstant(Expr expression, Erlang.Pattern.Variable input, Term value) =>
            expression is Expr.Variable read ? read.Name == input.Name :
            TryFoldSourceConstant(expression, out var literal) && value.Equals(literal);

        // Core's repeated pair variable is exact equality. Evaluate both
        // calls left to right, keep the second in X0 through the mismatch
        // edge and retain both Y roots until the last consumer.
        private bool TryEmitComparedProducerCalls(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input], Body: Expr.Case
                    {
                        Value: Expr.Tuple { Items: [Expr.Call first, Expr.Call { Arguments: [] } second] },
                        Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple
                            {
                                Items: [Erlang.Pattern.Variable left, Erlang.Pattern.Variable right]
                            }],
                            Body: Expr.Call { Arguments: [var forwarded] } equal
                        },
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple
                            {
                                Items: [Erlang.Pattern.Variable old, Erlang.Pattern.Variable next]
                            }],
                            Body: Expr.Sequence
                            {
                                Items: [
                                        Expr.Call observe,
                                        Expr.Call { Arguments: [var original, Expr.Variable a, Expr.Variable b] } apply,
                                        Expr.Call { Arguments: [] } finish]
                            }
                        }]
                    }
                }]
                || !DistinctBindings(input, left) || left.Name != right.Name || !DistinctBindings(input, old, next)
                || !MatchesVariables(observe.Arguments, old, next) || a.Name != old.Name || b.Name != next.Name
                || first.Arguments.Count >= FirstReservedXRegister || !BindColumnCall(ref first)
                || ReadConstantArguments(first.Arguments) is not { } constants
                || !BindColumnCall(ref second) || !BindColumnCall(ref equal) || !BindColumnCall(ref observe)
                || !BindColumnCall(ref apply) || !BindColumnCall(ref finish)
                || ReadForwardedEntryConstant(function, 0) is not { } key
                || !ReadsForwardedConstant(forwarded, input, key) || !ReadsForwardedConstant(original, input, key))
            {
                return false;
            }

            int changed = Label();
            EmitFrameAllocation(0, 2);
            EmitFrameInitialization(0, 2);
            var at = EmitLiteralInvocation(first, constants, location);
            SaveOutgoingX(0, 1);
            at = EmitBranchCall(second, at);
            SaveOutgoingX(0, 0);
            owner.Op(ExactEqualTest, LabelTag, changed);
            if (HasTupleResult([second], null))
            {
                owner.EmitTypedRegister(0, TupleTypeBits);
            }
            else
            {
                owner.Operand(XRegisterTag, 0);
            }

            owner.Operand(YRegisterTag, 1);
            owner.EmitConstant(key, 0);
            EmitProtectedProjectionTail(equal, 2, at);
            Mark(changed);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            ReloadOutgoingY(1, 0);
            at = EmitBranchCall(observe, at);
            ReloadOutgoingY(0, 2);
            ReloadOutgoingY(1, 1);
            EmitRangeTrim(2, 0);
            owner.EmitConstant(key, 0);
            at = EmitBranchCall(apply, at);
            EmitProtectedProjectionTail(finish, 0, at);

            return true;
        }

        // A discarded case contributes control flow and effects but no
        // value move. A tail on the catch-all edge still bypasses work
        // belonging exclusively to the matching branch.
        private bool TryEmitProjectedCleanupTail(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                { Guard: null, Patterns: [Erlang.Pattern.Variable input], Body: var body }]
                || IsWildcard(input))
            {
                return false;
            }

            bool discarded = body is Expr.Sequence;
            Expr? continuation = null;
            if (body is Expr.Sequence { Items: [var before, var after, var last] })
            {
                body = DiscardedEffect(before);
                continuation = new Expr.Sequence([after, last]);
            }

            if (body is not Expr.Case
                {
                    Value: Expr.Call { Arguments: [] } open,
                    Clauses: [var hit, { Guard: null, Patterns: [var ignored], Body: var miss }]
                }
                || hit.Guard is not null || !IsWildcard(ignored) || !BindColumnCall(ref open)
                || (continuation ?? miss) is not Expr.Sequence { Items: [var cleanup, Expr.Call { Arguments: [] } finish] }
                || DiscardedEffect(cleanup) is not Expr.Call { Arguments: [var argument] } close
                || !BindColumnCall(ref close) || !BindColumnCall(ref finish)
                || ReadForwardedEntryConstant(function, 0) is not { } known
                || !ReadsForwardedConstant(argument, input, known))
            {
                return false;
            }

            var previous = CallLocation(open, location);
            Action<int> emit;
            if (discarded)
            {
                if (!TryFoldSourceConstant(miss, out _)
                    || PlanTaggedPairProjection(hit, previous, new HashSet<string> { input.Name }) is not { } projection)
                {
                    return false;
                }

                emit = projection;
            }
            else if (hit is
            {
                Patterns: [Erlang.Pattern.Tuple
                {
                    Items: [Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable detail]
                }],
                Body: Expr.Sequence { Items: [Expr.Call report, Expr.Call { Arguments: [] } effect, var result] }
            }
                && DistinctBindings(input, detail) && MatchesVariables(report.Arguments, detail)
                && BindColumnCall(ref report) && BindColumnCall(ref effect) && TryFoldSourceConstant(result, out var literal))
            {
                emit = failure =>
                {
                    EmitDetailRecordTest(
                        0,
                        2,
                        tag,
                        failure
                    );
                    owner.EmitTuplePart(0, 1, 0);
                    var at = EmitBranchCall(report, previous);
                    EmitBranchCall(effect, at);
                    owner.EmitConstant(literal, 0);
                    owner.EmitFrameReturn(0);
                };
            }
            else
            {
                return false;
            }

            int bottom = Label();
            EmitFrameAllocation(0, 0);
            EmitBranchCall(open, location);
            emit(bottom);
            Mark(bottom);
            owner.EmitConstant(known, 0);
            var final = EmitBranchCall(close, discarded ? default : previous);
            EmitProtectedProjectionTail(finish, 0, final);

            return true;
        }
    }
}
