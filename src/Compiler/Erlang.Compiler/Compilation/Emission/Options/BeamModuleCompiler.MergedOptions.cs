using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitMergedOptions(FunctionDefinition function, int failure)
        {
            if (recursiveClosure is not null || function.Arity != 2)
            {
                return false;
            }

            if (function.Clauses is [
                {
                    Guard: null, Patterns: [Erlang.Pattern.List
                    {
                        Items: [Erlang.Pattern.Tuple
                        {
                            Items: [Erlang.Pattern.Variable key, Erlang.Pattern.Variable value]
                        }], Tail: Erlang.Pattern.Variable rest
                    },
                    Erlang.Pattern.Variable options], Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Tuple
                            {
                                Items: [Erlang.Pattern.Variable joined,
                            Erlang.Pattern.Variable remaining]
                            }, Value: Expr.Case
                            {
                                Value: Expr.Call { Arguments: [Expr.Variable selected, Expr.Literal index, Expr.Variable input] } query,
                                Clauses: [
                                { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom absent }], Body: Expr.Tuple { Items: var same } },
                                {
                                    Guard: null, Patterns: [Erlang.Pattern.Tuple
                                    {
                                        Items: [Erlang.Pattern.Literal { Value: Atom tag },
                                    Erlang.Pattern.Tuple { Items: [var ignored, Erlang.Pattern.Variable extra] }, Erlang.Pattern.Variable tail]
                                    }],
                                    Body: Expr.Tuple
                                    {
                                        Items: [Expr.Binary
                                        {
                                            Operator: ErlangOperators.Append,
                                            Left: Expr.Variable left, Right: Expr.Variable right
                                        } append, Expr.Variable leftover]
                                    }
                                }]
                            } choice
                        },
                        Expr.List { Items: [Expr.Tuple { Items: [Expr.Variable output, Expr.Call project] }], Tail: Expr.Call next }]
                    }
                },
                { Guard: null, Patterns: [Erlang.Pattern.List { Tail: null, Items.Count: 0 }, Erlang.Pattern.Variable last], Body: Expr.Call finish }]
                && DistinctBindings(
                    key,
                    value,
                    rest,
                    options,
                    joined,
                    remaining
                )
                && DistinctBindings(
                    key,
                    value,
                    rest,
                    options,
                    extra,
                    tail
                ) && !IsWildcard(last)
                && selected.Name == key.Name && input.Name == options.Name && MatchesVariables(same, value, options)
                && IsWildcard(ignored) && left.Name == value.Name && right.Name == extra.Name && leftover.Name == tail.Name
                && output.Name == key.Name && MatchesVariables(project.Arguments, key, joined)
                && MatchesVariables(next.Arguments, rest, remaining) && MatchesVariables(finish.Arguments, last)
                && new[] { query, project, next, finish }.All(call => TryResolveOrdinaryCallTarget(call, out _)))
            {
                int missing = Label();
                int resume = Label();
                int empty = Label();
                int bad = Label();
                owner.EmitNonemptyList(0, empty);
                owner.EmitListParts(
                    0,
                    XRegisterTag,
                    2,
                    XRegisterTag,
                    3
                );
                owner.EmitTupleCheck(2, 2, failure);
                EmitFrameAllocation(4, 4);
                SaveOutgoingX(3, 2);
                SaveOutgoingX(1, 3);
                SaveRequestField(2, 0, 1);
                SaveRequestField(2, 1, 0);
                owner.MoveRegister(
                    XRegisterTag,
                    1,
                    XRegisterTag,
                    2
                );
                owner.EmitConstant(index.Value, 1);
                ReloadOutgoingY(1, 0);
                var at = EmitBranchCall(query, location);
                owner.Op(IsTuple, LabelTag, missing);
                owner.Operand(XRegisterTag, 0);
                owner.Op(IsTaggedTuple, LabelTag, bad);
                owner.EmitTypedRegister(0, TupleTypeBits);
                owner.Operand(BeamWire.UnsignedTag, 3);
                owner.LiteralOperand(tag);
                owner.EmitTuplePart(0, 1, 1);
                SaveRequestField(0, 2, 3);
                owner.EmitTupleCheck(1, 2, bad);
                owner.EmitTuplePart(1, 1, 1);
                ReloadOutgoingY(0, 0);
                owner.EmitSlotKills([0]);
                owner.EmitArithmeticLine(append.SourceLine, ref at);
                EmitAppend();
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    1
                );
                JumpTo(resume);
                Mark(missing);
                owner.EmitAtomTest(0, absent.Name, bad);
                ReloadOutgoingY(0, 1);
                Mark(resume);
                ReloadOutgoingY(1, 0);
                at = EmitBranchCall(project, location);
                ReloadOutgoingY(2, 2);
                ReloadOutgoingY(3, 1);
                SaveOutgoingX(0, 3);
                owner.MoveRegister(
                    YRegisterTag,
                    1,
                    YRegisterTag,
                    2
                );
                EmitRangeTrim(2, 2);
                owner.MoveToX0(XRegisterTag, 2);
                EmitBranchCall(next, at);
                EmitDelayedPairCons();
                Mark(empty);
                owner.EmitNilTest(XRegisterTag, 0, failure);
                owner.MoveToX0(XRegisterTag, 1);
                EmitPreparedTail(finish, location);
                Mark(bad);
                EmitCaseEnd(CaseSourceLocation(choice));

                return true;
            }

            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable selector, Erlang.Pattern.Variable source],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable seed, Value: Expr.If
                            {
                                Clauses: [
                                {
                                    Guard: Expr.Binary
                                    {
                                        Operator: ErlangOperators.NumericEqual or ErlangOperators.ExactEqual,
                                        Left: Expr.Variable tested, Right: Expr.Literal { Value: Atom expected }
                                    }, Body: Expr.Literal yes
                                },
                                { Guard: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }, Body: Expr.Literal no }]
                            }
                        },
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable first, Value: Expr.Call
                            {
                                Arguments: [
                            Expr.Literal field, Expr.Variable a, Expr.Variable defaultValue]
                            } read
                        },
                        var other, Expr.Tuple
                        {
                            Items: [Expr.Variable one, Expr.Variable two, Expr.List
                            {
                                Tail: null, Items: [
                            Expr.Tuple
                                {
                                    Items: [Expr.Literal label, Expr.Call
                                    {
                                        Arguments: [
                                Expr.Literal option, Expr.Variable b, var initial]
                                    } collect]
                                }]
                            }]
                        }]
                    }
                }]
                || ReadConstantOption(other, source) is not { } second || !DistinctBindings(
                    selector,
                    source,
                    seed,
                    first,
                    second.Value
                )
                || tested.Name != selector.Name || source.Name != a.Name || source.Name != b.Name || seed.Name != defaultValue.Name
                || first.Name != one.Name || second.Value.Name != two.Name || !AttributeLiteral.TryNormalizeConstant(initial, out var constant)
                || !TryResolveOrdinaryCallTarget(read, out _) || !TryResolveOrdinaryCallTarget(collect, out _))
            {
                return false;
            }

            int alt = Label();
            int shared = Label();
            EmitFrameAllocation(2, 2);
            EmitFrameInitialization(0, 1);
            SaveOutgoingX(1, 1);
            owner.EmitAtomTest(0, expected.Name, alt);
            owner.EmitConstant(yes.Value, 2);
            JumpTo(shared);
            Mark(alt);
            owner.EmitConstant(no.Value, 2);
            Mark(shared);
            owner.EmitConstant(field.Value, 0);
            var previous = EmitBranchCall(read, location);
            SaveOutgoingX(0, 0);
            previous = EmitConstantOption(second, 1, previous);
            ReloadOutgoingY(1, 1);
            SaveOutgoingX(0, 1);
            owner.EmitConstant(constant, 2);
            owner.EmitConstant(option.Value, 0);
            EmitBranchCall(collect, previous);
            EmitOwnedRecordHeap(3 + ConsHeapWords + 4, 1);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(label.Value);
            owner.Operand(XRegisterTag, 0);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 0);
            owner.EmitTupleHeader(XRegisterTag, 3);
            owner.Operand(YRegisterTag, 0);
            owner.Operand(YRegisterTag, 1);
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(2);

            return true;
        }

        private bool TryEmitPairFoldMap(FunctionDefinition function)
        {
            if (recursiveClosure is not null || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.List
                    {
                        Items: [Erlang.Pattern.Tuple
                        {
                            Items: [
                        Erlang.Pattern.Variable key, Erlang.Pattern.Variable value]
                        }], Tail: Erlang.Pattern.Variable cursor
                    }], Body: var body
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.List { Items: [var ignored], Tail: Erlang.Pattern.Variable rest }],
                    Body: Expr.Call skip
                },
                { Guard: null, Patterns: [Erlang.Pattern.List { Items.Count: 0, Tail: null }], Body: Expr.Literal { Value: Nil } },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable bad], Body: Expr.Call
                    {
                        Module: ErlangModuleNames.Module,
                        DynamicRemote: false, Function: AutoImportNames.Error, Arguments: [Expr.Tuple
                        {
                            Items: [
                            Expr.Literal { Value: Atom { Name: ErlangErrorReasons.BadGenerator } }, Expr.Variable rejected]
                        }]
                    } raise
                }]
                || !DistinctBindings(key, cursor) || !IndependentVariables([value], key, cursor)
                || !IsWildcard(ignored) || IsWildcard(rest) || IsWildcard(bad) || rejected.Name != bad.Name
                || !Recur(skip, rest) || !entries.TryGetValue((function.Name, 1), out int entry))
            {
                return false;
            }

            Action emit;
            if (body is Expr.List { Items: [Expr.Tuple { Items: [Expr.Variable held, Expr.Call map] }], Tail: Expr.Call next }
                && !IsWildcard(value) && held.Name == key.Name && MatchesVariables(map.Arguments, key, value)
                && Recur(next, cursor) && TryResolveOrdinaryCallTarget(map, out _))
            {
                emit = () =>
                {
                    EmitFrameAllocation(2, 2);
                    SaveOutgoingX(0, 1);
                    SaveRequestField(1, 0, 0);
                    owner.EmitTuplePart(1, 1, 1);
                    ReloadOutgoingY(0, 0);
                    var at = EmitBranchCall(map, location);
                    owner.Op(Swap, YRegisterTag, 1);
                    owner.Operand(XRegisterTag, 0);
                    EmitBranchCall(next, at);
                    EmitDelayedPairCons();
                };
            }
            else if (body is Expr.Sequence
            {
                Items: [Expr.Call
                {
                    Arguments: [Expr.Tuple
                    {
                        Items: [
                    Expr.Literal { Value: Atom tag }, Expr.Variable argument]
                    }]
                } effect, Expr.Call loop]
            }
                && argument.Name == key.Name && Recur(loop, cursor) && TryResolveOrdinaryCallTarget(effect, out _))
            {
                emit = () =>
                {
                    EmitFrameAllocation(2, 1, 3);
                    SaveOutgoingX(0, 0);
                    owner.EmitTuplePart(1, 0, 0);
                    EmitLookupTag(tag, 0);
                    var at = EmitBranchCall(effect, location);
                    ReloadOutgoingY(0, 0);
                    EmitBranchTail(loop, 1, at);
                };
            }
            else
            {
                return false;
            }

            int reject = Label();
            int empty = Label();
            int invalid = Label();
            owner.EmitNonemptyList(0, empty);
            owner.EmitListParts(
                0,
                XRegisterTag,
                1,
                XRegisterTag,
                0
            );
            owner.EmitTupleCheck(1, 2, reject);
            emit();
            Mark(reject);
            EmitTailLocal(entry, 1, null);
            owner.EmitMappingEnd(empty, invalid, raise.IsListGeneratorSourceFailure ? CallLocation(raise, location) : null);

            return true;

            bool Recur(Expr.Call call, Erlang.Pattern.Variable tail) =>
                call is { Module: null, DynamicRemote: false } && call.Function == function.Name && MatchesVariables(call.Arguments, tail);
        }
    }
}
