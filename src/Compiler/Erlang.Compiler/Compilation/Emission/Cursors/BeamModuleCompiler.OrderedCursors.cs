using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record ScaledCursor(
            Integer? Prefix,
            (long Low, long High) Range,
            Expr.Call Parse,
            Term Tag,
            Term Key,
            Expr.Binary? Product,
            Integer? Factor
        );

        private bool HasIntegerCursorResult(Expr.Call parse)
        {
            bool pair = false;
            if (!HasFixedCallResult(
                parse,
                expression =>
            {
                if (expression is Expr.Tuple { Items: [var number, _] })
                {
                    pair = true;

                    return number is Expr.Literal { Value: Integer }
                        || number is Expr.Call
                        {
                            Function: AutoImportNames.ListToInteger or AutoImportNames.BinaryToInteger,
                            Arguments.Count: 1 or 2
                        } conversion && owner.ResolvesErlangBif(conversion);
                }
                if (expression is not Expr.Call { DynamicRemote: false } call)
                {
                    return false;
                }

                return call.Module is null && call.Function == parse.Function && call.Arguments.Count == parse.Arguments.Count
                    || IsControlTransfer(call.Function, call.Arguments.Count)
                        && TryResolveOrdinaryCallTarget(call, out var module, allowControlTransfer: true) && module == ErlangModuleNames.Module;
            }
            ))
            {
                return false;
            }

            return pair;
        }

        private Term? ReadCursorMetadata(Expr expression) =>
            expression is Expr.Call { Function: AutoImportNames.Get, Arguments: [Expr.Literal key] } lookup
                && owner.ResolvesErlangBif(lookup) ? key.Value : null;

        private void EmitCursorMetadata(Term key, int register)
        {
            owner.Op(BifOne, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, AutoImportNames.Get, 1));
            owner.LiteralOperand(key);
            owner.Operand(XRegisterTag, register);
        }

        private ScaledCursor? ReadScaledCursor(Clause clause)
        {
            if (clause is not
                {
                    Patterns: [Erlang.Pattern.List
                    {
                        Items: [.., Erlang.Pattern.Variable input],
                        Tail: Erlang.Pattern.Variable tail
                    } pattern], Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable value, Erlang.Pattern.Variable rest] },
                            Value: Expr.Call { Arguments: [Expr.Variable suffix, Expr.List { Tail: null, Items: [Expr.Variable first] }] } parse
                        },
                        Expr.Tuple { Items: [Expr.Tuple { Items: [Expr.Literal tag, var fetch, var computed] }, Expr.Variable end] }]
                    }
                }
                || !DistinctBindings(
                    input,
                    tail,
                    value,
                    rest
                ) || first.Name != input.Name || suffix.Name != tail.Name
                || rest.Name != end.Name || CursorBounds(clause.Guard, input) is not { } range
                || ReadCursorMetadata(fetch) is not { } key || !TryResolveOrdinaryCallTarget(parse, out _) || !HasIntegerCursorResult(parse))
            {
                return null;
            }
            if (pattern.Items.Count == 1 && computed is Expr.Variable result && result.Name == value.Name)
            {
                return new(
                    null,
                    range,
                    parse,
                    tag.Value,
                    key,
                    null,
                    null
                );
            }
            if (pattern.Items is not [Erlang.Pattern.Literal { Value: Integer marker }, _]
                || computed is not Expr.Binary { Operator: ErlangOperators.Multiply, Left: var factor, Right: Expr.Variable operand } operation
                || operand.Name != value.Name)
            {
                return null;
            }
            var constant = factor switch
            {
                Expr.Literal { Value: Integer integer } => integer,
                Expr.Unary { Operator: ErlangOperators.Minus, Operand: Expr.Literal { Value: Integer positive } } => new Integer(-positive.Value),
                _ => null
            };

            return constant is null ? null : new(
                marker,
                range,
                parse,
                tag.Value,
                key,
                operation,
                constant
            );
        }

        private void EmitScaledCursor(ScaledCursor plan)
        {
            bool prefixed = plan.Prefix is not null;
            EmitFrameAllocation(prefixed ? 4 : 2, 0, ConsHeapWords);
            EmitBranchCons(() => owner.Operand(XRegisterTag, prefixed ? 2 : 1), null, 1);
            if (prefixed)
            {
                owner.MoveToX0(XRegisterTag, 3);
            }
            var at = EmitBranchCall(plan.Parse, location);
            if (plan.Product is { } operation)
            {
                owner.EmitTuplePart(0, 0, 1);
                EmitCursorMetadata(plan.Key, 2);
                owner.EmitArithmeticLine(operation.SourceLine, ref at);
                EmitCheckedArithmetic(operation.Operator, 3);
                owner.EmitTypedRegister(1, IntegerTypeBits);
                owner.LiteralOperand(plan.Factor!);
                owner.Operand(XRegisterTag, 1);
                EmitOwnedRecordHeap(7, 3);
                owner.EmitTuplePart(0, 1, 0);
            }
            else
            {
                EmitOwnedRecordHeap(7, 1);
                owner.EmitTuplePart(0, 0, 1);
                owner.EmitTuplePart(0, 1, 0);
                EmitCursorMetadata(plan.Key, 2);
            }
            owner.EmitTupleHeader(XRegisterTag, 3, 1);
            owner.LiteralOperand(plan.Tag);
            owner.Operand(XRegisterTag, 2);
            owner.Operand(XRegisterTag, 1);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.Operand(XRegisterTag, 1);
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(0);
        }

        private sealed record IntervalCursor((long Low, long High) Range, Expr.Call Call, Term Tag);
        private sealed record MetadataCursor(
            Integer Key,
            Term[] Prefix,
            Term Tag,
            Term Lookup
        );
        private sealed record RestartCursor(
            Integer Key,
            Integer Next,
            Expr.Call Skip,
            Expr.Call Resume
        );
        private sealed record LiteralCursor(
            Integer Key,
            Expr.Call Call,
            Term? Marker,
            Term? Seed
        );
        private sealed record CursorEnd(
            Expr.Call Convert,
            Term Lookup,
            Expr.Call Refill,
            Expr.Call Continue,
            Atom Marker,
            Term Tag,
            Term FinalLookup,
            Term End
        );

        private IntervalCursor? ReadIntervalCursor(Clause row)
        {
            if (row is not
                {
                    Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Variable head], Tail: Erlang.Pattern.Variable tail }],
                    Body: Expr.Call { Arguments: [Expr.Literal tag, Expr.List { Tail: null, Items: [Expr.Variable item] }, Expr.Variable rest] } call
                }
                || !DistinctBindings(head, tail) || rest.Name != tail.Name || item.Name != head.Name
                || CursorBounds(row.Guard, head) is not { } range || !TryResolveOrdinaryCallTarget(call, out _))
            {
                return null;
            }

            return new(range, call, tag.Value);
        }

        private MetadataCursor? ReadMetadataCursor(Clause row)
        {
            if (row is not
                {
                    Guard: null, Patterns: [var pattern], Body: Expr.Tuple
                    {
                        Items: [
                    Expr.Tuple { Items: [Expr.Literal tag, var lookup] }, Expr.Variable rest]
                    }
                }
                || ReadRetainedPrefix(pattern) is not { } plan || plan.Prefix.Length < 2 || plan.Prefix[0] is not Integer key
                || rest.Name != plan.Tail.Name || ReadCursorMetadata(lookup) is not { } value)
            {
                return null;
            }

            return new(
                key,
                plan.Prefix,
                tag.Value,
                value
            );
        }

        private RestartCursor? ReadRestartCursor(Clause row)
        {
            if (row is not { Guard: null, Patterns: [var pattern], Body: Expr.Call { Arguments: [Expr.Call skip] } resume }
                || ReadRetainedPrefix(pattern) is not { } plan || plan.Prefix is not [Integer key, Integer next]
                || !MatchesVariables(skip.Arguments, plan.Tail) || !TryResolveOrdinaryCallTarget(skip, out _)
                || !TryResolveOrdinaryCallTarget(resume, out _))
            {
                return null;
            }

            return new(
                key,
                next,
                skip,
                resume
            );
        }

        private LiteralCursor? ReadLiteralCursor(Clause row)
        {
            if (row is not { Guard: null, Patterns: [var pattern], Body: Expr.Call call }
                || ReadRetainedPrefix(pattern) is not { } plan || plan.Prefix is not [Integer key]
                || !TryResolveOrdinaryCallTarget(call, out var module))
            {
                return null;
            }
            if (module is null && MatchesVariables(call.Arguments, plan.Tail))
            {
                return new(
                    key,
                    call,
                    null,
                    null
                );
            }

            return call.Arguments is [Expr.Literal marker, Expr.Variable input, var value] && input.Name == plan.Tail.Name
                && TryFoldSourceConstant(value, out var seed) ? new(
                    key,
                    call,
                    marker.Value,
                    seed
                ) : null;
        }

        private CursorEnd? ReadCursorEnd(Clause fallback, Clause empty, Clause final)
        {
            if (fallback is not
                {
                    Guard: null, Patterns: [Erlang.Pattern.List
                    {
                        Items: [Erlang.Pattern.Variable value],
                        Tail: Erlang.Pattern.Variable rest
                    }], Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable result, Value: Expr.Call
                            {
                                Arguments: [
                            Expr.List { Items: [Expr.Variable character], Tail: null }]
                            } convert
                        },
                        Expr.Tuple { Items: [Expr.Tuple { Items: [Expr.Variable name, var read] }, Expr.Variable tail] }]
                    }
                }
                || !DistinctBindings(value, rest, result) || character.Name != value.Name || name.Name != result.Name || rest.Name != tail.Name
                || ReadCursorMetadata(read) is not { } key || !TryResolveOrdinaryCallTarget(convert, out var module)
                || empty is not { Guard: null, Patterns: [var nil], Body: Expr.Call { Arguments: [Expr.Call { Arguments: [] } refill] } resume }
                || !IsEmptyListPattern(nil) || !TryResolveOrdinaryCallTarget(refill, out _) || !TryResolveOrdinaryCallTarget(resume, out _)
                || final is not
                {
                    Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom marker }], Body: Expr.Tuple
                    {
                        Items: [
                    Expr.Tuple { Items: [Expr.Literal tag, var lookup] }, var end]
                    }
                }
                || ReadCursorMetadata(lookup) is not { } other || !TryFoldSourceConstant(end, out var last))
            {
                return null;
            }

            return new(
                convert with { Module = module },
                key,
                refill,
                resume,
                marker,
                tag.Value,
                other,
                last
            );
        }

        private void EmitCursorEnd(
            CursorEnd plan,
            int other,
            int empty,
            int failure
        )
        {
            EmitFrameAllocation(2, 1, ConsHeapWords);
            SaveOutgoingX(0, 0);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 1), null, 0);
            EmitBranchCall(plan.Convert, location);
            EmitOwnedRecordHeap(6, 1);
            EmitCursorMetadata(plan.Lookup, 1);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(YRegisterTag, 0);
            owner.EmitFrameReturn(1);
            Mark(other);
            owner.Op(IsAtom, LabelTag, empty);
            owner.Operand(XRegisterTag, 0);
            owner.EmitAtomTest(
                0,
                plan.Marker.Name,
                failure,
                AtomTypeBits
            );
            EmitCursorPair(
                plan.Tag,
                plan.FinalLookup,
                0,
                () => owner.LiteralOperand(plan.End)
            );
            Mark(empty);
            owner.EmitNilTest(XRegisterTag, 0, failure);
            EmitFrameAllocation(0, 0);
            var at = EmitBranchCall(plan.Refill, location);
            EmitRetiredBranch(plan.Continue, 0, at);
        }

        private void EmitCursorPair(
            Term key,
            Term lookup,
            int live,
            Action suffix
        )
        {
            EmitOwnedRecordHeap(6, live);
            EmitCursorMetadata(lookup, 0);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(key);
            owner.Operand(XRegisterTag, 0);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.Operand(XRegisterTag, 0);
            suffix();
            owner.instructions.WriteByte(Return);
        }

        private bool TryEmitOrderedCursor(FunctionDefinition function, int failure)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || function.Clauses is not [
                    _, .., var fallback, var empty, var last] || ReadCursorEnd(fallback, empty, last) is not { } end)
            {
                return false;
            }
            var rows = function.Clauses.SkipLast(3).ToArray();
            int next = 0;
            var ranges = new List<IntervalCursor>();
            while (next < rows.Length && ReadIntervalCursor(rows[next]) is { } current)
            {
                // Only a low-edge failure can reach the following rows.
                if (ranges.Count != 0 && current.Range.High >= ranges[^1].Range.Low)
                {
                    return false;
                }
                ranges.Add(current);
                next++;
            }
            if (ranges.Count == 0)
            {
                return false;
            }

            long ceiling = ranges[^1].Range.Low;
            var branches = new Dictionary<Integer, MetadataCursor>();
            while (next < rows.Length && ReadMetadataCursor(rows[next]) is { } cursor)
            {
                if (cursor.Key.Value >= ceiling || !branches.TryAdd(cursor.Key, cursor))
                {
                    return false;
                }
                next++;
            }
            if (branches.Count == 0 || rows.Length - next < 5 || ReadRestartCursor(rows[next++]) is not { } restart
                || restart.Key.Value >= ceiling || branches.ContainsKey(restart.Key)
                || ReadScaledCursor(rows[next++]) is not { Prefix: { } sign } signed || !sign.Equals(restart.Key)
                || ReadScaledCursor(rows[next++]) is not { Prefix: null } plain || plain.Range.High >= ceiling)
            {
                return false;
            }
            var literals = new Dictionary<Integer, LiteralCursor>();
            for (; next < rows.Length; ++next)
            {
                if (ReadLiteralCursor(rows[next]) is not { } token || token.Key.Value >= plain.Range.Low || !literals.TryAdd(token.Key, token))
                {
                    return false;
                }
            }

            int[] tests = ranges.Select(_ => Label()).ToArray();
            var inspect = branches.Keys.Append(restart.Key).OrderByDescending(key => key.Value).ToArray();
            var dispatch = new Dictionary<Integer, int>();
            int checkSecond = 0;
            foreach (var key in inspect)
            {
                dispatch.Add(key, Label());
                if (key.Equals(sign))
                {
                    checkSecond = Label();
                }
            }
            int number = Label();
            int table = Label();
            var entries = literals.Values.OrderByDescending(item => item.Key.Value).ToArray();
            var destinations = new Dictionary<string, int>(StringComparer.Ordinal);
            var actions = new List<(LiteralCursor Row, int Label)>();
            var labels = new Dictionary<Integer, int>();
            foreach (var item in entries)
            {
                if (item.Marker is null && destinations.TryGetValue(item.Call.Function, out int shared))
                {
                    labels.Add(item.Key, shared);

                    continue;
                }
                int label = Label();
                labels.Add(item.Key, label);
                actions.Add((item, label));
                if (item.Marker is null)
                {
                    destinations.Add(item.Call.Function, label);
                }
            }
            int single = Label();
            int other = Label();
            int refill = Label();
            owner.EmitNonemptyList(0, other);
            owner.EmitListParts(
                0,
                XRegisterTag,
                1,
                XRegisterTag,
                0
            );
            long? upper = null;
            for (int i = 0; i < ranges.Count; ++i)
            {
                var interval = ranges[i];
                Guard(interval.Range, tests[i]);
                EmitOwnedRecordHeap(ConsHeapWords, 2);
                EmitBranchCons(() => owner.Operand(XRegisterTag, 1), null, 1);
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    2
                );
                owner.EmitConstant(interval.Tag, 0);
                EmitPreparedTail(interval.Call, location);
                Mark(tests[i]);
                upper = interval.Range.Low;
            }
            Select(dispatch, number);
            foreach (var key in inspect)
            {
                Mark(dispatch[key]);
                if (branches.TryGetValue(key, out var read))
                {
                    EmitRetainedPrefix(
                        read.Prefix,
                        1,
                        2,
                        number
                    );
                    EmitCursorPair(
                        read.Tag,
                        read.Lookup,
                        4,
                        () => owner.Operand(XRegisterTag, 3)
                    );

                    continue;
                }
                owner.EmitNonemptyList(0, number);
                owner.EmitListParts(
                    0,
                    XRegisterTag,
                    2,
                    XRegisterTag,
                    3
                );
                owner.Op(ExactEqualTest, LabelTag, checkSecond);
                owner.Operand(XRegisterTag, 2);
                owner.LiteralOperand(restart.Next);
                EmitFrameAllocation(4, 0);
                owner.MoveToX0(XRegisterTag, 3);
                var at = EmitBranchCall(restart.Skip, location);
                EmitRetiredBranch(restart.Resume, 0, at);
                Mark(checkSecond);
                EmitCursorBounds(signed.Range, number, number);
                EmitScaledCursor(signed);
            }
            Mark(number);
            Guard(plain.Range, table);
            EmitScaledCursor(plain);
            Mark(table);
            upper = plain.Range.Low;
            Select(labels, single);
            foreach (var (entry, target) in actions)
            {
                Mark(target);
                if (entry.Marker is not null)
                {
                    owner.MoveRegister(
                        XRegisterTag,
                        0,
                        XRegisterTag,
                        1
                    );
                    owner.EmitConstant(entry.Seed!, 2);
                    owner.EmitConstant(entry.Marker, 0);
                }
                EmitPreparedTail(entry.Call, location);
            }
            Mark(single);
            EmitCursorEnd(
                end,
                other,
                refill,
                failure
            );

            return true;

            void Guard((long Low, long High) range, int below)
            {
                owner.Op(IsGreaterOrEqual, LabelTag, below);
                if (upper.HasValue)
                {
                    owner.EmitTypedRegister(1, NumberTypeBits, upper: upper);
                }
                else
                {
                    owner.Operand(XRegisterTag, 1);
                }
                owner.LiteralOperand(new Integer(range.Low));
                owner.Op(IsGreaterOrEqual, LabelTag, single);
                owner.LiteralOperand(new Integer(range.High));
                owner.EmitTypedRegister(
                    1,
                    upper.HasValue ? NumberTypeBits : AnyTypeBits,
                    range.Low,
                    upper
                );
            }

            void Select(Dictionary<Integer, int> targets, int miss)
            {
                owner.instructions.WriteByte(SelectValue);
                owner.EmitTypedRegister(1, NumberTypeBits, upper: upper);
                owner.EmitMembershipSelectTable(miss, targets.OrderBy(entry => entry.Key.Value).Select(entry => ((Term)entry.Key, entry.Value)).ToArray());
            }
        }
    }
}
