using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // The guard protects creation of the closure. Its captured variable
        // retains that proof only if no inner parameter rebinds the name.
        private bool HasGuardedListCapture(FunctionDefinition function, int index)
        {
            if (!CanUseEntryTypeFacts() || owner.IsDeclaredNative((function.Name, function.Arity)))
            {
                return false;
            }

            return HasOnlyLocalCalls(
                function,
                function.Arity,
                (caller, call) =>
            {
                if (call.Arguments[index] is not Expr.Variable use || caller.Clauses is not [
                    { Guard: { } guard, Body: Expr.Sequence sequence } row
                ] || !HasUnconditionalParameters(row)
                    || !row.Patterns.OfType<Erlang.Pattern.Variable>().Any(arg => arg.Name == use.Name)
                    || !PredicateConjuncts(guard).Any(test => IsDirectStateBif(test, AutoImportNames.IsList, use.Name)))
                {
                    return false;
                }

                return sequence.Items.Any(value => value is Expr.Match
                {
                    Value: Expr.Fun
                    {
                        SelfName: null, Clauses: [{ Body: Expr.Call forwarded } closure]
                    }
                } && ReferenceEquals(forwarded, call)
                    && !closure.Patterns.SelectMany(Semantics.Variables).Contains(use.Name));
            }
            );
        }

        // A run of local references and a single capture share one heap
        // check. External references are literals and need no allocation.
        // Preserve the input before placing a literal in its register.
        private bool TryEmitCallbackSequence(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                { Body: Expr.Sequence { Items: var steps } } clause
            ] || function.Arity is < 1 or > 3 || !HasUnconditionalParameters(clause)
                || steps.Count != (function.Arity == 1 ? 3 : 4)
                || steps[^1] is not Expr.Call call || !HasOrdinaryClosedTryTarget(call)
                || call.Arguments.Count != (function.Arity == 1 ? 4 : 6)
                || call.Arguments[0] is not Expr.Variable input || !TryFoldSourceConstant(call.Arguments[1], out var literal))
            {
                return false;
            }

            var args = clause.Patterns.Cast<Erlang.Pattern.Variable>().ToArray();
            if (!DistinctBindings(args) || input.Name != args[0].Name
                || args.Length > 1 && (call.Arguments[^1] is not Expr.Variable last || last.Name != args[^1].Name))
            {
                return false;
            }

            if (clause.Guard is { } guard)
            {
                var tests = PredicateConjuncts(guard).ToArray();
                if (tests.Length != args.Length || tests.Where((expr, i) => !IsUnaryBif(expr, AutoImportNames.IsList, args[i])).Any())
                {
                    return false;
                }
            }

            var bindings = args.ToList();
            List<Expr> expressions = [];
            for (int i = 0; i + 1 < steps.Count; i++)
            {
                if (steps[i] is not Expr.Match { Pattern: Erlang.Pattern.Variable name, Value: var expression }
                    || call.Arguments[i + 2] is not Expr.Variable argument || name.Name != argument.Name)
                {
                    return false;
                }

                bindings.Add(name);
                expressions.Add(expression);
            }

            if (!DistinctBindings(bindings.ToArray()) || ReadExternalFunctionLiteral(expressions[0]) is not { } first)
            {
                return false;
            }

            var second = ReadExternalFunctionLiteral(expressions[1]);
            int functions = 0;
            List<Action> create = [];
            if (second is null && !ReadReference(expressions[1], args.Length == 2 ? 2 : 3))
            {
                return false;
            }

            if (args.Length == 2 && !ReadReference(expressions[2], 4))
            {
                return false;
            }

            if (args.Length == 3)
            {
                var bound = bindings.ToDictionary(variable => variable.Name, _ => (Term)Nil.Value);
                if (expressions[2] is not Expr.Fun { SelfName: null } closure)
                {
                    return false;
                }

                bound.Remove(bindings[^1].Name);
                var captured = ClosureCaptures.Capture(closure, bound);
                if (captured.Count != 1 || !captured.ContainsKey(args[1].Name))
                {
                    return false;
                }

                functions++;
                create.Add(() => EmitGeneralClosure(
                    closure,
                    heapChecked: true,
                    destination: 4,
                    captureRegisters: new Dictionary<string, int> { [args[1].Name] = 1 }
                ));
            }

            if (clause.Guard is not null)
            {
                for (int i = 0; i < args.Length; i++)
                {
                    EmitProjectionTest(IsList, i, failure);
                }
            }

            if (functions > 0)
            {
                owner.EmitClosureAllocation(args.Length == 3 ? 1 : 0, args.Length, functions);
                foreach (var emit in create)
                {
                    emit();
                }
            }

            if (args.Length > 1 && second is not null)
            {
                owner.EmitConstant(second, 3);
            }
            else if (args.Length == 2)
            {
                owner.MoveRegister(
                    XRegisterTag,
                    2,
                    XRegisterTag,
                    3
                );
            }

            if (args.Length == 3)
            {
                owner.MoveRegister(
                    XRegisterTag,
                    2,
                    XRegisterTag,
                    5
                );
            }

            owner.EmitConstant(first, 2);
            if (args.Length == 1 && second is not null)
            {
                owner.EmitConstant(second, 3);
            }
            else if (args.Length == 2)
            {
                owner.MoveRegister(
                    XRegisterTag,
                    1,
                    XRegisterTag,
                    5
                );
            }

            owner.EmitConstant(literal, 1);
            EmitPreparedTail(call, location);

            return true;

            bool ReadReference(Expr item, int destination)
            {
                if (item is not Expr.FunctionReference reference || !entries.TryGetValue((reference.Name, reference.Arity), out int entry))
                {
                    return false;
                }

                functions++;
                create.Add(() => owner.EmitDeclaredFunctionReference(reference, entry, destination));

                return true;
            }
        }
    }
}
