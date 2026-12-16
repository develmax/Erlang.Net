using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool HasDecodedInput(FunctionDefinition function, Integer single)
        {
            return HasOnlyLocalCalls(
                function,
                2,
                (caller, site) => caller.Clauses.Any(row =>
                row.Body is Expr.Case
                {
                    Value: Expr.Call { Module: null, DynamicRemote: false, Arguments.Count: 1 } parse,
                    Clauses: [
                    {
                        Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable token, _] }],
                        Body: Expr.Sequence { Items: [_, Expr.Match { Value: Expr.Call consume }, ..] }
                    }, ..]
                }
                && ReferenceEquals(site, consume) && consume.Arguments[0] is Expr.Variable input && token.Name == input.Name
                && !IsWildcard(token) && !owner.IsDeclaredNative((parse.Function, 1))
                && localFunctions.TryGetValue((parse.Function, 1), out var decoder)
                && ReadBoundedPrefix(decoder) is { Delegate: { Module: null, DynamicRemote: false } delegated } grammar
                && single.Equals(grammar.Tag) && localFunctions.TryGetValue((delegated.Function, 2), out var sub)
                && ReadDelimitedReverse(sub) is
                {
                    Reverse:
                    {
                        Module: ListModuleNames.Module, Function: ListModuleNames.Reverse,
                        DynamicRemote: false, Arguments.Count: 1
                    }
                })
            );
        }

        private Action? ReadDecodedTail(
            Expr body,
            Erlang.Pattern.Variable peer,
            Erlang.Pattern.Variable? suffix,
            bool whole
        )
        {
            if (body is Expr.Call { Arguments: [var arg0, var arg1] } direct
                && TryResolveOrdinaryCallTarget(direct, out _) && TryFoldSourceConstant(arg0, out var left)
                && TryFoldSourceConstant(arg1, out var right))
            {
                return () =>
                {
                    owner.EmitConstant(right, 1);
                    owner.EmitConstant(left, 0);
                    EmitPreparedTail(direct, location);
                };
            }

            if (body is not Expr.Sequence
                {
                    Items: [
                    Expr.Match { Pattern: Erlang.Pattern.Variable reply, Value: var constructed },
                    Expr.Call { Arguments: [var format, Expr.Variable first] } observe, Expr.Call send]
                }
                || !DistinctBindings(peer, reply) || suffix is not null && suffix.Name == reply.Name
                || !MatchesVariables(send.Arguments, peer, reply) || first.Name != reply.Name
                || !TryFoldSourceConstant(format, out var text) || !TryResolveOrdinaryCallTarget(observe, out _)
                || !TryResolveOrdinaryCallTarget(send, out _))
            {
                return null;
            }

            bool literal = TryFoldSourceConstant(constructed, out var answer);
            var prepend = new List<Term>();
            if (!literal)
            {
                if (suffix is null || IsWildcard(suffix) || constructed is not Expr.List list
                    || (whole ? list.Tail : list.Tail is null && list.Items.Count > 0 ? list.Items[^1] : null) is not Expr.Variable payload
                    || payload.Name != suffix.Name)
                {
                    return null;
                }
                foreach (var expression in list.Items.Take(list.Items.Count - (whole ? 0 : 1)))
                {
                    if (!TryFoldSourceConstant(expression, out var value))
                    {
                        return null;
                    }
                    prepend.Add(value);
                }
                if (prepend.Count == 0)
                {
                    return null;
                }
            }

            return () =>
            {
                int frame = literal ? 1 : 2;
                EmitFrameAllocation(literal ? 2 : 4, frame, prepend.Count * ConsHeapWords);
                SaveOutgoingX(1, frame - 1);
                if (!literal)
                {
                    int tail = 3;
                    for (int i = prepend.Count - 1; i >= 0; --i)
                    {
                        owner.instructions.WriteByte(PutList);
                        owner.LiteralOperand(prepend[i]);
                        owner.Operand(XRegisterTag, tail);
                        owner.Operand(i == 0 ? YRegisterTag : XRegisterTag, 0);
                        tail = 0;
                    }
                }
                Load();
                owner.EmitConstant(text, 0);
                var at = EmitBranchCall(observe, location);
                Load();
                ReloadOutgoingY(frame - 1, 0);
                EmitBranchTail(send, frame, at);
            };

            void Load()
            {
                if (literal)
                {
                    owner.EmitConstant(answer, 1);
                }
                else
                {
                    ReloadOutgoingY(0, 1);
                }
            }
        }

        private Action? ReadDecodedFallback(Clause row, CursorBlock? alternate)
        {
            if (row.Patterns is not [Erlang.Pattern.List { Items: [Erlang.Pattern.Variable key], Tail: Erlang.Pattern.Variable rest },
                    Erlang.Pattern.Variable peer] || !DistinctBindings(key, rest) || !IndependentVariables([peer], key, rest)
                || ReadColumnList(row.Body, 1, 1) is not { Values: [Expr.List { Items: [Expr.Variable selected], Tail: Expr.Variable tail }] } trace
                || selected.Name != key.Name || tail.Name != rest.Name || (alternate is null) != (row.Guard is null))
            {
                return null;
            }
            var bounds = CursorBounds(row.Guard, key);
            if (row.Guard is not null && bounds is null)
            {
                return null;
            }

            return () =>
            {
                if (bounds.HasValue)
                {
                    EmitCursorBounds(bounds.Value, alternate!.Label, alternate.Label);
                }
                EmitOwnedRecordHeap(ConsHeapWords, 1);
                EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 1);
                owner.EmitConstant(trace.Prefix[0], 0);
                EmitPreparedTail(trace.Call, location);
            };
        }

        private bool TryEmitDecodedMatrix(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || function.Clauses is not [..,
                {
                    Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Integer single }, Erlang.Pattern.Variable],
                    Body: Expr.Literal status
                }, var inRange, var other]
                || ReadDecodedFallback(other, null) is not { } fallback || !HasDecodedInput(function, single))
            {
                return false;
            }
            var final = new CursorBlock(fallback) { Incoming = true };
            if (ReadDecodedFallback(inRange, final) is not { } bounded)
            {
                return false;
            }

            var groups = new SortedDictionary<long, List<Clause>>();
            foreach (var row in function.Clauses.SkipLast(3))
            {
                if (row.Guard is not null || row.Patterns is not [
                        Erlang.Pattern.List { Items: [Erlang.Pattern.Literal { Value: Integer code }, ..] },
                        Erlang.Pattern.Variable] || TermOrderLowerBound(code) is not long index)
                {
                    return false;
                }
                if (!groups.TryGetValue(index, out var group))
                {
                    groups.Add(index, group = []);
                }
                group.Add(row);
            }
            if (groups.Count < 2)
            {
                return false;
            }

            var flow = new CursorFlow();
            var miss = new CursorBlock(bounded) { Incoming = true };
            var done = new CursorBlock(() => owner.EmitLiteralReturn(status.Value)) { Incoming = true };
            var outer = new SortedDictionary<long, CursorBlock>();
            flow.Place(new(() =>
            {
                owner.EmitNonemptyList(0, done.Label);
                Select(outer, 0, 2);
            }));

            foreach (var (key, rows) in groups.Reverse())
            {
                var exact = new SortedDictionary<long, Action>();
                Action? otherwise = null;
                bool terminal = false;
                bool all = false;
                foreach (var row in rows)
                {
                    if (terminal || otherwise is not null)
                    {
                        return false;
                    }
                    var list = (Erlang.Pattern.List)row.Patterns[0];
                    var peer = (Erlang.Pattern.Variable)row.Patterns[1];
                    if (list is { Items: [_, Erlang.Pattern.Literal { Value: Integer value }], Tail: null }
                        && TermOrderLowerBound(value) is long number && ReadDecodedTail(
                            row.Body,
                            peer,
                            null,
                            false
                        ) is { } emit)
                    {
                        if (!exact.TryAdd(number, emit))
                        {
                            return false;
                        }
                        continue;
                    }
                    all = list is { Items.Count: 1, Tail: Erlang.Pattern.Variable };
                    if ((all ? list.Tail : list is { Items.Count: 2, Tail: null } ? list.Items[1] : null) is not Erlang.Pattern.Variable rest
                        || !IndependentVariables([rest], peer))
                    {
                        return false;
                    }
                    if (row.Body is Expr.Literal result && result.Value.Equals(status.Value))
                    {
                        terminal = true;
                    }
                    else if (ReadDecodedTail(
                        row.Body,
                        peer,
                        rest,
                        all
                    ) is { } continuation)
                    {
                        otherwise = continuation;
                    }
                    else
                    {
                        return false;
                    }
                }

                if (all)
                {
                    if (exact.Count > 1)
                    {
                        return false;
                    }
                    var alt = terminal ? done : new CursorBlock(otherwise) { Incoming = true };
                    if (exact.Count == 1)
                    {
                        var (selector, body) = exact.First();
                        var block = new CursorBlock(() =>
                        {
                            owner.Op(ExactEqualTest, LabelTag, alt.Label);
                            owner.EmitTypedRegister(3, ProperListTypeBits);
                            owner.LiteralOperand(Term.List(new Integer(selector)));
                            body();
                        })
                        { Incoming = true };
                        flow.Place(block);
                        outer.Add(key, block);
                    }
                    else
                    {
                        outer.Add(key, alt);
                    }
                    if (!terminal)
                    {
                        flow.Place(alt);
                    }
                    continue;
                }

                if (exact.Count < 2 || terminal || otherwise is null)
                {
                    return false;
                }
                var entries = new SortedDictionary<long, CursorBlock>();
                var generic = Singleton(otherwise);
                var nested = new CursorBlock(() =>
                {
                    owner.EmitNonemptyList(3, miss.Label);
                    owner.EmitListParts(
                        3,
                        XRegisterTag,
                        4,
                        XRegisterTag,
                        5
                    );
                    owner.EmitMembershipSelect(4, generic.Label, entries.Select(pair => ((Term)new Integer(pair.Key), pair.Value.Label)));
                })
                { Incoming = true };
                flow.Place(nested);
                outer.Add(key, nested);
                foreach (var (value, emit) in exact.Reverse())
                {
                    var leaf = Singleton(emit);
                    entries.Add(value, leaf);
                    flow.Place(leaf);
                }
                flow.Place(generic);
            }
            flow.Place(miss);
            flow.Place(final);
            flow.Place(done);

            return flow.Write(this);

            void Select(SortedDictionary<long, CursorBlock> table, int input, int output)
            {
                owner.EmitListParts(
                    input,
                    XRegisterTag,
                    output,
                    XRegisterTag,
                    output + 1
                );
                owner.EmitMembershipSelect(output, miss.Label, table.Select(pair => ((Term)new Integer(pair.Key), pair.Value.Label)));
            }

            CursorBlock Singleton(Action emit) => new(() =>
            {
                owner.Op(IsNil, LabelTag, miss.Label);
                owner.EmitTypedRegister(5, ProperListTypeBits);
                emit();
            })
            { Incoming = true };
        }
    }
}
