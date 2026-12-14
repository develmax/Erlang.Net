using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private static bool ReadScalarSegment(Expr expression, out Expr value)
        {
            if (expression is Expr.Bits
                {
                    Segments: [
                        {
                            Type: BitSegmentTypes.Utf8, Size: null,
                            Signed: false, Endian: BitByteOrders.Big, Value: var scalar
                        }]
                })
            {
                value = scalar;

                return true;
            }

            value = null!;

            return false;
        }

        private void EmitScalarSegment(
            int register,
            int live,
            int words,
            long minimum,
            long maximum
        )
        {
            owner.BeginBinaryConstruction(
                0,
                live,
                BitSyntaxDefaults.BinaryUnit,
                register,
                1,
                words
            );
            owner.EmitBinarySegmentPrefix(
                BitSegmentTypes.Utf8,
                1,
                0,
                BitByteOrders.Big
            );
            owner.EmitTypedRegister(
                register,
                IntegerTypeBits,
                minimum,
                maximum
            );
            owner.LiteralOperand(Term.A(CommonAtomNames.Undefined));
        }

        private void EmitColumnCons(int head, Term suffix, int destination)
        {
            owner.Op(PutList, XRegisterTag, head);
            owner.LiteralOperand(suffix);
            owner.Operand(XRegisterTag, destination);
        }

        private bool TryEmitProjectedRange(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || function.Arity != 3
                || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable a, Erlang.Pattern.Variable b,
                        Erlang.Pattern.Literal { Value: Atom simple }],
                    Body: Expr.List { Tail: null, Items: [var start, Expr.Variable x, var marker, Expr.Variable y, var end] }
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable test, var ignored, Erlang.Pattern.Tuple
                    {
                        Items: [Erlang.Pattern.Variable low, Erlang.Pattern.Variable high]
                    }],
                    Body: Expr.List
                    {
                        Tail: null, Items: [var left,
                            Expr.ListComprehension
                        {
                            Items: [var include], Qualifiers: [
                                ComprehensionQualifier.Filter
                            {
                                Expression: Expr.Binary
                                {
                                    Operator: ErlangOperators.NumericEqual,
                                    Left: Expr.Variable compare, Right: Expr.Literal { Value: Integer condition }
                                }
                            }]
                        },
                            Expr.Bits first, var center, Expr.Bits last, var right]
                    }
                },
                {
                    Guard: null, Patterns: [var unused, Erlang.Pattern.Variable source, Erlang.Pattern.Literal { Value: Atom rejected }],
                    Body: Expr.Call { Arguments: [Expr.Tuple { Items: [var cause, Expr.Variable input] }] } fail
                }]
                || simple.Equals(rejected) || !DistinctBindings(a, b) || a.Name != x.Name || b.Name != y.Name
                || !DistinctBindings(test, low, high) || !IndependentVariables(
                    [ignored],
                    test,
                    low,
                    high
                )
                || !IndependentVariables([unused], source) || IsWildcard(source) || source.Name != input.Name
                || !HasOrdinaryClosedTryTarget(fail) || compare.Name != test.Name
                || !ReadScalarSegment(first, out var lower) || lower is not Expr.Variable l || l.Name != low.Name
                || !ReadScalarSegment(last, out var upper) || upper is not Expr.Variable h || h.Name != high.Name
                || !TryFoldSourceConstant(start, out var prefix) || !TryFoldSourceConstant(end, out var suffix)
                || !TryFoldSourceConstant(marker, out var separator) || !TryFoldSourceConstant(include, out var optional)
                || !TryFoldSourceConstant(left, out var open) || !TryFoldSourceConstant(right, out var close)
                || !TryFoldSourceConstant(center, out var divide) || !TryFoldSourceConstant(cause, out var reason))
            {
                return false;
            }

            // Remove the tuple arity test and the last atom test only if every
            // normal return from every incoming producer has a known shape.
            var seen = new HashSet<(string Name, int Arity)>();
            long lowMin = long.MaxValue;
            long lowMax = long.MinValue;
            long highMin = long.MaxValue;
            long highMax = long.MinValue;
            if (!HasOnlyLocalCalls(function, 3, (_, call) => Accepts(call.Arguments[2])) || lowMin > lowMax)
            {
                return false;
            }

            int empty = Label();
            int join = Label();
            int atom = Label();
            int other = Label();
            owner.Op(IsTuple, LabelTag, atom);
            owner.EmitTypedRegister(2, AtomTypeBits | TupleTypeBits);
            EmitColumnComparison(
                0,
                condition,
                empty,
                NumericEqualTest
            );
            owner.EmitConstant(new Cons(optional, Nil.Value), 0);
            JumpTo(join);
            Mark(empty);
            owner.EmitConstant(Nil.Value, 0);
            Mark(join);
            owner.EmitTuplePart(2, 0, 1);
            var at = location;
            ScalarLine(first);
            EmitScalarSegment(
                1,
                3,
                0,
                lowMin,
                lowMax
            );
            owner.EmitTuplePart(2, 1, 2);
            ScalarLine(last);
            EmitScalarSegment(
                2,
                3,
                5 * ConsHeapWords,
                highMin,
                highMax
            );
            EmitColumnCons(2, new Cons(close, Nil.Value), 2);
            EmitBranchCons(() => owner.LiteralOperand(divide), 2, 2);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 1), 2, 1);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), 1, 0);
            EmitFormattingCons(() => owner.LiteralOperand(open));
            owner.instructions.WriteByte(Return);
            Mark(atom);
            owner.EmitAtomTest(2, simple.Name, other);
            EmitOwnedRecordHeap(4 * ConsHeapWords, 2);
            EmitColumnCons(1, new Cons(suffix, Nil.Value), 1);
            EmitBranchCons(() => owner.LiteralOperand(separator), 1, 1);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), 1, 0);
            EmitFormattingCons(() => owner.LiteralOperand(prefix));
            owner.instructions.WriteByte(Return);
            Mark(other);
            EmitOwnedRecordHeap(3, 2);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(reason);
            owner.Operand(XRegisterTag, 1);
            EmitPreparedTail(fail, location);

            return true;

            void ScalarLine(Expr.Bits bits)
            {
                var next = new BeamSourceLocation(bits.PreprocessorFile ?? location.File,
                    bits.PreprocessorLine > 0 ? bits.PreprocessorLine : bits.SourceLine);
                if (next.Line > 0 && at != next)
                {
                    owner.EmitLine(next);
                    at = next;
                }
            }

            bool Accepts(Expr producer)
            {
                if (ReadResult(producer) is Atom label)
                {
                    return simple.Equals(label) || rejected.Equals(label);
                }

                if (ReadResult(producer) is TupleTerm { Items: [Integer startValue, Integer endValue] })
                {
                    if (startValue.Value < 0 || startValue.Value > UtfSegmentLimits.MaximumScalar
                        || endValue.Value < 0 || endValue.Value > UtfSegmentLimits.MaximumScalar)
                    {
                        return false;
                    }

                    lowMin = Math.Min(lowMin, (long)startValue.Value);
                    lowMax = Math.Max(lowMax, (long)startValue.Value);
                    highMin = Math.Min(highMin, (long)endValue.Value);
                    highMax = Math.Max(highMax, (long)endValue.Value);

                    return true;
                }

                if (producer is not Expr.Call operation)
                {
                    return false;
                }

                if (owner.ResolvesErlangBif(operation) && NeverReturns(operation, []))
                {
                    return true;
                }

                if (!HasOrdinaryClosedTryTarget(operation))
                {
                    return false;
                }

                var signature = (operation.Function, operation.Arguments.Count);

                return !seen.Add(signature) || localFunctions[signature].Clauses.All(row => Accepts(row.Body));
            }
        }
    }
}
