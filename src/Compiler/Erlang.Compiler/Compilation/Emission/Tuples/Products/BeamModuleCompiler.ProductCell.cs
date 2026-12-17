using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // A single tuple cell is built into a register freed by its last
        // field. Repeated uses of any field still read the original operand.
        private void EmitProductCell(
            IReadOnlyList<(int Input, Term? Constant)> fields,
            int tailTag,
            int tail,
            bool savedTail
        )
        {
            owner.EmitTupleHeader(XRegisterTag, fields.Count);
            foreach (var (input, constant) in fields)
            {
                if (constant is not null)
                {
                    owner.LiteralOperand(constant);
                }
                else if (savedTail && input != 0)
                {
                    owner.Operand(tailTag, tail);
                }
                else
                {
                    owner.Operand(XRegisterTag, input);
                }
            }
            owner.Op(PutList, XRegisterTag, 0);
            owner.Operand(tailTag, tail);
            owner.Operand(XRegisterTag, 0);
        }

        private bool TryEmitProductCellApply(FunctionDefinition function)
        {
            if (owner.ModuleOptimizationDisabled || !owner.SsaTypeInferenceEnabled
                || recursiveClosure is { SelfName: not null } or { GuardFailure: not null }
                || function.Arity == 0 || function.Arity >= FirstReservedXRegister
                || function.Clauses is not [
                {
                    Guard: null, Body: Expr.Apply { Function: Expr.Variable callback } apply
                } row] || !HasUnconditionalParameters(row) || apply.Arguments.Count >= FirstReservedXRegister)
            {
                return false;
            }

            var inputs = row.Patterns.Cast<Erlang.Pattern.Variable>().Select(item => item.Name).ToArray();
            int target = Array.IndexOf(inputs, callback.Name);
            if (target <= 0 || callback.Name == VariableScopeNames.Wildcard)
            {
                return false;
            }

            int tail = -1;
            IReadOnlyList<(int Input, Term? Constant)>? fields = null;
            var used = new HashSet<int> { target };
            var moves = new List<(int Destination, int Source)>();
            for (int i = 0; i < apply.Arguments.Count; i++)
            {
                int source;
                if (apply.Arguments[i] is Expr.Variable arg && arg.Name != VariableScopeNames.Wildcard)
                {
                    source = Array.IndexOf(inputs, arg.Name);
                    if (source <= 0 || !used.Add(source))
                    {
                        return false;
                    }
                }
                else if (fields is null && apply.Arguments[i] is Expr.List
                {
                    Items: [Expr.Tuple tuple], Tail: Expr.Variable rest
                } && rest.Name != VariableScopeNames.Wildcard && Array.IndexOf(inputs, rest.Name) is int slot && slot > 0
                    && ReadSerialTupleFields(tuple, inputs) is { } product && product.Any(field => field.Input == 0))
                {
                    tail = slot;
                    fields = product;
                    source = 0;
                }
                else
                {
                    return false;
                }

                if (source != i)
                {
                    moves.Add((i, source));
                }
            }

            if (fields is null)
            {
                return false;
            }
            if (target != apply.Arguments.Count)
            {
                moves.Add((apply.Arguments.Count, target));
            }

            EmitFrameAllocation(function.Arity, 0, 1 + fields.Count + ConsHeapWords);
            EmitProductCell(
                fields,
                XRegisterTag,
                tail,
                false
            );
            owner.EmitOrderedTailMoves(moves, []);
            var at = location;
            owner.EmitArithmeticLine(apply.SourceLine, ref at);
            owner.Op(CallFun, BeamWire.UnsignedTag, apply.Arguments.Count);
            owner.EmitFrameReturn(0);

            return true;
        }

        private bool TryEmitClosureProductSeed(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Arity >= FirstReservedXRegister
                || function.Clauses is not [
                {
                    Guard: null, Patterns: var empty, Body: Expr.Variable pass
                },
                {
                    Guard: null, Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match { Pattern: Erlang.Pattern.Variable binding, Value: Expr.Fun { SelfName: null } lambda },
                        Expr.Match { Pattern: Erlang.Pattern.Variable result, Value: Expr.Call call },
                        Expr.List { Items: [Expr.Tuple tuple], Tail: Expr.Variable rest }]
                    }
                } row]
                || !empty.Any(IsEmptyListPattern) || !IndependentVariables(empty.Where(item => !IsEmptyListPattern(item)))
                || !HasUnconditionalParameters(row) || call.Arguments.Count >= FirstReservedXRegister
                || !TryResolveOrdinaryCallTarget(call, out _))
            {
                return false;
            }

            var parameters = row.Patterns.Cast<Erlang.Pattern.Variable>().ToArray();
            int tail = Array.FindIndex(parameters, parameter => parameter.Name == rest.Name);
            if (!DistinctBindings([.. parameters, binding, result])
                || tail < 0
                || empty[tail] is not Erlang.Pattern.Variable saved || IsWildcard(saved) || pass.Name != saved.Name
                || ReadSerialTupleFields(tuple, [result.Name, rest.Name]) is not { } fields
                || !fields.Any(field => field.Input == 0))
            {
                return false;
            }

            var registers = parameters.Select((parameter, register) => (parameter.Name, register))
                .ToDictionary(field => field.Name, field => field.register, StringComparer.Ordinal);
            var bindings = registers.ToDictionary(field => field.Key, _ => (Term)Nil.Value, StringComparer.Ordinal);
            int captures = ClosureCaptures.Capture(lambda, bindings).Count;
            if (lambda.Clauses.Count == 0 || captures + lambda.Clauses[0].Patterns.Count > BeamWire.MaximumArity)
            {
                return false;
            }

            // The fun destination may overlap a capture, but no still-live
            // argument. The return path retains just the original list tail.
            int destination = -1;
            var constants = new List<(int Destination, Term Value)>();
            for (int i = 0; i < call.Arguments.Count; i++)
            {
                if (call.Arguments[i] is Expr.Variable variable)
                {
                    if (variable.Name == binding.Name && destination < 0)
                    {
                        destination = i;
                    }
                    else if (!registers.TryGetValue(variable.Name, out int input) || input != i)
                    {
                        return false;
                    }
                }
                else if (TryFoldSourceConstant(call.Arguments[i], out var value))
                {
                    constants.Add((i, value));
                }
                else
                {
                    return false;
                }
            }
            if (destination < 0)
            {
                return false;
            }

            int create = Label();
            for (int i = 0; i < empty.Count; i++)
            {
                if (IsEmptyListPattern(empty[i]))
                {
                    owner.EmitNilTest(XRegisterTag, i, create);
                }
            }
            if (tail != 0)
            {
                owner.MoveToX0(XRegisterTag, tail);
            }
            owner.instructions.WriteByte(Return);

            Mark(create);
            owner.Op(AllocateHeap, BeamWire.UnsignedTag, 1);
            owner.EmitClosureHeap(captures, function.Arity, 1);
            SaveOutgoingX(tail, 0);
            EmitGeneralClosure(
                lambda,
                heapChecked: true,
                destination: destination,
                captureRegisters: registers
            );
            owner.EmitOrderedTailMoves([], constants);
            EmitBranchCall(call, location);
            EmitOwnedRecordHeap(1 + fields.Count + ConsHeapWords, 1);
            EmitProductCell(
                fields,
                YRegisterTag,
                0,
                true
            );
            owner.EmitFrameReturn(1);

            return true;
        }
    }
}
