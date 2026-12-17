using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record PrefixRow(
            Integer[] Key,
            bool Open,
            bool NeedsItem,
            Action<int> Emit,
            object? Shared = null
        );

        private static Integer[]? ReadPrefixKeys(Pattern pattern, out Erlang.Pattern.Variable? suffix)
        {
            suffix = null;
            if (pattern is Erlang.Pattern.List { Tail: Erlang.Pattern.Variable tail } prefix
                && prefix.Items.All(item => item is Erlang.Pattern.Literal { Value: Integer }))
            {
                suffix = tail;

                return prefix.Items.Cast<Erlang.Pattern.Literal>().Select(item => (Integer)item.Value).ToArray();
            }

            if (pattern is not Erlang.Pattern.Literal { Value: Cons literal })
            {
                return null;
            }

            var keys = new List<Integer>();
            Term cursor = literal;
            while (cursor is Cons { Head: Integer code } cell)
            {
                keys.Add(code);
                cursor = cell.Tail;
            }

            return cursor is Nil ? keys.ToArray() : null;
        }

        private bool ProvesListPairHead(Expr.Call call)
        {
            var seen = new HashSet<(string, int)>();
            var pending = new Stack<Expr>();
            pending.Push(call);
            while (pending.TryPop(out var expression))
            {
                if (expression is Expr.Tuple { Items: [var head, _] }
                    && (ReturnsReversedList(head) || ProvesProperListReturn(head, [], includeCons: true)))
                {
                    continue;
                }

                if (expression is not Expr.Call local || !HasOrdinaryClosedTryTarget(local))
                {
                    return false;
                }

                var signature = (local.Function, local.Arguments.Count);
                if (seen.Add(signature))
                {
                    foreach (var row in localFunctions[signature].Clauses)
                    {
                        pending.Push(row.Body);
                    }
                }
            }

            return true;
        }

        private Action? ReadProjectedPrefixPair(Expr body, Erlang.Pattern.Variable input, int source)
        {
            if (body is not Expr.Sequence
                {
                    Items: [
                    Expr.Match
                    {
                        Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable first, Erlang.Pattern.Variable last] },
                        Value: Expr.Call query
                    }, var finish]
                }
                || !DistinctBindings(input, first, last) || !MatchesVariables(query.Arguments, input)
                || !HasOrdinaryClosedTryTarget(query) || !HasFixedTupleCallResult(query, 2))
            {
                return null;
            }

            EntryCall? onEmpty = null;
            if (finish is Expr.Case
                {
                    Value: Expr.Variable checkedList, Clauses: [
                    { Guard: null, Patterns: [var empty], Body: Expr.Call error },
                    { Guard: null, Patterns: [Erlang.Pattern.List { Items: [var head], Tail: { } tail }], Body: var result }]
                }
                && checkedList.Name == first.Name && IsEmptyListPattern(empty) && IsEffectWildcard(head) && IsEffectWildcard(tail)
                && ProvesListPairHead(query) && ReadEntryCall(error, []) is { } emptyCall)
            {
                onEmpty = emptyCall;
                finish = result;
            }

            if (finish is not Expr.Tuple { Items: [Expr.Tuple { Items: [Expr.Literal tag, Expr.Variable a] }, Expr.Variable b] }
                || a.Name != first.Name || b.Name != last.Name)
            {
                return null;
            }

            return () =>
            {
                EmitFrameAllocation(source + 1, 0);
                if (source != 0)
                {
                    owner.MoveToX0(XRegisterTag, source);
                }

                var at = EmitBranchCall(query, location);
                int reject = onEmpty is null ? 0 : Label();
                if (onEmpty is null)
                {
                    EmitOwnedRecordHeap(6, 1);
                }

                owner.EmitTuplePart(0, 0, 1);
                if (onEmpty is not null)
                {
                    owner.EmitNonemptyList(1, reject);
                    EmitOwnedRecordHeap(6, 2);
                }

                owner.EmitTuplePart(0, 1, 0);
                owner.EmitTupleHeader(XRegisterTag, 2, 1);
                owner.LiteralOperand(tag.Value);
                owner.Operand(XRegisterTag, 1);
                owner.EmitTagMatchTuple(0, (XRegisterTag, 1), (XRegisterTag, 0));
                owner.EmitFrameReturn(0);
                if (onEmpty is not null)
                {
                    Mark(reject);
                    EmitEntryCallArguments(onEmpty);
                    EmitPreparedFrameTail(onEmpty, at, 0);
                }
            };
        }

        private PrefixRow? ReadPrefixRow(Clause row)
        {
            if (row is not { Guard: null, Patterns: [Erlang.Pattern.List { Items: [var pattern, ..], Tail: Erlang.Pattern.Variable rest } list] }
                || list.Items.Count > 2 || ReadPrefixKeys(pattern, out var suffix) is not { Length: > 1 } key)
            {
                return null;
            }

            if (list.Items.Count == 1 && suffix is null)
            {
                if (row.Body is Expr.Call call && HasOrdinaryClosedTryTarget(call) && ReadEntryCall(call, []) is { } invoke)
                {
                    return new(
                        key,
                        false,
                        false,
                        _ => EmitRegisterTailCall(invoke),
                        call.Arguments.Count == 0 ? call.Function : null
                    );
                }

                if (row.Body is Expr.Tuple { Items: [var value, Expr.Variable kept] }
                    && !IsWildcard(rest) && kept.Name == rest.Name && TryFoldSourceConstant(value, out var constant))
                {
                    return new(
                        key,
                        false,
                        false,
                        _ =>
                    {
                        EmitOwnedRecordHeap(3, 3);
                        owner.EmitTupleHeader(XRegisterTag, 2);
                        owner.LiteralOperand(constant);
                        owner.Operand(XRegisterTag, 2);
                        owner.instructions.WriteByte(Return);
                    },
                        constant
                    );
                }

                return ReadProjectedPrefixPair(row.Body, rest, 2) is { } pair ? new(
                    key,
                    false,
                    false,
                    _ => pair()
                ) : null;
            }

            var item = suffix ?? list.Items[1] as Erlang.Pattern.Variable;
            if (item is null || !DistinctBindings(rest, item)
                || suffix is not null && list.Items.Count != 1)
            {
                return null;
            }

            if (row.Body is Expr.Tuple { Items: [Expr.Tuple { Items: [Expr.Literal tag, Expr.Variable field] }, Expr.Variable tail] }
                && field.Name == item.Name && tail.Name == rest.Name)
            {
                return new(
                    key,
                    suffix is not null,
                    suffix is null,
                    failure =>
                {
                    if (suffix is null)
                    {
                        owner.EmitNonemptyList(2, failure);
                        EmitOwnedRecordHeap(6, 3);
                        owner.EmitListParts(
                            2,
                            XRegisterTag,
                            0,
                            XRegisterTag,
                            1
                        );
                    }
                    else
                    {
                        EmitOwnedRecordHeap(6, 4);
                    }

                    owner.EmitTupleHeader(XRegisterTag, 2);
                    owner.LiteralOperand(tag.Value);
                    owner.Operand(XRegisterTag, suffix is null ? 0 : 3);
                    owner.EmitTagMatchTuple(0, (XRegisterTag, 0), (XRegisterTag, suffix is null ? 1 : 2));
                    owner.instructions.WriteByte(Return);
                }
                );
            }

            if (suffix is null || row.Body is not Expr.Sequence
                {
                    Items: [
                    Expr.Match { Pattern: Erlang.Pattern.Variable result, Value: var transform },
                    Expr.Tuple { Items: [Expr.Tuple { Items: [Expr.Literal kind, Expr.Variable converted] }, Expr.Variable saved] }]
                }
                || !DistinctBindings(rest, item, result) || result.Name != converted.Name || saved.Name != rest.Name)
            {
                return null;
            }

            var chain = new List<EntryCall>();
            while (transform is Expr.Call { Arguments: [var arg] } projection
                && TryResolveOrdinaryCallTarget(projection, out var module))
            {
                chain.Add(new(
                    projection,
                    module,
                    [],
                    []
                ));
                transform = arg;
            }

            if (transform is not Expr.Call { Arguments: [Expr.Variable input, ..] } load || input.Name != item.Name
                || ReadConstantArguments(load.Arguments.Skip(1)) is not { } constants || constants.Length > 2
                || !TryResolveOrdinaryCallTarget(load, out var target))
            {
                return null;
            }

            chain.Reverse();

            return new(
                key,
                true,
                false,
                _ =>
            {
                EmitFrameAllocation(4, 1);
                SaveOutgoingX(2, 0);
                for (int i = 0; i < constants.Length; i++)
                {
                    owner.EmitConstant(constants[i], i + 1);
                }

                owner.MoveToX0(XRegisterTag, 3);
                var at = EmitBranchCall(load with { Module = target }, location);
                EmitProjectionChain(chain.ToArray(), at);
                EmitOwnedRecordHeap(6, 1);
                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.LiteralOperand(kind.Value);
                owner.Operand(XRegisterTag, 0);
                owner.EmitTagMatchTuple(0, (XRegisterTag, 0), (YRegisterTag, 0));
                owner.EmitFrameReturn(1);
            }
            );
        }

        private sealed class PrefixBlock
        {
            internal int Target;
            internal int Uses;
            internal Term? Remainder;
            internal PrefixRow[] Exact = [];
            internal PrefixRow? Open;
            internal (Integer Key, PrefixBlock Child)[] Branches = [];
        }

        private static PrefixBlock? BuildNestedPrefix(
            PrefixRow[] rows,
            int depth,
            Dictionary<(Term Suffix, object Result), PrefixBlock> common,
            Dictionary<object, PrefixBlock> results
        )
        {
            if (!System.Runtime.CompilerServices.RuntimeHelpers.TryEnsureSufficientExecutionStack())
            {
                return null;
            }

            var block = new PrefixBlock { Uses = 1 };
            if (rows is [var single] && !single.Open)
            {
                Term suffix = Nil.Value;
                for (int i = single.Key.Length - 1; i >= depth; i--)
                {
                    suffix = new Cons(single.Key[i], suffix);
                }

                if (single.Shared is { } key)
                {
                    if (common.TryGetValue((suffix, key), out var existing))
                    {
                        existing.Uses++;

                        return existing;
                    }

                    common.Add((suffix, key), block);
                }

                block.Remainder = suffix;
                block.Exact = rows;
            }
            else
            {
                block.Exact = rows.Where(row => row.Key.Length == depth && !row.Open).ToArray();
                var open = rows.Where(row => row.Open && row.Key.Length == depth).ToArray();
                if (open.Length > 1 || open.Length == 1 && (open[0] != rows[^1] || rows.Any(row => row.Key.Length != depth))
                    || open.Length > 0 && block.Exact is [{ NeedsItem: true }]
                    || block.Exact.Length > 2 || block.Exact is [var first, var second] && (!first.NeedsItem || second.NeedsItem))
                {
                    return null;
                }

                block.Open = open.FirstOrDefault();
                var branches = new List<(Integer Key, PrefixBlock Child)>();
                foreach (var group in rows.Where(row => row.Key.Length > depth)
                    .GroupBy(row => row.Key[depth]).OrderByDescending(group => group.Key.Value))
                {
                    if (BuildNestedPrefix(
                        group.ToArray(),
                        depth + 1,
                        common,
                        results
                    ) is not { } child)
                    {
                        return null;
                    }

                    branches.Add((group.Key, child));
                }

                block.Branches = branches.ToArray();
            }

            foreach (var row in block.Exact)
            {
                if (row.Shared is { } id)
                {
                    if (!results.TryGetValue(id, out var result))
                    {
                        results.Add(id, result = new());
                    }

                    result.Uses++;
                }
            }

            return block;
        }

        private void EmitNestedPrefix(
            PrefixBlock block,
            int input,
            int miss,
            Dictionary<object, PrefixBlock> results
        )
        {
            if (block.Branches.Length != 0)
            {
                int nil = block.Exact.Length == 0 ? miss : Label();
                owner.EmitNonemptyList(input, nil);
                owner.EmitListParts(
                    input,
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    3
                );
                if (block.Branches is [(var key, var child)])
                {
                    owner.Op(ExactEqualTest, LabelTag, miss);
                    owner.Operand(XRegisterTag, 0);
                    owner.LiteralOperand(key);
                    if (child.Uses > 1)
                    {
                        child.Target = child.Target == 0 ? Label() : child.Target;
                        owner.Op(Jump, LabelTag, child.Target);
                    }
                }
                else
                {
                    foreach (var (_, node) in block.Branches)
                    {
                        if (node.Target == 0)
                        {
                            node.Target = Label();
                        }
                    }

                    owner.EmitMembershipSelect(0, miss, block.Branches.Reverse().Select(pair => ((Term)pair.Key, pair.Child.Target)));
                }

                foreach (var (_, branch) in block.Branches)
                {
                    if (--branch.Uses != 0)
                    {
                        continue;
                    }

                    if (branch.Target != 0)
                    {
                        Mark(branch.Target);
                    }

                    EmitNestedPrefix(
                        branch,
                        3,
                        miss,
                        results
                    );
                }

                if (block.Exact.Length == 0)
                {
                    return;
                }

                Mark(nil);
            }

            int alternative = block.Open is not null && block.Exact.Length > 0 ? Label() : miss;
            if (block.Exact.Length > 0)
            {
                if (block.Remainder is null or Nil)
                {
                    owner.EmitNilTest(XRegisterTag, input, alternative);
                }
                else
                {
                    owner.Op(ExactEqualTest, LabelTag, alternative);
                    owner.Operand(XRegisterTag, input);
                    owner.LiteralOperand(block.Remainder);
                }

                for (int i = 0; i < block.Exact.Length; i++)
                {
                    var row = block.Exact[i];
                    int next = i + 1 == block.Exact.Length ? miss : Label();
                    if (row.Shared is { } key && results[key] is { } result)
                    {
                        if (--result.Uses > 0)
                        {
                            result.Target = result.Target == 0 ? Label() : result.Target;
                            owner.Op(Jump, LabelTag, result.Target);

                            continue;
                        }

                        if (result.Target != 0)
                        {
                            Mark(result.Target);
                        }
                    }

                    row.Emit(next);
                    if (next != miss)
                    {
                        Mark(next);
                    }
                }
            }

            if (block.Open is { } open)
            {
                if (alternative != miss)
                {
                    Mark(alternative);
                }

                open.Emit(miss);
            }
        }

        private bool TryEmitNestedPrefixRows(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                _, _, ..,
                {
                    Guard: null, Patterns: [Erlang.Pattern.List
                    {
                        Items: [
                        Erlang.Pattern.List { Items: [Erlang.Pattern.Literal { Value: Integer key }], Tail: Erlang.Pattern.Variable suffix }],
                        Tail: { } unused
                    }],
                    Body: Expr.Call
                    {
                        Arguments: [Expr.Binary
                        {
                            Operator: ErlangOperators.Append,
                            Left: var message, Right: Expr.Variable rest
                        } append]
                    } error
                },
                { Guard: null, Patterns: [Erlang.Pattern.Variable input], Body: var fallback }]
                || !IsEffectWildcard(unused) || IsWildcard(suffix) || suffix.Name != rest.Name
                || !TryFoldSourceConstant(message, out var constant) || !HasOrdinaryClosedTryTarget(error)
                || ReadProjectedPrefixPair(fallback, input, 0) is not { } finish)
            {
                return false;
            }

            var rows = new List<PrefixRow>();
            foreach (var clause in function.Clauses.SkipLast(2))
            {
                if (ReadPrefixRow(clause) is not { } row || row.Key[0].Value != key.Value)
                {
                    return false;
                }

                rows.Add(row);
            }

            var results = new Dictionary<object, PrefixBlock>();
            if (BuildNestedPrefix(
                rows.ToArray(),
                1,
                [],
                results
            ) is not { } plan)
            {
                return false;
            }

            int bad = Label();
            int otherwise = Label();
            owner.EmitNonemptyList(0, otherwise);
            owner.EmitListParts(
                0,
                XRegisterTag,
                1,
                XRegisterTag,
                2
            );
            owner.EmitNonemptyList(1, otherwise);
            owner.EmitListParts(
                1,
                XRegisterTag,
                3,
                XRegisterTag,
                1
            );
            owner.Op(ExactEqualTest, LabelTag, otherwise);
            owner.Operand(XRegisterTag, 3);
            owner.LiteralOperand(key);
            EmitNestedPrefix(
                plan,
                1,
                bad,
                results
            );
            Mark(bad);
            EmitFrameAllocation(2, 0);
            owner.EmitConstant(constant, 0);
            var at = location;
            owner.EmitArithmeticLine(append.SourceLine, ref at);
            EmitAppend();
            EmitPreparedFrameTail(new EntryCall(
                error,
                null,
                [],
                []
            ), at, 0);
            Mark(otherwise);
            finish();

            return true;
        }
    }
}
