using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // A list cursor and a visitor thread a map, a pending list and a
        // payload through tagged results. Other parameters are carried intact.
        private sealed record ThreadedWalk(
            Expr.Call Seen,
            Expr.Call Test,
            Expr.Call Skip,
            Expr.Call Resolve,
            Expr.Call Visit,
            Expr.Call Resume,
            Expr.Call Contains,
            Expr.Call Omit,
            Atom Loaded,
            Atom Rejected,
            int DetailWidth,
            Term Detail,
            Atom Completed,
            Atom Failed
        );

        private static Erlang.Pattern.Variable[]? ReadThreadColumns(Clause row)
        {
            if (row.Patterns is not [Erlang.Pattern.List
                {
                    Items: [Erlang.Pattern.Variable head], Tail: Erlang.Pattern.Variable tail
                }, ..] || !IndependentVariables(row.Patterns.Skip(1)))
            {
                return null;
            }

            Erlang.Pattern.Variable[] columns = [tail, .. row.Patterns.Skip(1).Cast<Erlang.Pattern.Variable>(), head];

            return DistinctBindings(columns) ? columns : null;
        }

        private static Atom? ReadPairedFailure(
            Expr result,
            Erlang.Pattern.Variable item,
            Erlang.Pattern.Variable reason,
            Erlang.Pattern.Variable retained
        ) => result is Expr.Tuple
        {
            Items: [Expr.Literal { Value: Atom tag }, Expr.Tuple pair, Expr.Variable value]
        } && value.Name == retained.Name && MatchesVariables(pair.Items, item, reason) ? tag : null;

        private static Erlang.Pattern.Variable[]? ReadProductState(Clause row, Atom tag, Erlang.Pattern.Variable[] bound)
        {
            if (row.Patterns is not [Erlang.Pattern.Tuple
                {
                    Items: [Erlang.Pattern.Literal key, Erlang.Pattern.Variable map, Erlang.Pattern.Variable pending,
                        Erlang.Pattern.Variable data]
                }] || !tag.Equals(key.Value) || !DistinctBindings([.. bound, map, pending, data]))
            {
                return null;
            }

            return [map, pending, data];
        }

        private static bool IsFreshIdentity(Clause row, Erlang.Pattern.Variable[] bound) =>
            row is { Guard: null, Patterns: [Erlang.Pattern.Variable name], Body: Expr.Variable result }
            && name.Name == result.Name && !IsWildcard(name) && !bound.Any(item => item.Name == name.Name);

        private bool IsThreadEdge(Expr.Call call, FunctionDefinition target) =>
            call.Arguments.Count == target.Arity && call.Function == target.Name && HasOrdinaryClosedTryTarget(call);

        private ThreadedWalk? ReadThreadedWalk(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: Expr.Call { Function: AutoImportNames.IsMapKey } present, Body: Expr.Call seen
                } repeat,
                {
                    Guard: var guard, Body: Expr.Case
                    {
                        Value: Expr.Call test, Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.False } }],
                            Body: Expr.Case decision
                        },
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }],
                            Body: Expr.Call skip
                        }]
                    }
                } fresh,
                {
                    Guard: null, Patterns: [var nil, ..] empty,
                    Body: Expr.Tuple { Items: [Expr.Literal { Value: Atom completed }, ..] output }
                }]
                || !IsEmptyListPattern(nil) || !IndependentVariables(empty.Skip(1))
                || empty.Skip(2).Take(3).Any(IsWildcard)
                || !MatchesVariables(output.Skip(1).ToArray(), empty.Skip(2).Take(3).Cast<Erlang.Pattern.Variable>().ToArray())
                || ReadThreadColumns(repeat) is not { } old || !owner.ResolvesErlangBif(present)
                || !MatchesVariables(present.Arguments, old[^1], old[2])
                || !IsThreadEdge(seen, function) || !IsStateCons(seen.Arguments[3], old[^1].Name, old[3].Name)
                || !MatchesVariables(seen.Arguments.Where((_, i) => i != 3).ToArray(), old[..^1].Where((_, i) => i != 3).ToArray())
                || ReadThreadColumns(fresh) is not { } args || !IsUnaryBif(guard, AutoImportNames.IsAtom, args[^1])
                || !MatchesVariables(test.Arguments, args[^1]) || !BindColumnCall(ref test)
                || !IsThreadEdge(skip, function) || !MatchesVariables(skip.Arguments, args[..^1]))
            {
                return null;
            }

            if (decision is not
                {
                    Value: Expr.Call resolve, Clauses: [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Tuple
                        {
                            Items: [Erlang.Pattern.Literal { Value: Atom loaded }, Erlang.Pattern.Variable resolved]
                        }],
                        Body: Expr.Case
                        {
                            Value: Expr.Call visit, Clauses: [
                            { Guard: null, Body: Expr.Call resume } accepted, var passthrough]
                        }
                    },
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Tuple
                        {
                            Items: [Erlang.Pattern.Literal { Value: Atom rejected }, AliasPattern alias]
                        }],
                        Body: Expr.Case { Value: Expr.Call predicate } optional
                    },
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Tuple
                        {
                            Items: [Erlang.Pattern.Literal other, Erlang.Pattern.Variable reason]
                        }], Body: var invalid
                    }]
                }
                || loaded.Equals(rejected) || !rejected.Equals(other.Value)
                || !MatchesVariables(resolve.Arguments, args[^1]) || !BindColumnCall(ref resolve)
                || !DistinctBindings([.. args, resolved]) || !DistinctBindings([.. args, reason])
                || !HasOrdinaryClosedTryTarget(visit) || visit.Function == function.Name
                || !MatchesVariables(visit.Arguments, [resolved, args[^1], .. args[2..^1]])
                || ReadProductState(accepted, completed, [.. args, resolved]) is not { } state
                || !IsThreadEdge(resume, function) || !MatchesVariables(resume.Arguments, [args[0], args[1], .. state, .. args[5..^1]])
                || !IsFreshIdentity(passthrough, [.. args, resolved])
                || !TryReadPatternAlias(alias, out var captured, out var shape) || !DistinctBindings([.. args, captured])
                || shape is not Erlang.Pattern.Tuple { Items: [var first, ..] details }
                || !details.Skip(1).All(IsWildcard) || ReadClosedTuplePatternLiteral(first) is not { } detail
                || predicate is not { Module: ListModuleNames.Module, Function: ListModuleNames.Member, DynamicRemote: false }
                || !MatchesVariables(predicate.Arguments, args[^1], args[1])
                || !ReadBooleanBranches(optional, out var yes, out var no) || yes is not Expr.Call omit
                || !IsThreadEdge(omit, function) || !MatchesVariables(omit.Arguments, args[..^1])
                || ReadPairedFailure(
                    invalid,
                    args[^1],
                    reason,
                    args[4]
                ) is not { } failed
                || !failed.Equals(ReadPairedFailure(
                    no,
                    args[^1],
                    captured,
                    args[4]
                )))
            {
                return null;
            }

            return new(
                seen,
                test,
                skip,
                resolve,
                visit,
                resume,
                predicate,
                omit,
                loaded,
                rejected,
                details.Count,
                detail,
                completed,
                failed
            );
        }

        private sealed record CheckedFieldRead(
            Expr.Match Match,
            Expr.Call Call,
            Atom Tag,
            Term Selector,
            Erlang.Pattern.Variable Field
        );

        private CheckedFieldRead? ReadThreadField(Expr expression, Erlang.Pattern.Variable source) =>
            expression is Expr.Match
            {
                Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable value] },
                Value: Expr.Call { Arguments: [Expr.Variable input, var key] } call
            } match && input.Name == source.Name && TryFoldSourceConstant(key, out var selector)
                && BindColumnCall(ref call)
                    ? new(
                        match,
                        call,
                        tag,
                        selector,
                        value
                    ) : null;

        private sealed record ThreadedVisit(
            Expr.Match Match,
            (Atom Key, Erlang.Pattern.Variable Variable)[] Options,
            CheckedFieldRead[] Reads,
            Expr.Call Children,
            int Gate,
            Term Immediate,
            Expr.Call Action,
            Atom Ready,
            Atom Rejected,
            Atom Duplicate
        );

        private static bool IsEmptyThreadTest(Expr expression, Erlang.Pattern.Variable field) =>
            expression is Expr.Binary
            {
                Operator: ErlangOperators.ExactEqual, Left: Expr.Variable source, Right: var empty
            } && source.Name == field.Name && IsNilExpression(empty);

        private static bool IsDeferredState(
            Expr expression,
            Atom tag,
            Erlang.Pattern.Variable[] state,
            Erlang.Pattern.Variable item,
            Erlang.Pattern.Variable list
        ) => expression is Expr.Tuple
        {
            Items: [Expr.Literal first, Expr.Map
            {
                Base: Expr.Variable map, Fields: [{ Exact: false, Key: Expr.Variable key, Value: Expr.Variable value }]
            }, var newList, Expr.Variable data]
        } && tag.Equals(first.Value) && map.Name == state[0].Name && key.Name == item.Name && value.Name == state[1].Name
                && IsStateCons(newList, item.Name, list.Name) && data.Name == state[2].Name;

        private static bool IsImmediateState(
            Expr expression,
            Atom tag,
            Erlang.Pattern.Variable[] state,
            Erlang.Pattern.Variable list,
            Erlang.Pattern.Variable? add
        ) => expression is Expr.Tuple
        {
            Items: [Expr.Literal first, Expr.Variable map, Expr.Variable pending, var result]
        } && tag.Equals(first.Value) && map.Name == state[0].Name && pending.Name == list.Name
                && (add is null ? result is Expr.Variable original && original.Name == state[2].Name
                    : IsStateCons(result, add.Name, state[2].Name));

        private ThreadedVisit? ReadThreadedVisit(FunctionDefinition visitor, FunctionDefinition cursor, ThreadedWalk plan)
        {
            if (visitor.Clauses is not [
                {
                    Guard: null, Patterns: var parameters,
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match { Pattern: MapPattern options, Value: Expr.Variable settings } match,
                        var first, var second, var third,
                        Expr.Case
                        {
                            Value: Expr.Call children, Clauses: [
                            { Guard: { } guard, Body: Expr.Case decision } immediate,
                            { Guard: null, Body: var deferred } otherwise,
                            var passthrough]
                        }]
                    }
                }]
                || !IndependentVariables(parameters) || ReadAtomMapFields(options) is not { Length: 2 } fields)
            {
                return null;
            }

            var args = parameters.Cast<Erlang.Pattern.Variable>().ToArray();
            if (settings.Name != args[5].Name || ReadThreadField(first, args[0]) is not { } left
                || ReadThreadField(second, args[0]) is not { } right || ReadThreadField(third, args[0]) is not { } last
                || !IsThreadEdge(children, cursor) || !IsNilExpression(children.Arguments[3])
                || !MatchesVariables(children.Arguments.Where((_, i) => i != 3).ToArray(), [left.Field, right.Field, args[2], .. args[4..]]))
            {
                return null;
            }

            Erlang.Pattern.Variable[] bound = [.. args, .. fields.Select(entry => entry.Variable), left.Field, right.Field, last.Field];
            if (!DistinctBindings(bound) || !IsFreshIdentity(passthrough, bound)
                || ReadProductState(immediate, plan.Completed, bound) is not { } returned
                || ReadProductState(otherwise, plan.Completed, bound) is not { } queued
                || !IsDeferredState(
                    deferred,
                    plan.Completed,
                    queued,
                    args[1],
                    args[3]
                )
                || ReadConjuncts(guard) is not [var pending, Expr.Binary
                {
                    Operator: ErlangOperators.OrElse,
                    Left: Expr.Binary { Operator: ErlangOperators.ExactEqual, Left: Expr.Variable option, Right: var expected },
                    Right: var condition
                }]
                || !IsEmptyThreadTest(pending, returned[1]) || !IsEmptyThreadTest(condition, last.Field)
                || !TryFoldSourceConstant(expected, out var comparison))
            {
                return null;
            }

            int gate = Array.FindIndex(fields, field => field.Variable.Name == option.Name);
            if (gate < 0 || decision is not
                {
                    Value: Expr.Call action, Clauses: [
                    { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom ready }], Body: var modified },
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Tuple
                        {
                            Items: [Erlang.Pattern.Literal { Value: Atom failure }, Erlang.Pattern.Tuple
                            {
                                Items: [Erlang.Pattern.Literal { Value: Atom duplicate }, Erlang.Pattern.Variable same]
                            }]
                        }], Body: var unchanged
                    },
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Tuple
                        {
                            Items: [Erlang.Pattern.Literal other, Erlang.Pattern.Variable reason]
                        }], Body: var error
                    }]
                }
                || !MatchesVariables(action.Arguments, args[1], fields[1 - gate].Variable) || !BindColumnCall(ref action)
                || same.Name != args[1].Name || !failure.Equals(other.Value)
                || !DistinctBindings([.. bound, .. returned, reason])
                || !IsImmediateState(
                    modified,
                    plan.Completed,
                    returned,
                    args[3],
                    args[1]
                )
                || !IsImmediateState(
                    unchanged,
                    plan.Completed,
                    returned,
                    args[3],
                    null
                )
                || !plan.Failed.Equals(ReadPairedFailure(
                    error,
                    args[1],
                    reason,
                    returned[2]
                )))
            {
                return null;
            }

            return new(
                match,
                fields,
                [left, right, last],
                children,
                gate,
                comparison,
                action,
                ready,
                failure,
                duplicate
            );
        }

        private bool HasClosedThreadColumns(
            FunctionDefinition cursor,
            FunctionDefinition visitor,
            ThreadedWalk plan,
            ThreadedVisit next
        )
        {
            // At the only visitor edge the head passed is_atom. Each cursor
            // seed supplies maps and an empty pending list. All internal edges
            // forward the maps, add one association, carry a list, prepend a
            // cell or reset to nil. No recursive edge alone establishes a fact.
            bool seeded = false;

            return HasOnlyLocalCalls(visitor, visitor.Arity, (_, call) => ReferenceEquals(call, plan.Visit))
                && HasOnlyLocalCalls(cursor, cursor.Arity, Accept) && seeded;

            bool Accept(FunctionDefinition caller, Expr.Call call)
            {
                if (ReferenceEquals(call, plan.Seen) || ReferenceEquals(call, plan.Skip) || ReferenceEquals(call, plan.Resume)
                    || ReferenceEquals(call, plan.Omit) || ReferenceEquals(call, next.Children))
                {
                    return true;
                }

                if (!IsNilExpression(call.Arguments[3]) || !HasKnownArgumentBinding(
                    caller,
                    call,
                    2,
                    IsMapSeed
                ) || !HasKnownArgumentBinding(
                    caller,
                    call,
                    5,
                    IsMapSeed
                ))
                {
                    return false;
                }

                seeded = true;

                return true;
            }

            static bool IsMapSeed(Expr expression) => expression is Expr.Map or Expr.Literal { Value: MapTerm };
        }
    }
}
