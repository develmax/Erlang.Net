using System.Numerics;
using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private const int FirstUnsqueezedClauseCount = 16;
        private const int MaxSqueezedByteCount = 3;
        private const int MaxEnsuredStringBits = 64;

        private sealed record UnaryBinaryLeaf(byte[] Bytes, Term Result, Term[]? Tests = null);

        private sealed record UnaryBinaryNode(
            byte[] Prefix,
            int KeyWidth,
            Term? Result,
            (int Key, UnaryBinaryNode Node)[] Children,
            Term[]? Tests = null
        )
        {
            internal int LabelCount => Children.Sum(child => 1 + child.Node.LabelCount);
        }

        // Each key owns its continuation. After matching a disjoint key a
        // short payload can go directly to the wildcard without restoring
        // the cursor or materializing the original input.
        private bool TryEmitBinaryResultColumns(FunctionDefinition function)
        {
            if (function.Arity != 1 || function.IsInlineFailure || owner.IsDeclaredNative((function.Name, 1))
                || !CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: [Pattern.Variable input],
                        Body: Expr.Case { Value: Expr.Variable value, Clauses: [_, _, .., { Guard: null, Patterns: [var ignored], Body: var otherwise }] } choice
                    }]
                || IsWildcard(input) || value.Name != input.Name || !IsEffectWildcard(ignored)
                || ReadLiteralRaise(otherwise) is not { } reject)
            {
                return false;
            }

            var variants = new SortedDictionary<long, Action<int>>();
            int width = 0;
            BitPatternSegment? prefix = null;
            foreach (var row in choice.Clauses.SkipLast(1))
            {
                if (row is not { Guard: null, Patterns: [BitPattern { Segments: [var key, _, ..] } pattern] }
                    || key.Value is not Pattern.Literal { Value: Integer n }
                    || !ReadUnsignedWidth(key.Specification, out int bits) || width != 0 && bits != width
                    || n.Value < 0 || n.Value >= (1L << bits)
                    || ReadBinaryResult(row.Body, input, pattern.Segments.Skip(1).ToArray()) is not { } emit
                    || !variants.TryAdd((long)n.Value, emit))
                {
                    return false;
                }

                prefix = key;
                width = bits;
            }

            if (prefix is null || !HasBinaryLocalArgument(function, null, trackGuardedBinaryInputs: true))
            {
                return false;
            }

            int fail = Label();
            var labels = variants.Reverse().ToDictionary(pair => pair.Key, _ => Label());
            owner.Op(StartBinaryMatchKnown, AtomTag, owner.Intern("no_fail"));
            owner.Operand(BeamWire.UnsignedTag, 1);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            EmitCursorExtract(
                0,
                fail,
                prefix,
                width,
                1,
                1
            );
            owner.EmitMembershipSelect(
                1,
                fail,
                variants.Select(pair => ((Term)new Integer(pair.Key), labels[pair.Key])),
                IntegerTypeBits,
                (0, (1L << width) - 1)
            );
            foreach (var (key, emit) in variants.Reverse())
            {
                Mark(labels[key]);
                emit(fail);
            }

            Mark(fail);
            EmitLiteralRaise(reject, null);

            return true;
        }

        private Action<int>? ReadBinaryResult(Expr body, Pattern.Variable input, BitPatternSegment[] parts)
        {
            if (parts.Length is < 1 or > 2)
            {
                return null;
            }

            var tail = ReadCursorByteTail(parts[^1]);
            if (parts.Length == 1 && tail is not null)
            {
                if (!DistinctBindings(input, tail))
                {
                    return null;
                }

                return ReadSuffixResult(body, input, tail);
            }

            var segment = parts[0];
            if (segment.Value is not Pattern.Variable counter || !DistinctBindings(input, counter)
                || !ReadUnsignedWidth(segment.Specification, out int width)
                || parts.Length == 2 && (tail is null || !DistinctBindings(input, counter, tail)))
            {
                return null;
            }

            if (ReadFoldTuple(body) is { } tuple && tuple.Items.Count == parts.Length + 1
                && TryFoldSourceConstant(tuple.Items[0], out var tag)
                && tuple.Items[1] is Expr.Variable field && field.Name == counter.Name
                && (tail is null || tuple.Items[2] is Expr.Variable extra && extra.Name == tail.Name))
            {
                return fail =>
                {
                    EmitBitMatchHeader(
                        0,
                        fail,
                        tail is null ? 8 : 13,
                        width,
                        tail is null ? null : BitSyntaxDefaults.NumericUnit
                    );
                    EmitBitSegment(
                        segment.Specification,
                        width,
                        1,
                        XRegisterTag,
                        1
                    );
                    if (tail is not null)
                    {
                        EmitByteTailOperands(2, 0, BitSyntaxDefaults.NumericUnit);
                    }

                    EmitOwnedRecordHeap(tuple.Items.Count + 1, 2);
                    owner.EmitTupleHeader(XRegisterTag, tuple.Items.Count);
                    owner.LiteralOperand(tag);
                    owner.Operand(XRegisterTag, 1);
                    if (tail is not null)
                    {
                        owner.Operand(XRegisterTag, 0);
                    }
                    owner.instructions.WriteByte(Return);
                };
            }

            return tail is null ? null : ReadCountedSuffixResult(
                body,
                input,
                segment,
                width,
                counter,
                tail
            );
        }

        private Action<int>? ReadCountedSuffixResult(
            Expr body,
            Pattern.Variable input,
            BitPatternSegment segment,
            int width,
            Pattern.Variable counter,
            Pattern.Variable tail
        )
        {
            if (body is not Expr.Case
                {
                    Value: Expr.Call { Arguments: [Expr.Variable bytes, var mode] } read,
                    Clauses: [
                    {
                        Guard: null, Patterns: [Pattern.List { Items: [Pattern.Variable item], Tail: null }],
                        Body: Expr.Sequence
                        {
                            Items: [Expr.Match
                            {
                                Pattern: Pattern.Variable value,
                                Value: Expr.Call { Arguments: [Expr.Variable id] } convert
                            }, var final]
                        }
                    },
                    { Guard: null, Patterns: [var ignored], Body: var otherwise }]
                }
                || ReadFoldTuple(final) is not { } result
                || !DistinctBindings(
                    input,
                    counter,
                    tail,
                    item,
                    value
                ) || id.Name != counter.Name || bytes.Name != tail.Name
                || !IsEffectWildcard(ignored) || ReadLiteralRaise(otherwise) is not { } reject
                || !TryFoldSourceConstant(mode, out var options) || !BindActionCall(ref read) || !BindActionCall(ref convert)
                || ReadSuffixProduct(
                    result,
                    value.Name,
                    item.Name,
                    null,
                    null
                ) is not { } product)
            {
                return null;
            }

            bool proper = HasSuffixListResult(read);

            return fail =>
            {
                int bad = Label();
                EmitCursorExtract(
                    0,
                    fail,
                    segment,
                    width,
                    1,
                    1
                );
                EmitFrameAllocation(2, 2);
                EmitFrameInitialization(0, 1);
                SaveOutgoingX(1, 1);
                var at = ReadSuffix(read, options);
                owner.EmitNonemptyList(0, bad);
                owner.EmitListParts(
                    0,
                    YRegisterTag,
                    0,
                    XRegisterTag,
                    0
                );
                owner.Op(IsNil, LabelTag, bad);
                if (proper)
                {
                    owner.EmitTypedRegister(0, ProperListTypeBits);
                }
                else
                {
                    owner.Operand(XRegisterTag, 0);
                }
                ReloadOutgoingY(1, 0);
                owner.MoveRegister(
                    YRegisterTag,
                    0,
                    YRegisterTag,
                    1
                );
                owner.Op(TrimFrame, BeamWire.UnsignedTag, 1);
                owner.Operand(BeamWire.UnsignedTag, 1);
                EmitBranchCall(convert, at);
                product();
                owner.EmitFrameReturn(1);

                Mark(bad);
                EmitLiteralRaise(reject, 2);
            };
        }

        private bool HasSuffixListResult(Expr.Call read)
        {
            if (DirectiveTarget(read) is not { Clauses: [{ Body: Expr.Call producer }] })
            {
                return false;
            }

            return producer is { DynamicRemote: false, Function: AutoImportNames.BinaryToList, Arguments.Count: 1 }
                    && owner.ResolvesErlangBif(producer)
                || DirectiveTarget(producer) is { } scan && ReadModeScan(scan) is { } plan
                    && plan.Finish is { Module: ListModuleNames.Module, Function: ListModuleNames.Reverse };
        }

        private BeamSourceLocation ReadSuffix(Expr.Call read, Term options)
        {
            EmitScanSuffix(
                0,
                0,
                1,
                XRegisterTag
            );
            owner.EmitConstant(options, 1);

            return EmitBranchCall(read, location);
        }

        private Action<int>? ReadSuffixResult(Expr body, Pattern.Variable input, Pattern.Variable tail)
        {
            if (body is Expr.Sequence
                {
                    Items: [
                    Expr.Match
                    {
                        Pattern: Pattern.Variable items,
                        Value: Expr.Call { Arguments: [Expr.Variable source, var setting] } read
                    },
                    Expr.Match
                    {
                        Pattern: Pattern.Variable produced,
                        Value: Expr.Call { Arguments: [Expr.Variable argument] } action
                    },
                    var output]
                }
                && ReadFoldTuple(output) is { } tuple
                && DistinctBindings(
                    input,
                    tail,
                    items,
                    produced
                ) && source.Name == tail.Name && argument.Name == items.Name
                && TryFoldSourceConstant(setting, out var settings) && BindActionCall(ref read) && BindActionCall(ref action)
                && ReadSuffixProduct(
                    tuple,
                    produced.Name,
                    null,
                    null,
                    null
                ) is { } terminal)
            {
                return _ =>
                {
                    EmitFrameAllocation(1, 0);
                    var at = ReadSuffix(read, settings);
                    EmitBranchCall(action, at);
                    terminal();
                    owner.EmitFrameReturn(0);
                };
            }

            if (body is not Expr.Case
                {
                    Value: Expr.Call { Arguments: [Expr.Variable bytes, var mode] } parse,
                    Clauses: [
                    {
                        Guard: null, Patterns: [Pattern.List { Items: [Pattern.Variable first, Pattern.Variable second], Tail: Pattern.Variable rest }],
                        Body: Expr.Sequence
                        {
                            Items: [
                            Expr.Match { Pattern: Pattern.Variable extra, Value: Expr.Call { Arguments: [Expr.Variable suffix] } consume },
                            var final]
                        }
                    },
                    { Guard: null, Patterns: [Pattern.List { Items: [var head], Tail: { } unused }], Body: var incomplete },
                    { Guard: null, Patterns: [var ignored], Body: var missing }]
                }
                || ReadFoldTuple(final) is not { } result
                || !DistinctBindings(
                    input,
                    tail,
                    first,
                    second,
                    rest,
                    extra
                ) || bytes.Name != tail.Name || suffix.Name != rest.Name
                || !IsEffectWildcard(ignored) || !Unused(head) || !Unused(unused)
                || head is Pattern.Variable h && unused is Pattern.Variable t && !IsWildcard(h) && h.Name == t.Name
                || ReadLiteralRaise(incomplete) is not { } shortList || ReadLiteralRaise(missing) is not { } empty
                || !TryFoldSourceConstant(mode, out var options) || !BindActionCall(ref parse) || !BindActionCall(ref consume)
                || result.Items.OfType<Expr.Call>().ToArray() is not [Expr.Call { Arguments: [Expr.Variable field] } convert]
                || field.Name != second.Name || !BindActionCall(ref convert)
                || ReadSuffixProduct(
                    result,
                    null,
                    extra.Name,
                    first.Name,
                    result.Items.OfType<Expr.Call>().Single()
                ) is not { } product)
            {
                return null;
            }

            return _ =>
            {
                int one = Label();
                int none = Label();
                EmitFrameAllocation(1, 2);
                EmitFrameInitialization(0, 2);
                var at = ReadSuffix(parse, options);
                owner.EmitNonemptyList(0, none);
                owner.EmitListParts(
                    0,
                    YRegisterTag,
                    1,
                    XRegisterTag,
                    0
                );
                owner.EmitNonemptyList(0, one);
                owner.EmitListParts(
                    0,
                    YRegisterTag,
                    0,
                    XRegisterTag,
                    0
                );
                at = EmitBranchCall(consume, at);
                owner.Op(Swap, YRegisterTag, 0);
                owner.Operand(XRegisterTag, 0);
                EmitBranchCall(convert, at);
                product();
                owner.EmitFrameReturn(2);

                Mark(one);
                EmitLiteralRaise(shortList, 2);
                Mark(none);
                EmitLiteralRaise(empty, 2);
            };

            bool Unused(Pattern pattern) => IsEffectWildcard(pattern)
                || pattern is Pattern.Variable variable && variable.Name != input.Name && variable.Name != tail.Name;
        }

        private Action? ReadSuffixProduct(
            Expr.Tuple tuple,
            string? current,
            string? saved,
            string? earlier,
            Expr.Call? projection
        )
        {
            var fields = new List<Action>();
            foreach (var item in tuple.Items)
            {
                if (ReferenceEquals(item, projection) || item is Expr.Variable result && result.Name == current)
                {
                    fields.Add(() => owner.Operand(XRegisterTag, 0));
                }
                else if (item is Expr.Variable field && field.Name == saved)
                {
                    fields.Add(() => owner.Operand(YRegisterTag, 0));
                }
                else if (item is Expr.Variable prior && prior.Name == earlier)
                {
                    fields.Add(() => owner.Operand(YRegisterTag, 1));
                }
                else if (TryFoldSourceConstant(item, out var constant))
                {
                    fields.Add(() => owner.LiteralOperand(constant));
                }
                else
                {
                    return null;
                }
            }

            return () =>
            {
                EmitOwnedRecordHeap(fields.Count + 1, 1);
                owner.EmitTupleHeader(XRegisterTag, fields.Count);
                foreach (var emit in fields)
                {
                    emit();
                }
            };
        }

        private bool TryEmitUnaryBinaryLiteralDispatch(FunctionDefinition function)
        {
            if (TryEmitBinaryResultColumns(function))
            {
                return true;
            }

            if (function.Arity != 1 || function.Clauses.Count < 3)
            {
                return false;
            }

            Clause last = function.Clauses[^1];
            Term? fallback = null;
            if (last.Guard is null && HasUnconditionalParameters(last)
                && !AttributeLiteral.TryNormalizeConstant(last.Body, out fallback))
            {
                return false;
            }

            var alternatives = new List<UnaryBinaryLeaf>();
            foreach (Clause clause in function.Clauses.Take(function.Clauses.Count - (fallback is null ? 0 : 1)))
            {
                if (clause is not { Guard: null, Patterns: [var pattern] }
                    || ReadBinaryLiteral(pattern) is not { Length: > 0 } bytes
                    || !AttributeLiteral.TryNormalizeConstant(clause.Body, out Term result))
                {
                    return false;
                }

                alternatives.Add(new(bytes, result));
            }

            if (alternatives.Count < 3 || alternatives.Count >= FirstUnsqueezedClauseCount
                || ReadUnaryBinaryNode(alternatives.ToArray(), 0) is not { } node)
            {
                return false;
            }

            int context = fallback is null ? 1 : 0;
            int functionInfo = owner.nextLabel - 2;
            int miss = owner.nextLabel + node.LabelCount;
            owner.Op(StartBinaryMatch, LabelTag, fallback is null ? functionInfo : miss);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 1);
            owner.Operand(XRegisterTag, context);
            if (fallback is null)
            {
                owner.Op(GetBinaryPosition, XRegisterTag, context);
                owner.Operand(XRegisterTag, 0);
                owner.Operand(BeamWire.UnsignedTag, context + 1);
            }

            EmitUnaryBinaryNode(node, context, miss);
            Mark(Label());
            if (fallback is not null)
            {
                owner.EmitConstant(fallback, 0);
                owner.instructions.WriteByte(Return);
            }
            else
            {
                owner.Op(SetBinaryPosition, XRegisterTag, context);
                owner.Operand(XRegisterTag, 0);
                owner.Op(GetBinaryTail, XRegisterTag, context);
                owner.Operand(XRegisterTag, 0);
                owner.Operand(BeamWire.UnsignedTag, context + 1);
                JumpTo(functionInfo);
            }

            return true;
        }

        private static UnaryBinaryNode? ReadUnaryBinaryNode(UnaryBinaryLeaf[] alternatives, int start)
        {
            byte[] first = alternatives[0].Bytes;
            if (alternatives.Length == 1)
            {
                return new(
                    first[start..],
                    0,
                    alternatives[0].Result,
                    [],
                    alternatives[0].Tests
                );
            }

            // beam_core_to_ssa:squeeze_clauses groups adjacent literal segments at each depth.
            int limit = alternatives.Min(alternative => alternative.Bytes.Length);
            int offset = start;
            while (offset < limit)
            {
                int remaining = limit - offset;
                int width = SqueezedByteCount(remaining);
                int key = ReadUnaryBinaryKey(first, offset, width);
                var groups = alternatives.GroupBy(alternative => ReadUnaryBinaryKey(alternative.Bytes, offset, width))
                    .OrderByDescending(group => group.Key)
                    .ToArray();
                if (groups.Length != 1)
                {
                    var children = new List<(int Key, UnaryBinaryNode Node)>();
                    foreach (var group in groups)
                    {
                        if (ReadUnaryBinaryNode(group.ToArray(), offset + width) is not { } child)
                        {
                            return null;
                        }

                        children.Add((group.Key, child));
                    }

                    return new(
                        first[start..offset],
                        width,
                        null,
                        children.ToArray()
                    );
                }

                offset += width;
            }

            // Equal patterns and ending-vs-continuing alternatives have their own clause order.
            return null;
        }

        private static int SqueezedByteCount(int remaining) =>
            remaining > MaxSqueezedByteCount ? 2 : remaining;

        private static int ReadUnaryBinaryKey(byte[] bytes, int offset, int width)
        {
            int key = 0;
            for (int index = offset; index < offset + width; index++)
            {
                key = (key << BitSyntaxDefaults.BinaryUnit) | bytes[index];
            }

            return key;
        }

        private void EmitUnaryBinaryNode(
            UnaryBinaryNode node,
            int context,
            int failure,
            int? selector = null
        )
        {
            ReadOnlySpan<byte> prefix = node.Prefix;
            int prefixBits = prefix.Length * BitSyntaxDefaults.BinaryUnit;
            if (prefixBits > MaxEnsuredStringBits)
            {
                owner.EmitBinaryString(prefix, failure, context);
                prefix = [];
                prefixBits = 0;
            }

            int equalities = (prefixBits + MaximumEqualityCommandBits - 1) / MaximumEqualityCommandBits;
            int keyBits = node.KeyWidth * BitSyntaxDefaults.BinaryUnit;
            bool leaf = node.Result is not null;
            EmitBitMatchHeader(
                context,
                failure,
                equalities * 4 + (leaf ? 2 : 9),
                prefixBits + keyBits,
                leaf ? null : BitSyntaxDefaults.NumericUnit
            );
            if (prefixBits > 0)
            {
                EmitFixedBitEquality(prefixBits, new BigInteger(prefix, isUnsigned: true, isBigEndian: true));
            }
            if (node.Result is { } value)
            {
                if (selector is int key && node.Tests is { } tests)
                    EmitRemainingLiteralTests(tests, key, failure);

                owner.EmitConstant(value, 0);
                owner.instructions.WriteByte(Return);

                return;
            }

            int register = selector ?? context + 1;
            owner.Operand(AtomTag, owner.Intern("integer"));
            owner.Operand(BeamWire.UnsignedTag, context + 1);
            owner.Operand(AtomTag, NilAtomIndex);
            owner.Operand(BeamWire.UnsignedTag, keyBits);
            owner.Operand(BeamWire.UnsignedTag, 1);
            owner.Operand(XRegisterTag, register);
            EmitBinarySelect(
                node.Children.Select(child => (child.Key, 1 + child.Node.LabelCount)),
                node.KeyWidth,
                register,
                failure
            );
            foreach (var child in node.Children)
            {
                Mark(Label());
                EmitUnaryBinaryNode(
                    child.Node,
                    context,
                    failure,
                    selector
                );
            }
        }


        // Constructor discrimination can move ahead of the other columns
        // when keys are disjoint and the default does not use the selector.
        // Only bs_start_match3 failure enters scalar selection. A malformed
        // binary is already known to be outside the scalar domain.
        private bool TryEmitMixedLiteralColumn(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || owner.IsDeclaredNative((function.Name, function.Arity)) || function.Arity < 2 || function.Arity >= FirstReservedXRegister
                || function.Clauses is not [_, _, _, _, .., { Guard: null, Patterns: var defaults, Body: Expr.Call { Arguments: [var arg] } fallback }]
                || !IndependentVariables(defaults) || !TryResolveOrdinaryCallTarget(fallback, out var target, allowControlTransfer: true)
                || target is not null && IsTrappingTailBif(target, fallback.Function, fallback.Arguments.Count)
                || !TryFoldSourceConstant(arg, out var reason))
                return false;

            int selector = -1;
            var binary = new List<UnaryBinaryLeaf>();
            var scalar = new Dictionary<Term, (Term Result, Term[] Tests)>();
            foreach (var row in function.Clauses.SkipLast(1))
            {
                if (row.Guard is not null)
                    return false;

                for (int i = 0; i < row.Patterns.Count; i++)
                {
                    if (row.Patterns[i] is Erlang.Pattern.Literal { Value: Atom or Integer })
                        continue;

                    if (selector >= 0 && selector != i || ReadBinaryLiteral(row.Patterns[i]) is not { Length: > 0 })
                        return false;

                    selector = i;
                }
            }

            if (selector < 0)
                return false;

            foreach (var row in function.Clauses.SkipLast(1))
            {
                if (!TryFoldSourceConstant(row.Body, out var result))
                    return false;

                var tests = row.Patterns.Where((_, i) => i != selector).Cast<Erlang.Pattern.Literal>().Select(literal => literal.Value).ToArray();
                if (ReadBinaryLiteral(row.Patterns[selector]) is { } bytes)
                    binary.Add(new(bytes, result, tests));
                else if (row.Patterns[selector] is not Erlang.Pattern.Literal { Value: Integer key } || !scalar.TryAdd(key, (result, tests)))
                    return false;
            }

            if (binary.Count < 2 || binary.Count >= FirstUnsqueezedClauseCount || scalar.Count < 2
                || ReadUnaryBinaryNode(binary.ToArray(), 0) is not { } root)
                return false;

            int context = function.Arity;
            int other = owner.nextLabel + root.LabelCount;
            int failure = other + 1 + scalar.Count;
            owner.Op(StartBinaryMatch, LabelTag, other);
            owner.Operand(XRegisterTag, selector);
            owner.Operand(BeamWire.UnsignedTag, context);
            owner.Operand(XRegisterTag, context);
            EmitUnaryBinaryNode(
                root,
                context,
                failure,
                selector
            );
            Mark(Label());
            var ordered = scalar.OrderByDescending(pair => ((Integer)pair.Key).Value).Select(pair =>
                (pair.Key, pair.Value, Destination: Label())).ToArray();
            EmitLiteralBranches(selector, failure, ordered.Select(row => (row.Key, row.Destination)).ToArray());
            foreach (var row in ordered)
            {
                Mark(row.Destination);
                EmitRemainingLiteralTests(row.Value.Tests, selector, failure);
                owner.EmitLiteralReturn(row.Value.Result);
            }

            Mark(Label());
            owner.EmitConstant(reason, 0);
            EmitPreparedTail(fallback with { Module = target }, location);

            return true;
        }

        private void EmitRemainingLiteralTests(Term[] tests, int selector, int failure)
        {
            for (int i = 0; i < tests.Length; i++)
            {
                owner.Op(ExactEqualTest, LabelTag, failure);
                owner.Operand(XRegisterTag, i < selector ? i : i + 1);
                owner.LiteralOperand(tests[i]);
            }
        }
    }
}
