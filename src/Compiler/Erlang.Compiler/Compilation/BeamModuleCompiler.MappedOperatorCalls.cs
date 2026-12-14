using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitMappedOperatorCalls(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [{ Guard: null } row])
            {
                return false;
            }

            return TryEmitSingleReceiverCall(function, row) || TryEmitProtectedMeasuredCall(function, row, failure);
        }

        private bool TryEmitSingleReceiverCall(FunctionDefinition function, Clause row)
        {
            if (row.Patterns is not [Erlang.Pattern.Variable recipient, Erlang.Pattern.Variable data]
                || row.Body is not Expr.Sequence
                {
                    Items: [
                        Expr.Match { Pattern: MapPattern shape, Value: Expr.Variable source } match,
                        Expr.Match { Pattern: Erlang.Pattern.Variable response, Value: Expr.Call invoke },
                        var exit
                    ]
                }
                || ReadAtomMapFields(shape) is not [var pair] || source.Name != data.Name
                || !DistinctBindings(
                    recipient,
                    data,
                    pair.Variable,
                    response
                )
                || ReadRecordApplyTarget(invoke, pair.Variable.Name) is not { Arguments.Length: 0 } method
                || ReadResponseEnvelope(exit, recipient.Name) is not { Data: Expr.Variable payload } envelope
                || payload.Name != response.Name || !HasClosedMapSource(function, 1))
            {
                return false;
            }

            int invalid = Label();
            int missing = Label();
            EmitKnownMapFields(
                XRegisterTag,
                1,
                missing,
                (pair.Key, XRegisterTag, 2)
            );
            owner.EmitRecordTest(
                invalid,
                XRegisterTag,
                2,
                Term.A(method.Access.Name),
                method.Access.Arity
            );
            EmitFrameAllocation(3, 1);
            SaveOutgoingX(0, 0);
            owner.EmitTuplePart(2, method.Access.Index, 0);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            owner.MoveToX0(XRegisterTag, 2);
            owner.EmitConstant(method.Method, 2);
            EmitPreparedApply(
                invoke,
                1,
                null,
                location
            );
            EmitComputedResponse(envelope, 0, 1);
            Mark(invalid);
            owner.Op(BadRecord, XRegisterTag, 2);
            EmitColumnMatchFailure(
                missing,
                match,
                XRegisterTag,
                1
            );

            return true;
        }

        private static bool IsUnchangedSuccess(IReadOnlyList<Clause> clauses, HashSet<string> bound)
        {
            if (clauses.Count == 0)
            {
                return true;
            }

            if (clauses[^1] is not { Guard: null, Patterns: [Erlang.Pattern.Variable whole], Body: Expr.Variable same }
                || !DistinctBindings(whole) || whole.Name != same.Name || bound.Contains(whole.Name))
            {
                return false;
            }

            foreach (var row in clauses.SkipLast(1))
            {
                if (row is not { Guard: null, Patterns: [Erlang.Pattern.Tuple pattern], Body: Expr.Tuple tuple }
                    || pattern.Items.Count != tuple.Items.Count)
                {
                    return false;
                }

                for (int i = 0; i < tuple.Items.Count; i++)
                {
                    if (pattern.Items[i] is Erlang.Pattern.Literal test && tuple.Items[i] is Expr.Literal output && test.Value.Equals(output.Value))
                    {
                        continue;
                    }
                    if (pattern.Items[i] is not Erlang.Pattern.Variable field || tuple.Items[i] is not Expr.Variable copy
                        || IsWildcard(field) || copy.Name != field.Name)
                    {
                        return false;
                    }
                }
            }

            return true;
        }

        private bool TryEmitProtectedMeasuredCall(FunctionDefinition function, Clause row, int failure)
        {
            if (row.Patterns.Count is not (1 or 2) || ReadAliasedMapCell(row.Patterns[0]) is not { } column
                || row.Body is not Expr.Try
                {
                    After: null, Body: Expr.Call
                    {
                        Arguments: [Expr.Variable state, Expr.Variable value, Expr.Call measure, ..]
                    } consume,
                    Catches: [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Tuple
                        {
                            Items: [Erlang.Pattern.Literal { Value: Atom kind }, Erlang.Pattern.Literal { Value: Atom reason }, var trace]
                        }], Body: var one
                    },
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal type, var any, var ignored] }], Body: var two
                    }
                    ]
                } attempt
                || !type.Value.Equals(kind) || !IsEffectWildcard(trace) || !IsEffectWildcard(any) || !IsEffectWildcard(ignored)
                || !AttributeLiteral.TryNormalizeConstant(one, out var known) || !AttributeLiteral.TryNormalizeConstant(two, out var unknown)
                || column.Map.Name != state.Name || column.Value.Name != value.Name || !HasOrdinaryClosedTryTarget(consume)
                || !HasClosedMapSource(function) || !TryResolveOrdinaryCallTarget(measure, out var module)
                || measure.Arguments is not [Expr.Variable input, ..] || input.Name != value.Name
                || consume.Arguments.Count != function.Arity + 2)
            {
                return false;
            }

            var bound = new HashSet<string>([state.Name, value.Name], StringComparer.Ordinal);
            if (function.Arity == 2 && (row.Patterns[1] is not Erlang.Pattern.Variable param || !BindOnce(bound, param)
                    || consume.Arguments[3] is not Expr.Variable extra || param.Name != extra.Name)
                || !IsUnchangedSuccess(attempt.Clauses, bound))
            {
                return false;
            }

            var constants = new List<Term>();
            foreach (var expr in measure.Arguments.Skip(1))
            {
                if (!AttributeLiteral.TryNormalizeConstant(expr, out var literal))
                {
                    return false;
                }
                constants.Add(literal);
            }

            int caught = Label();
            int alternate = Label();
            int reraised = Label();
            int cells = function.Arity + 1;
            EmitKnownMapFields(
                XRegisterTag,
                0,
                failure,
                (column.Key, XRegisterTag, function.Arity)
            );
            EmitBranchFrame(cells, 0, 1);
            owner.Op(TryEnter, YRegisterTag, cells);
            owner.Operand(LabelTag, caught);
            owner.MoveToX0(XRegisterTag, function.Arity);
            for (int i = 0; i < constants.Count; i++)
            {
                owner.EmitConstant(constants[i], i + 1);
            }

            var at = EmitBranchCall(measure with { Module = module }, location);
            var loads = new List<(int Destination, int Source)> { (0, cells - 1), (1, 0) };
            if (function.Arity == 2)
            {
                loads.Add((3, 1));
            }
            owner.EmitOrderedTailMoves([(2, 0)], [], loads);
            EmitFrameInitialization(0, cells);
            EmitBranchCall(consume, at);
            owner.Op(TryEnd, YRegisterTag, cells);
            owner.EmitFrameReturn(cells + 1);
            Mark(caught);
            owner.Op(TryCase, YRegisterTag, cells);
            owner.Op(ExactEqualTest, LabelTag, reraised);
            owner.EmitTypedRegister(0, AtomTypeBits);
            owner.LiteralOperand(kind);
            owner.EmitAtomTest(1, reason.Name, alternate);
            owner.EmitConstant(known, 0);
            owner.EmitFrameReturn(cells + 1);
            Mark(alternate);
            owner.EmitConstant(unknown, 0);
            owner.EmitFrameReturn(cells + 1);
            Mark(reraised);
            owner.Op(Raise, XRegisterTag, 2);
            owner.Operand(XRegisterTag, 1);

            return true;
        }
    }
}
