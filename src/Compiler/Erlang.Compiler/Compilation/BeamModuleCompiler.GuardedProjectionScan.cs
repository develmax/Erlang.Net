using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // BuildRecursiveMapping has two kinds of terminal blocks for a nil-terminated
        // result. A filter, a different base value, a continuation or an extra row
        // must keep the ordinary generator's dispatch instead.
        private static bool HasBoxedMapExit(FunctionDefinition function)
        {
            return function.Clauses switch
            {
                [_,
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable bound], Body: Expr.Variable identity
                }] => DistinctBindings(bound) && identity.Name == bound.Name,
                [_,
                {
                    Guard: null, Patterns: [var nil], Body: Expr.Literal { Value: Nil }
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input],
                    Body: Expr.Call
                    {
                        Module: ErlangModuleNames.Module, Function: AutoImportNames.Error, DynamicRemote: false,
                        Arguments: [Expr.Tuple
                        {
                            Items: [
                            Expr.Literal { Value: Atom { Name: ErlangErrorReasons.BadGenerator } }, Expr.Variable bad]
                        }]
                    }
                }] => IsEmptyListPattern(nil) && DistinctBindings(input) && input.Name == bad.Name,
                _ => false
            };
        }

        private void EmitHeadChoices(List<(Term Value, bool Exact)> comparisons, int pass, int finish)
        {
            for (int i = 0; i < comparisons.Count; i++)
            {
                var (value, exact) = comparisons[i];
                bool last = i + 1 == comparisons.Count;
                byte test = (last, exact) switch
                {
                    (true, true) => ExactEqualTest,
                    (true, false) => NumericEqualTest,
                    (false, true) => ExactNotEqualTest,
                    _ => NumericNotEqualTest
                };
                EmitListHeadTest(test, value, last ? finish : pass);
            }
        }

        private bool TryEmitProjectedTable(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [{ Guard: null } empty, { Guard: null } used]
                || function.Arity is not (3 or 4))
                return false;

            var first = empty.Patterns[^1];
            var last = used.Patterns[^1];
            Erlang.Pattern.Variable? original = null;
            Erlang.Pattern.Variable? current = null;
            if (function.Arity == 4)
            {
                if (first is not AliasPattern leftAlias || !TryReadPatternAlias(leftAlias, out original, out first)
                    || last is not AliasPattern rightAlias || !TryReadPatternAlias(rightAlias, out current, out last))
                    return false;
            }

            if (!ReadSingletonRecordPattern(
                first,
                out var tag,
                out int width,
                out int index,
                out var key
            )
                || key is not Erlang.Pattern.Literal marker
                || !ReadSingletonRecordPattern(
                    last,
                    out var other,
                    out int size,
                    out int field,
                    out var projected
                )
                || tag.Name != other.Name || width != size || index != field || projected is not Erlang.Pattern.Variable table || IsWildcard(table))
                return false;

            if (original is not null && current is not null)
            {
                if (empty.Patterns is not [Erlang.Pattern.Variable a, Erlang.Pattern.Variable b, Erlang.Pattern.Variable c, _]
                    || empty.Body is not Expr.Sequence
                    {
                        Items: [
                        Expr.Match { Pattern: Erlang.Pattern.Variable created, Value: Expr.Call { Arguments: [var name, var options] } build },
                        Expr.Call
                        {
                            Module: null, DynamicRemote: false, Arguments: [Expr.Variable x, Expr.Variable y, Expr.Variable z,
                            Expr.RecordUpdate { Value: Expr.Variable source, Fields: [{ Value: Expr.Variable value }] } write]
                        } next]
                    }
                    || !DistinctBindings(
                        a,
                        b,
                        c,
                        original,
                        created
                    ) || next.Function != function.Name || !entries.ContainsKey((next.Function, 4))
                    || !TryFoldSourceConstant(name, out var id) || !TryFoldSourceConstant(options, out var flags)
                    || !TryResolveOrdinaryCallTarget(build, out _) || a.Name != x.Name || b.Name != y.Name || c.Name != z.Name
                    || write.Name != tag.Name || write.Arity != width || write.Fields[0].Index != index || created.Name != value.Name
                    || original.Name != source.Name || used.Patterns is not [Erlang.Pattern.Variable left, Erlang.Pattern.Variable right,
                        Erlang.Pattern.Variable item, _] || !DistinctBindings(
                            left,
                            right,
                            item,
                            current,
                            table
                        )
                    || used.Body is not Expr.Sequence
                    {
                        Items: [
                        Expr.Call { Arguments: [Expr.Variable target, Expr.Tuple { Items: [Expr.Tuple pair, Expr.Variable payload] }] } insert,
                        Expr.Variable result]
                    }
                    || target.Name != table.Name || !MatchesVariables(pair.Items, left, right) || payload.Name != item.Name
                    || !TryResolveOrdinaryCallTarget(insert, out _) || current.Name != result.Name)
                    return false;

                EmitAccess(3, 4, out int exists);
                EmitFrameAllocation(4, 4);
                for (int i = 3; i >= 0; i--)
                    SaveOutgoingX(i, 3 - i);

                owner.EmitConstant(flags, 1);
                owner.EmitConstant(id, 0);
                EmitBranchCall(build, location);
                EmitOwnedRecordHeap(width + 1, 1);
                EmitStackRecordUpdateTo(
                    width,
                    0,
                    3,
                    width < RecordUpdateArityLimit,
                    (index, XRegisterTag, 0, 0)
                );
                for (int i = 2; i >= 0; i--)
                    ReloadOutgoingY(3 - i, i);

                EmitTerminalCallTail(
                    next,
                    null,
                    true,
                    4
                );
                Mark(exists);
                EmitFrameAllocation(5, 1, 6);
                SaveOutgoingX(3, 0);
                EmitKey(0);
                owner.EmitTupleHeader(XRegisterTag, 2, 1);
                owner.Operand(XRegisterTag, 0);
                owner.Operand(XRegisterTag, 2);
                owner.MoveToX0(XRegisterTag, 4);
                EmitBranchCall(insert, location);
                ReloadOutgoingY(0, 0);
                owner.EmitFrameReturn(1);

                return true;
            }

            if (!IndependentVariables(empty.Patterns.Take(2)) || empty.Body is not Expr.Literal missing
                || used.Patterns is not [Erlang.Pattern.Variable group, Erlang.Pattern.Variable selector, _]
                || !DistinctBindings(group, selector, table)
                || used.Body is not Expr.Case
                {
                    Value: Expr.Call { Arguments: [Expr.Variable map, Expr.Tuple request] } read,
                    Clauses: [
                    { Guard: null, Patterns: [var nil], Body: Expr.Literal absent },
                    {
                        Guard: null, Patterns: [Erlang.Pattern.List
                        {
                            Tail: null, Items: [
                            Erlang.Pattern.Tuple { Items: [var ignored, Erlang.Pattern.Variable answer] }]
                        }], Body: Expr.Variable returned
                    }]
                }
                || !IsEmptyListPattern(nil) || !IndependentVariables(
                    [ignored, answer],
                    group,
                    selector,
                    table
                ) || IsWildcard(answer)
                || map.Name != table.Name || !MatchesVariables(request.Items, group, selector)
                || !TryResolveOrdinaryCallTarget(read, out _) || returned.Name != answer.Name)
                return false;

            EmitAccess(2, 2, out int lookup);
            owner.EmitLiteralReturn(missing.Value);
            Mark(lookup);
            EmitFrameAllocation(3, 0, 3);
            EmitKey(1);
            owner.MoveToX0(XRegisterTag, 2);
            EmitBranchCall(read, location);
            int none = Label();
            int bad = Label();
            owner.EmitNonemptyList(0, none);
            owner.EmitListParts(
                0,
                XRegisterTag,
                1,
                XRegisterTag,
                2
            );
            EmitTupleArityGuard(1, 2, bad);
            owner.EmitNilTest(XRegisterTag, 2, bad);
            owner.EmitTuplePart(1, 1, 0);
            owner.EmitFrameReturn();
            Mark(none);
            owner.EmitNilTest(XRegisterTag, 0, bad);
            owner.EmitConstant(absent.Value, 0);
            owner.EmitFrameReturn();
            Mark(bad);
            EmitCaseEnd(null);

            return true;

            void EmitAccess(int record, int destination, out int alternate)
            {
                alternate = Label();
                owner.EmitRecordTest(
                    failure,
                    XRegisterTag,
                    record,
                    tag,
                    width
                );
                owner.EmitTuplePart(record, index, destination);
                EmitExactInput(destination, marker.Value, alternate);
            }

            void EmitKey(int destination)
            {
                owner.EmitTupleHeader(XRegisterTag, 2, destination);
                owner.Operand(XRegisterTag, 0);
                owner.Operand(XRegisterTag, 1);
            }
        }

        private static Cons? ReadSelectorPrefix(Erlang.Pattern pattern)
        {
            if (pattern is Erlang.Pattern.Literal { Value: Cons value })
                return value;

            if (pattern is not Erlang.Pattern.List { Tail: null } list || list.Items.Any(p => p is not Erlang.Pattern.Literal))
                return null;

            return Cons.From(list.Items.Cast<Erlang.Pattern.Literal>().Select(p => p.Value)) as Cons;
        }

        private bool TryEmitPrefixRecordChoice(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input, Erlang.Pattern.Variable state],
                    Body: Expr.Sequence { Items: [Expr.Match, Expr.Match, Expr.Match, ..] } body
                }]
                || SkipIgnoredLiterals(body) is not Expr.Sequence
                {
                    Items: [
                    Expr.Match { Pattern: Erlang.Pattern.Variable parts, Value: Expr.Call split },
                    Expr.Match { Pattern: Erlang.Pattern.Variable name, Value: Expr.Call last },
                    Expr.Match
                    {
                        Pattern: Erlang.Pattern.Variable full,
                        Value: Expr.Case
                        {
                            Value: Expr.Variable selector, Clauses: [
                            {
                                Guard: null, Patterns: [Erlang.Pattern.List { Items: [var root, var ignored], Tail: { } more }],
                                Body: Expr.Variable direct
                            },
                            {
                                Guard: null, Patterns: [Erlang.Pattern.List { Items: [var prefix, Erlang.Pattern.Variable relative], Tail: null }],
                                Body: Expr.Call { Arguments: [Expr.RecordAccess baseDir, Expr.Variable suffix] } join
                            },
                            {
                                Guard: null, Patterns: [var fallback], Body: Expr.Call
                                {
                                    Arguments: [Expr.RecordAccess defaultDir, Expr.Variable original]
                                } combine
                            }]
                        }
                    },
                    Expr.Match
                    {
                        Pattern: Erlang.Pattern.Variable path, Value: Expr.Call
                        {
                            Arguments: [Expr.RecordAccess search, Expr.Variable key, Expr.Variable candidate]
                        } locate
                    },
                    Expr.Case
                    {
                        Value: Expr.Call { Arguments: [Expr.Variable resolved, var settings] } open, Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable handle] }],
                            Body: Expr.Sequence
                            {
                                Items: [
                                Expr.Match { Pattern: Erlang.Pattern.Variable rest, Value: Expr.Call get },
                                Expr.Match
                                {
                                    Pattern: Erlang.Pattern.Variable next, Value: Expr.Call
                                    {
                                        Arguments: [
                                    Expr.List
                                        {
                                            Items: [Expr.Tuple { Items: [var initial, Expr.Variable selected, Expr.Variable resource] }],
                                            Tail: Expr.Variable tail
                                        }, Expr.Variable current]
                                    } save
                                },
                                Expr.Tuple { Items: [Expr.Literal ok, var data, Expr.Variable updated] }]
                            }
                        },
                        { Guard: null, Patterns: [Erlang.Pattern.Variable error], Body: var rejected }]
                    }]
                }
                || SkipIgnoredLiterals(rejected) is not Expr.Tuple { Items: [Expr.Literal missing, var reason, Expr.Variable retained] }
                || !DistinctBindings(
                    input,
                    state,
                    parts,
                    name,
                    full,
                    path,
                    handle,
                    rest,
                    next
                )
                || !DistinctBindings(
                    input,
                    state,
                    parts,
                    name,
                    relative
                )
                || !IndependentVariables(
                    [error],
                    input,
                    state,
                    parts,
                    name,
                    full,
                    path
                )
                || !IsWildcard(ignored) || !IsWildcard(more) || !IsWildcard(fallback)
                || !MatchesVariables(split.Arguments, input) || !MatchesVariables(last.Arguments, parts)
                || selector.Name != parts.Name || direct.Name != input.Name || relative.Name != suffix.Name || original.Name != input.Name
                || key.Name != name.Name || candidate.Name != full.Name || resolved.Name != path.Name
                || !MatchesVariables(get.Arguments, state) || selected.Name != path.Name || resource.Name != handle.Name
                || rest.Name != tail.Name || state.Name != current.Name || updated.Name != next.Name || retained.Name != state.Name
                || new[] { baseDir, defaultDir, search }.Any(field => field.Value is not Expr.Variable v || v.Name != state.Name)
                || new[] { split, last, join, combine, locate, open, get, save }.Any(call => !TryResolveOrdinaryCallTarget(call, out _))
                || ReadSelectorPrefix(root) is not { Head: Integer first, Tail: Nil }
                || ReadSelectorPrefix(prefix) is not { Head: Integer second, Tail: Cons remaining }
                || first.Value >= second.Value || !TryFoldSourceConstant(settings, out var flags)
                || !TryFoldSourceConstant(data, out var result) || !TryFoldSourceConstant(reason, out var absent))
                return false;

            Term seed;
            if (initial is Expr.Call { Function: AutoImportNames.ListToBinary, Arguments: [var bytes] } convert
                && owner.ResolvesErlangBif(convert) && TryFoldSourceConstant(bytes, out var element) && element is Nil)
                seed = new BitString([]);
            else if (!TryFoldSourceConstant(initial, out seed))
                return false;

            int named = Label();
            int absolute = Label();
            int other = Label();
            int shared = Label();
            int failed = Label();
            int badPrefix = Label();
            int badSearch = Label();
            int badDefault = Label();
            EmitFrameAllocation(2, 4);
            EmitFrameInitialization(0, 2);
            SaveOutgoingX(1, 2);
            SaveOutgoingX(0, 3);
            var at = EmitBranchCall(split, location);
            SaveOutgoingX(0, 1);
            at = EmitBranchCall(last, at);
            SaveOutgoingX(0, 0);
            owner.Op(IsNonemptyList, LabelTag, other);
            owner.Operand(YRegisterTag, 1);
            owner.Op(GetList, YRegisterTag, 1);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            owner.EmitNonemptyList(0, other);
            owner.EmitListParts(
                0,
                XRegisterTag,
                2,
                XRegisterTag,
                0
            );
            owner.EmitMembershipSelect(2, other, [((Term)first, absolute), (second, named)]);
            Mark(named);
            EmitExactInput(0, remaining, other);
            owner.EmitNonemptyList(1, other);
            owner.EmitListParts(
                1,
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            owner.EmitNilTest(XRegisterTag, 1, other);
            Project(baseDir, badPrefix, 1);
            owner.Op(Swap, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            owner.EmitSlotKills([1, 3]);
            EmitBranchCall(join, at);
            owner.Op(Jump, LabelTag, shared);
            Mark(absolute);
            owner.EmitNilTest(XRegisterTag, 0, other);
            owner.EmitNonemptyList(1, other);
            ReloadOutgoingY(3, 0);
            owner.Op(Jump, LabelTag, shared);
            Mark(other);
            Project(defaultDir, badDefault, 0);
            ReloadOutgoingY(3, 1);
            owner.EmitSlotKills([1, 3]);
            EmitBranchCall(combine, at);
            Mark(shared);
            Project(search, badSearch, 1);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                2
            );
            owner.MoveToX0(XRegisterTag, 1);
            ReloadOutgoingY(0, 1);
            EmitFrameInitialization(0, 1);
            at = EmitBranchCall(locate, at);
            SaveOutgoingX(0, 3);
            owner.EmitConstant(flags, 1);
            at = EmitBranchCall(open, at);
            SaveOutgoingX(0, 1);
            owner.EmitRecordTest(
                failed,
                XRegisterTag,
                0,
                tag,
                2
            );
            ReloadOutgoingY(2, 0);
            at = EmitBranchCall(get, at);
            EmitOwnedRecordHeap(4 + ConsHeapWords, 1);
            EmitSavedRecordField(1, 1, 1);
            owner.EmitTupleHeader(XRegisterTag, 3, 1);
            owner.LiteralOperand(seed);
            owner.Operand(YRegisterTag, 3);
            owner.Operand(XRegisterTag, 1);
            EmitFormatCons(
                XRegisterTag,
                1,
                XRegisterTag,
                0,
                0
            );
            ReloadOutgoingY(2, 1);
            EmitRangeTrim(4, 0);
            EmitBranchCall(save, at);
            EmitOwnedRecordHeap(4, 1);
            owner.EmitTupleHeader(XRegisterTag, 3, 0);
            owner.LiteralOperand(ok.Value);
            owner.LiteralOperand(result);
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn();
            Mark(failed);
            EmitOwnedRecordHeap(4, 0);
            owner.EmitTupleHeader(XRegisterTag, 3, 0);
            owner.LiteralOperand(missing.Value);
            owner.LiteralOperand(absent);
            owner.Operand(YRegisterTag, 2);
            owner.EmitFrameReturn(4);
            Mark(badPrefix);
            EmitSavedRecordFailure(baseDir, 2);
            Mark(badSearch);
            EmitSavedRecordFailure(search, 2);
            Mark(badDefault);
            EmitSavedRecordFailure(defaultDir, 2);

            return true;

            void Project(Expr.RecordAccess field, int failure, int destination)
            {
                owner.EmitRecordTest(
                    failure,
                    YRegisterTag,
                    2,
                    Term.A(field.Name),
                    field.Arity
                );
                EmitSavedRecordField(2, field.Index, destination);
            }
        }

        private bool TryEmitProjectedCandidate(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Variable head], Tail: Erlang.Pattern.Variable tail },
                        Erlang.Pattern.Variable arg, Erlang.Pattern.Variable fallback],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match { Pattern: Erlang.Pattern.Variable result, Value: Expr.Call build },
                        Expr.Case
                        {
                            Value: Expr.Call read, Clauses: [
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom tag }, var record] }],
                                Body: Expr.Variable answer
                            },
                            { Guard: null, Patterns: [var other], Body: Expr.Call { Module: null, DynamicRemote: false } next }]
                        }]
                    }
                },
                { Guard: null, Patterns: [var nil, var ignored, Erlang.Pattern.Variable end], Body: Expr.Variable returned }]
                || !DistinctBindings(
                    head,
                    tail,
                    arg,
                    fallback,
                    result
                ) || !MatchesVariables(build.Arguments, head, arg)
                || !MatchesVariables(read.Arguments, result) || result.Name != answer.Name || !IsWildcard(other)
                || !MatchesVariables(
                    next.Arguments,
                    tail,
                    arg,
                    fallback
                ) || next.Function != function.Name
                || !entries.ContainsKey((function.Name, 3)) || !IsEmptyListPattern(nil) || !IndependentVariables([ignored, end])
                || IsWildcard(end) || end.Name != returned.Name || !TryResolveOrdinaryCallTarget(build, out _)
                || !TryResolveOrdinaryCallTarget(read, out _)
                || !ReadSingletonRecordPattern(
                    record,
                    out var name,
                    out int width,
                    out int index,
                    out var item
                )
                || item is not Erlang.Pattern.Literal expected)
                return false;

            int again = Label();
            int empty = Label();
            owner.EmitNonemptyList(0, empty);
            EmitFrameAllocation(3, 4);
            EmitFrameInitialization(0, 1);
            SaveOutgoingX(2, 2);
            SaveOutgoingX(1, 3);
            owner.EmitListParts(
                0,
                XRegisterTag,
                0,
                YRegisterTag,
                1
            );
            var at = EmitBranchCall(build, location);
            SaveOutgoingX(0, 0);
            EmitBranchCall(read, at);
            owner.EmitRecordTest(
                again,
                XRegisterTag,
                0,
                tag,
                2
            );
            owner.EmitTuplePart(0, 1, 0);
            owner.EmitRecordTest(
                again,
                XRegisterTag,
                0,
                name,
                width
            );
            owner.EmitTuplePart(0, index, 0);
            EmitExactInput(0, expected.Value, again);
            ReloadOutgoingY(0, 0);
            owner.EmitFrameReturn(4);
            Mark(again);
            ReloadOutgoingY(2, 2);
            ReloadOutgoingY(3, 1);
            ReloadOutgoingY(1, 0);
            EmitTerminalCallTail(
                next,
                null,
                true,
                4
            );
            Mark(empty);
            owner.EmitNilTest(XRegisterTag, 0, failure);
            owner.MoveToX0(XRegisterTag, 2);
            owner.instructions.WriteByte(Return);

            return true;
        }

        private bool TryEmitContinuationRows(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [{ Guard: null } row])
                return false;

            bool saved = function.Arity == 1;
            Expr.Call read;
            Expr.Case decision;
            Erlang.Pattern.Variable state;
            Erlang.Pattern.Variable[] bound;
            if (saved && row.Patterns is [Erlang.Pattern.Variable input]
                && row.Body is Expr.Sequence
                {
                    Items: [
                    Expr.Match { Pattern: Erlang.Pattern.Variable value, Value: Expr.Call fetch },
                    Expr.Case { Value: Expr.Variable selected } choice]
                }
                && selected.Name == value.Name && DistinctBindings(input, value))
            {
                read = fetch;
                decision = choice;
                state = input;
                bound = [input, value];
            }
            else if (row.Patterns is [Erlang.Pattern.Variable first, Erlang.Pattern.Variable second, Erlang.Pattern.Variable last]
                && row.Body is Expr.Case { Value: Expr.Call get } direct && DistinctBindings(first, second, last))
            {
                read = get;
                decision = direct;
                state = last;
                bound = [first, second, last];
            }
            else
                return false;

            if (!MatchesVariables(read.Arguments, state) || !TryResolveOrdinaryCallTarget(read, out _)
                || decision.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.List
                    {
                        Items: [Erlang.Pattern.Tuple
                        {
                            Items: [
                        var ignored, Erlang.Pattern.Literal marker]
                        }], Tail: Erlang.Pattern.Variable rest
                    }], Body: var shortBody
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.List
                    {
                        Items: [Erlang.Pattern.Tuple { Items: [_, _, Erlang.Pattern.Variable payload] } tuple],
                        Tail: Erlang.Pattern.Variable tail
                    }], Body: var longBody
                }]
                || !IndependentVariables([ignored, rest], bound) || !IndependentVariables([.. tuple.Items, tail], bound)
                || IsWildcard(payload) || IsWildcard(tail))
                return false;

            Action<BeamSourceLocation> emitLong;
            Action<BeamSourceLocation> emitShort;
            BeamSourceLocation? match = null;
            int bad = 0;
            if (saved)
            {
                if (shortBody is not Expr.Call end || IsWildcard(rest) || !MatchesVariables(end.Arguments, rest, state)
                    || longBody is not Expr.Sequence
                    {
                        Items: [
                        Expr.Match { Pattern: Erlang.Pattern.Literal expected, Value: Expr.Call effect },
                        Expr.Call next]
                    }
                    || !MatchesVariables(effect.Arguments, payload) || !MatchesVariables(next.Arguments, tail, state)
                    || !TryResolveOrdinaryCallTarget(effect, out _) || !TryResolveOrdinaryCallTarget(next, out var module)
                    || !TryResolveOrdinaryCallTarget(end, out var lastModule))
                    return false;

                emitLong = at =>
                {
                    owner.EmitTuplePart(1, 2, 0);
                    match = EmitBranchCall(effect, at);
                    EmitExactInput(0, expected.Value, bad);
                    Finish(next, module, match.Value);
                };
                emitShort = at => Finish(end, lastModule, at);
            }
            else
            {
                if (shortBody is not Expr.Apply { Function: Expr.Variable callback } invoke || callback.Name != bound[1].Name
                    || !MatchesVariables(invoke.Arguments, state)
                    || tuple.Items is not [Erlang.Pattern.Variable a, Erlang.Pattern.Variable b, _]
                    || IsWildcard(a) || IsWildcard(b)
                    || longBody is not Expr.Call forward
                    || !MatchesVariables(
                        forward.Arguments,
                        bound[0],
                        bound[1],
                        a,
                        payload,
                        b,
                        tail,
                        state
                    )
                    || !TryResolveOrdinaryCallTarget(forward, out var target))
                    return false;

                emitLong = at =>
                {
                    owner.EmitTuplePart(1, 0, 0);
                    owner.EmitTuplePart(1, 1, 4);
                    owner.EmitTuplePart(1, 2, 3);
                    owner.MoveRegister(
                        XRegisterTag,
                        2,
                        XRegisterTag,
                        5
                    );
                    owner.MoveRegister(
                        XRegisterTag,
                        0,
                        XRegisterTag,
                        2
                    );
                    ReloadOutgoingY(0, 6);
                    ReloadOutgoingY(1, 1);
                    ReloadOutgoingY(2, 0);
                    if (target is not null)
                        owner.EmitCallLine(forward, at);

                    EmitTerminalCallTail(
                        forward,
                        target,
                        true,
                        3
                    );
                };
                emitShort = at =>
                {
                    ReloadOutgoingY(1, 1);
                    ReloadOutgoingY(0, 0);
                    owner.EmitArithmeticLine(invoke.SourceLine, ref at);
                    owner.Op(CallFun, BeamWire.UnsignedTag, 1);
                    owner.EmitFrameReturn(3);
                };
            }

            int longer = Label();
            int shorter = Label();
            bad = saved ? Label() : 0;
            int failure = Label();
            if (saved)
            {
                EmitFrameAllocation(1, 2);
                EmitFrameInitialization(0, 1);
                SaveOutgoingX(0, 1);
            }
            else
            {
                EmitFrameAllocation(3, 3);
                SaveOutgoingX(2, 0);
                SaveOutgoingX(1, 1);
                SaveOutgoingX(0, 2);
                owner.MoveToX0(XRegisterTag, 2);
            }

            var source = EmitBranchCall(read, location);
            // The selector itself remains in X0 until the last failing test.
            owner.EmitNonemptyList(0, failure);
            owner.EmitListParts(
                0,
                XRegisterTag,
                1,
                saved ? YRegisterTag : XRegisterTag,
                saved ? 0 : 2
            );
            owner.EmitTupleArityDispatch(failure, [(2, shorter), (3, longer)], 1);
            Mark(longer);
            emitLong(source);
            Mark(shorter);
            owner.EmitTuplePart(1, 1, 1);
            EmitExactInput(1, marker.Value, failure);
            emitShort(source);
            if (match is { } at)
                EmitRegisterTupleMatchFailures([(bad, at)]);

            Mark(failure);
            EmitConfigurationCaseFailure(decision, source);

            return true;

            void Finish(Expr.Call call, string? module, BeamSourceLocation previous)
            {
                ReloadOutgoingY(1, 1);
                ReloadOutgoingY(0, 0);
                if (module is not null)
                    owner.EmitCallLine(call, previous);

                EmitTerminalCallTail(
                    call,
                    module,
                    true,
                    2
                );
            }
        }

        private sealed record GuardedScan(
            List<(Term Value, bool Exact)> Tests,
            Expr.Call Next,
            Term Empty,
            Term Other
        );

        private GuardedScan? ReadGuardedScan(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Variable head], Tail: Erlang.Pattern.Variable tail }],
                    Guard: { } guard, Body: Expr.Call { Module: null, DynamicRemote: false } step
                },
                { Patterns: [var nil], Guard: null, Body: Expr.Literal empty },
                { Patterns: [Erlang.Pattern.Variable], Guard: null, Body: Expr.Literal other }]
                || !DistinctBindings(head, tail) || !IsEmptyListPattern(nil)
                || !MatchesVariables(step.Arguments, tail) || step.Function != function.Name || !entries.ContainsKey((step.Function, 1))
                || ReadHeadEqualityGuards(guard, head.Name) is not { Count: > 0 } comparisons)
                return null;

            return new(
                comparisons,
                step,
                empty.Value,
                other.Value
            );
        }

        private bool TryEmitGuardedScan(FunctionDefinition function)
        {
            if (ReadGuardedScan(function) is not { } scan)
                return false;

            int pass = Label();
            int notCons = Label();
            int other = Label();
            owner.EmitNonemptyList(0, notCons);
            // A failed comparison already excludes nil. The fallback cannot
            // read the original cons, so its register can hold the tail.
            owner.EmitListParts(
                0,
                XRegisterTag,
                1,
                XRegisterTag,
                0
            );
            EmitHeadChoices(scan.Tests, pass, other);
            Mark(pass);
            EmitTerminalCallTail(
                scan.Next,
                null,
                false,
                0
            );
            Mark(notCons);
            owner.EmitNilTest(XRegisterTag, 0, other);
            owner.EmitLiteralReturn(scan.Empty);
            Mark(other);
            owner.EmitLiteralReturn(scan.Other);

            return true;
        }

        private bool TryEmitGuardedFieldAccumulator(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Guard: null, Patterns: [AliasPattern alias, Erlang.Pattern.Variable acc, Erlang.Pattern.Variable state],
                    Body: Expr.Case
                    {
                        Value: Expr.Call { Module: null, DynamicRemote: false } check, Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom keep }],
                            Body: Expr.Tuple
                            {
                                Items: [Expr.List
                                {
                                    Items: [Expr.RecordUpdate
                                    {
                                        Value: Expr.Variable source,
                                        Fields: [
                                        {
                                            Value: Expr.Call
                                            {
                                                Module: ListModuleNames.Module, Function: ListModuleNames.Flatten,
                                                DynamicRemote: false
                                            } flatten
                                        }]
                                    } update], Tail: Expr.Variable prior
                                }, Expr.Variable saved]
                            }
                        },
                        { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom skip }], Body: Expr.Tuple ignored }]
                    }
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable item, Erlang.Pattern.Variable list, Erlang.Pattern.Variable context],
                    Body: Expr.Tuple { Items: [Expr.List { Items: [Expr.Variable element], Tail: Expr.Variable rest }, Expr.Variable returned] }
                }]
                || !TryReadPatternAlias(alias, out var whole, out var shape)
                || !ReadSingletonRecordPattern(
                    shape,
                    out var tag,
                    out int width,
                    out int index,
                    out var field
                )
                || field is not Erlang.Pattern.Variable value || !DistinctBindings(
                    whole,
                    acc,
                    state,
                    value
                )
                || !DistinctBindings(item, list, context) || element.Name != item.Name || list.Name != rest.Name || returned.Name != context.Name
                || !MatchesVariables(ignored.Items, acc, state) || prior.Name != acc.Name || saved.Name != state.Name
                || source.Name != whole.Name || update.Arity != width || update.Name != tag.Name || update.Fields[0].Index != index
                || !MatchesVariables(check.Arguments, value) || !MatchesVariables(flatten.Arguments, value)
                || !localFunctions.TryGetValue((check.Function, 1), out var callee) || ReadGuardedScan(callee) is not { } plan
                || !plan.Empty.Equals(skip) || !plan.Other.Equals(keep) || skip.Name == keep.Name)
                return false;

            // Both return atoms are covered. Preserve the untyped comparison
            // that replaces the exhausted two-key selection in beam_ssa_codegen.
            owner.exhaustedAtomSelections.Add((owner.nextLabel - 1, check.Function, 1));
            int second = Label();
            int fallback = Label();
            owner.EmitRecordTest(
                fallback,
                XRegisterTag,
                0,
                tag,
                width
            );
            EmitFrameAllocation(3, 4);
            SaveOutgoingX(2, 1);
            SaveOutgoingX(1, 2);
            SaveOutgoingX(0, 3);
            SaveRequestField(0, index, 0);
            ReloadOutgoingY(0, 0);
            var at = EmitBranchCall(check, location);
            bool takeFirst = MapKeyOrder.Compare(keep, skip) > 0;
            owner.EmitAtomTest(0, takeFirst ? keep.Name : skip.Name, second);
            EmitBranch(takeFirst);
            Mark(second);
            EmitBranch(!takeFirst);
            Mark(fallback);
            EmitOwnedRecordHeap(5, 3);
            EmitFormatCons(
                XRegisterTag,
                0,
                XRegisterTag,
                1,
                0
            );
            owner.EmitTupleHeader(XRegisterTag, 2, 0);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(XRegisterTag, 2);
            owner.instructions.WriteByte(Return);

            return true;

            void EmitBranch(bool take)
            {
                if (take)
                {
                    ReloadOutgoingY(0, 0);
                    EmitRangeTrim(1, 3);
                    EmitBranchCall(flatten, at);
                    EmitOwnedRecordHeap(width + 6, 1);
                    EmitStackRecordUpdate(
                        width,
                        2,
                        width < RecordUpdateArityLimit,
                        (index, XRegisterTag, 0, ProperListTypeBits)
                    );
                    EmitFormatCons(
                        XRegisterTag,
                        0,
                        YRegisterTag,
                        1,
                        0
                    );
                }
                else
                    EmitOwnedRecordHeap(3, 0);

                owner.EmitTupleHeader(XRegisterTag, 2, 0);
                owner.Operand(take ? XRegisterTag : YRegisterTag, take ? 0 : 2);
                owner.Operand(YRegisterTag, take ? 0 : 1);
                owner.EmitFrameReturn(take ? 3 : 4);
            }
        }

        private sealed record CallbackArgument(Term? Literal, int Tag, int Index);

        private sealed record CallbackList(
            CallbackArgument[][] Items,
            List<(Expr.FunctionReference Reference, int Entry)> Functions,
            int Words
        );

        private CallbackList? ReadCallbackList(Expr.List list, string seed, Dictionary<string, int> saved)
        {
            if (list.Tail is not null || list.Items.Count == 0)
                return null;

            var items = new List<CallbackArgument[]>();
            var functions = new List<(Expr.FunctionReference, int)>();
            int words = 0;
            foreach (var item in list.Items)
            {
                if (item is not Expr.Tuple tuple || tuple.Items.Count < 2)
                    return null;

                var fields = new List<CallbackArgument>();
                foreach (var expr in tuple.Items)
                {
                    if (expr is Expr.FunctionReference reference && entries.TryGetValue((reference.Name, reference.Arity), out int entry))
                    {
                        functions.Add((reference, entry));
                        fields.Add(new(null, XRegisterTag, functions.Count));
                    }
                    else if (expr is Expr.Variable variable && variable.Name == seed)
                        fields.Add(new(null, XRegisterTag, 0));
                    else if (expr is Expr.Variable binding && saved.TryGetValue(binding.Name, out int slot))
                        fields.Add(new(null, YRegisterTag, slot));
                    else if (TryFoldSourceConstant(expr, out var constant))
                        fields.Add(new(constant, 0, 0));
                    else
                        return null;
                }

                if (fields.All(field => field.Literal is not null))
                    return null;

                items.Add(fields.ToArray());
                words += fields.Count + 1 + ConsHeapWords;
            }

            if (functions.Count >= FirstReservedXRegister - 3 || !items.SelectMany(row => row).Any(IsSeed))
                return null;

            return new(items.ToArray(), functions, words);

            static bool IsSeed(CallbackArgument field) => field.Tag == XRegisterTag && field.Index == 0;
        }

        private void EmitCallbackList(CallbackList plan)
        {
            int next = 1;
            foreach (var (reference, entry) in plan.Functions)
                owner.EmitDeclaredFunctionReference(reference, entry, next++);

            // A tuple may overwrite its last input. The previous cons remains
            // live through that tuple and expires only at the following cons.
            var uses = new int[next + 2];
            foreach (var row in plan.Items)
            {
                foreach (var field in row)
                {
                    if (field.Tag == XRegisterTag)
                        uses[field.Index]++;
                }
            }

            int tail = -1;
            for (int i = plan.Items.Length - 1; i >= 0; i--)
            {
                var row = plan.Items[i];
                foreach (var field in row)
                {
                    if (field.Tag == XRegisterTag)
                        uses[field.Index]--;
                }

                int target = Array.IndexOf(uses, 0);
                owner.EmitTupleHeader(XRegisterTag, row.Length, target);
                foreach (var field in row)
                {
                    if (field.Literal is { } constant)
                        owner.LiteralOperand(constant);
                    else
                        owner.Operand(field.Tag, field.Index);
                }

                if (tail >= 0)
                    uses[tail]--;

                int result = i == 0 ? 1 : Array.IndexOf(uses, 0);
                EmitFormatCons(
                    XRegisterTag,
                    target,
                    tail < 0 ? null : XRegisterTag,
                    Math.Max(0, tail),
                    result
                );
                tail = result;
                uses[result]++;
            }
        }

        private bool TryEmitSeededCallbackOptions(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || parentFunction is null
                || function.Clauses is not [{ Guard: null, Body: Expr.Sequence { Items: [.., Expr.Case decision] } body } row]
                || decision is not
                {
                    Value: Expr.Call { Arguments: [Expr.Variable input, var settings] } open,
                    Clauses: [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable value] }],
                        Body: Expr.Sequence
                        {
                            Items: [
                                Expr.Match { Pattern: Erlang.Pattern.Variable initial, Value: var empty },
                                Expr.Match
                            {
                                Pattern: Erlang.Pattern.Variable seed, Value: Expr.List
                                {
                                    Tail: null, Items: [
                                    Expr.Tuple { Items: [Expr.Variable start, Expr.Variable key, Expr.Variable item] }]
                                }
                            },
                                Expr.Match
                            {
                                Pattern: Erlang.Pattern.Variable output, Value: Expr.Call
                                {
                                    Arguments: [
                                    Expr.Variable original, Expr.List options]
                                } merge
                            },
                                Expr.Call { Arguments: [var constant, Expr.Variable result] } finish]
                        }
                    },
                    { Guard: null, Patterns: [Erlang.Pattern.Variable error], Body: Expr.Variable returned }]
                }
                || !DistinctBindings(
                    value,
                    initial,
                    seed,
                    output
                ) || !DistinctBindings(error)
                || key.Name != input.Name || item.Name != value.Name || initial.Name != start.Name
                || result.Name != output.Name || error.Name != returned.Name
                || !TryFoldSourceConstant(settings, out var flags) || !TryFoldSourceConstant(constant, out var prefix)
                || !TryResolveOrdinaryCallTarget(open, out _) || !TryResolveOrdinaryCallTarget(merge, out _)
                || !TryResolveOrdinaryCallTarget(finish, out var target))
                return false;

            Term head;
            if (empty is Expr.Call { Function: AutoImportNames.ListToBinary, Arguments: [var bytes] } convert
                && owner.ResolvesErlangBif(convert) && TryFoldSourceConstant(bytes, out var data) && data is Nil)
                head = new BitString([]);
            else if (!TryFoldSourceConstant(empty, out head))
                return false;

            var saved = new Dictionary<string, int>(StringComparer.Ordinal);
            int frame;
            int slot;
            Func<BeamSourceLocation> prepare;
            Erlang.Pattern.Variable[] bound;
            if (row.Patterns is [Erlang.Pattern.Variable source, Erlang.Pattern.Variable defaults]
                && body.Items is [Expr.Match { Pattern: Erlang.Pattern.Variable action, Value: Expr.Fun { SelfName: null } callback }, _]
                && DistinctBindings(source, defaults, action) && input.Name == source.Name && original.Name == defaults.Name
                && HasClosureInputs(callback, [source, defaults]))
            {
                frame = 3;
                slot = 1;
                saved.Add(action.Name, 0);
                bound = [source, defaults, action];
                prepare = () =>
                {
                    owner.Op(AllocateHeap, BeamWire.UnsignedTag, frame);
                    owner.EmitClosureHeap(0, 2, 1);
                    SaveOutgoingX(1, 1);
                    SaveOutgoingX(0, 2);
                    EmitGeneralClosure(
                        callback,
                        heapChecked: true,
                        destination: 0,
                        destinationTag: YRegisterTag
                    );
                    owner.EmitConstant(flags, 1);

                    return location;
                };
            }
            else if (row.Patterns is [Erlang.Pattern.Variable path, Erlang.Pattern.Variable module,
                    Erlang.Pattern.Variable context, Erlang.Pattern.Variable args]
                && body.Items is [
                    Expr.Match { Pattern: Erlang.Pattern.Variable pair, Value: Expr.Tuple { Items: [Expr.Call build, Expr.Variable state] } },
                    Expr.Match { Pattern: Erlang.Pattern.Variable first, Value: Expr.Fun { SelfName: null } left },
                    Expr.Match { Pattern: Erlang.Pattern.Variable second, Value: Expr.Fun { SelfName: null } right }, _]
                && DistinctBindings(
                    path,
                    module,
                    context,
                    args,
                    pair,
                    first,
                    second
                ) && input.Name == path.Name && original.Name == args.Name
                && MatchesVariables(build.Arguments, module) && context.Name == state.Name && TryResolveOrdinaryCallTarget(build, out _)
                && HasClosureInputs(left, [path, module, context, args, pair])
                && HasClosureInputs(right, [path, module, context, args, pair, first]))
            {
                frame = 5;
                slot = 2;
                saved.Add(first.Name, 1);
                saved.Add(second.Name, 0);
                saved.Add(pair.Name, 3);
                bound = [path, module, context, args, pair, first, second];
                prepare = () =>
                {
                    EmitFrameAllocation(4, frame);
                    EmitFrameInitialization(0, 2);
                    SaveOutgoingX(3, 2);
                    SaveOutgoingX(2, 3);
                    SaveOutgoingX(0, 4);
                    owner.MoveToX0(XRegisterTag, 1);
                    var previous = EmitBranchCall(build, location);
                    owner.instructions.WriteByte(TestHeap);
                    owner.EmitClosureHeap(3, 1, 2);
                    owner.EmitTupleHeader(YRegisterTag, 2, 3);
                    owner.Operand(XRegisterTag, 0);
                    owner.Operand(YRegisterTag, 3);
                    EmitGeneralClosure(
                        left,
                        heapChecked: true,
                        destination: 1,
                        destinationTag: YRegisterTag
                    );
                    EmitGeneralClosure(
                        right,
                        heapChecked: true,
                        destination: 0,
                        destinationTag: YRegisterTag
                    );
                    owner.EmitConstant(flags, 1);
                    ReloadOutgoingY(4, 0);

                    return previous;
                };
            }
            else
                return false;

            if (!DistinctBindings([.. bound, value, initial, seed, output]) || !DistinctBindings([.. bound, error])
                || ReadCallbackList(options, seed.Name, saved) is not { Functions.Count: > 0 } plan)
                return false;

            int failure = Label();
            var at = EmitBranchCall(open, prepare());
            owner.EmitRecordTest(
                failure,
                XRegisterTag,
                0,
                tag,
                2
            );
            owner.instructions.WriteByte(TestHeap);
            owner.EmitClosureHeap(plan.Words + 4 + ConsHeapWords, 1, plan.Functions.Count);
            owner.EmitTuplePart(0, 1, 0);
            owner.EmitTupleHeader(XRegisterTag, 3, 0);
            owner.LiteralOperand(head);
            owner.Operand(YRegisterTag, frame - 1);
            owner.Operand(XRegisterTag, 0);
            EmitFormatCons(
                XRegisterTag,
                0,
                null,
                0,
                0
            );
            EmitCallbackList(plan);
            ReloadOutgoingY(slot, 0);
            EmitRangeTrim(frame, 0);
            at = EmitBranchCall(merge, at);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            owner.EmitConstant(prefix, 0);
            if (target is not null)
                owner.EmitCallLine(finish, at);

            EmitTerminalCallTail(
                finish,
                target,
                true,
                0
            );
            Mark(failure);
            owner.EmitFrameReturn(frame);

            return true;
        }

        private bool TryEmitCallbackOptions(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || parentFunction is null || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable data, Erlang.Pattern.Variable source, Erlang.Pattern.Variable context, Erlang.Pattern.Variable options],
                    Body: Expr.Sequence
                    {
                        Items: [
                    Expr.Match { Pattern: Erlang.Pattern.Variable pair, Value: Expr.Tuple { Items: [Expr.Call build, Expr.Variable state] } },
                    Expr.Match { Pattern: Erlang.Pattern.Variable first, Value: Expr.Fun { SelfName: null } left },
                    Expr.Match { Pattern: Erlang.Pattern.Variable second, Value: Expr.Fun { SelfName: null } right },
                    Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable result, Value: Expr.Call
                            {
                                Arguments: [Expr.Variable baseOptions,
                        Expr.List
                                {
                                    Items: [
                            Expr.Tuple { Items: [Expr.Literal a, Expr.Variable x] },
                            Expr.Tuple { Items: [Expr.Literal b, Expr.Variable y] },
                            Expr.Tuple { Items: [Expr.Literal c, Expr.Variable z] }], Tail: null
                                }]
                            } merge
                        },
                    Expr.Call { Arguments: [Expr.Variable original, Expr.Variable combined] } finish]
                    }
                }]
                || !DistinctBindings(
                    data,
                    source,
                    context,
                    options,
                    pair,
                    first,
                    second,
                    result
                )
                || !MatchesVariables(build.Arguments, source) || context.Name != state.Name || options.Name != baseOptions.Name
                || x.Name != first.Name || y.Name != second.Name || z.Name != pair.Name || original.Name != data.Name || combined.Name != result.Name
                || !HasClosureInputs(left, [data, source, context, options, pair])
                || !HasClosureInputs(right, [data, source, context, options, pair, first])
                || !TryResolveOrdinaryCallTarget(build, out _) || !TryResolveOrdinaryCallTarget(merge, out _)
                || !TryResolveOrdinaryCallTarget(finish, out var module))
                return false;

            EmitFrameAllocation(4, 3);
            SaveOutgoingX(3, 0);
            SaveOutgoingX(2, 1);
            SaveOutgoingX(0, 2);
            owner.MoveToX0(XRegisterTag, 1);
            var at = EmitBranchCall(build, location);
            Term[] keys = [a.Value, b.Value, c.Value];
            owner.instructions.WriteByte(TestHeap);
            owner.EmitClosureHeap(3 + keys.Length * (3 + ConsHeapWords), 1, 2);
            owner.EmitTupleHeader(XRegisterTag, 2, 0);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(YRegisterTag, 1);
            EmitGeneralClosure(left, heapChecked: true, destination: 1);
            EmitGeneralClosure(right, heapChecked: true, destination: 2);
            for (int i = keys.Length - 1; i >= 0; i--)
            {
                bool initial = i == keys.Length - 1;
                int register = initial ? 0 : i + 1;
                owner.EmitTupleHeader(XRegisterTag, 2, register);
                owner.LiteralOperand(keys[i]);
                owner.Operand(XRegisterTag, register);
                EmitFormatCons(
                    XRegisterTag,
                    register,
                    initial ? null : XRegisterTag,
                    0,
                    i == 0 ? 1 : 0
                );
            }

            ReloadOutgoingY(0, 0);
            EmitRangeTrim(2, 1);
            at = EmitBranchCall(merge, at);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            ReloadOutgoingY(0, 0);
            if (module is not null)
                owner.EmitCallLine(finish, at);

            EmitTerminalCallTail(
                finish,
                module,
                true,
                1
            );

            return true;
        }

        private bool TryEmitCheckedCallbackResult(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || function.IsInlineFailure || owner.IsDeclaredNative((function.Name, function.Arity))
                || recursiveClosure is { CaptureCount: > 0 } or { SelfName: not null }
                || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable entity, Erlang.Pattern.Variable state],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match { Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable methods, Erlang.Pattern.Variable arg] }, Value: Expr.Call read },
                        Expr.Case
                        {
                            Value: Expr.Variable input, Clauses: [
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom ignore }, ..] fields }],
                                Body: Expr.Tuple { Items: [var empty, Expr.Variable original] }
                            },
                            {
                                Guard: null, Patterns: [var other], Body: Expr.Case
                                {
                                    Value: Expr.Call invoke, Clauses: [
                                    {
                                        Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom error }, Erlang.Pattern.Variable reason] }],
                                        Body: Expr.Call
                                        {
                                            Function: AutoImportNames.Throw, Arguments: [Expr.Tuple
                                            {
                                                Items: [Expr.Literal exception, Expr.Variable why]
                                            }]
                                        } raise
                                    },
                                    {
                                        Guard: null, Patterns: [Erlang.Pattern.Variable result], Body: Expr.Tuple
                                        {
                                            Items: [
                                    Expr.Variable kept, Expr.Call { Arguments: [Expr.Tuple pair, Expr.Variable initial] } update]
                                        }
                                    }]
                                }
                            }]
                        }]
                    }
                }]
                || !DistinctBindings(
                    entity,
                    state,
                    methods,
                    arg,
                    reason
                ) || !DistinctBindings(
                    entity,
                    state,
                    methods,
                    arg,
                    result
                )
                || !MatchesVariables(read.Arguments, state) || input.Name != entity.Name || !fields.Skip(1).All(IsWildcard)
                || !IsWildcard(other) || state.Name != original.Name || !TryFoldSourceConstant(empty, out var constant)
                || !MatchesVariables(
                    invoke.Arguments,
                    entity,
                    methods,
                    arg
                ) || !exception.Value.Equals(error) || reason.Name != why.Name
                || !owner.ResolvesErlangBif(raise) || result.Name != kept.Name || !MatchesVariables(pair.Items, methods, result)
                || initial.Name != state.Name || !TryResolveOrdinaryCallTarget(read, out _)
                || !TryResolveOrdinaryCallTarget(invoke, out _) || !TryResolveOrdinaryCallTarget(update, out _))
                return false;

            int process = Label();
            int success = Label();
            int bad = Label();
            EmitFrameAllocation(2, 3);
            EmitFrameInitialization(0, 1);
            SaveOutgoingX(0, 1);
            SaveOutgoingX(1, 2);
            owner.MoveToX0(XRegisterTag, 1);
            var failure = EmitBranchCall(read, location);
            EmitTupleArityGuard(0, 2, bad);
            owner.EmitRecordTest(
                process,
                YRegisterTag,
                1,
                ignore,
                fields.Count
            );
            EmitOwnedRecordHeap(3, 0);
            owner.EmitTupleHeader(XRegisterTag, 2, 0);
            owner.LiteralOperand(constant);
            owner.Operand(YRegisterTag, 2);
            owner.EmitFrameReturn(3);
            Mark(process);
            SaveRequestField(0, 0, 0);
            owner.EmitTuplePart(0, 1, 2);
            ReloadOutgoingY(0, 1);
            ReloadOutgoingY(1, 0);
            EmitFrameInitialization(1, 2);
            var at = EmitBranchCall(invoke, failure);
            SaveOutgoingX(0, 1);
            owner.EmitRecordTest(
                success,
                XRegisterTag,
                0,
                error,
                2
            );
            owner.EmitCallLine(raise, at);
            EmitTerminalCallTail(
                raise,
                ErlangModuleNames.Module,
                true,
                3
            );
            Mark(success);
            EmitOwnedRecordHeap(3, 0);
            owner.EmitTupleHeader(XRegisterTag, 2, 0);
            owner.Operand(YRegisterTag, 0);
            owner.Operand(YRegisterTag, 1);
            ReloadOutgoingY(2, 1);
            owner.MoveRegister(
                YRegisterTag,
                1,
                YRegisterTag,
                2
            );
            EmitRangeTrim(2, 1);
            EmitBranchCall(update, at);
            EmitOwnedRecordHeap(3, 1);
            owner.EmitTupleHeader(XRegisterTag, 2, 0);
            owner.Operand(YRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(1);
            EmitRegisterTupleMatchFailures([(bad, failure)]);

            return true;
        }

        private bool TryEmitGuardedProjectionScan(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not
                [
                { Patterns: [Erlang.Pattern.Variable source], Guard: { } guard, Body: var prepare },
                {
                    Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Variable head], Tail: Erlang.Pattern.Variable tail }],
                    Guard: { } condition, Body: Expr.Call { Arguments: [Expr.Variable rest] } step
                },
                { Patterns: [Erlang.Pattern.Variable input], Guard: null, Body: var fallback }
                ]
                || !DistinctBindings(source) || !DistinctBindings(head, tail) || !DistinctBindings(input)
                || !IsDirectStateBif(guard, AutoImportNames.IsBinary, source.Name)
                || ReadProjectionChain(prepare, source.Name) is not { Length: >= 2 } initial
                || !HasOrdinaryClosedTryTarget(step) || step.Function != function.Name || rest.Name != tail.Name
                || ReadHeadEqualityGuards(condition, head.Name) is not { Count: > 1 } comparisons
                || ReadProjectionChain(fallback, input.Name) is not { Length: >= 2 } terminal)
            {
                return false;
            }

            int retry = Label();
            int pass = Label();
            int finish = Label();
            owner.Op(IsBinary, LabelTag, retry);
            owner.Operand(XRegisterTag, 0);
            EmitProjectionExit(initial, 1, 0);
            Mark(retry);
            // The final clause consumes the entire incoming value. Keep the
            // source in X0 up to the last failing head comparison.
            owner.EmitNonemptyList(0, finish);
            owner.EmitListParts(
                0,
                XRegisterTag,
                1,
                XRegisterTag,
                2
            );
            EmitHeadChoices(comparisons, pass, finish);
            Mark(pass);
            owner.MoveToX0(XRegisterTag, 2);
            EmitRegisterTailTarget(step, 1);
            Mark(finish);
            EmitProjectionExit(terminal, 1, 0);

            return true;
        }

        private void EmitProjectionExit(EntryCall[] calls, int live, int source)
        {
            EmitFrameAllocation(live, 0);
            if (source != 0)
            {
                owner.MoveToX0(XRegisterTag, source);
            }

            var at = EmitProjectionChain(calls[..^1]);
            EmitPreparedFrameTail(calls[^1], at, 0);
        }

        private bool TryEmitPairedCellAccumulator(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not
                [
                { Guard: null, Patterns: [var empty, Erlang.Pattern.Variable initial], Body: var result },
                {
                    Guard: null,
                    Patterns: [
                            Erlang.Pattern.List { Items: [Erlang.Pattern.Variable a, Erlang.Pattern.Variable b], Tail: Erlang.Pattern.Variable tail },
                            Erlang.Pattern.Variable saved],
                    Body: Expr.Call
                    {
                        Module: null, DynamicRemote: false, Arguments: [
                                Expr.Variable rest, Expr.List
                        {
                            Items: [Expr.Call { Arguments: [Expr.List { Tail: null } pair, var parameter] } convert],
                            Tail: Expr.Variable accumulator
                        }]
                    } recur
                }
                ]
                || !IsEmptyListPattern(empty) || !DistinctBindings(initial) || !DistinctBindings(
                    a,
                    b,
                    tail,
                    saved
                )
                || ReadProjectionChain(result, initial.Name) is not { Length: >= 2 } finish
                || tail.Name != rest.Name || saved.Name != accumulator.Name || recur.Function != function.Name
                || !MatchesVariables(pair.Items, a, b) || !AttributeLiteral.TryNormalizeConstant(parameter, out var literal)
                || !TryResolveOrdinaryCallTarget(convert, out var module)
                || !entries.TryGetValue((function.Name, function.Arity), out int entry))
            {
                return false;
            }

            int failed = owner.nextLabel - 2;
            int done = Label();
            owner.EmitNonemptyList(0, done);
            owner.EmitListParts(
                0,
                XRegisterTag,
                2,
                XRegisterTag,
                3
            );
            // The second cell test must retain the original arguments on
            // failure. Only a complete pair can allocate its call frame.
            owner.EmitNonemptyList(3, failed);
            EmitFrameAllocation(4, 2, 2 * ConsHeapWords);
            SaveOutgoingX(1, 1);
            owner.EmitListParts(
                3,
                XRegisterTag,
                0,
                YRegisterTag,
                0
            );
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 0);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 2), 0, 0);
            owner.EmitConstant(literal, 1);
            EmitBranchCall(convert with { Module = module }, location);
            EmitOwnedRecordHeap(ConsHeapWords, 1);
            owner.Op(PutList, XRegisterTag, 0);
            owner.Operand(YRegisterTag, 1);
            owner.Operand(XRegisterTag, 1);
            ReloadOutgoingY(0, 0);
            EmitTailLocal(entry, function.Arity, 2);
            Mark(done);
            owner.EmitNilTest(XRegisterTag, 0, failed);
            EmitProjectionExit(finish, function.Arity, 1);

            return true;
        }

        private bool TryEmitBoxedMapCall(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || !function.IsRecursiveListMapper || function.IsStrictRecursiveListMapper
                || !function.HasNilTerminatedMapperResult || !HasBoxedMapExit(function) || function.Arity != 1 || function.RecursiveGenerator is not
                {
                    Qualifiers: [ComprehensionQualifier.Generator { Strict: false, Source: var source }]
                }
                || function.Clauses[0] is not
                {
                    Guard: null, Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Variable item], Tail: Erlang.Pattern.Variable tail }],
                    Body: Expr.List
                    {
                        Items: [Expr.List { Tail: null, Items: [Expr.Call convert] }],
                        Tail: Expr.Call { Module: null, DynamicRemote: false } recur
                    }
                }
                || !DistinctBindings(item, tail) || !MatchesVariables(convert.Arguments, item)
                || !TryResolveOrdinaryCallTarget(convert, out var module)
                || recur.Function != function.Name || !MatchesVariables(recur.Arguments, tail)
                || !entries.TryGetValue((function.Name, 1), out int entry))
            {
                return false;
            }

            int done = Label();
            owner.EmitNonemptyList(0, done);
            EmitFrameAllocation(1, 1);
            owner.EmitListParts(
                0,
                XRegisterTag,
                0,
                YRegisterTag,
                0
            );
            var at = EmitBranchCall(convert with { Module = module }, location);
            owner.Op(Swap, YRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            if (at != location)
            {
                owner.EmitLine(location);
            }

            owner.EmitFieldCall(1, entry);
            EmitOwnedRecordHeap(2 * ConsHeapWords, 1);
            EmitBranchCons(() => owner.Operand(YRegisterTag, 0), null, 1);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 1), 0, 0);
            owner.EmitFrameReturn(1);
            if (source is Expr.Call
                {
                    Function: AutoImportNames.BinaryToList, Arguments.Count: 1, DynamicRemote: false
                } producer && owner.ResolvesErlangBif(producer))
            {
                Mark(done);
                owner.instructions.WriteByte(Return);
            }
            else
            {
                EmitRecursiveListMappingEnd(function, done);
            }

            return true;
        }

        private bool TryEmitMixedBinarySelector(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Arity != 1 || function.Clauses.Count < 4)
            {
                return false;
            }

            var atoms = new SortedDictionary<Atom, Term>(AtomDispatchOrder);
            Term? tuple = null;
            Term? alternative = null;
            foreach (var row in function.Clauses)
            {
                if (row.Guard is not null || !AttributeLiteral.TryNormalizeConstant(row.Body, out var value)
                    || value is not BitString)
                {
                    return false;
                }

                if (row.Patterns[0] is Erlang.Pattern.Literal { Value: Atom atom })
                {
                    if (!atoms.TryAdd(atom, value))
                    {
                        return false;
                    }
                }
                else if (tuple is null && row.Patterns[0] is Erlang.Pattern.Tuple fields
                    && ReadClosedTuplePatternLiteral(fields) is { } literal)
                {
                    tuple = literal;
                    alternative = value;
                }
                else
                {
                    return false;
                }
            }

            if (tuple is null || alternative is null)
            {
                return false;
            }

            int failure = owner.nextLabel - 2;
            int ordinary = Label();
            var branches = new Dictionary<Term, int>();
            foreach (var value in atoms.Values.Reverse().Distinct())
            {
                branches.Add(value, Label());
            }

            // The tuple domain is disjoint from atoms. An exact comparison
            // against a ground tuple preserves the incoming X0 on failure.
            owner.Op(ExactEqualTest, LabelTag, ordinary);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(tuple);
            owner.EmitLiteralReturn(alternative);
            Mark(ordinary);
            EmitAtomMatrixSelection(0, failure, atoms.Select(pair => (pair.Key, branches[pair.Value])));
            foreach (var branch in branches)
            {
                Mark(branch.Value);
                owner.EmitLiteralReturn(branch.Key);
            }

            return true;
        }
    }
}
