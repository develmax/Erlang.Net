using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitMapContinuationRegions(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Arity != 2)
            {
                return false;
            }

            if (function.Clauses is [{ Guard: null, Patterns: [Erlang.Pattern.Variable first, Erlang.Pattern.Variable second] } row]
                && DistinctBindings(first, second))
            {
                return TryEmitProtectedColumnCall(row.Body, first, second);
            }

            if (function.Clauses is not [
                { Guard: null, Patterns: [Erlang.Pattern.Variable, var nil], Body: Expr.Literal stop },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input, Erlang.Pattern.Variable saved],
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match { Pattern: MapPattern pattern, Value: Expr.Call read } match,
                            Expr.Case
                        {
                            Value: Expr.Call { Arguments: [Expr.Variable selector] } check,
                            Clauses: [
                            { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom direct }], Body: Expr.Call success },
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom retry }],
                                Body: Expr.Sequence { Items: [Expr.Call effect, Expr.Call { Module: null, DynamicRemote: false } loop] }
                            }
                                ]
                        } choice
                        ]
                    }
                }
            ]
                || !IsEmptyListPattern(nil) || !MatchesVariables(read.Arguments, input) || !ReturnsCheckedMapProjection(read)
                || ReadAtomMapFields(pattern) is not { Length: > 0 } fields
                || !DistinctBindings([input, saved, .. fields.Select(pair => pair.Variable)])
                || direct.Equals(retry) || !TryResolveOrdinaryCallTarget(check, out var target)
                || loop.Function != function.Name || !MatchesVariables(loop.Arguments, input, saved))
            {
                return false;
            }

            Array.Reverse(fields);
            int tested = Array.FindIndex(fields, field => field.Variable.Name == selector.Name);
            string[] slots = [.. fields.Select(field => field.Variable.Name), saved.Name, input.Name];
            if (tested < 0 || ReadEntryCall(success, [], slots) is not { } tail || ReadEntryCall(effect, [], slots) is not { } wait)
            {
                return false;
            }

            int begin = Label();
            int repeat = Label();
            int forward = Label();
            int invalid = Label();
            int missing = Label();
            owner.EmitNilTest(XRegisterTag, 1, begin);
            owner.EmitLiteralReturn(stop.Value);
            Mark(begin);
            EmitBranchFrame(2, fields.Length);
            var at = EmitBranchCall(read, location);
            EmitKnownMapFields(
                XRegisterTag,
                0,
                missing,
                fields.Select((f, i) => (f.Key, YRegisterTag, i)).ToArray()
            );
            ReloadOutgoingY(tested, 0);
            at = EmitBranchCall(check with { Module = target }, at);
            EmitAtomMatrixSelection(0, invalid, new[] { (direct, forward), (retry, repeat) }.OrderBy(p => p.Item1, AtomDispatchOrder));
            Mark(repeat);
            owner.EmitOrderedTailMoves(wait.Moves, wait.Constants, wait.SavedInputs);
            EmitRangeTrim(fields.Length, 2);
            EmitBranchCall(wait.Call with { Module = wait.Module }, at);
            ReloadOutgoingY(0, 1);
            ReloadOutgoingY(1, 0);
            EmitPreparedFrameTail(new EntryCall(
                loop,
                null,
                [],
                []
            ), at, 2);
            Mark(forward);
            owner.EmitOrderedTailMoves(tail.Moves, tail.Constants, tail.SavedInputs);
            EmitPreparedFrameTail(tail, at, slots.Length);
            Mark(invalid);
            EmitCaseEnd(CaseSourceLocation(choice));
            EmitColumnMatchFailure(
                missing,
                match,
                XRegisterTag,
                0
            );

            return true;
        }

        private bool ReturnsCheckedMapProjection(Expr.Call call) =>
            HasOrdinaryClosedTryTarget(call) && ReadCheckedMapProjection(localFunctions[(call.Function, call.Arguments.Count)]) is not null;

        private sealed record ColumnError(
            Atom Class,
            Term[] Reasons,
            bool Tagged,
            Term Result
        );

        private static ColumnError? ReadColumnError(Expr.Try attempt, HashSet<string> bound)
        {
            if (attempt.After is not null || attempt.Catches.Count == 0)
            {
                return null;
            }

            var reasons = new List<Term>();
            Term? result = null;
            Atom? category = null;
            bool tagged = attempt.Catches.Count > 1;
            foreach (var branch in attempt.Catches)
            {
                if (branch is not
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom kind }, var shape, var trace] }]
                    }
                    || !IsEffectWildcard(trace) || category is not null && !category.Equals(kind)
                    || !AttributeLiteral.TryNormalizeConstant(branch.Body, out var value) || result is not null && !result.Equals(value))
                {
                    return null;
                }

                if (tagged && shape is Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom key }, Erlang.Pattern.Variable ignored] }
                    && !bound.Contains(ignored.Name))
                {
                    reasons.Add(key);
                }
                else if (!tagged && shape is Erlang.Pattern.Literal { Value: Atom literal })
                {
                    reasons.Add(literal);
                }
                else
                {
                    return null;
                }

                category = kind;
                result = value;
            }

            return reasons.Distinct().Count() == reasons.Count ? new(
                category!,
                reasons.ToArray(),
                tagged,
                result!
            ) : null;
        }

        private void EmitColumnError(ColumnError error, int handler)
        {
            int failure = Label();
            owner.Op(TryEnd, YRegisterTag, 1);
            owner.EmitFrameReturn(2);
            Mark(handler);
            owner.Op(TryCase, YRegisterTag, 1);
            owner.Op(ExactEqualTest, LabelTag, failure);
            owner.EmitTypedRegister(0, AtomTypeBits);
            owner.LiteralOperand(error.Class);
            if (error.Tagged)
            {
                int accept = Label();
                owner.EmitTupleCheck(1, 2, failure);
                owner.EmitTuplePart(1, 0, 0);
                EmitAtomMatrixSelection(0, failure, error.Reasons.Cast<Atom>().OrderBy(key => key, AtomDispatchOrder).Select(key => (key, accept)));
                Mark(accept);
            }
            else
            {
                owner.Op(ExactEqualTest, LabelTag, failure);
                owner.Operand(XRegisterTag, 1);
                owner.LiteralOperand(error.Reasons[0]);
            }

            owner.EmitConstant(error.Result, 0);
            owner.EmitFrameReturn(2);
            Mark(failure);
            owner.Op(Raise, XRegisterTag, 2);
            owner.Operand(XRegisterTag, 1);
        }

        private bool TryEmitProtectedColumnCall(Expr body, Erlang.Pattern.Variable first, Erlang.Pattern.Variable second)
        {
            var bound = new HashSet<string>([first.Name, second.Name], StringComparer.Ordinal);
            if (body is Expr.Try
                {
                    Clauses: [], Body: Expr.Call
                    {
                        Arguments: [Expr.Variable saved, Expr.Call { DynamicRemote: false, Module: not null } transform]
                    } consume
                } pipeline
                && saved.Name == first.Name && MatchesVariables(transform.Arguments, second)
                && TryResolveOrdinaryCallTarget(consume, out var module) && ReadColumnError(pipeline, bound) is { } rejected)
            {
                int handler = Label();
                EmitFrameAllocation(2, 2);
                SaveOutgoingX(0, 0);
                owner.Op(TryEnter, YRegisterTag, 1);
                owner.Operand(LabelTag, handler);
                owner.MoveToX0(XRegisterTag, 1);
                var previous = EmitBranchCall(transform, location);
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    1
                );
                ReloadOutgoingY(0, 0);
                EmitFrameInitialization(0, 1);
                EmitBranchCall(consume with { Module = module }, previous);
                EmitColumnError(rejected, handler);

                return true;
            }

            if (body is not Expr.Sequence
                {
                    Items: [
                        Expr.Match { Pattern: MapPattern pattern, Value: Expr.Call get } match,
                        Expr.Try
                    {
                        Body: Expr.Call { Arguments: [Expr.Variable projected, Expr.Variable input, var last] } send,
                        Clauses: [{ Guard: null, Patterns: [Erlang.Pattern.Variable fresh], Body: Expr.Variable returned }]
                    } attempt
                    ]
                }
                || ReadAtomMapFields(pattern) is not [var pair] || !MatchesVariables(get.Arguments, first)
                || !ReturnsCheckedMapProjection(get) || !DistinctBindings(
                    first,
                    second,
                    pair.Variable,
                    fresh
                )
                || projected.Name != pair.Variable.Name || input.Name != second.Name || fresh.Name != returned.Name
                || !AttributeLiteral.TryNormalizeConstant(last, out var constant) || !TryResolveOrdinaryCallTarget(send, out var target)
                || !bound.Add(pair.Variable.Name) || ReadColumnError(attempt, bound) is not { } error)
            {
                return false;
            }

            int caught = Label();
            int missing = Label();
            EmitFrameAllocation(2, 2);
            EmitFrameInitialization(1, 2);
            SaveOutgoingX(1, 0);
            var at = EmitBranchCall(get, location);
            EmitKnownMapFields(
                XRegisterTag,
                0,
                missing,
                (pair.Key, XRegisterTag, 1)
            );
            owner.Op(TryEnter, YRegisterTag, 1);
            owner.Operand(LabelTag, caught);
            owner.EmitConstant(constant, 2);
            owner.MoveToX0(XRegisterTag, 1);
            ReloadOutgoingY(0, 1);
            EmitFrameInitialization(0, 1);
            EmitBranchCall(send with { Module = target }, at);
            EmitColumnError(error, caught);
            EmitColumnMatchFailure(
                missing,
                match,
                XRegisterTag,
                0
            );

            return true;
        }
    }
}
