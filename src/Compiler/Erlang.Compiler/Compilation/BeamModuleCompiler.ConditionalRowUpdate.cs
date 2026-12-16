using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool ReturnsAccumulatorPair(Expr.Call call)
        {
            if (call is not { DynamicRemote: false, Module: null, Arguments.Count: 1 }
                || !localFunctions.TryGetValue((call.Function, 1), out var function)
                || owner.IsDeclaredNative((call.Function, 1)) || function.Clauses is not [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Variable input],
                        Body: Expr.Call
                        {
                            Function: ListModuleNames.FoldLeft or ListModuleNames.FoldRight,
                            Arguments: [Expr.Fun { SelfName: null } fold, var initial, Expr.Variable list]
                        } apply
                    }]
                || !TryResolveOrdinaryCallTarget(apply, out var module) || module != ListModuleNames.Module
                || input.Name != list.Name || IsWildcard(input) || !HasClosureInputs(fold, [input])
                || ReadPairedOptions(fold.Clauses) is null)
                return false;

            return ReadFoldTuple(initial) is { Items.Count: 2 }
                || initial is Expr.Literal { Value: TupleTerm { Items.Count: 2 } };
        }

        private bool ReturnsMappedList(Expr.Call call)
        {
            if (call is not { Module: null, DynamicRemote: false, Arguments.Count: 2 }
                || !localFunctions.TryGetValue((call.Function, 2), out var function) || owner.IsDeclaredNative((function.Name, 2))
                || ReadCallbackPipeline(function) is not { } flow || !localFunctions.TryGetValue((flow.Project.Function, 1), out var helper)
                || owner.IsDeclaredNative((helper.Name, 1)))
                return false;

            return helper.IsRecursiveListMapper && helper.RecursiveGenerator is
            {
                Items: [Expr.Variable], Qualifiers: [ComprehensionQualifier.Generator { Strict: true, Pattern: Erlang.Pattern.Tuple }]
            };
        }

        private bool TryEmitConditionalRowUpdate(FunctionDefinition function, int failure)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null
                || function.IsInlineFailure || owner.IsDeclaredNative((function.Name, function.Arity))
                || function.Clauses is not [
                {
                    Guard: null, Patterns: [var pattern, Erlang.Pattern.Variable input],
                    Body: Expr.Case
                    {
                        Value: Expr.Call options, Clauses: [
                        {
                            Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable threshold, Erlang.Pattern.Variable list] }],
                            Guard: Expr.GuardAlternatives
                            {
                                Items: [
                                    Expr.Binary
                                {
                                    Operator: ErlangOperators.AndAlso, Left: var type, Right: Expr.Binary
                                    { Operator: ErlangOperators.Greater, Left: Expr.Variable measured, Right: Expr.Literal { Value: Integer lower } }
                                },
                                    Expr.Binary { Operator: ErlangOperators.ExactNotEqual, Left: Expr.Variable tested, Right: var empty }]
                            },
                            Body: Expr.Sequence
                            {
                                Items: [
                                    Expr.Case { Value: Expr.Call { Arguments: [var option, Expr.Variable source] } enabled } branch,
                                    Expr.Match
                                {
                                    Pattern: Erlang.Pattern.Variable mapped, Value: Expr.Call
                                    { Arguments: [Expr.Variable items, var configuration] } transform
                                },
                                    Expr.Tuple
                                {
                                    Items: [Expr.Literal { Value: Atom success }, Expr.RecordUpdate
                                    { Value: Expr.Variable changed, Fields: [{ Index: var index, Value: Expr.Variable output }] } update]
                                }]
                            }
                        },
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Variable ignored],
                            Body: Expr.Tuple { Items: [Expr.Literal { Value: Atom same }, Expr.Variable preserved] }
                        }]
                    }
                }]
                || ReadEventRecord(pattern) is not { Alias: { } original, Fields.Count: 2 } row
                || !DistinctBindings([input, original, threshold, list, mapped, .. row.Fields.Keys.Select(k => new Erlang.Pattern.Variable(k))])
                || ignored.Name == input.Name || ignored.Name == original.Name || row.Fields.ContainsKey(ignored.Name)
                || !MatchesVariables(options.Arguments, input) || !ReturnsAccumulatorPair(options)
                || !IsUnaryEntryTest(type, AutoImportNames.IsInteger, threshold) || threshold.Name != measured.Name
                || list.Name != tested.Name || !TryFoldSourceConstant(empty, out var nil) || nil is not Nil
                || !TryFoldSourceConstant(option, out var key) || input.Name != source.Name || !TryResolveOrdinaryCallTarget(enabled, out _)
                || !ReadBooleanBranches(branch, out var yes, out var no) || !TryFoldSourceConstant(no, out _)
                || yes is not Expr.Call { Arguments: [var template, Expr.List { Tail: null } arguments] } log
                || !TryFoldSourceConstant(template, out var text) || !MatchesVariables(arguments.Items, threshold, list)
                || !TryResolveOrdinaryCallTarget(log, out _) || !row.Fields.TryGetValue(items.Name, out int data)
                || ReadFoldTuple(configuration) is not
                {
                    Items: [Expr.Literal { Value: Atom tag }, Expr.Variable prefix,
                    Expr.Variable x, Expr.Variable y]
                } || !row.Fields.TryGetValue(prefix.Name, out int field)
                || x.Name != threshold.Name || y.Name != list.Name || !ReturnsMappedList(transform)
                || !success.Equals(same) || preserved.Name != original.Name || changed.Name != original.Name
                || row.Tag.Name != update.Name || row.Count != update.Arity || mapped.Name != output.Name)
                return false;

            int alternative = Label();
            int take = Label();
            int positive = Label();
            int negative = Label();
            int unknown = Label();
            EmitDetailRecordTest(
                0,
                row.Count,
                row.Tag,
                failure
            );
            EmitFrameAllocation(2, 4);
            EmitFrameInitialization(0, 2);
            SaveOutgoingX(1, 2);
            SaveOutgoingX(0, 3);
            owner.MoveRegister(
                XRegisterTag,
                1,
                XRegisterTag,
                0
            );
            var at = EmitBranchCall(options, location);
            SaveRequestField(0, 0, 1);
            SaveRequestField(0, 1, 0);
            owner.Op(IsInteger, LabelTag, alternative);
            owner.Operand(YRegisterTag, 1);
            owner.Op(IsGreaterOrEqual, LabelTag, take);
            owner.LiteralOperand(lower);
            owner.EmitTypedRegister(1, IntegerTypeBits, registerTag: YRegisterTag);
            Mark(alternative);
            owner.Op(IsNil, LabelTag, take);
            owner.Operand(YRegisterTag, 0);
            EmitOwnedRecordHeap(3, 0);
            owner.EmitTagMatchTuple(0, (AtomTag, owner.Intern(same.Name)), (YRegisterTag, 3));
            owner.EmitFrameReturn(4);

            Mark(take);
            ReloadOutgoingY(2, 1);
            EmitFrameInitialization(2, 3);
            owner.EmitConstant(key, 0);
            at = EmitBranchCall(enabled, at);
            EmitBooleanSelector(positive, negative, unknown);
            EmitOwnedRecordHeap(2 * ConsHeapWords, 0);
            EmitFormatCons(
                YRegisterTag,
                0,
                null,
                0,
                0
            );
            EmitFormatCons(
                YRegisterTag,
                1,
                XRegisterTag,
                0,
                1
            );
            owner.EmitConstant(text, 0);
            var logged = EmitBranchCall(log, at);
            Mark(negative);
            EmitOwnedRecordHeap(5, 0);
            owner.EmitTuplePart(
                3,
                field,
                0,
                YRegisterTag
            );
            owner.EmitTagMatchTuple(
                1,
                (AtomTag, owner.Intern(tag.Name)),
                (XRegisterTag, 0),
                (YRegisterTag, 1),
                (YRegisterTag, 0)
            );
            owner.EmitTuplePart(
                3,
                data,
                0,
                YRegisterTag
            );
            EmitRangeTrim(3, 1);
            EmitBranchCall(transform, logged);
            EmitOwnedRecordHeap(row.Count + 1 + 3, 1);
            EmitStackRecordUpdate(
                row.Count,
                0,
                true,
                (index, XRegisterTag, 0, ProperListTypeBits)
            );
            EmitWrappingPair(success, 0);
            owner.EmitFrameReturn(1);
            Mark(unknown);
            owner.EmitLine(at);
            owner.Op(CaseEnd, XRegisterTag, 0);

            return true;
        }
    }
}
