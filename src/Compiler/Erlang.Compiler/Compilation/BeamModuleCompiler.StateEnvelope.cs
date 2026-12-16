using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record StateEnvelope(
            Atom Name,
            int Width,
            int Payload,
            Atom Type,
            int Arity,
            int Test,
            Atom Required,
            int Selector,
            Integer? Key,
            int Detail,
            Erlang.Pattern? Condition
        );

        private static StateEnvelope? ReadStateEnvelope(Erlang.Pattern pattern)
        {
            if (pattern is not Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom name }, ..] } tuple)
            {
                return null;
            }
            int selector = -1;
            Integer? key = null;
            var columns = Enumerable.Range(1, tuple.Items.Count - 1).Where(i => !IsWildcard(tuple.Items[i])).ToArray();
            if (columns is [var first, _] && tuple.Items[first] is Erlang.Pattern.Literal { Value: Integer literal })
            {
                selector = first;
                key = literal;
            }
            if (columns.Length != (key is null ? 1 : 2)
                || tuple.Items[columns[^1]] is not Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom type }, ..] } payload)
            {
                return null;
            }
            var fields = Enumerable.Range(1, payload.Items.Count - 1).Where(i => !IsWildcard(payload.Items[i])).ToArray();
            if (fields.Length is not (1 or 2) || payload.Items[fields[0]] is not Erlang.Pattern.Literal { Value: Atom expected })
            {
                return null;
            }

            return new(
                name,
                tuple.Items.Count,
                columns[^1],
                type,
                payload.Items.Count,
                fields[0],
                expected,
                selector,
                key,
                fields.Length == 2 ? fields[1] : -1,
                fields.Length == 2 ? payload.Items[fields[1]] : null
            );
        }

        private void EmitStateEnvelope(
            StateEnvelope shape,
            int source,
            int scratch,
            int failed
        )
        {
            owner.EmitRecordTest(
                failed,
                XRegisterTag,
                source,
                shape.Type,
                shape.Arity
            );
            owner.EmitTuplePart(source, shape.Test, scratch);
            owner.EmitAtomTest(scratch, shape.Required.Name, failed);
        }

        private bool TryEmitEmptyEventClosure(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Guard: null, Patterns: [var head, Erlang.Pattern.Variable state],
                    Body: Expr.Tuple { Items: [Expr.Literal { Value: Atom unchanged }, Expr.Variable returned] }
                },
                {
                    Guard: null, Patterns: [var next, Erlang.Pattern.Variable context],
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable result,
                            Value: Expr.Call { Arguments: [Expr.Fun { SelfName: null } callback] } call
                        },
                            Expr.Tuple { Items: [Expr.Literal { Value: Atom tag }, Expr.Variable saved] }
                        ]
                    }
                }, var last
            ] || ReadLoggedStateFallback(last) is not { Detail: null } fallback
                || IsWildcard(state) || returned.Name != state.Name || result.Name != saved.Name
                || !DistinctBindings(context, result) || !TryResolveOrdinaryCallTarget(call, out var module)
                || ReadStateEnvelope(head) is not { Key: null, Condition: { } empty } shape
                || !IsEmptyListPattern(empty) || ReadStateEnvelope(next) is not { Key: null } other
                || (other with { Detail = shape.Detail, Condition = empty }) != shape
                || other.Condition is not null && other.Detail != shape.Detail)
            {
                return false;
            }

            var scope = new Dictionary<string, Term> { [context.Name] = Nil.Value };
            if (other.Condition is not null && (other.Condition is not Erlang.Pattern.Variable binding
                || !DistinctBindings(context, result, binding) || !scope.TryAdd(binding.Name, Nil.Value)))
            {
                return false;
            }
            var captures = ClosureCaptures.Capture(callback, scope);
            if (captures.Count != 1 || !captures.ContainsKey(context.Name))
            {
                return false;
            }

            int nonempty = Label();
            int miss = Label();
            owner.EmitRecordTest(
                miss,
                XRegisterTag,
                0,
                shape.Name,
                shape.Width
            );
            owner.EmitTuplePart(0, shape.Payload, 2);
            EmitStateEnvelope(
                shape,
                2,
                3,
                miss
            );
            owner.EmitTuplePart(2, shape.Detail, 0);
            owner.EmitNilTest(XRegisterTag, 0, nonempty);
            EmitOwnedRecordHeap(3, 2);
            EmitWrappingPair(unchanged, 1);
            owner.instructions.WriteByte(Return);
            Mark(nonempty);
            owner.Op(AllocateHeap, BeamWire.UnsignedTag, 0);
            owner.EmitClosureHeap(1, 2, 1);
            EmitGeneralClosure(callback, heapChecked: true, captureRegisters: new Dictionary<string, int> { [context.Name] = 1 });
            EmitBranchCall(call with { Module = module }, location);
            EmitOwnedRecordHeap(3, 1);
            EmitWrappingPair(tag, 0);
            owner.EmitFrameReturn(0);
            Mark(miss);
            EmitLoggedStateFallback(fallback);

            return true;
        }

        private bool TryEmitProjectedResourceExit(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Guard: null, Patterns: [AliasPattern plain],
                    Body: Expr.Call { Arguments: [Expr.Variable sent] } shortcut
                },
                {
                    Guard: null, Patterns: [var pattern],
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Call { Arguments: [Expr.Variable outer, Expr.Variable inner] } detach,
                            Expr.Call { Arguments: [Expr.Variable removed] } close,
                            Expr.Call { Arguments: [Expr.Variable carried] } tail
                        ]
                    }
                }
            ] || !TryReadPatternAlias(plain, out var simple, out var input) || IsWildcard(simple)
                || input is not Erlang.Pattern.Tuple tuple || !ReadOnlyField(tuple, out int index, out var tag)
                || tuple.Items[index] is not Erlang.Pattern.Literal { Value: Atom absent }
                || ReadEventRecord(pattern) is not { Alias: { } state } record
                || !tag.Equals(record.Tag) || tuple.Items.Count != record.Count
                || !record.Fields.TryGetValue(outer.Name, out int source) || source == index
                || !record.Fields.TryGetValue(inner.Name, out int handle) || handle != index
                || sent.Name != simple.Name || removed.Name != inner.Name || carried.Name != state.Name
                || !TryResolveOrdinaryCallTarget(shortcut, out var direct)
                || !TryResolveOrdinaryCallTarget(detach, out var first)
                || !TryResolveOrdinaryCallTarget(close, out var second)
                || !TryResolveOrdinaryCallTarget(tail, out var final))
            {
                return false;
            }

            int work = Label();
            owner.EmitRecordTest(
                failure,
                XRegisterTag,
                0,
                tag,
                record.Count
            );
            owner.EmitTuplePart(0, index, 1);
            owner.EmitAtomTest(1, absent.Name, work);
            EmitRegisterTailTarget(shortcut with { Module = direct }, 1, location);
            Mark(work);
            EmitBranchFrame(2, 0);
            owner.EmitTuplePart(0, source, 0);
            var at = EmitBranchCall(detach with { Module = first }, location);
            ReloadOutgoingY(0, 0);
            EmitRangeTrim(1, 1);
            at = EmitBranchCall(close with { Module = second }, at);
            ReloadOutgoingY(0, 0);
            EmitPreparedFrameTail(new EntryCall(
                tail,
                final,
                [],
                []
            ), at, 1);

            return true;
        }
    }
}
