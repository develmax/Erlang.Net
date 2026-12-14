using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // beam_ssa_destructive_update: a closed, exclusively threaded
        // record must be allocated at the caller before the fold may
        // overwrite it. Ask the same complete plan at both boundaries.
        private bool HasAllocatedFoldSeed(FunctionDefinition caller, Expr.Call seed) =>
            PlanPreparedRecordCall(caller, seed) is not null;

        private bool TryEmitPreparedRecordCall(FunctionDefinition function)
        {
            if (PlanPreparedRecordCall(function, null) is not { } plan)
            {
                return false;
            }

            plan();

            return true;
        }

        private Action? PlanPreparedRecordCall(FunctionDefinition function, Expr.Call? expected)
        {
            if (function.IsInlineFailure || owner.receiveScratchRegisters is not null
                || !CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable context, Erlang.Pattern.Variable input],
                    Body: Expr.Sequence
                    {
                        Items: [
                                Expr.Match { Pattern: Erlang.Pattern.Variable declared, Value: var initial },
                                Expr.Case
                        {
                            Value: Expr.Call
                            {
                                Arguments: [Expr.Variable source, Expr.RecordConstruction construction, Expr.Variable requirements]
                            } seed,
                            Clauses: [
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Tuple
                                {
                                    Items: [Erlang.Pattern.Literal { Value: Atom success }, var payload]
                                }],
                                Body: Expr.Sequence
                                {
                                    Items: [
                                                    Expr.Match { Pattern: Erlang.Pattern.Variable prepared, Value: Expr.Binary append },
                                                    Expr.Case
                                    {
                                        Value: Expr.Catch
                                        {
                                            Operand: Expr.Call { Arguments: [Expr.Variable primary, Expr.Variable parameters] } action
                                        }
                                    } decision]
                                }
                            },
                            {
                                Guard: null, Patterns: [AliasPattern alias],
                                Body: Expr.Sequence { Items: [Expr.Call errorLog, Expr.Variable returned] }
                            }]
                        }]
                    }
                }]
                || expected is not null && !ReferenceEquals(seed, expected)
                || !DistinctBindings(context, input, declared) || input.Name != source.Name
                || declared.Name != requirements.Name || !TryFoldSourceConstant(initial, out var required)
                || !HasOrdinaryClosedTryTarget(seed)
                || ReadSubtractedRecordFold(localFunctions[(seed.Function, seed.Arguments.Count)]) is not { } fold
                || !fold.Entries.Any(site => ReferenceEquals(site, seed))
                || !TryFoldSourceConstant(RecordExpressions.Create(construction), out var actual)
                || !actual.Equals(fold.Seed) || fold.Seed.Items.Count != fold.Width
                || fold.Seed.Items[0] is not Atom tag || tag.Name != fold.Record
                || !fold.Success.Equals(success)
                || ReadEventRecord(payload) is not { Alias: { } record } shape
                || !shape.Tag.Equals(tag) || shape.Count != fold.Width
                || !shape.Fields.TryGetValue(primary.Name, out int first)
                || prepared.Name != parameters.Name || !BindColumnCall(ref action)
                || !TryReadPatternAlias(alias, out var error, out var rejected)
                || rejected is not Erlang.Pattern.Tuple
                {
                    Items: [Erlang.Pattern.Literal { Value: Atom failure }, Erlang.Pattern.Variable reason]
                }
                || !failure.Equals(fold.Failure) || !IndependentVariables(
                    [reason],
                    context,
                    input,
                    declared,
                    error
                )
                || returned.Name != error.Name || IsWildcard(error)
                || ReadConstructedColumnCall(errorLog,
                    new Dictionary<string, int> { [error.Name] = 0, [input.Name] = 2 }) is not { } rejectedCall
                || PlanOptionalFieldAppend(append, shape, fold) is not { } emitPrefix)
            {
                return null;
            }

            var names = new HashSet<string> { context.Name, input.Name, declared.Name };
            if (!BindOnce(names, record, prepared) || !shape.Fields.Keys.All(names.Add)
                || PlanPreparedResponses(
                    decision,
                    names,
                    context,
                    record,
                    shape,
                    null
                ) is not { } respond)
            {
                return null;
            }

            return () =>
            {
                int reject = Label();
                int landing = Label();
                EmitFrameAllocation(2, 3, fold.Width + 1);
                EmitFrameInitialization(0, 1);
                SaveOutgoingX(0, 1);
                SaveOutgoingX(1, 2);
                owner.EmitTupleHeader(XRegisterTag, fold.Width, 1);
                foreach (var item in fold.Seed.Items)
                {
                    owner.LiteralOperand(item);
                }

                owner.EmitConstant(required, 2);
                ReloadOutgoingY(2, 0);
                var at = EmitBranchCall(seed, location);
                // The checked exits are all pairs. Only one tag is
                // needed, and the alias survives intact on rejection.
                owner.EmitTuplePart(0, 0, 1);
                SaveOutgoingX(0, 0);
                owner.EmitAtomTest(1, success.Name, reject);
                EmitSavedTupleField(
                    XRegisterTag,
                    0,
                    1,
                    0
                );
                var previous = emitPrefix(at);
                owner.Op(CatchEnter, YRegisterTag, 2);
                owner.Operand(LabelTag, landing);
                owner.EmitTuplePart(
                    0,
                    first,
                    1,
                    YRegisterTag
                );
                owner.Op(Swap, XRegisterTag, 0);
                owner.Operand(XRegisterTag, 1);
                previous = EmitBranchCall(action, previous);
                Mark(landing);
                owner.Op(CatchEnd, YRegisterTag, 2);
                var exits = new List<Action>();
                respond(previous, exits);
                Mark(reject);
                EmitOwnedRecordHeap(rejectedCall.Words, 0);
                EmitConstructedColumnCall(rejectedCall, at, () =>
                {
                    owner.MoveRegister(
                        YRegisterTag,
                        0,
                        YRegisterTag,
                        2
                    );
                    EmitRangeTrim(2, 1);
                });
                ReloadOutgoingY(0, 0);
                owner.EmitFrameReturn(1);
                foreach (var exit in exits)
                {
                    exit();
                }
            };
        }

        private Func<BeamSourceLocation, BeamSourceLocation>? PlanOptionalFieldAppend(
            Expr.Binary append,
            EventRecord shape,
            SubtractedRecordFold fold
        )
        {
            if (append is not
                {
                    Operator: ErlangOperators.Append,
                    Left: Expr.Case
                    {
                        Value: Expr.Variable discriminator, Clauses: [
                        { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom absent }], Body: var nil },
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Variable matched],
                            Body: Expr.List
                            {
                                Tail: null, Items: [Expr.Tuple { Items: [Expr.Literal key, Expr.Variable retained] }]
                            }
                        }]
                    },
                    Right: Expr.List
                    {
                        Items: { Count: > 0 } items,
                        Tail: Expr.Call { Arguments: [Expr.Variable field, Expr.Variable rest] } transform
                    }
                }
                || !TryFoldSourceConstant(nil, out var empty) || empty is not Nil
                || matched.Name != discriminator.Name || retained.Name != discriminator.Name
                || field.Name != discriminator.Name || !shape.Fields.TryGetValue(field.Name, out int index)
                || !shape.Fields.TryGetValue(rest.Name, out int second)
                || ReadConstantArguments(items) is not { } prefix || !BindColumnCall(ref transform))
            {
                return null;
            }

            bool atom = fold.Seed.Items[index] is Atom
                && fold.Branches.Where(branch => branch.Field == index).All(branch => branch.Type == AtomTypeBits);

            return previous =>
            {
                int present = Label();
                int join = Label();
                owner.EmitTuplePart(
                    0,
                    index,
                    0,
                    YRegisterTag
                );
                owner.EmitAtomTest(
                    0,
                    absent.Name,
                    present,
                    atom ? AtomTypeBits : 0
                );
                owner.EmitConstant(Nil.Value, 2, YRegisterTag);
                JumpTo(join);
                Mark(present);
                EmitOwnedRecordHeap(3 + ConsHeapWords, 1);
                owner.EmitTupleHeader(XRegisterTag, 2, 1);
                owner.LiteralOperand(key.Value);
                owner.Operand(XRegisterTag, 0);
                EmitBranchCons(() => owner.Operand(XRegisterTag, 1), null, 1);
                SaveOutgoingX(1, 2);
                Mark(join);
                owner.EmitTuplePart(
                    0,
                    second,
                    1,
                    YRegisterTag
                );
                var at = EmitBranchCall(transform, previous);
                EmitAppendPrefixInX1(prefix);
                ReloadOutgoingY(2, 0);
                owner.EmitSlotKills([2]);
                owner.EmitArithmeticLine(append.PreprocessorLine > 0 ? append.PreprocessorLine : append.SourceLine, ref at);
                EmitAppend();

                return at;
            };
        }

        // Preserve the selector in X0 on all failed tests. No pair
        // contract is assumed on the caught or downstream call.
        private Action<BeamSourceLocation, List<Action>>? PlanPreparedResponses(
            Expr.Case decision,
            HashSet<string> outer,
            Erlang.Pattern.Variable context,
            Erlang.Pattern.Variable record,
            EventRecord shape,
            Erlang.Pattern.Variable? acquired,
            Erlang.Pattern.Variable? alternate = null
        )
        {
            int slot = acquired is null ? 2 : 1;
            var handlers = new SortedDictionary<Atom, Action<BeamSourceLocation, List<Action>>>(AtomDispatchOrder);
            bool success = false;
            foreach (var row in decision.Clauses)
            {
                var names = new HashSet<string>(outer);
                if (row is not
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Tuple
                        {
                            Items: [Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable value]
                        }], Body: Expr.Sequence body
                    } || !BindOnce(names, value) || handlers.ContainsKey(tag))
                {
                    return null;
                }

                if (PlanPreparedRejection(
                    body,
                    names,
                    value,
                    acquired,
                    record,
                    slot
                ) is { } failure)
                {
                    handlers.Add(tag, failure);
                    continue;
                }

                if (success)
                {
                    return null;
                }

                var accept = acquired is null
                    ? PlanPreparedFollowUp(
                        body,
                        names,
                        value,
                        context,
                        record,
                        shape
                    )
                    : PlanPreparedFinal(
                        body,
                        acquired,
                        value,
                        alternate
                    );
                if (accept is null)
                {
                    return null;
                }

                handlers.Add(tag, accept);
                success = true;
            }

            if (!success || handlers.Count < 2)
            {
                return null;
            }

            return (previous, exits) =>
            {
                int fail = Label();
                var arms = handlers.Select(pair => (pair.Key, Label: Label(), Emit: pair.Value)).ToArray();
                owner.EmitTupleCheck(0, 2, fail);
                owner.EmitTuplePart(0, 0, 1);
                EmitSavedTupleField(
                    XRegisterTag,
                    0,
                    1,
                    slot
                );
                EmitAtomMatrixSelection(1, fail, arms.Select(arm => (arm.Key, arm.Label)));
                foreach (var arm in arms.Reverse())
                {
                    Mark(arm.Label);
                    arm.Emit(previous, exits);
                }

                exits.Add(() => EmitBinaryCaseFailure(decision, fail, 0));
            };
        }

        private Action<BeamSourceLocation, List<Action>>? PlanPreparedRejection(
            Expr.Sequence body,
            HashSet<string> scope,
            Erlang.Pattern.Variable value,
            Erlang.Pattern.Variable? acquired,
            Erlang.Pattern.Variable record,
            int slot
        )
        {
            var names = new HashSet<string>(scope);
            if (body.Items.ToArray() is not [
                    Expr.Match
                {
                    Pattern: Erlang.Pattern.Variable inner,
                    Value: Expr.Tuple { Items: [Expr.Literal innerTag, Expr.Variable reason] }
                },
                    Expr.Match
                {
                    Pattern: Erlang.Pattern.Variable outer,
                    Value: Expr.Tuple { Items: [Expr.Literal outerTag, Expr.Variable enclosed] }
                },
                    Expr.Call report, .. var cleanup, Expr.Variable returned]
                || !BindOnce(names, inner, outer) || value.Name != reason.Name
                || enclosed.Name != inner.Name || returned.Name != outer.Name)
            {
                return null;
            }

            Expr.Call? release = null;
            var saved = new Dictionary<string, int> { [outer.Name] = slot };
            if (acquired is null)
            {
                if (cleanup.Length != 0)
                {
                    return null;
                }

                saved.Add(record.Name, 0);
            }
            else
            {
                if (cleanup is not [Expr.Call call] || !MatchesVariables(call.Arguments, acquired)
                    || !BindColumnCall(ref call))
                {
                    return null;
                }

                saved.Add(acquired.Name, 2);
                release = call;
            }

            if (ReadConstructedColumnCall(report, saved) is not { } log)
            {
                return null;
            }

            return (previous, _) =>
            {
                EmitOwnedRecordHeap(6 + log.Words, 0);
                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.LiteralOperand(innerTag.Value);
                owner.Operand(YRegisterTag, slot);
                owner.EmitTupleHeader(YRegisterTag, 2, slot);
                owner.LiteralOperand(outerTag.Value);
                owner.Operand(XRegisterTag, 0);
                if (release is null)
                {
                    EmitConstructedColumnCall(log, previous, () => EmitRangeTrim(2, 1));
                }
                else
                {
                    var at = EmitConstructedColumnCall(log, previous);
                    ReloadOutgoingY(2, 0);
                    owner.MoveRegister(
                        YRegisterTag,
                        slot,
                        YRegisterTag,
                        2
                    );
                    EmitRangeTrim(2, 1);
                    EmitBranchCall(release, at);
                }

                ReloadOutgoingY(0, 0);
                owner.EmitFrameReturn(1);
            };
        }

        private Action<BeamSourceLocation, List<Action>>? PlanPreparedFollowUp(
            Expr.Sequence body,
            HashSet<string> names,
            Erlang.Pattern.Variable acquired,
            Erlang.Pattern.Variable context,
            Erlang.Pattern.Variable record,
            EventRecord shape
        )
        {
            if (body.Items is not [
                    Expr.Match { Pattern: Erlang.Pattern.Variable held, Value: Expr.Variable original },
                    Expr.Call report,
                    Expr.Match
                {
                    Pattern: Erlang.Pattern.Variable next,
                    Value: Expr.RecordUpdate { Value: Expr.Variable originalRecord } update
                },
                    Expr.Case { Value: Expr.Call start } decision]
                || !BindOnce(names, held, next) || original.Name != acquired.Name
                || originalRecord.Name != record.Name || update.Name != shape.Tag.Name || update.Arity != shape.Count
                || update.Fields.Count == 0 || !MatchesVariables(start.Arguments, context, next)
                || !BindColumnCall(ref start)
                || ReadConstructedColumnCall(report, new Dictionary<string, int> { [record.Name] = 0 }) is not { } log
                || PlanPreparedResponses(
                    decision,
                    names,
                    context,
                    record,
                    shape,
                    acquired,
                    held
                ) is not { } respond)
            {
                return null;
            }

            var fields = new SortedSet<int>();
            foreach (var field in update.Fields)
            {
                if (field.Index <= 0 || field.Index >= shape.Count || !fields.Add(field.Index)
                    || field.Value is not Expr.Variable source || source.Name != held.Name && source.Name != acquired.Name)
                {
                    return null;
                }
            }

            return (previous, exits) =>
            {
                EmitOwnedRecordHeap(log.Words, 0);
                var at = EmitConstructedColumnCall(log, previous);
                // The old record was exposed to the previous call.
                // Its update may not inherit the seed's uniqueness.
                EmitOwnedRecordHeap(shape.Count + 1, 0);
                EmitStackRecordUpdateTo(
                    shape.Count,
                    0,
                    1,
                    false,
                    fields.Select(index => (index, (int)YRegisterTag, 2, 0)).ToArray()
                );
                ReloadOutgoingY(1, 0);
                owner.EmitSlotKills([0, 1]);
                respond(EmitBranchCall(start, at), exits);
            };
        }

        private Action<BeamSourceLocation, List<Action>>? PlanPreparedFinal(
            Expr.Sequence body,
            Erlang.Pattern.Variable acquired,
            Erlang.Pattern.Variable value,
            Erlang.Pattern.Variable? alternate
        )
        {
            if (body.Items is not [
                    Expr.Match { Pattern: var discard, Value: Expr.Call commit },
                    Expr.Tuple { Items: [Expr.Literal tag, Expr.Variable handle, Expr.Variable result] }]
                || !IsWildcard(discard) || !MatchesVariables(commit.Arguments, acquired, value)
                || !BindColumnCall(ref commit) || result.Name != value.Name
                || handle.Name != acquired.Name && handle.Name != alternate?.Name)
            {
                return null;
            }

            return (previous, _) =>
            {
                ReloadOutgoingY(1, 1);
                ReloadOutgoingY(2, 0);
                EmitBranchCall(commit, previous);
                EmitOwnedRecordHeap(4, 0);
                owner.EmitTupleHeader(XRegisterTag, 3);
                owner.LiteralOperand(tag.Value);
                owner.Operand(YRegisterTag, 2);
                owner.Operand(YRegisterTag, 1);
                owner.EmitFrameReturn(3);
            };
        }
    }
}
