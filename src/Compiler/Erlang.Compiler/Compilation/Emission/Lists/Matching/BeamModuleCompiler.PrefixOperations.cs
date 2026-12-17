using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitPrefixOperations(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null
                || function.IsInlineFailure || owner.IsDeclaredNative((function.Name, function.Arity)))
                return false;

            if (function.Arity == 2 && ReadPrefixWrapper(function) is { } split
                && HasOnlyLocalCalls(
                    function,
                    2,
                    (caller, site) => caller.Clauses.Any(row =>
                    row.Patterns is [AliasPattern alias]
                    && TryReadPatternAlias(alias, out var whole, out var shape) && !IsWildcard(whole)
                    && shape is Erlang.Pattern.List { Items.Count: > 0 }
                    && row.Body is Expr.Sequence { Items: [Expr.Match { Value: Expr.Call same }, ..] }
                    && ReferenceEquals(same, site) && site.Arguments[1] is Expr.Variable argument && argument.Name == whole.Name)
                ))
            {
                EmitFrameAllocation(2, 1);
                owner.EmitListParts(
                    1,
                    YRegisterTag,
                    0,
                    XRegisterTag,
                    1
                );
                EmitBranchCall(split, location);
                EmitOwnedRecordHeap(5, 1);
                owner.EmitTuplePart(0, 0, 1);
                owner.EmitTuplePart(0, 1, 0);
                EmitFormatCons(
                    YRegisterTag,
                    0,
                    XRegisterTag,
                    1,
                    1
                );
                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.Operand(XRegisterTag, 1);
                owner.Operand(XRegisterTag, 0);
                owner.EmitFrameReturn(1);

                return true;
            }

            return function.Arity == 1 && (TryEmitPrefixConversion(function) || TryEmitPrefixParse(function));
        }

        private static Expr.Call? ReadPrefixWrapper(FunctionDefinition function)
        {
            if (function.Clauses is not
                [
                {
                    Guard: null,
                    Patterns: [Erlang.Pattern.Variable predicate, Erlang.Pattern.List
                    { Items: [Erlang.Pattern.Variable head], Tail: Erlang.Pattern.Variable tail }],
                    Body: Expr.Sequence
                    {
                        Items:
                            [
                                Expr.Match
                            {
                                Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable prefix, Erlang.Pattern.Variable rest] },
                                Value: Expr.Call { Module: ListModuleNames.Module, Function: ListModuleNames.SplitWith, DynamicRemote: false } split
                            },
                                Expr.Tuple { Items: [Expr.List { Items: [Expr.Variable first], Tail: Expr.Variable taken }, Expr.Variable suffix] }
                            ]
                    }
                }
                ]
                || !DistinctBindings(
                    predicate,
                    head,
                    tail,
                    prefix,
                    rest
                ) || !MatchesVariables(split.Arguments, predicate, tail)
                || first.Name != head.Name || taken.Name != prefix.Name || suffix.Name != rest.Name)
                return null;

            return split;
        }

        // lists:splitwith/2 returns a pair whose first component is the reversal
        // of a nil-seeded accumulator. A prefix wrapper retains one extra cons.
        private int PrefixResultType(Expr.Call call)
        {
            if (call.DynamicRemote || call.Arguments.Count != 2)
                return 0;

            if (call is { Module: ListModuleNames.Module, Function: ListModuleNames.SplitWith })
                return ProperListTypeBits;

            return call.Module is null && localFunctions.TryGetValue((call.Function, 2), out var definition)
                && !owner.IsDeclaredNative((call.Function, 2)) && !definition.IsInlineFailure
                && ReadPrefixWrapper(definition) is not null ? ConsTypeBits : 0;
        }

        private int PrefixArgumentType(FunctionDefinition function)
        {
            int type = 0;
            if (!HasOnlyLocalCalls(
                function,
                1,
                (caller, site) =>
                site.Arguments is [Expr.Variable argument] && caller.Clauses.Any(row =>
                {
                    if (row.Body is not Expr.Sequence
                        {
                            Items: [Expr.Match
                            {
                                Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable first, _] },
                                Value: Expr.Call producer
                            }, ..]
                        } sequence || first.Name != argument.Name || IsWildcard(first)
                        || sequence.Items.Skip(1).SelectMany(LocalFunctionEntries.Walk)
                            .Any(node => node is Expr.Fun or Expr.ListComprehension or Expr.MapComprehension or Expr.BinaryComprehension)
                        || !sequence.Items.Skip(1).SelectMany(LocalFunctionEntries.Walk).Any(node => ReferenceEquals(site, node)))
                        return false;

                    int current = PrefixResultType(producer);
                    if (current == 0)
                        return false;

                    type |= current;

                    return true;
                })
            ))
                return 0;

            return type;
        }

        private static Term[]? ReadNumericGuardChoices(Expr? guard, Erlang.Pattern.Variable parameter)
        {
            if (guard is not Expr.GuardAlternatives { Items.Count: >= 2 } choices || IsWildcard(parameter))
                return null;

            var values = new List<Term>();
            foreach (var term in choices.Items)
            {
                if (term is not Expr.Binary { Operator: ErlangOperators.NumericEqual, Left: Expr.Variable left, Right: var right }
                    || left.Name != parameter.Name || !TryFoldSourceConstant(right, out var value))
                    return null;

                values.Add(value);
            }

            return values.ToArray();
        }

        private void EmitNumericGuardChoices(
            int index,
            int type,
            Term[] choices,
            int accepted,
            int rejected
        )
        {
            for (int i = 0; i < choices.Length; i++)
            {
                bool last = i == choices.Length - 1;
                owner.Op(last ? NumericEqualTest : NumericNotEqualTest, LabelTag, last ? rejected : accepted);
                if (type == 0)
                    owner.Operand(XRegisterTag, index);
                else
                    owner.EmitTypedRegister(index, type);

                owner.LiteralOperand(choices[i]);
            }

            Mark(accepted);
        }

        private bool TryEmitPrefixConversion(FunctionDefinition function)
        {
            if (function.Clauses is not
                [
                { Patterns: [Erlang.Pattern.Variable parameter], Guard: var guard, Body: Expr.Call convert },
                { Patterns: [Erlang.Pattern.Variable other], Guard: null, Body: var fallback }
                ]
                || !IsUnaryEntryTest(convert, AutoImportNames.ListToAtom, parameter)
                || ReadNumericGuardChoices(guard, parameter) is not { } choices || choices.Any(value => value is not Cons))
                return false;

            int type = PrefixArgumentType(function);
            if (type != ProperListTypeBits && type != ConsTypeBits)
                return false;

            Action otherwise;
            if (TryFoldSourceConstant(fallback, out var value))
                otherwise = () => owner.EmitConstant(value, 0);
            else if (fallback is Expr.Tuple { Items: [Expr.Literal { Value: Atom tag }, Expr.Variable returned] }
                && !IsWildcard(other) && returned.Name == other.Name)
            {
                otherwise = () =>
                {
                    EmitOwnedRecordHeap(3, 1);
                    EmitWrappingPair(tag, 0);
                };
            }
            else
                return false;

            int matched = Label();
            int failed = Label();
            EmitNumericGuardChoices(
                0,
                type,
                choices,
                matched,
                failed
            );
            EmitPreparedTail(convert, location);
            Mark(failed);
            otherwise();
            owner.instructions.WriteByte(BeamEmissionFormat.Return);

            return true;
        }

        private bool TryEmitPrefixParse(FunctionDefinition function)
        {
            if (function.Clauses is not
                [
                {
                    Patterns: [Erlang.Pattern.List
                    {
                        Items: [Erlang.Pattern.Literal initial, Erlang.Pattern.Variable marker], Tail: Erlang.Pattern.Variable rest
                    }],
                    Guard: var guard,
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match
                        {
                            Pattern: Erlang.Pattern.Tuple
                            {
                                Items: [Erlang.Pattern.Literal { Value: Atom tag },
                                    Erlang.Pattern.List { Items: [Erlang.Pattern.Variable number], Tail: null }, var empty]
                            },
                            Value: Expr.Call { Arguments: [var option, Expr.Variable argument] } read
                        } match,
                            Expr.Variable returned]
                    }
                },
                { Patterns: [Erlang.Pattern.Variable input], Guard: null, Body: Expr.Call decode }
                ]
                || !DistinctBindings(marker, rest, number) || argument.Name != rest.Name || returned.Name != number.Name
                || !IsEmptyListPattern(empty) || !TryFoldSourceConstant(option, out var format)
                || !TryResolveOrdinaryCallTarget(read, out _) || IsWildcard(input)
                || !IsUnaryEntryTest(decode, AutoImportNames.ListToInteger, input)
                || ReadNumericGuardChoices(guard, marker) is not { } choices || PrefixArgumentType(function) != ConsTypeBits)
                return false;

            int matched = Label();
            int other = Label();
            int invalid = Label();
            owner.EmitListParts(
                0,
                XRegisterTag,
                1,
                XRegisterTag,
                2
            );
            owner.Op(ExactEqualTest, LabelTag, other);
            owner.Operand(XRegisterTag, 1);
            owner.LiteralOperand(initial.Value);
            EmitProjectList(
                2,
                1,
                2,
                other
            );
            EmitNumericGuardChoices(
                1,
                0,
                choices,
                matched,
                other
            );
            EmitFrameAllocation(3, 0);
            owner.MoveRegister(
                XRegisterTag,
                2,
                XRegisterTag,
                1
            );
            owner.EmitConstant(format, 0);
            EmitBranchCall(read, location);
            EmitDetailRecordTest(
                0,
                3,
                tag,
                invalid
            );
            owner.EmitTuplePart(0, 1, 1);
            EmitProjectList(
                1,
                2,
                1,
                invalid
            );
            EmitProjectionTest(IsNil, 1, invalid);
            owner.EmitTuplePart(0, 2, 1);
            EmitProjectionTest(IsNil, 1, invalid);
            owner.MoveRegister(
                XRegisterTag,
                2,
                XRegisterTag,
                0
            );
            owner.EmitFrameReturn(0);
            Mark(other);
            EmitPreparedTail(decode, location);
            EmitBinaryDetailBadMatch(invalid, match, read);

            return true;
        }
    }
}
