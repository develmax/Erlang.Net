using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitRecordClosureFallback(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not
                [
                {
                    Guard: null,
                    Patterns: [AliasPattern alias, Erlang.Pattern.Variable direct, Erlang.Pattern.Variable context],
                    Body: Expr.Case
                    {
                        Value: Expr.Variable selected, Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Literal literal],
                            Body: Expr.Call first
                        },
                        {
                            Guard: null, Patterns: [var any],
                            Body: Expr.Sequence
                            {
                                Items: [
                                        Expr.Match { Pattern: Erlang.Pattern.Variable result, Value: Expr.Call compute },
                                        Expr.Call { Arguments: [Expr.Fun { SelfName: null } closure, Expr.Variable use] } finish]
                            }
                        }]
                    }
                }] || !TryReadPatternAlias(alias, out var original, out var pattern)
                || pattern is not Erlang.Pattern.Tuple tuple || !ReadOnlyField(tuple, out int index, out var tag)
                || tuple.Items[index] is not Erlang.Pattern.Variable binding || binding.Name != selected.Name
                || !IsEffectWildcard(any) || !DistinctBindings(
                    original,
                    direct,
                    context,
                    binding,
                    result
                )
                || !MatchesVariables(first.Arguments, direct, context) || !MatchesVariables(compute.Arguments, binding, context)
                || result.Name != use.Name || !TryResolveOrdinaryCallTarget(first, out var directModule)
                || !TryResolveOrdinaryCallTarget(compute, out var module) || !TryResolveOrdinaryCallTarget(finish, out var target)
                || parentFunction is null || closure.Clauses.Count == 0 || closure.Clauses[0].Patterns.Count >= BeamWire.MaximumArity)
            {
                return false;
            }

            var visible = new[] { original, direct, context, binding, result }
                .ToDictionary(item => item.Name, _ => (Term)Nil.Value, StringComparer.Ordinal);
            var captures = ClosureCaptures.Capture(closure, visible);
            if (captures.Count != 1 || !captures.ContainsKey(original.Name))
            {
                return false;
            }

            int failed = owner.nextLabel - 2;
            int other = Label();
            owner.EmitRecordTest(
                failed,
                XRegisterTag,
                0,
                tag,
                tuple.Items.Count
            );
            owner.EmitTuplePart(0, index, 3);
            owner.Op(ExactEqualTest, LabelTag, other);
            owner.Operand(XRegisterTag, 3);
            owner.LiteralOperand(literal.Value);
            owner.MoveToX0(XRegisterTag, 1);
            owner.MoveRegister(
                XRegisterTag,
                2,
                XRegisterTag,
                1
            );
            EmitRegisterTailTarget(first with { Module = directModule }, 2);
            Mark(other);
            EmitFrameAllocation(4, 1);
            SaveOutgoingX(0, 0);
            owner.MoveRegister(
                XRegisterTag,
                2,
                XRegisterTag,
                1
            );
            owner.MoveToX0(XRegisterTag, 3);
            var at = EmitBranchCall(compute with { Module = module }, location);
            owner.EmitClosureAllocation(captures.Count, 1, 1);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            var saved = variables;
            variables = new(StringComparer.Ordinal) { [original.Name] = 0 };
            EmitGeneralClosure(closure, heapChecked: true);
            variables = saved;
            EmitPreparedFrameTail(new EntryCall(
                finish,
                target,
                [],
                []
            ), at, 1);

            return true;
        }

        private bool TryEmitTupleProjectionRelay(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is { SelfName: not null } or { GuardFailure: not null }
                || function.Arity < 2 || function.Clauses is not
                [
                { Guard: null, Patterns: [Erlang.Pattern.Tuple tuple, ..], Body: Expr.Call call } accepted,
                { Guard: null, Body: Expr.Variable result } fallback
                ]
                || !HasUnconditionalParameters(fallback)
                || tuple.Items.Any(field => field is not Erlang.Pattern.Variable)
                || accepted.Patterns.Skip(1).Any(field => field is not Erlang.Pattern.Variable)
                || tuple.Items.Count == 0 || call.Arguments.Count != function.Arity)
            {
                return false;
            }

            var names = new HashSet<string>(StringComparer.Ordinal);
            var input = accepted.Patterns.Skip(1).Cast<Erlang.Pattern.Variable>().ToArray();
            if (!BindOnce(names, input))
            {
                return false;
            }

            var used = call.Arguments.OfType<Expr.Variable>().Select(value => value.Name).ToHashSet(StringComparer.Ordinal);
            if (used.Count != function.Arity)
            {
                return false;
            }

            int field = -1;
            string? key = null;
            for (int i = 0; i < tuple.Items.Count; i++)
            {
                var name = (Erlang.Pattern.Variable)tuple.Items[i];
                if (IsEffectWildcard(name))
                {
                    continue;
                }

                if (!BindOnce(names, name))
                {
                    return false;
                }

                if (used.Contains(name.Name))
                {
                    if (key is not null)
                    {
                        return false;
                    }

                    key = name.Name;
                    field = i;
                }
            }

            int returned = Array.FindIndex(
                fallback.Patterns.ToArray(),
                pattern =>
                pattern is Erlang.Pattern.Variable arg && arg.Name == result.Name && !IsEffectWildcard(arg)
            );
            if (returned < 0 || key is null || ReadEntryCall(call, [key, .. input.Select(item => item.Name)]) is not { } target)
            {
                return false;
            }

            // The fallback observes the untouched arguments. Only the
            // success edge overwrites X0, after both shape tests.
            int reject = Label();
            EmitTupleArityGuard(0, tuple.Items.Count, reject);
            owner.EmitTuplePart(0, field, 0);
            EmitRegisterTailCall(target);
            Mark(reject);
            if (returned != 0)
            {
                owner.MoveToX0(XRegisterTag, returned);
            }

            owner.instructions.WriteByte(Return);

            return true;
        }
    }
}
