using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // Keep the comparison untyped unless every normal result is known.
        // Joining bitstring units uses the GCD of their lengths in bits.
        private void EmitLiteralRowResult(Expr.Call call, int tag, int source)
        {
            if (HasOrdinaryClosedTryTarget(call))
            {
                int type = 0;
                int unit = 0;
                foreach (var clause in localFunctions[(call.Function, call.Arguments.Count)].Clauses)
                {
                    switch (ReadResult(clause.Body))
                    {
                        case Atom:
                            type |= AtomTypeBits;
                            break;
                        case TupleTerm:
                            type |= TupleTypeBits;
                            break;
                        case BitString bits:
                            type |= MatchableTypeBits;
                            unit = (int)System.Numerics.BigInteger.GreatestCommonDivisor(unit, bits.BitLength);
                            break;
                        default:
                            owner.Operand(tag, source);

                            return;
                    }
                }

                if (type != 0 && ((type & MatchableTypeBits) == 0 || unit is > 0 and <= MaximumBinaryConstructionUnit))
                {
                    owner.EmitTypedRegister(
                        source,
                        type,
                        registerTag: tag,
                        unit: unit == 0 ? null : unit
                    );

                    return;
                }
            }

            owner.Operand(tag, source);
        }

        private void OpenBinaryRow(
            int subject,
            int live,
            int context,
            int failure
        )
        {
            owner.Op(StartBinaryMatch, LabelTag, failure);
            owner.Operand(XRegisterTag, subject);
            owner.Operand(BeamWire.UnsignedTag, live);
            owner.Operand(XRegisterTag, context);
        }

        private bool TryEmitBinaryRowAccumulator(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                { Guard: null, Patterns: [var empty, Erlang.Pattern.Variable a], Body: Expr.Call stop },
                {
                    Guard: null, Patterns: [Erlang.Pattern.List { Items: [var exact], Tail: null }, Erlang.Pattern.Variable b],
                    Body: Expr.Call done
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.List { Items: [var repeat], Tail: Erlang.Pattern.Variable suffix }, Erlang.Pattern.Variable c],
                    Body: Expr.Call advance
                },
                {
                    Guard: null, Patterns: [
                        Erlang.Pattern.List { Items: [Erlang.Pattern.Variable head], Tail: Erlang.Pattern.Variable rest }, Erlang.Pattern.Variable acc],
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match { Pattern: Erlang.Pattern.Variable saved, Value: var conversion },
                            Expr.Case
                        {
                            Value: Expr.Call check, Clauses: [
                            { Guard: null, Patterns: [Erlang.Pattern.Literal skip], Body: Expr.Call reject },
                            {
                                Guard: null, Patterns: [var ignored],
                                Body: Expr.Sequence
                                {
                                    Items: [
                                                Expr.Match
                                    {
                                        Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable item, Erlang.Pattern.Variable tail] },
                                        Value: Expr.Call { Arguments: [Expr.Variable input, var seed] } split
                                    },
                                                Expr.Call
                                    {
                                        Arguments: [Expr.Variable next,
                                                    Expr.List { Items: [Expr.Call use], Tail: Expr.Variable cons }]
                                    } append]
                                }
                            }]
                        }]
                    }
                }]
                || !IsEmptyListPattern(empty) || !EmptyBits(exact) || !EmptyBits(repeat)
                || !DistinctBindings(a) || !DistinctBindings(b) || !DistinctBindings(suffix, c)
                || !MatchesVariables(stop.Arguments, a) || !TryResolveOrdinaryCallTarget(stop, out var finish)
                || !MatchesVariables(done.Arguments, b) || !TryResolveOrdinaryCallTarget(done, out var terminal)
                || !MatchesVariables(advance.Arguments, suffix, c) || !Self(advance)
                || !MatchesVariables(reject.Arguments, rest, acc) || !Self(reject) || !Self(append)
                || !DistinctBindings(
                    head,
                    rest,
                    acc,
                    saved,
                    item,
                    tail
                )
                || !(IsEffectWildcard(ignored) || ignored is Erlang.Pattern.Variable other
                    && DistinctBindings(
                        head,
                        rest,
                        acc,
                        saved,
                        other,
                        item,
                        tail
                    ))
                || ReadProjectionChain(conversion, head.Name) is not { } transform
                || !MatchesVariables(check.Arguments, saved) || !TryResolveOrdinaryCallTarget(check, out var inspect)
                || input.Name != rest.Name || !TryFoldSourceConstant(seed, out var baseValue)
                || !TryResolveOrdinaryCallTarget(split, out var producer) || !HasFixedTupleCallResult(split, 2)
                || next.Name != tail.Name || cons.Name != acc.Name
                || !MatchesVariables(use.Arguments, saved, item) || !TryResolveOrdinaryCallTarget(use, out var reduce))
            {
                return false;
            }

            int failure = owner.nextLabel - 2;
            int more = Label();
            int nonempty = Label();
            int accepted = Label();
            int nil = Label();
            owner.EmitNonemptyList(0, nil);
            owner.EmitListParts(
                0,
                XRegisterTag,
                2,
                XRegisterTag,
                0
            );
            OpenBinaryRow(
                2,
                3,
                3,
                nonempty
            );
            EmitBitMatchHeader(
                3,
                nonempty,
                2,
                0,
                null
            );
            owner.EmitNilTest(XRegisterTag, 0, more);
            owner.MoveToX0(XRegisterTag, 1);
            EmitRegisterTailTarget(done with { Module = terminal }, 1);
            Mark(more);
            EmitRegisterTailTarget(advance, 2);

            Mark(nonempty);
            EmitFrameAllocation(3, 3);
            EmitFrameInitialization(0, 1);
            SaveOutgoingX(0, 1);
            SaveOutgoingX(1, 2);
            owner.MoveToX0(XRegisterTag, 2);
            var at = EmitProjectionChain(transform);
            SaveOutgoingX(0, 0);
            at = EmitBranchCall(check with { Module = inspect }, at);
            owner.Op(ExactEqualTest, LabelTag, accepted);
            EmitLiteralRowResult(check, XRegisterTag, 0);
            owner.LiteralOperand(skip.Value);
            ReloadOutgoingY(2, 1);
            ReloadOutgoingY(1, 0);
            EmitPreparedFrameTail(new EntryCall(
                reject,
                null,
                [],
                []
            ), at, 3);

            Mark(accepted);
            owner.EmitConstant(baseValue, 1);
            ReloadOutgoingY(1, 0);
            EmitFrameInitialization(1, 2);
            at = EmitBranchCall(split with { Module = producer }, at);
            owner.EmitTuplePart(0, 0, 1);
            EmitRangeProjection(0, 1, 1);
            ReloadOutgoingY(0, 0);
            EmitRangeTrim(1, 2);
            at = EmitBranchCall(use with { Module = reduce }, at);
            EmitOwnedRecordHeap(ConsHeapWords, 1);
            owner.Op(PutList, XRegisterTag, 0);
            owner.Operand(YRegisterTag, 1);
            owner.Operand(XRegisterTag, 1);
            ReloadOutgoingY(0, 0);
            EmitPreparedFrameTail(new EntryCall(
                append,
                null,
                [],
                []
            ), at, 2);
            Mark(nil);
            owner.EmitNilTest(XRegisterTag, 0, failure);
            owner.MoveToX0(XRegisterTag, 1);
            EmitRegisterTailTarget(stop with { Module = finish }, 1);

            return true;

            bool Self(Expr.Call call) => call.Function == function.Name && call.Arguments.Count == function.Arity
                && HasOrdinaryClosedTryTarget(call);

            static bool EmptyBits(Pattern pattern) => ReadClosedTuplePatternLiteral(pattern) is BitString { BitLength: 0 };
        }
    }
}
