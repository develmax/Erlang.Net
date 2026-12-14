using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record GuardedPairProjection(int Width, Expr.Call Convert, CallArgumentConstructions Result);

        private GuardedPairProjection? ReadGuardedPairProjection(Clause row, Atom tag)
        {
            if (row is not
                {
                    Patterns: [Erlang.Pattern.Tuple
                    {
                        Items: [Erlang.Pattern.Literal { Value: Atom key }, Erlang.Pattern.Tuple
                        {
                            Items: [Erlang.Pattern.Variable input, Erlang.Pattern.Variable saved]
                        }]
                    }],
                    Guard: Expr.Binary guard,
                    Body: Expr.Sequence
                    {
                        Items: [Expr.Match { Pattern: Erlang.Pattern.Variable result, Value: Expr.Call call }, var output]
                    }
                }
                || !key.Equals(tag) || !DistinctBindings(input, saved, result)
                || ReadTupleArityGuard(guard) is not { Value: Expr.Variable measured, Arity: var width }
                || measured.Name != input.Name || (guard.Left as Expr.Call ?? guard.Right as Expr.Call) is not { } size
                || !owner.ResolvesErlangBif(size) || !MatchesVariables(call.Arguments, input) || !BindActionCall(ref call)
                || ReadCallArgumentConstructions(
                    [output],
                    -1,
                    new Dictionary<string, int> { [saved.Name] = 0 },
                    inputs: new Dictionary<string, int> { [result.Name] = 0 }
                ) is not { Live: 1, Moves.Count: 0 } plan)
            {
                return null;
            }

            return new(width, call, plan);
        }

        // The first width comparison is separated from tuple_size by
        // the delayed field read. Fold subsequent adjacent comparisons
        // into test_arity. Keep X0 intact through every failure edge.
        private bool TryEmitGuardedPairProjections(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure
                || function.Clauses.Count < 3 || function.Clauses[0].Patterns is not [
                    Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom tag }, _] }
                ]
                || function.Clauses[^1] is not
                {
                    Guard: null, Patterns: [Erlang.Pattern.Tuple
                    {
                        Items: [Erlang.Pattern.Literal { Value: Atom alt }, var ignored]
                    }],
                    Body: var fallback
                }
                || !IsEffectWildcard(ignored) || alt.Equals(tag) || !TryFoldSourceConstant(fallback, out var literal))
            {
                return false;
            }

            var widths = new HashSet<int>();
            var branches = new List<GuardedPairProjection>();
            foreach (var row in function.Clauses.SkipLast(1))
            {
                if (ReadGuardedPairProjection(row, tag) is not { } branch || !widths.Add(branch.Width))
                {
                    return false;
                }

                branches.Add(branch);
            }

            var ordered = new[] { tag, alt }.OrderBy(key => key, MapKeyOrder).ToArray();
            var labels = ordered.Reverse().ToDictionary(key => key, _ => Label());
            owner.EmitTupleCheck(0, 2, failure);
            owner.EmitTuplePart(0, 0, 1);
            EmitAtomMatrixSelection(1, failure, ordered.Select(key => (key, labels[key])));
            foreach (var key in ordered.Reverse())
            {
                Mark(labels[key]);
                if (key.Equals(alt))
                {
                    owner.EmitLiteralReturn(literal);
                    continue;
                }

                owner.EmitTuplePart(0, 1, 1);
                owner.EmitTupleCheck(1, 2, failure);
                owner.EmitTuplePart(1, 0, 2);
                EmitProjectionTest(IsTuple, 2, failure);
                EmitUnaryGuardInstruction(AutoImportNames.TupleSize, 0);
                owner.EmitTypedRegister(2, TupleTypeBits);
                owner.Operand(XRegisterTag, 3);
                owner.EmitTuplePart(1, 1, 1);
                for (int i = 0; i < branches.Count; i++)
                {
                    var branch = branches[i];
                    int next = i + 1 == branches.Count ? failure : Label();
                    if (i > 0)
                    {
                        owner.Op(TestArity, LabelTag, next);
                        owner.Operand(XRegisterTag, 2);
                        owner.Operand(BeamWire.UnsignedTag, branch.Width);
                    }
                    else
                    {
                        owner.Op(ExactEqualTest, LabelTag, next);
                        owner.EmitTypedRegister(
                            3,
                            IntegerTypeBits,
                            0,
                            MaxTupleArity
                        );
                        owner.Operand(BeamWire.IntegerTag, branch.Width);
                    }

                    EmitFrameAllocation(3, 1);
                    SaveOutgoingX(1, 0);
                    owner.MoveRegister(
                        XRegisterTag,
                        2,
                        XRegisterTag,
                        0
                    );
                    EmitBranchCall(branch.Convert, location);
                    EmitCallArgumentConstructions(branch.Result, -1);
                    owner.EmitFrameReturn(1);
                    if (next != failure)
                    {
                        Mark(next);
                    }
                }
            }

            return true;
        }
    }
}
