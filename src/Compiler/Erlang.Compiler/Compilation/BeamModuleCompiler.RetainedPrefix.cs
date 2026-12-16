using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private static (Term[] Prefix, Erlang.Pattern.Variable Tail)? ReadRetainedPrefix(Erlang.Pattern pattern)
        {
            if (pattern is not Erlang.Pattern.List { Items.Count: > 0, Tail: Erlang.Pattern.Variable tail } list
                || IsWildcard(tail) || list.Items.Any(item => item is not Erlang.Pattern.Literal))
            {
                return null;
            }

            return (list.Items.Cast<Erlang.Pattern.Literal>().Select(item => item.Value).ToArray(), tail);
        }

        private void EmitRetainedPrefix(
            Term[] prefix,
            int start,
            int scratch,
            int reject
        )
        {
            // X0 is already the tail of the original cons. Rejecting any
            // subsequent element must still have that tail available.
            for (int i = start; i < prefix.Length; ++i)
            {
                int source = i == start ? 0 : scratch + 1;
                owner.EmitNonemptyList(source, reject);
                owner.EmitListParts(
                    source,
                    XRegisterTag,
                    scratch,
                    XRegisterTag,
                    scratch + 1
                );
                owner.Op(ExactEqualTest, LabelTag, reject);
                owner.Operand(XRegisterTag, scratch);
                owner.LiteralOperand(prefix[i]);
            }
        }

        private bool TryEmitRetainedPrefix(FunctionDefinition function, int failure)
        {
            if (recursiveClosure is not null || !CanUseEntryTypeFacts() || function.Clauses is not [
                { Guard: null, Patterns: [var empty], Body: var end },
                { Guard: null, Patterns: [var input], Body: Expr.Variable suffix },
                { Guard: null, Patterns: [Erlang.Pattern.List { Items: [var head], Tail: Erlang.Pattern.Variable rest }], Body: Expr.Call retry }]
                || !IsEmptyListPattern(empty) || !IsNilExpression(end) || ReadRetainedPrefix(input) is not { } plan
                || plan.Prefix.Length < 2 || plan.Tail.Name != suffix.Name || !IndependentVariables([head], rest) || IsWildcard(rest)
                || !MatchesVariables(retry.Arguments, rest) || !TryResolveOrdinaryCallTarget(retry, out _))
            {
                return false;
            }
            int resume = Label();
            int done = Label();
            owner.EmitNonemptyList(0, done);
            owner.EmitListParts(
                0,
                XRegisterTag,
                1,
                XRegisterTag,
                0
            );
            owner.Op(ExactEqualTest, LabelTag, resume);
            owner.Operand(XRegisterTag, 1);
            owner.LiteralOperand(plan.Prefix[0]);
            EmitRetainedPrefix(
                plan.Prefix,
                1,
                1,
                resume
            );
            owner.MoveToX0(XRegisterTag, 2);
            owner.instructions.WriteByte(Return);
            Mark(resume);
            EmitPreparedTail(retry, location);
            Mark(done);
            owner.EmitNilTest(XRegisterTag, 0, failure);
            owner.instructions.WriteByte(Return);

            return true;
        }
    }
}
