using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // The entry fallback needs only the original X0. Allocate on
        // the matching branch, then keep the outer and inner roots until
        // the callback result has satisfied both binary guards.
        private bool TryEmitGuardedNestedCallback(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Guard: null, Patterns: [AliasPattern outer, Erlang.Pattern.Variable extra],
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match { Pattern: Erlang.Pattern.Variable bound, Value: Expr.Call lookup },
                            Expr.Case
                        {
                            Value: Expr.Apply { Function: Expr.Variable callback } invoke,
                            Clauses: [
                            {
                                Patterns: [Erlang.Pattern.Variable value], Guard: Expr.Binary
                                {
                                    Operator: ErlangOperators.AndAlso, Left: var binary,
                                    Right: Expr.Binary
                                    {
                                        Operator: ErlangOperators.Greater, Left: Expr.Call size,
                                        Right: Expr.Literal { Value: Integer minimum }
                                    }
                                },
                                Body: Expr.Sequence
                                {
                                    Items: [
                                                Expr.Match { Pattern: Erlang.Pattern.Variable output, Value: var product },
                                                Expr.Match
                                    {
                                        Pattern: Erlang.Pattern.Variable updated, Value: Expr.RecordUpdate
                                        {
                                            Value: Expr.Variable source, Fields: [
                                            {
                                                Value: Expr.RecordUpdate
                                                {
                                                    Value: Expr.Variable target, Fields: [var changed]
                                                } nested
                                            } replacement]
                                        } update
                                    },
                                                Expr.Call tail]
                                }
                            },
                            { Guard: null, Patterns: [var ignored], Body: Expr.Variable original }]
                        }]
                    }
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable fallback, var unused],
                    Body: Expr.Variable returned
                }]
                || IsWildcard(fallback) || !IsWildcard(unused) || returned.Name != fallback.Name || !IsWildcard(ignored)
                || !TryReadPatternAlias(outer, out var state, out var shape)
                || !ReadSingletonRecordPattern(
                    shape,
                    out var tag,
                    out int width,
                    out int column,
                    out var item
                )
                || item is not AliasPattern inner || !TryReadPatternAlias(inner, out var record, out var subshape)
                || !ReadSingletonRecordPattern(
                    subshape,
                    out var subtag,
                    out int arity,
                    out int index,
                    out var tested
                )
                || tested is not Erlang.Pattern.Literal { Value: Atom flag }
                || !DistinctBindings(
                    state,
                    record,
                    extra,
                    bound,
                    value,
                    output,
                    updated
                ) || callback.Name != bound.Name
                || !MatchesVariables(invoke.Arguments, extra) || original.Name != state.Name
                || !IsDirectStateBif(binary, AutoImportNames.IsBinary, value.Name)
                || !IsDirectStateBif(size, AutoImportNames.ByteSize, value.Name)
                || minimum.Value.Sign < 0 || minimum.Value >= MaximumBitSize
                || update.Name != tag.Name || update.Arity != width || source.Name != state.Name || replacement.Index != column
                || target.Name != record.Name || nested.Name != subtag.Name || nested.Arity != arity
                || changed.Index <= 0 || changed.Index >= arity || !TryFoldSourceConstant(changed.Value, out var literal)
                || !MatchesVariables(tail.Arguments, output, updated) || !BindColumnCall(ref tail)
                || ReadSingleProjectionCall(
                    lookup,
                    argument =>
                    argument is Expr.RecordAccess { Value: Expr.Variable root } read && root.Name == record.Name
                    && read.Name == subtag.Name && read.Arity == arity && read.Index > 0 && read.Index < arity
                ) is not { } call
                || ReadProviderTuple(product) is not { } payload
                || ReadCallArgumentConstructions(
                    [payload],
                    -1,
                    new Dictionary<string, int>(StringComparer.Ordinal),
                    inputs: new Dictionary<string, int>(StringComparer.Ordinal) { [value.Name] = 0 }
                ) is not { } construction)
            {
                return false;
            }

            int skip = Label();
            int miss = Label();
            EmitDetailRecordTest(
                0,
                width,
                tag,
                miss
            );
            owner.EmitTuplePart(0, column, 2);
            EmitDetailRecordTest(
                2,
                arity,
                subtag,
                miss
            );
            owner.EmitTuplePart(2, index, 3);
            owner.EmitAtomTest(3, flag.Name, miss);
            EmitBranchFrame(3, 0);
            var access = (Expr.RecordAccess)lookup.Arguments[call.Slot];
            owner.EmitTuplePart(2, access.Index, call.Slot);
            EmitSingleProjectionCall(call);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            ReloadOutgoingY(1, 0);
            EmitFrameInitialization(1, 2);
            EmitFunctionValueCallOpcode(invoke);
            EmitProjectionTest(IsBinary, 0, skip);
            EmitStateByteSize(
                size,
                0,
                1,
                1
            );
            owner.Op(IsGreaterOrEqual, LabelTag, skip);
            owner.EmitTypedRegister(
                1,
                IntegerTypeBits,
                0,
                MaximumBitSize
            );
            owner.LiteralOperand(Term.I((long)minimum.Value + 1));
            EmitOwnedRecordHeap(construction.Constructions.Sum(step => step.HeapWords) + width + arity + 2, 1);
            EmitCallArgumentConstructions(construction, -1, heapChecked: true);
            EmitOwnedRecordUpdate(
                arity,
                YRegisterTag,
                0,
                1,
                [(changed.Index, 0, 0, literal)]
            );
            EmitStackRecordUpdateTo(
                width,
                2,
                1,
                true,
                (column, XRegisterTag, 1, TupleTypeBits)
            );
            EmitProtectedProjectionTail(tail, 3, owner.lastEmittedLine);
            Mark(skip);
            ReloadOutgoingY(2, 0);
            owner.EmitFrameReturn(3);
            Mark(miss);
            owner.instructions.WriteByte(Return);

            return true;
        }
    }
}
