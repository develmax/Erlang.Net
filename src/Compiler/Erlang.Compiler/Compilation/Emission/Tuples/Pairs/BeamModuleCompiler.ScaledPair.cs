using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record PairNorm(
            Erlang.Pattern.Variable Magnitude,
            Erlang.Pattern.Variable X,
            Erlang.Pattern.Variable Y,
            Expr.Binary[] Differences,
            Expr.Binary[] Squares,
            Expr.Binary Sum,
            Expr.Binary Offset,
            FloatTerm Bias,
            Expr.Call Root,
            Expr.Binary[] Divisions,
            Expr.Call Failure
        );

        private bool ChecksFloatFields(Expr? guard, params Erlang.Pattern.Variable[] fields)
        {
            if (guard is null)
                return false;

            var tests = FoldConjuncts(guard).ToArray();

            return tests.Length == fields.Length && fields.Select((v, i) => IsUnaryEntryTest(tests[i], AutoImportNames.IsFloat, v)).All(x => x);
        }

        private static bool ReadsPairOperation(
            Expr.Binary binary,
            string op,
            Erlang.Pattern.Variable a,
            Erlang.Pattern.Variable b
        ) =>
            binary.Operator == op && binary.Left is Expr.Variable x && x.Name == a.Name
            && binary.Right is Expr.Variable y && y.Name == b.Name;

        private PairNorm? ReadPairNorm(Expr expression, Erlang.Pattern.Variable p, Erlang.Pattern.Variable q)
        {
            if (expression is not Expr.Match
                {
                    Pattern: Erlang.Pattern.Tuple
                    {
                        Items: [Erlang.Pattern.Variable magnitude,
                        Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable x, Erlang.Pattern.Variable y] }]
                    },
                    Value: Expr.Case
                    {
                        Value: Expr.Tuple operands,
                        Clauses: [
                        {
                            Patterns: [Erlang.Pattern.Tuple
                            {
                                Items: [
                                    Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable ax, Erlang.Pattern.Variable ay] },
                                    Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable bx, Erlang.Pattern.Variable by] }]
                            }],
                            Guard: var guard,
                            Body: Expr.Sequence
                            {
                                Items: [
                                    Expr.Match { Pattern: Erlang.Pattern.Variable dx, Value: Expr.Binary deltaX },
                                    Expr.Match { Pattern: Erlang.Pattern.Variable dy, Value: Expr.Binary deltaY },
                                    Expr.Match
                                {
                                    Pattern: Erlang.Pattern.Variable r, Value: Expr.Call
                                    {
                                        Module: MathNativeNames.Module, DynamicRemote: false, Function: MathNativeNames.Sqrt,
                                        Arguments: [Expr.Binary
                                        {
                                            Operator: ErlangOperators.Plus,
                                            Left: Expr.Binary { Operator: ErlangOperators.Plus, Left: Expr.Binary squareX, Right: Expr.Binary squareY } sum,
                                            Right: Expr.Literal { Value: FloatTerm bias }
                                        } offset]
                                    } root
                                },
                                    Expr.Tuple { Items: [Expr.Variable radius, Expr.Tuple { Items: [Expr.Binary ratioX, Expr.Binary ratioY] }] }]
                            }
                        },
                        { Guard: null, Patterns: [var other], Body: Expr.Call { Module: null, DynamicRemote: false } failure }]
                    }
                }
                || !IsWildcard(other) || !DistinctBindings(
                    ax,
                    ay,
                    bx,
                    by,
                    dx,
                    dy,
                    r
                )
                || !ChecksFloatFields(
                    guard,
                    ax,
                    ay,
                    bx,
                    by
                ) || !MatchesVariables(operands.Items, p, q)
                || !MatchesVariables(failure.Arguments, p, q) || !entries.ContainsKey((failure.Function, 2))
                || !localFunctions.TryGetValue((failure.Function, 2), out var failTarget) || !failTarget.IsInlineFailure
                || !ReadsPairOperation(
                    deltaX,
                    ErlangOperators.Minus,
                    ax,
                    bx
                ) || !ReadsPairOperation(
                    deltaY,
                    ErlangOperators.Minus,
                    ay,
                    by
                )
                || !ReadsPairOperation(
                    squareX,
                    ErlangOperators.Multiply,
                    dx,
                    dx
                ) || !ReadsPairOperation(
                    squareY,
                    ErlangOperators.Multiply,
                    dy,
                    dy
                )
                || !ReadsPairOperation(
                    ratioX,
                    ErlangOperators.Divide,
                    dx,
                    r
                ) || !ReadsPairOperation(
                    ratioY,
                    ErlangOperators.Divide,
                    dy,
                    r
                )
                || radius.Name != r.Name)
                return null;

            return new(
                magnitude,
                x,
                y,
                [deltaX, deltaY],
                [squareX, squareY],
                sum,
                offset,
                bias,
                root,
                [ratioX, ratioY],
                failure
            );
        }

        private void ReadRealOperand(
            int tag,
            int input,
            int destination,
            bool convert = false
        )
        {
            owner.Op(convert ? FloatConvert : FloatMove, tag, input);
            EmitFloatRegister(destination);
        }

        private void ReadRealLiteral(FloatTerm literal, int destination)
        {
            owner.instructions.WriteByte(FloatMove);
            owner.LiteralOperand(literal);
            EmitFloatRegister(destination);
        }

        private void SaveRealOperand(int input, int tag, int destination)
        {
            owner.instructions.WriteByte(FloatMove);
            EmitFloatRegister(input);
            owner.Operand(tag, destination);
        }

        private void EmitRealBinary(
            Expr.Binary op,
            int x,
            int y,
            int result,
            ref BeamSourceLocation at
        )
        {
            owner.EmitArithmeticLine(op.SourceLine, ref at);
            byte opcode = op.Operator switch
            {
                ErlangOperators.Plus => FloatAdd,
                ErlangOperators.Minus => FloatSubtract,
                ErlangOperators.Multiply => FloatMultiply,
                ErlangOperators.Divide => FloatDivide,
                _ => throw new NotSupportedException(Unsupported)
            };
            owner.Op(opcode, LabelTag, 0);
            EmitFloatRegister(x);
            EmitFloatRegister(y);
            EmitFloatRegister(result);
        }

        // Keep both tuples available to the out-of-line failure. Only
        // unbox after proving the two arities and all four component types.
        private BeamSourceLocation EmitPairNorm(
            PairNorm plan,
            int leftTag,
            int left,
            int right,
            int free,
            int reject,
            int live,
            int[] spills,
            int secondSlot,
            bool keepRadius,
            bool earlyArgument = false
        )
        {
            owner.Op(IsTuple, LabelTag, reject);
            owner.Operand(leftTag, left);
            owner.Op(TestArity, LabelTag, reject);
            owner.Operand(leftTag, left);
            owner.Operand(BeamWire.UnsignedTag, 2);
            EmitTupleArityGuard(right, 2, reject);
            var registers = new List<int>();
            for (int i = 0; i < 4; i++)
            {
                while (free == right || leftTag == XRegisterTag && free == left || spills.Contains(free))
                    free++;

                owner.EmitTuplePart(
                    i < 2 ? left : right,
                    i % 2,
                    free,
                    i < 2 ? leftTag : XRegisterTag
                );
                EmitProjectionTest(IsFloat, free, reject);
                registers.Add(free++);
            }

            var at = location;
            for (int i = 0; i < 2; i++)
            {
                ReadRealOperand(XRegisterTag, registers[i], i);
                ReadRealOperand(XRegisterTag, registers[i + 2], i + 1);
                EmitRealBinary(
                    plan.Differences[i],
                    i,
                    i + 1,
                    i,
                    ref at
                );
            }

            for (int i = 0; i < 2; i++)
                EmitRealBinary(
                    plan.Squares[i],
                    i,
                    i,
                    i + 2,
                    ref at
                );

            EmitRealBinary(
                plan.Sum,
                2,
                3,
                2,
                ref at
            );
            ReadRealLiteral(plan.Bias, 3);
            EmitRealBinary(
                plan.Offset,
                2,
                3,
                2,
                ref at
            );
            if (spills.Length > 0)
                owner.Op(AllocateHeap, BeamWire.UnsignedTag, spills.Length + 2);
            else
                owner.instructions.WriteByte(TestHeap);

            EmitFloatHeap(live, 0, 3);
            for (int i = 0; i < spills.Length; i++)
                SaveOutgoingX(spills[i], i + 2);

            if (earlyArgument)
                SaveRealOperand(2, XRegisterTag, 0);

            SaveRealOperand(1, YRegisterTag, secondSlot);
            SaveRealOperand(0, YRegisterTag, 0);
            if (!earlyArgument)
                SaveRealOperand(2, XRegisterTag, 0);

            at = EmitBranchCall(plan.Root, at);
            ReadRealOperand(YRegisterTag, 0, 0);
            ReadRealOperand(XRegisterTag, 0, 1);
            EmitRealBinary(
                plan.Divisions[0],
                0,
                1,
                0,
                ref at
            );
            ReadRealOperand(YRegisterTag, secondSlot, 2);
            EmitRealBinary(
                plan.Divisions[1],
                2,
                1,
                keepRadius ? 2 : 1,
                ref at
            );

            return at;
        }

        private sealed record SummedPair(Expr.Binary[] Products, Expr.Binary[] Sums);

        private static SummedPair? ReadSummedPair(
            Expr expression,
            PairNorm norm,
            Erlang.Pattern.Variable x,
            Erlang.Pattern.Variable y,
            Erlang.Pattern.Variable scale
        )
        {
            if (expression is not Expr.Tuple
                {
                    Items: [
                Expr.Binary { Operator: ErlangOperators.Plus, Left: Expr.Variable a, Right: Expr.Binary first } addX,
                Expr.Binary { Operator: ErlangOperators.Plus, Left: Expr.Variable b, Right: Expr.Binary second } addY]
                }
                || a.Name != x.Name || b.Name != y.Name
                || !ReadsPairOperation(
                    first,
                    ErlangOperators.Multiply,
                    norm.X,
                    scale
                )
                || !ReadsPairOperation(
                    second,
                    ErlangOperators.Multiply,
                    norm.Y,
                    scale
                ))
                return null;

            return new([first, second], [addX, addY]);
        }

        private sealed record ScaledPair(
            PairNorm Norm,
            SummedPair Result,
            Expr.Binary Subtract,
            Expr.Binary Multiply,
            FloatTerm Offset,
            FloatTerm Factor,
            int Field
        );

        private ScaledPair? ReadScaledPair(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Patterns: [var skip, var pattern, Erlang.Pattern.Variable target,
                    Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable x, Erlang.Pattern.Variable y] }],
                    Guard: var guard, Body: Expr.Sequence
                    {
                        Items: [
                    Expr.Match { Pattern: Erlang.Pattern.Variable k, Value: Expr.Literal { Value: Integer coefficient } },
                    Expr.Match { Pattern: Erlang.Pattern.Variable l, Value: Expr.Literal { Value: Integer length } },
                    Expr.Match { Value: Expr.Case { Value: Expr.Tuple { Items: [Expr.Variable from, _] } } } normalization,
                    Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable scale, Value: Expr.Binary
                            {
                                Operator: ErlangOperators.Multiply,
                                Left: Expr.Binary
                                {
                                    Operator: ErlangOperators.Multiply, Left: Expr.Unary
                                    { Operator: ErlangOperators.Minus, Operand: Expr.Variable factor },
                                    Right: Expr.Literal { Value: FloatTerm stretch }
                                },
                                Right: Expr.Binary distance
                            } product
                        },
                    var result]
                    }
                }]
                || !IsWildcard(skip) || ReadEventRecord(pattern) is not { Alias: null, Fields.Count: 1 } row
                || !row.Fields.TryGetValue(from.Name, out int field) || !ChecksFloatFields(guard, x, y)
                || (!HasProvenRecordInput(
                    function,
                    1,
                    row.Tag.Name,
                    row.Count
                ) && !HasCallbackRecordInput(function, 1, row))
                || ReadPairNorm(normalization, new Erlang.Pattern.Variable(from.Name), target) is not { } norm
                || !DistinctBindings(
                    target,
                    x,
                    y,
                    k,
                    l,
                    scale,
                    norm.Magnitude,
                    norm.X,
                    norm.Y,
                    new Erlang.Pattern.Variable(from.Name)
                )
                || factor.Name != k.Name || !ReadsPairOperation(
                    distance,
                    ErlangOperators.Minus,
                    norm.Magnitude,
                    l
                )
                || ReadSummedPair(
                    result,
                    norm,
                    x,
                    y,
                    scale
                ) is not { } vector
                || coefficient.Value < int.MinValue || coefficient.Value > int.MaxValue || length.Value < int.MinValue || length.Value > int.MaxValue)
                return null;

            double multiplier = (double)(-coefficient.Value) * stretch.Value;

            return double.IsFinite(multiplier)
                ? new(
                    norm,
                    vector,
                    distance,
                    product,
                    new FloatTerm((double)length.Value),
                    new FloatTerm(multiplier),
                    field
                )
                : null;
        }

        private bool TryEmitScaledPair(FunctionDefinition function, int failure)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null
                || function.IsInlineFailure || owner.IsDeclaredNative((function.Name, function.Arity))
                || ReadScaledPair(function) is not { } plan)
                return false;

            int rejected = Label();
            EmitTupleArityGuard(3, 2, failure);
            for (int i = 0; i < 2; i++)
            {
                owner.EmitTuplePart(3, i, 4 + i);
                EmitProjectionTest(IsFloat, 4 + i, failure);
            }

            owner.EmitTuplePart(1, plan.Field, 0);
            var at = EmitPairNorm(
                plan.Norm,
                XRegisterTag,
                0,
                2,
                1,
                rejected,
                6,
                [4, 5],
                1,
                true
            );
            ReadRealLiteral(plan.Offset, 3);
            EmitRealBinary(
                plan.Subtract,
                1,
                3,
                1,
                ref at
            );
            ReadRealLiteral(plan.Factor, 3);
            EmitRealBinary(
                plan.Multiply,
                1,
                3,
                1,
                ref at
            );
            for (int i = 0; i < 2; i++)
            {
                EmitRealBinary(
                    plan.Result.Products[i],
                    i * 2,
                    1,
                    i,
                    ref at
                );
                ReadRealOperand(YRegisterTag, i + 2, 3 - i);
                EmitRealBinary(
                    plan.Result.Sums[i],
                    3 - i,
                    i,
                    i,
                    ref at
                );
            }

            owner.instructions.WriteByte(TestHeap);
            EmitFloatHeap(0, 3, 2);
            SaveRealOperand(0, XRegisterTag, 0);
            SaveRealOperand(1, XRegisterTag, 1);
            owner.EmitTagMatchTuple(0, (XRegisterTag, 0), (XRegisterTag, 1));
            owner.EmitFrameReturn(4);
            Mark(rejected);
            owner.MoveRegister(
                XRegisterTag,
                2,
                XRegisterTag,
                1
            );
            EmitPreparedTail(plan.Norm.Failure, location);

            return true;
        }
    }
}
