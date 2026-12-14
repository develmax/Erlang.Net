using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitProjectedGeneratorRows(FunctionDefinition function)
        {
            if (function.IsRecursiveListMapper && !function.IsStrictRecursiveListMapper && function.Arity == 1
                && CanEmitClosedTryTuple(function) && !function.IsInlineFailure && owner.receiveScratchRegisters is null
                && function.Clauses is [
                {
                    Guard: null, Patterns: [Erlang.Pattern.List
                    {
                        Items: [Erlang.Pattern.Variable mappedItem], Tail: Erlang.Pattern.Variable mappedTail
                    }],
                    Body: Expr.List
                    {
                        Items: [Expr.Case mapping],
                        Tail: Expr.Call { Module: null, DynamicRemote: false } recur
                    }
                },
                { Guard: null, Patterns: [var endPattern], Body: var stop },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable rejected],
                    Body: Expr.Call
                    {
                        Module: ErlangModuleNames.Module, Function: AutoImportNames.Error, DynamicRemote: false,
                        Arguments: [Expr.Tuple
                        {
                            Items: [Expr.Literal { Value: Atom { Name: ComprehensionErrorReasons.BadGenerator } }, Expr.Variable invalidInput]
                        }]
                    } badGenerator
                }
                ] && DistinctBindings(mappedItem, mappedTail)
                && IsEmptyListPattern(endPattern) && IsNilExpression(stop)
                && !IsWildcard(rejected) && rejected.Name == invalidInput.Name
                && recur.Function == function.Name && MatchesVariables(recur.Arguments, mappedTail)
                && entries.TryGetValue((function.Name, 1), out int self)
                && ReadDecodedEnum(mapping) is { } decoded
                && decoded.Fallback != mappedItem.Name && decoded.Fallback != mappedTail.Name
                && ReadSequenceCall(decoded.Call, mappedItem.Name) is { } decoder
                && HasOrdinaryClosedTryTarget(decoder.Call))
            {
                // Keep only the unconsumed tail across the decoder. The result
                // of each arm can flow directly to the slot used after recursion.
                int enumDone = Label();
                owner.EmitNonemptyList(0, enumDone);
                EmitFrameAllocation(1, 2);
                EmitFrameInitialization(0, 1);
                owner.EmitListParts(
                    0,
                    XRegisterTag,
                    0,
                    YRegisterTag,
                    1
                );
                owner.EmitConstant(decoder.Options, 1);
                var readAt = EmitBranchCall(decoder.Call, location);
                EmitDecodedEnum(decoded, 0);
                ReloadOutgoingY(1, 0);
                owner.MoveRegister(
                    YRegisterTag,
                    0,
                    YRegisterTag,
                    1
                );
                EmitRangeTrim(1, 1);
                if (readAt != location)
                {
                    owner.EmitLine(location);
                }
                owner.EmitRecursiveCons(self, 1);
                var invalidAt = CallLocation(badGenerator, location);
                owner.EmitMappingEnd(enumDone, Label(), invalidAt == location ? null : invalidAt);

                return true;
            }

            if (!CanEmitClosedTryTuple(function) || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || !function.IsRecursiveListMapper || function.IsStrictRecursiveListMapper || function.Arity != 1
                || function.RecursiveGenerator is not
                {
                    Items: [var body],
                    Qualifiers: [ComprehensionQualifier.Generator { Strict: false } generator, ..]
                } plan
                || !entries.TryGetValue((function.Name, 1), out int entry))
                return false;

            if (plan.Qualifiers is [_, ComprehensionQualifier.Filter
                {
                    Expression: Expr.Binary
                    {
                        Operator: ErlangOperators.ExactNotEqual, Left: Expr.Variable field, Right: Expr.Literal skip
                    }
                }]
                && generator.Pattern is AliasPattern alias && TryReadPatternAlias(alias, out var binding, out var shape)
                && shape is Erlang.Pattern.Tuple tuple && !IsWildcard(binding) && IndependentVariables(tuple.Items, binding)
                && body is Expr.Variable kept && kept.Name == binding.Name && field.Name != VariableScopeNames.Wildcard
                && Array.FindIndex(tuple.Items.ToArray(), p => p is Erlang.Pattern.Variable variable && variable.Name == field.Name) is >= 0 and var position)
            {
                int empty = Label();
                int next = function.HasProvenRecursiveTupleInput ? 0 : Label();
                int hold = Label();
                owner.EmitNonemptyList(0, empty);
                owner.EmitListParts(
                    0,
                    XRegisterTag,
                    1,
                    XRegisterTag,
                    0
                );
                if (!function.HasProvenRecursiveTupleInput)
                    EmitTupleArityGuard(1, tuple.Items.Count, next);

                owner.EmitTuplePart(1, position, 2);
                owner.Op(ExactEqualTest, LabelTag, hold);
                owner.Operand(XRegisterTag, 2);
                owner.LiteralOperand(skip.Value);
                if (!function.HasProvenRecursiveTupleInput)
                    Mark(next);

                EmitRecursiveListMappingRejection(function, entry, 1);
                Mark(hold);
                EmitFrameAllocation(2, 1);
                SaveOutgoingX(1, 0);
                owner.EmitRecursiveCons(entry, 1);
                EmitRecursiveListMappingEnd(function, empty);

                return true;
            }

            if (plan.Qualifiers.Count != 1)
                return false;

            if (generator.Pattern is Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable left, Erlang.Pattern.Variable right] }
                && DistinctBindings(left, right) && body is Expr.List
                {
                    Tail: null,
                    Items: [Expr.Variable a, Expr.Literal separator, Expr.Variable b, Expr.Literal ending]
                }
                && left.Name == a.Name && right.Name == b.Name)
            {
                int empty = Label();
                int skipTuple = Label();
                owner.EmitNonemptyList(0, empty);
                owner.EmitListParts(
                    0,
                    XRegisterTag,
                    1,
                    XRegisterTag,
                    0
                );
                EmitTupleArityGuard(1, 2, skipTuple);
                EmitFrameAllocation(2, 1);
                SaveOutgoingX(1, 0);
                owner.EmitFieldCall(1, entry);
                EmitOwnedRecordHeap(4 * ConsHeapWords, 1);
                EmitSavedRecordField(0, 0, 1);
                EmitSavedRecordField(0, 1, 2);
                owner.Op(PutList, XRegisterTag, 2);
                owner.LiteralOperand(Term.List(ending.Value));
                owner.Operand(XRegisterTag, 2);
                EmitBranchCons(() => owner.LiteralOperand(separator.Value), 2, 2);
                EmitBranchCons(() => owner.Operand(XRegisterTag, 1), 2, 1);
                EmitDigitCons(XRegisterTag, 1);
                owner.EmitFrameReturn(1);
                Mark(skipTuple);
                EmitRecursiveListMappingRejection(function, entry, 1);
                EmitRecursiveListMappingEnd(function, empty);

                return true;
            }

            if (generator.Pattern is not Erlang.Pattern.Variable variableInput || body is not Expr.Case
                {
                    Value: Expr.Variable selector, Clauses: [
                    {
                        Patterns: [Erlang.Pattern.Variable high], Guard: Expr.Binary
                        {
                            Operator: ErlangOperators.Greater,
                            Left: Expr.Variable test, Right: Expr.Literal floor
                        }, Body: Expr.List
                        {
                            Tail: null, Items: [var start, Expr.Call { Arguments: [Expr.Variable original, var parameter] } convert, var finish]
                        }
                    },
                    { Guard: null, Patterns: [Erlang.Pattern.Variable low], Body: Expr.Variable unchanged }]
                }
                || !DistinctBindings(variableInput, high) || !DistinctBindings(variableInput, low) || selector.Name != variableInput.Name
                || test.Name != high.Name || original.Name != variableInput.Name && original.Name != high.Name
                || unchanged.Name != low.Name && unchanged.Name != variableInput.Name || !TryFoldSourceConstant(start, out var prefix)
                || !TryFoldSourceConstant(parameter, out var option) || !TryFoldSourceConstant(finish, out var suffix)
                || !TryResolveOrdinaryCallTarget(convert, out _) && !(convert.Function == AutoImportNames.IntegerToList
                    && owner.ResolvesErlangBif(convert)))
                return false;

            int done = Label();
            int join = Label();
            owner.EmitNonemptyList(0, done);
            EmitFrameAllocation(1, 2);
            owner.EmitListParts(
                0,
                YRegisterTag,
                1,
                YRegisterTag,
                0
            );
            owner.Op(IsLess, LabelTag, join);
            owner.LiteralOperand(floor.Value);
            owner.Operand(YRegisterTag, 1);
            owner.EmitConstant(option, 1);
            ReloadOutgoingY(1, 0);
            ClearDetailSlots(1);
            var at = EmitBranchCall(convert, location);
            EmitOwnedRecordHeap(2 * ConsHeapWords, 1);
            owner.Op(PutList, XRegisterTag, 0);
            owner.LiteralOperand(Term.List(suffix));
            owner.Operand(XRegisterTag, 0);
            EmitBranchCons(() => owner.LiteralOperand(prefix), 0, 0);
            SaveOutgoingX(0, 1);
            Mark(join);
            ReloadOutgoingY(0, 0);
            EmitRangeTrim(1, 1);
            if (at != location)
                owner.EmitLine(location);

            owner.EmitRecursiveCons(entry, 1);
            if (function.HasProperListResult)
                owner.EmitMappingEnd(done, Label());
            else
                EmitRecursiveListMappingEnd(function, done);

            return true;
        }
    }
}
