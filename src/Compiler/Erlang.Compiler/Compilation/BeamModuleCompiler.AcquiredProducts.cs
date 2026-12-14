using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record RecoverySelection(
            Atom Tag,
            Atom Retry,
            Expr.Call Resume,
            Atom Default,
            Term Constant
        );

        private RecoverySelection? ReadRecoverySelection(
            IReadOnlyList<Clause> rows, Erlang.Pattern.Variable input, HashSet<string> names
        )
        {
            if (rows is not [{ Body: Expr.Call resume } first, { Body: var fallback } second]
                || Arm(first) is not { } retry || Arm(second) is not { } normal || !retry.Tag.Equals(normal.Tag)
                || retry.Key.Equals(normal.Key) || !MatchesVariables(resume.Arguments, input)
                || !TryResolveOrdinaryCallTarget(resume, out var module) || !TryFoldSourceConstant(fallback, out var literal))
            {
                return null;
            }

            return new(
                retry.Tag,
                retry.Key,
                resume with { Module = module },
                normal.Key,
                literal
            );

            (Atom Tag, Atom Key)? Arm(Clause row)
            {
                if (row is not
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Tuple
                        {
                            Items: [
                            var kind, Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable ignored, Erlang.Pattern.Literal { Value: Atom value }] },
                            var stack
                        ]
                        }]
                    }
                    || !IsEffectWildcard(kind) || !IsEffectWildcard(stack) || !IsWildcard(ignored) && names.Contains(ignored.Name))
                {
                    return null;
                }

                return (tag, value);
            }
        }

        private sealed record AcquiredProduct(
            Expr.Case Choice,
            Expr.Call Acquire,
            Term Options,
            Atom Success,
            Atom Failure,
            Expr.Call Use,
            Term Seed,
            Expr.Call Release,
            Term? Check,
            Atom Result,
            RecoverySelection? Recovery
        );

        private AcquiredProduct? ReadAcquiredProduct(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Arity is < 1 or > 2
                || function.Clauses is not [{ Guard: null, Body: Expr.Case choice, Patterns: [Erlang.Pattern.Variable input, ..] } clause]
                || !HasUnconditionalParameters(clause))
            {
                return null;
            }

            var parameters = clause.Patterns.Cast<Erlang.Pattern.Variable>().ToArray();
            var names = parameters.Select(p => p.Name).ToHashSet(StringComparer.Ordinal);
            if (!DistinctBindings(parameters) || ReadPairInspection(choice, names) is not
                {
                    Otherwise: { Patterns: [AliasPattern alias], Body: Expr.Variable returned }
                } pair
                || !TryReadPatternAlias(alias, out var error, out var shape)
                || shape is not Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom failure }, Erlang.Pattern.Variable ignored] }
                || pair.Tag.Equals(failure) || returned.Name != error.Name || IsWildcard(error)
                || !IndependentVariables([.. parameters, error, ignored])
                || pair.Read.Arguments.Count != function.Arity + 1
                || !MatchesVariables(pair.Read.Arguments.Take(function.Arity).ToArray(), parameters)
                || !TryFoldSourceConstant(pair.Read.Arguments[^1], out var options))
            {
                return null;
            }

            Expr.Call use;
            Expr.Call release;
            Erlang.Pattern.Variable bound;
            Expr result;
            Term? check = null;
            RecoverySelection? recovery = null;
            if (pair.Body is Expr.Try
                {
                    After: null, Body: Expr.Call compute, Clauses: [
                        { Guard: null, Patterns: [Erlang.Pattern.Variable captured], Body: Expr.Sequence { Items: [Expr.Call close, var product] } }
                    ]
                } attempt && ReadRecoverySelection(attempt.Catches, input, names) is { } handler)
            {
                use = compute;
                release = close;
                bound = captured;
                result = product;
                recovery = handler;
            }
            else if (pair.Body is Expr.Sequence
            {
                Items: [
                Expr.Match { Pattern: Erlang.Pattern.Variable value, Value: Expr.Call read },
                Expr.Match { Pattern: Erlang.Pattern.Literal required, Value: Expr.Call cleanup }, var last
            ]
            })
            {
                use = read;
                release = cleanup;
                bound = value;
                result = last;
                check = required.Value;
            }
            else
            {
                return null;
            }

            if (result is not Expr.Tuple { Items: [Expr.Literal { Value: Atom tag }, Expr.Variable actual] }
                || !BindOnce(names, bound) || actual.Name != bound.Name
                || use.Arguments is not [Expr.Variable acquired, Expr.Variable original, var initial]
                || acquired.Name != pair.Value.Name || original.Name != input.Name
                || !TryFoldSourceConstant(initial, out var seed) || !TryResolveOrdinaryCallTarget(use, out var action)
                || !MatchesVariables(release.Arguments, pair.Value) || !TryResolveOrdinaryCallTarget(release, out var module))
            {
                return null;
            }

            return new(
                choice,
                pair.Read,
                options,
                pair.Tag,
                failure,
                use with { Module = action },
                seed,
                release with { Module = module },
                check,
                tag,
                recovery
            );
        }

        private bool HasAcquiredProductResult(Expr.Call call)
        {
            if (!HasOrdinaryClosedTryTarget(call)
                || ReadAcquiredProduct(localFunctions[(call.Function, call.Arguments.Count)]) is not { } plan)
            {
                return false;
            }
            if (plan.Recovery is not { } recovery)
            {
                return true;
            }

            return recovery.Constant is TupleTerm { Items.Count: 2 }
                && HasOrdinaryClosedTryTarget(recovery.Resume)
                && ReadAcquiredProduct(localFunctions[(recovery.Resume.Function, 1)]) is { Recovery: null };
        }

        private bool TryEmitAcquiredProduct(FunctionDefinition function)
        {
            if (ReadAcquiredProduct(function) is not { } plan)
            {
                return false;
            }

            bool guarded = plan.Recovery is not null;
            int frame = guarded ? 4 : 2;
            int slot = guarded ? 1 : 0;
            int open = Label();
            int failed = Label();
            int invalid = Label();
            int alternate = Label();
            EmitFrameAllocation(function.Arity, frame);
            owner.EmitSlotKills(guarded ? [0, 1, 3] : [0]);
            SaveOutgoingX(0, slot + 1);
            owner.EmitConstant(plan.Options, function.Arity);
            var at = EmitBranchCall(plan.Acquire, location);
            EmitTupleArityGuard(0, 2, invalid);
            owner.EmitTuplePart(0, 0, 1);
            EmitAtomMatrixSelection(1, invalid, new[] { (plan.Success, open), (plan.Failure, failed) }.OrderBy(p => p.Item1, AtomDispatchOrder));

            Mark(open);
            EmitRangeProjection(0, 1, slot);
            if (guarded)
            {
                owner.Op(TryEnter, YRegisterTag, 3);
                owner.Operand(LabelTag, alternate);
            }
            ReloadOutgoingY(slot + 1, 1);
            owner.EmitConstant(plan.Seed, 2);
            if (!guarded)
            {
                EmitFrameInitialization(1, 2);
            }
            ReloadOutgoingY(slot, 0);
            at = EmitBranchCall(plan.Use, at);
            SaveOutgoingX(0, guarded ? 0 : 1);
            if (guarded)
            {
                owner.Op(TryEnd, YRegisterTag, 3);
            }
            ReloadOutgoingY(slot, 0);
            if (guarded)
            {
                owner.MoveRegister(
                    YRegisterTag,
                    0,
                    YRegisterTag,
                    3
                );
            }
            EmitRangeTrim(frame - 1, 1);
            EmitBranchCall(plan.Release, at);
            if (plan.Check is { } exact)
            {
                owner.Op(ExactEqualTest, LabelTag, alternate);
                owner.Operand(XRegisterTag, 0);
                owner.LiteralOperand(exact);
            }

            EmitStackPair(plan.Result, 0, 1);
            if (plan.Recovery is { } handler)
            {
                int retry = Label();
                int fallback = Label();
                int propagate = Label();
                Mark(alternate);
                owner.Op(TryCase, YRegisterTag, 3);
                owner.EmitRecordTest(
                    propagate,
                    XRegisterTag,
                    1,
                    handler.Tag,
                    3
                );
                owner.EmitTuplePart(1, 2, 0);
                EmitAtomMatrixSelection(0, propagate, new[] { (handler.Retry, retry), (handler.Default, fallback) }
                    .OrderBy(p => p.Item1, AtomDispatchOrder));
                Mark(retry);
                ReloadOutgoingY(2, 0);
                EmitPreparedFrameTail(new EntryCall(
                    handler.Resume,
                    handler.Resume.Module,
                    [],
                    []
                ), at, 4);
                Mark(fallback);
                owner.EmitConstant(handler.Constant, 0);
                owner.EmitFrameReturn(4);
                EmitPropagatedCatch(propagate);
            }

            Mark(failed);
            owner.EmitFrameReturn(frame);
            if (!guarded)
            {
                Mark(alternate);
                owner.Op(BadMatch, XRegisterTag, 0);
            }
            Mark(invalid);
            EmitCaseEnd(CaseSourceLocation(plan.Choice));

            return true;
        }
    }
}
