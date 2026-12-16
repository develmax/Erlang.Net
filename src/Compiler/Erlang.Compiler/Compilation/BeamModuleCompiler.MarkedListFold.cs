using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record MarkedListFold(
            Atom Separator,
            Atom Initial,
            Atom Seen,
            Term Insert,
            Term Error,
            int Width,
            int Field,
            Expr.Call Collect,
            Expr.Call Set,
            Expr.Call Reject,
            Expr.Call Skip,
            Expr.Call Project,
            Expr.Call Advance
        );

        private static bool ReadsReversedTail(Clause arm, Expr.Call call, string name)
        {
            if (arm.Body is Expr.Sequence
                {
                    Items: [
                    Expr.Match
                    {
                        Pattern: Erlang.Pattern.List { Tail: Erlang.Pattern.Variable suffix }, Value: Expr.Call source
                    }, Expr.Case { Value: var result }
                ]
                } && IsListReverse(source) && suffix.Name == name && ReferenceEquals(call, result))
            {
                return true;
            }

            return arm.Body is Expr.Case { Value: Expr.Call reversed, Clauses: var rows }
                && IsListReverse(reversed)
                && rows.Any(row => row.Patterns is [Erlang.Pattern.List { Tail: Erlang.Pattern.Variable tail }]
                    && tail.Name == name && row.Body is Expr.Case { Value: var entry } && ReferenceEquals(entry, call));
        }

        private bool MarkedFoldInputs(FunctionDefinition function, MarkedListFold plan)
        {
            bool seeded = false;

            return HasOnlyLocalCalls(
                function,
                4,
                (caller, call) =>
            {
                if (ReferenceEquals(call, plan.Advance) || ReferenceEquals(call, plan.Set) || ReferenceEquals(call, plan.Skip))
                {
                    return true;
                }

                seeded = true;

                return call.Arguments is [Expr.Variable input, Expr.Literal { Value: Atom flag }, _, _]
                    && (flag.Name == plan.Initial.Name || flag.Name == plan.Seen.Name)
                    && caller.Clauses.Any(arm => ReadsReversedTail(arm, call, input.Name));
            }
            ) && seeded;
        }

        private MarkedListFold? ReadMarkedListFold(FunctionDefinition function)
        {
            if (function.Arity != 4 || function.Clauses.Count != 5 || function.Clauses.Any(row => row.Guard is not null)
                || function.Clauses[0] is not
                {
                    Patterns: [var nil, Erlang.Pattern.Variable flag, Erlang.Pattern.Variable acc, Erlang.Pattern.Variable ignored],
                    Body: Expr.Tuple { Items: [Expr.Variable retained, Expr.Call collect] }
                }
                || !IsEmptyListPattern(nil) || !IndependentVariables(
                    [],
                    flag,
                    acc,
                    ignored
                ) || !DistinctBindings(flag, acc)
                || flag.Name != retained.Name || !MatchesVariables(collect.Arguments, acc) || !BindActionCall(ref collect))
            {
                return null;
            }

            if (function.Clauses[1] is not
                {
                    Patterns: [
                        Erlang.Pattern.List
                    {
                        Items: [Erlang.Pattern.Literal { Value: Atom sep }, Erlang.Pattern.Literal { Value: Atom second }],
                        Tail: Erlang.Pattern.Variable more
                    },
                        Erlang.Pattern.Literal { Value: Atom initial }, Erlang.Pattern.Variable before, Erlang.Pattern.Variable site
                    ],
                    Body: Expr.Call
                    {
                        Arguments: [
                        Expr.Variable next, Expr.Literal { Value: Atom seen },
                        Expr.List { Items: [Expr.Literal marker], Tail: Expr.Variable items }, Expr.Variable origin
                    ]
                    } set
                }
                || !DistinctBindings(more, before, site) || !Self(set) || sep.Name != second.Name || initial.Name == seen.Name
                || more.Name != next.Name || before.Name != items.Name || site.Name != origin.Name)
            {
                return null;
            }

            if (function.Clauses[2] is not
                {
                    Patterns: [
                        Erlang.Pattern.List
                    {
                        Items: [Erlang.Pattern.Literal { Value: Atom first }, Erlang.Pattern.Literal { Value: Atom last }],
                        Tail: Erlang.Pattern.Variable suffix
                    },
                        Erlang.Pattern.Literal { Value: Atom repeated }, Erlang.Pattern.Variable prior, Erlang.Pattern.Variable context
                    ],
                    Body: Expr.Call
                    {
                        Arguments: [
                        Expr.Variable where, Expr.Tuple { Items: [Expr.Literal reason, Expr.Variable tailValue, Expr.Variable saved] }
                    ]
                    } reject
                }
                || !DistinctBindings(suffix, prior, context) || first.Name != sep.Name || last.Name != sep.Name
                || repeated.Name != seen.Name || suffix.Name != tailValue.Name || prior.Name != saved.Name
                || where.Name != context.Name || !HasOrdinaryClosedTryTarget(reject))
            {
                return null;
            }

            if (function.Clauses[3] is not
                {
                    Patterns: [
                        Erlang.Pattern.List { Items: [Erlang.Pattern.Literal { Value: Atom single }], Tail: Erlang.Pattern.Variable tail },
                        Erlang.Pattern.Variable state, Erlang.Pattern.Variable stack, Erlang.Pattern.Variable pos
                    ], Body: Expr.Call skip
                }
                || !DistinctBindings(
                    tail,
                    state,
                    stack,
                    pos
                ) || single.Name != sep.Name || !Self(skip)
                || !MatchesVariables(
                    skip.Arguments,
                    tail,
                    state,
                    stack,
                    pos
                ))
            {
                return null;
            }

            if (function.Clauses[4] is not
                {
                    Patterns: [
                        Erlang.Pattern.List { Items: [AliasPattern alias], Tail: Erlang.Pattern.Variable rest },
                        Erlang.Pattern.Variable mode, Erlang.Pattern.Variable values, Erlang.Pattern.Variable dropped
                    ],
                    Body: Expr.Call
                    {
                        Arguments: [
                        Expr.Variable following, Expr.Variable passed,
                        Expr.List { Items: [Expr.Call project], Tail: Expr.Variable older }, Expr.Variable field
                    ]
                    } advance
                }
                || !TryReadPatternAlias(alias, out var bound, out var pattern) || pattern is not Erlang.Pattern.Tuple tuple
                || !IndependentVariables(
                    tuple.Items,
                    rest,
                    mode,
                    values,
                    dropped,
                    bound
                ) || !DistinctBindings(
                    rest,
                    mode,
                    values,
                    bound
                )
                || rest.Name != following.Name || mode.Name != passed.Name || values.Name != older.Name || !Self(advance)
                || !HasOrdinaryClosedTryTarget(project) || !MatchesVariables(project.Arguments, bound))
            {
                return null;
            }

            int position = Array.FindIndex(tuple.Items.ToArray(), p => p is Erlang.Pattern.Variable v && !IsWildcard(v) && v.Name == field.Name);
            if (position < 0)
            {
                return null;
            }

            return new MarkedListFold(
                sep,
                initial,
                seen,
                marker.Value,
                reason.Value,
                tuple.Items.Count,
                position,
                collect,
                set,
                reject,
                skip,
                project,
                advance
            );

            bool Self(Expr.Call call) =>
                call.Function == function.Name && call.Arguments.Count == 4 && HasOrdinaryClosedTryTarget(call);
        }

        private bool TryEmitMarkedListFold(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || ReadMarkedListFold(function) is not { } plan
                || !MarkedFoldInputs(function, plan))
            {
                return false;
            }

            int separator = Label();
            int set = Label();
            int skip = Label();
            int empty = Label();
            EmitProjectList(
                0,
                4,
                5,
                empty
            );
            EmitProjectionTest(IsTuple, 4, separator);
            EmitProjectionTest(TestArity, 4, failure);
            owner.Operand(BeamWire.UnsignedTag, plan.Width);
            EmitFrameAllocation(6, 4);
            SaveOutgoingX(4, 0);
            SaveOutgoingX(5, 1);
            SaveOutgoingX(2, 2);
            SaveOutgoingX(1, 3);
            owner.MoveToX0(XRegisterTag, 4);
            EmitBranchCall(plan.Project, location);
            EmitOwnedRecordHeap(ConsHeapWords, 1);
            EmitFormatCons(
                XRegisterTag,
                0,
                YRegisterTag,
                2,
                2
            );
            EmitSavedTuplePart(
                0,
                plan.Field,
                XRegisterTag,
                3
            );
            ReloadOutgoingY(3, 1);
            ReloadOutgoingY(1, 0);
            EmitProtectedProjectionTail(plan.Advance, 4, location);
            Mark(separator);
            EmitProjectionTest(ExactEqualTest, 4, failure);
            owner.LiteralOperand(plan.Separator);
            EmitProjectList(
                5,
                0,
                4,
                skip
            );
            EmitProjectionTest(ExactEqualTest, 0, skip);
            owner.LiteralOperand(plan.Separator);
            EmitProjectionTest(ExactEqualTest, 1, set);
            owner.LiteralOperand(plan.Seen);
            EmitOwnedRecordHeap(4, 5);
            owner.EmitTupleHeader(XRegisterTag, 3, 1);
            owner.LiteralOperand(plan.Error);
            owner.Operand(XRegisterTag, 4);
            owner.Operand(XRegisterTag, 2);
            owner.MoveToX0(XRegisterTag, 3);
            EmitPreparedTail(plan.Reject, location);
            Mark(set);
            EmitOwnedRecordHeap(ConsHeapWords, 5);
            EmitBranchCons(() => owner.LiteralOperand(plan.Insert), 2, 2);
            owner.EmitConstant(plan.Seen, 1);
            owner.MoveToX0(XRegisterTag, 4);
            EmitPreparedTail(plan.Set, location);
            Mark(skip);
            owner.MoveToX0(XRegisterTag, 5);
            EmitPreparedTail(plan.Skip, location);
            Mark(empty);
            EmitFrameAllocation(3, 1);
            SaveOutgoingX(1, 0);
            owner.MoveToX0(XRegisterTag, 2);
            EmitBranchCall(plan.Collect, location);
            EmitOwnedRecordHeap(3, 1);
            owner.EmitTagMatchTuple(0, (YRegisterTag, 0), (XRegisterTag, 0));
            owner.EmitFrameReturn(1);

            return true;
        }
    }
}
