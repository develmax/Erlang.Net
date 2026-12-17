using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // Consume tags in a single unchecked projection only if every
        // normal exit is a closed local pair with one of the expected tags.
        private bool ProvesPairTags(Expr.Call call, Atom first, Atom second)
        {
            if (!HasOrdinaryClosedTryTarget(call))
            {
                return false;
            }

            return localFunctions[(call.Function, call.Arguments.Count)].Clauses.All(clause => Valid(clause.Body));

            bool Valid(Expr body)
            {
                switch (body)
                {
                    case Expr.Sequence { Items: [.., var final] }:
                        return Valid(final);
                    case Expr.Tuple { Items: [Expr.Literal { Value: Atom tag }, _] }:
                        return tag.Name == first.Name || tag.Name == second.Name;
                    case Expr.Case decision:
                        return decision.Clauses.Count > 0 && decision.Clauses.All(row => Valid(row.Body));
                    default:
                        return TryFoldSourceConstant(body, out var value)
                            && value is TupleTerm { Items: [Atom key, _] } && (key.Name == first.Name || key.Name == second.Name);
                }
            }
        }

        private sealed record ProjectedPairMatch(
            Expr.Match Source,
            Expr.Call Query,
            Atom Tag,
            Pattern First,
            Erlang.Pattern.Variable Second
        );

        private ProjectedPairMatch? ReadProjectedPairMatch(Expr expression, Erlang.Pattern.Variable value)
        {
            if (expression is not Expr.Match
                {
                    Pattern: Erlang.Pattern.Tuple
                    {
                        Items: [
                        Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Tuple { Items: [var first, Erlang.Pattern.Variable second] }]
                    },
                    Value: Expr.Call query
                } match
                || !MatchesVariables(query.Arguments, value) || !TryResolveOrdinaryCallTarget(query, out var module))
            {
                return null;
            }

            return new(
                match,
                query with { Module = module },
                tag,
                first,
                second
            );
        }

        private BeamSourceLocation EmitProjectedPairMatch(ProjectedPairMatch match, BeamSourceLocation previous, int failure)
        {
            var at = EmitBranchCall(match.Query, previous);
            owner.EmitRecordTest(
                failure,
                XRegisterTag,
                0,
                match.Tag,
                2
            );
            owner.EmitTuplePart(0, 1, 1);
            owner.EmitTupleCheck(1, 2, failure);

            return at;
        }

        private bool TryEmitProjectedPairEffect(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Arity + 1 > BeamWire.MaximumArity
                || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input,
                        Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable first, Erlang.Pattern.Variable second] }, ..], Body: var expression
                } row] || row.Patterns.Skip(2).Any(p => p is not Erlang.Pattern.Variable))
            {
                return false;
            }

            var extra = row.Patterns.Skip(2).Cast<Erlang.Pattern.Variable>().ToArray();
            var names = new HashSet<string>(StringComparer.Ordinal);
            if (!BindOnce(names, [input, first, second, .. extra])
                || ReadReturningPairChoice(expression, names) is not { } outer
                || !MatchesVariables(outer.Query.Arguments, first)
                || !ProvesPairTags(outer.Query, outer.Success, outer.Other)
                || ReadReturningPairChoice(outer.Body, names) is not { } inner
                || inner.Query.Arguments is not [Expr.Variable bound,
                    Expr.Binary { Operator: ErlangOperators.Append, Left: Expr.Variable prefix } append]
                || bound.Name != second.Name || prefix.Name != outer.Bound.Name
                || !TryFoldSourceConstant(append.Right, out var suffix)
                || !TryResolveOrdinaryCallTarget(inner.Query, out var target)
                || inner.Body is not Expr.Sequence
                {
                    Items: [
                    var extract, Expr.Call effect, Expr.Tuple { Items: [Expr.Literal tag, Expr.Variable returned] }]
                }
                || ReadProjectedPairMatch(extract, inner.Bound) is not { } pair
                || !IsEffectWildcard(pair.First) || !BindOnce(names, pair.Second) || returned.Name != pair.Second.Name
                || effect.Arguments is not [Expr.Variable root, Expr.Variable found, Expr.Tuple product, ..]
                || root.Name != input.Name || found.Name != inner.Bound.Name
                || !MatchesVariables(product.Items, first, pair.Second)
                || !MatchesVariables(effect.Arguments.Skip(3).ToArray(), extra)
                || !TryResolveOrdinaryCallTarget(effect, out var module))
            {
                return false;
            }

            int width = function.Arity;
            int frame = width + 2;
            int entry = owner.nextLabel - 2;
            int accepted = Label();
            int passthrough = Label();
            int failed = Label();
            int invalid = Label();
            owner.EmitTupleCheck(1, 2, entry);
            EmitFrameAllocation(width, frame);
            EmitFrameInitialization(0, 1);
            for (int i = width - 1; i >= 2; i--)
            {
                SaveOutgoingX(i, frame - i);
            }

            SaveOutgoingX(0, frame - 1);
            EmitRangeProjection(1, 0, 2);
            EmitRangeProjection(1, 1, 1);
            ReloadOutgoingY(2, 0);
            var at = EmitBranchCall(outer.Query, location);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitAtomTest(1, outer.Success.Name, passthrough);
            owner.EmitTuplePart(0, 1, 0);
            owner.EmitConstant(suffix, 1);
            owner.EmitArithmeticLine(append.SourceLine, ref at);
            EmitAppend();
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            ReloadOutgoingY(1, 0);
            EmitFrameInitialization(1, 2);
            at = EmitBranchCall(inner.Query with { Module = target }, at);
            EmitReturningPairChoice(
                inner,
                accepted,
                passthrough,
                invalid
            );
            Mark(accepted);
            EmitRangeProjection(0, 1, 1);
            ReloadOutgoingY(1, 0);
            at = EmitProjectedPairMatch(pair, at, failed);
            EmitOwnedRecordHeap(3, 2);
            EmitRangeProjection(1, 1, 0);
            owner.EmitTagMatchTuple(2, (YRegisterTag, 2), (YRegisterTag, 0));
            ReloadOutgoingY(1, 1);
            for (int i = width - 1; i >= 2; i--)
            {
                ReloadOutgoingY(frame - i, i + 1);
            }

            ReloadOutgoingY(frame - 1, 0);
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                frame - 1
            );
            EmitRangeTrim(frame - 1, 1);
            EmitBranchCall(effect with { Module = module }, at);
            EmitOwnedRecordHeap(3, 0);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(tag.Value);
            owner.Operand(YRegisterTag, 0);
            owner.EmitFrameReturn(1);

            Mark(passthrough);
            owner.EmitFrameReturn(frame);
            EmitRowFailure(
                failed,
                pair.Source,
                XRegisterTag,
                0
            );
            Mark(invalid);
            EmitCaseEnd(CaseSourceLocation(inner.Decision));

            return true;
        }
    }
}
