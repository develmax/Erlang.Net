using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // When the result of a relaxed map comprehension is ignored, the
        // iterator continues after an effect without building a cons cell.
        // Retain a real helper definition for the ordinary emission path.
        internal static (FunctionDefinition Parent, FunctionDefinition Helper, BeamSourceLocation Location)?
            ExtractDiscardedCursorEffect(
                BeamModuleCompiler compiler,
                FunctionDefinition function,
                BeamSourceLocation location,
                HashSet<(string Name, int Arity)> declared
            )
        {
            if (!compiler.SsaTypeInferenceEnabled || compiler.ModuleOptimizationDisabled || compiler.OnLoadFunction is not null
                || compiler.IsDeclaredNative((function.Name, function.Arity)) || function.IsInlineFailure
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Variable input, var head],
                        Body: Expr.Sequence { Items: [.., Expr.Match { Pattern: var discard, Value: Expr.ListComprehension scan }, _] } sequence
                    }]
                || !IsEffectWildcard(discard) || ReadEventRecord(head) is not { Alias: { } state } record
                || !DistinctBindings(input, state) || record.Fields.ContainsKey(input.Name)
                || LocalFunctionEntries.Walk(sequence).Count(node => node is Expr.Fun or Expr.ListComprehension
                    or Expr.MapComprehension or Expr.BinaryComprehension) != 1
                || ReadDiscardedCursor(scan, input, state) is not { } plan || !ReadsCheckedMember(plan.Read, record)
                || plan.Generator.SourceLine <= 0)
                return null;

            string name = MappingName(function.Name, function.Arity);
            const int arity = 3;
            if (compiler.IsDeclaredNative((name, arity)) || !declared.Add((name, arity)))
                return null;

            var first = new Expr.Variable(input.Name);
            var second = new Expr.Variable(state.Name);
            var lifted = BuildMapIteratorHelper(
                name,
                plan.Key,
                plan.Row,
                plan.Effect,
                null,
                skipRejectedPair: true
            );
            lifted = lifted with
            {
                Arity = arity,
                RecursiveGenerator = scan,
                Clauses = lifted.Clauses.Select(clause => clause with
                {
                    Patterns = [.. clause.Patterns, input, state],
                    Body = clause.Body switch
                    {
                        Expr.List { Items: [var effect], Tail: Expr.Call next } => new Expr.Sequence([effect, Carry(next)]),
                        Expr.Call { Module: null } call when call.Function == name => Carry(call),
                        _ => clause.Body
                    }
                }).ToArray()
            };

            var at = new BeamSourceLocation(scan.PreprocessorFile ?? location.File, plan.Generator.SourceLine);
            var collect = Carry(new Expr.Call(null, name, [new Expr.Variable(MapIteratorCursor)])) with
            {
                SourceLine = at.Line,
                PreprocessorFile = at.File
            };
            var parent = ReplaceMapIteratorSite(
                function,
                scan,
                plan.Read,
                collect,
                at.Line,
                at.File
            );

            return (parent, lifted, at);

            Expr.Call Carry(Expr.Call step) => step with { Arguments = [.. step.Arguments, first, second] };
        }

        private sealed record DiscardedCursor(
            ComprehensionQualifier.MapGenerator Generator,
            Erlang.Pattern.Variable Key,
            Erlang.Pattern.Tuple Row,
            int Field,
            Expr.RecordAccess Read,
            Expr.Call Convert,
            Expr.Call Effect
        );

        private static DiscardedCursor? ReadDiscardedCursor(Expr.ListComprehension scan, Erlang.Pattern.Variable input, Erlang.Pattern.Variable state)
        {
            if (scan is not
                {
                    Items: [Expr.Call
                    {
                        DynamicRemote: false, Arguments: [Expr.Variable target,
                    Expr.Call { DynamicRemote: false, Arguments: [Expr.Variable item, Expr.Variable column, Expr.Variable environment] } convert]
                    } effect],
                    Qualifiers: [ComprehensionQualifier.MapGenerator
                    {
                        Strict: false,
                        Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable key, Erlang.Pattern.Tuple row] },
                        Source: Expr.RecordAccess { Value: Expr.Variable current } read
                    } generator]
                }
                || !DistinctBindings(input, state, key) || !IndependentVariables(
                    row.Items,
                    input,
                    state,
                    key
                )
                || target.Name != key.Name || item.Name != input.Name || state.Name != current.Name || state.Name != environment.Name
                || column.Name == VariableScopeNames.Wildcard)
                return null;

            for (int i = 0; i < row.Items.Count; i++)
            {
                if (row.Items[i] is Erlang.Pattern.Variable capture && capture.Name == column.Name)
                    return new(
                        generator,
                        key,
                        row,
                        i,
                        read,
                        convert,
                        effect
                    );
            }

            return null;
        }

        private bool TryEmitDiscardedCursorEffect(FunctionDefinition function)
        {
            if (function.RecursiveGenerator is not { } scan || function.Arity != 3 || function.Clauses.Count != 5
                || function.Clauses[1] is not
                {
                    Patterns: [_, Erlang.Pattern.Variable input, Erlang.Pattern.Variable state],
                    Body: Expr.Sequence { Items: [Expr.Call, Expr.Call] }
                }
                || ReadDiscardedCursor(scan, input, state) is not { } plan || !entries.TryGetValue((function.Name, 3), out int entry)
                || !TryResolveOrdinaryCallTarget(plan.Convert, out _) || !TryResolveOrdinaryCallTarget(plan.Effect, out _))
                return false;

            int tuple = Label();
            int skip = Label();
            int end = Label();
            int invalid = Label();
            owner.EmitNonemptyList(0, tuple);
            EmitFrameAllocation(3, 2);
            SaveOutgoingX(2, 0);
            SaveOutgoingX(1, 1);
            Call(MapIteratorModule, MapIteratorRefill, 1);
            ReloadOutgoingY(0, 2);
            ReloadOutgoingY(1, 1);
            EmitTailLocal(entry, 3, 2);
            Mark(tuple);
            EmitProjectionTest(IsTuple, 0, end);
            owner.Op(TestArity, LabelTag, invalid);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 3);
            owner.EmitTuplePart(0, 0, 3);
            owner.EmitTuplePart(0, 1, 4);
            owner.EmitTuplePart(0, 2, 0);
            EmitTupleArityGuard(4, plan.Row.Items.Count, skip);
            EmitFrameAllocation(5, 4);
            SaveOutgoingX(3, 0);
            SaveOutgoingX(0, 1);
            SaveOutgoingX(2, 2);
            SaveOutgoingX(1, 3);
            owner.EmitTuplePart(4, plan.Field, 1);
            ReloadOutgoingY(3, 0);
            var at = EmitBranchCall(plan.Convert, location);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            ReloadOutgoingY(0, 0);
            EmitRangeTrim(1, 3);
            EmitBranchCall(plan.Effect, at);
            ReloadOutgoingY(1, 2);
            ReloadOutgoingY(2, 1);
            ReloadOutgoingY(0, 0);
            EmitTailLocal(entry, 3, 3);
            Mark(skip);
            EmitTailLocal(entry, 3, null);
            Mark(end);
            owner.EmitAtomTest(0, MapIteratorEnd, invalid);
            owner.EmitConstant(Nil.Value, 0);
            owner.instructions.WriteByte(Return);
            Mark(invalid);
            owner.EmitListMappingError(
                1,
                0,
                ComprehensionErrorReasons.BadGenerator,
                default(BeamSourceLocation)
            );

            return true;
        }

        private bool TryEmitMappedMemberEffects(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Variable input, var head],
                        Body: Expr.Sequence
                        {
                            Items: [
                        Expr.Match { Pattern: Erlang.Pattern.Variable result, Value: Expr.Call first },
                        Expr.Match { Pattern: Erlang.Pattern.Variable next, Value: Expr.Call second },
                        Expr.Match
                            {
                                Pattern: var discard, Value: Expr.Case
                                {
                                    Value: Expr.Call
                                    {
                                        DynamicRemote: false, Module: MapIteratorModule, Function: MapIteratorStart,
                                        Arguments: [Expr.RecordAccess source]
                                    } start, Clauses: [
                                    {
                                        Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Nil }], Body: Expr.Call
                                        {
                                            Module: ErlangModuleNames.Module, DynamicRemote: false, Function: AutoImportNames.Error,
                                            Arguments: [Expr.Tuple
                                            {
                                                Items: [Expr.Literal { Value: Atom { Name: ComprehensionErrorReasons.BadGenerator } },
                                    Expr.RecordAccess rejected]
                                            }]
                                        }
                                    },
                                    {
                                        Guard: null, Patterns: [Erlang.Pattern.Variable cursor], Body: Expr.Call
                                        {
                                            DynamicRemote: false, Module: null
                                        } collect
                                    }]
                                }
                            },
                        Expr.RecordUpdate
                            {
                                Value: Expr.Variable prior, Fields: [
                                { Value: Expr.Variable a } left, { Value: Expr.Variable b } right]
                            } update]
                        }
                    }]
                || ReadEventRecord(head) is not { Alias: { } state } record
                || !DistinctBindings(
                    input,
                    result,
                    next,
                    state,
                    cursor
                ) || !IsEffectWildcard(discard)
                || new[] { input, result, next, cursor }.Any(v => record.Fields.ContainsKey(v.Name))
                || ReadCheckedMember(first, record) is not
                {
                    Arguments: [Expr.Call get, Expr.Variable original,
                    Expr.RecordAccess high, Expr.RecordAccess low]
                } notify || !IsImmediateBif(get)
                || ReadCheckedMember(second, record) is not { Arguments: [Expr.Variable value, Expr.RecordAccess field] } change
                || input.Name != original.Name || input.Name != value.Name || change.Index != notify.Index
                || !new[] { high, low, field, source, rejected }.All(read => ReadsCheckedMember(read, record))
                || notify.Index >= low.Index || low.Index >= high.Index || source.Index != rejected.Index
                || !MatchesVariables(
                    collect.Arguments,
                    cursor,
                    input,
                    state
                )
                || !localFunctions.TryGetValue((collect.Function, 3), out var helper)
                || helper.RecursiveGenerator is not { Qualifiers: [ComprehensionQualifier.MapGenerator] }
                || !entries.ContainsKey((collect.Function, 3)) || prior.Name != state.Name
                || update.Arity != record.Count || update.Name != record.Tag.Name || a.Name != result.Name || b.Name != next.Name
                || left.Index <= 0 || left.Index >= right.Index || right.Index >= record.Count)
                return false;

            int valid = Label();
            EmitDetailRecordTest(
                1,
                record.Count,
                record.Tag,
                failure
            );
            EmitFrameAllocation(2, 5);
            EmitFrameInitialization(0, 2);
            SaveOutgoingX(1, 3);
            SaveOutgoingX(0, 4);
            EmitNullaryValue(get, 0);
            SaveRequestField(1, notify.Index, 2);
            owner.EmitTuplePart(1, low.Index, 3);
            owner.EmitTuplePart(1, high.Index, 2);
            ReloadOutgoingY(2, 4);
            owner.EmitConstant(notify.Method, 5);
            ReloadOutgoingY(4, 1);
            var at = EmitPreparedApply(
                first,
                4,
                null,
                location
            );
            EmitSavedRecordField(3, field.Index, 1);
            SaveOutgoingX(0, 1);
            ReloadOutgoingY(4, 2);
            owner.EmitConstant(change.Method, 3);
            owner.MoveToX0(XRegisterTag, 2);
            ReloadOutgoingY(2, 2);
            ClearDetailSlots(2);
            at = EmitPreparedApply(
                second,
                2,
                null,
                at
            );
            EmitStackProjection(3, source.Index, 2);
            SaveOutgoingX(0, 0);
            ReloadOutgoingY(2, 0);
            at = EmitBranchCall(start, at);
            EmitProjectionTest(IsNil, 0, valid);
            EmitOwnedRecordHeap(3, 0);
            owner.EmitTagMatchTuple(0, (AtomTag, owner.Intern(ComprehensionErrorReasons.BadGenerator)), (YRegisterTag, 2));
            owner.Op(TailExternalCallWithFrame, BeamWire.UnsignedTag, 1);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, AutoImportNames.Error, 1));
            owner.Operand(BeamWire.UnsignedTag, 5);
            Mark(valid);
            ReloadOutgoingY(3, 2);
            ReloadOutgoingY(4, 1);
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                4
            );
            owner.MoveRegister(
                YRegisterTag,
                1,
                YRegisterTag,
                2
            );
            EmitRangeTrim(2, 3);
            EmitBranchCall(collect, at);
            EmitOwnedRecordHeap(record.Count + 1, 0);
            EmitStackRecordUpdate(
                record.Count,
                1,
                false,
                (left.Index, YRegisterTag, 0, 0),
                (right.Index, YRegisterTag, 2, 0)
            );
            owner.EmitFrameReturn(3);

            return true;
        }
    }
}
