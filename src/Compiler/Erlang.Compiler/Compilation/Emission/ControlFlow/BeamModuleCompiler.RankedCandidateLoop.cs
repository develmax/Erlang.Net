using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitRankedCandidateLoop(FunctionDefinition function, int failure)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || function.IsInlineFailure || owner.receiveScratchRegisters is not null
                || owner.IsDeclaredNative((function.Name, function.Arity)) || function.Clauses.Count != 3
                || function.Arity is not (3 or 4) || function.Clauses.Any(c => c.Guard is not null))
                return false;

            bool measured = function.Arity == 3;
            int collection = measured ? 1 : 0;
            int subject = 1 - collection;
            int score = 2;
            int winner = function.Arity - 1;
            var loop = function.Clauses[measured ? 2 : 0];
            var vacant = function.Clauses[measured ? 0 : 1];
            var final = function.Clauses[measured ? 1 : 2];
            if (loop.Patterns[collection] is not Erlang.Pattern.List { Items: [var head], Tail: Erlang.Pattern.Variable tail }
                || loop.Patterns[subject] is not Erlang.Pattern.Variable input || loop.Patterns[score] is not Erlang.Pattern.Variable rank
                || loop.Patterns[winner] is not Erlang.Pattern.Variable previous || !DistinctBindings(input, tail, rank)
                || !IsEmptyListPattern(vacant.Patterns[collection]) || !IsEmptyListPattern(final.Patterns[collection])
                || vacant.Patterns[score] is not Erlang.Pattern.Literal empty
                || !IndependentVariables(vacant.Patterns.Where((_, i) => i != score && i != collection))
                || !IndependentVariables(final.Patterns.Where((_, i) => i != collection))
                || final.Patterns[winner] is not Erlang.Pattern.Variable value || IsWildcard(value)
                || vacant.Body is not Expr.Literal absent
                || final.Body is not Expr.Tuple { Items: [Expr.Literal { Value: Atom outputTag }, Expr.Variable found] } || found.Name != value.Name
                || loop.Body is not Expr.Case
                {
                    Value: Expr.Call { Arguments: [Expr.Variable arg, Expr.Variable candidate, var options] } lookup,
                    Clauses: [.., { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom miss }], Body: Expr.Call fallback }]
                } decision
                || arg.Name != input.Name || !TryFoldSourceConstant(options, out var settings) || !TryResolveOrdinaryCallTarget(lookup, out _)
                || !IsLoop(fallback) || !Keep(fallback))
                return false;

            if (decision.Clauses[0].Patterns is not [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom tag }, _] }])
                return false;

            Expr.Call accept;
            if (measured)
            {
                if (head is not Erlang.Pattern.List { Items: [Erlang.Pattern.Variable name], Tail: null }
                    || !DistinctBindings(
                        input,
                        tail,
                        rank,
                        name
                    ) || candidate.Name != name.Name
                    || decision.Clauses is not [
                    {
                        Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal match, var firstIgnored] }],
                        Guard: Expr.Binary { Operator: ErlangOperators.ExactEqual, Left: Expr.Variable pending, Right: Expr.Literal unset },
                        Body: Expr.Call first
                    },
                    {
                        Patterns: [var shape], Guard: Expr.Binary
                        {
                            Operator: ErlangOperators.Greater,
                            Left: Expr.Variable span, Right: Expr.Call measure
                        }, Body: Expr.Call better
                    },
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal repeated, var lastIgnored] }],
                        Body: Expr.Call unchanged
                    }, _]
                    || !tag.Equals(match.Value) || !tag.Equals(repeated.Value) || !IsWildcard(firstIgnored) || !IsWildcard(lastIgnored)
                    || pending.Name != rank.Name || !empty.Value.Equals(unset.Value)
                    || !IsUnaryBif(measure, AutoImportNames.Length, rank)
                    || !IsLoop(first) || !IsLoop(better) || !IsLoop(unchanged) || !Keep(unchanged)
                    || !MatchesVariables(
                        first.Arguments,
                        input,
                        tail,
                        name
                    ) || !MatchesVariables(
                        better.Arguments,
                        input,
                        tail,
                        name
                    )
                    || !IsRank(
                        shape,
                        span,
                        input,
                        tail,
                        rank,
                        name
                    ))
                    return false;

                accept = better;
            }
            else
            {
                if (head is not Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable name, Erlang.Pattern.Variable payload] }
                    || !DistinctBindings(
                        input,
                        tail,
                        rank,
                        previous,
                        name,
                        payload
                    ) || candidate.Name != name.Name
                    || decision.Clauses is not [
                    { Guard: null, Patterns: [var shape], Body: Expr.If { Clauses: [var preferred, var other] } }, _]
                    || preferred is not
                    {
                        Guard: Expr.Binary
                        {
                            Operator: ErlangOperators.Greater,
                            Left: Expr.Variable span, Right: Expr.Variable threshold
                        }, Body: Expr.Call replace
                    }
                    || other is not { Guard: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }, Body: Expr.Call unchanged }
                    || threshold.Name != rank.Name || !IsRank(
                        shape,
                        span,
                        input,
                        tail,
                        rank,
                        previous,
                        name,
                        payload
                    )
                    || !IsLoop(unchanged) || !Keep(unchanged) || !IsLoop(replace)
                    || replace.Arguments is not [Expr.Variable rest, Expr.Variable path, Expr.Variable better, Expr.Tuple replacement]
                    || rest.Name != tail.Name || path.Name != input.Name || span.Name != better.Name
                    || !MatchesVariables(replacement.Items, name, payload))
                    return false;

                accept = replace;
            }

            int slots = function.Arity + 1;
            int select = measured ? Label() : 0;
            int nonTuple = Label();
            int skip = Label();
            int done = Label();
            int present = Label();
            int invalid = Label();
            int element = function.Arity;
            int restRegister = element + 1;
            int selected = measured ? restRegister + 1 : element;
            owner.EmitNonemptyList(collection, done);
            owner.EmitListParts(
                collection,
                XRegisterTag,
                element,
                XRegisterTag,
                restRegister
            );
            if (measured)
            {
                owner.EmitNonemptyList(element, failure);
                owner.EmitListParts(
                    element,
                    XRegisterTag,
                    selected,
                    XRegisterTag,
                    element
                );
                EmitProjectionTest(IsNil, element, failure);
            }
            else
                EmitTupleArityGuard(element, 2, failure);

            // The selected item can be above the tail after a nested list match.
            EmitFrameAllocation(Math.Max(selected, restRegister) + 1, slots);
            SaveOutgoingX(selected, 0);
            SaveOutgoingX(restRegister, 1);
            for (int i = winner; i >= score; i--)
                SaveOutgoingX(i, 2 + winner - i);

            SaveOutgoingX(subject, slots - 1);
            if (!measured)
                owner.EmitTuplePart(selected, 0, 1);

            owner.EmitConstant(settings, 2);
            if (measured)
                owner.MoveRegister(
                    XRegisterTag,
                    selected,
                    XRegisterTag,
                    1
                );
            else
                ReloadOutgoingY(slots - 1, 0);

            var at = EmitBranchCall(lookup, location);
            EmitProjectionTest(IsTuple, 0, nonTuple);
            EmitDetailRecordTest(
                0,
                2,
                tag,
                invalid,
                TupleTypeBits
            );
            if (measured)
            {
                owner.Op(ExactNotEqualTest, LabelTag, select);
                owner.Operand(YRegisterTag, 2);
                owner.LiteralOperand(empty.Value);
            }

            int rejected = measured ? skip : invalid;
            int nested = measured ? 0 : 1;
            int pair = nested + 1;
            owner.EmitTuplePart(0, 1, nested);
            owner.EmitNonemptyList(nested, rejected);
            owner.EmitListParts(
                nested,
                XRegisterTag,
                pair,
                XRegisterTag,
                nested
            );
            EmitTupleArityGuard(pair, 2, rejected);
            EmitProjectionTest(IsNil, nested, rejected);
            if (measured)
            {
                owner.Op(GcBifOne, LabelTag, skip);
                owner.Operand(BeamWire.UnsignedTag, pair + 1);
                owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, AutoImportNames.Length, 1));
                owner.Operand(YRegisterTag, 2);
                owner.Operand(XRegisterTag, 0);
                owner.EmitTuplePart(pair, 1, 1);
                owner.Op(IsLess, LabelTag, skip);
                owner.EmitTypedRegister(
                    0,
                    IntegerTypeBits,
                    0,
                    ListLengthTypeMaximum
                );
                owner.Operand(XRegisterTag, 1);
                Mark(select);
                owner.EmitOrderedTailMoves([], [], [(0, slots - 1), (1, 1), (2, 0)]);
            }
            else
            {
                owner.EmitTuplePart(pair, 1, 0);
                owner.Op(IsLess, LabelTag, skip);
                owner.Operand(YRegisterTag, 3);
                owner.Operand(XRegisterTag, 0);
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    2
                );
                owner.EmitOrderedTailMoves([], [], [(0, 1), (1, slots - 1), (3, 0)]);
            }

            EmitProtectedProjectionTail(accept, slots, at);
            Mark(nonTuple);
            owner.EmitAtomTest(0, miss.Name, invalid);
            Mark(skip);
            var keep = new List<(int, int)> { (subject, slots - 1), (collection, 1) };
            for (int i = winner; i >= score; i--)
                keep.Add((i, 2 + winner - i));

            owner.EmitOrderedTailMoves([], [], keep);
            EmitProtectedProjectionTail(fallback, slots, at);
            Mark(done);
            EmitProjectionTest(IsNil, collection, failure);
            owner.Op(ExactEqualTest, LabelTag, present);
            owner.Operand(XRegisterTag, score);
            owner.LiteralOperand(empty.Value);
            owner.EmitConstant(absent.Value, 0);
            owner.instructions.WriteByte(Return);
            Mark(present);
            EmitOwnedRecordHeap(3, function.Arity);
            owner.EmitTagMatchTuple(0, (AtomTag, owner.Intern(outputTag.Name)), (XRegisterTag, winner));
            owner.instructions.WriteByte(Return);
            Mark(invalid);
            EmitCaseEnd(null);

            return true;

            bool IsLoop(Expr.Call call) => call.Module is null && !call.DynamicRemote && call.Function == function.Name
                && call.Arguments.Count == function.Arity && TryResolveOrdinaryCallTarget(call, out _);

            bool Keep(Expr.Call call) => measured
                ? MatchesVariables(
                    call.Arguments,
                    input,
                    tail,
                    rank
                )
                : MatchesVariables(
                    call.Arguments,
                    tail,
                    input,
                    rank,
                    previous
                );

            bool IsRank(Erlang.Pattern pattern, Expr.Variable span, params Erlang.Pattern.Variable[] scope) =>
                pattern is Erlang.Pattern.Tuple
                {
                    Items: [Erlang.Pattern.Literal label, Erlang.Pattern.List
                    {
                        Tail: null,
                        Items: [Erlang.Pattern.Tuple { Items: [var ignored, Erlang.Pattern.Variable size] }]
                    }]
                }
                && label.Value.Equals(tag) && IsWildcard(ignored) && !IsWildcard(size) && size.Name == span.Name
                && IndependentVariables([size], scope);
        }
    }
}
