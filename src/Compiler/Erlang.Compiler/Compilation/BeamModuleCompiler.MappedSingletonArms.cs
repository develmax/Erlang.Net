using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record MappedSingletonArm(
            Atom Key,
            Expr.Call Invoke,
            Term Parameter,
            Expr.Call? Map = null,
            Expr.Fun? Mapper = null,
            Expr.Match? Check = null,
            bool ProperResult = false
        );

        private MappedSingletonArm? ReadMappedSingletonArm(Clause row)
        {
            if (row is not { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom key }, Erlang.Pattern.Variable data] }
                || !DistinctBindings(data))
            {
                return null;
            }
            if (row.Body is Expr.Call { Arguments: [Expr.Variable input, var value] } direct
                && data.Name == input.Name && HasOrdinaryClosedTryTarget(direct)
                && TryFoldSourceConstant(value, out var constant))
            {
                return new(key, direct, constant);
            }

            if (row.Body is not Expr.Case
                {
                    Value: Expr.Variable subject, Clauses: [
                    {
                        Guard: { } guard, Patterns: [Erlang.Pattern.Variable list],
                        Body: Expr.Call
                        {
                            Arguments: [Expr.Call { Arguments: [Expr.Fun { SelfName: null } closure, Expr.Variable items] } map, var argument]
                        } mapped
                    },
                    {
                        Guard: null, Patterns: [var ignored], Body: Expr.Sequence
                        {
                            Items: [
                                Expr.Match
                            {
                                Pattern: Erlang.Pattern.List { Items: [Erlang.Pattern.Variable one], Tail: null },
                                Value: Expr.Call
                                {
                                    Arguments: [Expr.List { Items: [Expr.Variable single], Tail: null }, var option]
                                } invoke
                            } match, Expr.Variable returned
                            ]
                        }
                    }
                ]
                } || !DistinctBindings(data, list) || data.Name != subject.Name || !IsWildcard(ignored)
                || !IsDirectStateBif(guard, AutoImportNames.IsList, list.Name)
                || !DistinctBindings(data, one) || single.Name != data.Name || returned.Name != one.Name
                || items.Name != list.Name || !HasNoLiveCaptures(closure, [data, list])
                || !BindColumnCall(ref map) || !HasOrdinaryClosedTryTarget(invoke)
                || !HasOrdinaryClosedTryTarget(mapped) || invoke.Function != mapped.Function
                || !TryFoldSourceConstant(argument, out var parameter)
                || !TryFoldSourceConstant(option, out var scalar) || !parameter.Equals(scalar))
            {
                return null;
            }

            bool proper = localFunctions[(invoke.Function, 2)].Clauses.All(clause =>
            {
                var result = clause.Body is Expr.Sequence { Items: [.., var last] } ? last : clause.Body;

                return result is Expr.ListComprehension or Expr.List { Tail: null } or Expr.Literal { Value: Nil }
                    || result is Expr.Call call && DirectiveTarget(call) is { IsRecursiveListMapper: true, RecursiveGenerator: not null };
            });

            return new(
                key,
                invoke,
                parameter,
                map,
                closure,
                match,
                proper
            );
        }

        private bool TryEmitMappedSingletonArms(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Arity != 2 || function.Clauses.Count < 3
                || !function.Clauses.Any(c => c.Body is Expr.Case { Clauses.Count: 2 })
                || function.Clauses.Any(c => c.Patterns[0] is not Erlang.Pattern.Literal { Value: Atom }))
            {
                return false;
            }

            var plans = new List<MappedSingletonArm>();
            foreach (var clause in function.Clauses)
            {
                if (ReadMappedSingletonArm(clause) is not { } plan || plans.Any(p => p.Key.Equals(plan.Key)))
                {
                    return false;
                }
                if (plan.Mapper is { CoreOrdinal: null } callback)
                {
                    plan = plan with
                    {
                        Mapper = callback with
                        {
                            CoreOrdinal = plans.Count(p => p.Mapper is not null)
                        }
                    };
                }
                plans.Add(plan);
            }

            int failure = owner.nextLabel - 2;
            var arms = plans.OrderByDescending(arm => arm.Key, MapKeyOrder)
                .Select(arm => (Plan: arm, Target: Label())).ToArray();
            owner.EmitMembershipSelect(0, failure, arms.Reverse().Select(arm => ((Term)arm.Plan.Key, arm.Target)));
            var failures = new List<(int Label, Expr.Match Check)>();
            int continuation = Label();
            int last = Array.FindLastIndex(arms, arm => arm.Plan.Mapper is not null);
            foreach (var (arm, entry) in arms)
            {
                Mark(entry);
                if (arm.Mapper is null)
                {
                    owner.MoveToX0(XRegisterTag, 1);
                    owner.EmitConstant(arm.Parameter, 1);
                    EmitPreparedTail(arm.Invoke, location);
                    continue;
                }

                int scalar = Label();
                int badmatch = Label();
                failures.Add((badmatch, arm.Check!));
                owner.Op(IsList, LabelTag, scalar);
                owner.Operand(XRegisterTag, 1);
                owner.Op(AllocateHeap, BeamWire.UnsignedTag, 0);
                owner.EmitClosureHeap(0, 2, 1);
                EmitGeneralClosure(arm.Mapper, heapChecked: true);
                // As in selected closures, umatch_list folds annotated rows from
                // the right. The work list for lifted bodies reverses that order.
                owner.coreDefinitionOrdinals.TryAdd(owner.closures[^1].Name, plans.Count - 1 - plans.IndexOf(arm));
                var at = EmitBranchCall(arm.Map!, location);
                owner.EmitConstant(arm.Parameter, 1);
                EmitProtectedProjectionTail(arm.Invoke, 0, at);

                Mark(scalar);
                EmitFrameAllocation(2, 0, ConsHeapWords);
                EmitBranchCons(() => owner.Operand(XRegisterTag, 1), null, 0);
                owner.EmitConstant(arm.Parameter, 1);
                EmitBranchCall(arm.Invoke, location);
                owner.EmitNonemptyList(0, badmatch);
                owner.EmitListParts(
                    0,
                    XRegisterTag,
                    1,
                    XRegisterTag,
                    2
                );
                owner.Op(IsNil, LabelTag, badmatch);
                if (arm.ProperResult)
                {
                    owner.EmitTypedRegister(2, ProperListTypeBits);
                }
                else
                {
                    owner.Operand(XRegisterTag, 2);
                }
                if (entry != arms[last].Target)
                {
                    JumpTo(continuation);
                    continue;
                }
                Mark(continuation);
                owner.MoveToX0(XRegisterTag, 1);
                owner.EmitFrameReturn(0);
            }

            foreach (var (label, check) in failures)
            {
                EmitColumnMatchFailure(
                    label,
                    check,
                    XRegisterTag,
                    0
                );
            }

            return true;
        }
    }
}
