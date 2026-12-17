using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private void EmitColumnCases(Dictionary<Atom, Action> cases, int input, int failure)
        {
            var sorted = cases.OrderByDescending(item => item.Key, Comparer<Atom>.Create(CompareAtoms))
                .Select(item => (item.Key, Emit: item.Value, Target: Label())).ToArray();
            owner.EmitMembershipSelect(input, failure, sorted.Reverse().Select(item => ((Term)item.Key, item.Target)));
            foreach (var arm in sorted)
            {
                Mark(arm.Target);
                arm.Emit();
            }
        }

        private Action? ReadUnaryColumn(Erlang.Pattern pattern, Expr body, int failure)
        {
            if (pattern is Erlang.Pattern.Variable value && !IsWildcard(value)
                && ReadColumnList(body, 1, 1) is { } single && MatchesVariables(single.Values, value))
            {
                return () =>
                {
                    EmitOwnedRecordHeap(ConsHeapWords, 3);
                    EmitBranchCons(() => owner.Operand(XRegisterTag, 2), null, 1);
                    owner.EmitConstant(single.Prefix[0], 0);
                    EmitPreparedTail(single.Call, location);
                };
            }
            if (pattern is not Erlang.Pattern.Tuple tuple || tuple.Items.Count is < 2 or > 3
                || tuple.Items.Any(item => item is not Erlang.Pattern.Variable) || ReadColumnList(body, 1, tuple.Items.Count) is not { } column)
            {
                return null;
            }
            var bindings = tuple.Items.Cast<Erlang.Pattern.Variable>().ToArray();
            if (!DistinctBindings(bindings) || !MatchesVariables(column.Values, bindings))
            {
                return null;
            }

            return () =>
            {
                int count = bindings.Length;
                owner.EmitTupleCheck(2, count, failure);
                EmitOwnedRecordHeap(ConsHeapWords * count, 3);
                for (int i = 0; i < count; ++i)
                {
                    owner.EmitTuplePart(2, i, i);
                }
                int? tail = null;
                for (int i = count - 1; i >= 0; --i)
                {
                    int target = Math.Max(1, i);
                    EmitBranchCons(() => owner.Operand(XRegisterTag, i), tail, target);
                    tail = target;
                }
                owner.EmitConstant(column.Prefix[0], 0);
                EmitPreparedTail(column.Call, location);
            };
        }

        private Action? ReadBinaryColumn(
            Erlang.Pattern pattern,
            Erlang.Pattern.Variable context,
            Expr body,
            int failure
        )
        {
            if (pattern is MapPattern { Fields: [{ Key: Expr.Literal { Value: Atom key }, Value: Erlang.Pattern.Variable field }] }
                && !IsWildcard(field) && IndependentVariables([context], field)
                && body is Expr.List { Items: [var first, Expr.Call convert], Tail: null }
                && MatchesVariables(convert.Arguments, field) && TryResolveOrdinaryCallTarget(convert, out _)
                && TryFoldSourceConstant(first, out var header))
            {
                return () =>
                {
                    EmitCheckedMapRead(
                        3,
                        key,
                        2,
                        failure
                    );
                    EmitFrameAllocation(3, 0);
                    owner.MoveToX0(XRegisterTag, 2);
                    EmitBranchCall(convert, location);
                    EmitOwnedRecordHeap(2 * ConsHeapWords, 1);
                    EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 0);
                    EmitBranchCons(() => owner.LiteralOperand(header), 0, 0);
                    owner.EmitFrameReturn(0);
                };
            }
            if (pattern is not Erlang.Pattern.Variable input || !IndependentVariables([input, context]))
            {
                return null;
            }
            if (TryFoldSourceConstant(body, out var literal))
            {
                return () => owner.EmitLiteralReturn(literal);
            }
            if (!DistinctBindings(input, context))
            {
                return null;
            }
            if (body is Expr.Call call && MatchesVariables(call.Arguments, input, context) && TryResolveOrdinaryCallTarget(call, out _))
            {
                return () =>
                {
                    owner.MoveToX0(XRegisterTag, 3);
                    EmitPreparedTail(call, location);
                };
            }
            if (ReadColumnList(body, 1, 2) is not { } plan || !MatchesVariables(plan.Values, input, context))
            {
                return null;
            }

            return () =>
            {
                EmitOwnedRecordHeap(2 * ConsHeapWords, 4);
                EmitBranchCons(() => owner.Operand(XRegisterTag, 1), null, 0);
                EmitBranchCons(() => owner.Operand(XRegisterTag, 3), 0, 1);
                owner.EmitConstant(plan.Prefix[0], 0);
                EmitPreparedTail(plan.Call, location);
            };
        }

        private bool TryEmitVariantColumns(FunctionDefinition function, int failure)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || function.Arity is not (1 or 2) || function.Clauses.Count < 2)
            {
                return false;
            }
            var pairs = new Dictionary<Atom, Action>();
            var scalars = new Dictionary<Atom, Action>();
            bool projected = false;
            foreach (var row in function.Clauses)
            {
                if (row.Guard is not null)
                {
                    return false;
                }
                if (row.Patterns is [Erlang.Pattern.Literal { Value: Atom name }, Erlang.Pattern.Variable]
                    && TryFoldSourceConstant(row.Body, out var value) && scalars.TryAdd(name, () => owner.EmitLiteralReturn(value)))
                {
                    continue;
                }
                if (row.Patterns[0] is not Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom tag }, var item] })
                {
                    return false;
                }
                var action = row.Patterns.Count == 1 ? ReadUnaryColumn(item, row.Body, failure)
                    : row.Patterns[1] is Erlang.Pattern.Variable context ? ReadBinaryColumn(
                        item,
                        context,
                        row.Body,
                        failure
                    ) : null;
                if (action is null || !pairs.TryAdd(tag, action))
                {
                    return false;
                }
                projected |= item is Erlang.Pattern.Tuple or MapPattern;
            }
            if (!projected || pairs.Count < 2 || scalars.Count == 1)
            {
                return false;
            }

            var flow = new CursorFlow();
            var other = new CursorBlock { Incoming = true };
            // Allocate the scalar fallback after all constructor arms.
            var ordered = pairs.OrderByDescending(item => item.Key, Comparer<Atom>.Create(CompareAtoms))
                .Select(item => (item.Key, Block: new CursorBlock(item.Value) { Incoming = true })).ToArray();
            int input = function.Arity;
            flow.Place(new CursorBlock(() =>
            {
                owner.Op(IsTuple, LabelTag, scalars.Count == 0 ? failure : other.Label);
                owner.Operand(XRegisterTag, 0);
                owner.Op(TestArity, LabelTag, failure);
                owner.Operand(XRegisterTag, 0);
                owner.Operand(BeamWire.UnsignedTag, 2);
                owner.EmitTuplePart(0, 0, input);
                owner.EmitTuplePart(0, 1, input + 1);
                owner.EmitMembershipSelect(input, failure, ordered.Reverse().Select(item => ((Term)item.Key, item.Block.Label)));
            }));
            foreach (var arm in ordered)
            {
                flow.Place(arm.Block);
            }
            if (scalars.Count > 0)
            {
                other.Emit = () => EmitColumnCases(scalars, 0, failure);
                flow.Place(other);
            }

            return flow.Write(this);
        }

        private bool TryEmitDeferredColumnCall(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || function.Clauses is not [
                { Guard: null, Patterns: [var ignore, var discriminator, var unused], Body: var terminal },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable first, Erlang.Pattern.Variable second, var source],
                    Body: Expr.Sequence
                    {
                        Items: [Expr.Call effect, Expr.Call
                        {
                            Arguments: [
                            Expr.Call { Arguments: [Expr.Variable argument, Expr.Variable selected] } convert]
                        } consume]
                    }
                }]
                || ReadEventRecord(discriminator) is not { Alias: null } filter
                || !IndependentVariables([ignore, unused]) || new[] { ignore, unused }.OfType<Erlang.Pattern.Variable>()
                    .Any(variable => filter.Fields.ContainsKey(variable.Name))
                || !TryFoldSourceConstant(terminal, out var constant) || !DistinctBindings(first, second)
                || ReadEventRecord(source) is not { Alias: null } shape || !shape.Fields.TryGetValue(selected.Name, out int index)
                || shape.Fields.ContainsKey(first.Name) || shape.Fields.ContainsKey(second.Name) || !MatchesVariables(effect.Arguments, first)
                || argument.Name != second.Name || new[] { effect, convert, consume }.Any(call => !TryResolveOrdinaryCallTarget(call, out _))
                || !HasDominatingRecordInput(
                    function,
                    2,
                    shape.Tag.Name,
                    shape.Count
                ))
            {
                return false;
            }
            int next = Label();
            owner.EmitRecordTest(
                next,
                XRegisterTag,
                1,
                filter.Tag,
                filter.Count
            );
            owner.EmitLiteralReturn(constant);
            Mark(next);
            EmitFrameAllocation(3, 2);
            SaveOutgoingX(2, 0);
            SaveOutgoingX(1, 1);
            var at = EmitBranchCall(effect, location);
            owner.EmitTuplePart(
                0,
                index,
                1,
                YRegisterTag
            );
            ReloadOutgoingY(1, 0);
            EmitRangeTrim(2, 0);
            at = EmitBranchCall(convert, at);
            EmitRetiredBranch(consume, 0, at);

            return true;
        }
    }
}
