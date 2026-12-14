using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitProjectedSingletonFilter(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || function.IsInlineFailure || owner.receiveScratchRegisters is not null
                || owner.IsDeclaredNative((function.Name, function.Arity))
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Variable input, Erlang.Pattern.Variable context],
                        Body: Expr.Sequence
                        {
                            Items: [
                        Expr.Match
                            {
                                Pattern: Erlang.Pattern.Variable source, Value: Expr.Call
                                {
                                    Arguments: [
                            Expr.Variable key, var pattern]
                                } fetch
                            },
                        Expr.Case
                            {
                                Value: Expr.Call probe, Clauses: [
                                {
                                    Guard: null, Patterns: [Erlang.Pattern.Tuple
                                    {
                                        Items: [Erlang.Pattern.Literal { Value: Atom tag },
                                Erlang.Pattern.Variable item]
                                    }], Body: Expr.Sequence
                                    {
                                        Items: [
                                    Expr.Match
                                        {
                                            Pattern: Erlang.Pattern.Variable rows, Value: Expr.Call
                                            {
                                                Arguments: [
                                        Expr.Variable repeated, var option]
                                            } read
                                        },
                                    Expr.Match
                                        {
                                            Pattern: Erlang.Pattern.List { Items: [Erlang.Pattern.Variable result], Tail: null },
                                            Value: Expr.Call
                                            {
                                                Module: ListModuleNames.Module, Function: ListModuleNames.Filter, DynamicRemote: false,
                                                Arguments: [Expr.Fun { SelfName: null } predicate, Expr.Variable list]
                                            } filter
                                        },
                                    Expr.Variable answer]
                                    }
                                },
                                { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom other }], Body: var empty }]
                            }]
                        }
                    }]
                || !DistinctBindings(
                    input,
                    context,
                    source,
                    item,
                    rows,
                    result
                )
                || context.Name != key.Name || context.Name != repeated.Name || !MatchesVariables(probe.Arguments, input, source)
                || !TryFoldSourceConstant(pattern, out var query) || !TryFoldSourceConstant(option, out var selector)
                || !TryFoldSourceConstant(empty, out var missing) || rows.Name != list.Name || answer.Name != result.Name
                || !TryResolveOrdinaryCallTarget(fetch, out _) || !TryResolveOrdinaryCallTarget(read, out _)
                || !TryResolveOrdinaryCallTarget(probe, out _) || !HasClosedSettingResults(
                    probe,
                    tag,
                    other,
                    null
                ))
                return false;

            var scope = new[] { input, context, source, item, rows }.ToDictionary(v => v.Name, _ => (Term)Nil.Value, StringComparer.Ordinal);
            if (ClosureCaptures.Capture(predicate, scope).Keys.ToArray() is not [var capture] || capture != item.Name)
                return false;

            int none = Label();
            int invalid = Label();
            EmitFrameAllocation(2, 2);
            SaveOutgoingX(1, 0);
            SaveOutgoingX(0, 1);
            owner.MoveToX0(XRegisterTag, 1);
            owner.EmitConstant(query, 1);
            var at = EmitBranchCall(fetch, location);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            ReloadOutgoingY(1, 0);
            ClearDetailSlots(1);
            at = EmitBranchCall(probe, at);
            SaveOutgoingX(0, 1);
            owner.Op(IsTuple, LabelTag, none);
            owner.EmitTypedRegister(0, AtomTypeBits | TupleTypeBits);
            owner.EmitConstant(selector, 1);
            ReloadOutgoingY(0, 0);
            EmitRangeTrim(1, 1);
            at = EmitBranchCall(read, at);
            owner.EmitClosureAllocation(1, 1, 1);
            owner.EmitTuplePart(
                0,
                1,
                1,
                YRegisterTag
            );
            EmitGeneralClosure(
                predicate,
                heapChecked: true,
                destination: 1,
                captureRegisters: new Dictionary<string, int> { [capture] = 1 }
            );
            owner.Op(Swap, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            EmitRangeTrim(1, 0);
            EmitBranchCall(filter, at);
            owner.EmitNonemptyList(0, invalid);
            owner.EmitListParts(
                0,
                XRegisterTag,
                1,
                XRegisterTag,
                2
            );
            owner.Op(IsNil, LabelTag, invalid);
            owner.EmitTypedRegister(2, ProperListTypeBits);
            owner.MoveToX0(XRegisterTag, 1);
            owner.EmitFrameReturn(0);
            Mark(none);
            owner.EmitConstant(missing, 0);
            owner.EmitFrameReturn(2);
            Mark(invalid);
            owner.Op(BadMatch, XRegisterTag, 0);

            return true;
        }
    }
}
