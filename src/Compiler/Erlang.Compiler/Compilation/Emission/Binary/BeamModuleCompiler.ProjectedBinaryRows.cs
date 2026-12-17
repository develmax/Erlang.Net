using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record TwoInputs(
            EntryCall[] Classify,
            EntryCall[] Transform,
            string First,
            string Second,
            Expr[] Rest,
            HashSet<string> Names
        );

        private TwoInputs? ReadTwoInputs(
            Expr body,
            Erlang.Pattern.Variable first,
            Erlang.Pattern.Variable second,
            params Erlang.Pattern.Variable[] extra
        )
        {
            var names = new HashSet<string>(StringComparer.Ordinal);
            if (!BindOnce(names, [first, second, .. extra]) || body is not Expr.Sequence
                {
                    Items: [Expr.Match { Pattern: Erlang.Pattern.Variable tag, Value: var classify }, ..]
                } sequence || !BindOnce(names, tag) || ReadProjectionChain(classify, first.Name) is not { } initial)
            {
                return null;
            }

            int index = 1;
            string input = second.Name;
            var transform = new List<EntryCall>();
            while (index < sequence.Items.Count
                && sequence.Items[index] is Expr.Match { Pattern: Erlang.Pattern.Variable result, Value: var conversion }
                && ReadProjectionChain(conversion, input) is { } steps)
            {
                if (!BindOnce(names, result))
                {
                    return null;
                }

                transform.AddRange(steps);
                input = result.Name;
                index++;
            }

            return transform.Count == 0 ? null
                : new(
                    initial,
                    transform.ToArray(),
                    tag.Name,
                    input,
                    sequence.Items.Skip(index).ToArray(),
                    names
                );
        }

        private sealed record ExactPairStep(
            Expr.Match Match,
            EntryCall[] Prefix,
            Expr.Call Split,
            Term Separator
        );

        private (ExactPairStep[] Steps, EntryCall[] Final)? ReadExactPairSteps(TwoInputs inputs, string input)
        {
            if (inputs.Rest is not [.., Expr.Tuple
                {
                    Items: [
                Expr.Variable first, Expr.Variable second, Expr.Tuple { Items: [Expr.Variable kept, var final] }]
                }]
                || first.Name != inputs.First || second.Name != inputs.Second || inputs.Rest.Length < 2)
            {
                return null;
            }

            var steps = new List<ExactPairStep>();
            for (int i = 0; i < inputs.Rest.Length - 1; i++)
            {
                bool last = i == inputs.Rest.Length - 2;
                if (inputs.Rest[i] is not Expr.Match
                    {
                        Pattern: Erlang.Pattern.List { Items: [var head, Erlang.Pattern.Variable tail], Tail: null },
                        Value: Expr.Call { Arguments: [var source, var argument] } split
                    } match
                    || !TryResolveOrdinaryCallTarget(split, out var module)
                    || !TryFoldSourceConstant(argument, out var separator)
                    || !BindOnce(inputs.Names, tail))
                {
                    return null;
                }

                if (last)
                {
                    if (head is not Erlang.Pattern.Variable name || name.Name != kept.Name || !BindOnce(inputs.Names, name))
                    {
                        return null;
                    }
                }
                else if (!IsEffectWildcard(head))
                {
                    return null;
                }

                EntryCall[]? prefix = source is Expr.Variable value && value.Name == input ? [] : ReadProjectionChain(source, input);
                if (prefix is null)
                {
                    return null;
                }

                steps.Add(new(
                    match,
                    prefix,
                    split with { Module = module },
                    separator
                ));
                input = tail.Name;
            }

            return ReadProjectionChain(final, input) is { } finish ? (steps.ToArray(), finish) : null;
        }

        private bool TryEmitProjectedBinaryRows(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable a, Erlang.Pattern.List
                    {
                        Items: [BitPattern { Segments: [.., var end] } bits, Erlang.Pattern.Variable line], Tail: Erlang.Pattern.Variable rest
                    }], Body: var matched
                },
                { Guard: null, Patterns: [Erlang.Pattern.Variable b, Erlang.Pattern.Variable all], Body: var other }]
                || ReadBinaryTailBinding(end) is not { } ignored || !IsEffectWildcard(ignored)
                || ReadBinaryLiteral(bits with { Segments = bits.Segments.SkipLast(1).ToArray() }) is not { Length: > 0 } bytes
                || ReadTwoInputs(
                    matched,
                    a,
                    rest,
                    line
                ) is not { } selected
                || ReadExactPairSteps(selected, line.Name) is not { } split
                || ReadTwoInputs(other, b, all) is not
                {
                    Rest: [Expr.Case
                    {
                        Value: Expr.Variable selector, Clauses: [
                        { Guard: null, Patterns: [Erlang.Pattern.Literal marker], Body: Expr.Call { Arguments: [Expr.Variable decoded] } convert },
                        {
                            Guard: null, Patterns: [var wildcard], Body: Expr.Tuple
                            {
                                Items: [
                                Expr.Variable tag, Expr.Variable value, var constant]
                            }
                        }]
                    }]
                } fallback
                || selector.Name != fallback.First || tag.Name != fallback.First
                || decoded.Name != fallback.Second || value.Name != fallback.Second || !IsEffectWildcard(wildcard)
                || !TryResolveOrdinaryCallTarget(convert, out var target) || !TryFoldSourceConstant(constant, out var last))
            {
                return false;
            }

            int retry = Label();
            int wrap = Label();
            var failures = split.Steps.Select(_ => Label()).Reverse().ToArray();
            owner.EmitNonemptyList(1, retry);
            owner.EmitListParts(
                1,
                XRegisterTag,
                2,
                XRegisterTag,
                3
            );
            OpenBinaryRow(
                2,
                4,
                2,
                retry
            );
            owner.EmitBinaryString(bytes, retry, 2);
            EmitBitMatchHeader(
                2,
                retry,
                3,
                0,
                BitSyntaxDefaults.BinaryUnit
            );
            owner.EmitNonemptyList(3, retry);
            EmitFrameAllocation(4, 3);
            EmitFrameInitialization(0, 1);
            owner.EmitListParts(
                3,
                YRegisterTag,
                2,
                YRegisterTag,
                1
            );
            var at = Evaluate(selected, 1);
            SwapResult(2);

            // Preserve the whole result in X0 through both cons tests and
            // the final nil test. Only the last split keeps the first item.
            for (int i = 0; i < split.Steps.Length; i++)
            {
                var step = split.Steps[i];
                if (i > 0 && step.Prefix.Length > 0)
                {
                    owner.MoveToX0(XRegisterTag, 2);
                }

                at = EmitProjectionChain(step.Prefix, at);
                owner.EmitConstant(step.Separator, 1);
                if (i > 0 && step.Prefix.Length == 0)
                {
                    owner.MoveToX0(XRegisterTag, 2);
                }

                at = EmitBranchCall(step.Split, at);
                owner.EmitNonemptyList(0, failures[i]);
                if (i + 1 == split.Steps.Length)
                {
                    owner.EmitListParts(
                        0,
                        YRegisterTag,
                        0,
                        XRegisterTag,
                        1
                    );
                }
                else
                {
                    owner.Op(GetTail, XRegisterTag, 0);
                    owner.Operand(XRegisterTag, 1);
                }

                owner.EmitNonemptyList(1, failures[i]);
                owner.EmitListParts(
                    1,
                    XRegisterTag,
                    2,
                    XRegisterTag,
                    1
                );
                owner.EmitNilTest(XRegisterTag, 1, failures[i]);
            }

            owner.MoveToX0(XRegisterTag, 2);
            EmitProjectionChain(split.Final, at);
            EmitOwnedRecordHeap(3 + 4, 1);
            owner.EmitTagMatchTuple(0, (YRegisterTag, 0), (XRegisterTag, 0));
            owner.EmitTagMatchTuple(
                0,
                (YRegisterTag, 1),
                (YRegisterTag, 2),
                (XRegisterTag, 0)
            );
            owner.EmitFrameReturn(3);

            Mark(retry);
            EmitFrameAllocation(2, 1);
            SaveOutgoingX(1, 0);
            at = Evaluate(fallback, 0);
            owner.Op(ExactEqualTest, LabelTag, wrap);
            EmitLiteralRowResult(fallback.Classify[^1].Call, YRegisterTag, 0);
            owner.LiteralOperand(marker.Value);
            EmitPreparedFrameTail(new EntryCall(
                convert,
                target,
                [],
                []
            ), at, 1);
            Mark(wrap);
            EmitOwnedRecordHeap(4, 1);
            owner.EmitTupleHeader(XRegisterTag, 3);
            owner.Operand(YRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(last);
            owner.EmitFrameReturn(1);

            for (int i = failures.Length - 1; i >= 0; i--)
            {
                Mark(failures[i]);
                var match = split.Steps[i].Match;
                if (match.SourceLine != 0)
                {
                    owner.EmitLine(new(match.PreprocessorFile ?? location.File, match.SourceLine));
                }

                owner.Op(BadMatch, XRegisterTag, 0);
            }

            return true;

            BeamSourceLocation Evaluate(TwoInputs plan, int slot)
            {
                var current = EmitProjectionChain(plan.Classify);
                SwapResult(slot);

                return EmitProjectionChain(plan.Transform, current);
            }

            void SwapResult(int slot)
            {
                owner.Op(Swap, YRegisterTag, slot);
                owner.Operand(XRegisterTag, 0);
            }
        }
    }
}
