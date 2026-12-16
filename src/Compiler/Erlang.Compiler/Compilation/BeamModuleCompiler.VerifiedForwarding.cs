using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitVerifiedForwarding(FunctionDefinition function, int failure)
        {
            if (recursiveClosure is not null)
            {
                return false;
            }

            if (function.Clauses is [{ Guard: null, Patterns: { Count: > 0 } parameters, Body: Expr.Case { Value: Expr.Call check } condition }]
                && IndependentVariables(parameters) && CanUseEntryTypeFacts() && TryResolveOrdinaryCallTarget(check, out _)
                && ReadBooleanBranches(condition, out var positive, out var negative) && positive is Expr.Call forward
                && TryResolveOrdinaryCallTarget(forward, out _) && parameters[^1] is Erlang.Pattern.Variable argument
                && MatchesVariables(check.Arguments, argument) && ReadNestedTagResult(negative, argument) is { } error
                && parameters.All(p => !IsWildcard(p)) && MatchesVariables(forward.Arguments, parameters.Cast<Erlang.Pattern.Variable>().ToArray())
                && check is { Module: null, DynamicRemote: false } && !owner.IsDeclaredNative((check.Function, 1))
                && localFunctions.TryGetValue((check.Function, 1), out var predicate)
                && predicate.Clauses.All(row => row.Body is Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True or ErlangBooleanAtoms.False } }
                    or Expr.Call { Module: ListModuleNames.Module, Function: ListModuleNames.Member, DynamicRemote: false, Arguments.Count: 2 }))
            {
                int reject = Label();
                int count = parameters.Count;
                EmitBranchFrame(count, 0);
                if (count > 1)
                {
                    owner.MoveToX0(XRegisterTag, count - 1);
                }
                var at = EmitBranchCall(check, location);
                owner.EmitAtomTest(0, ErlangBooleanAtoms.True, reject);
                for (int i = 0; i < count; i++)
                {
                    ReloadOutgoingY(i, count - 1 - i);
                }
                EmitBranchTail(forward, count, at);
                Mark(reject);
                EmitOwnedRecordHeap(6, 0);
                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.LiteralOperand(error.Inner);
                owner.Operand(YRegisterTag, 0);
                EmitLookupTag(error.Outer, 0);
                owner.EmitFrameReturn(count);

                return true;
            }

            if (function.Clauses is [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable retained, ..] args,
                    Body: Expr.Case
                    {
                        Value: Expr.Call query, Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom ok }, var ignored] }],
                            Body: Expr.Sequence { Items: [Expr.Call effect, Expr.Literal result] }
                        },
                        { Guard: null, Patterns: [Erlang.Pattern.Variable fallback], Body: Expr.Variable other }]
                    }
                }]
                && IsWildcard(ignored) && IndependentVariables(args, fallback) && !IsWildcard(fallback) && args.All(p => !IsWildcard(p))
                && other.Name == fallback.Name && MatchesVariables(query.Arguments, args.Skip(1).Cast<Erlang.Pattern.Variable>().ToArray())
                && MatchesVariables(effect.Arguments, retained) && TryResolveOrdinaryCallTarget(query, out _)
                && TryResolveOrdinaryCallTarget(effect, out _))
            {
                int done = Label();
                EmitFrameAllocation(args.Count, 1);
                SaveOutgoingX(0, 0);
                for (int i = 1; i < args.Count; i++)
                {
                    owner.MoveRegister(
                        XRegisterTag,
                        i,
                        XRegisterTag,
                        i - 1
                    );
                }
                var at = EmitBranchCall(query, location);
                owner.EmitCatchTagTest(0, ok.Name, done);
                ReloadOutgoingY(0, 0);
                EmitRangeTrim(1, 0);
                EmitBranchCall(effect, at);
                owner.EmitConstant(result.Value, 0);
                owner.EmitFrameReturn();
                Mark(done);
                owner.EmitFrameReturn(1);

                return true;
            }

            if (function.Clauses is not [
                { Guard: null, Patterns: [Erlang.Pattern.Variable unused, AliasPattern alias], Body: Expr.Variable unchanged },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable context,
                        Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom bad }, Erlang.Pattern.Variable reason] }],
                    Body: Expr.Call { Arguments: [Expr.Tuple { Items: var fields }] } raise
                }]
                || !TryReadPatternAlias(alias, out var input, out var tuple)
                || tuple is not Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom pass }, Erlang.Pattern.Variable any] }
                || !IndependentVariables([unused, input, any]) || IsWildcard(input) || input.Name != unchanged.Name
                || CompareAtoms(pass, bad) <= 0 || !DistinctBindings(context, reason) || !MatchesVariables(fields, context, reason)
                || !TryResolveOrdinaryCallTarget(raise, out _, allowControlTransfer: true))
            {
                return TryEmitAliasedTupleBypass(function);
            }

            int keep = Label();
            int consume = Label();
            owner.EmitTupleCheck(1, 2, failure);
            owner.EmitTuplePart(1, 0, 2);
            owner.EmitMembershipSelect(2, failure, [(bad, consume), (pass, keep)]);
            Mark(keep);
            owner.MoveToX0(XRegisterTag, 1);
            owner.instructions.WriteByte(Return);
            Mark(consume);
            EmitOwnedRecordHeap(3, 2);
            owner.EmitTuplePart(1, 1, 1);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            EmitPreparedTail(raise, location);

            return true;
        }

        private bool TryEmitAliasedTupleBypass(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Tuple
                    {
                        Items: [Erlang.Pattern.Variable matched,
                        Erlang.Pattern.Variable x]
                    }, ..] same, Body: Expr.Call a
                },
                {
                    Guard: Expr.Binary { Operator: ErlangOperators.ExactEqual, Left: Expr.Variable test, Right: Expr.Literal alias },
                    Patterns: [Erlang.Pattern.Tuple
                    {
                        Items: [Erlang.Pattern.Variable allowed,
                            Erlang.Pattern.Variable y]
                    }, ..] accepted, Body: Expr.Call b
                },
                {
                    Guard: Expr.Binary { Operator: ErlangOperators.ExactNotEqual, Left: Expr.Variable left, Right: Expr.Variable right },
                    Patterns: [Erlang.Pattern.Tuple
                    {
                        Items: [Erlang.Pattern.Variable key,
                            Erlang.Pattern.Variable ignored]
                    }, ..] rejected, Body: Expr.Literal answer
                },
                { Guard: null, Patterns: var plain, Body: Expr.Call tail }]
                || !DistinctBindings(matched, x) || !DistinctBindings(allowed, y) || IsWildcard(key)
                || !IndependentVariables(same.Skip(1), x) || !IndependentVariables(accepted.Skip(1), allowed, y)
                || !IndependentVariables(rejected.Skip(1), key, ignored) || !IndependentVariables(plain)
                || test.Name != allowed.Name || left.Name != key.Name
                || !Forward(a, [x, .. same.Skip(1)]) || !Forward(b, [y, .. accepted.Skip(1)]) || !Forward(tail, plain)
                || !TryResolveOrdinaryCallTarget(tail, out _) || tail.Module is not null || !entries.ContainsKey((tail.Function, function.Arity)))
            {
                return false;
            }

            int index = Array.FindIndex(same.ToArray(), p => p is Erlang.Pattern.Variable v && v.Name == matched.Name);
            if (index < 1 || rejected[index] is not Erlang.Pattern.Variable service || IsWildcard(service) || right.Name != service.Name)
            {
                return false;
            }

            int accept = Label();
            owner.EmitTupleCheck(0, 2, accept);
            owner.EmitTuplePart(0, 0, function.Arity);
            owner.EmitTuplePart(0, 1, 0);
            owner.Op(ExactNotEqualTest, LabelTag, accept);
            owner.Operand(XRegisterTag, index);
            owner.Operand(XRegisterTag, function.Arity);
            owner.Op(ExactNotEqualTest, LabelTag, accept);
            owner.Operand(XRegisterTag, function.Arity);
            owner.LiteralOperand(alias.Value);
            owner.EmitLiteralReturn(answer.Value);
            Mark(accept);
            EmitPreparedTail(tail, location);

            return true;

            bool Forward(Expr.Call call, IReadOnlyList<Erlang.Pattern> inputs) =>
                call is { Module: null, DynamicRemote: false } && call.Function == tail.Function && inputs.All(p => !IsWildcard(p))
                && MatchesVariables(call.Arguments, inputs.Cast<Erlang.Pattern.Variable>().ToArray());
        }
    }
}
