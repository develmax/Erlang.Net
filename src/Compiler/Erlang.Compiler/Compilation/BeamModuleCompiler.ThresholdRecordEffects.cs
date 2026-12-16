using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // A public producer can be analysed by its normal returns. In
        // contrast, an entry guard may be removed only if every incoming
        // argument is covered, including calls in lifted expressions.
        private bool HasMembershipIntegerInput(FunctionDefinition function) =>
            HasOnlyLocalCalls(
                function,
                1,
                (caller, call) =>
            {
                if (call.Arguments[0] is Expr.Call direct)
                {
                    return ProducesMembershipInteger(direct);
                }

                if (call.Arguments[0] is not Expr.Variable source || source.Name == VariableScopeNames.Wildcard)
                {
                    return false;
                }

                foreach (var clause in caller.Clauses)
                {
                    if (clause.Body is not Expr.Sequence sequence)
                    {
                        continue;
                    }

                    // Only a directly enclosing sequence provides a
                    // dominating binding. Do not search earlier branches.
                    int index = Array.FindIndex(sequence.Items.ToArray(), item => ReferenceEquals(call, item));
                    if (index > 0 && sequence.Items.Take(index).Any(item =>
                        item is Expr.Match { Pattern: Erlang.Pattern.Variable key, Value: Expr.Call sourceCall }
                        && key.Name == source.Name && ProducesMembershipInteger(sourceCall)))
                    {
                        return true;
                    }
                }

                return false;
            }
            );

        private sealed record ThresholdEffect(
            Expr.Call Call,
            Integer Boundary,
            Expr.Binary Shift,
            Integer Distance
        );

        private ThresholdEffect? ReadThresholdEffect(Expr.If decision, string prior, string current)
        {
            if (decision.Clauses is not [
                { Patterns.Count: 0, Guard: { } high, Body: Expr.Literal },
                { Patterns.Count: 0, Guard: { } low, Body: Expr.Literal },
                {
                    Patterns.Count: 0, Guard: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } },
                    Body: Expr.Call
                    {
                        Arguments: [Expr.Binary
                        {
                            Operator: ErlangOperators.ShiftRight or ErlangOperators.ShiftLeft,
                            Left: Expr.Variable value, Right: Expr.Literal { Value: Integer distance }
                        } shift]
                    } call
                }
            ]
                || value.Name != current || !TryResolveOrdinaryCallTarget(call, out var module))
            {
                return null;
            }

            Integer? limit = null;
            if (!SameSide(high, ErlangOperators.GreaterOrEqual) || !SameSide(low, ErlangOperators.Less))
            {
                return null;
            }

            return new(
                call with
                {
                    Module = module
                },
                limit!,
                shift,
                distance
            );

            bool SameSide(Expr guard, string comparison)
            {
                var required = new HashSet<string>(StringComparer.Ordinal) { prior, current };
                foreach (Expr test in PredicateConjuncts(guard))
                {
                    if (test is not Expr.Binary { Left: Expr.Variable input, Right: Expr.Literal { Value: Integer bound } } check
                        || check.Operator != comparison || !required.Remove(input.Name) || limit is not null && !limit.Equals(bound))
                    {
                        return false;
                    }

                    limit ??= bound;
                }

                return required.Count == 0;
            }
        }

        private bool TryEmitThresholdRecordEffects(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Guard: { } guard, Patterns: [Erlang.Pattern.Variable input],
                    Body: Expr.Case
                    {
                        Value: Expr.Call { Arguments.Count: 0 } load,
                        Clauses: [
                        {
                            Patterns: [var equal],
                            Guard: Expr.Binary
                            {
                                Operator: ErlangOperators.ExactEqual,
                                Left: Expr.Variable compared, Right: Expr.Variable replacement
                            },
                            Body: Expr.Literal unchanged
                        },
                        {
                            Patterns: [var change], Guard: null,
                            Body: Expr.Sequence
                            {
                                Items: [
                                        Expr.If decision,
                                        Expr.Call
                                {
                                    Function: AutoImportNames.Put,
                                    Arguments: [Expr.Literal key, Expr.RecordUpdate
                                    {
                                        Value: Expr.Variable origin,
                                        Fields: [{ Index: var field, Value: Expr.Variable next }]
                                    } update]
                                } store,
                                        Expr.Call { Arguments: [Expr.Variable peer, Expr.Variable argument] } notify,
                                        Expr.Literal done
                                    ]
                            }
                        }
                        ]
                    }
                }]
                || IsWildcard(input) || !IsDirectStateBif(guard, AutoImportNames.IsInteger, input.Name)
                || !HasOrdinaryClosedTryTarget(load)
                || ReadCheckedDictionaryResult(localFunctions[(load.Function, 0)]) is not { } source
                || ReadEventRecord(equal) is not { Alias: null } first
                || ReadEventRecord(change) is not { Alias: { } alias } second
                || !first.Tag.Equals(source.Record.Tag) || first.Count != source.Record.Count
                || !second.Tag.Equals(first.Tag) || second.Count != first.Count
                || first.Fields.ContainsKey(input.Name) || second.Fields.ContainsKey(input.Name) || alias.Name == input.Name
                || !first.Fields.TryGetValue(compared.Name, out int tested) || replacement.Name != input.Name
                || !second.Fields.TryGetValue(peer.Name, out int address)
                || second.Fields.FirstOrDefault(entry => entry.Value == tested).Key is not { } prior
                || ReadThresholdEffect(decision, prior, input.Name) is not { } effect
                || !owner.ResolvesErlangBif(store) || origin.Name != alias.Name || update.Name != first.Tag.Name
                || update.Arity != first.Count || field != tested || next.Name != input.Name
                || argument.Name != input.Name || !TryResolveOrdinaryCallTarget(notify, out var module)
                || !HasMembershipIntegerInput(function))
            {
                return false;
            }

            int different = Label();
            EmitGeneralFrame(1, 1, 2);
            SaveOutgoingX(0, 1);
            var at = EmitBranchCall(load, location);
            owner.EmitTuplePart(0, tested, 1);
            SaveOutgoingX(0, 0);
            owner.Op(ExactEqualTest, LabelTag, different);
            owner.Operand(XRegisterTag, 1);
            Current();
            owner.EmitConstant(unchanged.Value, 0);
            owner.EmitFrameReturn(2);

            // The previous value need not be numeric. Preserve Erlang
            // term order for it and annotate only the proven new integer.
            Mark(different);
            int lower = Label();
            int crossing = Label();
            int common = Label();
            owner.Op(IsGreaterOrEqual, LabelTag, lower);
            owner.Operand(XRegisterTag, 1);
            owner.LiteralOperand(effect.Boundary);
            TestCurrent(crossing);
            JumpTo(common);
            Mark(lower);
            TestCurrent(common);
            Mark(crossing);
            int shiftLine = effect.Shift.PreprocessorLine != 0 ? effect.Shift.PreprocessorLine : effect.Shift.SourceLine;
            owner.EmitArithmeticLine(shiftLine, ref at);
            owner.Op(GcBifTwo, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 0);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, effect.Shift.Operator, 2));
            Current();
            owner.LiteralOperand(effect.Distance);
            owner.Operand(XRegisterTag, 0);
            at = EmitBranchCall(effect.Call, at);

            Mark(common);
            EmitOwnedRecordHeap(first.Count + 1, 0);
            EmitOwnedRecordUpdate(
                first.Count,
                YRegisterTag,
                0,
                1,
                [(tested, YRegisterTag, 1, null)],
                operandType: IntegerTypeBits
            );
            owner.EmitConstant(key.Value, 0);
            at = EmitBranchCall(store with
            {
                Module = ErlangModuleNames.Module
            }, at);
            owner.EmitTuplePart(
                0,
                address,
                0,
                YRegisterTag
            );
            ReloadOutgoingY(1, 1);
            EmitRangeTrim(2, 0);
            EmitBranchCall(notify with
            {
                Module = module
            }, at);
            owner.EmitConstant(done.Value, 0);
            owner.EmitFrameReturn();

            return true;

            void Current() => owner.EmitTypedRegister(1, IntegerTypeBits, registerTag: YRegisterTag);

            void TestCurrent(int failure)
            {
                owner.Op(IsGreaterOrEqual, LabelTag, failure);
                Current();
                owner.LiteralOperand(effect.Boundary);
            }
        }
    }
}
