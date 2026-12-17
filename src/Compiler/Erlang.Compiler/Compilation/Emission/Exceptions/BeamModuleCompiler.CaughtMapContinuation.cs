using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // sys_core_fold: a discarded catch becomes a try with an empty
        // handler. Its result never escapes. Both edges rejoin before
        // preparing the tail call from the original immutable inputs.
        private bool TryEmitIgnoredCallContinuation(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Guard: null, Body: Expr.Sequence
                    {
                        Items: [.., Expr.Catch { Operand: Expr.Call body }, Expr.Call tail] steps
                    }
                } clause]
                || !HasUnconditionalParameters(clause) || clause.Patterns.Any(IsWildcard)
                || steps.SkipLast(2).Any(expression => expression is not Expr.Literal)
                || !BindColumnCall(ref tail))
            {
                return false;
            }

            var inputs = clause.Patterns.Cast<Erlang.Pattern.Variable>().ToArray();
            int count = inputs.Length;
            if (body.Arguments.Count >= FirstReservedXRegister || tail.Arguments.Count >= FirstReservedXRegister
                || !MatchesVariables(body.Arguments.Take(count).ToArray(), inputs)
                || !MatchesVariables(tail.Arguments.Take(count).ToArray(), inputs)
                || ReadConstantArguments(body.Arguments.Skip(count)) is not { } start
                || ReadConstantArguments(tail.Arguments.Skip(count)) is not { } finish)
            {
                return false;
            }

            if (body is { Function: AutoImportNames.Unlink, Arguments.Count: 1 } && owner.ResolvesErlangBif(body))
            {
                body = body with
                {
                    Module = ErlangModuleNames.Module
                };
            }
            else if (!BindColumnCall(ref body))
            {
                return false;
            }

            int handler = Label();
            int join = Label();
            EmitBranchFrame(count, 0, 1);
            owner.Op(TryEnter, YRegisterTag, count);
            owner.Operand(LabelTag, handler);
            for (int i = start.Length - 1; i >= 0; i--)
            {
                owner.EmitConstant(start[i], count + i);
            }

            var at = EmitBranchCall(body, location);
            owner.Op(TryEnd, YRegisterTag, count);
            JumpTo(join);
            Mark(handler);
            owner.Op(TryCase, YRegisterTag, count);
            Mark(join);
            for (int i = finish.Length - 1; i >= 0; i--)
            {
                owner.EmitConstant(finish[i], count + i);
            }

            for (int i = count - 1; i >= 0; i--)
            {
                ReloadOutgoingY(count - 1 - i, i);
            }

            EmitProtectedProjectionTail(tail, count + 1, at);

            return true;
        }

        // A single constructed list argument can use the call's X0
        // before the constant columns are assigned. For an expiring
        // frame, beam_trim moves the final constant past the trim.
        private sealed record ConstructedColumnCall(
            SingleProjectionCall Call,
            CallArgumentConstructions Arguments,
            int Words
        );

        private ConstructedColumnCall? ReadConstructedColumnCall(
            Expr.Call call,
            IReadOnlyDictionary<string, int> saved,
            IReadOnlyDictionary<string, int>? inputs = null
        )
        {
            if (ReadSingleProjectionCall(call, item => item is Expr.List && !TryFoldSourceConstant(item, out _)) is not { } site
                || site.Slot != call.Arguments.Count - 1 || site.Slot == 0
                || ReadCallArgumentConstructions(
                    call.Arguments,
                    -1,
                    saved,
                    inputs: inputs ?? new Dictionary<string, int>()
                ) is not { Moves.Count: 0, Loads.Count: 0 } plan)
            {
                return null;
            }

            plan.Constants.Clear();

            return new(site, plan, plan.Constructions.Sum(step => step.HeapWords));
        }

        private BeamSourceLocation EmitConstructedColumnCall(
            ConstructedColumnCall plan,
            BeamSourceLocation previous,
            Action? beforeFinalMove = null
        )
        {
            EmitCallArgumentConstructions(plan.Arguments, -1, heapChecked: true);

            return EmitSingleProjectionCall(plan.Call, previous, beforeFinalMove);
        }

        private bool TryEmitCaughtMapContinuation(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                { Guard: null, Patterns: [Erlang.Pattern.Tuple shape], Body: Expr.Call recurse },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable argument],
                    Body: Expr.Sequence
                    {
                        Items: [Expr.Call prefix, Expr.Case
                        {
                            Value: Expr.Call lookup, Clauses: [
                            {
                                Patterns: [AliasPattern alias], Guard: { } guard,
                                Body: Expr.Catch { Operand: Expr.Call action }
                            },
                            { Patterns: [Erlang.Pattern.Literal { Value: Atom missing }], Guard: null, Body: var empty }
                            ]
                        } choice]
                    }
                }]
                || !ReadOnlyField(shape, out int index, out var tag)
                || shape.Items[index] is not Erlang.Pattern.Variable projected || IsWildcard(projected)
                || recurse.Function != function.Name || !HasOrdinaryClosedTryTarget(recurse)
                || !MatchesVariables(recurse.Arguments, projected)
                || !TryReadPatternAlias(alias, out var whole, out var pattern)
                || pattern is not MapPattern
                {
                    Fields: [{ Key: Expr.Literal { Value: Atom key }, Value: Erlang.Pattern.Variable field }]
                }
                || !DistinctBindings(argument, whole, field)
                || !IsDirectStateBif(guard, AutoImportNames.IsPid, field.Name)
                || !MatchesVariables(lookup.Arguments, argument) || !BindColumnCall(ref lookup)
                || !MatchesVariables(action.Arguments, field) || !BindColumnCall(ref action)
                || !TryFoldSourceConstant(empty, out var value)
                || ReadConstructedColumnCall(
                    prefix,
                    new Dictionary<string, int>(),
                    new Dictionary<string, int> { [argument.Name] = 0 }
                ) is not { } setup)
            {
                return false;
            }

            int plain = Label();
            int caught = Label();
            int absent = Label();
            int fail = Label();
            owner.EmitRecordTest(
                plain,
                XRegisterTag,
                0,
                tag,
                shape.Items.Count
            );
            owner.EmitTuplePart(0, index, 0);
            EmitPreparedTail(recurse, location);
            Mark(plain);
            EmitFrameAllocation(1, 1, setup.Words);
            SaveOutgoingX(0, 0);
            var at = EmitConstructedColumnCall(setup, location);
            ReloadOutgoingY(0, 0);
            owner.EmitSlotKills([0]);
            at = EmitBranchCall(lookup, at);
            EmitProjectionTest(IsMap, 0, absent);
            EmitKnownMapFields(
                XRegisterTag,
                0,
                fail,
                (key, XRegisterTag, 1)
            );
            EmitProjectionTest(IsPid, 1, fail);
            owner.Op(CatchEnter, YRegisterTag, 0);
            owner.Operand(LabelTag, caught);
            owner.MoveToX0(XRegisterTag, 1);
            EmitBranchCall(action, at);
            Mark(caught);
            owner.Op(CatchEnd, YRegisterTag, 0);
            owner.EmitFrameReturn(1);
            Mark(absent);
            owner.EmitAtomTest(0, missing.Name, fail);
            owner.EmitConstant(value, 0);
            owner.EmitFrameReturn(1);
            EmitBinaryCaseFailure(choice, fail, 0);

            return true;
        }
    }
}
