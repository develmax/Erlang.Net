using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // Only successful exits of the callback reach the projection. A
        // variable bound by a match immediately before packaging it retains
        // the union of all successful alternatives of that expression.
        private int ReadSecondPairDomain(Expr.Call call)
        {
            if (!HasOrdinaryClosedTryTarget(call))
            {
                return 0;
            }
            var active = new HashSet<(string, int)>();
            int domain = 0;
            foreach (var clause in localFunctions[(call.Function, call.Arguments.Count)].Clauses)
            {
                Expr? value = clause.Body switch
                {
                    Expr.Tuple { Items: [_, var direct] } => direct,
                    Expr.Sequence
                    {
                        Items: [.., Expr.Match { Pattern: Erlang.Pattern.Variable bound, Value: var rhs },
                            Expr.Tuple { Items: [_, Expr.Variable used] }]
                    } when bound.Name == used.Name && !IsWildcard(bound) => rhs,
                    _ => null
                };
                if (value is null || !Visit(value))
                {
                    return 0;
                }
            }

            return domain;

            bool Visit(Expr expression)
            {
                switch (expression)
                {
                    case Expr.Block block:
                        return Visit(block.Body);
                    case Expr.Sequence { Items: [.., var last] }:
                        return Visit(last);
                    case Expr.Case decision:
                        return decision.Clauses.All(branch => Visit(branch.Body));
                    case Expr.If conditional:
                        return conditional.Clauses.All(branch => Visit(branch.Body));
                    case Expr.ListComprehension:
                        domain |= ProperListTypeBits;

                        return true;
                    case Expr.Call local when HasOrdinaryClosedTryTarget(local):
                        var key = (local.Function, local.Arguments.Count);
                        var target = localFunctions[key];
                        if (target.HasNilTerminatedMapperResult || target.HasProperListResult)
                        {
                            domain |= ProperListTypeBits;

                            return true;
                        }
                        if (!active.Add(key))
                        {
                            return false;
                        }
                        bool known = target.Clauses.All(branch => Visit(branch.Body));
                        active.Remove(key);

                        return known;
                    case Expr.RecordConstruction or Expr.Tuple or Expr.Literal or Expr.List:
                        int bits = ReadResultType(expression, []);
                        if (bits == 0 || bits == AnyTypeBits)
                        {
                            return false;
                        }
                        domain |= bits;

                        return true;
                    default:
                        return false;
                }
            }
        }

        private bool TryEmitProjectedPairFold(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || function.Arity != 3
                || function.Clauses is not [
                {
                    Guard: null, Patterns: [var nil, Erlang.Pattern.Variable end, Erlang.Pattern.Variable unused],
                    Body: Expr.Call finish
                },
                {
                    Guard: null,
                    Patterns: [
                        Erlang.Pattern.List { Items: [Erlang.Pattern.Variable head], Tail: Erlang.Pattern.Variable tail },
                        Erlang.Pattern.Variable acc, Erlang.Pattern.Variable state
                    ],
                    Body: Expr.Case
                    {
                        Value: Expr.Call transform,
                        Clauses: [
                        {
                            Guard: Expr.Binary
                            {
                                Operator: ErlangOperators.ExactEqual,
                                Left: Expr.RecordAccess { Value: Expr.Variable context } mode,
                                Right: Expr.Literal test
                            },
                            Patterns: [Erlang.Pattern.Tuple { Items: [var ignore, Erlang.Pattern.Literal { Value: Atom key }] }],
                            Body: Expr.Call { DynamicRemote: false, Function: AutoImportNames.Error, Arguments.Count: 1 } error
                        },
                            .., { Guard: null, Body: Expr.Call skip },
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Variable mapped],
                            Body: Expr.Call
                            {
                                Module: null, DynamicRemote: false,
                                Arguments: [
                                        Expr.Variable rest, Expr.List { Items: [Expr.Variable item], Tail: Expr.Variable previous },
                                        Expr.Variable env
                                    ]
                            } next
                        }
                        ]
                    } decision
                }]
                || !IsEmptyListPattern(nil) || IsWildcard(end) || !IndependentVariables([end, unused])
                || !MatchesVariables(finish.Arguments, end) || !TryResolveOrdinaryCallTarget(finish, out var module)
                || !DistinctBindings(
                    head,
                    tail,
                    acc,
                    state,
                    mapped
                ) || !IsWildcard(ignore)
                || mode.Index <= 0 || mode.Index >= mode.Arity || context.Name != state.Name
                || !owner.ResolvesErlangBif(error) || !MatchesVariables(transform.Arguments, head, state)
                || next.Function != function.Name || rest.Name != tail.Name || previous.Name != acc.Name
                || item.Name != mapped.Name || env.Name != state.Name)
            {
                return false;
            }

            // Pure equality guards whose alternatives all forward the
            // unchanged accumulator collapse into the unconditional skip.
            foreach (var row in decision.Clauses.Skip(1).SkipLast(1))
            {
                if (row.Patterns is not [Erlang.Pattern.Tuple { Items: [var discard, Erlang.Pattern.Literal same] }]
                    || !IsWildcard(discard) || !key.Equals(same.Value)
                    || row.Body is not Expr.Call { Module: null, DynamicRemote: false } retry
                    || retry.Function != function.Name || !MatchesVariables(
                        retry.Arguments,
                        tail,
                        acc,
                        state
                    )
                    || row.Guard is not null && (row.Guard is not Expr.Binary
                    {
                        Operator: ErlangOperators.ExactEqual, Left: Expr.RecordAccess { Value: Expr.Variable input } check,
                        Right: Expr.Literal
                    } || input.Name != state.Name || check.Name != mode.Name || check.Arity != mode.Arity || check.Index != mode.Index))
                {
                    return false;
                }
            }

            int domain = ReadSecondPairDomain(transform);
            if ((domain & AtomTypeBits) == 0 || !HasProvenRecordInput(
                function,
                2,
                mode.Name,
                mode.Arity
            )
                || ReadCallArgumentConstructions(
                    error.Arguments,
                    -1,
                    new Dictionary<string, int> { [head.Name] = 1 },
                    inputs: new Dictionary<string, int>()
                ) is not { } reject)
            {
                return false;
            }

            int drop = Label();
            int keep = Label();
            int empty = Label();
            owner.EmitNonemptyList(0, empty);
            EmitFrameAllocation(3, 4);
            SaveOutgoingX(2, 2);
            SaveOutgoingX(1, 3);
            owner.EmitListParts(
                0,
                YRegisterTag,
                1,
                YRegisterTag,
                0
            );
            owner.MoveRegister(
                XRegisterTag,
                2,
                XRegisterTag,
                1
            );
            ReloadOutgoingY(1, 0);
            var at = EmitBranchCall(transform, location);
            owner.EmitTuplePart(0, 1, 1);
            owner.EmitAtomTest(
                1,
                key.Name,
                keep,
                domain
            );
            EmitSavedRecordField(2, mode.Index, 0);
            EmitColumnComparison(0, test.Value, drop);
            EmitCallArgumentConstructions(reject, -1);
            EmitProtectedProjectionTail(error with
            {
                Module = ErlangModuleNames.Module
            }, 4, at);
            Mark(drop);
            ReloadOutgoingY(2, 2);
            ReloadOutgoingY(3, 1);
            ReloadOutgoingY(0, 0);
            EmitProtectedProjectionTail(skip, 4, at);
            Mark(keep);
            EmitOwnedRecordHeap(ConsHeapWords, 1);
            EmitFormatCons(
                XRegisterTag,
                0,
                YRegisterTag,
                3,
                1
            );
            ReloadOutgoingY(2, 2);
            ReloadOutgoingY(0, 0);
            EmitProtectedProjectionTail(next, 4, at);
            Mark(empty);
            owner.EmitNilTest(XRegisterTag, 0, failure);
            owner.MoveToX0(XRegisterTag, 1);
            EmitPreparedTail(finish with
            {
                Module = module
            }, location);

            return true;
        }
    }
}
