using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record CallbackTable(
            List<(Term Key, Expr.FunctionReference Reference, int Entry)> Items,
            Expr.Call Prepare,
            Expr.Call Tail
        );

        private CallbackTable? ReadCallbackTable(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.Variable saved, Pattern.Variable input],
                    Body: Expr.Sequence
                    {
                        Items: [
                    Expr.Match { Pattern: Pattern.Variable bound, Value: Expr.List { Tail: null, Items: var rows } },
                    Expr.Call
                        {
                            Arguments: [Expr.Variable table, Expr.Variable context,
                        Expr.Call { Arguments: [Expr.Variable argument] } prepare]
                        } tail]
                    }
                }]
                || !DistinctBindings(saved, input, bound) || bound.Name != table.Name || saved.Name != context.Name
                || argument.Name != input.Name || rows.Count == 0 || rows.Count >= FirstReservedXRegister - 1
                || !TryResolveOrdinaryCallTarget(prepare, out _) || !TryResolveOrdinaryCallTarget(tail, out _))
            {
                return null;
            }

            var items = new List<(Term, Expr.FunctionReference, int)>();
            foreach (var row in rows)
            {
                if (row is not Expr.Tuple { Items: [Expr.Literal key, Expr.FunctionReference reference] }
                    || !entries.TryGetValue((reference.Name, reference.Arity), out int entry))
                {
                    return null;
                }

                items.Add((key.Value, reference, entry));
            }

            return new CallbackTable(items, prepare, tail);
        }

        private void EmitCallbackTable(CallbackTable plan)
        {
            // Resolve callbacks left to right. Build the spine from the end,
            // reusing each dead callback register for its pair and the next cons.
            static int Register(int i) => i == 0 ? 0 : i + 1;

            var rows = plan.Items;
            owner.Op(AllocateHeap, BeamWire.UnsignedTag, 2);
            owner.EmitClosureHeap(rows.Count * (3 + ConsHeapWords), 2, rows.Count);
            SaveOutgoingX(0, 1);
            for (int i = 0; i < rows.Count; i++)
            {
                owner.EmitDeclaredFunctionReference(rows[i].Reference, rows[i].Entry, Register(i));
            }

            for (int i = rows.Count - 1; i >= 0; i--)
            {
                int register = Register(i);
                owner.EmitTupleHeader(XRegisterTag, 2, register);
                owner.LiteralOperand(rows[i].Key);
                owner.Operand(XRegisterTag, register);
                owner.Op(PutList, XRegisterTag, register);
                if (i + 1 < rows.Count)
                {
                    owner.Operand(XRegisterTag, Register(i + 1));
                }
                else
                {
                    owner.LiteralOperand(Nil.Value);
                }

                owner.Operand(i == 0 ? YRegisterTag : XRegisterTag, register);
            }

            owner.MoveToX0(XRegisterTag, 1);
            var at = EmitBranchCall(plan.Prepare, location);
            ReloadOutgoingY(1, 1);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                2
            );
            ReloadOutgoingY(0, 0);
            EmitBranchTail(plan.Tail, 2, at);
        }

        private bool TryEmitCallbackChain(FunctionDefinition function)
        {
            if (function.Clauses is not [{ Guard: null, Patterns: [Pattern.Variable initial], Body: Expr.Sequence sequence }]
                || initial.Name == VariableScopeNames.Wildcard || sequence.Items.Count < 2)
            {
                return false;
            }

            var calls = new List<(Expr.Call Call, Expr.FunctionReference Reference, int Entry, Term Constant)>();
            var bindings = new HashSet<string>(StringComparer.Ordinal) { initial.Name };
            string prior = initial.Name;
            for (int index = 0; index < sequence.Items.Count; index++)
            {
                var item = sequence.Items[index];
                string? result = null;
                if (index + 1 != sequence.Items.Count)
                {
                    if (item is not Expr.Match { Pattern: Pattern.Variable variable } match
                        || variable.Name == VariableScopeNames.Wildcard || !bindings.Add(variable.Name))
                    {
                        return false;
                    }

                    result = variable.Name;
                    item = match.Value;
                }

                if (item is not Expr.Call { Arguments: [Expr.Variable value, Expr.FunctionReference reference, Expr.Literal constant] } call
                    || value.Name != prior || !TryResolveOrdinaryCallTarget(call, out _)
                    || !entries.TryGetValue((reference.Name, reference.Arity), out int entry))
                {
                    return false;
                }

                calls.Add((call, reference, entry, constant.Value));
                prior = result ?? prior;
            }

            var at = location;
            for (int index = 0; index < calls.Count; index++)
            {
                var (call, reference, entry, constant) = calls[index];
                if (index == 0)
                {
                    owner.Op(AllocateHeap, BeamWire.UnsignedTag, 0);
                    owner.EmitClosureHeap(0, 1, 1);
                }
                else
                {
                    owner.EmitClosureAllocation(0, 1, 1);
                }

                owner.EmitDeclaredFunctionReference(reference, entry, 1);
                owner.EmitConstant(constant, 2);
                if (index + 1 == calls.Count)
                {
                    EmitBranchTail(call, 0, at);
                }
                else
                {
                    at = EmitBranchCall(call, at);
                }
            }

            return true;
        }

        private bool TryEmitNestedFunctionReferenceTail(FunctionDefinition function)
        {
            if (owner.ModuleOptimizationDisabled || !owner.SsaTypeInferenceEnabled || function.Clauses is not
                [
                {
                    Guard: null, Patterns: [Pattern.Variable input], Body: Expr.Call
                    {
                        Arguments: [Expr.Call
                        {
                            Arguments: [Expr.FunctionReference reference, var seed, Expr.Variable forwarded]
                        } producer]
                    } continuation
                }
                ] || input.Name == VariableScopeNames.Wildcard || input.Name != forwarded.Name
                || !AttributeLiteral.TryNormalizeConstant(seed, out Term constant)
                || !entries.TryGetValue((reference.Name, reference.Arity), out int entry)
                || ReadEntryCall(producer, [input.Name], allowFunctionArgument: true) is not { } ordinary
                || ReadEntryCall(continuation, [], preparedOperand: 0) is not { } tail)
            {
                return false;
            }

            owner.Op(AllocateHeap, BeamWire.UnsignedTag, 0);
            owner.EmitClosureHeap(0, 1, 1);
            owner.EmitDeclaredFunctionReference(reference, entry, 1);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                2
            );
            owner.MoveRegister(
                XRegisterTag,
                1,
                XRegisterTag,
                0
            );
            owner.EmitConstant(constant, 1);
            owner.EmitCallLine(producer, location);
            Call(ordinary.Module, producer.Function, producer.Arguments.Count);
            EmitPreparedFrameTail(tail, CallLocation(producer, location), 0);

            return true;
        }
    }
}
