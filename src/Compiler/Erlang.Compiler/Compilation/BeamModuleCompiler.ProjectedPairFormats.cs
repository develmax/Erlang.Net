using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // Two disjoint tuple arities can carry either a split product
        // or a representation from which the product must first be read.
        private sealed record ProjectedPairCalls(
            Expr.Call First,
            Expr.Call Second,
            Expr.Call? Convert,
            Erlang.Pattern.Variable Left,
            Erlang.Pattern.Variable Right
        );

        private ProjectedPairCalls? ReadProjectedPairCalls(
            IReadOnlyList<Expr> steps,
            Erlang.Pattern.Variable left,
            Erlang.Pattern.Variable right,
            Erlang.Pattern.Variable context,
            Erlang.Pattern.Variable outer
        )
        {
            if (steps.Count < 2
                || steps[0] is not Expr.Match
                {
                    Pattern: Erlang.Pattern.Variable x,
                    Value: Expr.Call { Arguments: [Expr.Variable input, Expr.Variable state, ..] } first
                }
                || steps[1] is not Expr.Match
                {
                    Pattern: Erlang.Pattern.Variable y,
                    Value: Expr.Call { Arguments: [var operand, Expr.Variable other] } second
                }
                || !DistinctBindings(
                    left,
                    right,
                    context,
                    outer,
                    x,
                    y
                )
                || input.Name != left.Name || state.Name != context.Name || other.Name != context.Name
                || first.Arguments.Count >= FirstReservedXRegister
                || !first.Arguments.Skip(2).All(arg => AttributeLiteral.TryNormalizeConstant(arg, out _))
                || !BindActionCall(ref first) || !BindActionCall(ref second))
            {
                return null;
            }

            Expr.Call? conversion = null;
            if (operand is Expr.Call { Arguments: [Expr.Variable source] } convert
                && source.Name == right.Name && BindActionCall(ref convert))
            {
                conversion = convert;
            }
            else if (operand is not Expr.Variable value || value.Name != right.Name)
            {
                return null;
            }

            return new(
                first,
                second,
                conversion,
                x,
                y
            );
        }

        private bool TryEmitProjectedPairFormats(FunctionDefinition function, Atom omitted, int failure)
        {
            if (function.Clauses.Count != 3)
            {
                return false;
            }

            var first = function.Clauses[1];
            var second = function.Clauses[2];
            if (first.Patterns[0] is Erlang.Pattern.Tuple { Items.Count: 3 })
            {
                (second, first) = (first, second);
            }

            if (first is not
                {
                    Guard: null, Patterns: [
                        Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom packed }, Erlang.Pattern.Variable raw] },
                        Erlang.Pattern.Variable inputState
                    ],
                    Body: Expr.Case
                    {
                        Value: Expr.Call { Arguments: [Expr.Variable source, var options] } parse,
                        Clauses: [
                            {
                                Guard: null, Patterns: [
                                    Erlang.Pattern.List { Items: [Erlang.Pattern.Variable a, Erlang.Pattern.Variable b], Tail: null }
                                ],
                                Body: Expr.Sequence { Items: [_, _, var output] and var steps }
                            }
                        ]
                    } decision
                }
                || source.Name != raw.Name || !BindActionCall(ref parse)
                || !AttributeLiteral.TryNormalizeConstant(options, out Term option)
                || ReadProjectedPairCalls(
                    steps,
                    a,
                    b,
                    inputState,
                    raw
                ) is not { Convert: { } convert } split
                || (output is Expr.RecordConstruction { Wildcard: null } record ? RecordExpressions.Create(record) : output) is not
                    Expr.Tuple { Items: [Expr.Literal { Value: Atom tagged }, Expr.Variable u, Expr.Variable v] }
                || u.Name != split.Left.Name || v.Name != split.Right.Name
                || second is not
                {
                    Guard: null, Patterns: [
                        Erlang.Pattern.Tuple
                    {
                        Items: [Erlang.Pattern.Literal { Value: Atom pair }, Erlang.Pattern.Variable left, Erlang.Pattern.Variable right]
                    },
                        Erlang.Pattern.Variable state
                    ],
                    Body: Expr.Sequence
                    {
                        Items: [_, _,
                            Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable composed,
                            Value: Expr.Call
                            {
                                Arguments: [Expr.Call
                                {
                                    Arguments: [var format, Expr.List
                                    {
                                        Items: [Expr.Variable printedLeft, Expr.Variable printedRight], Tail: null
                                    }]
                                } render]
                            } flatten
                        },
                            Expr.Tuple { Items: [Expr.Literal { Value: Atom resultTag }, Expr.Variable result] }
                        ] and var directSteps
                    }
                }
                || !AttributeLiteral.TryNormalizeConstant(format, out Term constant)
                || !BindActionCall(ref render) || !BindActionCall(ref flatten)
                || ReadProjectedPairCalls(
                    directSteps,
                    left,
                    right,
                    state,
                    composed
                ) is not { Convert: null } direct
                || result.Name != composed.Name || printedLeft.Name != direct.Left.Name || printedRight.Name != direct.Right.Name)
            {
                return false;
            }

            int pairArm = Label();
            int rawArm = Label();
            int nonTuple = Label();
            int rejected = Label();
            EmitProjectionTest(IsTuple, 0, nonTuple);
            owner.EmitKnownTupleArities(failure, [(2, rawArm), (3, pairArm)]);

            Mark(pairArm);
            owner.EmitTuplePart(0, 0, 2);
            owner.EmitTuplePart(0, 2, 3);
            owner.EmitAtomTest(2, pair.Name, failure);
            EmitFrameAllocation(4, 2);
            SaveOutgoingX(3, 0);
            SaveOutgoingX(1, 1);
            owner.EmitTuplePart(0, 1, 0);
            for (int i = direct.First.Arguments.Count - 1; i >= 2; i--)
            {
                owner.EmitConstant(direct.First.Arguments[i], i);
            }

            var at = EmitBranchCall(direct.First, location);
            ReloadOutgoingY(0, 2);
            ReloadOutgoingY(1, 1);
            SaveOutgoingX(0, 1);
            EmitRangeTrim(1, 1);
            owner.MoveToX0(XRegisterTag, 2);
            at = EmitBranchCall(direct.Second, at);
            EmitOwnedRecordHeap(2 * ConsHeapWords, 1);
            EmitFormatCons(
                XRegisterTag,
                0,
                null,
                0,
                0
            );
            EmitFormatCons(
                YRegisterTag,
                0,
                XRegisterTag,
                0,
                1
            );
            EmitRangeTrim(1, 0);
            owner.EmitConstant(constant, 0);
            at = EmitBranchCall(render, at);
            EmitBranchCall(flatten, at);
            EmitTaggedRegisterResult(resultTag);
            owner.EmitFrameReturn(0);

            Mark(rawArm);
            owner.EmitTuplePart(0, 0, 2);
            owner.EmitAtomTest(2, packed.Name, failure);
            EmitFrameAllocation(2, 2);
            EmitFrameInitialization(0, 1);
            SaveOutgoingX(1, 1);
            owner.EmitTuplePart(0, 1, 0);
            owner.EmitConstant(option, 1);
            at = EmitBranchCall(parse, location);
            EmitProjectList(
                0,
                1,
                2,
                rejected
            );
            EmitProjectionTest(IsNonemptyList, 2, rejected);
            owner.EmitListParts(
                2,
                YRegisterTag,
                0,
                XRegisterTag,
                2
            );
            owner.EmitNilTest(XRegisterTag, 2, rejected);
            for (int i = 2; i < split.First.Arguments.Count; i++)
            {
                owner.EmitConstant(split.First.Arguments[i], i);
            }

            owner.MoveToX0(XRegisterTag, 1);
            ReloadOutgoingY(1, 1);
            at = EmitBranchCall(split.First, at);
            owner.Op(Swap, YRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            at = EmitBranchCall(convert, at);
            ReloadOutgoingY(1, 1);
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                1
            );
            EmitRangeTrim(1, 1);
            EmitBranchCall(split.Second, at);
            EmitOwnedRecordHeap(4, 1);
            owner.EmitTupleHeader(XRegisterTag, 3);
            owner.LiteralOperand(tagged);
            owner.Operand(YRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(1);
            EmitTransformOmission(omitted, nonTuple, failure);
            Mark(rejected);
            EmitCaseEnd(CaseSourceLocation(decision));

            return true;
        }
    }
}
