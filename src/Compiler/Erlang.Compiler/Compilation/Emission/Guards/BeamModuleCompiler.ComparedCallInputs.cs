using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitComparedFieldTails(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.Arity + 1 >= FirstReservedXRegister
                || function.Clauses is not [
                {
                    Patterns: [var first, var second, ..] direct,
                    Guard: Expr.Binary { Operator: ErlangOperators.Greater, Left: Expr.Variable left, Right: Expr.Variable right },
                    Body: Expr.Call yes
                },
                {
                    Patterns: [Erlang.Pattern.Variable unused, var repeated, ..] fallback, Guard: null, Body: Expr.Call no
                }
                ]
                || ReadActionShape(first) is not { Alias: null, Members: [{ Shape: Erlang.Pattern.Variable a } high] } upper
                || ReadActionShape(second) is not { Alias: null, Members: [{ Shape: Erlang.Pattern.Variable b } low] } lower
                || ReadActionShape(repeated) is not { Alias: null, Members: [{ Shape: Erlang.Pattern.Variable c } saved] } retained
                || !lower.Tag.Equals(retained.Tag) || lower.Width != retained.Width
                || left.Name != a.Name || right.Name != b.Name
                || !DistinctBindings(a, b) || !IndependentVariables(direct.Skip(2), a, b)
                || IsWildcard(c) || !IndependentVariables(fallback.Skip(2).Prepend(unused), c)
                || direct.Skip(2).Any(IsWildcard) || fallback.Skip(2).Any(IsWildcard)
                || !MatchesVariables(yes.Arguments, direct.Skip(2).Cast<Erlang.Pattern.Variable>().ToArray())
                || !MatchesVariables(no.Arguments, [c, .. fallback.Skip(2).Cast<Erlang.Pattern.Variable>()])
                || !BindActionCall(ref yes) || !BindActionCall(ref no))
            {
                return false;
            }

            int otherwise = Label();
            int width = function.Arity;
            upper.Check(this, 0, otherwise);
            // All remaining clauses require this tag and arity. A failure here
            // can bypass the sibling clause and retain the original arguments.
            lower.Check(this, 1, failure);
            owner.EmitTuplePart(1, low.Index, width);
            owner.EmitTuplePart(0, high.Index, width + 1);
            owner.Op(IsLess, LabelTag, otherwise);
            owner.Operand(XRegisterTag, width);
            owner.Operand(XRegisterTag, width + 1);
            owner.EmitOrderedTailMoves([.. Enumerable.Range(2, width - 2).Select(i => (i - 2, i))], []);
            EmitPreparedTail(yes, location);
            Mark(otherwise);
            retained.Check(this, 1, failure);
            owner.EmitTuplePart(1, saved.Index, 0);
            owner.EmitOrderedTailMoves([.. Enumerable.Range(2, width - 2).Select(i => (i - 1, i))], []);
            EmitPreparedTail(no, location);

            return true;
        }

        private bool TryEmitJoinedLookupPredicate(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Arity is < 2 or >= FirstReservedXRegister
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: var parameters,
                        Body: Expr.Sequence
                        {
                            Items: [
                        Expr.Match
                            {
                                Pattern: Erlang.Pattern.Variable seed, Value: Expr.Call
                                {
                                    Arguments: [Expr.Call prepare, Expr.Call { Arguments.Count: 0 } create]
                                } merge
                            },
                        Expr.Match
                            {
                                Pattern: Erlang.Pattern.Variable selected,
                                Value: Expr.Case
                                {
                                    Value: Expr.Call { Arguments: [var key, var index, Expr.Variable input] } lookup,
                                    Clauses: [
                                    {
                                        Guard: null,
                                        Patterns: [Erlang.Pattern.Tuple
                                        {
                                            Items: [
                                            Erlang.Pattern.Literal { Value: Atom tag },
                                            Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom nested }, Erlang.Pattern.Variable field] }
                                        ]
                                        }],
                                        Body: Expr.Call { Arguments: [Expr.Call project, Expr.Variable prior] } compose
                                    },
                                    {
                                        Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom other }],
                                        Body: Expr.Variable same
                                    }
                                ]
                                }
                            },
                        Expr.Case { Value: Expr.Call test } predicate
                    ]
                        }
                    }] || parameters.Any(value => value is not Erlang.Pattern.Variable)
                || !ReadBooleanBranches(predicate, out var positive, out var negative)
                || positive is not Expr.Call yes || negative is not Expr.Call no
                || !BindActionCall(ref prepare) || !BindActionCall(ref create) || !BindActionCall(ref merge)
                || !BindActionCall(ref lookup) || !BindActionCall(ref project) || !BindActionCall(ref compose)
                || !HasOrdinaryClosedTryTarget(test) || !HasBooleanExit(test, [])
                || !BindActionCall(ref yes) || !BindActionCall(ref no)
                || !TryFoldSourceConstant(key, out var selector) || !TryFoldSourceConstant(index, out var position))
            {
                return false;
            }
            var args = parameters.Cast<Erlang.Pattern.Variable>().ToArray();
            if (!DistinctBindings([.. args, seed, field, selected]) || !MatchesVariables(prepare.Arguments, args[0])
                || input.Name != args[^1].Name || !MatchesVariables(project.Arguments, field)
                || prior.Name != seed.Name || same.Name != seed.Name || !MatchesVariables(test.Arguments, selected)
                || !MatchesVariables(yes.Arguments, [.. args, selected]) || !MatchesVariables(no.Arguments, args))
            {
                return false;
            }

            int unchanged = Label();
            int join = Label();
            int decline = Label();
            int fail = Label();
            int slots = args.Length + 1;
            EmitBranchFrame(args.Length, 1);
            var at = EmitBranchCall(prepare, location);
            SaveOutgoingX(0, 0);
            at = EmitBranchCall(create, at);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            ReloadOutgoingY(0, 0);
            owner.EmitSlotKills([0]);
            at = EmitBranchCall(merge, at);
            SaveOutgoingX(0, 0);
            ReloadOutgoingY(1, 2);
            owner.EmitConstant(position, 1);
            owner.EmitConstant(selector, 0);
            at = EmitBranchCall(lookup, at);
            EmitCheckedPairSelector(tag, unchanged, fail);
            owner.EmitTuplePart(0, 1, 1);
            owner.EmitRecordTest(
                fail,
                XRegisterTag,
                1,
                nested,
                2
            );
            owner.EmitTuplePart(1, 1, 0);
            var converted = EmitBranchCall(project, at);
            ReloadOutgoingY(0, 1);
            owner.EmitSlotKills([0]);
            EmitBranchCall(compose, converted);
            SaveOutgoingX(0, 0);
            owner.Op(Jump, LabelTag, join);
            Mark(unchanged);
            owner.EmitAtomTest(0, other.Name, fail);
            Mark(join);
            ReloadOutgoingY(0, 0);
            var checkedAt = EmitBranchCall(test, at);
            owner.EmitAtomTest(0, ErlangBooleanAtoms.True, decline);
            Finish(yes);
            Mark(decline);
            Finish(no);
            Mark(fail);
            EmitCaseEnd(at);

            return true;

            void Finish(Expr.Call target)
            {
                for (int i = target.Arguments.Count - 1; i >= 0; i--)
                {
                    ReloadOutgoingY(args.Length - i, i);
                }
                EmitPreparedFrameTail(new EntryCall(
                    target,
                    target.Module,
                    [],
                    []
                ), checkedAt, slots);
            }
        }

        private bool TryEmitJoinedCheckedInputs(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Arity < 2 || function.Arity + 2 >= FirstReservedXRegister
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: var parameters, Body: Expr.Sequence
                        {
                            Items: [
                        Expr.Match
                            {
                                Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom firstTag }, Erlang.Pattern.Variable a] },
                                Value: Expr.Call { Arguments: [Expr.Call { Arguments: [Expr.Variable source, var suffix] } prepare] } read
                            } first,
                        Expr.Match
                            {
                                Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom secondTag }, Erlang.Pattern.Variable b] },
                                Value: Expr.Call { Arguments: [Expr.Variable other] } load
                            } second,
                        var last
                    ]
                        }
                    }] || parameters.Any(parameter => parameter is not Erlang.Pattern.Variable)
                || !TryFoldSourceConstant(suffix, out var literal)
                || !BindActionCall(ref prepare) || !BindActionCall(ref read) || !BindActionCall(ref load))
            {
                return false;
            }
            var args = parameters.Cast<Erlang.Pattern.Variable>().ToArray();
            if (!DistinctBindings([.. args, a, b]) || source.Name != args[0].Name || other.Name != args[^1].Name)
            {
                return false;
            }

            Expr.Call tail;
            Func<int, BeamSourceLocation, BeamSourceLocation>? checks = null;
            Term? fallback = null;
            if (last is Expr.Call target)
            {
                tail = target;
            }
            else if (last is Expr.Case
            {
                Value: Expr.Tuple { Items: [Expr.Call left, Expr.Call right] },
                Clauses: [
                {
                    Guard: null,
                    Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal expected, Erlang.Pattern.Literal required] }],
                    Body: Expr.Call commit
                },
                { Guard: null, Patterns: [var unused], Body: var result }
                    ]
            } && IsEffectWildcard(unused) && TryFoldSourceConstant(result, out var rejected)
                && MatchesVariables(left.Arguments, a) && MatchesVariables(right.Arguments, b)
                && BindActionCall(ref left) && BindActionCall(ref right))
            {
                tail = commit;
                fallback = rejected;
                checks = (decline, at) =>
                {
                    // The payloads replace their dead containers. The result pair
                    // does not escape and both calls must precede either test.
                    SaveEventField(1, 1, 1);
                    ReloadOutgoingY(1, 0);
                    at = EmitBranchCall(left, at);
                    SaveEventField(2, 1, 2);
                    SaveOutgoingX(0, 0);
                    ReloadOutgoingY(2, 0);
                    at = EmitBranchCall(right, at);
                    owner.Op(ExactEqualTest, LabelTag, decline);
                    owner.Operand(YRegisterTag, 0);
                    owner.LiteralOperand(expected.Value);
                    owner.Op(ExactEqualTest, LabelTag, decline);
                    owner.Operand(XRegisterTag, 0);
                    owner.LiteralOperand(required.Value);
                    ReloadOutgoingY(2, 1);

                    return at;
                };
            }
            else
            {
                return false;
            }
            if (!MatchesVariables(tail.Arguments, [a, b, .. args.SkipLast(1)]) || !BindActionCall(ref tail))
            {
                return false;
            }

            int locals = checks is null ? 1 : 2;
            int slots = args.Length + locals;
            int decline = checks is null ? -1 : Label();
            int badSecond = Label();
            int badFirst = Label();
            EmitBranchFrame(args.Length, locals);
            owner.EmitConstant(literal, 1);
            var at = EmitBranchCall(prepare, location);
            at = EmitBranchCall(read, at);
            SaveOutgoingX(0, locals - 1);
            owner.EmitRecordTest(
                badFirst,
                XRegisterTag,
                0,
                firstTag,
                2
            );
            ReloadOutgoingY(locals, 0);
            if (checks is null)
            {
                owner.MoveRegister(
                    YRegisterTag,
                    0,
                    YRegisterTag,
                    1
                );
                slots--;
                EmitRangeTrim(1, slots);
            }
            else
            {
                owner.EmitSlotKills([locals]);
            }
            at = EmitBranchCall(load, at);
            if (checks is not null)
            {
                SaveOutgoingX(0, locals);
            }
            owner.EmitRecordTest(
                badSecond,
                XRegisterTag,
                0,
                secondTag,
                2
            );
            if (checks is null)
            {
                owner.EmitTuplePart(0, 1, 1);
                EmitSavedRecordField(0, 1, 0);
            }
            else
            {
                at = checks(decline, at);
            }
            for (int i = args.Length - 2; i >= 0; i--)
            {
                ReloadOutgoingY(slots - i - 1, i + 2);
            }
            if (checks is not null)
            {
                ReloadOutgoingY(1, 0);
            }
            EmitPreparedFrameTail(new EntryCall(
                tail,
                tail.Module,
                [],
                []
            ), at, slots);
            if (checks is not null)
            {
                Mark(decline);
                owner.EmitConstant(fallback!, 0);
                owner.EmitFrameReturn(slots);
            }

            Mark(badSecond);
            if (second.SourceLine > 0 && (checks is not null || second.SourceLine != load.SourceLine
                || second.PreprocessorFile != load.PreprocessorFile))
            {
                owner.EmitLine(new(second.PreprocessorFile ?? location.File, second.SourceLine));
            }
            owner.Op(BadMatch, XRegisterTag, 0);
            EmitColumnMatchFailure(
                badFirst,
                first,
                XRegisterTag,
                0
            );

            return true;
        }
    }
}
