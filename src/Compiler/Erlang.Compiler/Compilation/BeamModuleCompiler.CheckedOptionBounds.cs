using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record RequiredMembership(Expr.Call Call, Term Options);

        private static RequiredMembership? ReadRequiredMembership(Expr expression, Erlang.Pattern.Variable parameter) =>
            expression is Expr.Call
            {
                Module: ListModuleNames.Module, Function: ListModuleNames.Member, DynamicRemote: false,
                Arguments: [Expr.Variable input, var collection]
            } call && input.Name == parameter.Name
                && TryFoldSourceConstant(collection, out var values) ? new(call, values) : null;

        private BeamSourceLocation EmitRequiredMembership(RequiredMembership member, int? slot, BeamSourceLocation at)
        {
            owner.EmitConstant(member.Options, 1);
            if (slot is int source)
            {
                ReloadOutgoingY(source, 0);
            }

            return EmitBranchCall(member.Call, at);
        }

        private sealed record DerivedBound(Expr.Call Compute, Expr.Call Project, Term Key);

        private DerivedBound? ReadDerivedBound(Expr item, Erlang.Pattern.Variable argument) =>
            item is Expr.Call { DynamicRemote: false, Arguments: [Expr.Literal key, Expr.Call call] } get
                && ReadsMapGet(get) && (get.Module != MapModuleNames.Module || owner.CoreMapCallsEnabled)
                && MatchesVariables(call.Arguments, argument) && TryResolveOrdinaryCallTarget(call, out _)
                ? new(call, get, key.Value) : null;

        private BeamSourceLocation EmitDerivedBound(
            DerivedBound value,
            int slot,
            BeamSourceLocation at,
            bool retire = false
        )
        {
            ReloadOutgoingY(slot, 0);
            if (retire)
            {
                owner.EmitSlotKills([slot]);
            }
            at = EmitBranchCall(value.Compute, at);
            owner.EmitCallLine(value.Project, at);
            owner.Op(BifTwo, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, ErlangModuleNames.MapGet, 2));
            owner.LiteralOperand(value.Key);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);

            return CallLocation(value.Project, at);
        }

        private sealed record CheckedBounds(
            Expr.Match Check,
            RequiredMembership Allowed,
            Integer Minimum,
            DerivedBound Lower,
            Expr.Binary Divide,
            Integer Ratio,
            DerivedBound Upper,
            Expr.Match DefaultCheck,
            RequiredMembership Alternative,
            DerivedBound Default
        );

        private CheckedBounds? ReadCheckedBounds(Expr.Case choice, Erlang.Pattern.Variable[] scope)
        {
            if (choice.Clauses is not [
                {
                    Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable key, Erlang.Pattern.Variable number] }],
                    Guard: Expr.Binary { Operator: ErlangOperators.AndAlso, Left: var atom, Right: var integer },
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match { Pattern: Erlang.Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }, Value: var conditions } check,
                            Expr.Tuple pair]
                    }
                },
                {
                    Patterns: [Erlang.Pattern.Variable simple], Guard: var guard,
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match { Pattern: Erlang.Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }, Value: var test } fallback,
                            Expr.Tuple { Items: [Expr.Variable input, var value] }]
                    }
                }]
                || !DistinctBindings([.. scope, key, number]) || !DistinctBindings([.. scope, simple])
                || !IsUnaryEntryTest(atom, AutoImportNames.IsAtom, key) || !IsUnaryEntryTest(integer, AutoImportNames.IsInteger, number)
                || !MatchesVariables(pair.Items, key, number) || !IsUnaryEntryTest(guard, AutoImportNames.IsAtom, simple) || input.Name != simple.Name
                || CountConjuncts(conditions).ToArray() is not [var allowed,
                    Expr.Binary { Operator: ErlangOperators.GreaterOrEqual, Left: Expr.Variable a, Right: Expr.Literal { Value: Integer minimum } },
                    Expr.Binary
                {
                    Operator: ErlangOperators.GreaterOrEqual, Left: Expr.Variable b, Right: Expr.Binary
                    {
                        Operator: ErlangOperators.IntegerDivide, Left: var lower, Right: Expr.Literal { Value: Integer ratio }
                    } divide
                },
                    Expr.Binary { Operator: ErlangOperators.LessOrEqual, Left: Expr.Variable c, Right: var upper }]
                || a.Name != number.Name || b.Name != number.Name || c.Name != number.Name || TermOrderLowerBound(minimum) is null
                || ReadRequiredMembership(allowed, key) is not { } member || ReadDerivedBound(lower, key) is not { } low
                || ReadDerivedBound(upper, key) is not { } high || ReadRequiredMembership(test, simple) is not { } other
                || ReadDerivedBound(value, simple) is not { } result)
            {
                return null;
            }

            return new(
                check,
                member,
                minimum,
                low,
                divide,
                ratio,
                high,
                fallback,
                other,
                result
            );
        }

        private void EmitFalseAssertion(Expr.Match match)
        {
            owner.EmitLine(new(match.PreprocessorFile ?? location.File, match.SourceLine));
            owner.Op(BadMatch, AtomTag, owner.Intern(ErlangBooleanAtoms.False));
        }

        private bool TryEmitCheckedOptionBounds(FunctionDefinition function)
        {
            if (recursiveClosure is not null || !CanUseEntryTypeFacts() || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input], Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match { Pattern: Erlang.Pattern.Variable seed, Value: var initial },
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable item, Value: Expr.Call
                            {
                                Arguments: [Expr.Literal key, Expr.Variable data, Expr.Variable previous]
                            } query
                        },
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } },
                            Value: Expr.Binary { Operator: ErlangOperators.OrElse, Left: var tuple, Right: var filled }
                        } nonempty,
                        Expr.Match { Pattern: Erlang.Pattern.Variable pair, Value: Expr.Case choice },
                        Expr.Match { Pattern: Erlang.Pattern.Variable number, Value: var read },
                        Expr.Match { Pattern: Erlang.Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }, Value: var condition } range,
                        var built]
                    }
                }]
                || !DistinctBindings(
                    input,
                    seed,
                    item,
                    pair,
                    number
                ) || data.Name != input.Name || previous.Name != seed.Name
                || ReadContextLookup(initial, input) is not { } first || !TryResolveOrdinaryCallTarget(query, out _)
                || !IsUnaryEntryTest(tuple, AutoImportNames.IsTuple, item) || ReadConstantComparison(filled, item.Name, false) is not Nil
                || ReadContextLookup(choice.Value, input) is not { } lookup || ReadCheckedBounds(choice, [input, seed, item, pair, number]) is not { } plan
                || ReadContextLookup(read, input) is not { Default: { } constant } last
                || CountConjuncts(condition).ToArray() is not [var check,
                    Expr.Binary { Operator: ErlangOperators.GreaterOrEqual, Left: Expr.Variable a, Right: Expr.Literal { Value: Integer low } },
                    Expr.Binary { Operator: ErlangOperators.LessOrEqual, Left: Expr.Variable b, Right: Expr.Literal { Value: Integer high } }]
                || !IsUnaryEntryTest(check, AutoImportNames.IsInteger, number) || a.Name != number.Name || b.Name != number.Name
                || TermOrderLowerBound(low) is null || ReadProviderTuple(built) is not { } result)
            {
                return false;
            }
            var operands = new List<Action>();
            foreach (var field in result.Items)
            {
                if (field is Expr.Variable value && value.Name == item.Name)
                {
                    operands.Add(() => owner.Operand(YRegisterTag, 0));
                }
                else if (field is Expr.Variable second && second.Name == pair.Name)
                {
                    operands.Add(() => owner.Operand(YRegisterTag, 1));
                }
                else if (field is Expr.Variable variable && variable.Name == number.Name)
                {
                    operands.Add(() => owner.Operand(XRegisterTag, 0));
                }
                else if (TryFoldSourceConstant(field, out var literal))
                {
                    operands.Add(() => owner.LiteralOperand(literal));
                }
                else
                {
                    return false;
                }
            }

            int testNil = Label();
            int lookupPair = Label();
            int simple = Label();
            int finish = Label();
            int badPair = Label();
            int invalid = Label();
            int badDefault = Label();
            int miss = Label();
            EmitBranchFrame(1, 4);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            var at = EmitContextLookup(first, location);
            ReloadOutgoingY(4, 1);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                2
            );
            owner.EmitConstant(key.Value, 0);
            at = EmitBranchCall(query, at);
            SaveOutgoingX(0, 3);
            owner.Op(IsTuple, LabelTag, testNil);
            owner.Operand(XRegisterTag, 0);
            JumpTo(lookupPair);
            Mark(testNil);
            owner.EmitNilTest(XRegisterTag, 0, lookupPair);
            EmitFalseAssertion(nonempty);
            Mark(lookupPair);
            ReloadOutgoingY(4, 1);
            at = EmitContextLookup(lookup, at);
            SaveOutgoingX(0, 2);
            owner.EmitTupleCheck(0, 2, simple);
            EmitSavedTupleField(
                XRegisterTag,
                0,
                0,
                1
            );
            owner.Op(IsAtom, LabelTag, simple);
            owner.Operand(YRegisterTag, 1);
            EmitSavedTupleField(
                XRegisterTag,
                0,
                1,
                0
            );
            owner.Op(IsInteger, LabelTag, simple);
            owner.Operand(YRegisterTag, 0);
            var current = EmitRequiredMembership(plan.Allowed, 1, at);
            owner.EmitAtomTest(0, ErlangBooleanAtoms.True, badPair);
            owner.Op(IsGreaterOrEqual, LabelTag, badPair);
            owner.EmitTypedRegister(0, IntegerTypeBits, registerTag: YRegisterTag);
            owner.LiteralOperand(plan.Minimum);
            current = EmitDerivedBound(plan.Lower, 1, current);
            owner.EmitArithmeticLine(plan.Divide.SourceLine, ref current);
            EmitCheckedArithmetic(plan.Divide.Operator, 1);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(plan.Ratio);
            owner.Operand(XRegisterTag, 0);
            owner.Op(IsGreaterOrEqual, LabelTag, badPair);
            owner.EmitTypedRegister(
                0,
                IntegerTypeBits,
                lower: (long)plan.Minimum.Value,
                registerTag: YRegisterTag
            );
            owner.EmitTypedRegister(0, IntegerTypeBits);
            EmitDerivedBound(
                plan.Upper,
                1,
                current,
                true
            );
            owner.Op(IsGreaterOrEqual, LabelTag, badPair);
            owner.Operand(XRegisterTag, 0);
            owner.EmitTypedRegister(
                0,
                IntegerTypeBits,
                lower: (long)plan.Minimum.Value,
                registerTag: YRegisterTag
            );
            JumpTo(finish);
            Mark(simple);
            owner.Op(IsAtom, LabelTag, miss);
            owner.Operand(XRegisterTag, 0);
            current = EmitRequiredMembership(plan.Alternative, null, at);
            owner.EmitAtomTest(0, ErlangBooleanAtoms.True, badDefault);
            EmitDerivedBound(plan.Default, 2, current);
            EmitOwnedRecordHeap(3, 1);
            owner.EmitTupleHeader(XRegisterTag, 2, 0);
            owner.Operand(YRegisterTag, 2);
            owner.Operand(XRegisterTag, 0);
            SaveOutgoingX(0, 2);
            Mark(finish);
            ReloadOutgoingY(4, 1);
            owner.EmitConstant(constant, 2);
            owner.MoveRegister(
                YRegisterTag,
                2,
                YRegisterTag,
                4
            );
            EmitRangeTrim(3, 2);
            owner.EmitConstant(last.Key, 0);
            EmitBranchCall(last.Call, location);
            owner.Op(IsInteger, LabelTag, invalid);
            owner.Operand(XRegisterTag, 0);
            owner.Op(IsGreaterOrEqual, LabelTag, invalid);
            owner.EmitTypedRegister(0, IntegerTypeBits);
            owner.LiteralOperand(low);
            owner.Op(IsGreaterOrEqual, LabelTag, invalid);
            owner.LiteralOperand(high);
            owner.EmitTypedRegister(0, IntegerTypeBits, lower: (long)low.Value);
            EmitOwnedRecordHeap(operands.Count + 1, 1);
            owner.EmitTupleHeader(XRegisterTag, operands.Count, 0);
            foreach (var emit in operands)
            {
                emit();
            }
            owner.EmitFrameReturn(2);
            Mark(badPair);
            EmitFalseAssertion(plan.Check);
            Mark(invalid);
            EmitFalseAssertion(range);
            Mark(badDefault);
            EmitFalseAssertion(plan.DefaultCheck);
            Mark(miss);
            if (CaseSourceLocation(choice) is { } line)
            {
                owner.EmitLine(line);
            }
            owner.Op(CaseEnd, XRegisterTag, 0);

            return true;
        }
    }
}
