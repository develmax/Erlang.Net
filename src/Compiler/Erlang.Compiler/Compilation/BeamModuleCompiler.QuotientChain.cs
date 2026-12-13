using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitQuotientChain(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null
                || function.IsInlineFailure || function.Arity != 1 || owner.IsDeclaredNative((function.Name, 1))
                || function.Clauses is not [{ Guard: null, Patterns: [Erlang.Pattern.Variable input], Body: var body }]
                || IsWildcard(input))
                return false;

            if (body is Expr.Call
                {
                    Arguments: [Expr.Binary
                    {
                        Operator: ErlangOperators.Minus or ErlangOperators.Plus,
                        Left: Expr.Call
                        {
                            Module: ErlangModuleNames.Module, DynamicRemote: false, Arguments: [],
                            Function: ErlangClockNames.MonotonicTime or ErlangClockNames.SystemTime or ErlangClockNames.TimeOffset
                        } read,
                        Right: Expr.Variable rhs
                    } operatorValue]
                } convert && rhs.Name == input.Name && TryResolveOrdinaryCallTarget(convert, out _))
            {
                EmitFrameAllocation(1, 1);
                SaveOutgoingX(0, 0);
                var at = EmitBranchCall(read, location);
                owner.EmitArithmeticLine(operatorValue.SourceLine, ref at);
                EmitChainArithmetic(operatorValue.Operator, 1);
                owner.EmitTypedRegister(0, IntegerTypeBits);
                owner.Operand(YRegisterTag, 0);
                owner.Operand(XRegisterTag, 0);
                EmitProtectedProjectionTail(convert, 1, at);

                return true;
            }

            if (body is not Expr.Sequence { Items: [_, .., Expr.Tuple { Items.Count: >= 2 } tuple] } sequence)
                return false;

            var statements = sequence.Items.SkipLast(1).ToArray();
            bool framed = false;
            string root = input.Name;
            Func<BeamSourceLocation>? setup = null;
            if (statements[0] is Expr.Match
                {
                    Pattern: Erlang.Pattern.Variable seed,
                    Value: Expr.Call
                    {
                        Module: null, DynamicRemote: false,
                        Arguments: [Expr.Binary
                        {
                            Operator: ErlangOperators.Plus or ErlangOperators.Minus,
                            Left: Expr.Variable rootInput,
                            Right: Expr.Call
                            {
                                Module: ErlangModuleNames.Module, DynamicRemote: false, Arguments: [],
                                Function: ErlangClockNames.TimeOffset or ErlangClockNames.SystemTime or ErlangClockNames.MonotonicTime
                            } clock
                        } change]
                    } initialize
                } && rootInput.Name == input.Name && DistinctBindings(input, seed)
                && localFunctions.TryGetValue((initialize.Function, 1), out var transform)
                && !owner.IsDeclaredNative((initialize.Function, 1)) && !transform.IsInlineFailure
                && transform.Clauses.All(row => row.Body is Expr.Call
                { Module: ErlangModuleNames.Module, DynamicRemote: false, Function: ErlangClockNames.Convert, Arguments.Count: 3 }))
            {
                framed = true;
                root = seed.Name;
                statements = statements.Skip(1).ToArray();
                setup = () =>
                {
                    EmitFrameAllocation(1, 1);
                    SaveOutgoingX(0, 0);
                    var at = EmitBranchCall(clock, location);
                    owner.EmitArithmeticLine(change.SourceLine, ref at);
                    EmitChainArithmetic(change.Operator, 1);
                    owner.Operand(YRegisterTag, 0);
                    owner.Operand(XRegisterTag, 0);
                    owner.Operand(XRegisterTag, 0);
                    EmitRangeTrim(1, 0);

                    return EmitBranchCall(initialize, at);
                };
            }

            // Build the dependency order first. A successful integer div/rem
            // also proves its dividend is integral on subsequent uses.
            var names = new Dictionary<string, int>(StringComparer.Ordinal) { [root] = 0 };
            var steps = new List<(int Source, Expr.Binary Operation, Integer Divisor)>();
            foreach (var statement in statements)
            {
                if (statement is not Expr.Match { Pattern: Erlang.Pattern.Variable variable, Value: var expression }
                    || IsWildcard(variable) || variable.Name == input.Name || expression is not Expr.Binary
                    || Read(expression) is not int position || !names.TryAdd(variable.Name, position))
                    return false;
            }

            var results = new List<int>();
            foreach (var item in tuple.Items)
            {
                if (Read(item) is not int position)
                    return false;

                results.Add(position);
            }

            if (steps.Count < 2 || steps.Count + 1 >= FirstReservedXRegister)
                return false;

            var uses = new int[steps.Count + 1];
            foreach (var step in steps)
                uses[step.Source]++;

            foreach (int result in results)
                uses[result]++;

            if (uses.Any(count => count == 0))
                return false;

            int? Read(Expr expression)
            {
                if (expression is Expr.Variable variable && names.TryGetValue(variable.Name, out int index))
                    return index;

                if (expression is not Expr.Binary
                    {
                        Operator: ErlangOperators.IntegerDivide or ErlangOperators.Remainder,
                        Left: var dividend, Right: Expr.Literal { Value: Integer divisor }
                    } binary || divisor.Value <= 0 || divisor.Value > long.MaxValue || Read(dividend) is not int slot)
                    return null;

                steps.Add((slot, binary, divisor));

                return steps.Count;
            }

            var previous = setup?.Invoke() ?? location;
            int live = 1;
            var registers = new int[uses.Length];
            var bounds = new long?[uses.Length];
            for (int i = 0; i < steps.Count; i++)
            {
                var (source, operation, divisor) = steps[i];
                owner.EmitArithmeticLine(operation.SourceLine, ref previous);
                EmitChainArithmetic(operation.Operator, live);
                if (i == 0 && !framed)
                    owner.Operand(XRegisterTag, registers[source]);
                else
                    owner.EmitTypedRegister(
                        registers[source],
                        IntegerTypeBits,
                        -bounds[source],
                        bounds[source]
                    );

                owner.LiteralOperand(divisor);
                int target = --uses[source] == 0 ? registers[source] : live++;
                registers[i + 1] = target;
                owner.Operand(XRegisterTag, target);
                if (operation.Operator == ErlangOperators.Remainder)
                    bounds[i + 1] = (long)divisor.Value - 1;
                else if (bounds[source] is long limit)
                    bounds[i + 1] = limit / (long)divisor.Value;
            }

            EmitOwnedRecordHeap(results.Count + 1, live);
            owner.EmitTupleHeader(XRegisterTag, results.Count);
            foreach (int item in results)
                owner.Operand(XRegisterTag, registers[item]);

            if (framed)
                owner.EmitFrameReturn(0);
            else
                owner.instructions.WriteByte(BeamEmissionFormat.Return);

            return true;
        }

        private void EmitChainArithmetic(string operation, int live)
        {
            owner.Op(GcBifTwo, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, live);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, operation, 2));
        }
    }
}
