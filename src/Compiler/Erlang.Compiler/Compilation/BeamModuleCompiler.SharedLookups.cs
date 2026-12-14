using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record SharedLookupSeries(
            Expr.Call Source,
            Atom Tag,
            List<(Expr.Call Call, Term[] Arguments)> Steps,
            Expr.Call Finish,
            Expr.Call? Extended
        );

        // The projected payload dies when it is loaded for the last lookup.
        // Its Y slot therefore holds the penultimate result. The last result
        // stays in X0. A list used only by the continuation survives above both.
        private SharedLookupSeries? ReadSharedLookupSeries(
            Erlang.Pattern.Variable input,
            Expr.Call source,
            Erlang.Pattern.Tuple accepted,
            IReadOnlyList<Expr> body,
            Erlang.Pattern.Variable? extra = null
        )
        {
            if (accepted.Items is not [Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable payload]
                || !DistinctBindings(input, payload) || !MatchesVariables(source.Arguments, input)
                || !TryResolveOrdinaryCallTarget(source, out _) || body.Count < 3 || body.Count >= FirstReservedXRegister)
            {
                return null;
            }

            var bound = new HashSet<string>(StringComparer.Ordinal) { input.Name, payload.Name };
            if (extra is not null && (IsWildcard(extra) || !bound.Add(extra.Name)))
            {
                return null;
            }

            var results = new List<Erlang.Pattern.Variable>();
            var steps = new List<(Expr.Call, Term[])>();
            foreach (var step in body.SkipLast(1))
            {
                if (step is not Expr.Match
                    {
                        Pattern: Erlang.Pattern.Variable output,
                        Value: Expr.Call { Arguments: [_, Expr.Variable selected, ..] } call
                    }
                    || selected.Name != payload.Name || IsWildcard(output) || !bound.Add(output.Name)
                    || call.Arguments.Count >= FirstReservedXRegister || !TryResolveOrdinaryCallTarget(call, out _))
                {
                    return null;
                }

                var literals = new Term[call.Arguments.Count];
                for (int i = 0; i < literals.Length; i++)
                {
                    if (i != 1 && !TryFoldSourceConstant(call.Arguments[i], out literals[i]))
                    {
                        return null;
                    }
                }
                steps.Add((call, literals));
                results.Add(output);
            }

            if (extra is null)
            {
                return body[^1] is Expr.Call { Arguments: [Expr.Tuple argument] } finish
                    && MatchesVariables(argument.Items, results.ToArray()) && TryResolveOrdinaryCallTarget(finish, out _)
                    ? new(
                        source,
                        tag,
                        steps,
                        finish,
                        null
                    ) : null;
            }

            return body[^1] is Expr.Case
            {
                Value: Expr.Variable choice,
                Clauses: [
                { Guard: null, Patterns: [var empty], Body: Expr.Call plain },
                { Guard: null, Patterns: [var other], Body: Expr.Call extended }]
            }
                && choice.Name == extra.Name && IsEmptyListPattern(empty) && IsWildcard(other)
                && MatchesVariables(plain.Arguments, results.ToArray())
                && MatchesVariables(extended.Arguments, [.. results, extra])
                && TryResolveOrdinaryCallTarget(plain, out _) && TryResolveOrdinaryCallTarget(extended, out _)
                ? new(
                    source,
                    tag,
                    steps,
                    plain,
                    extended
                ) : null;
        }

        private void EmitSharedLookupSeries(SharedLookupSeries plan, int rejected, bool listProven)
        {
            int count = plan.Steps.Count;
            int retained = count - 1;
            int payload = retained - 1;
            int frame = retained + (plan.Extended is null ? 0 : 1);
            EmitFrameAllocation(plan.Extended is null ? 1 : 2, frame);
            EmitFrameInitialization(0, retained);
            if (plan.Extended is not null)
            {
                SaveOutgoingX(1, retained);
            }

            var at = EmitBranchCall(plan.Source, location);
            EmitDetailRecordTest(
                0,
                2,
                plan.Tag,
                rejected,
                HasTupleResult([plan.Source], null) ? TupleTypeBits : 0
            );
            SaveRequestField(0, 1, payload);
            for (int index = 0; index < count; index++)
            {
                var (call, literals) = plan.Steps[index];
                Load(payload, 1);
                if (index == count - 1)
                {
                    SaveOutgoingX(0, payload);
                }

                for (int i = literals.Length - 1; i >= 0; i--)
                {
                    if (i != 1)
                    {
                        owner.EmitConstant(literals[i], i);
                    }
                }
                at = EmitBranchCall(call, at);
                if (index < payload)
                {
                    SaveOutgoingX(0, index);
                }
            }

            if (plan.Extended is null)
            {
                EmitOwnedRecordHeap(count + 1, 1);
                owner.EmitTupleHeader(XRegisterTag, count, 0);
                for (int i = 0; i < retained; i++)
                {
                    owner.Operand(YRegisterTag, i);
                }
                owner.Operand(XRegisterTag, 0);
                EmitRetiredBranch(plan.Finish, frame, at);

                return;
            }

            int other = Label();
            owner.Op(IsNil, LabelTag, other);
            if (listProven)
            {
                owner.EmitTypedRegister(retained, ProperListTypeBits, registerTag: YRegisterTag);
            }
            else
            {
                owner.Operand(YRegisterTag, retained);
            }

            for (int i = retained - 1; i > 0; i--)
            {
                Load(i, i);
            }
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                retained
            );
            Load(0);
            EmitRetiredBranch(plan.Finish, frame, at);

            Mark(other);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                retained
            );
            for (int i = retained - 1; i > 0; i--)
            {
                Load(i, i);
            }
            Load(retained, count);
            Load(0);
            EmitRetiredBranch(plan.Extended, frame, at);
        }

        private bool TryEmitGuardedLookupSeries(FunctionDefinition function, int failure)
        {
            if (recursiveClosure is not null || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || owner.IsDeclaredNative((function.Name, function.Arity)) || function.Clauses is not [
                {
                    Patterns: [Erlang.Pattern.Variable input, Erlang.Pattern.Variable extra],
                    Body: Expr.Sequence
                    {
                        Items: [Expr.Match { Pattern: Erlang.Pattern.Tuple pair, Value: Expr.Call source } match, ..] items
                    }
                } first, var second]
                || ReadConjunctiveEntryTests(first) is not { } tests
                || ReadConjunctiveEntryTests(second) is not { } alternative || PlanInsertedTail(second) is not { } fallback
                || ReadSharedLookupSeries(
                    input,
                    source,
                    pair,
                    items.Skip(1).ToArray(),
                    extra
                ) is not { } series)
            {
                return false;
            }

            int other = Label();
            int invalid = Label();
            foreach (var (test, register) in tests)
            {
                EmitProjectionTest(test, register, other);
            }
            EmitSharedLookupSeries(series, invalid, tests.Contains(((byte)IsList, 1)));

            Mark(other);
            foreach (var (test, register) in alternative)
            {
                EmitProjectionTest(test, register, failure);
            }
            fallback();
            EmitColumnMatchFailure(
                invalid,
                match,
                XRegisterTag,
                0
            );

            return true;
        }
    }
}
