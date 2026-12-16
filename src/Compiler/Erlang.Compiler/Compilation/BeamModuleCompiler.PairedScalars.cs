using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record ScalarEndpoint(
            int Code,
            Term Encoded,
            Term Separator,
            Expr.Binary Operation
        );

        private static ScalarEndpoint? ReadScalarEndpoint(
            Expr expression,
            Erlang.Pattern.Variable bound,
            bool lower,
            params Erlang.Pattern.Variable[] visible
        )
        {
            if (expression is not Expr.ListComprehension
                {
                    Items: [Expr.List { Items: [var first, var marker, var last], Tail: null }],
                    Qualifiers: [
                    ComprehensionQualifier.Generator { Pattern: Erlang.Pattern.Variable input, Source: var source },
                    ComprehensionQualifier.Filter
                    {
                        Expression: Expr.Binary
                        {
                            Operator: ErlangOperators.Less,
                            Left: Expr.Variable left, Right: Expr.Variable right
                        }
                    }]
                }
                || !DistinctBindings([.. visible, input]) || (lower ? left : right).Name != input.Name
                || (lower ? right : left).Name != bound.Name || !TryFoldSourceConstant(marker, out var separator)
                || !TryFoldSourceConstant(source, out var singleton) || singleton is not Cons { Head: Integer point, Tail: Nil }
                || point.Value < 0 || point.Value > UtfSegmentLimits.MaximumScalar || !System.Text.Rune.IsValid((int)point.Value)
                || (lower ? point.Value == UtfSegmentLimits.MaximumScalar : point.Value == 0)
                || !ReadScalarSegment(lower ? first : last, out var fixedPart)
                || fixedPart is not Expr.Variable constant || input.Name != constant.Name
                || !ReadScalarSegment(lower ? last : first, out var dynamicPart)
                || dynamicPart is not Expr.Binary { Left: Expr.Variable variable, Right: Expr.Literal { Value: Integer delta } } operation
                || variable.Name != bound.Name || operation.Operator != (lower ? ErlangOperators.Minus : ErlangOperators.Plus)
                || !delta.Value.IsOne)
            {
                return null;
            }

            int code = (int)point.Value;
            var bytes = System.Text.Encoding.UTF8.GetBytes(char.ConvertFromUtf32(code));

            return new(
                code,
                new BitString(bytes),
                separator,
                operation
            );
        }

        private bool TryEmitPairedScalarRanges(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || function.Arity != 2
                || function.Clauses is not [
                {
                    Patterns: [Erlang.Pattern.Variable flag, Erlang.Pattern.List
                    {
                        Tail: null, Items: [
                        Erlang.Pattern.Literal start, Erlang.Pattern.Variable test, Erlang.Pattern.Variable first,
                        Erlang.Pattern.Literal between, Erlang.Pattern.Variable last, Erlang.Pattern.Literal stop]
                    }],
                    Guard: Expr.GuardAlternatives
                    {
                        Items: [
                            Expr.Binary
                        {
                            Operator: ErlangOperators.AndAlso,
                            Left: Expr.Binary { Operator: ErlangOperators.NumericEqual, Left: Expr.Variable lhs, Right: var prefix },
                            Right: Expr.Variable enabled
                        },
                            Expr.Binary
                        {
                            Operator: ErlangOperators.AndAlso,
                            Left: Expr.Binary { Operator: ErlangOperators.NumericEqual, Left: Expr.Variable other, Right: var empty },
                            Right: Expr.Unary { Operator: ErlangOperators.Not, Operand: Expr.Variable disabled }
                        }]
                    },
                    Body: Expr.List { Tail: null, Items: [Expr.Variable a, var middle, Expr.Variable b] }
                },
                {
                    Guard: null, Patterns: [var skipped, Erlang.Pattern.List
                    {
                        Tail: null, Items: [
                        Erlang.Pattern.Literal open, var unused,
                        BitPattern
                        {
                            Segments: [
                            {
                                Value: Erlang.Pattern.Variable low,
                                Specification: { Type: BitSegmentTypes.Utf8, Size: null, Signed: false, Endian: BitByteOrders.Big }
                            }]
                        },
                        Erlang.Pattern.Literal split,
                        BitPattern
                        {
                            Segments: [
                                {
                                    Value: Erlang.Pattern.Variable high,
                                    Specification: { Type: BitSegmentTypes.Utf8, Size: null, Signed: false, Endian: BitByteOrders.Big }
                                }]
                        },
                        Erlang.Pattern.Literal close]
                    }], Body: Expr.List { Tail: null, Items: [var before, var after] }
                },
                { Guard: null, Patterns: [var ignored, Erlang.Pattern.Variable original], Body: Expr.Variable returned }]
                || !DistinctBindings(
                    flag,
                    test,
                    first,
                    last
                ) || enabled.Name != flag.Name || disabled.Name != flag.Name
                || lhs.Name != test.Name || other.Name != test.Name || !TryFoldSourceConstant(prefix, out var trigger)
                || !IsNilExpression(empty) || first.Name != a.Name || last.Name != b.Name || !TryFoldSourceConstant(middle, out var separator)
                || !start.Value.Equals(open.Value) || !between.Value.Equals(split.Value) || !stop.Value.Equals(close.Value)
                || !IndependentVariables([skipped, unused], low, high) || !DistinctBindings(low, high)
                || !IndependentVariables([ignored], original) || IsWildcard(original) || original.Name != returned.Name
                || ReadScalarEndpoint(
                    before,
                    low,
                    true,
                    low,
                    high
                ) is not { } lower
                || ReadScalarEndpoint(
                    after,
                    high,
                    false,
                    low,
                    high
                ) is not { } upper
                || !HasOnlyLocalCalls(
                    function,
                    2,
                    (origin, call) =>
                    call.Arguments[0] is Expr.Variable input && origin.Arity > 0
                    && origin.Clauses.FirstOrDefault(row => HasUnshadowedInvocation(row, call)) is { } source
                    && source.Patterns[^1] is Erlang.Pattern.Variable arg && arg.Name == input.Name
                    && HasComparedColumn(origin, origin.Arity - 1)
                ))
            {
                return false;
            }

            int alternate = Label();
            int direct = Label();
            int ranges = Label();
            int omitLeft = Label();
            int join = Label();
            int omitRight = Label();
            int fallback = Label();
            owner.EmitNonemptyList(1, fallback);
            owner.EmitListParts(
                1,
                XRegisterTag,
                2,
                XRegisterTag,
                3
            );
            EmitColumnComparison(2, start.Value, fallback);
            foreach (int field in new[] { 2, 4, 5 })
            {
                owner.EmitNonemptyList(3, fallback);
                owner.EmitListParts(
                    3,
                    XRegisterTag,
                    field,
                    XRegisterTag,
                    3
                );
            }

            EmitColumnComparison(5, between.Value, fallback);
            owner.EmitNonemptyList(3, fallback);
            owner.EmitListParts(
                3,
                XRegisterTag,
                5,
                XRegisterTag,
                3
            );
            EmitColumnComparison(3, new Cons(stop.Value, Nil.Value), fallback);
            EmitColumnComparison(
                2,
                trigger,
                alternate,
                NumericEqualTest
            );
            EmitColumnComparison(
                0,
                Term.A(ErlangBooleanAtoms.True),
                direct,
                ExactNotEqualTest
            );
            Mark(alternate);
            owner.EmitNilTest(XRegisterTag, 2, ranges);
            EmitColumnComparison(
                0,
                Term.A(ErlangBooleanAtoms.True),
                ranges,
                ExactNotEqualTest
            );
            Mark(direct);
            EmitOwnedRecordHeap(3 * ConsHeapWords, 6);
            EmitFormattingSingleton(XRegisterTag, 5);
            EmitFormattingCons(() => owner.LiteralOperand(separator));
            EmitDigitCons(XRegisterTag, 4);
            owner.instructions.WriteByte(Return);

            Mark(ranges);
            MatchScalar(4, 6, 2);
            MatchScalar(5, 3, 3);

            // A one-element generator with a strict inequality has at most
            // one result. Narrow the interval on the success edge, then
            // evaluate and encode the adjusted scalar only on that edge.
            owner.Op(IsGreaterOrEqual, LabelTag, omitLeft);
            owner.EmitTypedRegister(
                2,
                IntegerTypeBits,
                0,
                UtfSegmentLimits.MaximumScalar
            );
            owner.LiteralOperand(Term.I(lower.Code + 1));
            Adjust(
                lower.Operation,
                2,
                0,
                lower.Code + 1,
                UtfSegmentLimits.MaximumScalar
            );
            EmitScalarSegment(
                0,
                4,
                4 * ConsHeapWords,
                lower.Code,
                UtfSegmentLimits.MaximumScalar - 1
            );
            EmitFormattingSingleton(XRegisterTag, 0);
            EmitFormattingCons(() => owner.LiteralOperand(lower.Separator));
            EmitFormattingCons(() => owner.LiteralOperand(lower.Encoded));
            EmitFormattingSingleton(XRegisterTag, 0);
            JumpTo(join);
            Mark(omitLeft);
            owner.EmitConstant(Nil.Value, 0);
            Mark(join);
            owner.Op(IsGreaterOrEqual, LabelTag, omitRight);
            owner.LiteralOperand(Term.I(upper.Code - 1));
            owner.EmitTypedRegister(
                3,
                IntegerTypeBits,
                0,
                UtfSegmentLimits.MaximumScalar
            );
            Adjust(
                upper.Operation,
                3,
                1,
                0,
                upper.Code - 1
            );
            EmitScalarSegment(
                1,
                2,
                4 * ConsHeapWords,
                1,
                upper.Code
            );
            EmitColumnCons(1, Term.List(upper.Separator, upper.Encoded), 1);
            EmitColumnCons(1, Nil.Value, 1);
            EmitColumnCons(1, Nil.Value, 1);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), 1, 0);
            owner.instructions.WriteByte(Return);
            Mark(omitRight);
            EmitOwnedRecordHeap(ConsHeapWords, 1);
            EmitFormattingSingleton(XRegisterTag, 0, new Cons(Nil.Value, Nil.Value));
            owner.instructions.WriteByte(Return);
            Mark(fallback);
            owner.MoveToX0(XRegisterTag, 1);
            owner.instructions.WriteByte(Return);

            return true;

            void MatchScalar(int source, int live, int destination)
            {
                owner.Op(StartBinaryMatch, LabelTag, fallback);
                owner.Operand(XRegisterTag, source);
                owner.Operand(BeamWire.UnsignedTag, 6);
                owner.Operand(XRegisterTag, 0);
                owner.Op(GetBinaryUtf8, LabelTag, fallback);
                owner.EmitTypedRegister(0, MatchableTypeBits);
                owner.Operand(BeamWire.UnsignedTag, live);
                owner.Operand(BeamWire.UnsignedTag, 0);
                owner.Operand(XRegisterTag, destination);
                EmitBinaryEnd(fallback);
            }

            void Adjust(
                Expr.Binary operation,
                int source,
                int target,
                long min,
                long max
            )
            {
                int line = operation.PreprocessorLine > 0 ? operation.PreprocessorLine : operation.SourceLine;
                if (line > 0)
                {
                    owner.EmitLine(new(operation.PreprocessorFile ?? location.File, line));
                }

                owner.Op(GcBifTwo, LabelTag, 0);
                owner.Operand(BeamWire.UnsignedTag, 4);
                owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, operation.Operator, 2));
                owner.EmitTypedRegister(
                    source,
                    IntegerTypeBits,
                    min,
                    max
                );
                owner.LiteralOperand(Term.I(1));
                owner.Operand(XRegisterTag, target);
            }
        }
    }
}
