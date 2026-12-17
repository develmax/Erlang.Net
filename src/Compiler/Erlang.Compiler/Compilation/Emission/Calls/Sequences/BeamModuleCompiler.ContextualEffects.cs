using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record ContextualEffect(
            Expr.Call Call,
            Term LookupKey,
            Term[] Fixed,
            int Count
        )
        {
            public int Words => Count * ConsHeapWords;
        }

        private ContextualEffect? ReadContextualEffect(Expr expression, params Erlang.Pattern.Variable[] values)
        {
            if (expression is not Expr.Call
                {
                    Arguments: [
                    Expr.Call { Function: AutoImportNames.Get, Arguments: [var key] } probe, .., var payload]
                } call
                || call.Arguments.Count < 3 || !owner.ResolvesErlangBif(probe) || !TryFoldSourceConstant(key, out var literal)
                || !TryResolveOrdinaryCallTarget(call, out _) || (values.Length == 0 ? !IsNilExpression(payload)
                    : payload is not Expr.List { Tail: null } list || !MatchesVariables(list.Items, values)))
                return null;

            var constants = new List<Term>();
            foreach (var input in call.Arguments.Skip(1).SkipLast(1))
            {
                if (!TryFoldSourceConstant(input, out var value))
                    return null;

                constants.Add(value);
            }

            return new(
                call,
                literal,
                constants.ToArray(),
                values.Length
            );
        }

        private void PrepareContextualEffect(ContextualEffect step, params (int Tag, int Register)[] values)
        {
            owner.Op(BifOne, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, AutoImportNames.Get, 1));
            owner.LiteralOperand(step.LookupKey);
            owner.Operand(XRegisterTag, 0);
            int destination = step.Call.Arguments.Count - 1;
            int? tail = null;
            for (int i = values.Length - 1; i >= 0; i--)
            {
                var head = values[i];
                int target = i == 0 ? destination : 1;
                EmitBranchCons(() => owner.Operand(head.Tag, head.Register), tail, target);
                tail = target;
            }

            // BEAM moves boxed operands before the short literal loads.
            var moves = step.Fixed.Select((value, index) => (Value: value, Register: index + 1)).ToList();
            if (values.Length == 0)
            {
                moves.Add((Nil.Value, destination));
                moves.Reverse();
            }

            foreach (var pair in moves.Where(p => p.Value is not (Atom or Nil or Integer)))
                owner.EmitConstant(pair.Value, pair.Register);

            foreach (var pair in moves.Where(p => p.Value is Atom or Nil or Integer).OrderByDescending(p => p.Register))
                owner.EmitConstant(pair.Value, pair.Register);
        }

        private bool TryEmitTupleEffectAlternatives(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || function.Arity >= FirstReservedXRegister - 1 || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Tuple
                    {
                        Items: [Erlang.Pattern.Variable field,
                        Erlang.Pattern.Literal marker]
                    }, Erlang.Pattern.Variable key, ..] first,
                    Body: Expr.Sequence { Items: [var notify, var result] }
                },
                {
                    Guard: null, Patterns: [AliasPattern alias, Erlang.Pattern.Variable secondKey, ..] second,
                    Body: Expr.Sequence { Items: [var report, Expr.Call tail] }
                }]
                || !DistinctBindings(field, key) || !IndependentVariables(first.Skip(2), field, key)
                || !TryReadPatternAlias(alias, out var pair, out var shape)
                || shape is not Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable name, Erlang.Pattern.Variable code] }
                || !IndependentVariables(
                    second.Skip(1),
                    name,
                    code,
                    pair
                ) || second.Skip(1).Any(IsWildcard)
                || !DistinctBindings(
                    name,
                    code,
                    pair,
                    secondKey
                ) || !TryFoldSourceConstant(result, out var literal)
                || ReadContextualEffect(notify, field, key) is not { } onMatch
                || ReadContextualEffect(
                    report,
                    code,
                    name,
                    secondKey
                ) is not { } onMiss
                || !MatchesVariables(tail.Arguments, [pair, .. second.Skip(1).Cast<Erlang.Pattern.Variable>()])
                || !TryResolveOrdinaryCallTarget(tail, out _))
                return false;

            int width = function.Arity;
            int general = Label();
            EmitTupleArityGuard(0, 2, failure);
            owner.EmitTuplePart(0, 0, width);
            owner.EmitTuplePart(0, 1, width + 1);
            owner.Op(ExactEqualTest, LabelTag, general);
            owner.Operand(XRegisterTag, width + 1);
            owner.LiteralOperand(marker.Value);
            EmitFrameAllocation(width + 1, 0, onMatch.Words);
            PrepareContextualEffect(onMatch, (XRegisterTag, width), (XRegisterTag, 1));
            EmitBranchCall(onMatch.Call, location);
            owner.EmitConstant(literal, 0);
            owner.EmitFrameReturn(0);
            Mark(general);
            EmitFrameAllocation(width + 2, width, onMiss.Words);
            for (int i = 0; i < width; i++)
                SaveOutgoingX(width - 1 - i, i);

            PrepareContextualEffect(
                onMiss,
                (XRegisterTag, width + 1),
                (XRegisterTag, width),
                (XRegisterTag, 1)
            );
            var at = EmitBranchCall(onMiss.Call, location);
            for (int i = 0; i < width; i++)
                ReloadOutgoingY(i, width - 1 - i);

            EmitProtectedProjectionTail(tail, width, at);

            return true;
        }

        private bool TryEmitDiscriminatedProjection(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || owner.receiveScratchRegisters is not null
                || function.Arity < 2 || function.Arity >= FirstReservedXRegister || function.Clauses.Count is < 2 or > 3
                || function.Clauses[^2] is not
                {
                    Guard: null, Patterns: [Erlang.Pattern.Tuple
                    {
                        Items: [
                    Erlang.Pattern.Variable field, Erlang.Pattern.Literal tag]
                    }, ..] projected, Body: var action
                }
                || function.Clauses[^1] is not { Guard: null, Patterns: var plain, Body: Expr.Call otherwise }
                || IsWildcard(field) || !IndependentVariables(projected.Skip(1), field)
                || !IndependentVariables(plain) || !Prefix(plain, otherwise))
                return false;

            var inputs = projected.Skip(1).Prepend(field).Cast<Erlang.Pattern.Variable>().ToArray();
            Term? result = null;
            if (action is Expr.Sequence { Items: [var effect, var end] })
            {
                if (!TryFoldSourceConstant(end, out result))
                    return false;

                action = effect;
            }

            if (action is not Expr.Call selected || !Prefix(inputs, selected))
                return false;

            Expr.Call? immediate = null;
            Term? sentinel = null;
            if (function.Clauses.Count == 3)
            {
                if (function.Clauses[0] is not { Guard: null, Patterns: [.., Erlang.Pattern.Literal literal] earlier, Body: Expr.Call first }
                    || !IndependentVariables(earlier.SkipLast(1)) || !Prefix(earlier.SkipLast(1).ToArray(), first))
                    return false;

                immediate = first;
                sentinel = literal.Value;
            }
            else if (result is null || !HasOnlyLocalCalls(function, function.Arity, BoundPair))
                return false;

            int arity = function.Arity;
            if (immediate is not null)
            {
                int check = Label();
                owner.Op(ExactEqualTest, LabelTag, check);
                owner.Operand(XRegisterTag, arity - 1);
                owner.LiteralOperand(sentinel!);
                EmitPreparedTail(immediate, location);
                Mark(check);
            }

            int fallback = Label();
            if (immediate is not null)
                EmitTupleArityGuard(0, 2, fallback);

            owner.EmitTuplePart(0, 1, arity);
            owner.Op(ExactEqualTest, LabelTag, fallback);
            owner.Operand(XRegisterTag, arity);
            owner.LiteralOperand(tag.Value);
            if (result is not null)
                EmitFrameAllocation(selected.Arguments.Count, 0);

            owner.EmitTuplePart(0, 0, 0);
            if (result is null)
                EmitPreparedTail(selected, location);
            else
            {
                EmitBranchCall(selected, location);
                owner.EmitConstant(result, 0);
                owner.EmitFrameReturn(0);
            }

            Mark(fallback);
            EmitPreparedTail(otherwise, location);

            return true;

            bool Prefix(IReadOnlyList<Erlang.Pattern> arguments, Expr.Call call)
            {
                int count = call.Arguments.Count;
                if (count < 1 || count > arguments.Count || !TryResolveOrdinaryCallTarget(call, out _))
                    return false;

                var values = arguments.Take(count).Cast<Erlang.Pattern.Variable>().ToArray();

                return !values.Any(IsWildcard) && MatchesVariables(call.Arguments, values);
            }

            static bool BoundPair(FunctionDefinition caller, Expr.Call call)
            {
                if (call.Arguments[0] is Expr.Tuple tuple)
                    return tuple.Items.Count == 2;

                return call.Arguments[0] is Expr.Variable source && caller.Clauses.Any(row => HasUnshadowedInvocation(row, call)
                    && row.Patterns.OfType<AliasPattern>().Any(alias => TryReadPatternAlias(alias, out var bound, out var pair)
                        && !IsWildcard(bound) && bound.Name == source.Name && pair is Erlang.Pattern.Tuple { Items.Count: 2 }));
            }
        }
    }
}
