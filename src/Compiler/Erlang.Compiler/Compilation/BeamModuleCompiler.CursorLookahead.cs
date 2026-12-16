using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitCursorLookahead(FunctionDefinition function)
        {
            if (recursiveClosure is not null || !CanUseEntryTypeFacts() || function.Arity != 3 || function.Clauses.Count < 5
                || function.Clauses[0] is not
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input, var empty,
                    Erlang.Pattern.List { Items: [Erlang.Pattern.Literal { Value: Integer stop }], Tail: Erlang.Pattern.Variable tail }]
                }
                || !IsEmptyListPattern(empty) || !DistinctBindings(input, tail)
                || function.Clauses[^2] is not { Patterns: [var nil, _, _] } || !IsEmptyListPattern(nil)
                || ReadCursorReduction(function.Clauses[^2], 1) is not { } simple
                || ReadCursorReduction(function.Clauses[^1]) is not { } full
                || !HasCursorColumn(function, 0) || !HasCursorColumn(function, 1))
            {
                return false;
            }

            var scope = new CursorBindings();
            if (!scope.Bind(input, 0) || !scope.Bind(tail, 4)
                || ReadCursorExit(function.Clauses[0].Body, scope) is not { } stopped || PlanCursorExit(stopped) is not { } exit)
            {
                return false;
            }

            var branches = new Dictionary<Integer, (Integer[] Tail, Expr.Call Call)>();
            foreach (var row in function.Clauses.Skip(1).SkipLast(2))
            {
                if (row is not
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Variable a, Erlang.Pattern.Variable b,
                        AliasPattern
                        {
                            Left: Erlang.Pattern.Variable c, Right: Erlang.Pattern.List
                            {
                                Items: [
                            Erlang.Pattern.Literal { Value: Integer first }, ..]
                            } pattern
                        }], Body: Expr.Call call
                    }
                    || !DistinctBindings(a, b, c) || !MatchesVariables(
                        call.Arguments,
                        a,
                        b,
                        c
                    )
                    || pattern.Tail is not { } ignored || !IsWildcard(ignored)
                    || pattern.Items.Any(test => test is not Erlang.Pattern.Literal { Value: Integer })
                    || !TryResolveOrdinaryCallTarget(call, out _)
                    || !branches.TryAdd(first, (pattern.Items.Skip(1).Cast<Erlang.Pattern.Literal>().Select(item => (Integer)item.Value).ToArray(), call)))
                {
                    return false;
                }
            }

            int more = Label();
            var alternatives = branches.OrderByDescending(row => row.Key.Value).Select(row => (row.Key, row.Value, Target: Label())).ToArray();
            int joined = Label();
            int other = Label();
            owner.Op(IsNil, LabelTag, more);
            owner.EmitTypedRegister(1, ProperListTypeBits);
            owner.EmitNonemptyList(2, joined);
            owner.EmitListParts(
                2,
                XRegisterTag,
                3,
                XRegisterTag,
                4
            );
            owner.Op(ExactEqualTest, LabelTag, more);
            owner.Operand(XRegisterTag, 3);
            owner.LiteralOperand(stop);
            exit();
            Mark(more);
            owner.EmitNonemptyList(2, joined);
            owner.EmitListParts(
                2,
                XRegisterTag,
                3,
                XRegisterTag,
                4
            );
            owner.EmitMembershipSelect(3, joined, alternatives.Reverse().Select(row => ((Term)row.Key, row.Target)));
            foreach (var branch in alternatives)
            {
                Mark(branch.Target);
                for (int i = 0; i < branch.Value.Tail.Length; ++i)
                {
                    owner.EmitNonemptyList(4, joined);
                    if (i == branch.Value.Tail.Length - 1)
                    {
                        owner.Op(GetHead, XRegisterTag, 4);
                        owner.Operand(XRegisterTag, 3);
                    }
                    else
                    {
                        owner.EmitListParts(
                            4,
                            XRegisterTag,
                            3,
                            XRegisterTag,
                            4
                        );
                    }
                    owner.Op(ExactEqualTest, LabelTag, joined);
                    owner.Operand(XRegisterTag, 3);
                    owner.LiteralOperand(branch.Value.Tail[i]);
                }
                EmitPreparedTail(branch.Value.Call, location);
            }

            Mark(joined);
            owner.Op(IsNil, LabelTag, other);
            owner.EmitTypedRegister(0, ProperListTypeBits);
            simple();
            Mark(other);
            full();

            return true;
        }
    }
}
