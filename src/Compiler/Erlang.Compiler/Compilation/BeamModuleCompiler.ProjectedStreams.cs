using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitDeferredProductTable(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Guard: null, Patterns: [], Body: Expr.Sequence
                    {
                        Items: [
                            .., Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable name,
                            Value: Expr.List
                            {
                                Tail: null, Items: [Expr.Tuple { Items: [var heading, Expr.List { Tail: null } entries] }]
                            }
                        },
                            Expr.Tuple { Items: [.., Expr.Variable reference] } result
                        ]
                    } sequence
                }
            ] || IsWildcard(name) || name.Name != reference.Name || entries.Items.Count < 2)
            {
                return false;
            }

            var constants = new Dictionary<string, Term>(StringComparer.Ordinal);
            foreach (var element in sequence.Items.SkipLast(2))
            {
                if (element is not Expr.Match { Pattern: Erlang.Pattern.Variable variable, Value: var expression }
                    || IsWildcard(variable) || variable.Name == name.Name
                    || !AttributeLiteral.TryNormalizeConstant(expression, out var value, constants)
                    || !constants.TryAdd(variable.Name, value))
                {
                    return false;
                }
            }
            if (!AttributeLiteral.TryNormalizeConstant(heading, out var header, constants))
            {
                return false;
            }
            var values = new List<Term>();
            foreach (var field in result.Items.SkipLast(1))
            {
                if (!AttributeLiteral.TryNormalizeConstant(field, out var literal, constants))
                {
                    return false;
                }
                values.Add(literal);
            }
            var rows = new List<(Term Key, SavedConstructorEffect Action)>();
            foreach (var element in entries.Items)
            {
                if (element is not Expr.Tuple { Items: [var key, var source] }
                    || !AttributeLiteral.TryNormalizeConstant(key, out var label, constants)
                    || ReadSavedConstructorEffect(source, [], constants) is not { } action)
                {
                    return false;
                }
                rows.Add((label, action));
            }

            int frame = rows.Count - 1;
            EmitBranchFrame(0, frame);
            var at = location;
            for (int i = 0; i < rows.Count; i++)
            {
                at = EmitSavedConstructorEffect(rows[i].Action, at);
                if (i != frame)
                {
                    SaveOutgoingX(0, frame - 1 - i);
                }
            }

            // Evaluate the effects in order. The constructors are pure and
            // consume their inputs in reverse order at a single heap check.
            EmitOwnedRecordHeap((rows.Count + 1) * (3 + ConsHeapWords) + result.Items.Count + 1, 1);
            for (int i = frame; i >= 0; i--)
            {
                int temporary = i == frame ? 0 : 1;
                owner.EmitTupleHeader(XRegisterTag, 2, temporary);
                owner.LiteralOperand(rows[i].Key);
                owner.Operand(i == frame ? XRegisterTag : YRegisterTag, i == frame ? 0 : frame - i - 1);
                EmitBranchCons(() => owner.Operand(XRegisterTag, temporary), i == frame ? null : 0, 0);
            }
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(header);
            owner.Operand(XRegisterTag, 0);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 0);
            owner.EmitTupleHeader(XRegisterTag, result.Items.Count);
            foreach (var literal in values)
            {
                owner.LiteralOperand(literal);
            }
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(frame);

            return true;
        }

        private static (Expr[] Terms, Expr.Binary[] Links) ReadAppendSpine(Expr value)
        {
            var terms = new List<Expr>();
            var links = new List<Expr.Binary>();
            while (value is Expr.Binary { Operator: ErlangOperators.Append } append)
            {
                terms.Add(append.Left);
                links.Add(append);
                value = append.Right;
            }
            terms.Add(value);

            return (terms.ToArray(), links.ToArray());
        }

        private void EmitSavedProjectionPair(
            int? slot,
            int tupleSlot,
            int field,
            int argumentSlot,
            bool last,
            bool direct
        )
        {
            if (direct)
            {
                owner.EmitTuplePart(0, field, 1);
            }
            else
            {
                EmitSavedRecordField(tupleSlot, field, 1);
            }
            if (slot.HasValue && !last)
            {
                SaveOutgoingX(0, slot.Value);
            }
            ReloadOutgoingY(argumentSlot, 2);
            if (slot.HasValue && last)
            {
                SaveOutgoingX(0, slot.Value);
            }
            owner.MoveToX0(XRegisterTag, 1);
            owner.MoveRegister(
                XRegisterTag,
                2,
                XRegisterTag,
                1
            );
        }

        private bool TryEmitProjectedAppendRows(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Tuple immediate], Body: Expr.Literal skipped
                },
                {
                    Guard: null, Patterns: [var pattern], Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable common,
                            Value: Expr.Call { Arguments: [Expr.Variable input, ..] } seed
                        },
                            Expr.Match
                        {
                            Pattern: Erlang.Pattern.Tuple tuple,
                            Value: Expr.Call { Arguments.Count: 0 } source
                        },
                            Expr.Call { Arguments: [Expr.Variable destination, var sequence] } consumer,
                            Expr.Call { Arguments: [Expr.Variable parent] } finish
                        ]
                    }
                }
            ] || !ReadOnlyField(immediate, out int tested, out var tag)
                || immediate.Items[tested] is not Erlang.Pattern.Literal { Value: Atom marker }
                || ReadEventRecord(pattern) is not { Alias: null } state || !state.Tag.Equals(tag)
                || state.Count != immediate.Items.Count || !state.Fields.TryGetValue(input.Name, out int field)
                || field != tested || !state.Fields.TryGetValue(destination.Name, out int target)
                || !state.Fields.TryGetValue(parent.Name, out int outer) || IsWildcard(common)
                || state.Fields.ContainsKey(common.Name) || tuple.Items.Count < 4
                || !IndependentVariables(tuple.Items, common)
                || tuple.Items.Cast<Erlang.Pattern.Variable>().Any(v => IsWildcard(v) || state.Fields.ContainsKey(v.Name))
                || !HasFixedTupleCallResult(source, tuple.Items.Count)
                || !TryResolveOrdinaryCallTarget(seed, out var producer)
                || !TryResolveOrdinaryCallTarget(source, out var supply)
                || !TryResolveOrdinaryCallTarget(consumer, out var consume)
                || !TryResolveOrdinaryCallTarget(finish, out var final))
            {
                return false;
            }

            var constants = new List<(int, Term)>();
            foreach (var arg in seed.Arguments.Skip(1))
            {
                if (!TryFoldSourceConstant(arg, out var literal))
                {
                    return false;
                }
                constants.Add((constants.Count + 1, literal));
            }

            var (terms, links) = ReadAppendSpine(sequence);
            int count = tuple.Items.Count;
            if (terms.Length != count)
            {
                return false;
            }
            var projections = new List<Expr.Call>();
            for (int i = 0; i < count; i++)
            {
                if (terms[i] is not Expr.Call call
                    || !MatchesVariables(call.Arguments, (Erlang.Pattern.Variable)tuple.Items[i], common)
                    || !TryResolveOrdinaryCallTarget(call, out var module))
                {
                    return false;
                }
                projections.Add(call with { Module = module });
            }

            int work = Label();
            if (!HasProvenRecordInput(
                function,
                0,
                tag.Name,
                state.Count
            ))
            {
                owner.EmitRecordTest(
                    failure,
                    XRegisterTag,
                    0,
                    tag,
                    state.Count
                );
            }

            owner.EmitTuplePart(0, tested, 1);
            owner.EmitAtomTest(1, marker.Name, work);
            owner.EmitLiteralReturn(skipped.Value);
            Mark(work);
            EmitFrameAllocation(2, count + 1);
            EmitFrameInitialization(0, count);
            SaveOutgoingX(0, count);
            owner.EmitOrderedTailMoves([(0, 1)], constants);
            var at = EmitBranchCall(seed with { Module = producer }, location);
            SaveOutgoingX(0, count - 1);
            at = EmitBranchCall(source with { Module = supply }, at);
            for (int i = 0; i < count; i++)
            {
                bool last = i == count - 1;
                int slot = last ? count - 1 : count - 2 - i;
                EmitSavedProjectionPair(
                    slot,
                    count - 2,
                    i,
                    count - 1,
                    last,
                    i == 0
                );
                if (last)
                {
                    owner.MoveRegister(
                        YRegisterTag,
                        0,
                        YRegisterTag,
                        count - 2
                    );
                    EmitRangeTrim(1, count);
                }
                at = EmitBranchCall(projections[i], at);
            }

            for (int i = count - 2; i >= 0; i--)
            {
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    1
                );
                if (i >= count - 3)
                {
                    ReloadOutgoingY(i, 0);
                    owner.EmitSlotKills([i]);
                }
                else
                {
                    ReloadOutgoingY(0, 0);
                    EmitRangeTrim(i == 0 ? 3 : 1, i == 0 ? 1 : i + 3);
                }
                owner.EmitArithmeticLine(links[i].SourceLine, ref at);
                EmitAppend();
            }
            EmitSavedRecordField(0, target, 1);
            owner.Op(Swap, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            at = EmitBranchCall(consumer with { Module = consume }, at);
            EmitSavedRecordField(0, outer, 0);
            EmitPreparedFrameTail(new EntryCall(
                finish,
                final,
                [],
                []
            ), at, 1);

            return true;
        }
    }
}
