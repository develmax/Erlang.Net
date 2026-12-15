using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // byte_size and max have no call boundary. Keep the measured value
        // in its last-use register until a real call splits the live interval.
        private bool TryEmitClampedSize(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || owner.receiveScratchRegisters is not null
                || function.Clauses is not [{ Guard: null } row] || !HasUnconditionalParameters(row))
            {
                return false;
            }

            Expr body = row.Body;
            Pattern.Variable? binding = null;
            Integer? constant = null;
            if (body is Expr.Sequence
                {
                    Items: [
                Expr.Match { Pattern: Pattern.Variable local, Value: Expr.Literal { Value: Integer number } }, var last]
                })
            {
                if (IsWildcard(local) || FindParameterIndex(row, local.Name) >= 0)
                {
                    return false;
                }

                binding = local;
                constant = number;
                body = last;
            }

            if (body is not Expr.Binary
                {
                    Operator: ErlangOperators.Minus, Left: Expr.Variable original,
                    Right: Expr.Call
                    {
                        Function: AutoImportNames.Max, DynamicRemote: false, Arguments: [
                        Expr.Literal { Value: Integer minimum }, var measured]
                    } maximum
                } difference || !owner.ResolvesErlangBif(maximum) || minimum.Value <= 0 || minimum.Value >= MaximumBitSize
                || FindParameterIndex(row, original.Name) != 0)
            {
                return false;
            }

            Expr.Call? adjustment = null;
            Expr.Binary? first = null;
            Expr.Binary? second = null;
            long lower = 0;
            long upper = 0;
            long offset = 0;
            if (measured is Expr.Binary
                {
                    Operator: ErlangOperators.Minus, Left: Expr.Binary
                    {
                        Operator: ErlangOperators.Minus, Left: var input, Right: var fixedValue
                    } inner, Right: Expr.Call { Arguments: [Expr.Variable key] } call
                } outer)
            {
                if (fixedValue is Expr.Literal { Value: Integer literal } && binding is null)
                {
                    constant = literal;
                }
                else if (fixedValue is not Expr.Variable variable || binding?.Name != variable.Name)
                {
                    return false;
                }

                if (function.Arity != 3 || FindParameterIndex(row, key.Name) != 1
                    || constant is null || constant.Value < 0 || constant.Value >= MaximumBitSize
                    || !HasOrdinaryClosedTryTarget(call)
                    || owner.ReadLiteralIntegerResult(localFunctions[(call.Function, 1)]) is not { } range
                    || range.Lower < 0 || range.Upper > MaximumBitSize - (long)constant.Value)
                {
                    return false;
                }

                (lower, upper) = range;
                offset = (long)constant.Value;
                adjustment = call;
                first = inner;
                second = outer;
                measured = input;
            }
            else if (function.Arity != 2 || binding is not null)
            {
                return false;
            }

            int source = function.Arity - 1;
            if (measured is not Expr.Call
                {
                    Function: AutoImportNames.ByteSize, DynamicRemote: false, Arguments: [Expr.Variable data]
                } size || !owner.ResolvesErlangBif(size) || FindParameterIndex(row, data.Name) != source)
            {
                return false;
            }

            if (HasBinaryLocalArgument(
                function,
                null,
                trackGuardedBinaryInputs: true,
                inputIndex: source,
                trackTaggedResults: true
            ))
            {
                EmitStateByteSize(
                    size,
                    source,
                    function.Arity,
                    source
                );
            }
            else
            {
                owner.EmitCallLine(size, location);
                owner.GcArithmetic(
                    GcBifOne,
                    size.Function,
                    function.Arity,
                    source,
                    (XRegisterTag, source, 0)
                );
            }

            var at = CallLocation(size, location);
            int result = source;
            if (adjustment is not null)
            {
                // Only the initial minuend and the partial difference cross
                // the call. Write directly to Y0 after initializing its GC root.
                EmitFrameAllocation(function.Arity, 2);
                EmitFrameInitialization(0, 1);
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    YRegisterTag,
                    1
                );
                Subtract(first!, function.Arity);
                owner.EmitTypedRegister(
                    source,
                    IntegerTypeBits,
                    0,
                    MaximumBitSize
                );
                owner.LiteralOperand(constant!);
                owner.Operand(YRegisterTag, 0);
                owner.MoveRegister(
                    XRegisterTag,
                    1,
                    XRegisterTag,
                    0
                );
                owner.EmitCallLine(adjustment, at);
                Call(null, adjustment.Function, 1);
                at = CallLocation(adjustment, at);
                Subtract(second!, 1);
                owner.EmitTypedRegister(
                    0,
                    IntegerTypeBits,
                    -offset,
                    MaximumBitSize - offset,
                    YRegisterTag
                );
                owner.EmitTypedRegister(
                    0,
                    IntegerTypeBits,
                    lower,
                    upper
                );
                owner.Operand(XRegisterTag, 0);
                result = 0;
            }

            owner.Op(BifTwo, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, maximum.Function, 2));
            owner.LiteralOperand(minimum);
            owner.EmitTypedRegister(
                result,
                IntegerTypeBits,
                -offset - upper,
                MaximumBitSize - offset - lower
            );
            owner.Operand(XRegisterTag, result);
            Subtract(difference, result + 1);
            int tag = adjustment is null ? XRegisterTag : YRegisterTag;
            int baseIndex = adjustment is null ? 0 : 1;
            if (HasGuardedMinuend(function))
            {
                owner.EmitTypedRegister(
                    baseIndex,
                    AnyTypeBits,
                    lower: 0,
                    registerTag: tag
                );
            }
            else
            {
                owner.Operand(tag, baseIndex);
            }

            owner.EmitTypedRegister(
                result,
                IntegerTypeBits,
                (long)minimum.Value,
                adjustment is null ? MaximumBitSize : null
            );
            owner.Operand(XRegisterTag, 0);
            if (adjustment is null)
            {
                owner.instructions.WriteByte(Return);
            }
            else
            {
                owner.EmitFrameReturn(2);
            }

            return true;

            void Subtract(Expr.Binary operation, int live)
            {
                owner.EmitArithmeticLine(operation.SourceLine, ref at);
                owner.Op(GcBifTwo, LabelTag, 0);
                owner.Operand(BeamWire.UnsignedTag, live);
                owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, operation.Operator, 2));
            }
        }

        // A term-order comparison does not establish an integer type.
        // Only retain the bound when every invocation either passes that
        // guard or forwards a parameter with the same closed-world proof.
        private bool HasGuardedMinuend(FunctionDefinition function)
        {
            if (owner.exportedFunctions.Contains((function.Name, function.Arity)))
            {
                return false;
            }

            var functions = localFunctions.Values.ToArray();
            var positive = new HashSet<Expr>(ReferenceEqualityComparer.Instance);
            var forwarded = new Dictionary<Expr, (FunctionDefinition Caller, int Index)>(ReferenceEqualityComparer.Instance);
            foreach (var caller in functions)
            {
                foreach (var row in caller.Clauses)
                {
                    foreach (var expression in LocalFunctionEntries.Walk(row.Body))
                    {
                        if (expression is Expr.Case decision)
                        {
                            foreach (var arm in decision.Clauses)
                            {
                                if (arm.Guard is not null && arm.Body is Expr.Call target)
                                {
                                    foreach (var guard in PredicateConjuncts(arm.Guard))
                                    {
                                        if (guard is Expr.Binary
                                            {
                                                Operator: ErlangOperators.Greater,
                                                Left: Expr.Variable checkedValue, Right: Expr.Literal { Value: Integer { Value.IsZero: true } }
                                            })
                                        {
                                            foreach (var argument in target.Arguments.OfType<Expr.Variable>())
                                            {
                                                if (argument.Name == checkedValue.Name)
                                                {
                                                    positive.Add(argument);
                                                }
                                            }
                                        }
                                    }
                                }
                            }
                        }
                    }

                    // Do not carry parameter facts through shadowing scopes.
                    if (LocalFunctionEntries.Walk(row.Body).Any(e => e is Expr.Fun or Expr.ListComprehension
                        or Expr.BinaryComprehension or Expr.MapComprehension))
                    {
                        continue;
                    }

                    foreach (var variable in LocalFunctionEntries.Walk(row.Body).OfType<Expr.Variable>())
                    {
                        int parameter = FindParameterIndex(row, variable.Name);
                        if (parameter >= 0)
                        {
                            forwarded[variable] = (caller, parameter);
                        }
                    }
                }
            }

            var visiting = new HashSet<(string Name, int Arity, int Index)>();

            return Prove(function, 0);

            bool Prove(FunctionDefinition target, int column)
            {
                var key = (target.Name, target.Arity, column);
                if (!visiting.Add(key))
                {
                    return false;
                }

                bool proven = owner.HasClosedEntryArgument(
                    target,
                    column,
                    functions,
                    input =>
                    positive.Contains(input) || forwarded.TryGetValue(input, out var from) && Prove(from.Caller, from.Index)
                );
                visiting.Remove(key);

                return proven;
            }
        }

        // beam_ssa_type narrows max(B, N div D) to [B,+inf] on
        // normal return. Its <= B successor has the singleton type B.
        private bool TryEmitClampedQuotient(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Guard: null, Patterns: [], Body: Expr.Sequence
                    {
                        Items: [
                    Expr.Match { Pattern: Erlang.Pattern.Variable size, Value: Expr.Call source },
                    Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable width, Value: Expr.Call
                            {
                                Function: AutoImportNames.Max, Arguments: [var low,
                            Expr.Binary { Operator: ErlangOperators.IntegerDivide, Left: Expr.Variable total, Right: var divisor } divide]
                            } maximum
                        },
                    Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable count, Value: Expr.If
                            {
                                Clauses: [
                                { Guard: Expr.Binary { Operator: ErlangOperators.Greater, Left: Expr.Variable first, Right: var high }, Body: var large },
                                {
                                    Guard: Expr.Binary { Operator: ErlangOperators.LessOrEqual, Left: Expr.Variable second, Right: var limit },
                                    Body: Expr.Call
                                    {
                                        Function: AutoImportNames.Max, Arguments: [var baseValue,
                                Expr.Binary
                                        {
                                            Operator: ErlangOperators.IntegerDivide, Left: Expr.Variable bytes,
                                            Right: Expr.Variable block
                                        } split]
                                    } remaining
                                }
                    ]
                            }
                        },
                    Expr.Tuple { Items: [Expr.Variable x, Expr.Variable y] }
                ]
                    }
                }]
                || !DistinctBindings(size, width, count) || total.Name != size.Name || bytes.Name != size.Name
                || first.Name != width.Name || second.Name != width.Name || block.Name != width.Name
                || x.Name != width.Name || y.Name != count.Name
                || !owner.ResolvesErlangBif(maximum) || !owner.ResolvesErlangBif(remaining)
                || !TryFoldSourceConstant(low, out var bound) || bound is not Integer floor
                || floor.Value <= 0 || floor.Value >= long.MaxValue
                || !TryFoldSourceConstant(high, out var upper) || !bound.Equals(upper)
                || !TryFoldSourceConstant(limit, out var lower) || !bound.Equals(lower)
                || !TryFoldSourceConstant(divisor, out var unit) || unit is not Integer { Value.Sign: > 0 }
                || !TryFoldSourceConstant(large, out var result) || !TryFoldSourceConstant(baseValue, out var minimum)
                || minimum is not Integer || ReadEntryCall(source, []) is not { } read)
            {
                return false;
            }

            EmitFrameAllocation(0, 0);
            EmitEntryCall(read);
            var at = CallLocation(source, location);
            Divide(divide, unit, 1);
            Clamp(bound, 1);
            int small = Label();
            owner.Op(IsGreaterOrEqual, LabelTag, small);
            owner.EmitTypedRegister(1, IntegerTypeBits, lower: (long)floor.Value);
            owner.LiteralOperand(Term.I((long)floor.Value + 1));
            EmitOwnedRecordHeap(3, 2);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.Operand(XRegisterTag, 1);
            owner.LiteralOperand(result);
            owner.EmitFrameReturn(0);

            Mark(small);
            Divide(split, bound, 0);
            EmitOwnedRecordHeap(3, 1);
            Clamp(minimum, 0);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(bound);
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(0);

            return true;

            void Divide(Expr.Binary operation, Term value, int destination)
            {
                owner.EmitArithmeticLine(operation.SourceLine, ref at);
                owner.Op(GcBifTwo, LabelTag, 0);
                owner.Operand(BeamWire.UnsignedTag, 1);
                owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, operation.Operator, 2));
                if (destination == 0)
                {
                    owner.EmitTypedRegister(0, IntegerTypeBits);
                }
                else
                {
                    owner.Operand(XRegisterTag, 0);
                }

                owner.LiteralOperand(value);
                owner.Operand(XRegisterTag, destination);
            }

            void Clamp(Term value, int register)
            {
                owner.Op(BifTwo, LabelTag, 0);
                owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, AutoImportNames.Max, 2));
                owner.LiteralOperand(value);
                owner.EmitTypedRegister(register, IntegerTypeBits);
                owner.Operand(XRegisterTag, register);
            }
        }
    }
}
