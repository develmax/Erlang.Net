using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // In a guarded forwarding clause each alias names the same incoming
        // register. Save its value once and only on the successful edge.
        private bool TryEmitGuardedLeadingCall(FunctionDefinition function)
        {
            int count = function.Arity;
            if (!CanEmitClosedTryTuple(function) || count == 0 || count >= FirstReservedXRegister - 1
                || function.Clauses is not [
                {
                    Guard: Expr.Call { Arguments: [Expr.Variable tested] } guard,
                    Body: Expr.Call { Arguments: [Expr.Call { Arguments: [] } first, ..] } invoke
                } row,
                { Guard: null, Body: Expr.Call other } fallback
                ] || invoke.Arguments.Count != count + 1 || !IsTotalTypeGuard(guard)
                || !BindColumnCall(ref first) || !BindColumnCall(ref invoke)
                || !BindColumnCall(ref other) || PlanInsertedTail(fallback with { Body = other }) is not { } finish)
            {
                return false;
            }

            var registers = new Dictionary<string, int>(StringComparer.Ordinal);
            for (int index = 0; index < count; index++)
            {
                bool Add(Erlang.Pattern.Variable binding) =>
                    IsWildcard(binding) || registers.TryAdd(binding.Name, index);

                bool valid = row.Patterns[index] switch
                {
                    Erlang.Pattern.Variable name => Add(name),
                    AliasPattern { Left: Erlang.Pattern.Variable a, Right: Erlang.Pattern.Variable b } => Add(a) && Add(b),
                    _ => false
                };
                if (!valid || invoke.Arguments[index + 1] is not Expr.Variable input
                    || !registers.TryGetValue(input.Name, out int slot) || slot != index)
                {
                    return false;
                }
            }

            if (!registers.TryGetValue(tested.Name, out int source))
            {
                return false;
            }

            int miss = Label();
            EmitProjectionTest(TypeGuardOpcode(guard), source, miss);
            EmitBranchFrame(count, 0);
            var at = EmitBranchCall(first, location);
            for (int index = count; index > 0; index--)
            {
                ReloadOutgoingY(count - index, index);
            }

            EmitProtectedProjectionTail(invoke, count, at);
            Mark(miss);
            finish();

            return true;
        }

        // A literal prefix of a right-associated append is consed onto
        // the evaluated suffix. Keep both source calls in evaluation order,
        // even when the membership test used the same conversion.
        private bool TryEmitMembershipAppend(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable a, Erlang.Pattern.Variable b],
                    Body: Expr.Case
                    {
                        Value: Expr.Call { Function: ListModuleNames.Member, Arguments: [var key, Expr.Call source] } member
                    } decision
                }]
                || !DistinctBindings(a, b) || !BindColumnCall(ref member) || member.Module != ListModuleNames.Module
                || !TryFoldSourceConstant(key, out var needle) || !BindColumnCall(ref source)
                || !MatchesVariables(source.Arguments, b) || !ReadBooleanBranches(decision, out var yes, out var no)
                || yes is not Expr.Variable pass || pass.Name != b.Name
                || no is not Expr.Call
                {
                    Arguments: [Expr.Binary
                    {
                        Operator: ErlangOperators.Append, Left: Expr.Call left,
                        Right: Expr.Binary { Operator: ErlangOperators.Append, Left: var prefix, Right: Expr.Call right }
                    } append]
                } consumer
                || !BindColumnCall(ref consumer) || !BindColumnCall(ref left) || !BindColumnCall(ref right)
                || !MatchesVariables(left.Arguments, b) || !MatchesVariables(right.Arguments, a)
                || AppendPrefix(prefix) is not { Count: > 0 and <= MaximumFoldedLiteralAppendLength } items)
            {
                return false;
            }

            var heads = new List<Term>();
            foreach (var value in items)
            {
                if (!TryFoldSourceConstant(value, out var head))
                {
                    return false;
                }

                heads.Add(head);
            }

            int miss = Label();
            EmitBranchFrame(2, 0);
            owner.MoveToX0(XRegisterTag, 1);
            var at = EmitBranchCall(source, location);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            owner.EmitConstant(needle, 0);
            at = EmitBranchCall(member, at);
            owner.EmitAtomTest(0, ErlangBooleanAtoms.True, miss);
            ReloadOutgoingY(0, 0);
            owner.EmitFrameReturn(2);

            Mark(miss);
            ReloadOutgoingY(0, 0);
            EmitRangeTrim(1, 1);
            at = EmitBranchCall(left, at);
            owner.Op(Swap, YRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            at = EmitBranchCall(right, at);
            EmitAppendPrefixInX1(heads);
            ReloadOutgoingY(0, 0);
            EmitRangeTrim(1, 0);
            owner.EmitArithmeticLine(append.SourceLine, ref at);
            EmitAppend();
            EmitProtectedProjectionTail(consumer, 0, at);

            return true;
        }
    }
}
