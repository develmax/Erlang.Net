using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitExplodedTail(FunctionDefinition function, int failure)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null
                || function.IsInlineFailure || owner.IsDeclaredNative((function.Name, function.Arity))
                || function.Arity == 0 || function.Arity >= FirstReservedXRegister || function.Clauses.Count != 2)
            {
                return false;
            }

            return TryEmitConsTupleForward(function, failure) || TryEmitAliasTupleForward(function, failure)
                || TryEmitIteratedTupleForward(function, failure);
        }

        // Unique destinations and sources allow the normal move/swap scheduler
        // to process both pure cycles and chains ending in dead inputs.
        private static List<(int Destination, int Source)>? ReadProjectionMoves(
            IReadOnlyList<Expr> arguments,
            Dictionary<string, int> positions
        )
        {
            var moves = new List<(int Destination, int Source)>();
            var used = new HashSet<int>();
            for (int i = 0; i < arguments.Count; i++)
            {
                if (arguments[i] is not Expr.Variable argument || !positions.TryGetValue(argument.Name, out int source)
                    || !used.Add(source))
                    return null;

                if (source != i)
                    moves.Add((i, source));
            }

            return moves;
        }

        private bool TryEmitConsTupleForward(FunctionDefinition function, int failure)
        {
            int count = function.Arity;
            if (function.Clauses is not
                [
                { Guard: null, Body: Expr.Call call } row,
                { Guard: null, Body: Expr.Tuple { Items: [Expr.Literal status, Expr.Variable output] } } other
                ] || !TryResolveOrdinaryCallTarget(call, out _))
                return false;

            int cursor = Array.FindIndex(row.Patterns.ToArray(), p => p is Erlang.Pattern.List);
            if (cursor < 0 || row.Patterns[cursor] is not Erlang.Pattern.List
                {
                    Items: [Erlang.Pattern.Tuple tuple], Tail: Erlang.Pattern.Variable tail
                }
                || tuple.Items.Count < 2 || call.Arguments.Count != count + tuple.Items.Count
                || call.Arguments.Count >= FirstReservedXRegister || !IsEmptyListPattern(other.Patterns[cursor])
                || !IndependentVariables(other.Patterns.Where((_, i) => cursor != i))
                || output.Name == VariableScopeNames.Wildcard)
                return false;

            int result = Array.FindIndex(other.Patterns.ToArray(), p => p is Erlang.Pattern.Variable v && v.Name == output.Name);
            if (result < 0)
                return false;

            var positions = new Dictionary<string, int>(StringComparer.Ordinal);
            for (int i = 0; i < count; i++)
            {
                if (i != cursor && (row.Patterns[i] is not Erlang.Pattern.Variable v || IsWildcard(v) || !positions.TryAdd(v.Name, i)))
                    return false;
            }

            if (IsWildcard(tail) || !positions.TryAdd(tail.Name, count + 1))
                return false;

            // The list register expires at get_list. Reuse it for the first field;
            // the tuple itself expires at the last get_tuple_element.
            var registers = new int[tuple.Items.Count];
            for (int i = 0; i < tuple.Items.Count; i++)
            {
                registers[i] = i == 0 ? cursor : i == tuple.Items.Count - 1 ? count : count + 1 + i;
                if (tuple.Items[i] is not Erlang.Pattern.Variable v || IsWildcard(v) || !positions.TryAdd(v.Name, registers[i]))
                    return false;
            }

            if (ReadProjectionMoves(call.Arguments, positions) is not { } moves)
                return false;

            int empty = Label();
            EmitProjectList(
                cursor,
                count,
                count + 1,
                empty
            );
            EmitTupleArityGuard(count, tuple.Items.Count, failure);
            for (int i = 0; i < registers.Length; i++)
                owner.EmitTuplePart(count, i, registers[i]);

            owner.EmitOrderedTailMoves(moves, []);
            EmitPreparedTail(call, location);
            Mark(empty);
            EmitProjectionTest(IsNil, cursor, failure);
            EmitOwnedRecordHeap(3, result + 1);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(status.Value);
            owner.Operand(XRegisterTag, result);
            owner.instructions.WriteByte(BeamEmissionFormat.Return);

            return true;
        }

        private bool TryEmitAliasTupleForward(FunctionDefinition function, int failure)
        {
            if (function.Arity != 1 || function.Clauses is not
                [
                {
                    Guard: null,
                    Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable first, Erlang.Pattern.Variable input, var check] }],
                    Body: Expr.Call
                    {
                        Arguments: [Expr.Variable passed, Expr.Variable saved,
                                Expr.Call { Arguments: [Expr.Variable parameter, var option, var initial] } transform, var suffix]
                    } forward
                },
                {
                    Guard: null,
                    Patterns: [Erlang.Pattern.Tuple
                    {
                        Items: [var next, Erlang.Pattern.Variable retained, Erlang.Pattern.Tuple
                        { Items: [Erlang.Pattern.Tuple inner, ..] } outer]
                    }],
                    Body: Expr.Call alternate
                }
                ]
                || ReadEventRecord(check) is not { Alias: { } alias, Fields.Count: 0 } left
                || ReadEventRecord(next) is not { Alias: { } other, Fields.Count: 0 } right
                || !DistinctBindings(first, input, alias) || !DistinctBindings(retained, other)
                || first.Name != passed.Name || saved.Name != alias.Name || parameter.Name != input.Name
                || !TryFoldSourceConstant(option, out var a) || !TryFoldSourceConstant(initial, out var b)
                || !TryFoldSourceConstant(suffix, out var last)
                || !TryResolveOrdinaryCallTarget(transform, out _) || !TryResolveOrdinaryCallTarget(forward, out _)
                || !TryResolveOrdinaryCallTarget(alternate, out _)
                || inner.Items.Count < 2 || outer.Items.Count < 2 || alternate.Arguments.Count >= FirstReservedXRegister)
                return false;

            var positions = new Dictionary<string, int>(StringComparer.Ordinal) { [other.Name] = 1, [retained.Name] = 2 };
            var projections = new List<(int Source, int Index, int Destination)>();
            int free = 5;
            var live = inner.Items.Select((p, i) => (p, i)).Where(pair => !IsWildcard(pair.p)).ToArray();
            if (live.Length < 2)
                return false;

            for (int i = 0; i < live.Length; i++)
            {
                int target = i == 0 ? 0 : i == live.Length - 1 ? 4 : free++;
                if (live[i].p is not Erlang.Pattern.Variable v || !positions.TryAdd(v.Name, target))
                    return false;

                projections.Add((4, live[i].i, target));
            }

            for (int i = 1; i < outer.Items.Count; i++)
            {
                int target = i == outer.Items.Count - 1 ? 3 : free++;
                if (outer.Items[i] is not Erlang.Pattern.Variable v || IsWildcard(v) || !positions.TryAdd(v.Name, target))
                    return false;

                projections.Add((3, i, target));
            }

            if (alternate.Arguments.Count != positions.Count || ReadProjectionMoves(alternate.Arguments, positions) is not { } moves)
                return false;

            int retry = Label();
            EmitTupleArityGuard(0, 3, failure);
            for (int i = 0; i < 3; i++)
                owner.EmitTuplePart(0, i, i + 1);

            EmitDetailRecordTest(
                3,
                left.Count,
                left.Tag,
                retry
            );
            EmitFrameAllocation(4, 2);
            SaveOutgoingX(1, 0);
            SaveOutgoingX(3, 1);
            owner.EmitOrderedTailMoves([(0, 2)], [(1, a), (2, b)]);
            var at = EmitBranchCall(transform, location);
            owner.EmitOrderedTailMoves([(2, 0)], [(3, last)], [(0, 0), (1, 1)]);
            EmitBranchTail(forward, 2, at);
            Mark(retry);
            EmitDetailRecordTest(
                1,
                right.Count,
                right.Tag,
                failure
            );
            EmitTupleArityGuard(3, outer.Items.Count, failure);
            owner.EmitTuplePart(3, 0, 4);
            EmitTupleArityGuard(4, inner.Items.Count, failure);
            foreach (var (source, field, target) in projections)
                owner.EmitTuplePart(source, field, target);

            owner.EmitOrderedTailMoves(moves, []);
            EmitPreparedTail(alternate, location);

            return true;
        }

        private bool TryEmitIteratedTupleForward(FunctionDefinition function, int failure)
        {
            int n = function.Arity;
            if (function.Clauses is not
                [
                { Guard: null, Body: Expr.Call finish } empty,
                {
                    Guard: null, Body: Expr.Case
                    {
                        Value: Expr.Call { Arguments: [Expr.Variable item, Expr.List { Tail: null, Items.Count: > 0 } list] } attempt,
                        Clauses: [var shortRow, var longRow, { Guard: null, Patterns: [Erlang.Pattern.Variable error], Body: Expr.Call retry }]
                    }
                } row
                ]
                || !TryResolveOrdinaryCallTarget(finish, out _) || !TryResolveOrdinaryCallTarget(attempt, out _)
                || !TryResolveOrdinaryCallTarget(retry, out _) || retry.Arguments.Count != n || IsWildcard(error)
                || retry.Arguments[^1] is not Expr.List { Items: [Expr.Variable head], Tail: Expr.Variable previous }
                || head.Name != error.Name)
                return false;

            int cursor = Array.FindIndex(row.Patterns.ToArray(), p => p is Erlang.Pattern.List);
            if (cursor < 0 || row.Patterns[cursor] is not Erlang.Pattern.List
                {
                    Items: [Erlang.Pattern.Variable current], Tail: Erlang.Pattern.Variable remaining
                }
                || !IsEmptyListPattern(empty.Patterns[cursor]) || item.Name != current.Name || !DistinctBindings(current, remaining))
                return false;

            var original = new Dictionary<string, int>(StringComparer.Ordinal);
            var terminal = new Dictionary<string, int>(StringComparer.Ordinal);
            var saved = new Dictionary<string, int>(StringComparer.Ordinal) { [remaining.Name] = 0, [current.Name] = 1 };
            var stores = new List<(int Register, int Slot)>();
            for (int i = n - 1; i >= 0; i--)
            {
                if (i == cursor)
                    continue;

                int slot = saved.Count;
                if (row.Patterns[i] is not Erlang.Pattern.Variable v || IsWildcard(v)
                    || !saved.TryAdd(v.Name, slot) || !original.TryAdd(v.Name, i)
                    || empty.Patterns[i] is not Erlang.Pattern.Variable e || !IsWildcard(e) && !terminal.TryAdd(e.Name, i))
                    return false;

                stores.Add((i, slot));
            }

            if (saved.ContainsKey(error.Name) || !saved.TryGetValue(previous.Name, out int chain)
                || ReadProjectionMoves(finish.Arguments, terminal) is not { } finalMoves)
                return false;

            var moves = new List<(int Destination, int Source)>();
            for (int i = 0; i < n - 1; i++)
            {
                if (retry.Arguments[i] is not Expr.Variable argument || !saved.TryGetValue(argument.Name, out int slot))
                    return false;

                moves.Add((i, slot));
            }

            var cons = new List<(int Tag, int Source, int Destination)>();
            for (int i = list.Items.Count - 1; i >= 0; i--)
            {
                if (list.Items[i] is not Expr.Variable element || !saved.TryGetValue(element.Name, out int slot))
                    return false;

                int destination = i == 0 ? 1 : 0;
                if (original.TryGetValue(element.Name, out int source) && (source != 0 || cons.Count == 0))
                    cons.Add((XRegisterTag, source, destination));
                else
                    cons.Add((YRegisterTag, slot, destination));
            }

            var shortArm = ReadIteratedResult(shortRow, saved, false);
            var longArm = ReadIteratedResult(longRow, saved, true);
            if (shortArm is null || longArm is null)
                return false;

            int extended = Label();
            int simple = Label();
            int missed = Label();
            int end = Label();
            EmitProjectionTest(IsNonemptyList, cursor, end);
            EmitFrameAllocation(n, saved.Count, 2 * cons.Count);
            foreach (var (register, slot) in stores)
                SaveOutgoingX(register, slot);

            owner.Op(GetList, XRegisterTag, cursor);
            owner.Operand(YRegisterTag, 1);
            owner.Operand(YRegisterTag, 0);
            for (int i = 0; i < cons.Count; i++)
            {
                var (tag, source, destination) = cons[i];
                EmitFormatCons(
                    tag,
                    source,
                    i == 0 ? null : XRegisterTag,
                    0,
                    destination
                );
            }

            owner.MoveRegister(
                YRegisterTag,
                1,
                XRegisterTag,
                0
            );
            var at = EmitBranchCall(attempt, location);
            owner.EmitTupleArityDispatch(missed, [(2, simple), (3, extended)]);
            Mark(extended);
            longArm(missed);
            Mark(simple);
            shortArm(missed);
            Mark(missed);
            EmitOwnedRecordHeap(2, 1);
            EmitFormatCons(
                XRegisterTag,
                0,
                YRegisterTag,
                chain,
                n - 1
            );
            owner.EmitOrderedTailMoves([], [], moves);
            EmitBranchTail(retry, saved.Count, at);
            Mark(end);
            EmitProjectionTest(IsNil, cursor, failure);
            owner.EmitOrderedTailMoves(finalMoves, []);
            EmitPreparedTail(finish, location);

            return true;
        }

        // Build a single chain of nested tuples from the innermost term out.
        // The scratch register follows the live projection(s) and is recycled.
        private Action<int>? ReadIteratedResult(Clause row, Dictionary<string, int> saved, bool extended)
        {
            if (row is not
                {
                    Guard: null,
                    Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable field, ..] } pattern],
                    Body: Expr.Tuple outer
                }
                || pattern.Items.Count != (extended ? 3 : 2) || IsWildcard(field) || saved.ContainsKey(field.Name))
                return null;

            string? additional = null;
            if (extended)
            {
                if (pattern.Items[2] is not AliasPattern alias || !TryReadPatternAlias(alias, out var captured, out var shape)
                    || !DistinctBindings(captured, field) || saved.ContainsKey(captured.Name)
                    || shape is not Erlang.Pattern.List { Items: [var h], Tail: Erlang.Pattern.Variable t }
                    || !IsWildcard(h) || !IsWildcard(t))
                    return null;

                additional = captured.Name;
            }

            int live = extended ? 2 : 1;
            int words = 0;
            var builders = new List<Action>();
            if (!Plan(outer, 0))
                return null;

            return failure =>
            {
                owner.EmitTuplePart(0, 0, 1);
                owner.EmitAtomTest(1, tag.Name, failure);
                if (extended)
                {
                    owner.EmitTuplePart(0, 2, 1);
                    EmitProjectionTest(IsNonemptyList, 1, failure);
                }

                EmitOwnedRecordHeap(words, live);
                owner.EmitTuplePart(0, 1, 0);
                foreach (var build in builders)
                    build();

                owner.EmitFrameReturn(saved.Count);
            };

            bool Plan(Expr.Tuple tuple, int destination)
            {
                bool nested = false;
                var fields = new List<Action>();
                foreach (var item in tuple.Items)
                {
                    if (item is Expr.Tuple inner)
                    {
                        if (nested || !Plan(inner, live))
                            return false;

                        nested = true;
                        fields.Add(() => owner.Operand(XRegisterTag, live));
                    }
                    else if (item is Expr.Variable variable)
                    {
                        if (variable.Name == field.Name)
                            fields.Add(() => owner.Operand(XRegisterTag, 0));
                        else if (variable.Name == additional)
                            fields.Add(() => owner.Operand(XRegisterTag, 1));
                        else if (saved.TryGetValue(variable.Name, out int slot))
                            fields.Add(() => owner.Operand(YRegisterTag, slot));
                        else
                            return false;
                    }
                    else if (TryFoldSourceConstant(item, out var constant))
                        fields.Add(() => owner.LiteralOperand(constant));
                    else
                        return false;
                }

                words += fields.Count + 1;
                builders.Add(() =>
                {
                    owner.EmitTupleHeader(XRegisterTag, fields.Count, destination);
                    foreach (var write in fields)
                        write();
                });

                return true;
            }
        }
    }
}
