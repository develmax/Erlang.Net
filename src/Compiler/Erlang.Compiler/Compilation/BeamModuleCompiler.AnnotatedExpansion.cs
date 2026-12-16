using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record ListAnnotation(
            Term Match,
            TupleTerm Special,
            Expr.Call Test,
            Term Needle,
            Expr.Call Expand,
            Term Initial,
            Atom TrueTag,
            Term FalseTag
        );

        private ListAnnotation? ReadListAnnotation(IReadOnlyList<Clause> rows)
        {
            if (rows is not [
                { Patterns: [Erlang.Pattern.Literal key], Guard: null, Body: var constant },
                {
                    Patterns: [Erlang.Pattern.Variable list], Guard: null, Body: Expr.Case
                    {
                        Value: Expr.Call
                        { Arguments: [Expr.Literal needle, Expr.Variable input] } test, Clauses: [
                        {
                            Patterns: [Erlang.Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }], Guard: null,
                            Body: Expr.Tuple
                            {
                                Items: [Expr.Literal { Value: Atom success },
                                Expr.Call { Arguments: [Expr.Variable arg, var seed] } map]
                            }
                        },
                        { Patterns: [var any], Guard: null, Body: Expr.Tuple { Items: [Expr.Literal failure, Expr.Variable kept] } }]
                    }
                }]
                || IsWildcard(list) || !IsWildcard(any) || list.Name != input.Name || arg.Name != list.Name || kept.Name != list.Name
                || !TryResolveOrdinaryCallTarget(test, out _) || !TryResolveOrdinaryCallTarget(map, out _)
                || !AttributeLiteral.TryNormalizeConstant(seed, out var initial) || !AttributeLiteral.TryNormalizeConstant(constant, out var literal)
                || literal is not TupleTerm { Items.Count: 2 } special)
            {
                return null;
            }

            return new(
                key.Value,
                special,
                test,
                needle.Value,
                map,
                initial,
                success,
                failure.Value
            );
        }

        private bool TryEmitAnnotatedExpansion(FunctionDefinition function)
        {
            if (owner.receiveScratchRegisters is not null || function.IsInlineFailure)
            {
                return false;
            }

            if (function.Arity == 1 && recursiveClosure is null or { SelfName: null, GuardFailure: null, CaptureCount: 0 }
                && ReadListAnnotation(function.Clauses) is { } plan)
            {
                int normal = Label();
                int unchanged = Label();
                owner.Op(ExactEqualTest, LabelTag, normal);
                owner.Operand(XRegisterTag, 0);
                owner.LiteralOperand(plan.Match);
                owner.EmitConstant(plan.Special, 0);
                owner.instructions.WriteByte(BeamEmissionFormat.Return);
                Mark(normal);
                EmitBranchFrame(1, 0);
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    1
                );
                owner.EmitConstant(plan.Needle, 0);
                var at = EmitBranchCall(plan.Test, location);
                owner.EmitAtomTest(0, ErlangBooleanAtoms.True, unchanged);
                owner.EmitConstant(plan.Initial, 1);
                ReloadOutgoingY(0, 0);
                EmitRangeTrim(1, 0);
                EmitBranchCall(plan.Expand, at);
                EmitTaggedRegisterResult(plan.TrueTag);
                owner.EmitFrameReturn();
                Mark(unchanged);
                EmitSavedStateResult(plan.FalseTag, 1, 0);

                return true;
            }

            if (recursiveClosure is not null)
            {
                return false;
            }

            return function.Arity switch
            {
                1 => TryEmitPrefixReplacement(function),
                3 => TryEmitAnnotatedFold(function),
                _ => false
            };
        }

        private sealed record AnnotatedStep(
            Atom Tag,
            Expr.Call Effect,
            Expr.Call Loop,
            Term Mode
        );

        private AnnotatedStep? ReadAnnotatedStep(Clause row, string function)
        {
            if (row is not
                {
                    Guard: null, Patterns: [Erlang.Pattern.List
                    {
                        Items: [Erlang.Pattern.Tuple
                        {
                            Items: [
                    Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable value]
                        }], Tail: Erlang.Pattern.Variable rest
                    },
                    Erlang.Pattern.Variable current, Erlang.Pattern.Variable mode], Body: Expr.Call
                    {
                        Module: null, DynamicRemote: false,
                        Arguments: [Expr.Variable tail, Expr.Call call, Expr.Literal next]
                    } loop
                }
                || !DistinctBindings(
                    value,
                    rest,
                    current,
                    mode
                ) || tail.Name != rest.Name || loop.Function != function
                || !MatchesVariables(
                    call.Arguments,
                    value,
                    current,
                    mode
                ) || !TryResolveOrdinaryCallTarget(call, out _))
            {
                return null;
            }

            return new(
                tag,
                call,
                loop,
                next.Value
            );
        }

        private bool TryEmitAnnotatedFold(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || function.Clauses is not [var a, var b,
                {
                    Guard: null, Patterns: [var empty, Erlang.Pattern.Variable result, Erlang.Pattern.Variable ignored],
                    Body: Expr.Tuple { Items: [Expr.Literal tag, Expr.Variable returned] }
                }]
                || !IsEmptyListPattern(empty) || result.Name != returned.Name || IsWildcard(result) || result.Name == ignored.Name
                || ReadAnnotatedStep(a, function.Name) is not { } first || ReadAnnotatedStep(b, function.Name) is not { } second
                || first.Tag.Equals(second.Tag) || !entries.TryGetValue((function.Name, 3), out int entry)
                || !HasOnlyLocalCalls(
                    function,
                    3,
                    (caller, call) => caller == function
                    ? ReferenceEquals(first.Loop, call) || ReferenceEquals(second.Loop, call) : Seeded(caller, call)
                ))
            {
                return false;
            }

            int alternate = Label();
            int end = Label();
            owner.EmitNonemptyList(0, end);
            owner.EmitListParts(
                0,
                XRegisterTag,
                3,
                XRegisterTag,
                0
            );
            owner.EmitTuplePart(3, 0, 4);
            owner.EmitTuplePart(3, 1, 3);
            owner.EmitAtomTest(4, second.Tag.Name, alternate);
            EmitStep(second);
            Mark(alternate);
            EmitStep(first);
            Mark(end);
            EmitOwnedRecordHeap(3, 2);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(tag.Value);
            owner.Operand(XRegisterTag, 1);
            owner.instructions.WriteByte(BeamEmissionFormat.Return);

            return true;

            bool Seeded(FunctionDefinition caller, Expr.Call call)
            {
                return caller.Clauses.Any(row => row.Body is Expr.Sequence
                {
                    Items: [..,
                    Expr.Match
                    {
                        Pattern: Erlang.Pattern.Variable list, Value: Expr.Call
                        {
                            Module: null, DynamicRemote: false,
                            Arguments.Count: 1
                        } source
                    }, Expr.Catch { Operand: Expr.Call { Arguments: [Expr.Variable input, ..] } tail }]
                }
                    && ReferenceEquals(tail, call) && !IsWildcard(list) && list.Name == input.Name
                    && localFunctions.TryGetValue((source.Function, 1), out var producer) && !owner.IsDeclaredNative((source.Function, 1))
                    && producer.Clauses is [
                        {
                            Body: Expr.Call
                            {
                                Module: ListModuleNames.Module, Function: ListModuleNames.Map,
                                DynamicRemote: false, Arguments: [Expr.Fun { SelfName: null } transform, _]
                            }
                        }]
                    && ReadListAnnotation(transform.Clauses) is { } annotation
                    && new[] { annotation.Special.Items[0], annotation.TrueTag, annotation.FalseTag }
                        .All(value => first.Tag.Equals(value) || second.Tag.Equals(value)));
            }

            void EmitStep(AnnotatedStep step)
            {
                EmitFrameAllocation(4, 1);
                SaveOutgoingX(0, 0);
                owner.MoveToX0(XRegisterTag, 3);
                EmitBranchCall(step.Effect, location);
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    1
                );
                owner.EmitConstant(step.Mode, 2);
                ReloadOutgoingY(0, 0);
                EmitTailLocal(owner.LocalCallTarget(function.Name, 3, entry), 3, 1);
            }
        }

        private bool TryEmitPrefixReplacement(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Patterns: [Erlang.Pattern.Variable input], Guard: var guard, Body: Expr.Sequence
                    {
                        Items: [
                    Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable selected, Value: Expr.Case
                            {
                                Value: Expr.Call read, Clauses: [
                                {
                                    Guard: null, Patterns: [AliasPattern alias], Body: Expr.Case
                                    {
                                        Value: Expr.Call { Arguments.Count: 0 } check, Clauses: [
                                        {
                                            Guard: null, Patterns: [var condition], Body: Expr.Sequence
                                            {
                                                Items: [
                                Expr.Match
                                                {
                                                    Pattern: Erlang.Pattern.Variable updated, Value: Expr.Binary
                                                    {
                                                        Operator: ErlangOperators.Append,
                                                        Left: var prefix, Right: Expr.Call transform
                                                    }
                                                },
                                Expr.List { Items: [Expr.Variable result], Tail: Expr.Variable remaining }]
                                            }
                                        },
                                        { Guard: null, Patterns: [var ignore], Body: Expr.Variable back }]
                                    }
                                },
                                { Guard: null, Patterns: [Erlang.Pattern.Variable other], Body: Expr.Variable same }]
                            }
                        },
                    Expr.Match { Pattern: Erlang.Pattern.Variable final, Value: Expr.Call finish },
                    Expr.Catch { Operand: Expr.Call { Arguments: [Expr.Variable source, var initial, var value] } recurse }]
                    }
                },
                { Guard: null, Patterns: [Erlang.Pattern.Variable], Body: var reject }]
                || !TryReadPatternAlias(alias, out var whole, out var shape)
                || shape is not Erlang.Pattern.List
                {
                    Items: [Erlang.Pattern.Literal key, Erlang.Pattern.Variable first, Erlang.Pattern.Variable second],
                    Tail: Erlang.Pattern.Variable tail
                } || !DistinctBindings(
                    input,
                    whole,
                    first,
                    second,
                    tail,
                    updated,
                    selected,
                    final
                )
                || !DistinctBindings(
                    input,
                    other,
                    selected,
                    final
                ) || !IsUnaryBif(guard, AutoImportNames.IsList, input)
                || !MatchesVariables(read.Arguments, input) || !MatchesVariables(transform.Arguments, first, second)
                || !MatchesVariables(finish.Arguments, selected) || back.Name != whole.Name || other.Name != same.Name || !IsWildcard(ignore)
                || source.Name != final.Name || updated.Name != result.Name || tail.Name != remaining.Name
                || ReadClosedTuplePatternLiteral(condition) is not { } expected
                || AppendPrefix(prefix) is not { } parts || parts.Any(x => x is not Expr.Literal)
                || !AttributeLiteral.TryNormalizeConstant(initial, out var seed) || !AttributeLiteral.TryNormalizeConstant(value, out var mode)
                || !AttributeLiteral.TryNormalizeConstant(reject, out var fallback)
                || new[] { read, check, transform, finish, recurse }.Any(call => !TryResolveOrdinaryCallTarget(call, out _)))
            {
                return false;
            }

            int leave = Label();
            int join = Label();
            int handler = Label();
            int invalid = Label();
            owner.Op(IsList, LabelTag, invalid);
            owner.Operand(XRegisterTag, 0);
            EmitFrameAllocation(1, 4);
            EmitFrameInitialization(0, 4);
            var previous = EmitBranchCall(read, location);
            SaveOutgoingX(0, 3);
            owner.EmitNonemptyList(0, leave);
            owner.Op(GetHead, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            owner.Op(GetTail, YRegisterTag, 3);
            owner.Operand(XRegisterTag, 1);
            EmitDecisionIndicator(0, key.Value, leave);
            owner.EmitNonemptyList(1, leave);
            owner.EmitListParts(
                1,
                YRegisterTag,
                2,
                XRegisterTag,
                0
            );
            owner.EmitNonemptyList(0, leave);
            owner.EmitListParts(
                0,
                YRegisterTag,
                1,
                YRegisterTag,
                0
            );
            previous = EmitBranchCall(check, previous);
            EmitDecisionIndicator(0, expected, leave);
            ReloadOutgoingY(1, 1);
            ReloadOutgoingY(2, 0);
            owner.EmitSlotKills([1, 2, 3]);
            EmitBranchCall(transform, previous);
            EmitOwnedRecordHeap((parts.Count + 1) * ConsHeapWords, 1);
            foreach (var term in parts.Cast<Expr.Literal>().Reverse())
            {
                EmitBranchCons(() => owner.LiteralOperand(term.Value), 0, 0);
            }

            EmitWithSavedTail(0, 0, 0);
            JumpTo(join);
            Mark(leave);
            ReloadOutgoingY(3, 0);
            Mark(join);
            previous = EmitBranchCall(finish, previous);
            EnterCatch(3, handler);
            owner.EmitConstant(mode, 2);
            owner.EmitConstant(seed, 1);
            EmitBranchCall(recurse, previous);
            EndCatch(3, handler);
            owner.EmitFrameReturn(4);
            Mark(invalid);
            owner.EmitConstant(fallback, 0);
            owner.instructions.WriteByte(BeamEmissionFormat.Return);

            return true;
        }
    }
}
