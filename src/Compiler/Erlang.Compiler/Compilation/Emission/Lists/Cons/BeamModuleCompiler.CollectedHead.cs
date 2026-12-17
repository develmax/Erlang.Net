using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitCollectedTupleHead(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not { GuardFailure: null, CaptureCount: 1, SelfName: null }
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Variable input, Erlang.Pattern.Variable capture],
                        Body: Expr.Case
                        {
                            Value: Expr.Call { Arguments: [Expr.Variable x, Expr.Variable y, var seed] } source, Clauses: [
                            { Guard: null, Patterns: [var empty], Body: var nil },
                            {
                                Guard: null, Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Tuple tuple], Tail: Erlang.Pattern.Variable rest }],
                                Body: Expr.List
                                {
                                    Items: [Expr.Call { Arguments: [Expr.Variable projection] } convert],
                                    Tail: Expr.Call consumer
                                }
                            }]
                        }
                    }]
                || !DistinctBindings(input, capture, rest) || !IndependentVariables(
                    tuple.Items,
                    input,
                    capture,
                    rest
                )
                || !IsEmptyListPattern(empty) || !IsNilExpression(nil) || !IsNilExpression(seed)
                || x.Name != input.Name || y.Name != capture.Name || !MatchesVariables(consumer.Arguments, rest)
                || !TryResolveOrdinaryCallTarget(source, out _) || !TryResolveOrdinaryCallTarget(convert, out _)
                || !TryResolveOrdinaryCallTarget(consumer, out _)
                || !(owner.layoutProbeSource ?? owner).HasTupleAccumulatorResult(source, tuple.Items.Count, localFunctions))
            {
                return false;
            }

            int offset = FindAtomParameter(tuple.Items, projection.Name);
            if (offset < 0 || projection.Name == VariableScopeNames.Wildcard)
            {
                return false;
            }

            int done = Label();
            EmitFrameAllocation(2, 1);
            EmitFrameInitialization(0, 1);
            owner.EmitConstant(Nil.Value, 2);
            var at = EmitBranchCall(source, location);
            owner.EmitNonemptyList(0, done);
            owner.EmitListParts(
                0,
                XRegisterTag,
                0,
                YRegisterTag,
                0
            );
            owner.EmitTuplePart(0, offset, 0);
            at = EmitBranchCall(convert, at);
            owner.Op(Swap, YRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            EmitBranchCall(consumer, at);
            EmitOwnedRecordHeap(ConsHeapWords, 1);
            EmitBranchCons(() => owner.Operand(YRegisterTag, 0), 0, 0);
            owner.EmitFrameReturn(1);
            Mark(done);
            owner.EmitFrameReturn(1);

            return true;
        }

        private bool TryEmitDelayedFieldGroup(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || !function.IsRecursiveListMapper || function.Arity != 1
                || function.RecursiveGenerator is not { Qualifiers: [ComprehensionQualifier.Generator { Strict: false }] }
                || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Tuple tuple], Tail: Erlang.Pattern.Variable tail }],
                    Body: Expr.List { Items: [Expr.Tuple result], Tail: Expr.Call { DynamicRemote: false, Module: null } recur }
                },
                { Guard: null, Body: Expr.Call { DynamicRemote: false, Module: null, Arguments.Count: 1 } skip },
                { Guard: null, Body: var nil }, { Guard: null, Body: Expr.Call { Function: AutoImportNames.Error } }]
                || !IsNilExpression(nil) || recur.Function != function.Name || skip.Function != function.Name
                || !MatchesVariables(recur.Arguments, tail) || !entries.TryGetValue((function.Name, 1), out int entry)
                || result.Items.Count < 2 || tuple.Items is not [Erlang.Pattern.Literal { Value: Atom tag }, ..]
                || !IndependentVariables(tuple.Items.Skip(1), tail))
            {
                return false;
            }

            var fields = new List<int>();
            foreach (var item in result.Items)
            {
                int index = item is Expr.Variable projected && projected.Name != VariableScopeNames.Wildcard
                    ? FindAtomParameter(tuple.Items, projected.Name) : -1;
                if (index < 1 || fields.Contains(index))
                {
                    return false;
                }

                fields.Add(index);
            }

            int retry = Label();
            int empty = Label();
            owner.EmitNonemptyList(0, empty);
            owner.EmitListParts(
                0,
                XRegisterTag,
                1,
                XRegisterTag,
                0
            );
            EmitDetailRecordTest(
                1,
                tuple.Items.Count,
                tag,
                retry
            );
            EmitFrameAllocation(2, 1);
            SaveOutgoingX(1, 0);
            owner.EmitFieldCall(1, entry);
            EmitOwnedRecordHeap(fields.Count + 1 + ConsHeapWords, 1);
            for (int i = 0; i < fields.Count; i++)
            {
                owner.EmitTuplePart(
                    0,
                    fields[i],
                    i + 1,
                    YRegisterTag
                );
            }
            owner.EmitTupleHeader(XRegisterTag, fields.Count, 1);
            for (int i = 0; i < fields.Count; i++)
            {
                owner.Operand(XRegisterTag, i + 1);
            }
            EmitBranchCons(() => owner.Operand(XRegisterTag, 1), 0, 0);
            owner.EmitFrameReturn(1);
            Mark(retry);
            EmitRecursiveListMappingRejection(function, entry, 1);
            EmitRecursiveListMappingEnd(function, empty);

            return true;
        }
    }
}
