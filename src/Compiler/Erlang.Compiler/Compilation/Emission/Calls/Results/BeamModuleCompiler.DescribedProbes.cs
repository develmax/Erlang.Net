using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record DescribedProbe(
            KeyedProbe Entry,
            byte Opcode,
            Expr.Call Convert,
            ColumnListCall Describe,
            Expr.Call Collapse
        );

        private DescribedProbe? ReadDescribedProbe(Expr expression, Erlang.Pattern.Variable source, params Erlang.Pattern.Variable[] bound)
        {
            if (expression is not Expr.Case
                {
                    Value: var selector, Clauses: [
                    {
                        Guard: var first, Patterns: [Erlang.Pattern.Tuple
                        {
                            Items: [
                        Erlang.Pattern.Literal { Value: Atom a }, Erlang.Pattern.Variable scalar]
                        }], Body: Expr.Call convert
                    },
                    {
                        Guard: var second, Patterns: [Erlang.Pattern.Tuple
                        {
                            Items: [
                        Erlang.Pattern.Literal { Value: Atom b }, Erlang.Pattern.Variable text]
                        }], Body: Expr.Variable same
                    },
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Tuple
                        {
                            Items: [
                        Erlang.Pattern.Literal { Value: Atom c }, Erlang.Pattern.Variable other]
                        }], Body: Expr.Call { Arguments: [var nested] } collapse
                    }]
                }
                || !a.Equals(b) || !a.Equals(c) || ReadKeyedProbe(selector, source.Name, a) is not { Default: not null } plan
                || new[] { scalar, text, other }.Any(v => !DistinctBindings([source, .. bound, v]))
                || !MatchesVariables(convert.Arguments, scalar) || !TryResolveOrdinaryCallTarget(convert, out var module)
                || !IsUnaryEntryTest(second, AutoImportNames.IsList, text) || same.Name != text.Name
                || ReadColumnList(nested, 1, 1) is not { } describe || !MatchesVariables(describe.Values, other)
                || !TryResolveOrdinaryCallTarget(collapse, out _))
            {
                return null;
            }
            byte opcode = IsUnaryEntryTest(first, AutoImportNames.IsAtom, scalar) ? IsAtom
                : IsUnaryEntryTest(first, AutoImportNames.IsTuple, scalar) ? IsTuple : (byte)0;

            return opcode == 0 ? null : new(
                plan,
                opcode,
                convert with { Module = module },
                describe,
                collapse
            );
        }

        private BeamSourceLocation EmitDescribedProbe(
            DescribedProbe plan,
            int source,
            int slot,
            bool last,
            BeamSourceLocation at,
            (int Text, int General, int Join) targets
        )
        {
            var (text, general, join) = targets;
            at = EmitKeyedProbe(
                plan.Entry,
                source,
                at,
                kill: last
            );
            EmitSavedTupleField(
                XRegisterTag,
                0,
                1,
                slot
            );
            owner.Op(plan.Opcode, LabelTag, text);
            owner.Operand(YRegisterTag, slot);
            ReloadOutgoingY(slot, 0);
            owner.EmitSlotKills([slot]);
            EmitBranchCall(plan.Convert, at);
            if (!last)
            {
                SaveOutgoingX(0, slot);
            }
            JumpTo(join);
            Mark(text);
            owner.Op(IsList, LabelTag, general);
            owner.Operand(YRegisterTag, slot);
            if (last)
            {
                ReloadOutgoingY(slot, 0);
            }
            JumpTo(join);
            Mark(general);
            EmitOwnedRecordHeap(ConsHeapWords, 0);
            EmitBranchCons(() => owner.Operand(YRegisterTag, slot), null, 1);
            owner.EmitSlotKills([slot]);
            owner.EmitConstant(plan.Describe.Prefix[0], 0);
            at = EmitBranchCall(plan.Describe.Call, at);
            at = EmitBranchCall(plan.Collapse, at);
            if (!last)
            {
                SaveOutgoingX(0, slot);
            }
            Mark(join);

            return at;
        }

        private bool TryEmitDescribedProbes(FunctionDefinition function)
        {
            if (ReadProbeGroup(function) is not
                {
                    Steps: [
                    Expr.Match { Pattern: Erlang.Pattern.Variable left, Value: var first },
                    Expr.Match
                    {
                        Pattern: Erlang.Pattern.Variable middle, Value: Expr.Case
                        {
                            Value: var selector, Clauses: [
                            {
                                Guard: var scalar, Patterns: [Erlang.Pattern.Tuple
                                {
                                    Items: [
                            Erlang.Pattern.Literal { Value: Atom a }, Erlang.Pattern.Variable input]
                                }],
                                Body: Expr.Binary
                                {
                                    Operator: ErlangOperators.Append, Left: var p, Right: Expr.Binary
                                    {
                                        Operator: ErlangOperators.Append, Left: Expr.Call convert, Right: var x
                                    } initial
                                }
                            },
                            {
                                Guard: var text, Patterns: [Erlang.Pattern.Tuple
                                {
                                    Items: [
                            Erlang.Pattern.Literal { Value: Atom b }, Erlang.Pattern.Variable alternative]
                                }],
                                Body: Expr.Binary
                                {
                                    Operator: ErlangOperators.Append, Left: var q, Right: Expr.Binary
                                    {
                                        Operator: ErlangOperators.Append, Left: Expr.Variable unchanged, Right: var y
                                    } fallback
                                }
                            },
                            { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom missing }], Body: var empty }]
                        } choice
                    },
                    Expr.Match { Pattern: Erlang.Pattern.Variable right, Value: var third }]
                } group
                || !DistinctBindings(
                    group.Input,
                    group.Binding,
                    left,
                    middle,
                    right
                )
                || !DistinctBindings(
                    group.Input,
                    group.Binding,
                    left,
                    input
                ) || !DistinctBindings(
                    group.Input,
                    group.Binding,
                    left,
                    alternative
                )
                || !MatchesVariables(
                    group.Report.Values,
                    left,
                    middle,
                    right
                )
                || ReadDescribedProbe(first, group.Binding, group.Input) is not { } start
                || ReadDescribedProbe(
                    third,
                    group.Binding,
                    group.Input,
                    left,
                    middle
                ) is not { } end
                || ReadKeyedProbe(selector, group.Binding.Name, a) is not { Missing: { } error } probe
                || !a.Equals(b) || !missing.Equals(error) || !IsUnaryEntryTest(scalar, AutoImportNames.IsAtom, input)
                || !IsUnaryEntryTest(text, AutoImportNames.IsList, alternative) || unchanged.Name != alternative.Name
                || !MatchesVariables(convert.Arguments, input) || !TryResolveOrdinaryCallTarget(convert, out var module)
                || !TryFoldSourceConstant(empty, out var absent) || !TryFoldSourceConstant(x, out var suffix)
                || !TryFoldSourceConstant(y, out var other) || ReadFoldedSeparator(p) is not { } prefix || ReadFoldedSeparator(q) is not { } next)
            {
                return false;
            }
            var firstTargets = (Label(), Label(), Label());
            int second = Label();
            int none = Label();
            int join = Label();
            var finalTargets = (Label(), Label(), Label());
            int absentGroup = Label();
            int invalid = Label();
            var at = EmitProbeEntry(group, 3, absentGroup);
            at = EmitDescribedProbe(
                start,
                2,
                1,
                false,
                at,
                firstTargets
            );
            at = EmitKeyedProbe(probe, 2, at);
            owner.Op(IsTuple, LabelTag, none);
            owner.EmitTypedRegister(0, LocalAtomOrTupleType);
            owner.EmitTuplePart(0, 1, 1);
            owner.Op(IsAtom, LabelTag, second);
            owner.Operand(XRegisterTag, 1);
            owner.MoveToX0(XRegisterTag, 1);
            var previous = EmitBranchCall(convert with { Module = module }, at);
            Wrap(
                initial,
                prefix,
                suffix,
                previous
            );
            Mark(second);
            owner.Op(IsList, LabelTag, invalid);
            owner.Operand(XRegisterTag, 1);
            owner.MoveToX0(XRegisterTag, 1);
            Wrap(
                fallback,
                next,
                other,
                at
            );
            Mark(none);
            owner.EmitConstant(absent, 0, YRegisterTag);
            Mark(join);
            at = EmitDescribedProbe(
                end,
                2,
                2,
                true,
                at,
                finalTargets
            );
            EmitOwnedRecordHeap(3 * ConsHeapWords, 1);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 0);
            EmitBranchCons(() => owner.Operand(YRegisterTag, 0), 0, 0);
            EmitBranchCons(() => owner.Operand(YRegisterTag, 1), 0, 1);
            EmitProbeReturn(
                group.Report,
                group.Success,
                3,
                at
            );
            Mark(absentGroup);
            EmitProbeReturn(
                group.Otherwise,
                group.Failure,
                3,
                location
            );
            EmitBooleanCaseFailure(invalid, CaseSourceLocation(choice));

            return true;

            void Wrap(
                Expr.Binary append,
                Term[] literals,
                Term close,
                BeamSourceLocation before
            )
            {
                owner.EmitConstant(close, 1);
                owner.EmitArithmeticLine(append.SourceLine, ref before);
                Call(ErlangModuleNames.Module, append.Operator, 2);
                EmitOwnedRecordHeap(literals.Length * ConsHeapWords, 1);
                for (int i = literals.Length - 1; i >= 0; --i)
                {
                    EmitBranchCons(() => owner.LiteralOperand(literals[i]), 0, 0);
                }
                SaveOutgoingX(0, 0);
                JumpTo(join);
            }
        }
    }
}
