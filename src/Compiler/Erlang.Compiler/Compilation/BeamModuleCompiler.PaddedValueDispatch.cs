using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private Action<int>? ReadPaddedPairTail(Clause row)
        {
            if (row is not
                {
                    Guard: { } check, Patterns: [Erlang.Pattern.Variable option, Erlang.Pattern.Variable input,
                Erlang.Pattern.Variable names, Erlang.Pattern.Variable tag], Body: Expr.Sequence
                {
                    Items: [
                    Expr.Match
                    {
                        Pattern: Erlang.Pattern.Variable padding, Value: Expr.Binary
                        {
                            Operator: ErlangOperators.BitwiseAnd,
                            Left: Expr.Binary
                            {
                                Operator: ErlangOperators.Minus, Left: Expr.Literal { Value: Integer width },
                                Right: Expr.Binary
                                {
                                    Operator: ErlangOperators.BitwiseAnd, Left: Expr.Call length,
                                    Right: Expr.Literal { Value: Integer mask }
                                } inner
                            } subtract,
                            Right: Expr.Literal { Value: Integer limit }
                        } outer
                    },
                    Expr.Match
                    {
                        Pattern: Erlang.Pattern.Variable pair, Value: Expr.Tuple
                        {
                            Items: [Expr.Variable count,
                        Expr.Bits
                            {
                                Segments: [
                                {
                                    Type: BitSegmentTypes.Binary, Unit: BitSyntaxDefaults.BitStringUnit, Size: null,
                                    Value: Expr.Variable data
                                },
                                {
                                    Type: BitSegmentTypes.Integer, Unit: BitSyntaxDefaults.NumericUnit, Signed: false, Endian: BitByteOrders.Big,
                                    Value: Expr.Literal { Value: Integer fill }, Size: Expr.Variable size
                                }]
                            } bits]
                        }
                    },
                    Expr.Call call]
                }
                }
                || !DistinctBindings(
                    option,
                    input,
                    names,
                    tag,
                    padding,
                    pair
                ) || data.Name != input.Name
                || size.Name != padding.Name || count.Name != padding.Name || !width.Value.IsPowerOfTwo
                || width.Value > MaximumBitSize || mask.Value != width.Value - 1 || !limit.Equals(mask)
                || !IsUnaryBif(check, AutoImportNames.IsBitstring, input) || !IsUnaryBif(length, AutoImportNames.BitSize, input)
                || !MatchesVariables(
                    call.Arguments,
                    option,
                    pair,
                    names,
                    tag
                ) || !HasOrdinaryClosedTryTarget(call)
                || ReadBinaryConstruction(bits) is not [{ Kind: BinaryAppendSegment, Size: Expr.Literal all } prefix,
                { Kind: BitSegmentTypes.Integer } suffix] parts)
            {
                return null;
            }

            return fallback =>
            {
                owner.Op(IsBitString, LabelTag, fallback);
                owner.Operand(XRegisterTag, 1);
                owner.EmitCallLine(length, location);
                EmitSizeInstruction(length.Function, 0, 4);
                owner.EmitTypedRegister(1, MatchableTypeBits);
                owner.Operand(XRegisterTag, 4);
                var at = owner.lastEmittedLine;
                owner.EmitArithmeticLine(inner.SourceLine, ref at);
                EmitCheckedArithmetic(inner.Operator, 5);
                EmitCursorLengthValue(4);
                owner.LiteralOperand(mask);
                owner.Operand(XRegisterTag, 4);
                owner.EmitArithmeticLine(subtract.SourceLine, ref at);
                EmitCheckedArithmetic(subtract.Operator, 5);
                owner.LiteralOperand(width);
                owner.EmitTypedRegister(
                    4,
                    IntegerTypeBits,
                    0,
                    (long)mask.Value
                );
                owner.Operand(XRegisterTag, 4);
                owner.EmitArithmeticLine(outer.SourceLine, ref at);
                EmitCheckedArithmetic(outer.Operator, 5);
                owner.EmitTypedRegister(
                    4,
                    IntegerTypeBits,
                    1,
                    (long)width.Value
                );
                owner.LiteralOperand(limit);
                owner.Operand(XRegisterTag, 4);
                owner.EmitArithmeticLine(bits.SourceLine, ref at);
                owner.BeginBinaryConstruction(
                    0,
                    5,
                    BinaryConstructionResultUnit(parts),
                    1,
                    parts.Count,
                    3
                );
                EmitBinaryConstructionSegment(prefix);
                owner.EmitTypedRegister(1, MatchableTypeBits);
                owner.LiteralOperand(all.Value);
                EmitBinaryConstructionSegment(suffix);
                owner.LiteralOperand(fill);
                owner.EmitTypedRegister(
                    4,
                    IntegerTypeBits,
                    0,
                    (long)limit.Value
                );
                owner.EmitTagMatchTuple(1, (XRegisterTag, 4), (XRegisterTag, 1));
                EmitPreparedTail(call, at);
            };
        }

        private Action<int>? ReadForwardedConsHead(Clause row)
        {
            if (row is not
                {
                    Patterns: [Erlang.Pattern.Variable left, var pattern, Erlang.Pattern.Variable right,
                Erlang.Pattern.Variable tag], Body: Expr.Call
                {
                    Arguments: [Expr.Variable a, var output,
                    Expr.Variable b, Expr.Variable c]
                } call
                }
                || !DistinctBindings(left, right, tag) || a.Name != left.Name || b.Name != right.Name || c.Name != tag.Name
                || !HasOrdinaryClosedTryTarget(call))
            {
                return null;
            }

            bool shared = false;
            var bound = new List<Erlang.Pattern.Variable> { left, right, tag };
            if (pattern is AliasPattern alias)
            {
                if (!TryReadPatternAlias(alias, out var binding, out pattern) || IsWildcard(binding)
                    || output is not Expr.Variable value || value.Name != binding.Name)
                {
                    return null;
                }

                shared = true;
                bound.Add(binding);
            }

            if (pattern is not Erlang.Pattern.List { Items: [var head], Tail: Erlang.Pattern.Variable tail })
            {
                return null;
            }

            Expr? rebuilt = null;
            if (!shared)
            {
                if (output is not Expr.List { Items: [var item], Tail: Expr.Variable rest } || IsWildcard(tail) || tail.Name != rest.Name)
                {
                    return null;
                }

                rebuilt = item;
            }

            bound.Add(tail);
            Action<int> test;
            if (head is Erlang.Pattern.Variable variable && !IsWildcard(variable)
                && IndependentVariables([variable], [.. bound])
                && (shared || rebuilt is Expr.Variable same && variable.Name == same.Name)
                && row.Guard is Expr.Call { Function: AutoImportNames.IsAtom or AutoImportNames.IsInteger } guard
                && IsUnaryBif(guard, guard.Function, variable))
            {
                test = reject =>
                {
                    owner.Op(guard.Function == AutoImportNames.IsAtom ? IsAtom : IsInteger, LabelTag, reject);
                    owner.Operand(XRegisterTag, 4);
                };
            }
            else if (row.Guard is null && head is Erlang.Pattern.Tuple
            {
                Items: [
                Erlang.Pattern.Literal { Value: Atom key }, Erlang.Pattern.Variable field]
            }
                && IndependentVariables([field], [.. bound])
                && (shared || rebuilt is Expr.Tuple { Items: [Expr.Literal literal, Expr.Variable copied] }
                    && !IsWildcard(field) && key.Equals(literal.Value) && copied.Name == field.Name))
            {
                test = reject => owner.EmitRecordTest(
                    reject,
                    XRegisterTag,
                    4,
                    key,
                    2
                );
            }
            else
            {
                return null;
            }

            return reject =>
            {
                test(reject);
                EmitPreparedTail(call, owner.lastEmittedLine);
            };
        }

        private Expr.Call? ReadTypedPairForward(Clause row)
        {
            if (row is not
                {
                    Guard: { } guard, Patterns: [Erlang.Pattern.Variable left, AliasPattern alias,
                Erlang.Pattern.Variable right, Erlang.Pattern.Variable tag], Body: Expr.Call call
                }
                || !TryReadPatternAlias(alias, out var pair, out var shape)
                || shape is not Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable first, Erlang.Pattern.Variable second] }
                || !DistinctBindings(
                    left,
                    right,
                    tag,
                    pair,
                    first,
                    second
                ) || ReadConjuncts(guard) is not [var a, var b]
                || !IsUnaryBif(a, AutoImportNames.IsInteger, first) || !IsUnaryBif(b, AutoImportNames.IsBinary, second)
                || !MatchesVariables(
                    call.Arguments,
                    left,
                    pair,
                    right,
                    tag
                ) || !HasOrdinaryClosedTryTarget(call))
            {
                return null;
            }

            return call;
        }

        private (Expr.Call Call, Term First, Term Second)? ReadConstantRelay(Clause row)
        {
            if (row is not
                {
                    Guard: null, Patterns: [var left, _, var right, Erlang.Pattern.Variable context],
                    Body: Expr.Call { Arguments: [Expr.Variable tag, var a, var b] } call
                }
                || !IndependentVariables([left, right], context) || IsWildcard(context) || context.Name != tag.Name
                || !TryFoldSourceConstant(a, out var first) || !TryFoldSourceConstant(b, out var second)
                || !HasOrdinaryClosedTryTarget(call))
            {
                return null;
            }

            return (call, first, second);
        }

        private bool TryEmitPaddedValueDispatch(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.Arity != 4 || function.IsInlineFailure || function.Clauses.Count < 6
                || function.Clauses is not [var aligned, var tuple, ..,
                { Patterns: [_, Erlang.Pattern.Literal { Value: Integer marker }, _, _] } scalar,
                { Patterns: [_, var nil, _, _] } empty,
                {
                    Guard: { } guard, Patterns: [Erlang.Pattern.Variable a, Erlang.Pattern.Variable input,
                        Erlang.Pattern.Variable b, Erlang.Pattern.Variable tag], Body: Expr.Sequence
                        {
                            Items: [
                            Expr.Match { Pattern: Erlang.Pattern.Variable result, Value: Expr.Call convert }, Expr.Call next]
                        }
                }]
                || !DistinctBindings(
                    a,
                    input,
                    b,
                    tag,
                    result
                ) || !IsUnaryBif(guard, AutoImportNames.IsInteger, input)
                || !MatchesVariables(convert.Arguments, input) || !HasOrdinaryClosedTryTarget(convert)
                || !MatchesVariables(
                    next.Arguments,
                    a,
                    result,
                    b,
                    tag
                ) || !HasOrdinaryClosedTryTarget(next)
                || !IsEmptyListPattern(nil) || ReadPaddedPairTail(aligned) is not { } construct
                || ReadTypedPairForward(tuple) is not { } forward
                || ReadConstantRelay(scalar) is not { } special || ReadConstantRelay(empty) is not { } absent
                || special.Call.Function != absent.Call.Function || !special.First.Equals(absent.First)
                || !special.Second.Equals(absent.Second))
            {
                return false;
            }

            var heads = new List<Action<int>>();
            foreach (var row in function.Clauses.Skip(2).SkipLast(3))
            {
                if (ReadForwardedConsHead(row) is not { } action)
                {
                    return false;
                }

                heads.Add(action);
            }

            int lists = Label();
            int pairs = Label();
            int number = Label();
            int otherwise = Label();
            int literal = Label();
            int remaining = Label();
            construct(lists);
            Mark(lists);
            owner.EmitNonemptyList(1, pairs);
            owner.Op(GetHead, XRegisterTag, 1);
            owner.Operand(XRegisterTag, 4);
            for (int i = 0; i < heads.Count; i++)
            {
                int reject = i + 1 == heads.Count ? remaining : Label();
                heads[i](reject);
                if (reject != remaining)
                {
                    Mark(reject);
                }
            }

            Mark(pairs);
            owner.Op(IsTuple, LabelTag, number);
            owner.Operand(XRegisterTag, 1);
            owner.Op(TestArity, LabelTag, remaining);
            owner.Operand(XRegisterTag, 1);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.EmitTuplePart(1, 0, 4);
            owner.Op(IsInteger, LabelTag, remaining);
            owner.Operand(XRegisterTag, 4);
            owner.EmitTuplePart(1, 1, 4);
            owner.Op(IsBinary, LabelTag, remaining);
            owner.Operand(XRegisterTag, 4);
            EmitPreparedTail(forward, owner.lastEmittedLine);
            Mark(number);
            owner.Op(IsInteger, LabelTag, otherwise);
            owner.Operand(XRegisterTag, 1);
            owner.Op(ExactEqualTest, LabelTag, remaining);
            owner.EmitTypedRegister(1, IntegerTypeBits);
            owner.LiteralOperand(marker);
            JumpTo(literal);
            Mark(otherwise);
            owner.EmitNilTest(XRegisterTag, 1, remaining);
            Mark(literal);
            owner.EmitConstant(special.First, 1);
            owner.EmitConstant(special.Second, 2);
            owner.MoveToX0(XRegisterTag, 3);
            EmitPreparedTail(special.Call, owner.lastEmittedLine);
            Mark(remaining);
            owner.Op(IsInteger, LabelTag, failure);
            owner.EmitTypedRegister(1, NonNilTypeBits);
            EmitFrameAllocation(4, 3);
            SaveOutgoingX(3, 0);
            SaveOutgoingX(2, 1);
            SaveOutgoingX(0, 2);
            owner.MoveToX0(XRegisterTag, 1);
            var at = EmitBranchCall(convert, owner.lastEmittedLine);
            ReloadOutgoingY(1, 2);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            ReloadOutgoingY(0, 3);
            ReloadOutgoingY(2, 0);
            EmitProtectedProjectionTail(next, 3, at);

            return true;
        }
    }
}
