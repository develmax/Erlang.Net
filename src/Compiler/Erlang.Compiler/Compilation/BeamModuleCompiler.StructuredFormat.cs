using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitStructuredFormat(FunctionDefinition function, int failure)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null
                || function.IsInlineFailure || owner.IsDeclaredNative((function.Name, function.Arity)))
            {
                return false;
            }

            return function.Arity switch
            {
                2 => TryEmitInterleavedFormat(function),
                3 => TryEmitGuardedProductFormat(function, failure),
                4 => TryEmitNestedEventChoice(function),
                5 => TryEmitSelectedCollectors(function, failure),
                _ => false
            };
        }

        private sealed record ProductFormat(
            Atom? Tag,
            int Left,
            int Right,
            int[] Items,
            Expr.Call[] Calls,
            Expr.Call Target,
            Term Prefix,
            bool Remote
        );

        private ProductFormat? ReadProductFormat(Clause row)
        {
            if (row is not
                {
                    Patterns: [Erlang.Pattern.Variable title, var product, Erlang.Pattern.Variable endpoint],
                    Body: Expr.Call { Arguments: [var prefix, Expr.List { Tail: null } list] } render
                } || IsWildcard(title) || !TryResolveOrdinaryCallTarget(render, out _)
                || !TryFoldSourceConstant(prefix, out var constant))
            {
                return null;
            }

            Atom? tag = null;
            if (product is Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom marker }, var nested] })
            {
                tag = marker;
                product = nested;
            }

            if (product is not Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Tuple left, Erlang.Pattern.Tuple right] }
                || left.Items.Count < 2 || right.Items.Count < 2 || left.Items.Count + right.Items.Count + 3 >= FirstReservedXRegister
                || left.Items.Concat(right.Items).Any(item => item is not Erlang.Pattern.Variable)
                || list.Items is not [Expr.Variable first, ..] || first.Name != title.Name)
            {
                return null;
            }

            var fields = left.Items.Concat(right.Items).Cast<Erlang.Pattern.Variable>().ToArray();
            bool remote = row.Guard is not null;
            if (!DistinctBindings([title, .. fields]) || !IsWildcard(endpoint) && !DistinctBindings([title, endpoint, .. fields])
                || list.Items.Count != fields.Length + 1 + (remote ? 1 : 0))
            {
                return null;
            }

            if (remote && (row.Guard is not Expr.Binary
                {
                    Operator: ErlangOperators.NumericNotEqual or ErlangOperators.ExactNotEqual,
                    Left: var tested, Right: Expr.Call { Function: AutoImportNames.Node, Arguments: [] } local
                }
                || IsWildcard(endpoint) || !owner.ResolvesErlangBif(local)
                || !IsUnaryEntryTest(tested, AutoImportNames.Node, endpoint)
                || !IsUnaryEntryTest(list.Items[^1], AutoImportNames.Node, endpoint)))
            {
                return null;
            }

            var calls = new List<Expr.Call>();
            var items = new List<int>();
            for (int index = 0; index < fields.Length; index++)
            {
                Expr expression = list.Items[index + 1];
                if (expression is Expr.Call { Arguments: [var argument] } call)
                {
                    if (!TryResolveOrdinaryCallTarget(call, out _))
                    {
                        return null;
                    }

                    calls.Add(call);
                    expression = argument;
                }

                if (expression is not Expr.Variable source)
                {
                    return null;
                }

                int position = Array.FindIndex(fields, field => field.Name == source.Name);
                if (position < 0 || items.Contains(position)
                    || index < left.Items.Count && position >= left.Items.Count
                    || index >= left.Items.Count && position != index
                    || position >= left.Items.Count && list.Items[index + 1] is not Expr.Call)
                {
                    return null;
                }

                items.Add(position);
            }

            if (calls.Count != right.Items.Count + 1)
            {
                return null;
            }

            return new(
                tag,
                left.Items.Count,
                right.Items.Count,
                items.ToArray(),
                calls.ToArray(),
                render,
                constant,
                remote
            );
        }

        private bool TryEmitGuardedProductFormat(FunctionDefinition function, int failure)
        {
            if (function.Clauses.Count != 4 || function.Clauses.Select(ReadProductFormat).ToArray() is not [
                { Tag: { } key, Remote: true } tagged, { Tag: { } repeated, Remote: false } plainTagged,
                { Tag: null, Remote: true } raw, { Tag: null, Remote: false } plainRaw]
                || !key.Equals(repeated) || tagged.Left != plainTagged.Left || tagged.Right != plainTagged.Right
                || raw.Left != plainRaw.Left || raw.Right != plainRaw.Right)
            {
                return false;
            }

            int ordinary = Label();
            int named = Label();
            int local = Label();
            EmitTupleArityGuard(1, 2, failure);
            owner.EmitTuplePart(1, 0, 3);
            owner.EmitTuplePart(1, 1, 4);
            EmitProjectionTest(IsTuple, 3, named);
            owner.Op(TestArity, LabelTag, failure);
            owner.Operand(XRegisterTag, 3);
            owner.Operand(BeamWire.UnsignedTag, raw.Left);
            EmitTupleArityGuard(4, raw.Right, failure);
            EmitAlternatives(raw, plainRaw, ordinary);
            Mark(named);
            owner.EmitAtomTest(3, key.Name, failure);
            EmitTupleArityGuard(4, 2, failure);
            owner.EmitTuplePart(4, 0, 3);
            EmitTupleArityGuard(3, tagged.Left, failure);
            owner.EmitTuplePart(4, 1, 4);
            EmitTupleArityGuard(4, tagged.Right, failure);
            EmitAlternatives(tagged, plainTagged, local);

            return true;

            void EmitAlternatives(ProductFormat remote, ProductFormat plain, int fallback)
            {
                int count = remote.Left + remote.Right;
                var registers = new int[count];
                int live = 5;
                for (int index = 0; index < count; index++)
                {
                    bool left = index < remote.Left;
                    int carrier = left ? 3 : 4;
                    int field = left ? index : index - remote.Left;
                    bool last = index + 1 == (left ? remote.Left : count);
                    registers[index] = last ? carrier : index == 0 ? 1 : live++;
                    owner.EmitTuplePart(carrier, field, registers[index]);
                }

                EmitUnaryGuardInstruction(AutoImportNames.Node, fallback);
                owner.Operand(XRegisterTag, 2);
                owner.Operand(XRegisterTag, live);
                owner.Op(BifZero, BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, AutoImportNames.Node, 0));
                owner.Operand(XRegisterTag, live + 1);
                owner.Op(ExactNotEqualTest, LabelTag, fallback);
                owner.EmitTypedRegister(live, AtomTypeBits);
                owner.EmitTypedRegister(live + 1, AtomTypeBits);
                EmitProductFormat(remote, registers, live);
                Mark(fallback);
                EmitProductFormat(plain, registers, live);
            }
        }

        private const int IdentifierPortTypeBit = 1 << 9;

        private void EmitProductFormat(ProductFormat plan, int[] registers, int live)
        {
            var arguments = (Expr.List)plan.Target.Arguments[1];
            int first = plan.Items[Enumerable.Range(0, plan.Left).Single(index =>
                arguments.Items[index + 1] is Expr.Call call && ReferenceEquals(call, plan.Calls[0]))];
            var sources = new Dictionary<int, int>();
            var saved = plan.Items.Skip(plan.Left).Concat(plan.Items.Take(plan.Left).Where(field => field != first).Reverse()).ToArray();
            int slots = registers.Length + (plan.Remote ? 1 : 0);
            EmitFrameAllocation(live, slots);
            for (int index = 0; index < saved.Length; index++)
            {
                SaveOutgoingX(registers[saved[index]], index);
                sources.Add(saved[index], index);
            }

            int endpoint = saved.Length;
            if (plan.Remote)
            {
                SaveOutgoingX(2, endpoint);
            }

            SaveOutgoingX(0, slots - 1);
            owner.MoveToX0(XRegisterTag, registers[first]);
            var at = EmitBranchCall(plan.Calls[0], location);
            // Each next call consumes a saved argument and leaves its slot free
            // for the previous result. Only the last result remains in X0.
            int result = first;
            for (int index = 0; index < plan.Right; index++)
            {
                owner.Op(Swap, YRegisterTag, index);
                owner.Operand(XRegisterTag, 0);
                sources[result] = index;
                result = saved[index];
                at = EmitBranchCall(plan.Calls[index + 1], at);
            }

            EmitOwnedRecordHeap(2 * arguments.Items.Count, 1);
            if (plan.Remote)
            {
                EmitUnaryGuardInstruction(AutoImportNames.Node, 0);
                owner.EmitTypedRegister(endpoint, PidTypeBits | IdentifierPortTypeBit | ReferenceTypeBits, registerTag: YRegisterTag);
                owner.Operand(XRegisterTag, 1);
                EmitFormatCons(
                    XRegisterTag,
                    1,
                    null,
                    0,
                    1
                );
            }

            EmitFormatCons(
                XRegisterTag,
                0,
                plan.Remote ? XRegisterTag : null,
                1,
                0
            );
            foreach (int field in plan.Items.SkipLast(1).Reverse())
            {
                EmitFormatCons(
                    YRegisterTag,
                    sources[field],
                    XRegisterTag,
                    0,
                    0
                );
            }

            EmitFormatCons(
                YRegisterTag,
                slots - 1,
                XRegisterTag,
                0,
                1
            );
            owner.EmitConstant(plan.Prefix, 0);
            EmitBranchTail(plan.Target, slots, at);
        }

        private bool TryEmitNestedEventChoice(FunctionDefinition function)
        {
            if (function.Clauses.Count < 3 || function.Clauses[^1] is not { Guard: null, Body: Expr.Literal fallback } other
                || !HasUnconditionalParameters(other))
            {
                return false;
            }

            var routes = new Dictionary<Atom, (Expr.Call Test, Atom Flag, Expr.Call Project, Expr.Call Consume)>();
            Term? ignored = null;
            foreach (Clause row in function.Clauses.SkipLast(1))
            {
                if (row is not
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Variable first, Erlang.Pattern.Variable second,
                            Erlang.Pattern.Variable filter, Erlang.Pattern.Tuple
                        {
                            Items: [Erlang.Pattern.Variable stamp, Erlang.Pattern.Tuple
                            {
                                Items: [Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable unused,
                                        Erlang.Pattern.Tuple
                                {
                                    Items: [Erlang.Pattern.Variable source, Erlang.Pattern.Variable kind, Erlang.Pattern.Variable data]
                                }]
                            }]
                        }],
                        Body: Expr.Case
                        {
                            Value: Expr.Call test, Clauses: [
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom flag }],
                                Body: Expr.Sequence
                                {
                                    Items: [
                                        Expr.Match { Pattern: Erlang.Pattern.Variable bound, Value: Expr.Call project },
                                        Expr.Call consume]
                                }
                            },
                            { Guard: null, Patterns: [var rest], Body: Expr.Literal skip }]
                        }
                    }
                    || !DistinctBindings(
                        first,
                        second,
                        filter,
                        stamp,
                        source,
                        kind,
                        data,
                        bound
                    )
                    || !IsWildcard(unused) && !DistinctBindings(
                        first,
                        second,
                        filter,
                        stamp,
                        source,
                        kind,
                        data,
                        bound,
                        unused
                    )
                    || !IsWildcard(rest) || !MatchesVariables(test.Arguments, filter, kind)
                    || !MatchesVariables(
                        project.Arguments,
                        kind,
                        stamp,
                        source
                    )
                    || !MatchesVariables(
                        consume.Arguments,
                        first,
                        second,
                        bound,
                        kind,
                        data
                    )
                    || !TryResolveOrdinaryCallTarget(test, out _) || !TryResolveOrdinaryCallTarget(project, out _)
                    || !TryResolveOrdinaryCallTarget(consume, out _) || ignored is not null && !ignored.Equals(skip.Value)
                    || !routes.TryAdd(tag, (test, flag, project, consume)))
                {
                    return false;
                }

                ignored = skip.Value;
            }

            var branches = routes.OrderByDescending(item => item.Key,
                Comparer<Atom>.Create((a, b) => TermOrder.Compare(a, b, exact: true)))
                .Select(item => (item.Key, item.Value, Label: Label())).ToArray();
            int rejected = Label();
            int bad = Label();
            EmitTupleArityGuard(3, 2, bad);
            owner.EmitTuplePart(3, 1, 4);
            EmitTupleArityGuard(4, 3, bad);
            owner.EmitTuplePart(3, 0, 3);
            owner.EmitTuplePart(4, 0, 5);
            owner.EmitTuplePart(4, 2, 4);
            EmitLiteralBranches(5, bad, branches.Select(item => ((Term)item.Key, item.Label)).ToArray());
            foreach (var (_, route, label) in branches)
            {
                Mark(label);
                EmitTupleArityGuard(4, 3, bad);
                EmitFrameAllocation(5, 5);
                SaveOutgoingX(4, 1);
                SaveOutgoingX(3, 2);
                SaveOutgoingX(1, 3);
                SaveOutgoingX(0, 4);
                SaveRequestField(4, 1, 0);
                ReloadOutgoingY(0, 1);
                owner.MoveToX0(XRegisterTag, 2);
                var at = EmitBranchCall(route.Test, location);
                owner.EmitAtomTest(0, route.Flag.Name, rejected);
                owner.EmitTuplePart(
                    1,
                    0,
                    2,
                    YRegisterTag
                );
                ReloadOutgoingY(2, 1);
                owner.MoveRegister(
                    YRegisterTag,
                    0,
                    YRegisterTag,
                    2
                );
                EmitRangeTrim(1, 4);
                ReloadOutgoingY(1, 0);
                at = EmitBranchCall(route.Project, at);
                owner.EmitTuplePart(
                    0,
                    2,
                    4,
                    YRegisterTag
                );
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    2
                );
                ReloadOutgoingY(1, 3);
                ReloadOutgoingY(2, 1);
                ReloadOutgoingY(3, 0);
                EmitBranchTail(route.Consume, 4, at);
            }

            Mark(rejected);
            owner.EmitConstant(ignored!, 0);
            owner.EmitFrameReturn(5);
            Mark(bad);
            owner.EmitLiteralReturn(fallback.Value);

            return true;
        }

        private sealed record SelectedCollector(
            Atom Tag,
            Expr.Call[] Reads,
            Expr.Call Query,
            Expr.Call? Depth,
            Expr.Call? Pair,
            Expr.Call Render,
            Expr.Call Consume
        );

        private bool HasDirectPairResult(Expr.Call call) =>
            call is { Module: null, DynamicRemote: false }
            && localFunctions.TryGetValue((call.Function, call.Arguments.Count), out var function)
            && !owner.IsDeclaredNative((function.Name, function.Arity)) && !function.IsInlineFailure
            && function.Clauses.All(row => (row.Body is Expr.Sequence sequence ? sequence.Items[^1] : row.Body)
                is Expr.Tuple { Items.Count: 2 });

        private SelectedCollector? ReadSelectedCollector(Clause row)
        {
            if (row is not
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable a, Erlang.Pattern.Variable b, Erlang.Pattern.Variable c,
                        Erlang.Pattern.Literal { Value: Atom key }, Erlang.Pattern.Variable input],
                    Body: Expr.Sequence
                    {
                        Items: [.., Expr.Match { Pattern: Erlang.Pattern.Variable result, Value: Expr.Call render }, Expr.Call consume]
                    } block
                }
                || !DistinctBindings(
                    a,
                    b,
                    c,
                    input,
                    result
                ) || !MatchesVariables(
                    consume.Arguments,
                    a,
                    b,
                    c,
                    result
                )
                || !TryResolveOrdinaryCallTarget(render, out _) || !TryResolveOrdinaryCallTarget(consume, out _)
                || block.Items is not [.., Expr.Match { Pattern: Erlang.Pattern.Variable bound, Value: Expr.Call query },
                    Expr.Match stage, _, _]
                || !MatchesVariables(query.Arguments, b) || !TryResolveOrdinaryCallTarget(query, out _))
            {
                return null;
            }

            var names = new List<Erlang.Pattern.Variable> { a, b, c, input, result, bound };
            if (block.Items.Count == 4 && stage is
                {
                    Pattern: Erlang.Pattern.Variable depth, Value: Expr.Call { Arguments: [] } fetch
                } && TryResolveOrdinaryCallTarget(fetch, out _) && DistinctBindings([.. names, depth])
                && MatchesVariables(
                    render.Arguments,
                    input,
                    bound,
                    depth
                ))
            {
                return new(
                    key,
                    [],
                    query,
                    fetch,
                    null,
                    render,
                    consume
                );
            }

            if (block.Items.Count < 7 || stage is not
                {
                    Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable first, Erlang.Pattern.Variable second] },
                    Value: Expr.Call { Arguments: [Expr.List { Tail: null } fields, Expr.Variable setting] } pair
                }
                || bound.Name != setting.Name || !HasDirectPairResult(pair) || !TryResolveOrdinaryCallTarget(pair, out _)
                || !MatchesVariables(render.Arguments, first, second) || fields.Items.Count != block.Items.Count - 4)
            {
                return null;
            }

            var reads = new List<Expr.Call>();
            var ordered = new List<Erlang.Pattern.Variable>();
            foreach (var item in block.Items.SkipLast(4))
            {
                if (item is not Expr.Match
                    {
                        Pattern: Erlang.Pattern.Variable value, Value: Expr.Call
                        {
                            Arguments: [Expr.Literal, Expr.Variable source]
                        } get
                    }
                    || !TryResolveOrdinaryCallTarget(get, out _) || source.Name != input.Name)
                {
                    return null;
                }

                reads.Add(get);
                ordered.Add(value);
            }

            return DistinctBindings([.. names, first, second, .. ordered]) && MatchesVariables(fields.Items, ordered.ToArray())
                ? new(
                    key,
                    reads.ToArray(),
                    query,
                    null,
                    pair,
                    render,
                    consume
                ) : null;
        }

        private bool TryEmitSelectedCollectors(FunctionDefinition function, int failure)
        {
            if (function.Clauses.Count < 2)
            {
                return false;
            }

            var plans = new Dictionary<Atom, SelectedCollector>();
            foreach (var row in function.Clauses)
            {
                if (ReadSelectedCollector(row) is not { } plan || !plans.TryAdd(plan.Tag, plan))
                {
                    return false;
                }
            }

            var branches = plans.OrderByDescending(pair => pair.Key,
                Comparer<Atom>.Create((a, b) => TermOrder.Compare(a, b, exact: true)))
                .Select(pair => (Plan: pair.Value, Label: Label())).ToArray();
            EmitLiteralBranches(3, failure, branches.Select(item => ((Term)item.Plan.Tag, item.Label)).ToArray());
            foreach (var (plan, label) in branches)
            {
                Mark(label);
                int count = plan.Reads.Length;
                int drop = Math.Max(2, count);
                int source = drop - 1;
                EmitFrameAllocation(5, drop + 3);
                EmitFrameInitialization(0, source);
                SaveOutgoingX(4, source);
                for (int index = 2; index >= 0; index--)
                {
                    SaveOutgoingX(index, drop + 2 - index);
                }

                var at = location;
                if (plan.Depth is { } depth)
                {
                    owner.MoveToX0(XRegisterTag, 1);
                    at = EmitBranchCall(plan.Query, at);
                    SaveOutgoingX(0, 0);
                    at = EmitBranchCall(depth, at);
                    ReloadOutgoingY(0, 1);
                    owner.MoveRegister(
                        XRegisterTag,
                        0,
                        XRegisterTag,
                        2
                    );
                    ReloadOutgoingY(1, 0);
                    EmitRangeTrim(drop, 3);
                }
                else
                {
                    var saved = new int[count];
                    for (int index = 0; index < count; index++)
                    {
                        if (index == 0)
                        {
                            owner.MoveRegister(
                                XRegisterTag,
                                4,
                                XRegisterTag,
                                1
                            );
                        }
                        else if (index == count - 1)
                        {
                            // Last read consumes the carrier before spilling
                            // the previous result into the carrier's slot.
                            ReloadOutgoingY(source, 1);
                            SaveOutgoingX(0, source);
                            saved[index - 1] = source;
                        }
                        else
                        {
                            saved[index - 1] = source - index;
                            SaveOutgoingX(0, saved[index - 1]);
                            ReloadOutgoingY(source, 1);
                        }

                        owner.EmitConstant(((Expr.Literal)plan.Reads[index].Arguments[0]).Value, 0);
                        at = EmitBranchCall(plan.Reads[index], at);
                    }

                    SaveOutgoingX(0, 0);
                    ReloadOutgoingY(drop + 1, 0);
                    at = EmitBranchCall(plan.Query, at);
                    EmitOwnedRecordHeap(2 * count, 1);
                    for (int index = count - 1; index >= 0; index--)
                    {
                        EmitFormatCons(
                            YRegisterTag,
                            saved[index],
                            index == count - 1 ? null : XRegisterTag,
                            1,
                            1
                        );
                    }

                    owner.Op(Swap, XRegisterTag, 0);
                    owner.Operand(XRegisterTag, 1);
                    EmitRangeTrim(drop, 3);
                    at = EmitBranchCall(plan.Pair!, at);
                    owner.EmitTuplePart(0, 0, 1);
                    owner.EmitTuplePart(0, 1, 0);
                    owner.Op(Swap, XRegisterTag, 0);
                    owner.Operand(XRegisterTag, 1);
                }

                at = EmitBranchCall(plan.Render, at);
                ReloadOutgoingY(0, 2);
                ReloadOutgoingY(1, 1);
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    3
                );
                ReloadOutgoingY(2, 0);
                EmitBranchTail(plan.Consume, 3, at);
            }

            return true;
        }

        private bool TryEmitInterleavedFormat(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input, Erlang.Pattern.Variable mode],
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match
                        {
                            Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable token, Erlang.Pattern.Variable suffix] },
                            Value: Expr.Call { Arguments: [Expr.Variable source, Expr.Call { Arguments: [] } request] } choose
                        },
                            Expr.Match
                        {
                            Pattern: Erlang.Pattern.List { Tail: null } pattern, Value: Expr.Variable list
                        } match,
                            Expr.Match { Pattern: Erlang.Pattern.Variable assembled, Value: var chain },
                            Expr.Tuple { Items: [var format, Expr.Variable result] }]
                    }
                }]
                || source.Name != mode.Name || list.Name != input.Name || result.Name != assembled.Name
                || !HasDirectPairResult(choose) || !TryResolveOrdinaryCallTarget(choose, out _)
                || !TryResolveOrdinaryCallTarget(request, out _) || pattern.Items.Count < 3
                || pattern.Items.Any(item => item is not Erlang.Pattern.Variable)
                || !DistinctBindings([input, mode, token, suffix, assembled, .. pattern.Items.Cast<Erlang.Pattern.Variable>()])
                || !HasOnlyLocalCalls(function, 2, (_, site) => site.Arguments[0] is Expr.List { Items.Count: > 0, Tail: null }))
            {
                return false;
            }

            int count = pattern.Items.Count;
            var separators = new List<int>();
            for (int index = 0; index < count; index++)
            {
                Expr cell = chain;
                if (index + 1 < count)
                {
                    if (chain is not Expr.Binary { Operator: ErlangOperators.Append } join)
                    {
                        return false;
                    }

                    cell = join.Left;
                    chain = join.Right;
                    separators.Add(join.SourceLine);
                }

                if (cell is not Expr.List { Items: [Expr.Variable head], Tail: Expr.Variable tail }
                    || head.Name != ((Erlang.Pattern.Variable)pattern.Items[index]).Name || tail.Name != suffix.Name)
                {
                    return false;
                }
            }

            var parts = new List<(Term Value, int PrefixLine, int TokenLine)>();
            while (format is Expr.Binary
                {
                    Operator: ErlangOperators.Append, Left: var literal, Right: Expr.Binary
                    {
                        Operator: ErlangOperators.Append, Left: Expr.Variable name, Right: var rest
                    } variable
                } append)
            {
                if (!TryFoldSourceConstant(literal, out var value) || name.Name != token.Name)
                {
                    return false;
                }

                parts.Add((value, append.SourceLine, variable.SourceLine));
                format = rest;
            }

            if (parts.Count == 0 || !TryFoldSourceConstant(format, out var end))
            {
                return false;
            }

            int bad = Label();
            EmitFrameAllocation(2, count + 1);
            EmitFrameInitialization(0, count - 1);
            SaveOutgoingX(1, count - 1);
            SaveOutgoingX(0, count);
            var at = EmitBranchCall(request, location);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            ReloadOutgoingY(count - 1, 0);
            EmitFrameInitialization(count - 1, count);
            at = EmitBranchCall(choose, at);

            // The input is known to have a head. Keep the original value
            // live until every remaining cell and the terminator have matched.
            owner.Op(GetList, YRegisterTag, count);
            owner.Operand(YRegisterTag, count - 1);
            owner.Operand(XRegisterTag, 1);
            SaveOutgoingX(0, count - 2);
            for (int index = 1; index < count; index++)
            {
                int cursor = index == 1 ? 1 : 0;
                EmitProjectionTest(IsNonemptyList, cursor, bad);
                owner.Op(GetList, XRegisterTag, cursor);
                bool last = index + 1 == count;
                owner.Operand(last ? XRegisterTag : YRegisterTag, last ? 1 : count - 2 - index);
                owner.Operand(XRegisterTag, 0);
            }

            owner.Op(IsNil, LabelTag, bad);
            owner.EmitTypedRegister(0, ProperListTypeBits);
            EmitOwnedRecordHeap(2, 2);
            SaveSlotField(count - 2, 1, count);
            EmitFormatCons(
                XRegisterTag,
                1,
                YRegisterTag,
                count,
                1
            );
            ReloadOutgoingY(count, 0);
            owner.EmitArithmeticLine(separators[^1], ref at);
            EmitAppend();

            // [H|T] ++ Rest becomes [H | T ++ Rest]. Consume the saved
            // heads from low slots and trim the newly dead prefix each time.
            for (int index = count - 2; index > 0; index--)
            {
                EmitOwnedRecordHeap(2, 1);
                EmitFormatCons(
                    YRegisterTag,
                    0,
                    XRegisterTag,
                    0,
                    1
                );
                if (index == 1)
                {
                    ReloadOutgoingY(3, 0);
                    EmitFrameInitialization(3, 4);
                }

                EmitRangeTrim(1, index + 2);
                if (index > 1)
                {
                    ReloadOutgoingY(index + 1, 0);
                }

                owner.EmitArithmeticLine(separators[index - 1], ref at);
                EmitAppend();
            }

            EmitOwnedRecordHeap(2, 1);
            EmitFormatCons(
                YRegisterTag,
                1,
                XRegisterTag,
                0,
                2,
                YRegisterTag
            );
            SaveSlotField(0, 0, 1);
            owner.EmitConstant(end, 1);
            EmitRangeTrim(1, 2);
            for (int index = parts.Count - 1; index >= 0; index--)
            {
                if (index + 1 < parts.Count)
                {
                    owner.MoveRegister(
                        XRegisterTag,
                        0,
                        XRegisterTag,
                        1
                    );
                }

                ReloadOutgoingY(0, 0);
                if (index == 0)
                {
                    EmitRangeTrim(1, 1);
                }

                owner.EmitArithmeticLine(parts[index].TokenLine, ref at);
                EmitAppend();
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    1
                );
                owner.EmitConstant(parts[index].Value, 0);
                owner.EmitArithmeticLine(parts[index].PrefixLine, ref at);
                EmitAppend();
            }

            EmitPairedFormatResult(0, 1);
            Mark(bad);
            owner.EmitLine(match.SourceLine == 0 ? CallLocation(choose, location)
                : new BeamSourceLocation(match.PreprocessorFile ?? location.File, match.SourceLine));
            owner.Op(BadMatch, YRegisterTag, count);

            return true;

            void SaveSlotField(int sourceSlot, int field, int destination)
            {
                owner.Op(GetTupleElement, YRegisterTag, sourceSlot);
                owner.Operand(BeamWire.UnsignedTag, field);
                owner.Operand(YRegisterTag, destination);
            }
        }
    }
}
