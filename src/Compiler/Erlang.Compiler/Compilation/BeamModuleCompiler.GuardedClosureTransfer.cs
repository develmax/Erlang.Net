using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record GuardedClosurePlan(
            Expr.Call Target,
            Expr.Fun Closure,
            byte[] Tests,
            Term[] Constants,
            Dictionary<string, int> Registers,
            int FreeCount
        );

        private GuardedClosurePlan? ReadGuardedClosureTransfer(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || function.Arity >= FirstReservedXRegister
                || function.Clauses is not [
                {
                    Guard: Expr.GuardAlternatives { Items.Count: >= 2 } alternatives,
                    Patterns: [Erlang.Pattern.Variable input, ..],
                    Body: Expr.Call
                    {
                        Arguments: [Expr.Variable forwarded, .., Expr.Fun { SelfName: null } closure]
                    } target
                } clause]
                || input.Name != forwarded.Name || !IndependentVariables(clause.Patterns)
                || target.Arguments.Count >= FirstReservedXRegister || !HasOrdinaryClosedTryTarget(target))
            {
                return null;
            }

            var args = clause.Patterns.Cast<Erlang.Pattern.Variable>().ToArray();
            if (!DistinctBindings(args))
            {
                return null;
            }

            var tests = new List<byte>();
            foreach (var test in alternatives.Items)
            {
                if (ReadEntryTypeGuard(clause, test) is not { Register: 0 } kind)
                {
                    return null;
                }

                tests.Add(kind.Opcode);
            }

            var constants = new List<Term>();
            foreach (var expression in target.Arguments.Skip(1).SkipLast(1))
            {
                if (!TryFoldSourceConstant(expression, out var literal))
                {
                    return null;
                }

                constants.Add(literal);
            }

            var registers = new Dictionary<string, int>(StringComparer.Ordinal);
            for (int i = 0; i < args.Length; i++)
            {
                registers.Add(args[i].Name, i);
            }

            var scope = args.ToDictionary(arg => arg.Name, _ => (Term)Nil.Value, StringComparer.Ordinal);
            int freeCount = ClosureCaptures.Capture(closure, scope).Count;

            return new GuardedClosurePlan(
                target,
                closure,
                tests.ToArray(),
                constants.ToArray(),
                registers,
                freeCount
            );
        }

        private bool TryEmitGuardedClosureTransfer(FunctionDefinition function, int failure)
        {
            if (variables.Count != 0 || owner.receiveScratchRegisters is not null
                || ReadGuardedClosureTransfer(function) is not { } plan)
            {
                return false;
            }

            // No guard can allocate or overwrite an input register. Build
            // the closure in its outgoing position before installing literals
            // which may share registers with its environment.
            int accepted = Label();
            for (int i = 0; i < plan.Tests.Length - 1; i++)
            {
                int next = Label();
                EmitProjectionTest(plan.Tests[i], 0, next);
                JumpTo(accepted);
                Mark(next);
            }

            EmitProjectionTest(plan.Tests[^1], 0, failure);
            Mark(accepted);
            owner.EmitClosureAllocation(plan.FreeCount, function.Arity, 1);
            EmitGeneralClosure(
                plan.Closure,
                heapChecked: true,
                destination: plan.Constants.Length + 1,
                captureRegisters: plan.Registers
            );
            for (int i = plan.Constants.Length - 1; i >= 0; i--)
            {
                owner.EmitConstant(plan.Constants[i], i + 1);
            }

            EmitPreparedTail(plan.Target, location);

            return true;
        }

        private bool TryEmitSpreadEffect(FunctionDefinition function)
        {
            if (!function.IsRecursiveListMapper || function.IsStrictRecursiveListMapper || !CanEmitClosedTryTuple(function)
                || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Variable item], Tail: Erlang.Pattern.Variable rest }],
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Call { Arguments: [var parameter, Expr.List { Tail: null, Items: [.., Expr.Variable current] } data] } effect,
                            Expr.Call advance
                        ]
                    }
                },
                { Guard: null, Patterns: [var empty], Body: Expr.Literal { Value: Nil } },
                { Guard: null, Body: Expr.Call rejected }]
                || !IsEmptyListPattern(empty) || !IsRecursiveListGeneratorFailure(rejected)
                || !DistinctBindings(item, rest) || current.Name != item.Name
                || !MatchesVariables(advance.Arguments, rest) || advance.Function != function.Name
                || !HasOrdinaryClosedTryTarget(advance) || !BindActionCall(ref effect)
                || !TryFoldSourceConstant(parameter, out var constant))
            {
                return false;
            }

            var prefix = new List<Term>();
            foreach (var element in data.Items.SkipLast(1))
            {
                if (!TryFoldSourceConstant(element, out var literal))
                {
                    return false;
                }

                prefix.Add(literal);
            }

            int end = Label();
            owner.EmitNonemptyList(0, end);
            EmitFrameAllocation(1, 1, data.Items.Count * ConsHeapWords);
            owner.EmitListParts(
                0,
                XRegisterTag,
                0,
                YRegisterTag,
                0
            );
            EmitFormatCons(
                XRegisterTag,
                0,
                null,
                0,
                prefix.Count == 0 ? 1 : 0
            );
            for (int i = prefix.Count - 1; i >= 0; i--)
            {
                EmitBranchCons(() => owner.LiteralOperand(prefix[i]), 0, i == 0 ? 1 : 0);
            }

            owner.EmitConstant(constant, 0);
            var at = EmitBranchCall(effect, location);
            ReloadOutgoingY(0, 0);
            EmitProtectedProjectionTail(advance, 1, at);
            EmitRecursiveListMappingEnd(function, end);

            return true;
        }
    }
}
