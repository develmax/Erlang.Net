using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record ListEffect(
            Atom Tag,
            Expr.Call Call,
            string? Module,
            Atom Success,
            string Continue
        );

        private bool TryEmitClosedPairEffects(FunctionDefinition function)
        {
            var facts = (owner.layoutProbeSource ?? owner).pairListFacts;
            if (facts is null || recursiveClosure is not null || owner.receiveScratchRegisters is not null
                || function.Clauses is not [
                { Guard: null, Patterns: [Pattern.Variable _, var empty], Body: Expr.Literal done }, var first, var second
                ] || !IsEmptyListPattern(empty)
                || facts.ReadPairListTags((function.Name, 2), 1) is not { Count: 2 } tags
                || ReadEffect(first) is not { } a || ReadEffect(second) is not { } b
                || a.Tag.Equals(b.Tag) || !tags.Contains(a.Tag) || !tags.Contains(b.Tag) || a.Continue != b.Continue
                || !entries.TryGetValue((a.Continue, 2), out int next))
            {
                return false;
            }

            // The incoming fixed point proves a proper spine and a pair
            // at each cons. A single tag comparison separates the two arms.
            int alternative = Label();
            int join = Label();
            int error = Label();
            int nil = Label();
            owner.Op(IsNonemptyList, LabelTag, nil);
            owner.Operand(XRegisterTag, 1);
            owner.Op(GetList, XRegisterTag, 1);
            owner.Operand(XRegisterTag, 2);
            owner.Operand(XRegisterTag, 1);
            owner.EmitTuplePart(2, 0, 3);
            owner.EmitTuplePart(2, 1, 2);
            owner.EmitAtomTest(3, b.Tag.Name, alternative);
            Effect(b);
            JumpTo(join);
            Mark(alternative);
            Effect(a);
            Mark(join);
            ReloadOutgoingY(0, 1);
            owner.MoveToX0(YRegisterTag, 1);
            EmitTailLocal(owner.LocalCallTarget(a.Continue, 2, next), 2, 2);
            Mark(error);
            owner.EmitFrameReturn(2);
            Mark(nil);
            owner.EmitConstant(done.Value, 0);
            owner.instructions.WriteByte(Return);

            return true;

            ListEffect? ReadEffect(Clause clause)
            {
                if (clause is not
                    {
                        Guard: null, Patterns: [Pattern.Variable context, Pattern.List
                        { Items: [Pattern.Tuple { Items: [Pattern.Literal { Value: Atom tag }, Pattern.Variable value] }], Tail: Pattern.Variable rest }],
                        Body: Expr.Case
                        {
                            Value: Expr.Call { Arguments: [Expr.Variable state, Expr.Variable payload] } call,
                            Clauses: [
                            {
                                Guard: null, Patterns: [Pattern.Literal { Value: Atom success }], Body: Expr.Call
                                { Module: null, DynamicRemote: false, Arguments: [Expr.Variable original, Expr.Variable tail] } recur
                            },
                            { Guard: null, Patterns: [Pattern.Variable reason], Body: Expr.Variable returned }
                        ]
                        }
                    } || !DistinctBindings(
                        context,
                        value,
                        rest,
                        reason
                    )
                    || state.Name != context.Name || payload.Name != value.Name || original.Name != context.Name
                    || tail.Name != rest.Name || returned.Name != reason.Name || !TryResolveOrdinaryCallTarget(call, out var module))
                {
                    return null;
                }

                return new(
                    tag,
                    call,
                    module,
                    success,
                    recur.Function
                );
            }

            void Effect(ListEffect effect)
            {
                EmitFrameAllocation(3, 2);
                SaveOutgoingX(1, 0);
                SaveOutgoingX(0, 1);
                owner.MoveRegister(
                    XRegisterTag,
                    2,
                    XRegisterTag,
                    1
                );
                owner.EmitLine(CallLocation(effect.Call, location));
                Call(effect.Module, effect.Call.Function, 2);
                owner.EmitAtomTest(0, effect.Success.Name, error);
            }
        }

        private bool TryEmitPairCollector(FunctionDefinition function)
        {
            var facts = (owner.layoutProbeSource ?? owner).pairListFacts;
            var signature = (function.Name, function.Arity);
            if (facts is null || recursiveClosure is not null || owner.receiveScratchRegisters is not null
                || function.Clauses is not [
                { Guard: null, Patterns: [var empty, var initial] } blank,
                { Guard: null, Patterns: [var end, Pattern.Variable accumulated] } complete,
                { Guard: null, Patterns: [Pattern.List { Items: [Pattern.Variable key], Tail: Pattern.Variable tail }, Pattern.Variable acc] } step
                ] || !IsEmptyListPattern(empty) || !IsEmptyListPattern(initial) || !IsEmptyListPattern(end)
                || !facts.Proves(signature, 0, false) || !facts.Proves(signature, 1, false)
                || SkipIgnoredLiterals(complete.Body) is not Expr.Call { DynamicRemote: false, Module: { } finalModule, Arguments: [Expr.Variable all] } finish
                || accumulated.Name == VariableScopeNames.Wildcard || all.Name != accumulated.Name || finalModule == ErlangModuleNames.Module
                || SkipIgnoredLiterals(step.Body) is not Expr.Case
                {
                    Value: Expr.Call { Arguments: [var option, Expr.Variable item] } inspect,
                    Clauses: [
                    {
                        Guard: null, Patterns: [Pattern.Tuple { Items: [Pattern.Literal { Value: Atom success }, Pattern.Variable value] }],
                        Body: Expr.Call
                        {
                            Module: null, DynamicRemote: false, Arguments: [
                                Expr.Variable rest, Expr.List { Items: [Expr.Tuple { Items: [Expr.Variable saved, Expr.Variable field] }], Tail: Expr.Variable prior }
                            ]
                        } include
                    },
                    {
                        Guard: null, Patterns: [Pattern.Variable { Name: VariableScopeNames.Wildcard } or Erlang.Pattern.Any],
                        Body: Expr.Call { Module: null, DynamicRemote: false, Arguments: [Expr.Variable remaining, Expr.Variable skipped] } exclude
                    }
                    ]
                }
                || !DistinctBindings(
                    key,
                    tail,
                    acc,
                    value
                ) || item.Name != key.Name || saved.Name != key.Name || field.Name != value.Name
                || rest.Name != tail.Name || remaining.Name != tail.Name || prior.Name != acc.Name || skipped.Name != acc.Name
                || !TryResolveOrdinaryCallTarget(inspect, out var module) || !AttributeLiteral.TryNormalizeConstant(option, out var constant)
                || include.Function != function.Name || exclude.Function != function.Name || !entries.TryGetValue(signature, out int entry))
            {
                return false;
            }

            if (SkipIgnoredLiterals(blank.Body) is not Expr.Case
                {
                    Value: Expr.Call { Module: null, DynamicRemote: false, Arguments.Count: 0 } fallback,
                    Clauses: [
                    { Guard: null, Patterns: [var nil] } none,
                    {
                        Guard: Expr.Call
                        {
                            DynamicRemote: false, Module: null or ErlangModuleNames.Module, Function: AutoImportNames.IsList,
                            Arguments: [Expr.Variable tested]
                        } guard, Patterns: [Pattern.Variable input]
                    } nonempty
                    ]
                }
                || !IsEmptyListPattern(nil) || !IsNilExpression(SkipIgnoredLiterals(none.Body))
                || !owner.ResolvesErlangBif(guard) || input.Name != tested.Name || !facts.ProvesListSpine((fallback.Function, 0))
                || SkipIgnoredLiterals(nonempty.Body) is not Expr.Sequence
                {
                    Items: [
                    Expr.Match { Pattern: Pattern.Variable converted, Value: Expr.Call { Arguments: [Expr.Variable list] } transform },
                    Expr.List { Tail: null, Items: [Expr.Tuple { Items: [Expr.Literal { Value: Atom tag }, Expr.Variable payload] }] }
                ]
                } || !DistinctBindings(input, converted) || list.Name != input.Name || payload.Name != converted.Name
                || !TryResolveOrdinaryCallTarget(transform, out var target))
            {
                return false;
            }

            int local = owner.LocalCallTarget(function.Name, 2, entry);
            int skip = Label();
            int emptyInput = Label();
            int convert = Label();
            int populated = Label();
            owner.Op(IsNonemptyList, LabelTag, emptyInput);
            owner.Operand(XRegisterTag, 0);
            EmitFrameAllocation(2, 3);
            SaveOutgoingX(1, 2);
            owner.Op(GetList, XRegisterTag, 0);
            owner.Operand(YRegisterTag, 1);
            owner.Operand(YRegisterTag, 0);
            ReloadOutgoingY(1, 1);
            owner.EmitConstant(constant, 0);
            owner.EmitCallLine(inspect, location);
            Call(module, inspect.Function, 2);
            owner.EmitRecordTest(
                skip,
                XRegisterTag,
                0,
                success,
                2
            );
            EmitOwnedRecordHeap(5, 1);
            owner.EmitTuplePart(0, 1, 0);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.Operand(YRegisterTag, 1);
            owner.Operand(XRegisterTag, 0);
            EmitListCell(
                XRegisterTag,
                0,
                YRegisterTag,
                2
            );
            owner.MoveToX0(YRegisterTag, 0);
            EmitTailLocal(local, 2, 3);
            Mark(skip);
            ReloadOutgoingY(2, 1);
            owner.MoveToX0(YRegisterTag, 0);
            EmitTailLocal(local, 2, 3);

            Mark(emptyInput);
            owner.Op(IsNil, LabelTag, populated);
            owner.EmitTypedRegister(1, ProperListTypeBits);
            owner.EmitEmptyFrame();
            owner.EmitLine(CallLocation(fallback, location));
            Call(null, fallback.Function, 0);
            owner.Op(IsNil, LabelTag, convert);
            owner.EmitTypedRegister(0, ProperListTypeBits);
            owner.EmitFrameReturn();
            Mark(convert);
            owner.EmitLine(CallLocation(transform, location));
            Call(target, transform.Function, 1);
            EmitOwnedRecordHeap(5, 1);
            EmitResultWrapper(tag, XRegisterTag, 0);
            EmitRecordCons(AtomTag, NilAtomIndex);
            owner.EmitFrameReturn();
            Mark(populated);
            owner.MoveToX0(XRegisterTag, 1);
            owner.EmitLine(CallLocation(finish, location));
            owner.Op(TailExternalCall, BeamWire.UnsignedTag, 1);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(finalModule, finish.Function, 1));

            return true;
        }

        private bool TryEmitAtomEntryListResult(FunctionDefinition function, int functionInfo)
        {
            // Measure and emit the same branch layout using the original source facts.
            BeamModuleCompiler facts = owner.layoutProbeSource ?? owner;
            if (facts.ModuleOptimizationDisabled || !facts.SsaTypeInferenceEnabled || facts.OnLoadFunction is not null
                || function.Arity != 3 || function.Clauses is not
                [
                {
                    Guard: null,
                    Patterns:
                        [
                            Pattern.Literal { Value: Atom first },
                            Pattern.Variable unusedInput,
                            Pattern.Variable unusedTail
                        ],
                    Body: var empty
                },
                {
                    Guard: null,
                    Patterns:
                        [
                            Pattern.Literal { Value: Atom second },
                            Pattern.Variable input,
                            Pattern.Variable tail
                        ],
                    Body: Expr.Case
                    {
                        Value: Expr.Call
                        {
                            Module: null,
                            DynamicRemote: false,
                            Arguments:
                                [
                                    Expr.Variable selected,
                                    Expr.List { Items: [var argumentHead], Tail: Expr.Variable argumentTail }
                                ]
                        } producer,
                        Clauses:
                            [
                            { Guard: null, Patterns: [var nilPattern], Body: var nilResult },
                            {
                                Guard: null,
                                Patterns: [Pattern.Variable result],
                                Body: Expr.List { Items: [var resultHead], Tail: Expr.Variable resultTail }
                            }
                            ]
                    }
                }
                ]
                || !IsNilExpression(empty) || !DistinctBindings(input, tail, result)
                || unusedInput.Name != VariableScopeNames.Wildcard && unusedInput.Name == unusedTail.Name
                || first.Equals(second) || ReadAtomEntryType(function, 0) != 0
                || selected.Name != input.Name || argumentTail.Name != tail.Name
                || !IsEmptyListPattern(nilPattern) || !IsNilExpression(nilResult) || resultTail.Name != result.Name
                || !AttributeLiteral.TryNormalizeConstant(argumentHead, out Term argumentValue)
                || !AttributeLiteral.TryNormalizeConstant(resultHead, out Term resultValue))
            {
                return false;
            }

            var signature = (producer.Function, producer.Arguments.Count);
            if (!(facts.properListSourceFunctions?.TryGetValue(signature, out var definition) == true)
                || definition.IsInlineFailure || facts.IsDeclaredNative(signature)
                || !entries.TryGetValue(signature, out int callee)
                || !(definition.HasProperListResult || facts.ReadPrivateEntryFacts()?.ProvesProperListResult(signature) == true))
            {
                return false;
            }

            // Only the selected call arm has a frame. Neither original
            // input is needed after construction of its outgoing arguments.
            bool emptyFirst = TermOrder.Compare(first, second, exact: true) > 0;
            int firstLabel = Label();
            int secondLabel = Label();
            int emptyLabel = emptyFirst ? firstLabel : secondLabel;
            int callLabel = emptyFirst ? secondLabel : firstLabel;
            owner.EmitMembershipSelect(
                0,
                functionInfo,
                emptyFirst ? [(second, callLabel), (first, emptyLabel)] : [(first, emptyLabel), (second, callLabel)]
            );
            if (emptyFirst)
            {
                EmitEmptyArm();
                EmitCallArm();
            }
            else
            {
                EmitCallArm();
                EmitEmptyArm();
            }

            return true;

            void EmitEmptyArm()
            {
                Mark(emptyLabel);
                owner.Op(Move, AtomTag, NilAtomIndex);
                owner.Operand(XRegisterTag, 0);
                owner.instructions.WriteByte(Return);
            }

            void EmitCallArm()
            {
                Mark(callLabel);
                owner.Op(AllocateHeap, BeamWire.UnsignedTag, 0);
                owner.Operand(BeamWire.UnsignedTag, ConsHeapWords);
                owner.Operand(BeamWire.UnsignedTag, function.Arity);
                owner.MoveRegister(
                    XRegisterTag,
                    1,
                    XRegisterTag,
                    0
                );
                owner.instructions.WriteByte(PutList);
                owner.LiteralOperand(argumentValue);
                owner.Operand(XRegisterTag, 2);
                owner.Operand(XRegisterTag, 1);
                owner.EmitCallLine(producer, location);
                owner.Op(LocalCall, BeamWire.UnsignedTag, producer.Arguments.Count);
                owner.Operand(LabelTag, callee);

                int nonempty = Label();
                owner.Op(IsNil, LabelTag, nonempty);
                owner.EmitTypedRegister(0, ProperListTypeBits);
                owner.EmitFrameReturn(0);
                Mark(nonempty);

                owner.Op(TestHeap, BeamWire.UnsignedTag, ConsHeapWords);
                owner.Operand(BeamWire.UnsignedTag, 1);
                owner.instructions.WriteByte(PutList);
                owner.LiteralOperand(resultValue);
                owner.Operand(XRegisterTag, 0);
                owner.Operand(XRegisterTag, 0);
                owner.EmitFrameReturn(0);
            }
        }
    }
}
