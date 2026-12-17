using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitAcquiredResult(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable a, Erlang.Pattern.Variable b],
                    Body: Expr.Case
                    {
                        Value: Expr.Call source, Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple
                            {
                                Items: [
                                Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable handle]
                            }],
                            Body: Expr.Sequence
                            {
                                Items: [var operation, Expr.Match
                                {
                                    Pattern: Erlang.Pattern.Literal expected, Value: Expr.Call close
                                } check, .., Expr.Literal done]
                            } sequence
                        },
                        { Guard: null, Patterns: [var any], Body: Expr.Literal error }]
                    }
                }]
                || !DistinctBindings(a, b, handle) || !IsWildcard(any) || !TryResolveOrdinaryCallTarget(source, out _)
                || !MatchesVariables(close.Arguments, handle) || !TryResolveOrdinaryCallTarget(close, out _)
                || check.SourceLine <= 0)
            {
                return false;
            }

            if (sequence.Items.Count == 3 && operation is Expr.Call consume
                && MatchesVariables(source.Arguments, b) && MatchesVariables(consume.Arguments, a, handle)
                && TryResolveOrdinaryCallTarget(consume, out _) && expected.Value.Equals(done.Value))
            {
                int rejected = Label();
                int bad = Label();
                EmitFrameAllocation(2, 2);
                EmitFrameInitialization(0, 1);
                SaveOutgoingX(0, 1);
                owner.MoveToX0(XRegisterTag, 1);
                var at = Acquire(rejected);
                ReloadOutgoingY(0, 1);
                ReloadOutgoingY(1, 0);
                owner.MoveRegister(
                    YRegisterTag,
                    0,
                    YRegisterTag,
                    1
                );
                EmitRangeTrim(1, 1);
                at = EmitBranchCall(consume, at);
                ReloadOutgoingY(0, 0);
                EmitRangeTrim(1, 0);
                at = EmitBranchCall(close, at);
                Check(bad);
                owner.EmitFrameReturn(0);
                Reject(rejected, 2);
                Mark(bad);
                if (check.SourceLine != at.Line)
                {
                    owner.EmitLine(new(check.PreprocessorFile ?? location.File, check.SourceLine));
                }
                owner.Op(BadMatch, XRegisterTag, 0);

                return true;
            }

            if (sequence.Items is not [Expr.Match
                {
                    Pattern: Erlang.Pattern.Variable result,
                    Value: Expr.Call { Arguments: [Expr.Variable item, var first, var second, var third] } process
                },
                    _, Expr.Call publish, _]
                || !DistinctBindings(
                    a,
                    b,
                    handle,
                    result
                ) || !TryResolveOrdinaryCallTarget(process, out _)
                || !TryResolveOrdinaryCallTarget(publish, out _) || !MatchesVariables(
                    publish.Arguments,
                    b,
                    a,
                    result
                )
                || source.Arguments is not [Expr.Variable input, var settings] || input.Name != a.Name || item.Name != handle.Name
                || !TryFoldSourceConstant(settings, out var options) || !TryFoldSourceConstant(first, out var x)
                || !TryFoldSourceConstant(second, out var y) || !TryFoldSourceConstant(third, out var z))
            {
                return false;
            }

            int failed = Label();
            int violation = Label();
            EmitBranchFrame(2, 1);
            owner.EmitConstant(options, 1);
            var previous = Acquire(failed);
            owner.EmitConstant(y, 2);
            owner.EmitConstant(x, 1);
            owner.EmitConstant(z, 3);
            ReloadOutgoingY(0, 0);
            previous = EmitBranchCall(process, previous);
            owner.Op(Swap, YRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            previous = EmitBranchCall(close, previous);
            Check(violation);
            ReloadOutgoingY(0, 2);
            ReloadOutgoingY(2, 1);
            ReloadOutgoingY(1, 0);
            EmitRangeTrim(3, 0);
            EmitBranchCall(publish, previous);
            owner.EmitConstant(done.Value, 0);
            owner.EmitFrameReturn(0);
            Reject(failed, 3);
            EmitRowFailure(
                violation,
                check,
                XRegisterTag,
                0
            );

            return true;

            BeamSourceLocation Acquire(int miss)
            {
                var at = EmitBranchCall(source, location);
                owner.EmitRecordTest(
                    miss,
                    XRegisterTag,
                    0,
                    tag,
                    2
                );
                EmitSavedTupleField(
                    XRegisterTag,
                    0,
                    1,
                    0
                );

                return at;
            }

            void Check(int bad)
            {
                owner.Op(ExactEqualTest, LabelTag, bad);
                owner.Operand(XRegisterTag, 0);
                owner.LiteralOperand(expected.Value);
            }

            void Reject(int label, int slots)
            {
                Mark(label);
                owner.EmitConstant(error.Value, 0);
                owner.EmitFrameReturn(slots);
            }
        }

        private bool TryEmitDiscardedExhaustiveResult(FunctionDefinition function, int failure)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || function.Clauses is not [
                { Guard: null, Patterns: [var nil, Erlang.Pattern.Variable], Body: Expr.Literal stop },
                {
                    Guard: null, Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Variable item], Tail: Erlang.Pattern.Variable rest },
                        Erlang.Pattern.Variable context], Body: Expr.Sequence
                        {
                            Items: [
                            Expr.Case { Value: Expr.Call visit, Clauses: var rows }, Expr.Call next]
                        }
                }]
                || !IsEmptyListPattern(nil) || !DistinctBindings(item, rest, context)
                || !MatchesVariables(visit.Arguments, item, context) || !MatchesVariables(next.Arguments, rest, context)
                || !TryResolveOrdinaryCallTarget(visit, out _) || !TryResolveOrdinaryCallTarget(next, out _)
                || rows.Any(row => row is not { Guard: null, Patterns: [Erlang.Pattern.Literal], Body: Expr.Literal }))
            {
                return false;
            }
            var accepted = rows.Select(row => ((Erlang.Pattern.Literal)row.Patterns[0]).Value).ToHashSet();
            if (!HasFixedCallResult(visit, expression => expression is Expr.Literal value && accepted.Contains(value.Value)))
            {
                return false;
            }

            int end = Label();
            owner.EmitNonemptyList(0, end);
            EmitFrameAllocation(2, 2);
            SaveOutgoingX(1, 1);
            owner.EmitListParts(
                0,
                XRegisterTag,
                0,
                YRegisterTag,
                0
            );
            var at = EmitBranchCall(visit, location);
            ReloadOutgoingY(1, 1);
            ReloadOutgoingY(0, 0);
            EmitRetiredBranch(next, 2, at);
            Mark(end);
            owner.EmitNilTest(XRegisterTag, 0, failure);
            owner.EmitLiteralReturn(stop.Value);

            return true;
        }

        private bool TryEmitOptionalResultChain(FunctionDefinition function)
        {
            if (recursiveClosure is not null || !CanUseEntryTypeFacts() || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input], Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match { Pattern: Erlang.Pattern.Variable binding, Value: var source }, var body]
                    }
                }]
                || !DistinctBindings(input, binding) || !TryFoldSourceConstant(source, out var constant))
            {
                return false;
            }
            var stages = new List<Action<int, bool, bool>>();
            while (body is Expr.Case decision)
            {
                if (decision is not
                    {
                        Value: Expr.Call { Arguments: [var first, var second, Expr.Variable subject] } read, Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple
                            {
                                Items: [
                            Erlang.Pattern.Literal { Value: Atom outer }, Erlang.Pattern.Tuple
                                {
                                    Items: [
                                Erlang.Pattern.Literal { Value: Atom inner }, Erlang.Pattern.Variable field]
                                }]
                            }],
                            Body: Expr.Call { Arguments: [var value, Expr.Variable opts] } consume
                        },
                        { Guard: null, Patterns: [var miss], Body: var next }]
                    }
                    || !IsWildcard(miss) || !DistinctBindings(input, binding, field) || subject.Name != input.Name || opts.Name != binding.Name
                    || !TryFoldSourceConstant(first, out var key) || !TryFoldSourceConstant(second, out var position)
                    || !TryResolveOrdinaryCallTarget(read, out _) || !TryResolveOrdinaryCallTarget(consume, out _))
                {
                    return false;
                }
                Func<BeamSourceLocation, BeamSourceLocation> transform;
                if (value is Expr.Variable direct && direct.Name == field.Name)
                {
                    transform = at => at;
                }
                else if (value is Expr.Call { Arguments: [Expr.Variable target, var suffix] } convert && target.Name == field.Name
                    && TryResolveOrdinaryCallTarget(convert, out _) && TryFoldSourceConstant(suffix, out var tail))
                {
                    transform = at =>
                    {
                        owner.EmitConstant(tail, 1);

                        return EmitBranchCall(convert, at);
                    };
                }
                else
                {
                    return false;
                }

                stages.Add((alternative, start, last) =>
                {
                    owner.EmitConstant(position, 1);
                    if (start)
                    {
                        owner.MoveRegister(
                            XRegisterTag,
                            0,
                            XRegisterTag,
                            2
                        );
                    }
                    else
                    {
                        ReloadOutgoingY(0, 2);
                    }
                    if (last)
                    {
                        owner.EmitSlotKills([0]);
                    }
                    owner.EmitConstant(key, 0);
                    var at = EmitBranchCall(read, location);
                    owner.EmitRecordTest(
                        alternative,
                        XRegisterTag,
                        0,
                        outer,
                        2
                    );
                    owner.EmitTuplePart(0, 1, 0);
                    owner.EmitRecordTest(
                        alternative,
                        XRegisterTag,
                        0,
                        inner,
                        2
                    );
                    owner.EmitTuplePart(0, 1, 0);
                    at = transform(at);
                    owner.EmitConstant(constant, 1);
                    EmitRetiredBranch(consume, 1, at);
                    Mark(alternative);
                });
                body = next;
            }
            if (stages.Count < 2 || body is not Expr.Call { Arguments: [var fallback, Expr.Variable shared] } finish
                || !TryFoldSourceConstant(fallback, out var defaultValue) || shared.Name != binding.Name
                || !TryResolveOrdinaryCallTarget(finish, out _))
            {
                return false;
            }

            EmitFrameAllocation(1, 1);
            SaveOutgoingX(0, 0);
            for (int i = 0; i < stages.Count; ++i)
            {
                stages[i](Label(), i == 0, i + 1 == stages.Count);
            }
            owner.EmitConstant(constant, 1);
            owner.EmitConstant(defaultValue, 0);
            EmitRetiredBranch(finish, 1, location);

            return true;
        }
    }
}
