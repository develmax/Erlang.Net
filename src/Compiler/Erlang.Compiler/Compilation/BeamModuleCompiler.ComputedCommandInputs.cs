using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitComputedCommandInputs(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || owner.receiveScratchRegisters is not null)
            {
                return false;
            }

            if (function.Arity == 2)
            {
                return TryEmitComparedArithmetic(function, failure);
            }

            if (function.Arity != 1 || function.Clauses.Count < 3)
            {
                return false;
            }

            var rows = new SortedDictionary<Atom, Action>(AtomDispatchOrder);
            bool computed = false;
            foreach (var row in function.Clauses)
            {
                if (row is not { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom command }] }
                    || rows.ContainsKey(command))
                {
                    return false;
                }

                if (TryFoldSourceConstant(row.Body, out var result))
                {
                    rows.Add(command, () => owner.EmitLiteralReturn(result));
                    continue;
                }

                if (row.Body is Expr.Call forward && BindActionCall(ref forward) && TryReadStartConstants(forward, out var inputs))
                {
                    rows.Add(
                        command,
                        () =>
                    {
                        foreach (var (position, literal) in inputs.AsEnumerable().Reverse())
                        {
                            if (position != 0 || !command.Equals(literal))
                            {
                                owner.EmitConstant(literal, position);
                            }
                        }

                        EmitPreparedTail(forward, location);
                    }
                    );
                    continue;
                }

                if (row.Body is not Expr.Sequence
                    {
                        Items: [
                        Expr.Call setup,
                        Expr.Call
                        {
                            Arguments: [var kind, Expr.Tuple
                            {
                                Items: [
                            Expr.Call { Arguments: [Expr.List { Tail: null, Items: [Expr.Call { Arguments: [] } read] }] } first,
                            _, ..
                        ]
                            } product]
                        } combine,
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable value,
                            Value: Expr.Binary
                            {
                                Operator: ErlangOperators.Plus or ErlangOperators.Minus or ErlangOperators.Multiply,
                                Left: Expr.Call project, Right: Expr.Literal constant
                            } arithmetic
                        },
                        Expr.Call { Arguments: [var a, Expr.Variable passed, var b] } write
                    ]
                    }
                    || !TryReadStartConstants(setup, out _) || !BindActionCall(ref setup) || !BindActionCall(ref combine)
                    || !TryFoldSourceConstant(kind, out var selector) || !TryReadStartConstants(project, out _)
                    || !BindActionCall(ref project) || !BindActionCall(ref write) || !TryFoldSourceConstant(a, out var left)
                    || !TryFoldSourceConstant(b, out var right) || IsWildcard(value) || value.Name != passed.Name
                    || read.Function is not (AutoImportNames.Node or AutoImportNames.Self) || !owner.ResolvesErlangBif(read)
                    || product.Items.Count >= FirstReservedXRegister
                    || !BindActionCall(ref first) && !(first.Function == ErlangHashNames.Improved && owner.ResolvesErlangBif(first)))
                {
                    return false;
                }

                var calls = new List<Expr.Call>();
                foreach (var operand in product.Items.Skip(1))
                {
                    if (operand is not Expr.Call { DynamicRemote: false, Arguments: [] } call
                        || !IsOrdinaryProducer(call) && !(call.Function == ErlangClockNames.UniqueInteger && owner.ResolvesErlangBif(call)))
                    {
                        return false;
                    }

                    calls.Add(call);
                }

                computed = true;
                rows.Add(
                    command,
                    () =>
                {
                    // Save each operand before evaluating the next one,
                    // never hoisting a time, identity or process lookup.
                    int slots = calls.Count;
                    EmitFrameAllocation(0, slots);
                    EmitFrameInitialization(0, slots);
                    var at = EmitConstantInputEffect(setup, location);
                    EmitOwnedRecordHeap(ConsHeapWords, 0);
                    EmitZeroGuardBif(read.Function, 0);
                    EmitFormatCons(
                        XRegisterTag,
                        0,
                        null,
                        0,
                        0
                    );
                    at = EmitBranchCall(first, at);
                    for (int i = 0; i < calls.Count; i++)
                    {
                        SaveOutgoingX(0, slots - 1 - i);
                        at = EmitBranchCall(calls[i], at);
                    }

                    EmitOwnedRecordHeap(product.Items.Count + 1, 1);
                    owner.EmitTupleHeader(XRegisterTag, product.Items.Count, 1);
                    for (int i = slots - 1; i >= 0; i--)
                    {
                        owner.Operand(YRegisterTag, i);
                    }

                    owner.Operand(XRegisterTag, 0);
                    EmitRangeTrim(slots, 0);
                    owner.EmitConstant(selector, 0);
                    at = EmitBranchCall(combine, at);
                    at = EmitConstantInputEffect(project, at);
                    EmitCursorArithmetic(arithmetic, 1, ref at);
                    owner.Operand(XRegisterTag, 0);
                    owner.LiteralOperand(constant.Value);
                    owner.Operand(XRegisterTag, 1);
                    owner.EmitConstant(right, 2);
                    owner.EmitConstant(left, 0);
                    EmitProtectedProjectionTail(write, 0, at);
                }
                );
            }

            if (!computed)
            {
                return false;
            }

            var blocks = rows.Reverse().Select(row => (row.Key, row.Value, Label: Label())).ToArray();
            EmitLiteralBranches(0, failure, blocks.Select(entry => ((Term)entry.Key, entry.Label)).ToArray());
            foreach (var (_, emit, label) in blocks)
            {
                Mark(label);
                emit();
            }

            return true;
        }

        private bool TryEmitComparedArithmetic(FunctionDefinition function, int failure)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom inspect }, Erlang.Pattern.Variable expected],
                    Body: Expr.Case
                    {
                        Value: Expr.Call read, Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple
                            {
                                Items: [
                                Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable old
                            ]
                            }], Body: var matched
                        },
                        { Guard: null, Patterns: [var fallback], Body: var missed }
                        ]
                    }
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom update }, Erlang.Pattern.Variable input],
                    Body: Expr.Call
                    {
                        Arguments: [
                        var prefix,
                        Expr.Binary
                        {
                            Operator: ErlangOperators.Remainder or ErlangOperators.IntegerDivide,
                            Left: Expr.Binary
                            {
                                Operator: ErlangOperators.Plus or ErlangOperators.Minus or ErlangOperators.Multiply,
                                Left: Expr.Variable operand, Right: Expr.Literal delta
                            } operation,
                            Right: Expr.Literal modulus
                        } reduce,
                        var suffix
                    ]
                    } write
                }]
                || inspect.Equals(update) || !IsEffectWildcard(fallback) || IsWildcard(expected) || expected.Name != old.Name
                || IsWildcard(input) || input.Name != operand.Name || !TryReadStartConstants(read, out _)
                || !TryFoldSourceConstant(prefix, out var left) || !TryFoldSourceConstant(suffix, out var right)
                || !TryFoldSourceConstant(matched, out var accepted) || !TryFoldSourceConstant(missed, out var rejected)
                || !BindActionCall(ref read) || !BindActionCall(ref write))
            {
                return false;
            }

            int calculate = Label();
            int compare = Label();
            int unequal = Label();
            EmitLiteralBranches(
                0,
                failure,
                (inspect, compare),
                (update, calculate)
            );
            Mark(calculate);
            var at = location;
            EmitCursorArithmetic(operation, 2, ref at);
            owner.Operand(XRegisterTag, 1);
            owner.LiteralOperand(delta.Value);
            owner.Operand(XRegisterTag, 0);
            EmitCursorArithmetic(reduce, 1, ref at);
            // Arithmetic success proves a number. The integer-only
            // operation still has its own failure edge for a float.
            owner.EmitTypedRegister(0, NumberTypeBits);
            owner.LiteralOperand(modulus.Value);
            owner.Operand(XRegisterTag, 1);
            owner.EmitConstant(right, 2);
            owner.EmitConstant(left, 0);
            EmitPreparedTail(write, at);
            Mark(compare);
            EmitFrameAllocation(2, 1);
            SaveOutgoingX(1, 0);
            EmitConstantInputEffect(read, location);
            EmitDetailRecordTest(
                0,
                2,
                tag,
                unequal
            );
            owner.EmitTuplePart(0, 1, 0);
            owner.Op(ExactEqualTest, LabelTag, unequal);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(YRegisterTag, 0);
            owner.EmitConstant(accepted, 0);
            owner.EmitFrameReturn(1);
            Mark(unequal);
            owner.EmitConstant(rejected, 0);
            owner.EmitFrameReturn(1);

            return true;
        }
    }
}
