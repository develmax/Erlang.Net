using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record PreparedTupleList(
            Term[] Constants,
            (Atom Tag, int? Slot)[] Pairs,
            Expr.RecordAccess? Projection
        )
        {
            public int Words => Constants.Length * ConsHeapWords + Pairs.Length * (3 + ConsHeapWords);
        }

        // The first non-literal pair may consume a projection. Subsequent
        // pairs have only stack operands and can be built back to front.
        private static PreparedTupleList? ReadPreparedTupleList(
            Expr expression,
            IReadOnlyDictionary<string, int> slots,
            Erlang.Pattern.Variable? record
        )
        {
            if (expression is not Expr.List { Tail: null, Items.Count: > 0 } list)
            {
                return null;
            }

            var constants = new List<Term>();
            var pairs = new List<(Atom, int?)>();
            Expr.RecordAccess? projection = null;
            foreach (var item in list.Items)
            {
                if (pairs.Count == 0 && TryFoldSourceConstant(item, out var constant))
                {
                    constants.Add(constant);
                    continue;
                }

                if (item is not Expr.Tuple { Items: [Expr.Literal { Value: Atom key }, var value] })
                {
                    return null;
                }

                if (value is Expr.Variable variable && slots.TryGetValue(variable.Name, out int source))
                {
                    pairs.Add((key, source));
                }
                else if (pairs.Count == 0 && value is Expr.RecordAccess { Value: Expr.Variable input } field
                    && input.Name == record?.Name)
                {
                    projection = field;
                    pairs.Add((key, null));
                }
                else
                {
                    return null;
                }
            }

            return pairs.Count != 0 ? new(constants.ToArray(), pairs.ToArray(), projection) : null;
        }

        private void EmitPreparedTupleList(PreparedTupleList list)
        {
            int? tail = null;
            foreach (var (tag, slot) in list.Pairs.Reverse())
            {
                int register = slot is null ? 0 : tail is null ? 1 : 2;
                owner.EmitTupleHeader(XRegisterTag, 2, register);
                owner.LiteralOperand(tag);
                owner.Operand(slot.HasValue ? YRegisterTag : XRegisterTag, slot ?? 0);
                int destination = slot.HasValue ? 1 : 0;
                EmitBranchCons(() => owner.Operand(XRegisterTag, register), tail, destination);
                tail = destination;
            }

            foreach (var literal in list.Constants.Reverse())
            {
                EmitBranchCons(() => owner.LiteralOperand(literal), tail, tail!.Value);
            }
        }

        private sealed record FormattedFieldReturn(
            Atom Outer,
            Atom Label,
            Term Code,
            Expr.RecordAccess Field,
            Expr.RecordAccess Tail,
            PrefixedReturn Text,
            Expr.Binary Begin,
            Term Prefix,
            Expr.Binary End,
            Term Suffix
        );

        private FormattedFieldReturn? ReadFormattedFieldReturn(Expr expression, Erlang.Pattern.Variable record)
        {
            if (expression is not Expr.Tuple
                {
                    Items: [Expr.Literal { Value: Atom outer },
                    Expr.List
                    {
                        Items: [Expr.Tuple
                        {
                            Items: [
                        Expr.Literal { Value: Atom label } marker,
                        Expr.Tuple { Items: [var code, Expr.RecordAccess field, Expr.Call collect] }]
                        }],
                        Tail: Expr.RecordAccess tail
                    }]
                }
                || !TryFoldSourceConstant(code, out var status)
                || ReadPrefixedReturn(new Expr.Tuple([marker, collect])) is not { } text
                || !TryResolveOrdinaryCallTarget(collect, out var target)
                || text.Body is not Expr.Binary
                {
                    Operator: ErlangOperators.Append, Left: var prefix, Right: Expr.Binary
                    {
                        Operator: ErlangOperators.Append, Left: Expr.RecordAccess repeated, Right: var suffix
                    } end
                } begin
                || !TryFoldSourceConstant(prefix, out var before) || !TryFoldSourceConstant(suffix, out var after)
                || repeated.Index != field.Index || new[] { field, repeated, tail }.Any(access =>
                    access.Value is not Expr.Variable value || value.Name != record.Name
                    || access.Name != field.Name || access.Arity != field.Arity))
            {
                return null;
            }

            return new(
                outer,
                label,
                status,
                field,
                tail,
                text with { Collect = collect with { Module = target } },
                begin,
                before,
                end,
                after
            );
        }

        private void EmitFormattedFieldReturn(FormattedFieldReturn plan)
        {
            EmitFrameAllocation(2, 2);
            SaveOutgoingX(1, 1);
            EmitRangeProjection(1, plan.Field.Index, 0);
            owner.EmitConstant(plan.Suffix, 1);
            ReloadOutgoingY(0, 0);
            var at = location;
            owner.EmitArithmeticLine(plan.End.SourceLine, ref at);
            EmitAppend();
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            owner.EmitConstant(plan.Prefix, 0);
            owner.EmitArithmeticLine(plan.Begin.SourceLine, ref at);
            EmitAppend();
            EmitAppendPrefixInX1(plan.Text.Between);
            owner.EmitConstant(plan.Text.Prefix, 0);
            EmitAppend();
            EmitBranchCall(plan.Text.Collect, at);
            EmitOwnedRecordHeap(4 + 3 + ConsHeapWords + 3, 1);
            EmitSavedRecordField(1, plan.Tail.Index, 1);
            owner.EmitTupleHeader(XRegisterTag, 3);
            owner.LiteralOperand(plan.Code);
            owner.Operand(YRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            EmitWrappingPair(plan.Label, 0);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), 1, 0);
            EmitWrappingPair(plan.Outer, 0);
            owner.EmitFrameReturn(2);
        }

        private bool TryEmitProtectedAcquisition(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } },
                    Erlang.Pattern.Variable record, Erlang.Pattern.Variable source, Erlang.Pattern.Variable context, var ignored],
                    Body: Expr.Sequence
                    {
                        Items: [
                        var setup,
                        Expr.Match { Pattern: Erlang.Pattern.Variable directory, Value: Expr.Call prepare },
                        Expr.Match { Pattern: Erlang.Pattern.Variable items, Value: Expr.Call build },
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable environment, Value: Expr.Catch
                            {
                                Operand: Expr.Call
                                {
                                    Arguments: [var key, Expr.Variable ownerArg, Expr.Variable elements]
                                } generate
                            }
                        },
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable handle, Value: Expr.Catch
                            {
                                Operand: Expr.Call
                                {
                                    Arguments: [Expr.Tuple { Items: [Expr.Literal { Value: Atom tag }, Expr.Variable value] }, var input]
                                } create
                            }
                        },
                        Expr.Case
                        {
                            Value: Expr.Variable selector, Clauses: [
                            {
                                Guard: { } guard, Patterns: [Erlang.Pattern.Variable same], Body: Expr.Sequence
                                {
                                    Items: [
                                Expr.Call effect, Expr.Call success]
                                }
                            },
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Variable error], Body: Expr.Call
                                {
                                    Arguments: [Expr.Tuple
                                    {
                                        Items: [
                                    Expr.Literal { Value: Atom failure }, Expr.Variable rejected, var details]
                                    }]
                                } fail
                            }]
                        }]
                    }
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.False } },
                    Erlang.Pattern.Variable fallback, ..]
                } negative]
                || !HasUnconditionalParameters(negative with { Patterns = negative.Patterns.Skip(1).ToArray() })
                || IsWildcard(fallback) || ReadFormattedFieldReturn(negative.Body, fallback) is not { } other
                || !DistinctBindings(
                    record,
                    source,
                    context,
                    directory,
                    items,
                    environment,
                    handle,
                    error
                )
                || !(IsEffectWildcard(ignored) || ignored is Erlang.Pattern.Variable extra
                    && DistinctBindings(
                        record,
                        source,
                        context,
                        directory,
                        items,
                        environment,
                        handle,
                        error,
                        extra
                    ))
                || !MatchesVariables(prepare.Arguments, source) || !TryResolveOrdinaryCallTarget(prepare, out var read)
                || !MatchesVariables(build.Arguments, record, context) || !TryResolveOrdinaryCallTarget(build, out var collect)
                || ownerArg.Name != record.Name || elements.Name != items.Name || value.Name != source.Name
                || !TryFoldSourceConstant(key, out var constant) || !TryResolveOrdinaryCallTarget(generate, out var generateModule)
                || selector.Name != handle.Name || same.Name != handle.Name || !IsDirectStateBif(guard, AutoImportNames.IsPort, handle.Name)
                || !MatchesVariables(effect.Arguments, record, handle) || !MatchesVariables(success.Arguments, record, handle)
                || !TryResolveOrdinaryCallTarget(effect, out var apply) || !TryResolveOrdinaryCallTarget(success, out var deliver)
                || error.Name != rejected.Name || !TryResolveOrdinaryCallTarget(fail, out var terminal, allowControlTransfer: true)
                || ReadFeedbackEffect(setup) is not { } start)
            {
                return false;
            }

            if (!TryResolveOrdinaryCallTarget(create, out var factory))
            {
                if (create is not { Function: AutoImportNames.OpenPort, DynamicRemote: false } || !owner.ResolvesErlangBif(create))
                {
                    return false;
                }

                factory = ErlangModuleNames.Module;
            }

            var saved = new Dictionary<string, int>(StringComparer.Ordinal)
            {
                [directory.Name] = 0,
                [source.Name] = 1,
                [record.Name] = 2,
                [environment.Name] = 4
            };
            if (ReadPreparedTupleList(input, saved, null) is not { } options
                || ReadPreparedTupleList(details, saved, record) is not { Projection: { } access } failureList
                || access.Name != other.Field.Name || access.Arity != other.Field.Arity
                || !ProvesForwardedRecord(function, 1, access)
                || !HasOnlyLocalCalls(function, function.Arity, (_, call) => HasBooleanExit(call.Arguments[0], [])))
            {
                return false;
            }

            int caught = Label();
            int acquired = Label();
            int reject = Label();
            int alternate = Label();
            owner.EmitAtomTest(0, ErlangBooleanAtoms.True, alternate);
            EmitFrameAllocation(4, 5);
            owner.EmitSlotKills([0, 3]);
            SaveOutgoingX(2, 1);
            SaveOutgoingX(1, 2);
            SaveOutgoingX(3, 4);
            var at = EmitFeedbackEffect(start, location);
            ReloadOutgoingY(1, 0);
            at = EmitBranchCall(prepare with { Module = read }, at);
            ReloadOutgoingY(2, 2);
            SaveOutgoingX(0, 0);
            ReloadOutgoingY(4, 1);
            EmitFrameInitialization(4, 5);
            owner.MoveToX0(XRegisterTag, 2);
            at = EmitBranchCall(build with { Module = collect }, at);
            EnterCatch(4, caught);
            ReloadOutgoingY(2, 1);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                2
            );
            owner.EmitConstant(constant, 0);
            at = EmitBranchCall(generate with { Module = generateModule }, at);
            EndCatch(4, caught);
            SaveOutgoingX(0, 4);
            EnterCatch(3, acquired);
            EmitOwnedRecordHeap(options.Words + 3, 0);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(tag);
            owner.Operand(YRegisterTag, 1);
            EmitPreparedTupleList(options);
            at = EmitBranchCall(create with { Module = factory }, at);
            EndCatch(3, acquired);
            SaveOutgoingX(0, 3);
            owner.Op(IsPort, LabelTag, reject);
            owner.Operand(YRegisterTag, 3);
            ReloadOutgoingY(3, 1);
            owner.MoveRegister(
                YRegisterTag,
                2,
                YRegisterTag,
                4
            );
            EmitRangeTrim(3, 2);
            ReloadOutgoingY(1, 0);
            var used = EmitBranchCall(effect with { Module = apply }, at);
            ReloadOutgoingY(0, 1);
            ReloadOutgoingY(1, 0);
            EmitPreparedFrameTail(new EntryCall(
                success,
                deliver,
                [],
                []
            ), used, 2);

            Mark(reject);
            EmitOwnedRecordHeap(failureList.Words + 4, 0);
            EmitSavedRecordField(2, access.Index, 0);
            EmitPreparedTupleList(failureList);
            owner.EmitTupleHeader(XRegisterTag, 3);
            owner.LiteralOperand(failure);
            owner.Operand(YRegisterTag, 3);
            owner.Operand(XRegisterTag, 0);
            EmitPreparedFrameTail(new EntryCall(
                fail,
                terminal,
                [],
                []
            ), at, 5);
            Mark(alternate);
            EmitFormattedFieldReturn(other);

            return true;
        }
    }
}
