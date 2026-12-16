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

        private bool TryEmitUnaryBinaryLiteralDispatch(FunctionDefinition function)
        {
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
