using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record PairEdge(
            EventRecord Edge,
            int Length,
            int Coefficient,
            Expr.Call Lookup,
            EventRecord Target,
            int Position,
            PairNorm Norm,
            Expr.Unary Negate,
            FloatTerm Amount,
            Expr.Binary Factor,
            Expr.Binary Delta,
            Expr.Binary Product,
            SummedPair Result
        );

        private PairEdge? ReadPairEdge(Clause arm, bool reverse)
        {
            if (arm is not
                {
                    Patterns: [
                        Erlang.Pattern.Tuple
                    {
                        Items: [
                            Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable left, Erlang.Pattern.Variable right] },
                            var edge]
                    },
                        Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable x, Erlang.Pattern.Variable y] },
                        Erlang.Pattern.Variable id, Erlang.Pattern.Variable collection, Erlang.Pattern.Variable origin],
                    Guard: Expr.Binary { Operator: ErlangOperators.ExactEqual, Left: Expr.Variable key, Right: Expr.Variable selected },
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match { Pattern: var target, Value: Expr.Call lookup },
                        Expr.Match { Value: Expr.Case { Value: Expr.Tuple { Items: [_, Expr.Variable p] } } } normalization,
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable scale, Value: Expr.Binary
                            {
                                Operator: ErlangOperators.Multiply,
                                Left: Expr.Binary
                                {
                                    Operator: ErlangOperators.Multiply,
                                    Left: Expr.Unary { Operator: ErlangOperators.Minus, Operand: Expr.Variable k } negate,
                                    Right: Expr.Literal { Value: FloatTerm stretch }
                                } factor,
                                Right: Expr.Binary { Operator: ErlangOperators.Minus, Left: Expr.Variable r, Right: Expr.Variable l } delta
                            } product
                        },
                        var result]
                    }
                }
                || key.Name != (reverse ? right : left).Name || selected.Name != id.Name
                || !MatchesVariables(lookup.Arguments, reverse ? left : right, collection) || !TryResolveOrdinaryCallTarget(lookup, out _)
                || ReadEventRecord(edge) is not { Alias: null, Fields.Count: 2 } pair
                || !pair.Fields.TryGetValue(l.Name, out int length) || !pair.Fields.TryGetValue(k.Name, out int coefficient)
                || length >= coefficient
                || ReadEventRecord(target) is not { Alias: null, Fields.Count: 1 } row
                || !row.Fields.TryGetValue(p.Name, out int position)
                || ReadPairNorm(normalization, origin, new Erlang.Pattern.Variable(p.Name)) is not { } norm
                || r.Name != norm.Magnitude.Name
                || !DistinctBindings(
                    left,
                    right,
                    x,
                    y,
                    id,
                    collection,
                    origin,
                    scale,
                    norm.X,
                    norm.Y,
                    norm.Magnitude,
                    new Erlang.Pattern.Variable(l.Name),
                    new Erlang.Pattern.Variable(k.Name),
                    new Erlang.Pattern.Variable(p.Name)
                )
                || ReadSummedPair(
                    result,
                    norm,
                    x,
                    y,
                    scale
                ) is not { } sum)
                return null;

            return new(
                pair,
                length,
                coefficient,
                lookup,
                row,
                position,
                norm,
                negate,
                stretch,
                factor,
                delta,
                product,
                sum
            );
        }

        private bool TryEmitMirroredPairs(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null,
                    Patterns: [Erlang.Pattern.Tuple
                    {
                        Items: [
                        Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable first, Erlang.Pattern.Variable second] },
                        var skipped]
                    },
                        Erlang.Pattern.Variable input, ..],
                    Body: Expr.Variable same
                } equal, var a, var b, _]
                || first.Name != second.Name || IsWildcard(first) || !IsWildcard(skipped) || IsWildcard(input)
                || same.Name != input.Name || !IndependentVariables(equal.Patterns.Skip(1), first)
                || ReadPairEdge(a, false) is not { } left || ReadPairEdge(b, true) is not { } right
                || !left.Edge.Tag.Equals(right.Edge.Tag) || left.Edge.Count != right.Edge.Count
                || left.Length != right.Length || left.Coefficient != right.Coefficient
                || left.Norm.Failure.Function != right.Norm.Failure.Function)
                return false;

            int next = Label();
            int failed = Label();
            int other = Label();
            int badLeft = Label();
            int badRight = Label();
            EmitTupleArityGuard(0, 2, other);
            owner.EmitTuplePart(0, 0, 5);
            EmitTupleArityGuard(5, 2, other);
            owner.EmitTuplePart(5, 0, 6);
            owner.EmitTuplePart(5, 1, 5);
            owner.Op(ExactNotEqualTest, LabelTag, other);
            owner.Operand(XRegisterTag, 5);
            owner.Operand(XRegisterTag, 6);
            owner.EmitTuplePart(0, 1, 0);
            EmitDetailRecordTest(
                0,
                left.Edge.Count,
                left.Edge.Tag,
                other
            );
            EmitTupleArityGuard(1, 2, other);
            owner.EmitTuplePart(0, left.Length, 7);
            owner.EmitTuplePart(0, left.Coefficient, 0);
            owner.EmitTuplePart(1, 0, 8);
            owner.EmitTuplePart(1, 1, 9);
            EmitSide(
                left,
                false,
                next,
                badLeft
            );
            Mark(next);
            EmitSide(
                right,
                true,
                other,
                badRight
            );

            // Both tails receive exactly the two pre-destructuring values.
            Mark(failed);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            ReloadOutgoingY(5, 0);
            EmitProtectedProjectionTail(left.Norm.Failure, 6, location);
            Mark(other);
            owner.MoveRegister(
                XRegisterTag,
                1,
                XRegisterTag,
                0
            );
            owner.instructions.WriteByte(BeamEmissionFormat.Return);
            BadResult(left, badLeft);
            BadResult(right, badRight);

            return true;

            void BadResult(PairEdge edge, int label)
            {
                Mark(label);
                owner.EmitLine(CallLocation(edge.Lookup, location));
                owner.Op(BadMatch, XRegisterTag, 0);
            }

            void EmitSide(
                PairEdge edge,
                bool reverse,
                int alternative,
                int bad
            )
            {
                owner.Op(ExactEqualTest, LabelTag, alternative);
                owner.Operand(XRegisterTag, reverse ? 5 : 6);
                owner.Operand(XRegisterTag, 2);
                EmitFrameAllocation(10, 6);
                EmitFrameInitialization(0, 1);
                SaveOutgoingX(8, 1);
                SaveOutgoingX(9, 2);
                SaveOutgoingX(7, 3);
                SaveOutgoingX(0, 4);
                SaveOutgoingX(4, 5);
                owner.MoveRegister(
                    XRegisterTag,
                    3,
                    XRegisterTag,
                    1
                );
                owner.MoveRegister(
                    XRegisterTag,
                    reverse ? 6 : 5,
                    XRegisterTag,
                    0
                );
                EmitBranchCall(edge.Lookup, location);
                EmitDetailRecordTest(
                    0,
                    edge.Target.Count,
                    edge.Target.Tag,
                    bad
                );
                owner.EmitTuplePart(0, edge.Position, 0);
                var at = EmitPairNorm(
                    edge.Norm,
                    YRegisterTag,
                    5,
                    0,
                    1,
                    failed,
                    0,
                    [],
                    5,
                    false,
                    earlyArgument: reverse
                );
                EmitSpilledNorm(reverse);
                owner.EmitArithmeticLine(edge.Negate.SourceLine, ref at);
                EmitSizeInstruction(edge.Negate.Operator, 0, 3);
                owner.Operand(YRegisterTag, 4);
                owner.Operand(XRegisterTag, 3);
                ConvertRealResult();
                ReadRealLiteral(edge.Amount, 1);
                EmitRealBinary(
                    edge.Factor,
                    0,
                    1,
                    0,
                    ref at
                );
                ReadRealOperand(XRegisterTag, 0, 1);
                ReadRealOperand(
                    YRegisterTag,
                    3,
                    2,
                    convert: true
                );
                EmitRealBinary(
                    edge.Delta,
                    1,
                    2,
                    1,
                    ref at
                );
                EmitRealBinary(
                    edge.Product,
                    0,
                    1,
                    0,
                    ref at
                );
                EmitSummedPair(
                    edge.Result,
                    6,
                    false,
                    reverse,
                    at
                );
            }
        }
    }
}
