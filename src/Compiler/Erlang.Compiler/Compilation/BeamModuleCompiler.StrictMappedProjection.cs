using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitStrictMappedProjection(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null
                || !function.IsStrictRecursiveListMapper || !function.IsRecursiveListMapper
                || function.Clauses.Count != 3 || function.Clauses[0] is not
                {
                    Guard: null, Patterns: [Erlang.Pattern.List { Items: [var shape], Tail: Erlang.Pattern.Variable tail }],
                    Body: Expr.List { Items: [Expr.Variable field], Tail: Expr.Call { Module: null, DynamicRemote: false } recur }
                }
                || function.Clauses[^1] is not { Guard: null, Patterns: [Erlang.Pattern.Variable nil], Body: Expr.Variable result }
                || nil.Name != result.Name || IsWildcard(nil) || !MatchesVariables(recur.Arguments, tail)
                || recur.Function != function.Name || ReadEventRecord(shape) is not { Alias: null } record
                || !record.Fields.TryGetValue(field.Name, out int index))
                return false;

            // The recursive argument is the same stream without its head.
            // Require each producer to be an unfiltered, nil-terminated map
            // whose every successful item is an update of the exact record.
            bool seeded = false;
            if (!HasOnlyLocalCalls(
                function,
                1,
                (caller, site) =>
            {
                if (ReferenceEquals(site, recur))
                    return true;

                if (ReadCallbackPipeline(caller) is not { } flow || !ReferenceEquals(flow.Project, site)
                    || !localFunctions.TryGetValue((flow.Second.Function, 2), out var mapper)
                    || flow.Second is not { Module: null, DynamicRemote: false }
                    || owner.IsDeclaredNative((mapper.Name, 2)) || !mapper.IsRecursiveListMapper
                    || mapper.RecursiveGenerator is not
                    {
                        Qualifiers: [ComprehensionQualifier.Generator],
                        Items: [Expr.Call { Module: null, DynamicRemote: false, Arguments.Count: 2 } update]
                    }
                    || !localFunctions.TryGetValue((update.Function, 2), out var edit)
                    || owner.IsDeclaredNative((edit.Name, 2)) || ReadCapturedRowEdit(edit) is not { } row
                    || !record.Tag.Equals(row.Tag) || row.Width != record.Count)
                    return false;

                seeded = true;

                return true;
            }
            ) || !seeded)
                return false;

            int done = Label();
            owner.EmitNonemptyList(0, done);
            EmitFrameAllocation(1, 1);
            owner.EmitListParts(
                0,
                YRegisterTag,
                0,
                XRegisterTag,
                0
            );
            Call(null, recur.Function, 1);
            EmitOwnedRecordHeap(ConsHeapWords, 1);
            owner.EmitTuplePart(
                0,
                index,
                1,
                YRegisterTag
            );
            EmitFormatCons(
                XRegisterTag,
                1,
                XRegisterTag,
                0,
                0
            );
            owner.EmitFrameReturn(1);
            Mark(done);
            owner.instructions.WriteByte(BeamEmissionFormat.Return);

            return true;
        }
    }
}
