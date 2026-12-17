using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record NoticeLookup(
            Expr.Call Read,
            Term? Suffix,
            Term Missing,
            NestedNotice Notice,
            Atom Detail,
            Atom Outer,
            Erlang.Pattern.Variable Output
        );

        private NoticeLookup? ReadNoticeLookup(Expr.Case choice, Erlang.Pattern.Variable key)
        {
            if (choice is not
                {
                    Value: Expr.Call { Arguments: [var input] } lookup,
                    Clauses: [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Literal missing],
                        Body: Expr.Sequence
                        {
                            Items: [var report, Expr.Tuple { Items: [Expr.Literal { Value: Atom outer }, var result] }]
                        }
                    },
                    { Guard: null, Patterns: [Erlang.Pattern.Variable output] }
                    ]
                }
                || !TryResolveOrdinaryCallTarget(lookup, out var target)
                || ReadNestedNotice(report) is not { Input: Expr.Variable source, Items: [var detail] } notice
                || source.Name != key.Name)
            {
                return null;
            }

            Term? suffix = null;
            if (input is Expr.Tuple { Items: [Expr.Variable original, var field] }
                && original.Name == key.Name && AttributeLiteral.TryNormalizeConstant(field, out var value))
            {
                suffix = value;
            }
            else if (input is not Expr.Variable plain || plain.Name != key.Name)
            {
                return null;
            }

            if (detail is not Expr.Tuple { Items: [Expr.Literal { Value: Atom reason }, var printed] }
                || result is not Expr.Tuple { Items: [Expr.Literal { Value: Atom tag }, var returned] }
                || !tag.Equals(reason) || !SameInput(printed) || !SameInput(returned))
            {
                return null;
            }

            return new(
                lookup with { Module = target },
                suffix,
                missing.Value,
                notice,
                reason,
                outer,
                output
            );

            bool SameInput(Expr arg) => suffix is null
                ? arg is Expr.Variable variable && variable.Name == key.Name
                : arg is Expr.Tuple { Items: [Expr.Variable variableKey, var tail] } && variableKey.Name == key.Name
                    && AttributeLiteral.TryNormalizeConstant(tail, out var literal)
                    && TermOrder.Compare(suffix, literal, exact: true) == 0;
        }

        private bool TryEmitGuardedNoticeLookups(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not
                [{ Guard: null, Patterns: [Erlang.Pattern.Variable key, ..] } row]
                || row.Patterns.Any(p => p is not Erlang.Pattern.Variable) || !DistinctBindings(row.Patterns.Cast<Erlang.Pattern.Variable>().ToArray()))
            {
                return false;
            }

            NestedNotice? before = null;
            Expr.Call? shortcut = null;
            Term? token = null;
            Expr.Call? probe = null;
            Expr body = row.Body;
            if (body is Expr.Sequence { Items: [var action, Expr.Case main] }
                && ReadNestedNotice(action) is { Input: Expr.Variable original, Items.Count: 0 } start && original.Name == key.Name)
            {
                before = start;
                body = main;
            }
            else if (body is Expr.Case
            {
                Value: Expr.Call initial,
                Clauses: [
                { Guard: null, Patterns: [var literal], Body: Expr.Call quick },
                { Guard: null, Patterns: [var other], Body: Expr.Case fallback }
                    ]
            } && IsEffectWildcard(other) && MatchesVariables(initial.Arguments, key)
                && TryResolveOrdinaryCallTarget(initial, out var target)
                && ReadClosedTuplePatternLiteral(literal) is { } expected)
            {
                token = expected;
                probe = initial with { Module = target };
                shortcut = quick;
                body = fallback;
            }
            else
            {
                return false;
            }

            var names = row.Patterns.Cast<Erlang.Pattern.Variable>().Select(p => p.Name).ToArray();
            var bound = names.ToHashSet(StringComparer.Ordinal);
            var steps = new List<NoticeLookup>();
            while (body is Expr.Case choice)
            {
                if (ReadNoticeLookup(choice, key) is not { } lookup
                    || !IsWildcard(lookup.Output) && !bound.Add(lookup.Output.Name))
                {
                    return false;
                }

                steps.Add(lookup);
                body = choice.Clauses[1].Body;
            }

            if (steps.Count == 0 || body is not Expr.Call final || IsWildcard(steps[^1].Output))
            {
                return false;
            }

            // Earlier bindings survive in lower slots than incoming arguments.
            // Only the last successful lookup can use X0 at the tail.
            string[] live = steps.SkipLast(1).Where(s => !IsWildcard(s.Output)).Select(s => s.Output.Name).ToArray();
            string[] slots = [.. live.Reverse(), .. names.Reverse()];
            if (slots.Length >= FirstReservedXRegister)
            {
                return false;
            }
            int frame = slots.Length;
            int root = frame - 1;
            var current = steps[^1].Output;
            Action<BeamSourceLocation> finish;
            if (ReadEntryCall(final, [current.Name], slots) is { } exit
                && final.Arguments.OfType<Expr.Variable>().Count(v => v.Name == current.Name) == 1)
            {
                finish = previous =>
                {
                    owner.EmitOrderedTailMoves(exit.Moves, exit.Constants, exit.SavedInputs);
                    EmitPreparedFrameTail(exit, previous, frame);
                };
            }
            else if (final.Arguments is [Expr.Variable input, Expr.Call transform, Expr.Tuple tuple, var extra]
                && input.Name == key.Name && MatchesVariables(transform.Arguments, current)
                && TryResolveOrdinaryCallTarget(transform, out var tm) && TryResolveOrdinaryCallTarget(final, out var fm)
                && AttributeLiteral.TryNormalizeConstant(extra, out var suffix)
                && tuple.Items.All(item => item is Expr.Variable variable && slots.Contains(variable.Name)))
            {
                finish = previous =>
                {
                    previous = EmitBranchCall(transform with { Module = tm }, previous);
                    EmitOwnedRecordHeap(tuple.Items.Count + 1, 1);
                    owner.EmitTupleHeader(XRegisterTag, tuple.Items.Count, 2);
                    foreach (var item in tuple.Items.Cast<Expr.Variable>())
                    {
                        owner.Operand(YRegisterTag, Array.IndexOf(slots, item.Name));
                    }
                    owner.MoveRegister(
                        XRegisterTag,
                        0,
                        XRegisterTag,
                        1
                    );
                    owner.EmitConstant(suffix, 3);
                    ReloadOutgoingY(root, 0);
                    EmitPreparedFrameTail(new(
                        final,
                        fm,
                        [],
                        []
                    ), previous, frame);
                };
            }
            else
            {
                return false;
            }

            var early = shortcut is null ? null : ReadEntryCall(shortcut, [], slots.Select((name, index) =>
                index < live.Length ? VariableScopeNames.Wildcard : name).ToArray());
            if (shortcut is not null && early is null)
            {
                return false;
            }

            EmitBranchFrame(function.Arity, live.Length);
            var at = location;
            if (before is not null)
            {
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    1
                );
                at = EmitNoticeHeader(before, at);
                owner.EmitConstant(Nil.Value, 2);
                owner.EmitConstant(before.Format, 1);
                at = EmitBranchCall(before.Sink, at);
            }
            else if (early is not null)
            {
                int next = Label();
                at = EmitBranchCall(probe!, at);
                owner.Op(ExactEqualTest, LabelTag, next);
                owner.Operand(XRegisterTag, 0);
                owner.LiteralOperand(token!);
                owner.EmitOrderedTailMoves(early.Moves, early.Constants, early.SavedInputs);
                EmitPreparedFrameTail(early, at, frame);
                Mark(next);
            }

            foreach (var step in steps)
            {
                int next = Label();
                if (step.Suffix is null)
                {
                    ReloadOutgoingY(root, 0);
                }
                else
                {
                    EmitOwnedRecordHeap(3, 0);
                    EmitLookupKey(step.Suffix, root, 0);
                }
                at = EmitBranchCall(step.Read, at);
                int save = Array.IndexOf(slots, step.Output.Name);
                if (save >= 0)
                {
                    SaveOutgoingX(0, save);
                }
                owner.Op(ExactEqualTest, LabelTag, next);
                owner.Operand(XRegisterTag, 0);
                owner.LiteralOperand(step.Missing);
                EmitMissingLookup(step, root, at);
                Mark(next);
            }
            finish(at);

            return true;
        }

        private void EmitMissingLookup(NoticeLookup step, int root, BeamSourceLocation previous)
        {
            ReloadOutgoingY(root, 1);
            if (root > 0 && step.Suffix is not null)
            {
                EmitRangeTrim(root, 1);
                root = 0;
            }

            var at = EmitNoticeHeader(step.Notice, previous);
            int words = step.Suffix is null ? 3 : 6;
            EmitOwnedRecordHeap(words + ConsHeapWords, 1);
            EmitDetail(1);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 1), null, 2);
            owner.EmitConstant(step.Notice.Format, 1);
            EmitBranchCall(step.Notice.Sink, at);
            EmitOwnedRecordHeap(words + 3, 0);
            EmitDetail(0);
            EmitWrappingPair(step.Outer, 0);
            owner.EmitFrameReturn(root + 1);

            void EmitDetail(int register)
            {
                if (step.Suffix is not null)
                {
                    EmitLookupKey(step.Suffix, root, register);
                }
                owner.EmitTupleHeader(XRegisterTag, 2, register);
                owner.LiteralOperand(step.Detail);
                owner.Operand(step.Suffix is null ? YRegisterTag : XRegisterTag, step.Suffix is null ? root : register);
            }
        }

        private void EmitLookupKey(Term term, int root, int register)
        {
            owner.EmitTupleHeader(XRegisterTag, 2, register);
            owner.Operand(YRegisterTag, root);
            owner.LiteralOperand(term);
        }
    }
}
