using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record SingletonConsumer(Expr.Call Read, Atom Tag, Atom Miss);

        private SingletonConsumer? ReadSingletonConsumer(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Body: Expr.Case
                    {
                        Value: Expr.Call read, Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Variable item], Tail: null }],
                            Body: Expr.Tuple { Items: [Expr.Literal { Value: Atom tag }, Expr.Variable returned] }
                        },
                        { Guard: null, Patterns: [var ignore], Body: Expr.Literal { Value: Atom no } }]
                    }
                } row]
                || !IsWildcard(ignore) || IsWildcard(item) || item.Name != returned.Name
                || !IndependentVariables(row.Patterns, item) || row.Patterns.Any(IsWildcard)
                || !MatchesVariables(read.Arguments, row.Patterns.Cast<Erlang.Pattern.Variable>().ToArray())
                // The ordinary list selector propagates the producer's
                // proper-list type to the tail operand of is_nil.
                || IsProperListSelector(read) || !TryResolveOrdinaryCallTarget(read, out _))
            {
                return null;
            }

            return new(read, tag, no);
        }

        private void EmitOnlyItem(
            int fail,
            int tail,
            Atom result,
            int slots
        )
        {
            owner.EmitNonemptyList(0, fail);
            owner.EmitListParts(
                0,
                XRegisterTag,
                1,
                XRegisterTag,
                tail
            );
            owner.Op(IsNil, LabelTag, fail);
            owner.Operand(XRegisterTag, tail);
            EmitOwnedRecordHeap(3, 2);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(result);
            owner.Operand(XRegisterTag, 1);
            owner.EmitFrameReturn(slots);
        }

        private bool TryEmitSingletonConsumers(FunctionDefinition function)
        {
            if (recursiveClosure is not null || owner.receiveScratchRegisters is not null || function.IsInlineFailure)
            {
                return false;
            }

            if (ReadSingletonConsumer(function) is { } selector)
            {
                int miss = Label();
                EmitFrameAllocation(function.Arity, 0);
                EmitBranchCall(selector.Read, location);
                EmitOnlyItem(
                    miss,
                    0,
                    selector.Tag,
                    0
                );
                Mark(miss);
                owner.EmitConstant(selector.Miss, 0);
                owner.EmitFrameReturn();

                return true;
            }

            if (!CanUseEntryTypeFacts() || function.Clauses is not [
                {
                    Patterns: [Erlang.Pattern.Variable a, Erlang.Pattern.Variable b], Guard: null, Body: Expr.Sequence
                    {
                        Items: [
                    Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable saved, Value: Expr.Call
                            { Arguments: [Expr.Tuple { Items: [Expr.Variable basis, var suffix] }] } read
                        },
                    Expr.Case
                        {
                            Value: Expr.Call { Module: null, DynamicRemote: false } select, Clauses: [
                            {
                                Patterns: [Erlang.Pattern.Tuple
                                {
                                    Items: [Erlang.Pattern.Literal { Value: Atom success },
                            Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable unused, Erlang.Pattern.Variable key] }]
                                }],
                                Guard: null, Body: var found
                            },
                            { Patterns: [var rest], Guard: null, Body: Expr.Literal other }]
                        }]
                    }
                }]
                || !DistinctBindings(
                    a,
                    b,
                    saved,
                    key
                ) || !IndependentVariables(
                    [unused],
                    a,
                    b,
                    saved,
                    key
                )
                || a.Name != basis.Name || !AttributeLiteral.TryNormalizeConstant(suffix, out var term)
                || !TryResolveOrdinaryCallTarget(read, out _) || !MatchesVariables(select.Arguments, saved, b)
                || !localFunctions.TryGetValue((select.Function, 2), out var target) || owner.IsDeclaredNative((target.Name, 2))
                || ReadSingletonConsumer(target) is not { } result || !result.Tag.Equals(success) || !IsWildcard(rest))
            {
                return false;
            }

            Expr.Call? extra = null;
            Atom tag;
            if (found is Expr.Tuple { Items: [Expr.Literal { Value: Atom wrap }, Expr.Variable value] } && value.Name == key.Name)
            {
                tag = wrap;
            }
            else if (found is Expr.Sequence
            {
                Items: [
                Expr.Match
                {
                    Pattern: Erlang.Pattern.List { Items: [Erlang.Pattern.Variable row], Tail: null },
                    Value: Expr.Call { Arguments: [Expr.Tuple pair] } lookup
                } match,
                Expr.Tuple { Items: [Expr.Literal { Value: Atom labelled }, Expr.Variable answer] }]
            }
                && DistinctBindings(
                    a,
                    b,
                    saved,
                    key,
                    row
                ) && IndependentVariables([unused], row) && answer.Name == row.Name
                && MatchesVariables(pair.Items, a, key) && TryResolveOrdinaryCallTarget(lookup, out _) && match.SourceLine == lookup.SourceLine)
            {
                extra = lookup;
                tag = labelled;
            }
            else
            {
                return false;
            }

            int missing = Label();
            int slots = extra is null ? 1 : 2;
            EmitFrameAllocation(2, slots, 3);
            SaveOutgoingX(1, 0);
            if (extra is not null)
            {
                SaveOutgoingX(0, 1);
            }

            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(term);
            var previous = EmitBranchCall(read, location);
            ReloadOutgoingY(0, 1);
            owner.EmitSlotKills([0]);
            previous = EmitBranchCall(select, previous);
            owner.Op(IsTuple, LabelTag, missing);
            owner.EmitTypedRegister(0, AtomTypeBits | TupleTypeBits);
            owner.EmitTuplePart(0, 1, 0);
            EmitTupleArityGuard(0, 2, missing);
            EmitOwnedRecordHeap(3, 1);
            owner.EmitTuplePart(0, 1, 0);
            owner.EmitTupleHeader(XRegisterTag, 2);
            if (extra is null)
            {
                owner.LiteralOperand(tag);
            }
            else
            {
                owner.Operand(YRegisterTag, 1);
            }

            owner.Operand(XRegisterTag, 0);
            int invalid = 0;
            if (extra is null)
            {
                owner.EmitFrameReturn(slots);
            }
            else
            {
                invalid = Label();
                EmitRangeTrim(slots, 0);
                EmitBranchCall(extra, previous);
                EmitOnlyItem(
                    invalid,
                    2,
                    tag,
                    0
                );
            }

            Mark(missing);
            owner.EmitConstant(other.Value, 0);
            owner.EmitFrameReturn(slots);
            if (extra is not null)
            {
                Mark(invalid);
                owner.Op(BadMatch, XRegisterTag, 0);
            }

            return true;
        }
    }
}
