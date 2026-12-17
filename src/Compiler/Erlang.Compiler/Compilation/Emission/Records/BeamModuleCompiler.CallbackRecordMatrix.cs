using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // Keep the record dispatch independent of how the result is consumed.
        // A straight tail and a cons over the recursive remainder have the
        // same arity, tag and discriminator tests, but different live roots.
        private sealed record RecordListTail(
            Expr.Call? Prepare,
            Expr.Call Target,
            int First,
            int Second,
            int[] Fields
        );

        private sealed class CallbackRecordArm(int width, Atom tag)
        {
            public int Width { get; } = width;
            public Atom Tag { get; } = tag;
            public Atom? Selector { get; set; }
            public int Column { get; set; }
            public int Payload { get; set; }
            public Expr.Call? Transform { get; set; }
            public Expr.Call? Recur { get; set; }
            public RecordListTail? List { get; set; }
            public Term? Literal { get; set; }
            public int Returned { get; set; } = -1;
            public int Entry { get; set; }

            public bool IsDefault => List is null && Transform is null;
        }

        private bool TryEmitCallbackRecordMatrix(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Arity is not (2 or 3) || function.Clauses.Count < 4)
            {
                return false;
            }

            var clauses = function.Clauses;
            Expr.Call? adapt = null;
            Expr.Call? tail = null;
            Expr.Call? whole = null;
            Expr.Call? recur = null;
            bool mapping = clauses[0].Patterns[0] is Erlang.Pattern.List;
            if (mapping)
            {
                if (function.Arity != 2
                    || clauses[^1] is not { Guard: null, Patterns: [var empty, Erlang.Pattern.Variable], Body: var nil }
                    || !IsEmptyListPattern(empty) || !IsNilExpression(nil)
                    || clauses[^2] is not
                    {
                        Guard: null, Patterns: [
                        Erlang.Pattern.List { Items: [Erlang.Pattern.Variable head], Tail: Erlang.Pattern.Variable rest }, Erlang.Pattern.Variable context],
                        Body: Expr.List { Items: [Expr.Call project], Tail: Expr.Call next }
                    }
                    || !DistinctBindings(head, rest, context) || !MatchesVariables(project.Arguments, head, context)
                    || !HasOrdinaryClosedTryTarget(project) || !MatchesVariables(next.Arguments, rest, context)
                    || !HasOrdinaryClosedTryTarget(next) || next.Function != function.Name)
                {
                    return false;
                }

                whole = project;
                recur = next;
            }
            else
            {
                if (clauses[0] is not
                    {
                        Guard: { } guard, Patterns: [Erlang.Pattern.Variable first, Erlang.Pattern.Variable second, ..],
                        Body: Expr.Call { Arguments: [Expr.Variable forwarded, Expr.Call normalize, ..] } call
                    } entry
                    || entry.Patterns.Any(item => item is not Erlang.Pattern.Variable)
                    || !DistinctBindings(entry.Patterns.Cast<Erlang.Pattern.Variable>().ToArray())
                    || first.Name != forwarded.Name || !IsDirectStateBif(guard, AutoImportNames.IsAtom, second.Name)
                    || !MatchesVariables(normalize.Arguments, second) || !HasOrdinaryClosedTryTarget(normalize)
                    || !HasOrdinaryClosedTryTarget(call) || !MatchesVariables(call.Arguments.Skip(2).ToArray(),
                        entry.Patterns.Skip(2).Cast<Erlang.Pattern.Variable>().ToArray()))
                {
                    return false;
                }

                adapt = normalize;
                tail = call;
            }

            var arms = new List<CallbackRecordArm>();
            foreach (var row in mapping ? clauses.SkipLast(2) : clauses.Skip(1))
            {
                if (ReadCallbackRecordArm(row, mapping, function.Name) is not { } arm)
                {
                    return false;
                }

                arms.Add(arm);
            }

            var groups = arms.GroupBy(arm => arm.Width).OrderByDescending(group => group.Key).ToArray();
            if (groups.Length < 2 || !groups.Any(group => group.Any(arm => arm.Selector is not null)))
            {
                return false;
            }

            foreach (var group in groups)
            {
                var first = group.First();
                if (first.Selector is not null)
                {
                    if (group.Count() < 2 || group.Any(arm => arm.Selector is null || arm.Column != first.Column
                            || arm.Tag.Name != first.Tag.Name || arm.Payload != first.Payload)
                        || group.Select(arm => arm.Selector!.Name).Distinct(StringComparer.Ordinal).Count() != group.Count())
                    {
                        return false;
                    }
                }
                else if (group.Any(arm => arm.Selector is not null) || group.Select(arm => arm.Tag.Name).Distinct().Count() != group.Count())
                {
                    return false;
                }
            }

            int failure = owner.nextLabel - 2;
            int entryPoint = mapping ? 0 : Label();
            var labels = new List<(int Width, int Start, CallbackRecordArm[] Paths)>();
            foreach (var group in groups)
            {
                var paths = group.OrderByDescending(arm => arm.Selector ?? arm.Tag, AtomDispatchOrder).ToArray();
                int start = Label();
                if (paths.Length > 1)
                {
                    for (int i = 0; i < paths.Length; i++)
                    {
                        var arm = paths[i];
                        var same = arm.IsDefault ? paths.Take(i).FirstOrDefault(previous => previous.IsDefault
                            && previous.Returned == arm.Returned && previous.Recur?.Function == arm.Recur?.Function
                            && (previous.Literal is null ? arm.Literal is null : arm.Literal is not null
                                && TermOrder.Compare(previous.Literal, arm.Literal, exact: true) == 0)) : null;
                        arm.Entry = same?.Entry ?? Label();
                    }
                }

                labels.Add((group.Key, start, paths));
            }

            int fallback = mapping ? Label() : failure;
            int end = mapping ? Label() : 0;
            int input = mapping ? 2 : 0;
            int scratch = mapping ? 3 : function.Arity;
            if (mapping)
            {
                owner.EmitNonemptyList(0, end);
                owner.EmitListParts(
                    0,
                    XRegisterTag,
                    input,
                    XRegisterTag,
                    0
                );
            }
            else
            {
                owner.Op(IsAtom, LabelTag, entryPoint);
                owner.Operand(XRegisterTag, 1);
                int frame = function.Arity - 1;
                EmitFrameAllocation(function.Arity, frame);
                if (frame > 1)
                {
                    SaveOutgoingX(2, 0);
                }

                SaveOutgoingX(0, frame - 1);
                owner.MoveToX0(XRegisterTag, 1);
                var at = EmitBranchCall(adapt!, location);
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    1
                );
                if (frame > 1)
                {
                    ReloadOutgoingY(0, 2);
                }

                ReloadOutgoingY(frame - 1, 0);
                EmitPreparedFrameTail(new EntryCall(
                    tail!,
                    null,
                    [],
                    []
                ), at, frame);
                Mark(entryPoint);
            }

            owner.EmitTupleArityDispatch(fallback, labels.AsEnumerable().Reverse().Select(path => (path.Width, path.Start)).ToArray(), input);
            foreach (var (_, start, paths) in labels)
            {
                Mark(start);
                var first = paths[0];
                owner.EmitTuplePart(input, 0, scratch);
                if (paths.Length == 1 || first.Selector is not null)
                {
                    owner.EmitAtomTest(scratch, first.Tag.Name, fallback);
                }

                if (first.Selector is not null)
                {
                    owner.EmitTuplePart(input, first.Payload, scratch);
                    owner.EmitTuplePart(input, first.Column, scratch + 1);
                }

                if (paths.Length > 1)
                {
                    EmitAtomMatrixSelection(first.Selector is null ? scratch : scratch + 1, fallback,
                        paths.Reverse().Select(path => (path.Selector ?? path.Tag, path.Entry)));
                }

                foreach (var arm in paths.DistinctBy(path => path.Entry))
                {
                    if (arm.Entry != 0)
                    {
                        Mark(arm.Entry);
                    }

                    if (arm.List is { } pack)
                    {
                        EmitRecordListTail(pack);
                    }
                    else if (arm.Recur is { } next)
                    {
                        if (arm.Transform is { } callback)
                        {
                            EmitMappedRecordCons(
                                callback,
                                next,
                                arm.Payload,
                                arm.Selector is not null
                            );
                        }
                        else
                        {
                            EmitRegisterTailTarget(next, 2);
                        }
                    }
                    else if (arm.Transform is { } transform)
                    {
                        if (arm.Selector is not null)
                        {
                            owner.MoveToX0(XRegisterTag, 1);
                            owner.MoveRegister(
                                XRegisterTag,
                                scratch,
                                XRegisterTag,
                                1
                            );
                        }
                        else
                        {
                            owner.EmitTuplePart(0, arm.Payload, 0);
                            owner.Op(Swap, XRegisterTag, 0);
                            owner.Operand(XRegisterTag, 1);
                        }

                        EmitRegisterTailTarget(transform, 2);
                    }
                    else if (arm.Literal is { } literal)
                    {
                        owner.EmitLiteralReturn(literal);
                    }
                    else
                    {
                        owner.MoveToX0(XRegisterTag, arm.Returned);
                        owner.instructions.WriteByte(Return);
                    }
                }
            }

            if (mapping)
            {
                Mark(fallback);
                EmitMappedRecordCons(
                    whole!,
                    recur!,
                    0,
                    false
                );
                Mark(end);
                owner.EmitNilTest(XRegisterTag, 0, failure);
                owner.instructions.WriteByte(Return);
            }

            return true;
        }

        private CallbackRecordArm? ReadCallbackRecordArm(Clause row, bool mapping, string function)
        {
            if (row.Guard is not null || row.Patterns[1] is not Erlang.Pattern.Variable context
                || row.Patterns.Skip(1).Any(item => item is not Erlang.Pattern.Variable))
            {
                return null;
            }

            var bound = new HashSet<string>(StringComparer.Ordinal);
            foreach (var parameter in row.Patterns.Skip(1).Cast<Erlang.Pattern.Variable>())
            {
                if (!IsWildcard(parameter) && !bound.Add(parameter.Name))
                {
                    return null;
                }
            }

            Pattern source = row.Patterns[0];
            Expr body = row.Body;
            Expr.Call? recurse = null;
            bool skip = false;
            if (mapping)
            {
                if (source is not Erlang.Pattern.List { Items: [var item], Tail: Erlang.Pattern.Variable rest }
                    || !BindOnce(bound, rest) || IsWildcard(context))
                {
                    return null;
                }

                source = item;
                if (body is Expr.List { Items: [var projected], Tail: Expr.Call next })
                {
                    recurse = next;
                    body = projected;
                }
                else if (body is Expr.Call direct)
                {
                    skip = true;
                    recurse = direct;
                }

                if (recurse is null || recurse.Function != function || !MatchesVariables(recurse.Arguments, rest, context)
                    || !HasOrdinaryClosedTryTarget(recurse))
                {
                    return null;
                }
            }

            Erlang.Pattern.Variable? alias = null;
            if (!mapping && source is AliasPattern named)
            {
                if (!TryReadPatternAlias(named, out var input, out source) || !BindOnce(bound, input))
                {
                    return null;
                }

                alias = input;
            }

            if (source is not Erlang.Pattern.Tuple tuple || !HasTupleTag(tuple, out var tag))
            {
                return null;
            }

            var result = new CallbackRecordArm(tuple.Items.Count, tag) { Recur = recurse };
            var fields = new Dictionary<string, int>(StringComparer.Ordinal);
            for (int i = 1; i < tuple.Items.Count; i++)
            {
                var item = tuple.Items[i];
                if (IsEffectWildcard(item))
                {
                    continue;
                }

                if (item is Erlang.Pattern.Variable variable && BindOnce(bound, variable))
                {
                    fields.Add(variable.Name, i);
                }
                else if (item is Erlang.Pattern.Literal { Value: Atom key } && result.Selector is null)
                {
                    result.Selector = key;
                    result.Column = i;
                }
                else
                {
                    return null;
                }
            }

            if (alias is not null)
            {
                if (result.Selector is not null || IsWildcard(context)
                    || ReadRecordListTail(
                        row,
                        alias,
                        context,
                        fields,
                        bound
                    ) is not { } plan)
                {
                    return null;
                }

                result.List = plan;
            }
            else if (!skip && body is Expr.Call { Arguments: [Expr.Variable data, Expr.Variable payload] } transform
                && context.Name == data.Name && !IsWildcard(context) && fields.TryGetValue(payload.Name, out int field)
                && HasOrdinaryClosedTryTarget(transform))
            {
                result.Transform = transform;
                result.Payload = field;
            }
            else if (result.Selector is not null)
            {
                return null;
            }
            else if (!mapping && TryFoldSourceConstant(body, out var literal))
            {
                result.Literal = literal;
            }
            else if (!mapping && body is Expr.Variable returned)
            {
                result.Returned = Array.FindIndex(
                    row.Patterns.ToArray(),
                    pattern => pattern is Erlang.Pattern.Variable parameter && !IsWildcard(parameter) && parameter.Name == returned.Name
                );
                if (result.Returned < 1)
                {
                    return null;
                }
            }
            else if (!skip)
            {
                return null;
            }

            return result;
        }

        private RecordListTail? ReadRecordListTail(
            Clause row,
            Erlang.Pattern.Variable alias,
            Erlang.Pattern.Variable context,
            Dictionary<string, int> fields,
            HashSet<string> bound
        )
        {
            if (row.Body is not Expr.Sequence
                {
                    Items: [
                .., Expr.Match
                    {
                        Pattern: Erlang.Pattern.Variable list, Value: Expr.List
                        {
                            Tail: null, Items: [
                    Expr.Variable first, Expr.Variable second, Expr.Variable third, Expr.Variable whole]
                        }
                    },
                Expr.Call
                    {
                        Arguments: [Expr.Variable a, Expr.Variable b, Expr.Variable c, Expr.Variable argument,
                    Expr.Variable target]
                    } tail]
                } sequence || !BindOnce(bound, list)
                || whole.Name != alias.Name || argument.Name != list.Name || target.Name != context.Name
                || !fields.TryGetValue(second.Name, out int attribute)
                || !fields.TryGetValue(a.Name, out int x) || !fields.TryGetValue(b.Name, out int y)
                || !fields.TryGetValue(c.Name, out int z) || x == y || x == z || y == z
                || !HasOrdinaryClosedTryTarget(tail))
            {
                return null;
            }

            if (row.Patterns.Count == 2 && sequence.Items is [
                Expr.Match
                {
                    Pattern: Erlang.Pattern.Variable computed, Value: Expr.Call
                    {
                        Arguments: [Expr.Variable input, Expr.Variable saved]
                    } prepare
                }, _, _]
                && BindOnce(bound, computed) && computed.Name == first.Name && third.Name == c.Name
                && attribute != z && saved.Name == context.Name && fields.TryGetValue(input.Name, out int projected)
                && HasOrdinaryClosedTryTarget(prepare))
            {
                return new(
                    prepare,
                    tail,
                    projected,
                    attribute,
                    [x, y, z]
                );
            }

            if (row.Patterns is [_, _, Erlang.Pattern.Variable state] && !IsWildcard(state)
                && sequence.Items.Count == 2 && third.Name == state.Name
                && fields.TryGetValue(first.Name, out int direct) && direct != attribute)
            {
                return new(
                    null,
                    tail,
                    direct,
                    attribute,
                    [x, y, z]
                );
            }

            return null;
        }

        private void EmitRecordListTail(RecordListTail plan)
        {
            if (plan.Prepare is { } prepare)
            {
                EmitBranchFrame(2, 0);
                owner.EmitTuplePart(0, plan.First, 0);
                var at = EmitBranchCall(prepare, location);
                EmitOwnedRecordHeap(4 * ConsHeapWords, 1);
                foreach (var (field, register) in new[] { (plan.Second, 1), (plan.Fields[2], 2) }.OrderBy(pair => pair.Item1))
                {
                    EmitSavedRecordField(1, field, register);
                }

                EmitBranchCons(() => owner.Operand(YRegisterTag, 1), null, 3);
                EmitBranchCons(() => owner.Operand(XRegisterTag, 2), 3, 3);
                EmitBranchCons(() => owner.Operand(XRegisterTag, 1), 3, 1);
                EmitBranchCons(() => owner.Operand(XRegisterTag, 0), 1, 3);
                EmitSavedRecordField(1, plan.Fields[0], 0);
                EmitSavedRecordField(1, plan.Fields[1], 1);
                ReloadOutgoingY(0, 4);
                EmitPreparedFrameTail(new EntryCall(
                    plan.Target,
                    null,
                    [],
                    []
                ), at, 2);

                return;
            }

            EmitOwnedRecordHeap(4 * ConsHeapWords, 3);
            owner.EmitTuplePart(0, Math.Min(plan.First, plan.Second), 3);
            owner.EmitTuplePart(0, Math.Max(plan.First, plan.Second), 4);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 5);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 2), 5, 2);
            EmitBranchCons(() => owner.Operand(XRegisterTag, plan.First < plan.Second ? 4 : 3), 2, 2);
            EmitBranchCons(() => owner.Operand(XRegisterTag, plan.First < plan.Second ? 3 : 4), 2, 3);
            // The last projection consumes the original record. The list is
            // already in X3, leaving X2, X4 and finally X0 for the other fields.
            int[] registers = [2, 4, 0];
            int[] order = plan.Fields.Order().ToArray();
            var moves = new List<(int Destination, int Source)> { (4, 1) };
            for (int i = 0; i < order.Length; i++)
            {
                owner.EmitTuplePart(0, order[i], registers[i]);
                int destination = Array.IndexOf(plan.Fields, order[i]);
                if (registers[i] != destination)
                {
                    moves.Add((destination, registers[i]));
                }
            }

            owner.EmitOrderedTailMoves(moves, []);
            EmitRegisterTailTarget(plan.Target, 5);
        }

        private void EmitMappedRecordCons(
            Expr.Call call,
            Expr.Call next,
            int field,
            bool projected
        )
        {
            EmitFrameAllocation(projected ? 4 : 3, 2);
            SaveOutgoingX(0, 0);
            SaveOutgoingX(1, 1);
            if (projected)
            {
                owner.MoveToX0(XRegisterTag, 1);
                owner.MoveRegister(
                    XRegisterTag,
                    3,
                    XRegisterTag,
                    1
                );
            }
            else if (field != 0)
            {
                owner.EmitTuplePart(2, field, 1);
                ReloadOutgoingY(1, 0);
            }
            else
            {
                owner.MoveToX0(XRegisterTag, 2);
            }

            var at = EmitBranchCall(call, location);
            ReloadOutgoingY(0, 2);
            ReloadOutgoingY(1, 1);
            SaveOutgoingX(0, 1);
            EmitRangeTrim(1, 1);
            owner.MoveToX0(XRegisterTag, 2);
            EmitBranchCall(next, at);
            EmitOwnedRecordHeap(ConsHeapWords, 1);
            EmitBranchCons(() => owner.Operand(YRegisterTag, 0), 0, 0);
            owner.EmitFrameReturn(1);
        }
    }
}
