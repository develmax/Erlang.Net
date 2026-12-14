using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record TaggedMapVector(
            Atom TypeKey,
            Atom RowsKey,
            Atom Type,
            Atom? Variant,
            Erlang.Pattern.Variable? Alternative,
            Erlang.Pattern.Variable? Source,
            Erlang.Pattern.Variable? Head,
            Atom[] Tags,
            Erlang.Pattern.Variable[] Values
        );

        private static TaggedMapVector? ReadTaggedMapVector(Clause clause)
        {
            if (clause is not { Guard: null, Patterns: [var input, _] })
                return null;

            Erlang.Pattern.Variable? source = null;
            if (input is AliasPattern alias)
            {
                if (!TryReadPatternAlias(alias, out var bound, out input) || IsWildcard(bound))
                    return null;

                source = bound;
            }

            if (input is not MapPattern
                {
                    Fields: [
                    {
                        Key: Expr.Literal { Value: Atom typeKey }, Value: Erlang.Pattern.Tuple
                        {
                            Items: [
                        Erlang.Pattern.Literal { Value: Atom tag }, var variant]
                        }
                    },
                    { Key: Expr.Literal { Value: Atom rowsKey }, Value: Erlang.Pattern.List { Tail: null, Items.Count: >= 2 } rows }]
                }
                || typeKey.Equals(rowsKey) || rows.Items.Count + 4 >= FirstReservedXRegister
                || variant is not (Erlang.Pattern.Literal { Value: Atom } or Erlang.Pattern.Variable))
                return null;

            var names = new HashSet<string>(StringComparer.Ordinal);
            if (source is not null)
                names.Add(source.Name);

            if (variant is Erlang.Pattern.Variable kind && !IsWildcard(kind) && !names.Add(kind.Name))
                return null;

            var tags = new List<Atom>();
            var fields = new List<Erlang.Pattern.Variable>();
            Erlang.Pattern.Variable? first = null;
            foreach (var item in rows.Items)
            {
                var cell = item;
                if (item is AliasPattern binding)
                {
                    if (tags.Count != 0 || !TryReadPatternAlias(binding, out var saved, out cell) || IsWildcard(saved)
                        || !names.Add(saved.Name))
                        return null;

                    first = saved;
                }

                if (cell is not Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom header }, Erlang.Pattern.Variable field] }
                    || IsWildcard(field) && first is null || !IsWildcard(field) && !names.Add(field.Name))
                    return null;

                tags.Add(header);
                fields.Add(field);
            }

            return new(
                typeKey,
                rowsKey,
                tag,
                (variant as Erlang.Pattern.Literal)?.Value as Atom,
                variant as Erlang.Pattern.Variable,
                source,
                first,
                tags.ToArray(),
                fields.ToArray()
            );
        }

        private static bool SameVectorKeys(TaggedMapVector left, TaggedMapVector right) =>
            left.TypeKey.Equals(right.TypeKey) && left.RowsKey.Equals(right.RowsKey) && left.Type.Equals(right.Type);

        private void EmitVectorHead(TaggedMapVector vector, int failure)
        {
            EmitMapTypeTest(0, failure);
            EmitKnownMapFields(
                XRegisterTag,
                0,
                failure,
                (vector.RowsKey, XRegisterTag, 3),
                (vector.TypeKey, XRegisterTag, 2)
            );
            EmitDetailRecordTest(
                2,
                2,
                vector.Type,
                failure
            );
            owner.EmitTuplePart(2, 1, 2);
        }

        // Keep the original spine live in X3 if another variant can still
        // match. Either variant requires a cons, so that failure is shared.
        private void EmitVectorCells(
            TaggedMapVector vector,
            int firstFailure,
            int restFailure,
            bool retain
        )
        {
            int tail = 3;
            foreach (var (tag, i) in vector.Tags.Select((tag, i) => (tag, i)))
            {
                int pair = i == 0 ? 2 : i + (retain ? 4 : 3);
                owner.EmitNonemptyList(tail, i == 0 ? firstFailure : restFailure);
                owner.EmitListParts(
                    tail,
                    XRegisterTag,
                    pair,
                    XRegisterTag,
                    retain ? 4 : 3
                );
                tail = retain ? 4 : 3;
                EmitDetailRecordTest(
                    pair,
                    2,
                    tag,
                    restFailure
                );
            }

            owner.EmitNilTest(XRegisterTag, tail, restFailure);
        }

        private bool TryEmitMapVectorRewrite(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input, Erlang.Pattern.Literal key],
                    Body: Expr.Variable original
                }, _, _, ..] || IsWildcard(input) || input.Name != original.Name)
                return false;

            var rows = new SortedDictionary<Atom, (TaggedMapVector Vector, Expr.Call[] Actions, Term[] Keys)>(MapKeyOrder);
            TaggedMapVector? root = null;
            foreach (var arm in function.Clauses.Skip(1))
            {
                if (ReadTaggedMapVector(arm) is not { Source: { } source, Head: { } saved, Variant: { } variant } vector
                    || root is not null && !SameVectorKeys(root, vector)
                    || arm.Patterns[1] is not Erlang.Pattern.Variable arg || !DistinctBindings(source, saved, arg)
                    || vector.Values.Any(field => field.Name == arg.Name) || arm.Body is not Expr.Map
                    {
                        Base: Expr.Variable map,
                        Fields: [
                        {
                            Exact: false, Key: Expr.Literal name, Value: Expr.List
                            {
                                Tail: null, Items: [
                            Expr.Variable keep, ..]
                            } values
                        }]
                    }
                    || !vector.RowsKey.Equals(name.Value) || source.Name != map.Name || keep.Name != saved.Name
                    || values.Items.Count != vector.Tags.Length)
                    return false;

                root ??= vector;
                var actions = new List<Expr.Call>();
                var keys = new List<Term>();
                for (int i = 1; i < values.Items.Count; i++)
                {
                    if (values.Items[i] is not Expr.Tuple { Items: [Expr.Literal marker, Expr.Call transform] }
                        || IsWildcard(vector.Values[i]) || !MatchesVariables(transform.Arguments, vector.Values[i], arg)
                        || !TryResolveOrdinaryCallTarget(transform, out _))
                        return false;

                    actions.Add(transform);
                    keys.Add(marker.Value);
                }

                if (!rows.TryAdd(variant, (vector, actions.ToArray(), keys.ToArray())))
                    return false;
            }

            if (root is null)
                return false;

            int handle = Label();
            owner.Op(ExactEqualTest, LabelTag, handle);
            owner.Operand(XRegisterTag, 1);
            owner.LiteralOperand(key.Value);
            owner.instructions.WriteByte(Return);
            Mark(handle);
            EmitVectorHead(root, failure);
            var labels = rows.Select(row => (row.Key, row.Value, Target: Label())).ToArray();
            EmitLiteralBranches(2, failure, labels.Select(row => ((Term)row.Key, row.Target)).ToArray());
            foreach (var row in labels.Reverse())
            {
                Mark(row.Target);
                EmitVectorCells(
                    row.Value.Vector,
                    failure,
                    failure,
                    false
                );
                EmitVectorRewrite(row.Value.Vector.RowsKey, row.Value.Actions, row.Value.Keys);
            }

            return true;
        }

        private void EmitVectorRewrite(Atom key, Expr.Call[] transforms, Term[] headers)
        {
            int count = transforms.Length;
            int frame = count == 1 ? 2 : count + 2;
            EmitFrameAllocation(count + 4, frame);
            for (int i = 1; i < count; i++)
                SaveOutgoingX(count + 4 - i, i - 1);

            SaveOutgoingX(2, count - 1);
            if (count > 1)
                SaveOutgoingX(1, count);

            SaveOutgoingX(0, frame - 1);
            owner.EmitTuplePart(4, 1, 0);
            var at = EmitBranchCall(transforms[0], location);
            for (int i = 1; i < count; i++)
            {
                int slot = count - 1 - i;
                EmitSavedRecordField(slot, 1, 1);
                if (slot > 0)
                    SaveOutgoingX(0, slot);

                ReloadOutgoingY(count, 2);
                if (slot == 0)
                    SaveOutgoingX(0, count);

                owner.MoveToX0(XRegisterTag, 1);
                owner.MoveRegister(
                    XRegisterTag,
                    2,
                    XRegisterTag,
                    1
                );
                if (slot == 0)
                {
                    frame--;
                    EmitRangeTrim(1, frame);
                }

                at = EmitBranchCall(transforms[i], at);
            }

            EmitOwnedRecordHeap(count * (3 + ConsHeapWords) + ConsHeapWords, 1);
            EmitMatchPair(headers[^1]);
            EmitWindowSingleton(XRegisterTag, 0, 0);
            for (int i = count - 2; i >= 0; i--)
            {
                owner.EmitTupleHeader(XRegisterTag, 2, 1);
                owner.LiteralOperand(headers[i]);
                owner.Operand(YRegisterTag, i == count - 2 ? count - 1 : count - 3 - i);
                EmitDigitCons(XRegisterTag, 1);
            }

            EmitDigitCons(YRegisterTag, count == 1 ? 0 : count - 2);
            EmitMapInstruction(
                false,
                0,
                frame - 1,
                1,
                1,
                sourceTag: YRegisterTag
            );
            owner.LiteralOperand(key);
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(frame);
        }
    }
}
