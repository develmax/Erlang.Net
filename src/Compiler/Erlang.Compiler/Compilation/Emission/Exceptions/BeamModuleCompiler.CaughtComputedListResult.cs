using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private Action<int, BeamSourceLocation>? ReadWrappedTail(Expr body, string result, string options)
        {
            if (body is not Expr.Call
                {
                    DynamicRemote: false, Arguments: [
                Expr.Tuple
                    {
                        Items: [Expr.Literal { Value: Atom tag },
                    Expr.Binary
                        {
                            Operator: ErlangOperators.Append, Left: Expr.Literal { Value: Cons { Head: var head, Tail: Nil } },
                            Right: Expr.Binary { Operator: ErlangOperators.Append, Left: Expr.Variable input, Right: Expr.Literal suffix } append
                        }]
                    },
                Expr.Variable second]
                } call || result != input.Name || options != second.Name
                || !(TryResolveOrdinaryCallTarget(call, out _) || call.Function == AutoImportNames.OpenPort && owner.ResolvesErlangBif(call)))
            {
                return null;
            }

            return (slots, previous) =>
            {
                owner.EmitConstant(suffix.Value, 1);
                if (slots > 1)
                {
                    ReloadOutgoingY(0, 0);
                    RetainBranchOption();
                }

                var at = new BeamSourceLocation(location.File, append.SourceLine);
                if (at != previous)
                {
                    owner.EmitLine(at);
                }

                EmitAppend();
                EmitOwnedRecordHeap(5, 1);
                EmitBranchCons(() => owner.LiteralOperand(head), 0, 0);
                EmitResultWrapper(tag, XRegisterTag, 0);
                ReloadOutgoingY(0, 1);
                EmitBranchTail(call, 1, at);
            };
        }

        private void RetainBranchOption()
        {
            owner.MoveRegister(
                YRegisterTag,
                2,
                YRegisterTag,
                3
            );
            owner.Op(TrimFrame, BeamWire.UnsignedTag, 3);
            owner.Operand(BeamWire.UnsignedTag, 1);
        }

        private bool TryEmitAlternateListInput(Clause clause)
        {
            if (clause is not
                {
                    Patterns: [Pattern.Variable input, Pattern.Variable options],
                    Body: Expr.Sequence
                    {
                        Items: [
                    Expr.Match { Pattern: Pattern.Variable baseName, Value: Expr.Call { Arguments: [Expr.Literal parameter] } seed },
                    Expr.Match
                        {
                            Pattern: Pattern.Variable original, Value: Expr.Call
                            {
                                Arguments: [Expr.List
                                { Tail: null, Items: [Expr.Variable root, Expr.Literal middle, Expr.Variable last] }]
                            } build
                        },
                    Expr.Case { Value: Expr.Call { Arguments: [Expr.Variable checkedInput] } test } decision]
                    }
                }
                || !ReadBooleanBranches(decision, out var yes, out var no)
                || no is not Expr.Sequence
                {
                    Items: [
                    Expr.Match
                    {
                        Pattern: Pattern.Variable selected, Value: Expr.Case
                        {
                            Value: Expr.Call { Arguments: [] } key,
                            Clauses: [
                            {
                                Guard: null, Patterns: [Pattern.Tuple
                                {
                                    Items: [Pattern.Literal { Value: Atom tag },
                                Erlang.Pattern.Any or Pattern.Variable { Name: VariableScopeNames.Wildcard }]
                                }], Body: Expr.Literal value
                            },
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Any or Pattern.Variable { Name: VariableScopeNames.Wildcard }],
                                Body: Expr.Call { Arguments: [Expr.Literal argument] } provide
                            }
                        ]
                        }
                    },
                    Expr.Match
                    {
                        Pattern: Pattern.Variable alternate, Value: Expr.Call
                        {
                            Arguments: [Expr.List
                            { Tail: null, Items: [Expr.Variable prefix, Expr.Literal extra, Expr.Variable part, Expr.Variable file] }]
                        } rebuild
                    },
                    var tail]
                }
                || !DistinctBindings(
                    input,
                    options,
                    baseName,
                    original,
                    selected,
                    alternate
                )
                || root.Name != baseName.Name || last.Name != input.Name || checkedInput.Name != original.Name
                || prefix.Name != baseName.Name || part.Name != selected.Name || file.Name != input.Name
                || !TryResolveOrdinaryCallTarget(seed, out _) || !TryResolveOrdinaryCallTarget(build, out _)
                || !TryResolveOrdinaryCallTarget(test, out _) || !TryResolveOrdinaryCallTarget(key, out _)
                || !TryResolveOrdinaryCallTarget(provide, out _) || !TryResolveOrdinaryCallTarget(rebuild, out _)
                || ReadWrappedTail(yes, original.Name, options.Name) is not { } useOriginal
                || ReadWrappedTail(tail, alternate.Name, options.Name) is not { } useAlternate)
            {
                return false;
            }

            int accepted = Label();
            int rejected = Label();
            int other = Label();
            int join = Label();
            int invalid = Label();
            EmitBranchFrame(2, 2);
            owner.EmitConstant(parameter.Value, 0);
            var at = EmitBranchCall(seed, location);
            EmitOwnedRecordHeap(6, 1);
            EmitBranchCons(() => owner.Operand(YRegisterTag, 3), null, 1);
            EmitBranchCons(() => owner.LiteralOperand(middle.Value), 1, 1);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), 1, 1);
            SaveOutgoingX(0, 1);
            owner.MoveRegister(
                XRegisterTag,
                1,
                XRegisterTag,
                0
            );
            at = EmitBranchCall(build, at);
            SaveOutgoingX(0, 0);
            at = EmitBranchCall(test, at);
            EmitBooleanSelector(accepted, rejected, invalid);
            useOriginal(4, at);
            Mark(rejected);
            EmitFrameInitialization(0, 1);
            at = EmitBranchCall(key, at);
            owner.EmitRecordTest(
                other,
                XRegisterTag,
                0,
                tag,
                2
            );
            owner.EmitConstant(value.Value, 0);
            JumpTo(join);
            Mark(other);
            owner.EmitConstant(argument.Value, 0);
            EmitBranchCall(provide, at);
            Mark(join);
            EmitOwnedRecordHeap(8, 1);
            EmitBranchCons(() => owner.Operand(YRegisterTag, 3), null, 1);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), 1, 0);
            EmitBranchCons(() => owner.LiteralOperand(extra.Value), 0, 0);
            EmitBranchCons(() => owner.Operand(YRegisterTag, 1), 0, 0);
            RetainBranchOption();
            at = EmitBranchCall(rebuild, location);
            useAlternate(1, at);
            EmitBooleanCaseFailure(invalid, CaseSourceLocation(decision));

            return true;
        }

        private bool TryEmitCaughtComputedListResult(FunctionDefinition function)
        {
            if (owner.ModuleOptimizationDisabled || !owner.SsaTypeInferenceEnabled
                || function.Clauses is not
                [
                { Guard: null, Patterns: [Pattern.Literal marker, ..] } fast,
                {
                    Guard: null, Body: Expr.Sequence
                    {
                        Items:
                            [
                                Expr.Match { Pattern: Pattern.Variable first, Value: Expr.Call firstCall },
                                Expr.Match { Pattern: Pattern.Variable second, Value: Expr.Call secondCall },
                                Expr.Match { Pattern: Pattern.Variable tail, Value: Expr.Call tailCall },
                                Expr.Catch
                            {
                                Operand: Expr.Call
                                {
                                    Arguments:
                                        [
                                            Expr.Binary
                                        {
                                            Operator: ErlangOperators.Append,
                                            Left: { } prefix,
                                            Right: Expr.Binary
                                            {
                                                Operator: ErlangOperators.Append,
                                                Left: Expr.Variable format,
                                                Right: { } suffix
                                            } append
                                        },
                                            Expr.List
                                        {
                                            Items: var items,
                                            Tail: Expr.Variable listTail
                                        }
                                        ]
                                } consume
                            }
                            ]
                    }
                } clause
                ]
                || items is not [Expr.Call listHead, Expr.Variable next, ..]
                || function.Arity < 3 || !HasUnconditionalParameters(clause)
                || !IndependentIgnoredParameters(fast.Patterns.Skip(1))
                || !AttributeLiteral.TryNormalizeConstant(fast.Body, out Term fastValue)
                || !AttributeLiteral.TryNormalizeConstant(prefix, out Term prefixValue)
                || !AttributeLiteral.TryNormalizeConstant(suffix, out Term suffixValue)
                || firstCall.Arguments is not [Expr.Variable firstInput]
                || secondCall.Arguments is not
                [
                    Expr.Call
                {
                    Module: null or ErlangModuleNames.Module,
                    Function: AutoImportNames.Get,
                    DynamicRemote: false,
                    Arguments: [var dictionaryKey]
                } get
                ]
                || (get.Module is null && (entries.ContainsKey((AutoImportNames.Get, 1))
                    || owner.ResolveExternalModule(get.Function, 1) != ErlangModuleNames.Module))
                || !AttributeLiteral.TryNormalizeConstant(dictionaryKey, out Term key)
                || tailCall.Arguments is not [Expr.Variable tailInput, var defaultValue]
                || !AttributeLiteral.TryNormalizeConstant(defaultValue, out Term initialTail)
                || listHead.Arguments.Count != 0
                || !TryResolveOrdinaryCallTarget(firstCall, out string? firstModule)
                || !TryResolveOrdinaryCallTarget(secondCall, out string? secondModule)
                || !TryResolveOrdinaryCallTarget(tailCall, out string? tailModule)
                || !TryResolveOrdinaryCallTarget(listHead, out string? headModule)
                || !TryResolveOrdinaryCallTarget(consume, out string? consumerModule))
            {
                return false;
            }

            string[] parameters = clause.Patterns.Cast<Pattern.Variable>().Select(parameter => parameter.Name).ToArray();
            if (firstInput.Name != parameters[0] || format.Name != parameters[^2] || tailInput.Name != parameters[^1]
                || next.Name != second.Name || listTail.Name != tail.Name
                || !DistinctBindings(first, second, tail)
                || new[] { first, second, tail }.Any(binding => parameters.Contains(binding.Name))
                || items.Count != function.Arity
                || items[^1] is not Expr.Variable last || last.Name != first.Name
                || !items.Skip(2).Take(items.Count - 3).Select(item => (item as Expr.Variable)?.Name)
                    .SequenceEqual(parameters.Skip(1).Take(function.Arity - 3)))
            {
                return false;
            }

            const int tailSlot = 0;
            const int secondSlot = 1;
            const int firstSlot = 2;
            const int formatSlot = 3;
            int catchSlot = function.Arity + 1;
            int frameSize = catchSlot + 1;
            int active = Label();
            owner.Op(ExactEqualTest, LabelTag, active);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(marker.Value);
            owner.EmitConstant(fastValue, 0);
            owner.instructions.WriteByte(Return);
            Mark(active);

            EmitFrameAllocation(function.Arity, frameSize);
            owner.EmitSlotKills([tailSlot, secondSlot, firstSlot]);
            owner.MoveRegister(
                XRegisterTag,
                function.Arity - 2,
                YRegisterTag,
                formatSlot
            );
            for (int input = 1; input < function.Arity - 2; input++)
            {
                owner.MoveRegister(
                    XRegisterTag,
                    input,
                    YRegisterTag,
                    formatSlot + input
                );
            }

            owner.MoveRegister(
                XRegisterTag,
                function.Arity - 1,
                YRegisterTag,
                catchSlot
            );
            owner.EmitCallLine(firstCall, location);
            Call(firstModule, firstCall.Function, 1);
            owner.EmitDictionaryLookup(1, key);
            owner.MoveRegister(
                XRegisterTag,
                0,
                YRegisterTag,
                firstSlot
            );
            owner.MoveRegister(
                XRegisterTag,
                1,
                XRegisterTag,
                0
            );
            var previous = CallLocation(firstCall, location);
            owner.EmitCallLine(secondCall, previous);
            Call(secondModule, secondCall.Function, 1);
            owner.MoveRegister(
                XRegisterTag,
                0,
                YRegisterTag,
                secondSlot
            );
            owner.MoveRegister(
                YRegisterTag,
                catchSlot,
                XRegisterTag,
                0
            );
            owner.EmitConstant(initialTail, 1);
            owner.EmitSlotKills([catchSlot]);
            previous = CallLocation(secondCall, previous);
            owner.EmitCallLine(tailCall, previous);
            Call(tailModule, tailCall.Function, 2);
            owner.MoveRegister(
                XRegisterTag,
                0,
                YRegisterTag,
                tailSlot
            );

            int handler = Label();
            EnterCatch(catchSlot, handler);
            owner.EmitConstant(suffixValue, 1);
            owner.MoveRegister(
                YRegisterTag,
                formatSlot,
                XRegisterTag,
                0
            );
            owner.EmitSlotKills([formatSlot]);
            previous = CallLocation(tailCall, previous);
            owner.EmitArithmeticLine(append.SourceLine, ref previous);
            Call(ErlangModuleNames.Module, ErlangOperators.Append, 2);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            owner.EmitConstant(prefixValue, 0);
            Call(ErlangModuleNames.Module, ErlangOperators.Append, 2);
            owner.MoveRegister(
                XRegisterTag,
                0,
                YRegisterTag,
                formatSlot
            );
            owner.EmitCallLine(listHead, previous);
            Call(headModule, listHead.Function, 0);

            owner.Op(TestHeap, BeamWire.UnsignedTag, ConsHeapWords * function.Arity);
            owner.Operand(BeamWire.UnsignedTag, 1);
            EmitListCell(
                YRegisterTag,
                firstSlot,
                YRegisterTag,
                tailSlot
            );
            for (int input = function.Arity - 3; input >= 1; input--)
            {
                EmitListCell(
                    YRegisterTag,
                    formatSlot + input,
                    XRegisterTag,
                    1
                );
            }

            EmitListCell(
                YRegisterTag,
                secondSlot,
                XRegisterTag,
                1
            );
            EmitListCell(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            owner.MoveRegister(
                YRegisterTag,
                formatSlot,
                XRegisterTag,
                0
            );
            owner.EmitSlotKills(Enumerable.Range(0, catchSlot).ToArray());
            owner.EmitCallLine(consume, CallLocation(listHead, previous));
            Call(consumerModule, consume.Function, 2);
            EndCatch(catchSlot, handler);
            owner.EmitFrameReturn(frameSize);

            return true;
        }

        private static bool IndependentIgnoredParameters(IEnumerable<Pattern> patterns)
        {
            var names = new HashSet<string>(StringComparer.Ordinal);

            return patterns.All(pattern => pattern is Pattern.Variable variable
                && (variable.Name == VariableScopeNames.Wildcard || names.Add(variable.Name)));
        }

        private void EmitListCell(
            int headTag,
            int head,
            int tailTag,
            int tail
        )
        {
            owner.Op(PutList, headTag, head);
            owner.Operand(tailTag, tail);
            owner.Operand(XRegisterTag, 1);
        }
    }
}
