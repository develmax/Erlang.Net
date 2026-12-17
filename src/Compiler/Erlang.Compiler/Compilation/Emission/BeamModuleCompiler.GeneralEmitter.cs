using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private Dictionary<(string Name, int Arity), (int Slots, int Labels, int ListFailures, IReadOnlyDictionary<int, int>? TupleFrames, bool ReverseFrameSlots)> PlanGeneralFunctions(
        IReadOnlyList<FunctionDefinition> functions,
        IReadOnlyList<BeamSourceLocation> sourceLines,
        IReadOnlyDictionary<(string Name, int Arity), FunctionDefinition> localFunctions
    )
    {
        var plans = new Dictionary<(string Name, int Arity), (int Slots, int Labels, int ListFailures, IReadOnlyDictionary<int, int>? TupleFrames, bool ReverseFrameSlots)>();
        var placeholderEntries = localFunctions.Keys.ToDictionary(key => key, _ => 2);
        placeholderEntries.Add(("module_info", 0), 2);
        placeholderEntries.Add(("module_info", 1), 2);
        foreach (var function in functions)
        {
            if (ReadCapturedTableList(function, localFunctions) is not null)
            {
                placeholderEntries.TryAdd((MappingName(function.Name, 0), 2), 2);
            }
            if (ReadPageComprehension(function, localFunctions) is not null)
            {
                placeholderEntries.TryAdd((MappingName(function.Name, function.Arity), 3), 2);
            }
        }
        for (int index = 0; index < functions.Count; index++)
        {
            var function = functions[index];
            if (function.IsInlineFailure || writableBinaryListOwners.ContainsKey((function.Name, function.Arity))
                || HasMapIteratorHelper((function.Name, function.Arity))
                || writableBinaryListHelpers.ContainsKey((function.Name, function.Arity)))
            {
                continue;
            }

            if (tupleMappingCases.ContainsKey((function.Name, function.Arity)) || capturedListFilters.ContainsKey((function.Name, function.Arity)))
            {
                continue;
            }

            if (ReadDiscardedListCalls(function, localFunctions) is not null || ReadTableProjection(function.Clauses) is not null
                || ReadSplitListJoin(function.Clauses) is not null || ReadColumnMapping(function.Clauses) is not null
                || ReadAllocatorRows(function.Clauses) is not null)
            {
                continue;
            }

            nestedListGenerators.TryGetValue(function.Name, out var nestedGenerator);
            bool emptyScan = emptyComprehensionScans.Contains((function.Name, function.Arity));
            bool nestedCall = function.Clauses is [{ Body: Expr.Call call }]
                && call.Arguments.Any(argument => argument is Expr.Call
                    or Expr.Tuple { Items: [Expr.Literal { Value: Atom }, Expr.Call] }
                    or Expr.Binary { Operator: ErlangOperators.Append, Left: Expr.Call });
            bool computedScalar = function.Clauses is [
            {
                Body: Expr.Unary { Operator: ErlangOperators.Not, Operand: Expr.Call }
                or Expr.Binary { Operator: ErlangOperators.Plus, Left: Expr.Literal, Right: Expr.Call }
            }];
            bool optionDispatch = function.Clauses is [
                {
                    Body: Expr.Case
                    {
                        Value: Expr.Call
                        {
                            Module: not null, Arguments: [Expr.Literal, Expr.Variable, Expr.Literal]
                        }, Clauses: [{ Patterns: [Pattern.Literal { Value: Atom }] }, { Patterns: [Pattern.Literal { Value: Atom }] }]
                    }
                }];
            bool detailTab = function.Clauses is [
            {
                Body: Expr.Sequence
                {
                    Items: [
                Expr.Match { Value: Expr.Call { Module: null } },
                Expr.Match { Pattern: Pattern.Literal, Value: Expr.Call { Module: not null } }, Expr.Variable]
                }
            }]
                || function.Clauses is [
                    {
                        Body: Expr.Sequence
                        {
                            Items: [
                    Expr.Match, Expr.Call, Expr.Call, Expr.Match,
                    Expr.Match { Value: Expr.Call { Function: AutoImportNames.Apply } }, Expr.Call, Expr.Call, Expr.Variable]
                        }
                    }];
            bool pageRecord = function.Clauses is [
                {
                    Body: Expr.Sequence
                    {
                        Items: [
                Expr.Call, Expr.Call, Expr.Match, Expr.Call, Expr.Call, Expr.Tuple { Items: [Expr.Variable, Expr.RecordConstruction] }]
                    }
                }];
            bool mapDefaultCase = function.Clauses is [
                {
                    Body: Expr.Sequence
                    {
                        Items: [
                Expr.Match { Value: Expr.Call { Module: "maps", Function: "get" } }, Expr.Case]
                    }
                }];
            bool detailPage = function.Clauses is [
                {
                    Body: Expr.Sequence
                    {
                        Items: [
                Expr.Match, Expr.Call { Module: not null, Arguments: [Expr.Variable, Expr.Literal, Expr.Variable] }
            ]
                    }
                }] || function.Clauses is [
                    {
                        Body: Expr.Sequence
                        {
                            Items: [
                Expr.Match, Expr.Match, Expr.Match { Value: Expr.Call { Arguments: [_, _, _, Expr.Call] } }, Expr.Call
            ]
                        }
                    }];
            bool interleavedCalls = function.Clauses is [
                {
                    Patterns: [], Body: Expr.Sequence
                    { Items: [Expr.Call, Expr.Match, .., Expr.Call, Expr.List or Expr.Binary { Operator: ErlangOperators.Append }] }
                }];
            bool matchCase = function.Clauses is [{ Body: Expr.Sequence { Items: [Expr.Match, Expr.Case] } } clause]
                && ReadSignedWidth(clause) is null
                || function.Clauses is [
                    {
                        Body: Expr.Sequence
                        {
                            Items: [
                    Expr.Match { Value: Expr.Call { Module: null } },
                    Expr.Match { Value: Expr.Call { Module: not null } },
                    Expr.Match { Value: Expr.Call { Module: not null } },
                    Expr.Case
                ]
                        }
                    }];
            bool nestedCase = function.Clauses is [{ Body: Expr.Case decision }]
                && decision.Clauses.Any(branch => branch.Body is Expr.Case or Expr.Maybe
                    or Expr.Sequence { Items: [Expr.Match { Value: Expr.Case }, Expr.Case] });
            bool configuredTable = function.Clauses is [
                {
                    Body: Expr.Case
                    {
                        Clauses: [
                        { Body: Expr.Sequence { Items: [Expr.Match, Expr.Match, Expr.Match, Expr.Match, Expr.Call] } },
                        { Body: Expr.Call }, { Body: Expr.Call }
            ]
                    }
                }];
            bool taggedParser = function.Clauses is [
                {
                    Body: Expr.Case
                    {
                        Clauses: [
                        { Patterns: [Pattern.Tuple], Body: Expr.Call { Arguments: [Expr.Tuple { Items: [Expr.Literal, Expr.Tuple] }] } },
                        { Patterns: [Pattern.Tuple], Body: Expr.Call { Module: null } }, ..
            ]
                    }
                }];
            bool recordDetails = function.Clauses is [
                {
                    Body: Expr.Case
                    {
                        Clauses: [
                        {
                            Body: Expr.Sequence
                            {
                                Items: [Expr.Match, Expr.Match
                                {
                                    Value: Expr.Call
                                    { Arguments: [_, Expr.List { Items: [Expr.RecordAccess, _] }] }
                                }, Expr.Tuple]
                            }
                        }, _
            ]
                    }
                }];
            bool collectionBody = function.Clauses is [{ Body: Expr.Sequence { Items: [Expr.Match { Pattern: Pattern.Tuple }, Expr.Call] } } tupleCall]
                && ReadLocalBinding(tupleCall) is null
                || function.Clauses is [{ Body: Expr.Sequence { Items: [Expr.Match, Expr.ListComprehension] } }]
                || function.Clauses is [{ Body: Expr.Sequence { Items: [Expr.Match, Expr.Call { Function: var helper }] } }]
                    && helper == MappingName(function.Name, function.Arity);
            bool sequenceFields = function.Clauses is [{ Body: Expr.Sequence sequence } single]
                && sequence.Items.OfType<Expr.Match>().Any(match => match.Pattern is Pattern.Tuple or Pattern.List)
                && ReadLocalBinding(single) is null;
            bool signedByteMatch = function.Clauses is [{ Body: Expr.Sequence signedSequence }]
                && signedSequence.Items.OfType<Expr.Match>().Any(match => match.Pattern is BitPattern
                {
                    Segments: [{ Specification: { Type: BitSegmentTypes.Integer, Signed: true, Unit: BitSyntaxDefaults.BinaryUnit } }]
                });
            bool protectedExpression = function.Clauses is [{ Body: Expr.Try } protectedClause]
                && ReadProtectedCall(protectedClause) is null;
            bool computedRecord = function.Clauses is [{ Body: Expr.RecordConstruction record }]
                && RequiresRecordFrame(RecordExpressions.Create(record));
            bool generalClosure = function.Clauses is [{ Guard: null, Body: Expr.Fun { SelfName: null } anonymous } parent]
                && HasUnconditionalParameters(parent)
                && ReadReturnedClosure(
                    function,
                    parent,
                    anonymous,
                    sourceLines[index],
                    0,
                    0,
                    null
                ) is null;
            bool computedAppend = function.Clauses is [{ Body: Expr.Binary { Operator: ErlangOperators.Append } append }]
                && !IsDirectAppend(append);
            bool catchExpression = function.Clauses is [{ Body: Expr.Catch }]
                || function.Clauses is [{ Body: Expr.Tuple tuple }] && tuple.Items.Any(item => item is Expr.Catch);
            bool recordPredicate = function.Clauses is [{ Body: var recordBody }] && ReadRecordTest(recordBody) is not null;
            bool numericComparison = function.Clauses is [{ Body: Expr.Binary binary }] && IsNumericEquality(binary);
            bool subtraction = function.Clauses is [
            {
                Body: Expr.Binary { Operator: ErlangOperators.Minus }
                or Expr.Unary { Operator: ErlangOperators.Minus, Operand: not Expr.Literal }
            }];
            bool functionReference = function.Clauses is [{ Body: Expr.Call or Expr.Tuple or Expr.List } referenceClause]
                && LocalFunctionEntries.Walk(referenceClause.Body).Any(expression => expression is Expr.FunctionReference);
            bool conditional = function.Clauses is [{ Body: Expr.If or Expr.Block }]
                || function.Clauses.Any(clause => LocalFunctionEntries.Walk(clause.Body).Any(expression => expression is Expr.Maybe))
                || function.Clauses is [{ Body: Expr.Sequence conditionalSequence }]
                    && conditionalSequence.Items.Any(item => item is Expr.If or Expr.Match { Value: Expr.If });
            bool bitExpression = function.Clauses.Any(clause =>
                ReadSignedWriter(clause) is null && ContainsComputedBits(clause.Body));
            bool mapExpression = function.Clauses.Any(clause => ContainsComputedMap(clause.Body));
            bool terminalMapDefault = ReadTerminalMapDefault(function, placeholderEntries) is not null;
            bool additionalOperations = ReadBerTag(function.Clauses) is null && ReadBerContinuation(function.Clauses) is null
                && function.Clauses.Any(clause =>
                ReadSignedWidth(clause) is null && ContainsAdditionalOperation(clause.Body, includeElement: false)
                || clause.Guard is { } guard && ContainsAdditionalOperation(guard, includeElement: true));
            bool listOrFunctionGuard = function.Clauses.Any(clause =>
                clause.Guard is { } guard && LocalFunctionEntries.Walk(guard).Any(IsListOrFunctionGuardCall));
            bool simpleGuardCall = function.Clauses.Any(clause =>
                clause.Guard is { } guard && LocalFunctionEntries.Walk(guard).Any(IsSimpleGuardCall));
            bool guardedRecordAccess = function.Clauses.Any(clause =>
                clause.Guard is { } guard && LocalFunctionEntries.Walk(guard).Any(expression => expression is Expr.RecordAccess));
            bool functionValueCall = function.Clauses.Any(clause =>
                HasFunctionValueCall(clause.Body));
            bool selectiveReceive = function.Clauses.Any(clause =>
                LocalFunctionEntries.Walk(clause.Body).Any(expression => expression is Expr.Receive));
            bool dictionaryAssertion = function.Clauses is [
                {
                    Patterns: [Pattern.Variable key],
                    Body: Expr.Sequence { Items: [Expr.Match { Value: var lookup }, _, _] }
                }] && IsDictionaryLookup(lookup, key, placeholderEntries);
            bool guardedOption = function.Clauses is [{ Guard: null, Patterns: [], Body: var optionBody }]
                && GeneralEmitter.ReadGuardedOption(optionBody, placeholderEntries) is { Success: Expr.Variable returned } option
                && returned.Name == option.Value.Name && AttributeLiteral.TryNormalizeConstant(option.Fallback, out _);
            bool fallbackPlan = false;
            if (HasSupportedClauses(function) && !IsBooleanPatternPredicate(function.Clauses) && !nestedCall && !matchCase && !collectionBody && !sequenceFields
                && !protectedExpression && !conditional && !signedByteMatch && !nestedCase && !configuredTable && !taggedParser && !computedScalar && !computedRecord
                && !optionDispatch && !generalClosure && !computedAppend && !catchExpression && !recordPredicate
                && !numericComparison && !subtraction && !functionReference && !selectiveReceive && !functionValueCall && !guardedRecordAccess && !simpleGuardCall && !listOrFunctionGuard && !additionalOperations && !mapExpression && !terminalMapDefault && !bitExpression
                && !dictionaryAssertion && !GeneralEmitter.HasNegatedPredicateTail(function, localFunctions)
                && !guardedOption && !recordDetails && !detailPage && !detailTab && !pageRecord && !mapDefaultCase && !interleavedCalls && ReadClosureReplyCase(function) is null
                && GeneralEmitter.ReadForwardedCallResult(function, placeholderEntries) is null
                && !HasClosedAtomSelector(function, localFunctions) && ReadTupleKeyFilter(function) is null
                && ReadTupleProjectionHelper(function) is null && ReadTupleFieldComprehensionHelper(function) is null
                && !function.IsClosedListMapper && !emptyScan && nestedGenerator is null
                && !callbackProducts.ContainsKey((function.Name, function.Arity))
                && !mappedEffects.ContainsKey((function.Name, function.Arity))
                && !blockLoops.ContainsKey((function.Name, function.Arity))
                && !segmentLoops.ContainsKey((function.Name, function.Arity))
                && !projectedSpines.ContainsKey((function.Name, function.Arity))
                && !pairLoops.ContainsKey((function.Name, function.Arity))
                && ReadTaggedAccumulator(function) is null)
            {
                if (!NeedsGeneralBody(function, sourceLines[index], placeholderEntries)
                    && !CanPlanTerminalControlFlow(
                        function,
                        sourceLines[index],
                        placeholderEntries,
                        localFunctions
                    ))
                {
                    continue;
                }

                fallbackPlan = true;
            }
            var planner = CreateLayoutProbe();
            foreach (var (entry, filter) in capturedListFilters)
            {
                planner.capturedListFilters.Add(entry, filter);
            }

            planner.emptyComprehensionScans.UnionWith(emptyComprehensionScans);
            planner.callbackPairSources.UnionWith(callbackPairSources);
            if (blockLoops.TryGetValue((function.Name, function.Arity), out var blockLayout))
            {
                planner.blockLoops.Add((function.Name, function.Arity), blockLayout);
            }

            if (segmentLoops.TryGetValue((function.Name, function.Arity), out var segmentLayout))
            {
                planner.segmentLoops.Add((function.Name, function.Arity), segmentLayout);
            }

            if (projectedSpines.TryGetValue((function.Name, function.Arity), out var projectedLayout))
            {
                planner.projectedSpines.Add((function.Name, function.Arity), projectedLayout);
            }

            if (pairLoops.TryGetValue((function.Name, function.Arity), out var pairLayout))
            {
                planner.pairLoops.Add((function.Name, function.Arity), pairLayout);
            }

            if (mappedEffects.TryGetValue((function.Name, function.Arity), out var effectLayout))
            {
                planner.mappedEffects.Add((function.Name, function.Arity), effectLayout);
            }

            if (callbackProducts.TryGetValue((function.Name, function.Arity), out var productLayout))
            {
                planner.callbackProducts.Add((function.Name, function.Arity), productLayout);
            }

            if (nestedGenerator is not null)
            {
                // Measure the same generated helper that the source emitter will write.
                planner.nestedListGenerators.Add(function.Name, nestedGenerator);
            }

            if (nestedListCursorLayouts.TryGetValue(function.Name, out var cursorLayout))
            {
                planner.nestedListCursorLayouts.Add(function.Name, cursorLayout);
            }

            using var scratch = planner.instructions;
            var location = sourceLines[index];
            planner.StartFunction(function.Name, function.Arity, location);
            var emitter = new GeneralEmitter(
                planner,
                placeholderEntries,
                localFunctions,
                location,
                0
            );
            try
            {
                emitter.Function(function);
            }
            catch (NotSupportedException) when (fallbackPlan)
            {
                continue;
            }
            catch (NotSupportedException error)
            {
                throw new NotSupportedException($"{name}:{function.Name}/{function.Arity}: {error.Message}", error);
            }
            plans.Add(
                (function.Name, function.Arity),
                (emitter.SlotCount, planner.nextLabel - 1, emitter.ListFailureCount, emitter.TupleFrames, emitter.UsesRegisterSelectorContinuation)
            );
        }

        return plans;
    }

    private bool CanPlanTerminalControlFlow(
        FunctionDefinition function,
        BeamSourceLocation location,
        IReadOnlyDictionary<(string Name, int Arity), int> entries,
        IReadOnlyDictionary<(string Name, int Arity), FunctionDefinition> localFunctions
    )
    {
        bool retainedList = !ModuleOptimizationDisabled && SsaTypeInferenceEnabled
            && GeneralEmitter.MayRetainCallResultsAsList(function);
        bool adjacent = !ModuleOptimizationDisabled && SsaTypeInferenceEnabled && OnLoadFunction is null
            && !IsDeclaredNative((function.Name, function.Arity)) && !function.IsInlineFailure
            && function.Arity == 3 && function.Clauses is [
                {
                    Guard: null, Body: Expr.Sequence
                    { Items: [Expr.Match { Value: Expr.Call }, Expr.Match { Value: Expr.Call }, Expr.Call, Expr.Call] }
                }];
        bool closedSelector = !ModuleOptimizationDisabled && SsaTypeInferenceEnabled && OnLoadFunction is null
            && !IsDeclaredNative((function.Name, function.Arity)) && !function.IsInlineFailure
            && function.Clauses is [
                {
                    Guard: null, Body: Expr.Sequence
                    {
                        Items: [Expr.Match { Value: Expr.Call { Module: null, Arguments: [Expr.Literal { Value: Atom }] } }, Expr.Call]
                    }
                }];
        bool checkedRange = !ModuleOptimizationDisabled && SsaTypeInferenceEnabled && OnLoadFunction is null
            && function.Arity == 4 && function.Clauses is [
                { Guard: null, Body: Expr.Sequence { Items: [Expr.Call { Module: null, Arguments.Count: 3 }, Expr.Variable] } }];
        bool nestedResult = function.Arity == 2 && function.Clauses is [
        {
            Guard: null, Body: Expr.Case
            {
                Value: Expr.Call, Clauses: [
                { Guard: Expr.Binary, Body: Expr.Sequence { Items: [Expr.Match, Expr.Case] } }, _]
            }
        }];

        bool intactList = function.Clauses is [
            { Guard: null, Patterns: [Pattern.List { Items.Count: > 0, Tail: null }], Body: Expr.Call or Expr.Sequence }];
        bool nullaryRelay = function.Arity == 1 && !function.IsInlineFailure && function.Clauses is [
        { Guard: null, Body: Expr.Sequence { Items: [Expr.Match { Value: Expr.Call { Arguments: [Expr.Call] } }, Expr.Match, Expr.Call] } }];
        if (!intactList && !nullaryRelay && !nestedResult && !checkedRange && !retainedList && !adjacent && !closedSelector && !GeneralEmitter.MayPlanOrderedAtoms(function)
            && !GeneralEmitter.MayPlanLiteralJoin(function))
        {
            return false;
        }

        var probe = CreateLayoutProbe();
        using var scratch = probe.instructions;
        probe.StartFunction(function.Name, function.Arity, location);
        var emitter = new GeneralEmitter(
            probe,
            entries,
            localFunctions,
            location,
            0
        );

        return intactList && emitter.TryEmitIntactListForward(function, probe.nextLabel - 2)
            || nullaryRelay && emitter.TryEmitNullaryResultRelay(function)
            || nestedResult && emitter.TryEmitCompensatingPairCall(function)
            || checkedRange && emitter.TryEmitCheckedInputRange(function)
            || closedSelector && emitter.TryEmitFiniteSelectorUse(function)
            || adjacent && emitter.TryEmitAdjacentListCalls(function)
            || retainedList && emitter.TryEmitCallResultsRetainedAsList(function.Clauses[0])
            || emitter.TryEmitPlannedOrderedAtoms(function) || emitter.TryEmitPlannedLiteralJoin(function);
    }

    private bool NeedsGeneralBody(
        FunctionDefinition function,
        BeamSourceLocation location,
        IReadOnlyDictionary<(string Name, int Arity), int> entries
    )
    {
        if (function.Clauses is not [{ Guard: null } clause]
            || !(HasUnconditionalParameters(clause) || HasNilParameter(clause)))
        {
            return false;
        }

        var probe = CreateLayoutProbe();
        using var scratch = probe.instructions;
        probe.numericWidthFunctions.UnionWith(numericWidthFunctions);
        probe.StartFunction(function.Name, function.Arity, location);
        try
        {
            if (!probe.TryEmitReturnedClosure(function, location))
            {
                probe.EmitFunctionBody(function.Clauses, location, entries);
            }

            return false;
        }
        catch (NotSupportedException)
        {
            return true;
        }
    }

    private static bool RequiresRecordFrame(Expr.Tuple tuple) =>
        !AttributeLiteral.TryNormalizeConstant(tuple, out _)
        && tuple.Items.Any(member => member is not (Expr.Variable or Expr.Literal { Value: Atom or Nil })
            && !(member is Expr.Literal { Value: Integer integer }
                && integer.Value >= int.MinValue && integer.Value <= int.MaxValue));

    private sealed partial class GeneralEmitter(
        BeamModuleCompiler owner,
        IReadOnlyDictionary<(string Name, int Arity), int> entries,
        IReadOnlyDictionary<(string Name, int Arity), FunctionDefinition> localFunctions,
        BeamSourceLocation location,
        int frameSize,
        int plannedLabels = 0,
        int plannedListFailures = 0,
        FunctionDefinition? lexicalOwner = null,
        LiftedClosure? recursiveClosure = null,
        int recursiveClosureIndex = 0,
        Dictionary<string, int>? guardFailureOperands = null,
        IReadOnlyDictionary<int, int>? plannedTupleFrames = null,
        bool plannedReversedFrame = false
    )
    {
        private Dictionary<string, int> variables = new(StringComparer.Ordinal);
        private readonly Dictionary<string, (int Slot, int Index)> deferredPairMembers = new(StringComparer.Ordinal);
        private readonly List<(int Label, TaggedBranchRange Range, BeamSourceLocation Location)> decoderRangeFailures = [];
        private int nextSlot;
        private int peakSlot;
        private HashSet<Expr.Match> guardedBinaryMatches = new(ReferenceEqualityComparer.Instance);
        private int decoderSlotCount = plannedReversedFrame ? frameSize : 0;
        private int? decoderListLabel;
        private int? decoderRangeLabel;
        private FunctionDefinition? parentFunction = lexicalOwner;
        private int anonymousOrdinal;
        internal int SlotCount => peakSlot;
        internal int ListFailureCount { get; private set; }
        internal bool UsesRegisterSelectorContinuation { get; private set; }

        private int Slot()
        {
            int slot = nextSlot++;
            peakSlot = Math.Max(peakSlot, nextSlot);

            int register = DecoderSlot(slot);
            if (owner.receiveScratchRegisters is { } scratch)
            {
                scratch.TryAdd(register, ReceiveGuardLiveRegisters);
            }

            return register;
        }

        // Reversing the reserved prefix is its own inverse.
        private int DecoderSlot(int slot) => slot < decoderSlotCount ? decoderSlotCount - 1 - slot : slot;

        private int Save()
        {
            int slot = Slot();
            owner.MoveRegister(
                XRegisterTag,
                0,
                YRegisterTag,
                slot
            );

            return slot;
        }

        private void Load(int slot, int register = 0) => owner.MoveRegister(
            YRegisterTag,
            slot,
            XRegisterTag,
            register
        );

        private int Label() => owner.nextLabel++;

        private void Mark(int label) => owner.Op(BeamEmissionFormat.Label, BeamWire.UnsignedTag, label);

        private void JumpTo(int label) => owner.Op(Jump, LabelTag, label);

        internal void Function(FunctionDefinition function)
        {
            // Nested closures keep the original lexical name after direct lifting.
            parentFunction ??= (owner.layoutProbeSource ?? owner).directLambdaOwners.GetValueOrDefault((function.Name, function.Arity)) ?? function;
            if (owner.receiveScratchRegisters is null && (TryEmitFoldedTailTest(function)
                    || TryEmitBinaryReceiveFold(function)
                    || TryEmitGuardedDynamicTail(function)
                    || TryEmitMaskPairFlow(function)
                    || TryEmitColumnBranches(function, owner.nextLabel - 2)
                    || TryEmitSingleColumnDispatch(function, owner.nextLabel - 2)
                    || TryEmitPreparedRecordCall(function)
                    || TryEmitCapturedPairEffectRow(function)
                    || TryEmitCapturedConsPair(function)
                    || TryEmitCapturedAndChain(function)
                    || TryEmitClosureTupleProjection(function)
                    || recursiveClosure is not null && TryEmitTupleFieldListTail(function)
                    || TryEmitProjectedTagActions(function)
                    || TryEmitClosedElementProjection(function)
                    || TryEmitProtectedInputFallback(function) || TryEmitProtectedConversion(function)
                || TryEmitOptionalListPair(function, owner.nextLabel - 2) || TryEmitMappedFieldHelper(function)
                || TryEmitNestedRowLoop(function)))
            {
                return;
            }

            if (!function.IsInlineFailure && owner.receiveScratchRegisters is null
                && !owner.IsDeclaredNative((function.Name, function.Arity)))
            {
                int failure = owner.nextLabel - 2;
                if (TryEmitBoundClosureArgumentTail(function)
                    || TryEmitProductPipeline(function)
                    || TryEmitNestedProductSwitch(function, failure)
                    || TryEmitProjectedModeSwitch(function)
                    || TryEmitPairPrefixCase(function)
                    || TryEmitMaskFold(function)
                    || TryEmitMaskProjection(function)
                    || TryEmitCursorStops(function, failure)
                    || TryEmitTwoStageFold(function, failure)
                    || TryEmitPrefixPartition(function, failure)
                    || TryEmitProjectedTailCalls(function)
                    || TryEmitShortListProduct(function)
                    || TryEmitPrefixPairContinuation(function)
                    || TryEmitAccumulatedPair(function)
                    || TryEmitOrderedListEntry(function)
                    || TryEmitEscapedScan(function, failure)
                    || TryEmitSplitFieldPair(function)
                    || TryEmitBoundedOffsetTable(function)
                    || TryEmitBoundedOffsetRows(function, failure)
                    || TryEmitMeasuredArgumentPair(function, failure)
                    || TryEmitMaskedCallProduct(function, failure)
                    || TryEmitCaughtReasonSelection(function)
                    || TryEmitBranchProduct(function)
                    || TryEmitTaggedListContinuation(function, failure)
                    || TryEmitMaskedListCursor(function)
                    || TryEmitPartitionedConsRows(function, failure)
                    || TryEmitRetainedTupleAppend(function)
                    || TryEmitProtectedCursorJoin(function, failure)
                    || TryEmitProtectedZipReduction(function, failure)
                    || TryEmitProtectedZipProducer(function)
                    || TryEmitCountedHeadSelection(function, failure)
                    || TryEmitOrderedArithmeticProducts(function)
                    || TryEmitBlockLoop(function)
                    || TryEmitSegmentLoops(function, failure)
                    || TryEmitBinaryAliasForward(function, failure)
                    || TryEmitTaggedListProducts(function)
                    || TryEmitSparseBinaryReturn(function)
                    || TryEmitGuardedBinaryColumn(function, failure)
                    || TryEmitBitChoice(function)
                    || TryEmitEmptyBinaryColumn(function)
                    || TryEmitFormattedDispatch(function, failure)
                    || TryEmitPositionedScalar(function, failure)
                    || TryEmitShiftedScalar(function, failure)
                    || TryEmitSkippedBinaryPrefix(function)
                    || TryEmitNullaryTupleTail(function)
                    || TryEmitProjectedMapDispatch(function, failure)
                    || TryEmitIndexedMapFold(function)
                    || TryEmitSplitListSelection(function)
                    || TryEmitListResultColumns(function)
                    || TryEmitListCallbackDispatch(function)
                    || TryEmitProtectedLengthGuard(function)
                    || TryEmitCheckedNilSubstitution(function)
                    || TryEmitConditionalCallArgument(function)
                    || TryEmitCheckedListProduct(function)
                    || TryEmitCheckedListPair(function)
                    || TryEmitFilteredRecordElement(function, failure)
                    || TryEmitExcludedHeadEffect(function)
                    || TryEmitOptionalPredicateFold(function, failure)
                    || TryEmitDelayedAppendProducts(function)
                    || TryEmitDelayedMapperProducts(function)
                    || TryEmitBoundFieldTransfer(function)
                    || TryEmitRecordArityCalls(function, failure)
                    || TryEmitTaggedTransfer(function)
                    || TryEmitLiteralRecordTransfers(function)
                    || TryEmitProjectedRecordBody(function, failure)
                    || TryEmitCapturedApplyPermutation(function)
                    || TryEmitSunkProjectionEffects(function)
                    || TryEmitConvertedRecordCapture(function)
                    || TryEmitIgnoredCallContinuation(function)
                    || TryEmitCaughtMapContinuation(function)
                    || TryEmitNormalizedTupleColumn(function)
                    || TryEmitSavedInputTupleEffects(function)
                    || TryEmitCaughtProductLookup(function)
                    || TryEmitMeasuredRecordEffects(function)
                    || TryEmitSubtractedRecordFold(function)
                    || TryEmitSharedMembershipResult(function)
                    || TryEmitConditionalProjectionIdentity(function)
                    || TryEmitNestedMapCursor(function, failure)
                    || TryEmitProjectedPairCursor(function, failure)
                    || TryEmitPartitionedReplies(function)
                    || TryEmitRecordTransferCleanup(function, failure)
                    || TryEmitConditionalRecordUpdate(function, failure)
                    || TryEmitSharedRecordLookup(function, failure)
                    || TryEmitCarriedMapValue(function, failure)
                    || TryEmitCheckedMapFold(function)
                    || TryEmitCheckedMapInsertion(function)
                    || TryEmitIndependentRecordFold(function, failure)
                    || TryEmitProjectedRecordFold(function, failure)
                    || TryEmitRecordFoldAlternative(function, failure)
                    || TryEmitCallbackProjectionUpdate(function)
                    || TryEmitInsertedProductArgument(function)
                    || TryEmitRetainedProductEffects(function)
                    || TryEmitIntersectingColumns(function)
                    || TryEmitCompensatingPairCall(function)
                    || TryEmitAcquiredCallbackArguments(function, failure)
                    || TryEmitAcquiredSequence(function)
                    || TryEmitGuardedIntegerRanges(function)
                    || TryEmitSingletonSplice(function)
                    || TryEmitInvariantPairSearch(function, failure)
                    || TryEmitCheckedPairEffect(function)
                    || TryEmitKnownCallbackField(function)
                    || TryEmitValidatedArgumentSeries(function)
                    || TryEmitValidatedEffectCase(function)
                    || TryEmitProjectedCallbackFields(function)
                    || TryEmitProjectedReductionCases(function)
                    || TryEmitRetainedFieldEffects(function, failure)
                    || TryEmitSelectedCallInputs(function)
                    || TryEmitCheckedCleanupHandlers(function)
                    || TryEmitCheckedOptionSeries(function, failure)
                    || TryEmitDirectRecordOperands(function, failure)
                    || TryEmitMeasuredRecordRetry(function, failure)
                    || TryEmitMembershipDefault(function, failure)
                    || TryEmitCheckedDictionaryResult(function)
                    || TryEmitThresholdRecordEffects(function)
                    || TryEmitBoundedBinaryRecord(function)
                    || TryEmitCheckedBinaryPrefix(function, failure)
                    || TryEmitListCallbackContinuation(function, failure)
                    || TryEmitEntryPredicate(function)
                    || TryEmitTaggedCallColumns(function, failure)
                    || TryEmitProtectedListCursor(function, failure)
                    || TryEmitRepeatedPairProjection(function, failure)
                    || TryEmitPayloadCallback(function, failure)
                    || TryEmitCursorReferenceFold(function)
                    || TryEmitCheckedPairChoice(function)
                    || TryEmitFirstAcceptedHead(function, failure)
                    || TryEmitCollectedCallExit(function)
                    || TryEmitCollectedTupleSearch(function)
                    || TryEmitCommonGuardTails(function, failure)
                    || TryEmitNestedFunctionMap(function)
                    || TryEmitRetainedTaggedConstruction(function)
                    || TryEmitProtectedSingletonInput(function)
                    || TryEmitCaughtProjectionGate(function)
                    || TryEmitGuardedLookupSeries(function, failure)
                    || TryEmitTupleWaitAndLookup(function, failure)
                    || TryEmitDeferredMapReceiver(function, failure)
                    || TryEmitProjectedPairLists(function, failure)
                    || TryEmitGuardedPairProjections(function, failure)
                    || TryEmitHoistedTryCallback(function)
                    || TryEmitPreparedPairCalls(function)
                    || TryEmitProtectedPrefixColumns(function, failure)
                    || TryEmitAliasedConsTail(function)
                    || TryEmitProjectedConsChoice(function)
                    || TryEmitDeferredLookupFields(function)
                    || TryEmitKeyedCallResult(function)
                    || TryEmitConditionalElementOffset(function)
                    || TryEmitTupleSizeSeed(function, failure)
                    || TryEmitDescendingTupleWalk(function, failure)
                    || TryEmitDropPrefixPipeline(function)
                    || TryEmitListDropCursor(function, failure)
                    || TryEmitIndexedConsMap(function, failure)
                    || TryEmitOffsetTupleUpdates(function, failure)
                    || TryEmitReferenceConstructorClosure(function)
                    || TryEmitProjectedCallbackColumns(function, failure)
                    || TryEmitMeasuredPairUpdate(function)
                    || TryEmitMeasuredRecordColumns(function)
                    || TryEmitNestedResponse(function)
                    || TryEmitContinuedResponse(function, failure)
                    || TryEmitGuardedResponseTail(function, failure)
                    || TryEmitRetainedErrorArguments(function, failure)
                    || TryEmitBooleanResponseChoice(function)
                    || TryEmitPendingPairLoop(function)
                    || TryEmitPairCycle(function)
                    || TryEmitOutcomeListEffect(function)
                    || TryEmitOutcomeRetry(function)
                    || TryEmitNestedReplyColumns(function)
                    || TryEmitGuardedOutcomeMap(function, failure)
                    || TryEmitThreadedMapCalls(function, failure)
                    || TryEmitProtectedEntryValues(function)
                    || TryEmitConsArityFold(function, failure)
                    || TryEmitKeyedFoldResult(function)
                    || TryEmitParallelAccumulator(function, failure)
                    || TryEmitTaggedConsBuilders(function)
                    || TryEmitCheckedBooleanFallback(function)
                    || TryEmitProductCellApply(function)
                    || TryEmitClosureProductSeed(function)
                    || TryEmitScaledInputs(function, failure)
                    || TryEmitTaggedTakeRows(function, failure)
                    || TryEmitListInputColumn(function, failure)
                    || TryEmitKeyedListScan(function, failure)
                    || TryEmitConsHeadPaths(function, failure)
                    || TryEmitMappedPairField(function)
                    || TryEmitCarriedPairRows(function)
                    || TryEmitExpandedPairFold(function)
                    || TryEmitRecordConsMapUpdate(function, failure)
                    || TryEmitProjectedCallbackPipeline(function, failure)
                    || TryEmitSelectedCallbackResult(function)
                    || TryEmitMappedConsUpdate(function)
                    || TryEmitCapturedKeyMapper(function)
                    || TryEmitKeyArgumentPrefix(function)
                    || TryEmitKeyedConsVisit(function, failure)
                    || TryEmitComparedConsTail(function)
                    || TryEmitProjectedKeyFold(function, failure)
                    || TryEmitClosedSeedTail(function)
                    || TryEmitKeyMapActions(function)
                    || TryEmitProtectedTicket(function)
                    || TryEmitAliasedTailSelection(function, failure)
                    || TryEmitProtectedEffects(function)
                    || TryEmitConvertedChunk(function)
                    || TryEmitOffsetSeed(function)
                    || TryEmitOffsetScan(function)
                    || TryEmitProjectedTable(function, failure)
                    || TryEmitPrefixRecordChoice(function)
                    || TryEmitProjectedCandidate(function, failure)
                    || TryEmitContinuationRows(function)
                    || TryEmitGuardedScan(function)
                    || TryEmitGuardedFieldAccumulator(function)
                    || TryEmitCheckedCallbackResult(function)
                    || TryEmitSeededCallbackOptions(function)
                    || TryEmitCallbackOptions(function)
                    || TryEmitProjectedDispatchRows(function)
                    || TryEmitRecordDisjunction(function)
                    || TryEmitSentRecordProjections(function)
                    || TryEmitNestedVariantRows(function)
                    || TryEmitVariantContinuations(function)
                    || TryEmitNotifiedRecordTransfer(function)
                    || TryEmitSharedRecordContinuation(function)
                    || TryEmitTaggedRecordCalls(function, failure)
                    || TryEmitForwardedTupleResult(function)
                    || TryEmitLookupLeaves(function)
                    || TryEmitTerminalMapColumn(function)
                    || TryEmitDeferredTransfers(function, failure)
                    || TryEmitChoiceConsumers(function, failure)
                    || TryEmitBinaryStateChoices(function, failure)
                    || TryEmitSharedStateWrites(function, failure)
                    || TryEmitVariantMapContinuation(function, failure)
                    || TryEmitNestedMapContinuation(function, failure)
                    || TryEmitSharedMeasuredPrefix(function)
                    || TryEmitSizedWordSuffix(function)
                    || TryEmitMeasuredListHeader(function)
                    || TryEmitProjectedListFold(function, failure)
                    || TryEmitDefaultMapContinuation(function)
                    || TryEmitProjectedBitTail(function, failure)
                    || TryEmitClosedDefaultResult(function)
                    || TryEmitLookupMissAction(function)
                    || TryEmitOptionalSingletonResult(function, failure)
                    || TryEmitProtectedLookupPaths(function, failure)
                    || TryEmitSingletonPairChoice(function)
                    || TryEmitSingletonFieldRetry(function)
                    || TryEmitSingletonPairMapAlternative(function)
                    || TryEmitSwitchedRecordRows(function, failure)
                    || TryEmitCheckedListProjection(function)
                    || TryEmitConstructedListQuery(function)
                    || TryEmitGuardedAliasForward(function, failure)
                    || TryEmitCheckedFieldEffects(function, failure)
                    || TryEmitSiblingFieldCalls(function, failure)
                    || TryEmitProjectedReductions(function, failure)
                    || TryEmitTotalSpineMapper(function)
                    || TryEmitMatchedMappedLists(function)
                    || TryEmitCapturedFilterCall(function)
                    || TryEmitCapturedEqualityFilter(function)
                    || TryEmitSingletonFilterComparison(function)
                    || TryEmitTupleEffectWalk(function, failure)
                    || TryEmitCheckedPairWalk(function, failure)
                    || TryEmitThreadedPairOptions(function)
                    || TryEmitThreadedFieldPipeline(function)
                    || TryEmitGuardedLeadingCall(function)
                    || TryEmitMembershipAppend(function)
                    || TryEmitFiniteReplyPaths(function)
                    || TryEmitConditionalEcho(function)
                    || TryEmitTimedProductChain(function)
                    || TryEmitBoundedDelimiterWalk(function)
                    || TryEmitIntactListForward(function, failure)
                    || TryEmitCountedCaughtCall(function)
                    || TryEmitGuardedNodeEnvelopes(function, failure)
                    || TryEmitNestedSingletonChoice(function)
                    || TryEmitLiteralStoppedPrefix(function, failure)
                    || TryEmitReportedDispatch(function, failure)
                    || TryEmitAddressedProduct(function)
                    || TryEmitRetainedAppendScan(function, failure)
                    || TryEmitListArgumentReply(function)
                    || TryEmitNullaryResultRelay(function)
                    || TryEmitRetainedCursor(function)
                    || TryEmitTimedTransfer(function)
                    || TryEmitRetainedListChoice(function)
                    || TryEmitClampedSize(function)
                    || TryEmitClampedQuotient(function)
                    || TryEmitClosedArgumentList(function)
                    || TryEmitGuardedDictionaryEffect(function)
                    || TryEmitMembershipProducer(function)
                    || TryEmitConstantKeyProjection(function)
                    || TryEmitOptionalPairOutput(function)
                    || TryEmitMaskedAtomChoice(function)
                    || TryEmitPairStreamAppend(function)
                    || TryEmitProjectedEffectJoin(function)
                    || TryEmitProtectedRetryDispatch(function)
                    || TryEmitComparedProducerCalls(function)
                    || TryEmitProjectedCleanupTail(function)
                    || TryEmitRecoverableDispatch(function)
                    || TryEmitProtectedAritySelection(function, failure)
                    || TryEmitCaughtProjectionApply(function, failure)
                    || TryEmitDeferredNestedUpdate(function)
                    || TryEmitGuardedNestedCallback(function)
                    || TryEmitNestedProjectionProduct(function)
                    || TryEmitProductDispatch(function)
                    || TryEmitGuardedRecordForward(function, failure)
                    || TryEmitRecordFieldOrEffect(function)
                    || TryEmitCountedRetry(function)
                    || TryEmitFieldColumn(function, failure)
                    || TryEmitTaggedLiteralColumn(function, failure)
                    || TryEmitClosedNilResult(function)
                    || TryEmitCommonLiteralColumn(function)
                    || TryEmitClosedModuleMapTail(function)
                    || TryEmitMixedByteColumn(function)
                    || TryEmitHeadOrAtomColumn(function)
                    || TryEmitMixedLiteralColumn(function)
                    || TryEmitBufferedReceive(function)
                    || TryEmitPairProjectionFallback(function)
                    || TryEmitSharedPredicateRows(function)
                    || TryEmitDirectPredicate(function)
                    || TryEmitDelimitedCounters(function, failure)
                    || TryEmitIntegerUnion(function)
                    || TryEmitSharedAtomTails(function)
                    || TryEmitNamedTupleRequest(function, failure)
                    || TryEmitKeyedMapFold(function, failure) || TryEmitBoundCallbackLoop(function)
                    || TryEmitLinearCallback(function)
                    || TryEmitProjectedSpine(function, failure)
                    || TryEmitPairedMap(function)
                    || TryEmitCursorPairs(function)
                    || TryEmitMergedOptions(function, failure)
                    || TryEmitPairFoldMap(function)
                    || TryEmitProjectedClosures(function)
                    || TryEmitCaptureSelection(function)
                    || TryEmitCallbackAppend(function)
                    || TryEmitMixedPrefixDispatch(function, failure)
                    || TryEmitProjectedReduction(function)
                    || TryEmitCheckedEnvironmentQueue(function, failure)
                    || TryEmitCheckedReceiver(function, failure)
                    || TryEmitBoundOptionTail(function)
                    || TryEmitNestedOptionRetry(function)
                    || TryEmitCheckedListFields(function)
                    || TryEmitNestedAssociation(function, failure)
                    || TryEmitCheckedEffectPrefix(function, failure)
                    || TryEmitMatchedTupleEffects(function)
                    || TryEmitCheckedMapSelection(function)
                    || TryEmitInsertedClosure(function)
                    || TryEmitTerminalCheckedPipeline(function)
                    || TryEmitPairStateFold(function)
                    || TryEmitDelimitedCollection(function)
                    || TryEmitPreparedPairResponse(function, failure)
                    || TryEmitProjectedCallRows(function)
                    || TryEmitTaggedSettingDispatch(function, failure)
                    || TryEmitMapDefaultAfterCall(function)
                    || TryEmitTaggedStateRows(function)
                    || TryEmitNestedPrefixRows(function)
                    || TryEmitMapColumnAlternatives(function)
                    || TryEmitSearchColumns(function)
                    || TryEmitSearchColumnDecision(function)
                    || TryEmitCheckedProjectionBranch(function)
                    || TryEmitCheckedForwardedEffects(function)
                    || TryEmitClassifiedPairCall(function)
                    || TryEmitStateReplyRows(function, failure)
                    || TryEmitBoundAppendResult(function)
                    || TryEmitSharedPairPrefix(function)
                    || TryEmitPairedCursorRows(function)
                    || TryEmitRetainedLookupEffects(function)
                    || TryEmitPartitionedAppendRows(function)
                    || TryEmitOptionalMapProjection(function)
                    || TryEmitNestedOptionLookup(function)
                    || TryEmitBoundedDelta(function)
                    || TryEmitScaledEffect(function)
                    || TryEmitSelectedClosures(function, failure)
                    || TryEmitCaughtReply(function)
                    || TryEmitProjectionPredicateResult(function)
                    || TryEmitProjectedSingletonFilter(function)
                    || TryEmitConditionalPairTransfer(function)
                    || TryEmitRetainedPairTransfer(function)
                    || TryEmitProtectedSearches(function)
                    || TryEmitRankedCandidateLoop(function, failure)
                    || TryEmitSelectedLinearRows(function)
                    || TryEmitCheckedLinearFrame(function)
                    || TryEmitDelimitedRangeCursor(function)
                    || TryEmitDelimitedSearchCursor(function)
                    || TryEmitSharedTupleTagSet(function)
                    || TryEmitTrailingCaptures(function)
                    || TryEmitSiblingArgumentLists(function)
                    || TryEmitRepeatedGatherCalls(function)
                    || TryEmitCheckedFieldGatherTail(function)
                    || TryEmitScaledPairColumns(function, failure)
                    || TryEmitForwardedProjectionAppend(function)
                    || TryEmitCollectedSettingChoice(function, failure)
                    || TryEmitListColumnDispatch(function)
                    || TryEmitFilteredUnaryMap(function)
                    || TryEmitLengthLimitedCatch(function)
                    || TryEmitProtectedListRetry(function)
                    || TryEmitRecoveredFieldGather(function)
                    || TryEmitSearchSelection(function, failure)
                    || TryEmitPairSearchRewrite(function, failure)
                    || TryEmitRankedPairSearch(function, failure)
                    || TryEmitEnvelopeCounter(function)
                    || TryEmitOptionalFieldResponse(function)
                    || TryEmitStrictOptionFold(function, failure)
                    || TryEmitNestedComparisons(function, failure)
                    || TryEmitFlagProjection(function, failure)
                    || TryEmitWrappedTailChoice(function, failure)
                    || TryEmitJoinedProvider(function, failure)
                    || TryEmitPrefixedConversions(function)
                    || TryEmitGroupedReplies(function, failure)
                    || TryEmitProtectedProjectionReports(function)
                    || TryEmitCheckedBinaryLookup(function)
                    || TryEmitDeferredReceiverLookup(function)
                    || TryEmitPreservedProbeInputs(function)
                    || TryEmitAliasedTailColumn(function)
                    || TryEmitCheckedColumnPrefix(function)
                    || TryEmitDelimitedColumnList(function)
                    || TryEmitProjectedRequestReplies(function, failure)
                    || TryEmitGuardedSelections(function, failure)
                    || TryEmitCheckedSingletonApply(function)
                    || TryEmitDelimitedInputs(function)
                    || TryEmitDelimitedAccumulator(function)
                    || TryEmitOptionResultTree(function)
                    || TryEmitClassifiedCons(function)
                    || TryEmitGuardedTransformPairs(function, failure)
                    || TryEmitDynamicConsCase(function)
                    || TryEmitNestedEventActions(function, failure)
                    || TryEmitRetainedEventColumns(function, failure)
                    || TryEmitStateEvents(function, failure)
                    || TryEmitUnchangedCursor(function)
                    || TryEmitDelayedTupleAppend(function)
                    || TryEmitNestedAtomResults(function)
                    || TryEmitCheckedFieldChoice(function)
                    || TryEmitProjectedLookupChain(function)
                    || TryEmitSingletonKeyLookup(function, failure)
                    || TryEmitClosedListPayloadLoop(function)
                    || TryEmitPairedResourceEdits(function)
                    || TryEmitGuardedConstantResults(function)
                    || TryEmitGuardedListColumn(function)
                    || TryEmitThresholdListColumn(function, failure)
                    || TryEmitProjectedExitMap(function, failure)
                    || TryEmitVariantListColumns(function)
                    || TryEmitRetainedReports(function, failure)
                    || TryEmitFilteredMapProvider(function)
                    || TryEmitRecordKeyColumns(function)
                    || TryEmitReceivingApply(function)
                    || TryEmitRecordQueryGates(function)
                    || TryEmitProjectedTupleRelay(function)
                    || TryEmitOptionalCaughtField(function)
                    || TryEmitMappedEntryFold(function, failure)
                    || TryEmitPortStream(function)
                    || TryEmitProjectedMailbox(function)
                    || TryEmitClampedDifference(function)
                    || TryEmitTransposedListFold(function, failure)
                    || TryEmitPairEndpointChoice(function)
                    || TryEmitAppendedLength(function)
                    || TryEmitProtectedAcquisition(function)
                    || TryEmitCapturedSeedTransfer(function)
                    || TryEmitCheckedClosureColumn(function)
                    || TryEmitPairedEffectClosure(function)
                    || TryEmitCarriedTupleProjection(function)
                    || TryEmitAcquiredAction(function)
                    || TryEmitEventMapDispatch(function, failure)
                    || TryEmitIndexedEffects(function)
                    || TryEmitBoundedReadLoop(function)
                    || TryEmitProjectedThresholds(function)
                    || TryEmitCallbackRecordMatrix(function)
                    || TryEmitPairPayloadContinuations(function)
                    || TryEmitTimedSelfReply(function)
                    || TryEmitOptionalAppendSend(function, failure)
                    || TryEmitDelimitedReverse(function, failure)
                    || TryEmitBoundedPrefixPair(function)
                    || TryEmitEscapedFold(function, failure)
                    || TryEmitPrefixListChoice(function)
                    || TryEmitReturnedPairDispatch(function)
                    || TryEmitProjectedPairArithmetic(function)
                    || TryEmitMatchedRecordDecision(function)
                    || TryEmitFoldCursor(function, failure)
                    || TryEmitSplitValueColumns(function)
                    || TryEmitSplitAccumulatorResults(function, failure)
                    || TryEmitClassifiedAccumulators(function, failure)
                    || TryEmitSingletonFieldChoice(function)
                    || TryEmitKeyedProductFold(function, failure)
                    || TryEmitGuardedRecordProjection(function)
                    || TryEmitPairRecordProjection(function, failure)
                    || TryEmitListCardinalityCases(function, failure)
                    || TryEmitTypedCaseColumns(function, failure)
                    || TryEmitClosedListKeyCase(function)
                    || TryEmitNestedIntegerColumns(function)
                    || TryEmitMappedPairIdentity(function)
                    || TryEmitOffsetListAppend(function, failure)
                    || TryEmitPrefixOffsetPairs(function)
                    || TryEmitProjectedKeyColumns(function, failure)
                    || TryEmitTaggedProjectionExit(function)
                    || TryEmitGuardedPrefixDispatch(function, failure)
                    || TryEmitShiftedNaturalCons(function, failure)
                    || TryEmitSelectedCountedTriple(function)
                    || TryEmitScaledPairBounds(function)
                    || TryEmitPairedListBounds(function)
                    || TryEmitInterleavedLiteralTail(function)
                    || TryEmitRetainedTupleArguments(function)
                    || TryEmitMappedSingletonArms(function)
                    || TryEmitNestedLengthSelection(function)
                    || TryEmitOpenDirectiveRows(function)
                    || TryEmitMeasuredBinarySuffix(function)
                    || TryEmitPaddedValueDispatch(function, failure)
                    || TryEmitBoundCaptureProduct(function, failure)
                    || TryEmitMappedPairProduct(function, failure)
                    || TryEmitRecordModeCalls(function)
                    || TryEmitRecordModePair(function, failure)
                    || TryEmitSingletonProductChoice(function)
                    || TryEmitCheckedInputRange(function)
                    || TryEmitOptionalTransformHead(function, failure)
                    || TryEmitConditionalRecordFields(function, failure)
                    || TryEmitSmallConditionalProduct(function, failure)
                    || TryEmitAliasedPairRows(function, failure)
                    || TryEmitTransformedRecordFields(function, failure)
                    || TryEmitProjectedPairFold(function, failure)
                    || TryEmitPositiveLengthTail(function, failure)
                    || TryEmitRetainedMapCall(function)
                    || TryEmitNestedMapAlternatives(function)
                    || TryEmitBoundedAtomResult(function)
                    || TryEmitSharedPairSelector(function)
                    || TryEmitClosedProbeBranches(function, failure)
                    || TryEmitLiteralMapEntry(function, failure)
                    || TryEmitMapColumnFallback(function)
                    || TryEmitMatchedMapBypass(function)
                    || TryEmitProjectedPairEnvelope(function, failure)
                    || TryEmitSelectedPairMaps(function)
                    || TryEmitProbedPairAlternatives(function, failure)
                    || TryEmitProtectedMapAlternatives(function)
                    || TryEmitGuardedMapEffects(function, failure)
                    || TryEmitNestedMapRelays(function)
                    || TryEmitConstructedSendBranches(function)
                    || TryEmitRetainedMailboxEffect(function)
                    || TryEmitProjectedMailboxReplies(function)
                    || TryEmitCheckedProjectionSend(function, failure)
                    || TryEmitLiteralSpineFold(function)
                    || TryEmitInvariantSpineEffects(function)
                    || TryEmitInvariantApplyPair(function)
                    || TryEmitCaughtRecordDispatch(function)
                    || TryEmitLookupArgumentList(function)
                    || TryEmitNestedListAlternative(function)
                    || TryEmitStateMailbox(function)
                    || TryEmitProtectedPairHandshake(function)
                    || TryEmitRetainedArgumentSend(function, failure)
                    || TryEmitMeasuredPairSequence(function)
                    || TryEmitBoundRequestProjection(function)
                    || TryEmitMeasuredProjectionRows(function, failure)
                    || TryEmitLengthPrefixedInputs(function, failure)
                    || TryEmitClosureProducts(function)
                    || TryEmitCheckedRecordLookup(function, failure)
                    || TryEmitNonNilHeadRetry(function)
                    || TryEmitCaughtTaggedEntry(function)
                    || TryEmitProjectedSpineRetry(function, failure)
                    || TryEmitCheckedSetupSequence(function)
                    || TryEmitCallbackRowLoop(function)
                    || TryEmitTaggedPayloadAlternatives(function)
                    || TryEmitGuardedArgumentBuild(function, failure)
                    || TryEmitCommonProjection(function)
                    || TryEmitProtectedAppendArguments(function)
                    || TryEmitStateEffectBranches(function)
                    || TryEmitCaughtRecordReply(function, failure)
                    || TryEmitGroupedDefaultReads(function)
                    || TryEmitAcceptedLocalRejection(function)
                    || TryEmitPartitionedTupleEffects(function)
                    || TryEmitSelectedTupleListEffects(function)
                    || TryEmitProjectedPrefixTree(function)
                    || TryEmitExcludedInterval(function)
                    || TryEmitFreshPrefixUpdates(function, failure)
                    || TryEmitPartitionedRecordResult(function, failure)
                    || TryEmitExclusiveListResult(function, failure)
                    || TryEmitCheckedColumnKeys(function)
                    || TryEmitCollapsedRecord(function)
                    || TryEmitFilteredRecordColumns(function, failure)
                    || TryEmitLinearFold(function, failure)
                    || TryEmitCollapsedRecordUpdate(function)
                    || TryEmitOrderedRecordInsertion(function, failure)
                    || TryEmitRolloverRecordFold(function)
                    || TryEmitSelectedKeyProducts(function)
                    || TryEmitRetainedConsProducts(function, failure)
                    || TryEmitAliasExclusions(function)
                    || TryEmitProjectedProducts(function, failure)
                    || TryEmitExclusiveFlagReducer(function, failure)
                    || TryEmitSplitFoldTransfer(function)
                    || TryEmitOptionalRecordListFold(function, failure)
                    || TryEmitMixedRecordReducer(function, failure)
                    || TryEmitPendingRecordFold(function, failure)
                    || TryEmitJoinedTupleList(function)
                    || TryEmitGuardedArgumentTuple(function, failure)
                    || TryEmitValidatedPair(function, failure)
                    || TryEmitProductArgumentList(function)
                    || TryEmitGuardedClosureTransfer(function, failure)
                    || TryEmitSpreadEffect(function)
                    || TryEmitProjectedPairReturns(function, failure)
                    || TryEmitRepeatedRecordChoice(function)
                    || TryEmitHeadProjectionSearch(function, failure)
                    || TryEmitDefaultedAtomChoice(function)
                    || TryEmitProjectedClockBounds(function, failure)
                    || TryEmitMapSelectedFieldTest(function)
                    || TryEmitMonitoredPairConversion(function, failure)
                    || TryEmitPairedMapApply(function, failure)
                    || TryEmitFilteredPairLookup(function, failure)
                    || TryEmitScannedColumns(function)
                    || TryEmitProtectedResultColumns(function)
                    || TryEmitSelectedReceiver(function, failure)
                    || TryEmitSelectedModulePair(function)
                    || TryEmitForwardedClosureDispatch(function)
                    || TryEmitUnaryGeneratorCalls(function)
                    || TryEmitPairedColumnCalls(function)
                    || TryEmitSavedFunctionMaps(function)
                    || TryEmitProtectedPairLookup(function)
                    || TryEmitCapturedNotification(function)
                    || TryEmitAppliedPairQueries(function)
                    || TryEmitCheckedEffectRows(function)
                    || TryEmitKeyedSideEffects(function)
                    || TryEmitProjectedResultEffects(function, failure)
                    || TryEmitProjectedDropHead(function, failure)
                    || TryEmitProtectedReceiver(function, failure)
                    || TryEmitCountedLoop(function)
                    || TryEmitAppliedAlternatives(function)
                    || TryEmitAppliedRetry(function, failure)
                    || TryEmitCallbackPair(function, failure)
                    || TryEmitReturnedCallbackPair(function)
                    || TryEmitProjectedCommandRows(function)
                    || TryEmitRetainedProductKey(function, failure)
                    || TryEmitSharedNestedSelector(function, failure)
                    || TryEmitNotifyingCursor(function)
                    || TryEmitDiscriminatedPairList(function, failure)
                    || TryEmitPackedListPair(function)
                    || TryEmitPublishedPairSetup(function, failure)
                    || TryEmitComputedCommandInputs(function, failure)
                    || TryEmitMappedEffects(function)
                    || TryEmitTaggedEventReports(function, failure)
                    || TryEmitEnvelopeStack(function, failure)
                    || TryEmitCheckedReplyContinuations(function)
                    || TryEmitGuardedAssembly(function)
                    || TryEmitProtectedReplyEnvelopes(function)
                    || TryEmitKnownEnvelopeColumns(function)
                    || TryEmitCallbackSequence(function, failure)
                    || TryEmitRecordProductColumns(function)
                    || TryEmitForwardedPredicates(function)
                    || TryEmitPairedConstructors(function, failure)
                    || TryEmitMappedSpineProjection(function)
                    || TryEmitRetainedLookupProjection(function)
                    || TryEmitAppendedPair(function)
                    || TryEmitOptionalPairList(function, failure)
                    || TryEmitSelectedPairConsumer(function, failure)
                    || TryEmitDeferredFieldAppend(function, failure)
                    || TryEmitMapGuardedAppend(function, failure)
                    || TryEmitBoundedCursorProduct(function, failure)
                    || TryEmitRepeatedProductFold(function, failure)
                    || TryEmitSplitAccumulator(function, failure)
                    || TryEmitPairAccumulations(function, failure)
                    || TryEmitPairAccumulatorConsumer(function)
                    || TryEmitConstructedListSelector(function)
                    || TryEmitSharedCursorLookup(function)
                    || TryEmitComparedFieldTails(function, failure)
                    || TryEmitJoinedLookupPredicate(function)
                    || TryEmitJoinedCheckedInputs(function)
                    || TryEmitTaggedResultConstant(function)
                    || TryEmitLookupAfterSelector(function)
                    || TryEmitPartitionSelection(function)
                    || TryEmitPartitionFold(function, failure)
                    || TryEmitRepeatedFieldValue(function)
                    || TryEmitMembershipProjection(function)
                    || TryEmitGuardedListProjection(function)
                    || TryEmitProvenUnaryMapper(function)
                    || TryEmitGuardedResultProjection(function)
                    || TryEmitClosedIdentityAlternatives(function)
                    || TryEmitGroupedPairCursor(function, failure)
                    || TryEmitPairedListChoice(function)
                    || TryEmitProductPrinter(function, failure)
                    || TryEmitListTagPredicate(function)
                    || TryEmitTupleFieldCons(function)
                    || TryEmitListPredicateConstruction(function)
                    || TryEmitBoundedListCatch(function, failure)
                    || TryEmitFiniteResultRewrite(function)
                    || TryEmitClosedPairReports(function)
                    || TryEmitListKeyTree(function)
                    || TryEmitProjectedIntegerColumn(function, failure)
                    || TryEmitPaddedPrefix(function, failure)
                    || TryEmitComparedPrefix(function)
                    || TryEmitListGuardColumns(function)
                    || TryEmitDelimiterFold(function, failure)
                    || TryEmitMarkedListFold(function, failure)
                    || TryEmitCheckedFoldResults(function)
                    || TryEmitPairedListResult(function, failure)
                    || TryEmitPairedListConsumer(function)
                    || TryEmitProjectedBounds(function)
                    || TryEmitProjectedRange(function)
                    || TryEmitPairedScalarRanges(function)
                    || TryEmitFixedListResults(function, failure)
                    || TryEmitTaggedSelections(function)
                    || TryEmitCountedPrefixTail(function)
                    || TryEmitJoinedTagReaders(function)
                    || TryEmitSplitTupleConsumers(function)
                    || TryEmitValidatedPrefixes(function, failure)
                    || TryEmitPrefixPadding(function, failure)
                    || TryEmitConvertedLimits(function)
                    || TryEmitTaggedAccumulatorFold(function, failure)
                    || TryEmitProjectedValueChoices(function)
                    || TryEmitMeasuredSeparator(function, failure)
                    || TryEmitSelectedFieldGuard(function)
                    || TryEmitLiteralFieldDefault(function)
                    || TryEmitCheckedColumnResult(function)
                    || TryEmitTwoFieldExclusions(function)
                    || TryEmitSeparatedAccumulator(function, failure)
                    || TryEmitProtectedSplitList(function)
                    || TryEmitForwardedLimits(function)
                    || TryEmitProjectedLimits(function)
                    || TryEmitExclusiveRecordFold(function, failure)
                    || TryEmitSliceProducer(function, failure)
                    || TryEmitBinaryFold(function, failure)
                    || TryEmitProtectedAccumulator(function, failure)
                    || TryEmitRecursiveProduct(function)
                    || TryEmitOffsetIntervals(function, failure)
                    || TryEmitPairedOffsetFold(function)
                    || TryEmitSizedReferencePair(function, failure)
                    || TryEmitRecursiveFormatting(function, failure)
                    || TryEmitProtectedExceptionProjection(function)
                    || TryEmitAtomPrefixProjection(function, failure)
                    || TryEmitPairedStackCursor(function, failure)
                    || TryEmitStackFinish(function)
                    || TryEmitStackPush(function)
                    || TryEmitStackReduction(function)
                    || TryEmitAliasedTransferTable(function)
                    || TryEmitMembershipFoldFailure(function)
                    || TryEmitProtectedCallChoice(function) || TryEmitNestedReasonTail(function)
                    || TryEmitProjectedStateCall(function, failure)
                    || TryEmitProjectedStateEvent(function, failure)
                    || TryEmitRetainedArgumentCalls(function) || TryEmitWrappedCatchChoice(function)
                    || TryEmitRecordDefaultChoice(function, failure)
                    || TryEmitFilteredTake(function, failure) || TryEmitSharedTakeFailure(function)
                    || TryEmitNestedRecordAlternatives(function, failure)
                    || TryEmitJoinedPairs(function) || TryEmitJoinedRecordContext(function)
                    || TryEmitProjectedFunctionPairs(function) || TryEmitClosedReasonSelection(function)
                    || TryEmitSharedPairGuards(function, failure) || TryEmitRetainedTriples(function)
                    || TryEmitTaggedStream(function, failure)
                    || TryEmitNestedCharacterScan(function, failure)
                    || TryEmitGuardedCharacterScan(function, failure)
                    || TryEmitProtectedRecordUpdate(function, failure)
                    || TryEmitGuardedRecordReply(function)
                    || TryEmitRecordExit(function, failure)
                    || TryEmitMonitorReplies(function)
                    || TryEmitCountedScanRetry(function)
                    || TryEmitRenderedTupleRows(function, failure)
                    || TryEmitDeferredEnvelope(function)
                    || TryEmitFreshRecordArgumentList(function)
                    || TryEmitAcquisitionDispatch(function)
                    || TryEmitGuardedObserverJoin(function)
                    || TryEmitDecodedMatrix(function)
                    || TryEmitTaggedColumnProjection(function, failure)
                    || TryEmitProjectedSelfMessage(function, failure)
                    || TryEmitProjectedMessagePair(function, failure)
                    || TryEmitLiteralClosureCases(function)
                    || TryEmitFieldCaptureTransfer(function, failure)
                    || TryEmitCapturedKeyedWrite(function)
                    || TryEmitMonitoredChoice(function)
                    || TryEmitRegisterProjectionTails(function)
                    || TryEmitProjectedTupleConsumers(function)
                    || TryEmitGuardedTailMatrix(function)
                    || TryEmitCountedCallbackLoop(function, failure)
                    || TryEmitCountedMailbox(function)
                    || TryEmitGuardedPayloadColumns(function)
                    || TryEmitStackedPairInspections(function)
                    || TryEmitComparedRecordSwitch(function)
                    || TryEmitGuardedStateSeed(function)
                    || TryEmitMailboxRecordCounters(function)
                    || TryEmitProjectedRemainderBranches(function)
                    || TryEmitAccumulatedRecordBranches(function)
                    || TryEmitSharedHeadSearch(function, failure)
                    || TryEmitProjectedLookupAndCons(function)
                    || TryEmitFilteredColumnPair(function)
                    || TryEmitReusedProjectionSource(function)
                    || TryEmitCaseBoundMapperSource(function)
                    || TryEmitMiddleColumnMapper(function)
                    || TryEmitIndexedPairFold(function, failure)
                    || TryEmitCheckedMembershipFold(function, failure)
                    || TryEmitFoldedRecord(function, failure)
                    || TryEmitProjectedKey(function)
                    || TryEmitProjectedKeyTable(function, failure)
                    || TryEmitRecoveredAppend(function)
                    || TryEmitConditionalAppendTable(function)
                    || TryEmitOptionalProjectionCons(function)
                    || TryEmitPairedValidationStages(function)
                    || TryEmitAliasListContinuations(function)
                    || TryEmitBinaryCallbackExits(function)
                    || TryEmitLengthDrivenMaybe(function)
                    || TryEmitSharedBooleanSuffix(function)
                    || TryEmitPairReducer(function, failure)
                    || TryEmitValidatedSplit(function)
                    || TryEmitReusedPairProjections(function)
                    || TryEmitProjectedNoticeMatrix(function)
                    || TryEmitTaggedPrefixUnion(function, failure)
                    || TryEmitAcquiredPairConfirmations(function)
                    || TryEmitReportedPairAcquisition(function)
                    || TryEmitGuardedNoticeLookups(function)
                    || TryEmitSizedUpdate(function)
                    || TryEmitSizedUpdateConsumer(function, failure)
                    || TryEmitConditionalProjectionCall(function)
                    || TryEmitPairAppendFold(function, failure)
                    || TryEmitConvertedRecordBranches(function)
                    || TryEmitGuardedPairContinuation(function, failure)
                    || TryEmitGuardedRecordRelay(function, failure)
                    || function.Clauses is [{ Guard: not null }] && TryEmitForwardedClosureArgumentTail(function, failure)
                    || TryEmitTailClosureBatch(function)
                    || TryEmitFreshCallbackInput(function, failure)
                    || TryEmitForwardedTupleCallback(function, failure)
                    || TryEmitProjectedCallbackDispatch(function)
                    || TryEmitElementCallbackFork(function)
                    || TryEmitTupleEffectAlternatives(function, failure)
                    || TryEmitDiscriminatedProjection(function)
                    || TryEmitCheckedCursorEffects(function)
                    || TryEmitCaughtRetryEffects(function, failure)
                    || TryEmitLengthExtremum(function, failure)
                    || TryEmitLengthDifference(function)
                    || TryEmitAugmentedTupleFold(function, failure)
                    || TryEmitSelectedTransform(function)
                    || TryEmitTupleOptionWrites(function)
                    || TryEmitSignedSlices(function)
                    || TryEmitProtectedArguments(function)
                    || TryEmitGuardedArgumentModes(function)
                    || TryEmitMapContinuationRegions(function)
                    || TryEmitClosedMapColumns(function, failure)
                    || TryEmitProjectedMapSeeds(function, failure)
                    || TryEmitPayloadFormatTail(function, failure)
                    || TryEmitCheckedCaptureList(function)
                    || TryEmitGroupedPayloadActions(function)
                    || TryEmitGuardedStream(function)
                    || TryEmitGuardedStreamLoop(function)
                    || TryEmitMeasuredTailMatrix(function)
                    || TryEmitMeasuredProjections(function, failure)
                    || TryEmitObservedPairJoin(function, failure)
                    || TryEmitMapEnvelopeTransition(function)
                    || TryEmitJoinedStateMatrix(function, failure)
                    || TryEmitMappedOperatorCalls(function, failure)
                    || TryEmitMaskedZip(function)
                    || TryEmitSelectiveTupleScan(function, failure)
                    || TryEmitTaggedLanding(function)
                    || TryEmitMappedExit(function)
                    || TryEmitRemoteRelay(function, failure)
                    || TryEmitLexicographicUpdate(function)
                    || TryEmitRankFold(function, failure)
                    || TryEmitRankProjection(function)
                    || TryEmitNamedResults(function)
                    || TryEmitProperListAppend(function)
                    || TryEmitClosureMapSeed(function)
                    || TryEmitMappedStartup(function, failure)
                    || TryEmitDictionaryLookupBranch(function)
                    || TryEmitBoundedDictionaryList(function)
                    || TryEmitRelayedPairSearch(function, failure)
                    || TryEmitProbePair(function)
                    || TryEmitGuardedProbeList(function, failure)
                    || TryEmitListRequestMatrix(function)
                    || TryEmitOrderedIntervals(function)
                    || TryEmitDescribedProbes(function)
                    || TryEmitObservedRecordScan(function, failure)
                    || TryEmitNestedProbeEffect(function)
                    || TryEmitRetaggedCallResults(function)
                    || TryEmitMeasuredMapRefill(function)
                    || TryEmitBoundSingletonChoice(function)
                    || TryEmitSharedTaggedReads(function)
                    || TryEmitMapRelocation(function, failure)
                    || TryEmitKeyedVersions(function, failure)
                    || TryEmitBinaryMapBoundary(function, failure)
                    || TryEmitRetainedPrefix(function, failure)
                    || TryEmitOrderedCursor(function, failure)
                    || TryEmitMixedReplyDispatch(function, failure)
                    || TryEmitProjectedOptionEffects(function, failure)
                    || TryEmitDictionaryMemberProbe(function)
                    || TryEmitPeriodicEffect(function)
                    || TryEmitAlternativeOptionSources(function)
                    || TryEmitRetainedListScan(function, failure)
                    || TryEmitPairedStream(function)
                    || TryEmitCaughtContext(function)
                    || TryEmitCaughtPairBranches(function, failure)
                    || TryEmitRetainedCursorResults(function, failure)
                    || TryEmitDelimitedListColumns(function, failure)
                    || TryEmitTaggedLiteralAlternatives(function)
                    || TryEmitGuardedListFilter(function, failure)
                    || TryEmitProtectedPairRoute(function)
                    || TryEmitContextCursor(function, failure)
                    || TryEmitProtectedAccumulatorStep(function, failure)
                    || TryEmitCheckedListPrefixes(function, failure)
                    || TryEmitStackedListMarkers(function, failure)
                    || TryEmitPreparedColumn(function, failure)
                    || TryEmitCheckedColumnRetry(function)
                    || TryEmitGuardedArithmeticColumn(function)
                    || TryEmitConditionalQuotient(function)
                    || TryEmitMetadataDispatch(function)
                    || TryEmitTaggedReply(function)
                    || TryEmitBuiltStateReceive(function)
                    || TryEmitCorrelatedSelfRequest(function)
                    || TryEmitTaggedAccumulatorRelay(function, failure)
                    || TryEmitForwardingRequests(function)
                    || TryEmitReplyStateLoop(function)
                    || TryEmitVariantColumns(function, failure)
                    || TryEmitDeferredColumnCall(function)
                    || TryEmitSharedBinaryOutput(function, failure)
                    || TryEmitProjectedGeneratorRows(function)
                    || TryEmitMappedSourcePair(function)
                    || TryEmitMeasuredSuffix(function)
                    || TryEmitOptionalColumns(function)
                    || TryEmitProjectedClosureMap(function, failure)
                    || TryEmitFoldedPrefixOptions(function, failure)
                    || TryEmitGuardedRecordCall(function)
                    || TryEmitProjectedLiteralCase(function)
                    || TryEmitRecordFieldAction(function, failure)
                    || TryEmitCheckedMapTransition(function)
                    || TryEmitContextComparison(function, failure)
                    || TryEmitMapRemovalReply(function, failure)
                    || TryEmitMapColumnFold(function, failure)
                    || TryEmitFoldedMapDefaults(function)
                    || TryEmitGuardedGroundChoice(function)
                    || TryEmitCollectedChannelResult(function)
                    || TryEmitStateBranches(function, failure)
                    || TryEmitCheckedValueTransform(function)
                    || TryEmitMeasuredRecordRows(function)
                    || TryEmitReducedCounts(function, failure)
                    || TryEmitMonitoredRecordCall(function, failure)
                    || TryEmitSharedConvertedArgument(function)
                    || TryEmitExtendedListArgument(function)
                    || TryEmitPaddedListResult(function)
                    || TryEmitIndexedMapReplies(function, failure)
                    || TryEmitIndexedMapTake(function)
                    || TryEmitLiteralHeadExpansion(function, failure)
                    || TryEmitGuardedListConversions(function, failure)
                    || TryEmitSplitAndWrap(function)
                    || TryEmitSharedSecondaryKey(function, failure)
                    || TryEmitProjectedAppend(function)
                    || TryEmitDeferredPairAppend(function)
                    || TryEmitProjectedListOutput(function, failure)
                    || TryEmitOverlappingTupleTail(function)
                    || TryEmitProjectedMemberResult(function, failure)
                    || TryEmitProtectedTimeoutRetry(function)
                    || TryEmitRefinedListPair(function)
                    || TryEmitPairSeries(function, failure)
                    || TryEmitBoundedProjection(function)
                    || TryEmitCheckedMapIteratorLoop(function)
                    || TryEmitCheckedMapIteratorOwner(function, failure)
                    || TryEmitDiscardedCursorEffect(function)
                    || TryEmitMappedMemberEffects(function, failure)
                    || TryEmitAcquiredProduct(function)
                    || TryEmitAllocationLedger(function)
                    || TryEmitGuardedProjectionLoop(function)
                    || TryEmitGuardedMemberConstruction(function, failure)
                    || TryEmitJoinedFields(function)
                    || TryEmitProductEffects(function)
                    || TryEmitProtectedSeries(function)
                    || TryEmitGroupedOutput(function)
                    || TryEmitFlaggedSeries(function)
                    || TryEmitSeriesCursor(function, failure)
                    || TryEmitMemberDispatch(function, failure)
                    || TryEmitClassifiedCursorProduct(function)
                    || TryEmitIntervalCursorProduct(function)
                    || TryEmitLiteralCursorFinish(function)
                    || TryEmitEscapedCursorItem(function, failure)
                    || TryEmitSingleCursorRead(function)
                    || TryEmitDelimitedCursorRead(function)
                    || TryEmitKeyMatchRewrite(function)
                    || TryEmitPairedKeyMatches(function)
                    || TryEmitWrappedIdentityCatch(function)
                    || TryEmitGuardedBinaryValue(function)
                    || TryEmitIdentityGuardExit(function)
                    || TryEmitNoticeJoin(function)
                    || TryEmitGuardedListActivation(function, failure)
                    || TryEmitGuardedLookupApplication(function)
                    || TryEmitGuardedLiteralApplication(function)
                    || TryEmitMeasuredSuffixPair(function, failure)
                    || TryEmitConditionalPacket(function, failure)
                    || TryEmitProjectedMapChain(function)
                    || TryEmitMergedMapArguments(function)
                    || TryEmitThreadedPairState(function)
                    || TryEmitOptionalMeasuredPair(function, failure)
                    || TryEmitExtendedTaggedPair(function)
                    || TryEmitReversedSeed(function)
                    || TryEmitMappedListEnvelope(function)
                    || TryEmitPuncturedBands(function)
                    || TryEmitTerminatedCursorBands(function)
                    || TryEmitMapVectorRewrite(function, failure)
                    || TryEmitTaggedListCalls(function)
                    || TryEmitMatchedCursorForward(function, failure)
                    || TryEmitResumedPacket(function, failure)
                    || TryEmitMapVectorFormat(function, failure)
                    || TryEmitCheckedOptionBounds(function)
                    || TryEmitCursorPolynomial(function, failure)
                    || TryEmitMeasuredWindow(function, failure)
                    || TryEmitGuardedCursorDispatch(function, failure)
                    || TryEmitCheckedLastDispatch(function, failure)
                    || TryEmitDimensionColumns(function, failure)
                    || TryEmitWxIndexedCommands(function, failure)
                    || TryEmitWxCommandColumns(function, failure)
                    || TryEmitWxBoundCommand(function)
                    || TryEmitCheckedInitializer(function, failure)
                    || TryEmitRetainedConstruction(function)
                    || TryEmitSwappedRemainderEffects(function)
                    || TryEmitRemainderColumns(function)
                    || TryEmitRetainedEventRows(function, failure)
                    || TryEmitBoundReplyMatrix(function)
                    || TryEmitProvenTupleEffect(function)
                    || TryEmitComputedCaptureMapper(function)
                    || TryEmitRetainedProjectionEffects(function)
                    || TryEmitRetainedClosureOwner(function)
                    || TryEmitProtectedConstruction(function)
                    || TryEmitConstructorStages(function)
                    || TryEmitSelectedReceiverEffects(function, failure)
                    || TryEmitEmptyEventClosure(function)
                    || TryEmitProjectedResourceExit(function, failure)
                    || TryEmitProtectedStateRows(function)
                    || TryEmitKeyedResourcePair(function)
                    || TryEmitConditionalResourcePair(function, failure)
                    || TryEmitMappedFieldReplacement(function, failure)
                    || TryEmitMappedInitializer(function, failure)
                    || TryEmitProjectedResourceScope(function, failure)
                    || TryEmitPairedReceiverCalls(function)
                    || TryEmitCaughtPairInputs(function)
                    || TryEmitCapturedReceiverScope(function)
                    || TryEmitCapturedProjectionChain(function)
                    || TryEmitOffsetProjections(function)
                    || TryEmitTransferredProduct(function, failure)
                    || TryEmitPairedEventRows(function)
                    || TryEmitNestedResultColumns(function)
                    || TryEmitPairedColumnSelection(function)
                    || TryEmitFiniteSelectorUse(function)
                    || TryEmitBooleanLookupBranches(function)
                    || TryEmitDictionaryConstructors(function)
                    || TryEmitDiscardedThreshold(function)
                    || TryEmitRetainedDispatchRows(function)
                    || TryEmitDelayedRecordRefresh(function)
                    || TryEmitDelayedRecordStartup(function)
                    || TryEmitAliasCallRows(function)
                    || TryEmitClosedCallbackArgument(function)
                    || TryEmitPairedIntegerFields(function)
                    || TryEmitComparedRecordExits(function)
                    || TryEmitWrappedCallIdentity(function)
                    || TryEmitDeferredProductTable(function)
                    || TryEmitProjectedAppendRows(function, failure)
                    || TryEmitDecreasingGuardTails(function, failure)
                    || TryEmitProtectedInsertedArgument(function)
                    || TryEmitMapStateStartup(function)
                    || TryEmitPairedProjectionRatio(function)
                    || TryEmitProjectedEventVariants(function, failure)
                    || TryEmitSplitPairProducer(function)
                    || TryEmitLookupRecovery(function)
                    || TryEmitCheckedRetry(function)
                    || TryEmitGroupedProjectedProducts(function, failure)
                    || TryEmitOrderedRecordReplacement(function)
                    || TryEmitRemainderReceiverArms(function)
                    || TryEmitLocalPatternSelection(function)
                    || TryEmitSimpleEventColumns(function)
                    || TryEmitNestedArgumentRows(function, failure)
                    || TryEmitNestedTailColumns(function)
                    || TryEmitProtectedDispatch(function)
                    || TryEmitGroupedActionEvents(function)
                    || TryEmitProtectedInitialization(function, failure)
                    || TryEmitRequestArities(function)
                    || TryEmitClosedPayloadCase(function)
                    || TryEmitBoundLambdaAppend(function)
                    || TryEmitBranchPairPipelines(function)
                    || TryEmitDescendingIntervals(function)
                    || TryEmitNestedCount(function, failure)
                    || TryEmitSequenceCursor(function, failure)
                    || TryEmitOptionalRowFold(function, failure)
                    || TryEmitConditionalRowFold(function, failure)
                    || TryEmitAcquiredResult(function)
                    || TryEmitDiscardedExhaustiveResult(function, failure)
                    || TryEmitOptionalResultChain(function)
                    || TryEmitProtectedLookupRegions(function)
                    || TryEmitClosedVariantFold(function)
                    || TryEmitProjectedCallRegions(function)
                    || TryEmitDelayedFieldTail(function)
                    || TryEmitComparedCursor(function)
                    || TryEmitPrefixedCursor(function, failure)
                    || TryEmitGuardedCursorStep(function)
                    || TryEmitIndexedCursorStep(function)
                    || TryEmitIndexedCursorOutput(function)
                    || TryEmitRecordColumnCalls(function)
                    || TryEmitClosureColumnInsert(function)
                    || TryEmitIntegerProduct(function)
                    || TryEmitCheckedKeyLookup(function)
                    || TryEmitGuardedNegationChain(function)
                    || TryEmitPairConjunction(function)
                    || TryEmitCheckedIntegerWrapper(function)
                    || TryEmitPreservedPairUpdate(function)
                    || TryEmitJoinedColumnEvents(function)
                    || TryEmitModuleReceiverSelection(function)
                    || TryEmitBoundModulePairs(function)
                    || TryEmitModuleProjectionChain(function)
                    || TryEmitCompoundModuleReceivers(function)
                    || TryEmitCheckedMembership(function)
                    || TryEmitCursorStates(function)
                    || TryEmitProjectedThunkEntry(function)
                    || TryEmitCheckedCatchValue(function)
                    || TryEmitRetainedBinarySelection(function)
                    || TryEmitStateOptionFold(function, failure)
                    || TryEmitProjectedPairEffect(function)
                    || TryEmitMeasuredReceiverLoop(function)
                    || TryEmitSelectedStateEffects(function, failure)
                    || TryEmitAccumulatorScans(function, failure)
                    || TryEmitProjectedDictionary(function, failure)
                    || TryEmitProjectedBinaryResults(function)
                    || TryEmitSharedSuffixCopy(function, failure)
                    || TryEmitQueuedProjection(function, failure)
                    || TryEmitProjectedListAppends(function)
                    || TryEmitClosedTagEnvelopes(function)
                    || TryEmitFilteredRecordRows(function)
                    || TryEmitProjectedMapReads(function, failure)
                    || TryEmitPredicateCursor(function, failure)
                    || TryEmitProjectedRequest(function, failure)
                    || TryEmitCursorProducer(function)
                    || TryEmitPairedProjectionCalls(function)
                    || TryEmitSizedScannerRows(function)
                    || TryEmitCheckedFieldScanner(function)
                    || TryEmitResumableApplyScanner(function)
                    || TryEmitCursorLookahead(function)
                    || TryEmitFilteredTupleCallback(function)
                    || TryEmitNestedTupleProjection(function)
                    || TryEmitCursorPump(function)
                    || TryEmitCursorLookaheadGuard(function)
                    || TryEmitBoundMessageResult(function)
                    || TryEmitProtectedListProbe(function, failure)
                    || TryEmitJoinedScannerRows(function)
                    || TryEmitGuardedProjectionScan(function)
                    || TryEmitPairedCellAccumulator(function)
                    || TryEmitBoxedMapCall(function)
                    || TryEmitMixedBinarySelector(function)
                    || TryEmitRecordClosureFallback(function)
                    || TryEmitTupleProjectionRelay(function)
                    || TryEmitRetainedFieldEffect(function)
                    || TryEmitProjectedBatch(function)
                    || TryEmitCheckedReply(function)
                    || TryEmitSplitRows(function, failure)
                    || TryEmitTypedSingleton(function)
                    || TryEmitClosedPredicate(function)
                    || TryEmitNestedEventSelection(function)
                    || TryEmitBuiltProvider(function, failure)
                    || TryEmitRetainedBinaryPrefix(function)
                    || TryEmitRecurringBinarySegment(function)
                    || TryEmitCountedMapLoop(function)
                    || TryEmitMapLoopSelection(function)
                    || TryEmitFoldProvider(function, failure)
                    || TryEmitProjectionFoldEffects(function)
                    || TryEmitDecoratedDelivery(function)
                    || TryEmitDeliveryAlternatives(function)
                    || TryEmitIndexedProjectionLoop(function, failure)
                    || TryEmitCallSpine(function)
                    || TryEmitProjectionSelections(function, failure)
                    || TryEmitProtectedChoiceResults(function)
                    || TryEmitConvertedOptions(function)
                    || TryEmitCapturedProjectionEntry(function)
                    || TryEmitRetryingProjectionEntry(function)
                    || TryEmitGuardedWrappers(function, failure)
                    || TryEmitCollectedDiagnostics(function, failure)
                    || TryEmitGuardedRecordRecovery(function)
                    || TryEmitOptionCallbackSelection(function)
                    || TryEmitBinaryRowAccumulator(function)
                    || TryEmitProjectedBinaryRows(function)
                    || TryEmitProjectedColumns(function, failure)
                    || TryEmitRetainedTupleRows(function)
                    || TryEmitAliasedProjection(function, failure)
                    || TryEmitProjectedAliasSelection(function)
                    || TryEmitRetainedListMap(function, failure)
                    || TryEmitCallValueAlternatives(function)
                    || TryEmitReportRows(function, failure)
                    || TryEmitGuardedCallbackRows(function)
                    || TryEmitCheckedStartup(function)
                    || TryEmitKeyedMutation(function)
                    || TryEmitRecordSearchRows(function, failure)
                    || TryEmitCapturedRecordEdit(function, failure)
                    || TryEmitLookupEdit(function)
                    || TryEmitProjectedFoldRecord(function, failure)
                    || TryEmitConditionalRowUpdate(function, failure)
                    || TryEmitStrictMappedProjection(function)
                    || TryEmitJoinedMapFold(function)
                    || TryEmitReversedCaptureMap(function)
                    || TryEmitRetainedListPair(function)
                    || TryEmitRetiredMapInput(function)
                    || TryEmitSharedListMap(function)
                    || TryEmitReturnedProjectionChain(function)
                    || TryEmitMarkerWalk(function)
                    || TryEmitProtectedStateSeed(function)
                    || TryEmitDictionaryContinuation(function)
                    || TryEmitSequentialCallbackPair(function)
                    || TryEmitDirectCallbackInputs(function)
                    || TryEmitProjectedReceive(function)
                    || TryEmitOwnedCommandRows(function, failure)
                    || TryEmitSeparatedCounts(function)
                    || TryEmitScaledCounts(function)
                    || TryEmitComparedRows(function)
                    || TryEmitProjectedFloatFold(function, failure)
                    || TryEmitColumnSeed(function)
                    || TryEmitGroupedColumns(function)
                    || TryEmitScaledPair(function, failure)
                    || TryEmitPackedRows(function, failure)
                    || TryEmitModuloStep(function)
                    || TryEmitProtectedRetry(function)
                    || TryEmitCursorDispatch(function, failure)
                    || TryEmitProjectedListTest(function, failure)
                    || TryEmitDictionaryRoutes(function, failure)
                    || TryEmitPairCallback(function)
                    || TryEmitOrderedNeighbors(function, failure)
                    || TryEmitMeasuredCursor(function)
                    || TryEmitGuardedTuplePair(function, failure)
                    || TryEmitOptionalTaggedPrefix(function)
                    || TryEmitDistinctTupleStream(function)
                    || TryEmitPairIntegrator(function)
                    || TryEmitTupleLastMap(function, failure)
                    || TryEmitCallbackProductEntry(function)
                    || TryEmitCallbackProductLoop(function)
                    || TryEmitSavedCallbackInputs(function, failure)
                    || function.Arity == 1 && TryEmitTaggedDictionaryWriter(function)
                    || function.Arity == 2 && TryEmitCapturedRecordSummary(function)
                    || function.Arity == 2 && TryEmitCapturedReceiverSend(function)
                    || TryEmitClosureBuilders(function)
                    || TryEmitGuardedClosure(function)
                    || TryEmitGuardedFilters(function)
                    || TryEmitAnnotatedExpansion(function)
                    || function.Arity == 2 && (TryEmitInlineProjectedEffect(function) || TryEmitCapturedPairEffect(function) || TryEmitJoinedLookup(function))
                    || function.Arity == 3 && TryEmitInitializedPairWrite(function)
                    || TryEmitKeyedTraversal(function)
                    || TryEmitContextErrors(function)
                    || TryEmitListPredicates(function, failure)
                    || TryEmitLookupResult(function, failure)
                    || TryEmitProjectedContextRows(function)
                    || TryEmitAlternativeProjections(function, failure)
                    || TryEmitLookupProjection(function)
                    || TryEmitProtectedProjections(function, failure)
                    || TryEmitScalarPredicateFlow(function, failure)
                    || TryEmitPrefixOperations(function)
                    || function.Arity == 3 && (TryEmitProtectedCapture(function) || TryEmitBoundedCapturedMapper(function))
                    || TryEmitProjectedFormatting(function, failure)
                    || TryEmitTupleFilterFlow(function)
                    || function.Arity == 1 && TryEmitForwardedThrow(function)
                    || function.Arity == 3 && TryEmitContextCallbackMatrix(function)
                    || TryEmitRetainedEffects(function)
                    || TryEmitProjectedRowCallback(function, failure)
                    || TryEmitEnvelopeContinuation(function, failure)
                    || TryEmitProjectedHeadPredicate(function)
                    || TryEmitTuplePredicateClosure(function)
                    || TryEmitCapturedRequestLoop(function)
                    || TryEmitConstantRecordReport(function)
                    || TryEmitGroupedConstantEffects(function)
                    || function.Arity == 2 && (TryEmitAtomComparisonColumns(function) || TryEmitSingletonProductLookup(function))
                    || function.Arity == 3 && TryEmitPredicateLookup(function)
                    || TryEmitSingletonConsumers(function)
                    || TryEmitProjectedSearches(function, failure)
                    || TryEmitRecordMapDispatch(function, failure)
                    || TryEmitTaggedProducts(function)
                    || function.Arity is >= 1 and <= 3 && TryEmitProjectionDecision(function)
                    || TryEmitSplitRecursions(function, failure)
                    || TryEmitTaggedFormatting(function, failure)
                    || TryEmitCollectedLookups(function, failure)
                    || TryEmitIndexedEffects(function, failure)
                    || TryEmitIndexedFolds(function, failure)
                    || TryEmitGuardedDriverCalls(function, failure)
                    || TryEmitGroupingLoop(function, failure)
                    || TryEmitRoutedLists(function, failure)
                    || TryEmitTupleListRecursions(function, failure)
                    || TryEmitVariantRecordFold(function)
                    || TryEmitListFormatEntries(function)
                    || TryEmitSingletonArguments(function, failure)
                    || TryEmitEffectSelection(function, failure)
                    || TryEmitObservedCalls(function, failure)
                    || TryEmitTaggedSequences(function, failure)
                    || TryEmitCallbackResults(function, failure)
                    || TryEmitPrefixedEffects(function)
                    || TryEmitStructuredFormat(function, failure)
                    || TryEmitEventRows(function, failure)
                    || TryEmitMappedPrefix(function)
                    || TryEmitJoinedBinaryGuards(function)
                    || TryEmitCarrierLists(function, failure)
                    || TryEmitOptionCallback(function, failure)
                    || TryEmitDecodedOptions(function, failure)
                    || TryEmitPreparedEffects(function, failure)
                    || TryEmitRecordPolicies(function)
                    || TryEmitCollectedTupleHead(function)
                    || TryEmitDelayedFieldGroup(function)
                    || TryEmitCollectedTupleMap(function)
                    || TryEmitProjectedListRows(function, failure)
                    || TryEmitNestedMapFold(function)
                    || TryEmitBoundedColumns(function, failure)
                    || TryEmitRowActions(function, failure)
                    || TryEmitTupleTemplate(function, failure)
                    || TryEmitProtectedChains(function)
                    || TryEmitTupleListDispatch(function)
                    || TryEmitGuardedListArithmetic(function, failure)
                    || TryEmitTerminalEvents(function)
                    || TryEmitSharedReadRequest(function)
                    || TryEmitCheckedComparisonRows(function)
                    || TryEmitVerifiedForwarding(function, failure)
                    || TryEmitCallbackPairDispatch(function, failure)
                    || TryEmitRowCursor(function, failure)
                    || TryEmitGatherContinuation(function)
                    || TryEmitGatheredMapKeys(function)
                    || TryEmitTupleDocument(function, failure)
                    || TryEmitRowProjection(function, failure)
                    || TryEmitStateReceive(function)
                    || TryEmitTaggedGatherLoop(function)
                    || TryEmitPairCursor(function, failure)
                    || TryEmitPairListEffects(function, failure)
                    || TryEmitListAlternatives(function, failure)
                    || TryEmitReportedRecordCalls(function, failure)
                    || TryEmitOptionalRecordEffects(function, failure)
                    || TryEmitScaledAccumulator(function, failure)
                    || TryEmitPairProjectionChain(function))
                {
                    return;
                }

                if (recursiveClosure is null && CanUseEntryTypeFacts()
                    && (TryEmitPredicateSelection(function)
                    || TryEmitSelectedAppend(function)
                    || function.Arity == 0 && TryEmitConditionalConstruction(function)
                    || function.Arity == 1 && TryEmitJoinedRecordCall(function)
                    || function.Arity == 2 && TryEmitGuardedFieldTable(function, failure)
                    || function.Arity is 1 or 2 && TryEmitMapRecordApply(function)
                    || function.Arity == 2 && (TryEmitNumericMapDispatch(function) || TryEmitBoundedPaddingLoop(function))
                    || function.Arity == 3 && TryEmitCorrelatedMapReply(function)
                    || function.Arity == 1 && TryEmitProtectedFactoryMap(function)
                    || TryEmitSelectedListCalls(function)
                    || function.Arity == 3 && TryEmitCommandReplies(function)
                    || function.Arity is 4 or 5 && TryEmitEventRecordCounters(function)
                    || TryEmitDepthWalk(function, failure)
                    || TryEmitRecordRestoration(function)
                    || TryEmitGuardedStateTraversal(function)
                    || TryEmitTupleFieldListTail(function)
                    || TryEmitTupleExpansionTail(function)
                    || TryEmitTaggedPrefixCalls(function)
                    || TryEmitPairedTupleChoices(function)
                    || TryEmitForwardedRecordFields(function)
                    || TryEmitCallbackFieldSelection(function)
                    || TryEmitRecordStackJoin(function)
                    || TryEmitSingleValueColumns(function, failure)
                    || TryEmitBoundFieldComparison(function)
                    || TryEmitTaggedResultColumns(function, failure)
                    || TryEmitClosedComparisonDirections(function)
                    || TryEmitTupleResultDispatch(function, failure)
                    || TryEmitLiteralHeadShift(function, failure)
                    || TryEmitConsCountdown(function, failure)
                    || TryEmitMeasuredLoop(function, failure)
                    || TryEmitProjectedPredicateLoop(function, failure)
                    || TryEmitCheckedMaybeArguments(function, failure)
                    || TryEmitMaybeListLoop(function, failure)
                    || TryEmitTaggedProjectionCalls(function, failure)
                    || TryEmitDelayedRecordReads(function, failure)
                    || TryEmitSiblingClosureList(function)
                    || TryEmitProjectedTupleReplacement(function)
                    || TryEmitNestedPayloadChoice(function)
                    || TryEmitIdentifierPair(function)
                    || TryEmitPairedRecordLists(function)
                    || TryEmitRecordVisitor(function)
                    || TryEmitCallbackMatrix(function)
                    || TryEmitEventConstructors(function, failure)
                    || TryEmitStatusPipeline(function)
                    || function.Arity == 0 && TryEmitDictionaryPairSetup(function)
                    || function.Arity == 1 && TryEmitDiscardedLookup(function)
                    || TryEmitTaggedEffects(function, failure)
                    || TryEmitConditionalEffects(function)
                    || TryEmitPairDecisions(function, failure)
                    || TryEmitProtectedIteration(function, failure)
                    || function.Arity == 2 && TryEmitStateNotification(function)
                    || function.Arity == 3 && TryEmitProjectionSubscription(function)
                    || TryEmitOptionEffects(function, failure)
                    || TryEmitOptionChecks(function)
                    || function.Arity == 1 && TryEmitGuardedServiceStart(function)
                    || TryEmitPackedInvocation(function)
                    || TryEmitCheckedThrowResult(function)
                    || TryEmitPackedInit(function, failure)
                    || function.Arity is 1 or 2 && TryEmitProtectedInputs(function)
                    || TryEmitPropertyListTail(function)
                    || function.Arity == 1 && TryEmitCheckedElements(function, failure)
                    || TryEmitConvertedRecordPredicates(function)
                    || TryEmitConvertedBinarySlice(function)
                    || TryEmitConvertedBinaryCons(function)
                    || TryEmitLookupEffect(function)
                    || TryEmitShiftedPairResult(function)
                    || TryEmitCheckedBooleanOption(function)
                    || TryEmitGroundSuffixFailure(function)
                    || TryEmitGroundPairColumns(function)
                    || TryEmitCheckedPairBounds(function)
                    || TryEmitLookupCollection(function)
                    || TryEmitPreparedState(function)
                    || TryEmitProtectedStateRetry(function)
                    || TryEmitTableMatch(function)
                    || TryEmitTableListChange(function)
                    || TryEmitTableRecordInsert(function)
                    || TryEmitPairedSelection(function)
                    || TryEmitPairedResourceUpdates(function)
                    || TryEmitExplodedTail(function, failure)
                    || TryEmitTupleListFolder(function, failure)
                    || TryEmitObservedMapAssociation(function)
                    || TryEmitForwardedTupleUpdate(function)
                    || TryEmitProjectedMapEnvelope(function)
                    || TryEmitNestedTagDispatch(function)
                    || TryEmitCheckedFieldChoices(function, failure)
                    || function.Arity == 1 && (TryEmitMapPairValidation(function) || TryEmitMapPairResult(function))
                    || function.Arity is 1 or 2 && TryEmitGuardedPrefix(function, failure)
                    || TryEmitProjectedPairDefaults(function)
                    || TryEmitMergedMapDecision(function)
                    || TryEmitSharedFieldReturn(function)
                    || function.Arity == 2 && TryEmitCheckedPieces(function, failure)
                    || function.Arity == 5 && TryEmitDeferredOptionList(function)
                    || TryEmitClosedFieldDispatch(function)
                    || function.Arity == 0 && TryEmitDictionarySnapshot(function)
                    || function.Arity == 1 && (TryEmitCaughtPidTuple(function) || TryEmitUnwrappedProduct(function))
                    || function.Arity == 2 && TryEmitDiscardedProtectedCall(function)
                    || TryEmitProjectedCodeCases(function, failure)
                    || TryEmitPairConsumers(function, failure)
                    || function.Arity == 1 && (TryEmitConstantListExpansion(function) || TryEmitPairCriteria(function) || TryEmitCheckedPairEffects(function))
                    || TryEmitKeyedOptionDispatch(function, failure)
                    || TryEmitRetainedPairEffects(function)
                    || function.Arity == 1 && (TryEmitListLengthRows(function, failure) || TryEmitTerminalListGuard(function, failure))
                    || TryEmitObservedWrite(function)
                    || TryEmitBoundedHeadScan(function, failure)
                    || TryEmitReportAlternatives(function)
                    || TryEmitCursorState(function)
                    || TryEmitReplySequence(function)
                    || TryEmitReportingReceive(function)
                    || TryEmitProcessHandshake(function)
                    || TryEmitCaughtListFold(function, failure)
                    || TryEmitAliasedOptions(function, failure)
                    || TryEmitNestedOptions(function)
                    || function.Arity == 1 && TryEmitRejectedPrefix(function)
                    || TryEmitCaughtPayloadDispatch(function)
                    || TryEmitCheckedOptionTry(function, failure)
                    || TryEmitCursorColumns(function)
                    || TryEmitReceivedPairAssembly(function)
                    || TryEmitQuotientChain(function)
                    || TryEmitProtectedConfiguration(function)
                    || TryEmitCompoundTupleChoices(function)
                    || function.Arity == 3 && TryEmitCountedListFold(function, failure)
                    || TryEmitCountedCallFlow(function)
                    || function.Arity == 1 && TryEmitBoundedDrop(function)
                    || TryEmitProjectedModuleApply(function)
                    || TryEmitProjectedApplyAlternative(function)
                    || TryEmitGuardedForwardedAtom(function)
                    || TryEmitNestedApplicationColumns(function, failure)
                    || function.Arity == 3 && TryEmitDepthComparison(function, failure)
                    || TryEmitCapturedSpawnWait(function)
                    || TryEmitSpawnReceiveTail(function)
                    || TryEmitDeclaredCallbackWait(function)
                    || TryEmitRetryingSpawn(function)
                    || TryEmitReceiveRoutes(function)
                    || TryEmitProtectedIdentity(function)
                    || TryEmitSpawnTickets(function)
                    || TryEmitMonitoredNotification(function)
                    || TryEmitMonitoredForwardingLoop(function)
                    || TryEmitGuardedCatchForwarding(function, failure)
                    || TryEmitCheckedEffects(function)
                    || TryEmitOrderedPairSpine(function)
                    || TryEmitStateProjectionMatrix(function)
                    || TryEmitReportedPairMap(function)
                    || TryEmitRotatingStateRows(function)
                    || TryEmitSuffixListQuery(function)
                    || TryEmitTupleAccumulator(function)
                    || TryEmitOptionReducer(function)
                    || TryEmitPreparedReferenceDispatch(function)
                    || TryEmitStreamItems(function)
                    || TryEmitProtectedTupleFold(function, failure)
                    || TryEmitAnnotatedRows(function)
                    || function.Arity == 3 && (TryEmitNestedStatusReceive(function) || TryEmitNestedStatusConsumer(function))
                    || TryEmitEventProcessing(function, failure)
                    || TryEmitTupleImports(function, failure)
                    || function.Arity == 4 && TryEmitNumberedOutcomeLoop(function)
                    || function.Arity == 3 && TryEmitProtectedRecordCallback(function)
                    || TryEmitEventFormats(function, failure)
                    || TryEmitDeferredPayload(function, failure)
                    || function.Arity == 4 && TryEmitLazyResult(function)
                    || TryEmitTaggedConversions(function)
                        || TryEmitProjectedCallbacks(function, failure)
                        || TryEmitSavedAppendTail(function)
                        || TryEmitDynamicCallbackEntries(function)
                        || TryEmitRecordCallbackMessage(function)
                        || TryEmitMeasuredCallbacks(function)
                        || TryEmitDictionaryContinuations(function)
                        || TryEmitFilteredSearch(function, failure)
                        || function.Arity is >= 1 and <= 3 && TryEmitStructuralFold(function)
                        || function.Arity == 1 && (TryEmitSelectedPairState(function, failure)
                            || TryEmitIndexedReceive(function) || TryEmitExpandedTupleRows(function))
                        || function.Arity == 3 && TryEmitAdjacentPairs(function)
                        || function.Arity == 4 && TryEmitMappedTupleRows(function)))
                {
                    return;
                }
            }

            if (TryEmitDelayedGenerators(function) || TryEmitProtectedMembership(function))
            {
                return;
            }

            if (function.Arity == 2 && TryEmitNumericConsProducer(function)
                || function.Arity == 1 && function.IsRecursiveListMapper && TryEmitIndependentMappedCall(function))
            {
                return;
            }

            if (TryEmitSingletonUpdates(function) || TryEmitProjectedEffects(function, owner.nextLabel - 2) || TryEmitDecodedHeadRetry(function) || TryEmitQueueLoop(function) || TryEmitCursorCalls(function)
                || TryEmitRecordListNotifications(function, owner.nextLabel - 2)
                || function.Arity == 1 && TryEmitTuplePrefixAlternatives(function))
            {
                return;
            }

            if (TryEmitBoundedCallResults(function) || TryEmitPairedListResults(function))
            {
                return;
            }

            if (TryEmitProjectedRecordBranches(function))
            {
                return;
            }

            if (TryEmitClosedCallbackDefaults(function) || TryEmitGuardedMapTransforms(function)
                || TryEmitProtectedPayloadLoops(function, owner.nextLabel - 2))
            {
                return;
            }

            if (TryEmitMappedConstructors(function, owner.nextLabel - 2)
                || TryEmitTaggedHistory(function)
                || TryEmitCheckedActionPaths(function, owner.nextLabel - 2)
                || TryEmitTupleApplyAlternatives(function)
                || TryEmitSharedListLookup(function)
                || TryEmitCheckedCarrierPipeline(function)
                || TryEmitCheckedCarrierChoices(function)
                || TryEmitAlignedLengthScan(function)
                || TryEmitCountedListTail(function)
                || TryEmitComputedConsArgument(function)
                || TryEmitCapturedListReduction(function)
                || TryEmitOptionalListLookup(function)
                || TryEmitMirroredHeadComparisons(function)
                || TryEmitCapturedRecordPaths(function)
                || TryEmitMeasuredArithmetic(function, owner.nextLabel - 2)
                || TryEmitGuardedArgumentSets(function)
                || TryEmitMapEffectResults(function)
                || TryEmitMeasuredReceive(function)
                || TryEmitComputedCallPaths(function)
                || TryEmitTaggedRewriteGroups(function))
            {
                return;
            }

            if (TryEmitProjectedListEffects(function, owner.nextLabel - 2) || TryEmitFoldAndFilter(function) || TryEmitCheckedPairActions(function)
                || TryEmitProtectedPairPipeline(function, owner.nextLabel - 2))
            {
                return;
            }

            if (TryEmitDominatingRecordReads(function))
            {
                return;
            }

            if (TryEmitThreadedRecordPaths(function) || TryEmitRecordAccumulatorPaths(function))
            {
                return;
            }

            if (TryEmitPrefixMapLoop(function, owner.nextLabel - 2) || TryEmitMapValidation(function) || TryEmitFiniteEffects(function) || TryEmitConditionalAppend(function) || TryEmitKeyedProjection(function))
            {
                return;
            }

            if (TryEmitCaughtCalls(function) || TryEmitGuardedLookupPaths(function) || TryEmitClosedMatchBody(function) || TryEmitClosedListCalls(function, owner.nextLabel - 2)
                || TryEmitRecursiveTupleDecisions(function))
            {
                return;
            }

            if (TryEmitMapTransitionPaths(function) || TryEmitTupleDecisionRanges(function))
            {
                return;
            }

            if (TryEmitCallWrapperPaths(function, owner.nextLabel - 2) || TryEmitMessageRecordPaths(function, owner.nextLabel - 2))
            {
                return;
            }

            if (TryEmitDeferredCallArguments(function) || TryEmitClosurePipelines(function) || TryEmitGuardedTransformPaths(function, owner.nextLabel - 2))
            {
                return;
            }

            if (TryEmitTaggedCallbackPaths(function) || TryEmitTupleCallRanges(function)
                || TryEmitRecordArithmeticPaths(function, owner.nextLabel - 2)
                || TryEmitGuardedNumberResult(function, owner.nextLabel - 2) || TryEmitProjectedCallResults(function)
                || TryEmitEnvelopePaths(function) || TryEmitCallbackPaths(function) || TryEmitProtectedArgumentError(function))
            {
                return;
            }

            if (TryEmitSourceRanges(function, owner.nextLabel - 2) || TryEmitSharedPatternResults(function, owner.nextLabel - 2)
                || TryEmitNestedTagActions(function) || TryEmitDelayedListConstructors(function, owner.nextLabel - 2)
                || TryEmitCheckedRecordPaths(function, owner.nextLabel - 2) || TryEmitMessagePaths(function, owner.nextLabel - 2))
            {
                return;
            }

            if (recursiveClosure is null && MayRetainCallResultsAsList(function)
                && TryEmitCallResultsRetainedAsList(function.Clauses[0]))
            {
                return;
            }

            if (recursiveClosure is null && (TryEmitMixedPairEntry(function, owner.nextLabel - 2)
                || owner.receiveScratchRegisters is null && (TryEmitNumericListPrefix(function, owner.nextLabel - 2)
                    || TryEmitNumericPrefixMatrix(function, owner.nextLabel - 2)
                    || TryEmitTaggedAndLiteralReturns(function))
                || TryEmitClosedIntegerPatternMatrix(function, owner.nextLabel - 2)))
            {
                return;
            }

            if (TryEmitCountedCursorFold(function)
                    || TryEmitMeasuredPrefixDispatch(function)
                    || TryEmitProjectedListInputs(function)
                    || TryEmitMeasuredBinaryContextDecode(function) || TryEmitResumedBitListDecode(function)
                || TryEmitResumedBinaryPrefix(function) || TryEmitBinaryLengthPrefix(function)
                || TryEmitFiniteDirectiveFlow(function)
                    || TryEmitTerminatedBinaryFold(function, owner.nextLabel - 2)
                    || TryEmitBinaryLengthConsumer(function) || TryEmitIndefiniteBinaryContinuation(function) || TryEmitBinarySplitBoundary(function)
                || TryEmitPrimitiveBinaryProjection(function) || TryEmitDefiniteBinaryList(function)
                || TryEmitGuardedBinaryTailCase(function)
                || TryEmitOrderedByteMatrix(function)
                || TryEmitRawFixedBinaryTerminals(function)
                || TryEmitRawPositionedPayload(function)
                || TryEmitClosedAtomForwarder(function) || TryEmitClosedTryTupleDispatch(function)
                || TryEmitGuardedTaggedTryDispatch(function)
                || TryEmitFramelessElementArgument(function)
                || TryEmitSplitDictionaryRecordTail(function)
                || TryEmitDictionaryArgumentContinuation(function)
                || TryEmitPrivateTuplePayloadResult(function) || TryEmitCheckedCallReceiveTail(function)
                || TryEmitEffectBeforeReceiveCallCase(function))
            {
                return;
            }

            if (TryEmitClosedTupleElementMembership(function) || TryEmitPairLookup(function)
                || TryEmitCheckedPairTail(function) || TryEmitClosedListCallback(function))
            {
                return;
            }

            if (recursiveClosure is null && (TryEmitCheckedPairListCallbacks(function, owner.nextLabel - 2)
                || TryEmitTaggedListPayloadRecursion(function, owner.nextLabel - 2)))
            {
                return;
            }

            if (TryEmitNestedCheckedProducerTail(function)
                || TryEmitProtectedRecordGuardTails(function)
                || TryEmitGuardedCallResultTails(function)
                || TryEmitTupleJoinOptionCalls(function)
                || TryEmitGuardedTaggedAliasChoice(function)
                || TryEmitRetainedRecordProjectionChain(function)
                || TryEmitClosedIntegerGuardChoices(function)
                || TryEmitCountedBinaryPrefix(function) || TryEmitGuardedBytePrefixScanner(function)
                || TryEmitPositionedBinarySegmentList(function)
                || TryEmitPositionedRecursiveBitSegments(function)
                || TryEmitPositionedDelimiters(function)
                || TryEmitOrderedListBinaryPrefixRetry(function)
                || function.Clauses is [var literalCase]
                    && (TryEmitLiteralCaseRetainedCallChain(literalCase) || TryEmitTaggedListBindingPair(literalCase)))
            {
                return;
            }

            if (plannedReversedFrame)
            {
                owner.registerSelectorEntries.Add(owner.nextLabel - 1);
            }

            if (function.Clauses is [var construction] && TryEmitStraightLineValues(construction, function))
            {
                return;
            }

            ReadProperListCaseBindings(function);
            if (function.Clauses.Any(clause => clause.Body is Expr.Match { Pattern: Pattern.Variable { Name: VariableScopeNames.Wildcard } }
                && UnwrapWildcardMatch(clause.Body) is Expr.Call))
            {
                function = function with
                {
                    Clauses = function.Clauses.Select(clause =>
                        UnwrapWildcardMatch(clause.Body) is Expr.Call call ? clause with { Body = call } : clause).ToArray()
                };
            }

            if (function.IsStrictRecursiveListMapper)
            {
                if (!TryEmitTupleFieldListComprehension(function) && !TryEmitTupleComprehensionResult(function)
                    && !TryEmitIdentityListComprehension(function) && !TryEmitCapturedListMapping(function)
                    && !TryEmitFlatTupleListComprehension(function))
                {
                    EmitGeneralFunction(function);
                }

                return;
            }

            if (TryEmitPairStateTransitions(function)
                    || TryEmitLeadingClosureRotation(function)
                || TryEmitTaggedContinuationTails(function)
                || TryEmitCapturedClosureEntry(function))
            {
                return;
            }

            if (recursiveClosure is { SelfName: not null } or { GuardFailure: not null })
            {
                EmitGeneralFunction(function);

                return;
            }
            if (TryEmitBranchLifetimes(function, owner.nextLabel - 2)
                || TryEmitCaughtPairArguments(function, owner.nextLabel - 2)
                || TryEmitMembershipReceive(function) || TryEmitSharedPairValue(function) || TryEmitOptionalSingletonJoin(function)
                || TryEmitResultListLoop(function, owner.nextLabel - 2)
                || TryEmitClosedPairEffects(function) || TryEmitPairCollector(function)
                || TryEmitCheckedPairContinuations(function, owner.nextLabel - 2)
                || TryEmitTimedPairBranches(function, owner.nextLabel - 2)
                || TryEmitPairedTupleFold(function, owner.nextLabel - 2)
                || TryEmitTupleFoldProjection(function, owner.nextLabel - 2)
                || TryEmitBoundedTupleJoin(function, owner.nextLabel - 2)
                || TryEmitMeasuredRecordJoin(function)
                || TryEmitCheckedResultPaths(function)
                || TryEmitRecordRequestBranches(function, owner.nextLabel - 2)
                || TryEmitNestedPairPartition(function, owner.nextLabel - 2)
                || TryEmitPairWorklist(function)
                || TryEmitConditionalFieldUpdate(function, owner.nextLabel - 2)
                || TryEmitCheckedCallDecisionFrames(function)
                || TryEmitPlannedTerminalTupleCase(function)
                || function.Clauses.Count == 1 && TryEmitPlannedProjectedEntry(function, owner.nextLabel - 2)
                || TryEmitPlannedLiteralJoin(function) || TryEmitPlannedTerminalCase(function)
                || TryEmitPlannedOrderedAtoms(function) || TryEmitTerminalMapDefault(function)
                || TryEmitPlannedFixedListCase(function))
            {
                return;
            }

            if (function.Clauses.Any(clause => clause.Body is Expr.Call call
                    && ReadRegisterAppendPrefix(clause, call) is not null) && TryEmitRegisterTailCall(function)
                || TryEmitNilEntryForwardedResult(function) || TryEmitSharedLiteralConsContinuation(function)
                || TryEmitStringKeyTupleResultLoop(function)
                || TryEmitEntryListTaggedUnwrap(function) || TryEmitCaughtKeyedTupleProjection(function)
                || TryEmitExactListMapChildren(function)
                || TryEmitProtectedPairRelease(function)
                    || TryEmitRegisterCapturedClosure(function) || TryEmitClosureArgumentTail(function)
                || TryEmitClosedMapTailContinuation(function)
                || TryEmitDirectMapTailArgument(function)
                || TryEmitMapTailAfterCall(function)
                || TryEmitCheckedMapFieldTail(function) || TryEmitIdentityFailureCallChain(function)
                || TryEmitNestedArgumentTailCall(function, capturedExitOnly: true)
                || TryEmitGuardedBinaryMeasurement(function)
                || TryEmitRoundedCallCase(function)
                || TryEmitSharedIntegerGuardResult(function) || TryEmitDisjointRangePredicate(function)
                || TryEmitSharedConsIdentityTail(function)
                || TryEmitTerminalPredicateCalls(function) || TryEmitTerminalCallMatch(function)
                || TryEmitSingletonResultTailWrapper(function)
                || TryEmitForwardedRecordList(function)
                || TryEmitRetainedRecordEffects(function)
                || TryEmitDeferredRecordFieldCall(function) || TryEmitRecordFieldCallAndReturn(function))
            {
                return;
            }

            if (recursiveClosure is null && (TryEmitCheckedTupleArithmeticClauses(function, owner.nextLabel - 2)
                || TryEmitResidueFractions(function, owner.nextLabel - 2)
                || TryEmitNumericTuplePaths(function, owner.nextLabel - 2)
                || TryEmitRoundedMapResult(function, owner.nextLabel - 2)
                || TryEmitIndexedByte(function) || TryEmitPairedRangeCalls(function) || TryEmitArithmeticConsRecursion(function)
                || TryEmitKnownFloatConversionAppend(function)))
            {
                return;
            }

            if (function.Clauses is [var containerClause]
                && (owner.TryEmitLocalFunctionContainer(containerClause, entries) || owner.TryEmitConstantBoundTuple(containerClause)
                    || owner.TryEmitSiblingConstructors(containerClause) || TryEmitSiblingLeafRegisters(containerClause)))
            {
                return;
            }
            if (function.Clauses is [{ Guard: null } mapClause]
                && (owner.TryEmitComputedMap(mapClause, location, entries)
                    || owner.TryEmitArgumentTupleMap(mapClause) || TryEmitDirectMap(mapClause)))
            {
                return;
            }
            if (function.Clauses is [{ Guard: null, Body: Expr.Binary { Operator: ErlangOperators.SubtractList } } listClause]
                && owner.TryEmitDirectAppend(listClause, location, entries))
            {
                return;
            }
            if (function.Clauses is [{ Guard: null } clockClause] && owner.TryEmitClockDelta(clockClause, location))
            {
                return;
            }
            if (recursiveClosure?.SelfName is null && recursiveClosure?.GuardFailure is null
                && function.Clauses is [var tagged, { Guard: null } fallback]
                && tagged.Patterns.Any(pattern => pattern is Pattern.Tuple)
                && HasUnconditionalParameters(fallback)
                && (TryEmitUnguardedTupleFieldCall(function) || TryEmitSeparateEntryFrames(function, owner.nextLabel - 2)))
            {
                return;
            }

            if (function.Clauses is [{ Guard: null, Body: Expr.Sequence sequence } constantClause]
                && HasUnconditionalParameters(constantClause)
                && sequence.Items.Count > 0
                && sequence.Items.Take(sequence.Items.Count - 1).All(item => FoldLiteralMatch(item) is Expr.Literal)
                && AttributeLiteral.TryNormalizeConstant(FoldLiteralMatch(sequence.Items[^1]), out Term constantResult))
            {
                owner.EmitConstant(constantResult, 0);
                owner.instructions.WriteByte(Return);

                return;
            }

            if (TryEmitGuardedFloatRecursion(function, owner.nextLabel - 2)
                || TryEmitCorrelatedDispatch(function)
                || TryEmitTimedProcessMonitor(function)
                || TryEmitSharedListChildEntry(function, owner.nextLabel - 2)
                || function.Clauses is [var childSpec]
                    && (TryEmitRegisterListRemoteTail(childSpec) || TryEmitChildSpecConstructor(childSpec))
                || TryEmitRematerializedLookupCleanup(function)
                || TryEmitRematerializedCheckedConstruction(function)
                || TryEmitTaggedChildLookup(function)
                || function.Clauses is [var taggedChild]
                    && (TryEmitOwnedForwardingList(taggedChild) || TryEmitTaggedKeyCleanup(taggedChild))
                || function.Clauses is [var forwarder] && TryEmitRegisterListForwarder(forwarder)
                || TryEmitSingletonListTupleChain(function, owner.nextLabel - 2)
                || TryEmitAppendChainFrame(function) || TryEmitNifErrorStub(function) || TryEmitRetainedTupleConstruction(function)
                || TryEmitRetainedCallResultConstruction(function)
                || TryEmitCallResultConstruction(function)
                || TryEmitProjectedConstructorReturn(function)
                || TryEmitCallWithRetainedArgument(function) || TryEmitSizedRecordIolistDelivery(function) || TryEmitRetainedTupleFieldTail(function) || TryEmitCapturedFoldRecordAppend(function)
                || TryEmitWxTextCommand(function) || TryEmitWxCallbackFoldCommand(function)
                || TryEmitConstantRemoteCall(function) || TryEmitWxMappedTextOverload(function)
                || TryEmitWxOptionCommand(function) || TryEmitWxOptionClosure(function) || TryEmitWxCallbackFoldClosure(function) || TryEmitWxStaticCommand(function)
                || TryEmitWxScalarTupleOverload(function) || TryEmitWxObjectOverload(function) || TryEmitWxUnaryObjectOverload(function)
                || TryEmitWxObjectOptionOverload(function) || TryEmitWxLinkedClassUnions(function) || TryEmitWxClassUnionCommand(function) || TryEmitWxObjectCommand(function)
                || TryEmitWxGuardedForwardOverload(function) || TryEmitWxRepackedTupleCommand(function)
                || TryEmitWxTupleOverload(function) || TryEmitWxStaticTupleCommand(function)
                || TryEmitTupleOfListHeads(function) || TryEmitDirectFixedBitPattern(function) || TryEmitFixedBitTuple(function) || TryEmitGuardedBinarySplit(function) || TryEmitBinaryTailRecursion(function) || TryEmitClosedPaddingPredicate(function) || TryEmitUnpaddedBitStringContext(function) || TryEmitPaddedBitStringTail(function) || TryEmitRegisterBinaryRebuild(function) || TryEmitDirectMapPattern(function) || TryEmitProtectedSavedCallSequence(function) || TryEmitFloatCallContinuation(function) || TryEmitDirectTryAfter(function) || TryEmitDirectBits(function) || TryEmitDirectFunctionValueCall(function) || TryEmitDirectArithmetic(function) || TryEmitDirectBooleanNot(function) || TryEmitNestedListTypePredicate(function) || TryEmitDirectValueGuard(function) || TryEmitTaggedListResult(function) || TryEmitNumericComparison(function)
                || TryEmitLiteralOrProtectedResult(function) || TryEmitClosedIntegerTablePredicate(function)
                || TryEmitEmptyComprehensionScan(function) || TryEmitSingleSizeCheckedChoice(function)
                || TryEmitSharedTupleFamilyTail(function)
                || TryEmitSharedTaggedHeadDispatch(function) || TryEmitTaggedPairListResult(function)
                || TryEmitSharedCaughtTupleTails(function) || TryEmitBinaryGuardedTupleTails(function)
                || TryEmitAliasedListHeadGuardTails(function) || TryEmitTaggedLookupConsLoop(function) || TryEmitGuardedKeyfindPairTail(function) || TryEmitGuardedLocalForward(function) || TryEmitRecordPredicateFunction(function) || TryEmitDirectGuardedRecordAccess(function) || TryEmitDirectTypeOrArityGuard(function) || TryEmitDirectListOrFunctionGuard(function) || TryEmitDirectCatch(function)
                || TryEmitDiscardedBranchCatch(function) || TryEmitEntryCatchResultDispatch(function) || TryEmitNestedListCallCatch(function)
                || TryEmitLiteralShortcutBoolean(function) || TryEmitIgnoredTryCallExactCatch(function)
                || TryEmitEntryCaughtCall(function)
                || TryEmitRecordFieldListAndClosure(function)
                || TryEmitTerminalRecordFields(function)
                || TryEmitNestedFunctionReferenceTail(function)
                || TryEmitNestedRecordEffects(function)
                || TryEmitNestedTaggedEntry(function)
                || TryEmitOwnedTaggedRecordActions(function)
                || TryEmitSerialCaughtCallSelection(function)
                || TryEmitNestedCaughtAtomSelection(function)
                || TryEmitProtectedTaggedCallDispatch(function)
                || TryEmitPostTryTaggedListAppend(function)
                || TryEmitDeferredTupleListClosure(function)
                || TryEmitProtectedSingletonOptions(function)
                || TryEmitSizeGuardedCall(function, owner.nextLabel - 2)
                || TryEmitObservedApply(function)
                || TryEmitMeasuredAlternatives(function)
                || TryEmitCaughtBinaryFold(function)
                || TryEmitGuardedRecordAlternatives(function, owner.nextLabel - 2)
                || TryEmitCaughtPairContinuations(function, owner.nextLabel - 2)
                || TryEmitProvenCatchArgumentPreparation(function)
                || TryEmitStacktraceConstructor(function)
                || TryEmitCaughtPreparedTupleCall(function) || TryEmitProtectedCallTuple(function) || TryEmitTerminalProtectedTuples(function)
                || TryEmitProtectedTaggedResult(function)
                || TryEmitCaughtTaggedSingleton(function) || TryEmitCaughtTaggedApply(function)
                || owner.TryEmitDictionaryCall(function.Clauses, location, entries) || TryEmitNegatedPredicateTail(function)
                || TryEmitStateReturningDispatch(function) || TryEmitCheckedMapCalls(function)
                || TryEmitMapGuardedSend(function) || TryEmitTupleNodeGuard(function)
                || TryEmitNodeGuardPreservedTupleEffect(function) || TryEmitTupleFieldEffectReturn(function)
                || TryEmitListDefaultTupleContinuation(function)
                || TryEmitConstantArgumentChildList(function) || TryEmitSharedClosedListLocalTail(function)
                || TryEmitTwoCheckedExternalCalls(function) || TryEmitTaggedSingletonArgumentResult(function)
                || TryEmitForwardedChildList(function) || TryEmitSupervisorReceiverOptions(function)
                || TryEmitChildCountDispatch(function) || TryEmitConfiguredTableStart(function)
                || TryEmitTaggedParserResult(function) || TryEmitEvaluatedConfiguration(function)
                || TryEmitConfigurationDecode(function) || TryEmitProtectedCacheCall(function)
                || TryEmitConvertedCallTail(function) || TryEmitClosureWithConvertedArgument(function)
                || TryEmitSharedTuplePrefix(function) || TryEmitSharedTupleArithmeticCall(function) || TryEmitComputedScalar(function)
                || owner.TryEmitNestedTupleDynamicTail(function, location)
                || TryEmitRegisterReceiveStateTail(function)
                || TryEmitSharedTaggedReceiveLoop(function)
                || TryEmitGuardedMessageClosureTail(function)
                || TryEmitForwardReceivedMessageLoop(function)
                || TryEmitProtectedMessageLoop(function)
                || TryEmitOwnedRecordChoice(function)
                || TryEmitBoundReplyReceive(function) || TryEmitRecordTransportOpen(function)
                || TryEmitCheckedReplyOrReceive(function)
                || TryEmitLiteralTimeoutReceive(function) || TryEmitTimedMonitorReceive(function) || TryEmitConditionalTupleTail(function)
                || TryEmitGuardedSocketRecord(function) || TryEmitSocketOptionDispatch(function)
                || TryEmitSocketOptionRead(function) || TryEmitSocketStatsDispatch(function)
                || TryEmitSharedMapBitwiseTail(function)
                || TryEmitMixedPatternMaskTails(function)
                || TryEmitEntryTupleMaskTail(function)
                || TryEmitSocketAddressDispatch(function) || TryEmitTupleResultAppend(function)
                || TryEmitRecordOptionValues(function) || TryEmitRecordFieldDispatch(function)
                || TryEmitGuardedPortResolution(function)
                || TryEmitNewTransportListener(function) || TryEmitListenerOwnership(function)
                || TryEmitListenerSocketRecord(function) || TryEmitConstantOptionDispatch(function)
                || TryEmitGuardedListLookup(function) || TryEmitClosedOptionValidation(function)
                || TryEmitPartitionedOptions(function) || TryEmitActiveSocketCheck(function)
                || TryEmitListenerReuse(function) || TryEmitMaybeListenerOpen(function)
                || TryEmitMaybeListenerBind(function) || TryEmitMaybeSocketConnect(function)
                || TryEmitMaybePlainSocketConnect(function)
                || TryEmitProtectedOutputSetup(function)
                || TryEmitOutputDispatch(function)
                || TryEmitLinkedRecordClosures(function)
                || TryEmitSocketAccept(function)
                || TryEmitSocketControllerTransfer(function)
                || TryEmitGuardedComprehensionHelper(function) || TryEmitGuardedComprehensionParent(function)
                || TryEmitTupleKeyFilter(function) || TryEmitTupleFieldComprehension(function) || TryEmitClosedListMapper(function)
                || TryEmitProtectedMappedList(function)
                || TryEmitWxCheckedListCommand(function)
                || TryEmitDiscardedClassEffectHelper(function)
                || TryEmitConditionalListComprehension(function)
                || TryEmitFlatTupleListComprehension(function)
                || TryEmitTupleFieldListComprehension(function)
                || TryEmitProvenTupleOptionGenerator(function)
                || TryEmitProjectedTupleMapping(function)
                    || TryEmitNestedListGenerators(function)
                || TryEmitNestedListCursorLayout(function)
                || TryEmitComputedTupleZip(function)
                || TryEmitProjectedRowSend(function)
                || TryEmitProjectedGeneratorEffects(function)
                || TryEmitDiscardedRowCallback(function)
                || TryEmitMappedCallFrame(function)
                || TryEmitRecursiveListCallMapping(function)
                || TryEmitProvenTupleListFilter(function)
                || TryEmitIdentityListComprehension(function) || TryEmitCapturedListMapping(function)
                || TryEmitGuardedTupleAliasComprehension(function)
                || TryEmitTupleComprehensionResult(function) || TryEmitRecursiveListBooleanFilter(function)
                || TryEmitTupleProjectionHelper(function) || TryEmitTaggedAccumulator(function)
                || TryEmitCertificateNameCheck(function)
                || TryEmitTlsServerHandshake(function)
                || TryEmitRemoteResultTailCall(function) || TryEmitListResultTailCall(function) || TryEmitLiteralSelectorTailCall(function)
                || TryEmitClosedAtomConsDispatch(function) || TryEmitClosedAtomSelector(function) || TryEmitSplitTupleFormat(function)
                || TryEmitTaggedPairWithSavedCall(function) || TryEmitTaggedPairProjection(function)
                || TryEmitPreservedTaggedResult(function)
                || TryEmitReportedStateEvent(function)
                || TryEmitLiteralRedirectAndAddition(function) || TryEmitTaggedBinaryFormatting(function)
                || TryEmitLiteralRedirectAndIntegerTable(function) || TryEmitRecordDetailsCase(function)
                || TryEmitClosureReplyCase(function)
                || TryEmitMatchedRecordReply(function) || TryEmitLocalPageLookup(function) || TryEmitPageWithDefault(function)
                || TryEmitMemoryDetailPage(function) || TryEmitIndexedDetailPage(function) || TryEmitBinaryDigitList(function)
                || TryEmitBinaryDetailLookup(function) || TryEmitTermDetailLookup(function)
                || TryEmitCallbackPageList(function) || TryEmitTermCallbackPage(function) || TryEmitInterleavedCallList(function)
                || TryEmitForkedCallList(function)
                || TryEmitDynamicDetailReply(function) || TryEmitConditionalProgressPulse(function) || TryEmitDetailWindow(function)
                || TryEmitCheckedDetailTab(function) || TryEmitScrolledDetailPanel(function) || TryEmitPageComprehension(function)
                || TryEmitRecordPayloadReports(function)
                || TryEmitNestedRecordReadReport(function)
                || TryEmitPairedRecordGeometry(function)
                || TryEmitGroundListCallChoice(function)
                || TryEmitRetainedConstructorList(function)
                || TryEmitTaggedRecordActionAndReport(function)
                || TryEmitTaggedEventReportTable(function)
                || TryEmitTaggedInnerEventSelection(function)
                || TryEmitNestedTaggedAcquisition(function)
                || TryEmitNestedRecordEvent(function) || TryEmitNestedRecordCallBranches(function)
                || TryEmitRecordCleanup(function) || TryEmitGuardedPageArguments(function)
                || TryEmitRetainedCompoundCall(function)
                || TryEmitReturnedRecordUpdate(function) || TryEmitPageRecord(function) || TryEmitDelayedPageInfo(function) || TryEmitRecordFieldCallUpdate(function) || TryEmitKnownRecordDispatch(function) || TryEmitWindowRecordExpansion(function) || TryEmitHtmlLinkEvent(function) || TryEmitListTupleTailCall(function) || TryEmitSupervisorChildNotification(function) || TryEmitProtectedListenerLookup(function)
                || TryEmitCapturedTableList(function) || TryEmitReadTableWithWarning(function)
                || TryEmitMemoryInfoFields(function) || TryEmitRecursiveFieldTitles(function) || TryEmitRecursiveTermExpansion(function)
                || TryEmitListDetails(function) || TryEmitMapDetailsPage(function) || TryEmitAtomListTitle(function)
                || TryEmitGuardedOption(function) || TryEmitOptionList(function))
            {
                return;
            }

            if (ReadClosedLocalMapping(function) is { } mapping
                && entries.TryGetValue((function.Name, 1), out int mappingEntry)
                && (mapping.Mapped.Module is not null || entries.ContainsKey((mapping.Mapped.Function, 2)))
                && (mapping.Conversion is not { Module: null } conversion
                    || !entries.ContainsKey((conversion.Function, 1))))
            {
                owner.EmitClosedLocalMapping(
                    mapping.Mapped,
                    mapping.Argument,
                    mapping.Conversion,
                    entries.GetValueOrDefault((mapping.Mapped.Function, 2)),
                    mappingEntry,
                    location,
                    mapping.Suffix
                );

                return;
            }

            if (TryEmitOptionalTableEncoder(function) || TryEmitOptionalTableDecoder(function) || TryEmitInlineTablePairEncoder(function) || TryEmitInlineTablePairDecoder(function) || TryEmitDefaultOnlySequenceDecoder(function)
                || TryEmitRequiredOptionalSequenceDecoder(function) || TryEmitRequiredTableSequenceDecoder(function) || TryEmitNamedRequiredSequenceDecoder(function)
                || TryEmitSelectedRecordSequenceDecoder(function)
                || TryEmitInterleavedNamedSequenceDecoder(function)
                || TryEmitDefaultOnlySequenceEncoder(function)
                || TryEmitRequiredOptionalSequenceEncoder(function)
                || TryEmitRequiredTableSequenceEncoder(function)
                || TryEmitRequiredSequenceWithForeignPair(function)
                || TryEmitSelectedRecordSequenceEncoder(function)
                || TryEmitSequenceEncoding(function) || TryEmitSequenceEncodingWrapper(function)
                || TryEmitPairForwarding(function) || TryEmitForwardedCallResult(function)
                || TryEmitCapturedComprehensionParent(function)
                || TryEmitGuardedCallTupleProjection(function)
                || TryEmitProvenTerminalRange(function) || TryEmitTerminalDecodedRange(function)
                || TryEmitOptionalDecode(function) || TryEmitSingletonListForwarding(function) || TryEmitEmptyOrSingleton(function)
                || TryEmitListLookup(function) || TryEmitSignedListLength(function))
            {
                return;
            }

            if (ReadSignedOctetAccumulator(function) is { } signedOctets
                && entries.TryGetValue((function.Name, 2), out int signedOctetEntry))
            {
                owner.EmitSignedOctetAccumulator(
                    signedOctets.Step,
                    signedOctets.Negative,
                    HasByteOctetAccumulator(function, signedOctets.Step),
                    HasOctetSign(function, signedOctets.Step, signedOctets.Negative)
                        ? IntegerTypeBits : ReadOctetNumberType(function, signedOctets.Negative),
                    signedOctetEntry,
                    location
                );

                return;
            }

            if (ReadMatchAndCollect(function) is { } collection
                && (collection.Guard.Module is not null || !entries.ContainsKey(("is_binary", 1)))
                && entries.TryGetValue((collection.Read.Function, 2), out int reader)
                && entries.TryGetValue((collection.Collect.Function, 1), out int collector))
            {
                owner.EmitMatchAndCollect(
                    collection.Read,
                    collection.Decision,
                    reader,
                    collector,
                    location
                );

                return;
            }

            if (TryEmitIncreasingConsLoop(function) || TryEmitPairedListAccumulator(function)
                || TryEmitForwardedRecordUpdate(function)
                || TryEmitNumberedListBranches(function, owner.nextLabel - 2)
                || TryEmitCounteredTupleConsAccumulator(function, owner.nextLabel - 2)
                || TryEmitDeferredTupleAccumulator(function, owner.nextLabel - 2)
                || TryEmitClosedMaskFold(function) || TryEmitCountedMaskAccumulator(function) || TryEmitGuardedMaskAccumulatorEntry(function)
                || TryEmitPositionedBinaryAccumulator(function) || TryEmitDecodedIntegerPrefix(function)
                || TryEmitCountedTermFold(function)
                || TryEmitNestedListAccumulator(function) || TryEmitTupleHeadListAccumulator(function) || TryEmitBoundedNameTableBitList(function)
                // A closed set of numeric seeds supplies stronger facts than the general indexed walk.
                || TryEmitCountedPositionList(function)
                || TryEmitIndexedConsSteps(function)
                || TryEmitCountedListPairAccumulator(function))
            {
                return;
            }

            if (ReadOctetAccumulator(function) is { } octetAccumulator
                && entries.TryGetValue((function.Name, 2), out int octetAccumulatorEntry))
            {
                long? lower = NaturalArgumentLowerBound(function, 0);
                owner.EmitOctetAccumulator(
                    octetAccumulator,
                    octetAccumulatorEntry,
                    location,
                    lower,
                    lower.HasValue ? IntegerTypeBits : ReadOctetNumberType(function, negative: false)
                );

                return;
            }

            if (ReadTaggedLengthEncoding(function) is { } taggedLength
                && (taggedLength.Size.Module is not null || !entries.ContainsKey(("byte_size", 1)))
                && entries.TryGetValue((function.Name, 3), out int taggedEntry)
                && entries.TryGetValue((taggedLength.Length.Function, 1), out int lengthEntry)
                && localFunctions.TryGetValue((taggedLength.Length.Function, 1), out var lengthFunction)
                && ReadLengthEncoding(lengthFunction) is { } lengthFlow
                && (lengthFlow.Length.Module is not null || !entries.ContainsKey(("length", 1)))
                && (lengthFlow.Exit.Module is not null || !entries.ContainsKey(("exit", 1))))
            {
                PairFacts joined = ReadJoinedNumericArgument(function, 2);
                bool numeric = (joined & PairFacts.Numeric) != 0;
                long? lower = numeric && (joined & PairFacts.Natural) != PairFacts.Natural
                    ? null : NaturalArgumentLowerBound(function, 2);
                owner.EmitTaggedLengthEncoding(
                    taggedLength,
                    taggedEntry,
                    lengthEntry,
                    location,
                    lower,
                    lower.HasValue || numeric
                );

                return;
            }

            if (ReadLengthEncoding(function) is { } length
                && (length.Length.Module is not null || !entries.ContainsKey(("length", 1)))
                && (length.Exit.Module is not null || !entries.ContainsKey(("exit", 1)))
                && entries.TryGetValue((length.Octets.Function, 1), out int octetsEntry))
            {
                bool properOctets = (InferPairFacts(length.Octets) & PairFacts.ProperList) != 0;
                long? lower = NaturalArgumentLowerBound(function, 0);
                bool numeric = !lower.HasValue && owner.SsaTypeInferenceEnabled && !owner.ModuleOptimizationDisabled
                    && (ReadJoinedNumericArgument(function, 0) & (PairFacts.Numeric | PairFacts.Integer)) == PairFacts.Numeric;
                owner.EmitLengthEncoding(
                    length,
                    octetsEntry,
                    location,
                    properOctets,
                    lower,
                    numeric
                );

                return;
            }

            if (ReadBitPartCollection(function) is { } bitParts
                && (bitParts.Finish.Module is not null || !entries.ContainsKey(("list_to_binary", 1)))
                && entries.TryGetValue((function.Name, 3), out int bitCollectionEntry))
            {
                owner.EmitBitPartCollection(
                    bitParts,
                    bitCollectionEntry,
                    location,
                    HasNaturalBitPartTotal(function, bitParts)
                );

                return;
            }

            if (ReadPartCollection(function) is { } parts
                && !entries.ContainsKey(("is_list", 1))
                && (parts.Finish.Module is not null || !entries.ContainsKey(("list_to_binary", 1)))
                && entries.TryGetValue((function.Name, 2), out int collectionEntry)
                && entries.TryGetValue((parts.Nested.Function, 1), out int nestedEntry)
                && entries.TryGetValue((parts.Bits.Function, 3), out int bitsEntry))
            {
                owner.EmitPartCollection(
                    parts,
                    collectionEntry,
                    nestedEntry,
                    bitsEntry,
                    location
                );

                return;
            }

            if (ReadTagMatch(function) is { } exit
                && (exit.Module is not null || !entries.ContainsKey(("exit", 1)))
                && entries.TryGetValue((function.Name, 2), out int entry))
            {
                owner.EmitTagMatch(exit, entry, location);

                return;
            }

            if (TryEmitSignedDecode(function) || TryEmitFixedDecode(function) || TryEmitIntegerCaseDispatch(function)
                || TryEmitClosedIntegerListCase(function)
                || TryEmitLiteralEncoder(function)
                // Prove the digit interval before lowering unrestricted shift and mask expressions.
                || TryEmitPackedConsArithmetic(function)
                || TryEmitPackedListReduction(function)
                || TryEmitPositiveTuplePayloadForwarding(function) || TryEmitMeasuredEncoder(function) || TryEmitListConvertedMeasuredTail(function)
                || owner.TryEmitSingletonListConstructor(function, location, entries) || TryEmitNestedListRegistration(function)
                || TryEmitListPrefixTailCall(function) || TryEmitSingletonListTailCall(function)
                || TryEmitListCallAndConstant(function) || TryEmitTerminalCallList(function) || TryEmitAppendFormatTail(function)
                || TryEmitRegisteredProcessCase(function)
                || TryEmitClosedListMembershipLoop(function)
                || TryEmitClosedTupleInputForwarding(function) || TryEmitProjectedTaggedLiteralTail(function) || TryEmitTaggedTupleAndConstantsTail(function) || TryEmitTupleElementAtomDispatchTail(function)
                || TryEmitTaggedTupleFieldsTail(function)
                || TryEmitTupleListTailCall(function)
                || TryEmitRegisterConstructedArgument(function, foldAppendArguments: true)
                || TryEmitNestedArgumentTailCall(function)
                || TryEmitNilArgumentDispatch(function) || TryEmitRecordListPrefix(function)
                || TryEmitGuardedTaggedFieldTailCall(function)
                || TryEmitTupleRemoteDispatch(function)
                || TryEmitBinaryLiteralDispatch(function) || TryEmitUnaryBinaryLiteralDispatch(function)
                || owner.TryEmitTupleMembership(function)
                || owner.TryEmitTupleResultDispatch(function)
                || owner.TryEmitLiteralTupleReturns(function)
                || TryEmitSocketConnectSequence(function) || TryEmitSocketAcceptSequence(function) || TryEmitSocketReplySequence(function)
                || TryEmitPathOptionList(function) || TryEmitTaggedCallProjection(function) || TryEmitPairedListTailCalls(function)
                || TryEmitRegisterIntegerMembership(function) || TryEmitNestedTaggedForward(function)
                || TryEmitMatchedTupleArgumentEffect(function)
                || TryEmitRegisterPredicate(function) || TryEmitAtomCheckedTailCall(function)
                || TryEmitTaggedModuleTailApply(function)
                || recursiveClosure is null && TryEmitLeadingAtomTailDispatch(function, closed: true)
                || TryEmitLiteralColumnDispatch(function)
                || TryEmitComputedLiteralDispatch(function) || TryEmitLiteralTailClauses(function)
                || TryEmitGuardedConstantReturns(function) || TryEmitGuardedRemoteTailCall(function)
                || TryEmitLiteralPatternTailCall(function) || TryEmitNilArgumentReturn(function)
                || TryEmitRepeatedArgumentReturns(function) || TryEmitLiteralConstantReturn(function)
                || TryEmitNilTailTupleFallback(function)
                || TryEmitGuardedIntegerForward(function) || TryEmitProjectedChoice(function)
                || TryEmitSingleOptionalField(function) || TryEmitDeferredTupleFields(function)
                || TryEmitRequiredOptionalSequenceEncoder(function, retainRecord: true)
                || TryEmitRegisterLookupCase(function) || TryEmitForwardedCaseInput(function)
                || TryEmitProtectedProjection(function) || TryEmitProtectedProjectionArgument(function)
                || TryEmitCallListResultTail(function)
                || TryEmitSortedRequiredDecoder(function)
                || TryEmitSortedOptionalDecoderPair(function) || TryEmitListDecoderEntry(function) || TryEmitRegisterListClause(function)
                || TryEmitCheckedListIdentity(function) || TryEmitListConversionTuple(function)
                || TryEmitGroupedArityDispatch(function) || owner.TryEmitAtomReplacementDispatch(function)
                || owner.TryEmitAtomIntegerDispatch(function, location)
                || owner.TryEmitAtomAliasDispatch(function, entries) || TryEmitLiteralResultDispatch(function) || TryEmitAtomPatternMatrix(function)
                || TryEmitRegisterTailCall(function)
                || TryEmitPreparedBifOperands(function) || TryEmitRegisterConstructedArgument(function)
                || function.Clauses is [var constructionContinuation] && TryEmitConstructedCallContinuation(constructionContinuation)
                || TryEmitIntegerTaggedAliasResult(function)
                || TryEmitEmbeddedConstructorTail(function) || TryEmitReusedTupleCaseTail(function)
                || TryEmitSingletonCallTupleReturns(function) || TryEmitLiteralEntryCallCase(function) || TryEmitEffectfulTupleOrAtomCase(function) || TryEmitPairLookupRoutes(function, owner.nextLabel - 2))
            {
                return;
            }
            EmitGeneralFunction(function);
        }

        private bool TryEmitRegisterTailCall(FunctionDefinition function, bool dispatchOnly = false)
        {
            var branches = new List<(Expr.Call Target, (byte Opcode, int Register)? Guard, (int? Register, Term? Value)[]? List, (int Register, Atom Tag)? Tuple, (int Register, Term[] Heads)? Prefix)>();
            bool hasAppendPrefix = function.Clauses.Any(clause => clause.Body is Expr.Call call
                && ReadRegisterAppendPrefix(clause, call) is not null);
            foreach (Clause clause in function.Clauses)
            {
                if (clause.Body is not Expr.Call { DynamicRemote: false } call)
                {
                    return false;
                }

                if (call.Arguments.Any(argument => !ReferenceEquals(FoldLiteralMatch(argument), argument)))
                {
                    call = call with { Arguments = call.Arguments.Select(FoldLiteralMatch).ToArray() };
                }

                var tuple = ReadRegisterTupleTail(clause, call);
                if (tuple is null && clause.Patterns.Any(pattern => pattern is not
                        (Pattern.Variable { } or Pattern.Literal { Value: Atom or Integer or Nil })))
                {
                    return false;
                }

                var parameters = new HashSet<string>(StringComparer.Ordinal);
                foreach (Pattern.Variable parameter in clause.Patterns.OfType<Pattern.Variable>())
                {
                    if (parameter.Name != VariableScopeNames.Wildcard && !parameters.Add(parameter.Name))
                    {
                        return false;
                    }
                }

                Expr.Call target = owner.ResolveImportedCall(call, entries);
                var list = ReadRegisterTailList(clause, target);
                var prefix = ReadRegisterAppendPrefix(clause, target);
                if (hasAppendPrefix && TryResolveOrdinaryCall(target, out string? module,
                    preparedArgument: prefix is null ? -1 : 0))
                {
                    target = target with { Module = module };
                }
                else if (function.Clauses.Count == 1 && clause.Guard is null && HasUnconditionalParameters(clause)
                    && ReadEntryCall(
                        target,
                        clause.Patterns.Cast<Pattern.Variable>().Select(parameter => parameter.Name).ToArray(),
                        allowControlTransfer: IsControlTransfer(target.Function, target.Arguments.Count)
                    )
                        is { Module: ErlangModuleNames.Module } ordinary)
                {
                    target = ordinary.Call with { Module = ordinary.Module };
                }
                else if (prefix is not null || target.Module == ErlangModuleNames.Module)
                {
                    return false;
                }

                if (target.Module is null && !entries.ContainsKey((target.Function, target.Arguments.Count))
                    || tuple is null && list is null && prefix is null && target.Arguments.Any(argument => argument is Expr.Variable variable
                        ? !parameters.Contains(variable.Name)
                        : !AttributeLiteral.TryNormalizeConstant(argument, out _)))
                {
                    return false;
                }

                var guard = ReadEntryTypeGuard(clause, clause.Guard);
                if (clause.Guard is not null && guard is null)
                {
                    return false;
                }

                branches.Add((target, guard, list, tuple, prefix));
            }

            int functionInfo = owner.nextLabel - 2;
            int selector = Enumerable.Range(0, function.Arity).FirstOrDefault(
                index => function.Clauses[0].Patterns[index] is Pattern.Literal { Value: Atom or Integer },
                -1
            );
            bool hasFallback = HasUnconditionalParameters(function.Clauses[^1]);
            int keyCount = branches.Count - (hasFallback ? 1 : 0);
            if (selector >= 0 && keyCount >= 2
                && branches.All(branch => branch.Guard is null && branch.List is null && branch.Tuple is null && branch.Prefix is null)
                && function.Clauses.Take(keyCount).All(clause =>
                    clause.Patterns[selector] is Pattern.Literal { Value: Atom or Integer }
                    && clause.Patterns.Where((_, index) => index != selector).All(pattern => pattern is Pattern.Variable)))
            {
                var keys = function.Clauses.Take(keyCount)
                    .Select(clause => ((Pattern.Literal)clause.Patterns[selector]).Value).ToArray();
                if (keys.Distinct().Count() == keys.Length
                    && (keys.All(key => key is Atom) || keys.All(key => key is Integer)))
                {
                    if (!hasFallback && keys[0] is Atom
                        && ReadFiniteAtomArguments(function, selector) is { } values
                        && values.All(atom => keys.Contains(atom)) && values.Count <= 2)
                    {
                        int[] reachable = Enumerable.Range(0, keyCount)
                            .Where(index => keys[index] is Atom atom && values.Contains(atom))
                            .OrderByDescending(index => keys[index], Comparer<Term>.Create(
                                (left, right) => TermOrder.Compare(left, right, exact: true)
                            )).ToArray();
                        if (reachable is [var first, var second])
                        {
                            int alternative = Label();
                            owner.Op(ExactEqualTest, LabelTag, alternative);
                            owner.Operand(XRegisterTag, selector);
                            owner.EmitPatternOperand(keys[first]);
                            EmitReachableTail(first);
                            Mark(alternative);
                            EmitReachableTail(second);
                        }
                        else
                        {
                            EmitReachableTail(reachable[0]);
                        }

                        return true;
                    }

                    var indexedKeys = keys.Select((key, index) => (Key: key, Index: index));
                    var ordered = keys[0] is Atom
                        ? indexedKeys.OrderBy(branch => branch.Key, Comparer<Term>.Create(
                            (left, right) => TermOrder.Compare(left, right, exact: true)
                        ))
                        : indexedKeys.OrderBy(branch => ((Integer)branch.Key).Value);
                    var targets = new List<(int Index, EntryCall? Plan)>();
                    var dispatch = new List<(Term Key, int Target)>();
                    foreach (var (key, index) in ordered)
                    {
                        var target = branches[index].Target;
                        EntryCall? plan = target.Module is null && (hasFallback || key is Integer)
                            ? ReadEntryCall(
                                target,
                                function.Clauses[index].Patterns
                                .Select(pattern => (pattern as Pattern.Variable)?.Name ?? VariableScopeNames.Wildcard).ToArray()
                            )
                            : null;
                        int shared = plan is null ? -1 : targets.FindIndex(branch =>
                            branch.Plan is { } previous && previous.Call.Function == plan.Call.Function
                            && previous.Call.Arguments.Count == plan.Call.Arguments.Count
                            && previous.Moves.SequenceEqual(plan.Moves) && previous.Constants.SequenceEqual(plan.Constants));
                        if (shared < 0)
                        {
                            shared = targets.Count;
                            targets.Add((index, plan));
                        }

                        dispatch.Add((key, shared));
                    }

                    int[] targetOrder = Enumerable.Range(0, targets.Count).Reverse().ToArray();
                    var labels = new int[targets.Count];
                    foreach (int targetIndex in targetOrder)
                    {
                        labels[targetIndex] = Label();
                    }

                    int failure = hasFallback ? Label() : functionInfo;
                    var bounds = keys[0] is Integer ? owner.IntegerEntryBounds(function, selector, localFunctions) : null;
                    owner.EmitMembershipSelect(
                        selector,
                        failure,
                        dispatch.Select(entry => (entry.Key, labels[entry.Target])),
                        bounds.HasValue ? IntegerTypeBits : keys[0] is Atom ? ReadAtomEntryType(function, selector) : 0,
                        bounds
                    );
                    foreach (int targetIndex in targetOrder)
                    {
                        var branch = targets[targetIndex];
                        Mark(labels[targetIndex]);
                        owner.EmitCall(
                            function.Clauses[branch.Index],
                            location,
                            branches[branch.Index].Target,
                            entries,
                            orderTailMoves: true
                        );
                    }

                    void EmitReachableTail(int index) => owner.EmitCall(
                        function.Clauses[index],
                        location,
                        branches[index].Target,
                        entries,
                        orderTailMoves: true
                    );

                    if (hasFallback)
                    {
                        Mark(failure);
                        owner.EmitCall(
                            function.Clauses[^1],
                            location,
                            branches[^1].Target,
                            entries,
                            orderTailMoves: true
                        );
                    }

                    return true;
                }
            }

            if (dispatchOnly)
            {
                return false;
            }

            for (int index = 0; index < function.Clauses.Count; index++)
            {
                Clause clause = function.Clauses[index];
                bool last = index == function.Clauses.Count - 1;
                var (target, guard, list, tuple, prefix) = branches[index];
                bool hasTests = guard is not null || !HasUnconditionalParameters(clause);
                int failure = hasTests && !last ? Label() : functionInfo;
                for (int register = 0; register < clause.Patterns.Count; register++)
                {
                    if (tuple?.Register == register)
                    {
                        EmitTupleShapeTest(
                            XRegisterTag,
                            register,
                            2,
                            failure
                        );
                    }
                    else if (clause.Patterns[register] is Pattern.Literal literal)
                    {
                        owner.Op(ExactEqualTest, LabelTag, failure);
                        owner.Operand(XRegisterTag, register);
                        owner.LiteralOperand(literal.Value);
                    }
                }

                if (guard is { } test)
                {
                    owner.Op(test.Opcode, LabelTag, failure);
                    owner.Operand(XRegisterTag, test.Register);
                }

                if (tuple is { } pair)
                {
                    EmitRegisterTupleTail(target, pair.Register, pair.Tag);
                }
                else if (prefix is { } append)
                {
                    EmitRegisterAppendPrefix(target, append.Register, append.Heads);
                }
                else if (target.Module == ErlangModuleNames.Module)
                {
                    string[] inputs = clause.Patterns.Select(pattern =>
                        (pattern as Pattern.Variable)?.Name ?? VariableScopeNames.Wildcard).ToArray();
                    EmitEntryCallArguments(ReadEntryCall(target, inputs,
                        allowControlTransfer: IsControlTransfer(target.Function, target.Arguments.Count))!);
                    EmitRegisterTailTarget(target, target.Arguments.Count);
                }
                else if (list is null)
                {
                    owner.EmitCall(
                        clause,
                        location,
                        target,
                        entries,
                        orderTailMoves: true
                    );
                }
                else
                {
                    EmitRegisterTailList(target, list);
                }

                if (!hasTests || last)
                {
                    break;
                }

                Mark(failure);
            }

            return true;
        }

        private bool TryEmitNifErrorStub(FunctionDefinition function)
        {
            const string nifError = "nif_error";
            if (function.Clauses is not [
                {
                    Guard: null, Body: Expr.Call
                    {
                        Module: ErlangModuleNames.Module, Function: nifError, DynamicRemote: false,
                        Arguments: [var reason]
                    } call
                } clause]
                || !HasUnconditionalParameters(clause))
            {
                return false;
            }

            if (!AttributeLiteral.TryNormalizeConstant(reason, out Term constant))
            {
                if (clause.Patterns is not [Pattern.Variable parameter]
                    || owner.IsDeclaredNative((function.Name, function.Arity))
                    || ReadPrivateIntegerConstant(function, 0, new()) is not { } value
                    || !AttributeLiteral.TryNormalizeConstant(reason, out constant,
                        new Dictionary<string, Term>(StringComparer.Ordinal) { [parameter.Name] = value }))
                {
                    return false;
                }
            }

            owner.EmitConstant(constant, 0);
            owner.EmitCallLine(call, location);
            owner.Op(TailExternalCall, BeamWire.UnsignedTag, 1);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, nifError, 1));

            return true;
        }

        // A fresh destructure followed only by reconstruction of the same
        // product is an identity. Keep the producer at its original location.
        private FunctionDefinition FoldReassembledResults(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || function.IsInlineFailure || owner.IsDeclaredNative((function.Name, function.Arity)))
            {
                return function;
            }

            Clause[]? rewritten = null;
            for (int i = 0; i < function.Clauses.Count; i++)
            {
                var clause = function.Clauses[i];
                if (clause.Body is not Expr.Sequence
                    {
                        Items: [
                    Expr.Match { Pattern: Pattern.Tuple { Items: [Pattern.Variable first, ..] } product, Value: Expr.Call call } match,
                    var continuation]
                    } sequence
                    || !HasOrdinaryClosedTryTarget(call)
                    || product.Items.Any(item => item is not Pattern.Variable variable || IsWildcard(variable)))
                {
                    continue;
                }

                var names = product.Items.Cast<Pattern.Variable>().Select(variable => variable.Name).ToHashSet(StringComparer.Ordinal);
                if (names.Count != product.Items.Count || clause.Patterns.SelectMany(Semantics.Variables).Any(names.Contains)
                    || LocalFunctionEntries.Walk(call).SelectMany(NestedPatterns).SelectMany(Semantics.Variables).Any(names.Contains)
                    || LocalFunctionEntries.Walk(continuation).Any(item =>
                        item is not (Expr.Call { DynamicRemote: false } or Expr.Tuple or Expr.List or Expr.Literal or Expr.Variable)))
                {
                    continue;
                }

                bool reconstructed = false;
                Expr result = BeamTargetedInlining.Rewrite(
                    continuation,
                    item =>
                {
                    if (item is not Expr.Tuple tuple || !ReturnsMatchedTuple(product, tuple))
                    {
                        return item;
                    }

                    reconstructed = true;

                    return new Expr.Variable(first.Name);
                }
                );

                // Any remaining direct read of a field needs its original
                // binding. Count reads in the input before reusing a name.
                if (!reconstructed || LocalFunctionEntries.Walk(continuation).OfType<Expr.Variable>().Count(v => names.Contains(v.Name))
                    != product.Items.Count || !HasFixedTupleCallResult(call, product.Items.Count))
                {
                    continue;
                }

                rewritten ??= function.Clauses.ToArray();
                rewritten[i] = clause with { Body = sequence with { Items = [match with { Pattern = first }, result] } };
            }

            return rewritten is null ? function : function with { Clauses = rewritten };
        }

        private void EmitGeneralFunction(FunctionDefinition function, int? entryInfo = null)
        {
            int functionInfo = entryInfo ?? owner.nextLabel - 2;
            if (recursiveClosure is null)
            {
                function = FoldLeadingCaseConstants(FoldLeadingDynamicModule(function));
                function = FoldStraightSequenceConstants(function);
                function = FoldReassembledResults(function);
                function = FoldSingletonEntryCase(function);
                function = FoldClosedEntryListPattern(function);
            }
            if (recursiveClosure is null && TryEmitSharedSingletonRows(function, functionInfo))
            {
                return;
            }
            if (recursiveClosure is null && (TryEmitCaughtPositionalListLoop(function, functionInfo)
                || TryEmitCaughtComputedListResult(function)))
            {
                return;
            }

            if (recursiveClosure is null && (TryEmitAppendTupleBranches(function)
                || TryEmitSingletonTupleListReturns(function)
                || TryEmitSingletonListCheckedCalls(function, functionInfo)
                || TryEmitDynamicUnicodePair(function, functionInfo)))
            {
                return;
            }

            if (recursiveClosure is null && (TryEmitTaggedAppendApply(function, functionInfo)
                || TryEmitAtomListTail(function, functionInfo)
                || TryEmitListFunctionTailAndTupleCall(function, functionInfo)
                || TryEmitTupleSelectorCallTails(function, functionInfo)
                || TryEmitTerminalCaseTuple(function, functionInfo)))
            {
                return;
            }

            if (recursiveClosure is null && (TryEmitAtomEntryListResult(function, functionInfo)
                || TryEmitFiniteAtomEntryCallTails(function)
                || TryEmitAtomAndListGuardTails(function, functionInfo)
                || TryEmitSingletonListCallListResult(function, functionInfo)))
            {
                return;
            }

            if (recursiveClosure is null && function.Clauses.Count > 1
                && TryEmitLeadingCaughtLocalTail(function))
            {
                EmitGeneralFunction(function with { Clauses = function.Clauses.Skip(1).ToArray() }, functionInfo);

                return;
            }

            var clauses = function.Clauses;
            if (recursiveClosure?.SelfName is null && recursiveClosure?.GuardFailure is null
                && TryForwardingDispatch(function, out bool fallbackEmitted))
            {
                if (fallbackEmitted)
                {
                    return;
                }
                clauses = [clauses[^1]];
            }
            if (recursiveClosure is null && clauses is [var monitored]
                && TryEmitMonitoredReceive(monitored, functionInfo))
            {
                return;
            }

            if (recursiveClosure is null && clauses.Count == function.Clauses.Count)
            {
                int emitted = EmitGuardedBifTailPrefix(clauses, functionInfo);
                if (emitted == clauses.Count)
                {
                    return;
                }

                if (emitted != 0)
                {
                    clauses = clauses.Skip(emitted).ToArray();
                }
            }

            if (recursiveClosure is null && clauses.Count == function.Clauses.Count
                && TryEmitConstructedEntryWithFallback(function))
            {
                return;
            }

            if (recursiveClosure is null && function.Clauses.Count == 1 && function.Arity != 0
                && (TryEmitSingletonLookupConstruction(clauses[0])
                    || TryEmitDeferredRecordCallUpdate(clauses[0], functionInfo)
                    || TryEmitTupleEntryListCall(clauses[0], functionInfo)
                    || TryEmitTupleEntryCallSequence(clauses[0], functionInfo)
                    || TryEmitTupleEntryWithRegisterFields(clauses[0], functionInfo, baseSlot: null)))
            {
                return;
            }

            if (recursiveClosure is null && clauses.Count == function.Clauses.Count
                && (TryEmitTaggedLookupRecordUpdate(function) || TryEmitSharedTupleExternalTailPrefix(function, functionInfo)
                    || TryEmitGuardedReferenceClosures(function) || TryEmitClosedLiteralTupleDecision(function)
                    || TryEmitClosedAtomClosureTuples(function, functionInfo)
                    || TryEmitGroupedLiteralTupleClosures(function, functionInfo)
                    || TryEmitSharedRecordCatchContinuations(function)
                    || TryEmitGroupedTupleConversion(function)
                    || TryEmitSharedNestedRecordEntry(function, functionInfo)
                    || TryEmitAtomOwnedTupleEntries(function, functionInfo)
                    || TryEmitOuterRecordLiteralEntry(function, functionInfo)
                    || TryEmitListGuardedTupleApplyEntry(function, functionInfo)
                    || TryEmitGuardedConsApplyRecursion(function, functionInfo)
                    || TryEmitGroupedTupleEntry(function, functionInfo)
                    || TryEmitSharedTaggedTupleDispatch(function, functionInfo)
                    || TryEmitTupleAndAtomTailDispatch(function, functionInfo)))
            {
                return;
            }

            if (recursiveClosure is null && clauses.Count == function.Clauses.Count
                && TryEmitConsCallMatch(clauses, functionInfo))
            {
                return;
            }

            if (recursiveClosure is null && function.Clauses.Count == 1
                && (TryEmitEntryListDefault(clauses[0]) || TryEmitEntryCallTuple(clauses[0])))
            {
                return;
            }

            if (recursiveClosure is null && clauses is [{ Guard: null, Body: Expr.Call } direct]
                && HasUnconditionalParameters(direct)
                && TryEmitEntryArithmeticCall(
                    function,
                    direct,
                    direct.Body,
                    direct.Patterns.Cast<Pattern.Variable>().Select(parameter => parameter.Name).ToArray(),
                    -1,
                    null
                ))
            {
                return;
            }

            if (recursiveClosure is null && clauses is [var tokenEntry] && TryEmitTaggedTokenResultEntry(tokenEntry))
            {
                return;
            }

            if (recursiveClosure?.SelfName is null && recursiveClosure?.GuardFailure is null
                && clauses.Count == 1
                && (TryEmitDeferredConsHead(clauses[0])
                    || TryEmitMapAcrossCall(clauses[0]) || TryEmitEntryCallComparison(clauses[0]) || TryEmitEntryCallTupleTail(clauses[0])
                    || TryEmitEntryTupleOrAtomCase(clauses[0]) || TryEmitEntryDiscardedTaggedMatch(clauses[0])
                    || TryEmitEntryTupleMatchResult(clauses[0], functionInfo)
                    || TryEmitNestedTupleFieldCalls(clauses[0])
                    || recursiveClosure is null && TryEmitPairedTupleBitwiseResult(clauses[0])
                    || TryEmitEntryTupleArithmeticResult(clauses[0])
                    || TryEmitEntryTupleAndCallResult(clauses[0])
                    || recursiveClosure is null && TryEmitEntryBinaryReturn(clauses[0])
                    || TryEmitClosureBooleanEffect(clauses[0])
                    || TryEmitEntryArithmeticCase(clauses[0])
                    || TryEmitSingletonListResultPrefix(clauses[0])
                    || TryEmitCheckedListEntry(clauses[0])
                    || TryEmitNestedCallResultCleanup(clauses[0])
                    || TryEmitTaggedPayloadEffectTail(clauses[0])
                    || TryEmitEntryLookupProjection(clauses[0]) || TryEmitEntryTaggedForward(clauses[0]) || TryEmitEntryTaggedProjection(clauses[0]) || TryEmitEntryTaggedTailCall(clauses[0])
                    || TryEmitEntryTaggedCallTuple(clauses[0]) || TryEmitCallTupleCaseProjection(clauses[0])
                    || TryEmitTupleCaseCallContinuation(clauses[0])
                    || recursiveClosure is null && TryEmitNestedGuardedTailCall(clauses[0])
                    || TryEmitEntryRegisterCase(clauses[0])
                    || TryEmitTupleResultCase(clauses[0])
                    || TryEmitSavedLookupCleanup(clauses[0])
                    || TryEmitTerminalRemainderEffects(clauses[0]) || TryEmitSavedCallSequenceCase(clauses[0]) || TryEmitEntryClosureTail(clauses[0])
                    || recursiveClosure is null && entryInfo is null && TryEmitAdjacentCallCase(clauses[0])
                    || TryEmitSavedCallSequenceTuple(clauses[0])
                    || TryEmitLengthSelectorApply(clauses[0])
                    || TryEmitEntryBifTail(clauses[0]) || TryEmitEntryDynamicApplyTail(clauses[0])
                    || TryEmitDictionarySequenceTail(clauses[0])
                    || TryEmitCallResultCaseTails(clauses[0])
                    || recursiveClosure is null && entryInfo is null && TryEmitEntryAtomIdentityCase(function)
                    || TryEmitNonexhaustiveAtomCallCase(clauses[0])
                    || TryEmitEntryAtomTailDispatch(clauses[0]) || TryEmitEntryAtomCallTails(clauses[0]) || TryEmitEntryCallCaseWithFallback(clauses[0]) || TryEmitDiscardedCallSequence(clauses[0]) || TryEmitNestedEntryCalls(clauses[0]) || TryEmitSiblingEntryCalls(clauses[0])
                    || TryEmitCheckedCallSequence(clauses[0]) || TryEmitEntryCallWithComputedOperands(clauses[0])))
            {
                return;
            }

            if (recursiveClosure is null && function.Clauses.Count == 1 && TryEmitEntryRegisterSend(clauses[0]))
            {
                return;
            }

            if (recursiveClosure is null && function.Arity > 0 && function.Clauses.Count == 1
                && (TryEmitEntryConstructedSend(clauses[0], functionInfo)
                    || TryEmitDeferredRecordList(clauses[0], functionInfo)
                    || TryEmitTupleEntryWithRegisterFields(
                        clauses[0],
                        functionInfo,
                        nextSlot,
                        checkShape: true
                    )
                    || TryEmitPlannedTupleEntry(clauses[0], functionInfo, requireSingleEffect: true)
                    || TryEmitPlannedTupleEntry(clauses[0], functionInfo)))
            {
                return;
            }

            if (recursiveClosure is null && clauses is [var construction]
                && (TryEmitCheckedRecordConstruction(construction) || TryEmitSiblingTupleAndList(construction)
                    || TryEmitEntryConstructionSequence(construction)))
            {
                return;
            }

            if (recursiveClosure is null && clauses.Count == function.Clauses.Count
                && clauses is [{ Body: Expr.If }, _]
                && ReadEntryListReturn(clauses) is { } guardedList)
            {
                int guardedEmptyLabel = 0;
                if (TryEmitConsEntryInRegisters(
                    clauses[0],
                    guardedList.Input,
                    functionInfo,
                    () =>
                    {
                        guardedEmptyLabel = Label();
                        owner.EmitNonemptyList(guardedList.Input, guardedEmptyLabel);
                    },
                    guardedResultOnly: true
                ))
                {
                    EmitEmptyListReturn(
                        guardedList,
                        guardedEmptyLabel,
                        functionInfo,
                        properList: false
                    );

                    return;
                }
            }

            if (recursiveClosure is null && clauses.Count == function.Clauses.Count
                && (TryEmitStructuralListEntry(function, functionInfo, requireGroupedHead: true)
                    || TryEmitClosedConsAccumulator(function)
                    || TryEmitSharedConsTupleEquality(function)
                    || TryEmitProjectedConsRecursion(function, functionInfo)
                    || TryEmitGuardedListConstructors(function, functionInfo)
                    || TryEmitNilOrTupleResultConsTail(function)
                    || TryEmitListRecordMerge(function, functionInfo)
                    || TryEmitSharedListRecordTail(function, functionInfo)
                    || TryEmitOrderedPairMerge(function, functionInfo)
                    || TryEmitRecordGuardedListCase(function, functionInfo)
                    || TryEmitConsAndNilTailCalls(clauses, functionInfo)
                    || TryEmitOrderedTupleConsLookup(function, functionInfo)
                    || TryEmitOrderedConsSearch(function, functionInfo)
                    || TryEmitConsHeadAlternatives(function, functionInfo)
                    || TryEmitNestedTaggedAppendLoop(function, functionInfo)
                    || TryEmitTupleListAppendLoop(function, functionInfo)
                    || TryEmitSharedPlainConsGuards(function, functionInfo)
                    || TryEmitOrderedPairUpdate(function, functionInfo)
                    || TryEmitOrderedPairRemovalOrUpdate(function, functionInfo)
                    || TryEmitOrderedPairTake(function, functionInfo)
                    || TryEmitSharedConsInsertion(function, functionInfo)
                    || TryEmitConsCallContinuation(function, functionInfo)
                    || TryEmitGuardedConsCaseDispatch(function, functionInfo)
                    || TryEmitSingletonConsDispatch(function, functionInfo)
                    || TryEmitArithmeticListEntry(function, functionInfo)
                    || TryEmitLiteralTupleClosures(function, functionInfo)
                    || TryEmitNilTailAndFramedCons(clauses, functionInfo)
                    || TryEmitSharedCheckedTupleFrames(function, functionInfo)
                    || TryEmitSeparateEntryFrames(function, functionInfo)))
            {
                return;
            }

            if (recursiveClosure is null && clauses.Count == function.Clauses.Count
                && TryEmitSharedConsLookahead(function))
            {
                clauses = [clauses[^1]];
            }

            if (recursiveClosure is null && clauses.Count == function.Clauses.Count)
            {
                int emitted = EmitRegisterConsLiteralPrefix(function);
                if (emitted > 0)
                {
                    clauses = clauses.Skip(emitted).ToArray();
                }
            }

            if (recursiveClosure is null && clauses.Count == 1
                && TryEmitEmptyListClosureCallChain(function, clauses[0], functionInfo))
            {
                return;
            }

            var listFallback = recursiveClosure is null && clauses.Count == function.Clauses.Count
                ? ReadEntryListReturn(clauses)
                : null;
            int listFallbackLabel = 0;
            if (listFallback is { } list)
            {
                if (TryEmitListHeadTail(clauses, list, functionInfo)
                    || TryEmitListHeadConstructedCalls(clauses, list, functionInfo))
                {
                    return;
                }

                if (clauses.Count == 2 && TryEmitConsEntryInRegisters(
                    clauses[0],
                    list.Input,
                    functionInfo,
                    EmitListFallbackTest,
                    allowFramedBody: true
                ))
                {
                    EmitEmptyListReturn(list, listFallbackLabel, functionInfo);

                    return;
                }
            }

            if (recursiveClosure is null && clauses.Count == function.Clauses.Count
                && (TryEmitSharedClosedListLengths(function, functionInfo)
                    || TryEmitStructuralListEntry(function, functionInfo)))
            {
                return;
            }

            if (listFallback is null && recursiveClosure is null && clauses.Count == function.Clauses.Count
                && !owner.ModuleOptimizationDisabled
                && ReadNilBeforeConsInput(clauses, out var consFirst) >= 0
                && ReadEntryListReturn(consFirst) is { } reorderedList)
            {
                clauses = consFirst;
                function = function with { Clauses = clauses };
                listFallback = reorderedList;
            }

            if (listFallback is not null)
            {
                EmitListFallbackTest();
                clauses = clauses.Take(clauses.Count - 1).ToArray();
            }

            void EmitListFallbackTest()
            {
                listFallbackLabel = Label();
                owner.EmitNonemptyList(listFallback!.Value.Input, listFallbackLabel);
            }

            if (recursiveClosure is null && entryInfo is null && clauses.Count == function.Clauses.Count
                && TryEmitLeadingAtomTailDispatch(function))
            {
                return;
            }

            if (recursiveClosure is null && clauses.Count == function.Clauses.Count)
            {
                function = FoldEntryResultCase(function);
                clauses = AliasNestedOrderedConsHeads(function.Clauses);
                if (!ReferenceEquals(clauses, function.Clauses))
                {
                    function = function with { Clauses = clauses };
                }
            }

            // A unique, unguarded map head can reject directly at func_info. Treat the
            // projected fields as entry values only for liveness and register allocation.
            int entryWidth = function.Arity;
            if (recursiveClosure is null && entryInfo is null && !owner.ModuleOptimizationDisabled
                && owner.SsaTypeInferenceEnabled && owner.receiveScratchRegisters is null
                && !owner.IsDeclaredNative((function.Name, function.Arity))
                && clauses.Count == 1 && function.Clauses.Count == 1 && clauses[0].Guard is null
                && clauses[0].Body is Expr.Call or Expr.Sequence { Items: [Expr.Match { Pattern: Pattern.Variable { }, Value: Expr.Call }, ..] }
                && ReadEntryMapProjection(clauses[0]) is { } projection)
            {
                var projectedClause = clauses[0] with
                {
                    Patterns = projection.Parameters.Select(name => (Erlang.Pattern)new Pattern.Variable(name)).ToArray()
                };
                if (ReadUsedEntryParameters(projectedClause) is { } used
                    && projection.Fields.All(field => used.Contains(field.Variable.Name)))
                {
                    EmitEntryMapProjection(projection, function.Arity, functionInfo);
                    clauses = [projectedClause];
                    entryWidth = projection.Parameters.Length;
                }
            }

            Pattern?[]? entryPatterns = null;
            (bool Shape, bool Arity, bool Tag)[]? sharedEntryTests = null;
            Expr? entryGuard = null;
            int capturedEntryFailure = recursiveClosure?.EntryPatternFailure == true ? Label() : 0;
            bool canRejectAtEntry = capturedEntryFailure != 0
                || recursiveClosure?.SelfName is null && recursiveClosure?.GuardFailure is null;
            if (clauses.Count == 1 && function.Clauses.Count == 1 && canRejectAtEntry)
            {
                if (recursiveClosure is null && TryEmitProvenConsTail(function, clauses[0]))
                {
                    return;
                }

                if (recursiveClosure is null && entryInfo is null
                    && TryEmitEntryTupleMaskCaseGuard(
                        function,
                        clauses[0],
                        functionInfo,
                        out var checkedClause
                    ))
                {
                    clauses = [checkedClause];
                }
                else
                {
                    entryPatterns = EmitEntryShapeTests(function, clauses[0],
                        capturedEntryFailure == 0 ? functionInfo : capturedEntryFailure);
                    entryGuard = entryInfo is null && ProvesEntryConjunction(function, clauses[0])
                        ? null
                        : EmitEntryGuardPrefix(clauses[0], clauses[0].Guard, functionInfo);
                }
            }
            else if (clauses.Count == function.Clauses.Count && canRejectAtEntry)
            {
                sharedEntryTests = EmitSharedEntryTests(function, clauses, functionInfo);
            }

            if (entryPatterns is not null && entryGuard is null && clauses[0].Guard is not null)
            {
                // All guard failures already branch to function_info with the incoming arguments.
                var checkedClause = clauses[0] with { Guard = null };
                if (TryEmitEntryCallTuple(checkedClause)
                    || recursiveClosure is null && (TryEmitDiscardedCallSequence(checkedClause)
                        || TryEmitNestedEntryCalls(checkedClause)))
                {
                    return;
                }
            }

            var entryTupleLiterals = (entryPatterns is not null || sharedEntryTests is not null)
                && function.Arity < FirstReservedXRegister
                ? EmitSharedEntryTupleLiterals(clauses, functionInfo)
                : null;

            if (listFallback is { } selectedList)
            {
                sharedEntryTests = new (bool Shape, bool Arity, bool Tag)[function.Arity];
                sharedEntryTests[selectedList.Input] = (true, false, false);
            }

            var tupleFallback = recursiveClosure is null && sharedEntryTests is not null ? ReadEntryTupleFallback(clauses, sharedEntryTests) : null;
            int tupleFallbackLabel = 0;
            if (tupleFallback is { } tupleBranch)
            {
                tupleFallbackLabel = Label();
                if (HasTupleTag(tupleBranch.Pattern, out Atom tag))
                {
                    EmitDetailRecordTest(
                        tupleBranch.Argument,
                        tupleBranch.Pattern.Items.Count,
                        tag,
                        tupleFallbackLabel
                    );
                }
                else
                {
                    EmitTupleShapeTest(
                        XRegisterTag,
                        tupleBranch.Argument,
                        tupleBranch.Pattern.Items.Count,
                        tupleFallbackLabel
                    );
                }

                if (TryEmitTupleFallbackRecordUpdate(clauses[0], tupleBranch.Argument, tupleBranch.Pattern))
                {
                    Mark(tupleFallbackLabel);
                    owner.EmitConstant(tupleBranch.Value, 0);
                    owner.instructions.WriteByte(Return);

                    return;
                }

                sharedEntryTests![tupleBranch.Argument] = (true, true, true);
            }

            bool hasFailureEpilogue = capturedEntryFailure == 0 && tupleFallback is null && (recursiveClosure is not null || clauses[^1].Guard is not null
                || !HasUnconditionalParameters(clauses[^1]));
            bool[]? neededAcrossClauses = clauses.Count > 1 && !hasFailureEpilogue
                ? ReadNeededEntryArguments(clauses)
                : null;
            var usedParameters = capturedEntryFailure == 0 && clauses.Count == 1 && !hasFailureEpilogue
                ? ReadUsedEntryParameters(clauses[0])
                : null;

            EntryCaughtApply? caughtApply = recursiveClosure?.SelfName is null && recursiveClosure?.GuardFailure is null
                && clauses.Count == 1 && clauses[0].Guard is null && HasUnconditionalParameters(clauses[0])
                ? ReadEntryCaughtApply(clauses[0])
                : null;
            if (caughtApply is not null)
            {
                usedParameters = caughtApply.Survivors;
                hasFailureEpilogue = false;
            }

            int entryBindings = capturedEntryFailure == 0 && clauses.Count == 1 && !hasFailureEpilogue
                ? CountSafeEntryBindings(clauses[0])
                : 0;
            if (entryBindings == 0 && frameSize == 2 && recursiveClosure is null
                && function is
                {
                    Arity: 0, Clauses: [
                        {
                            Guard: null, Body: Expr.Sequence
                            {
                                Items: [
                        Expr.Match { Pattern: Pattern.Variable { }, Value: Expr.Call },
                        Expr.Match { Pattern: Pattern.Variable { }, Value: Expr.Case },
                        Expr.Match { Pattern: Pattern.Variable { }, Value: Expr.Call },
                        Expr.Match { Pattern: Pattern.Variable { }, Value: Expr.Case },
                        Expr.Call
                    ]
                            }
                        }]
                })
            {
                // OTP reverses allocated Y registers within each frame. This sequence
                // initializes the whole frame before its first saved call result.
                decoderSlotCount = frameSize;
            }
            var entryRegisters = new Dictionary<string, int>(StringComparer.Ordinal);
            HashSet<string>? entrySurvivors = null;
            int nextEntryRegister = entryWidth;
            if (entryBindings != 0 && clauses[0].Body is Expr.Sequence entryBody)
            {
                var continuation = new Expr.Sequence(entryBody.Items.Skip(entryBindings).ToArray());
                usedParameters = ReadUsedEntryParameters(new Clause(clauses[0].Patterns, null, continuation))
                    ?? usedParameters;
                if (entryWidth + entryBindings <= FirstReservedXRegister)
                {
                    var candidates = clauses[0].Patterns.Concat(entryBody.Items.Take(entryBindings)
                        .Cast<Expr.Match>().Select(match => match.Pattern)).ToArray();
                    entrySurvivors = ReadUsedEntryParameters(new Clause(candidates, null, continuation));
                }

                if (usedParameters is not null)
                {
                    for (int index = 0; index < entryWidth; index++)
                    {
                        string parameter = ((Pattern.Variable)clauses[0].Patterns[index]).Name;
                        if (!usedParameters.Contains(parameter))
                        {
                            entryRegisters[parameter] = index;
                        }
                    }
                }
            }

            EntryCall? firstCall = null;
            EntryCall? entryCasePrefix = null;
            CallArgumentConstructions? entryCaseArguments = null;
            Expr.Case? entryCallCase = null;
            Expr.Binary? entryCaseArithmetic = null;
            ForwardedCall? forwardedCall = null;
            Expr.Sequence? afterFirstCall = null;
            Pattern.Variable? firstResult = null;
            (Expr.Match Match, Pattern.Tuple Pattern, bool KnownShape, int ForwardedField)? firstTupleResult = null;
            bool saveFirstResult = false;
            if (entryBindings == 0 && clauses.Count == 1
                && (clauses[0].Guard is null || entryPatterns is not null && entryGuard is null)
                && recursiveClosure?.SelfName is null && recursiveClosure?.GuardFailure is null
                && HasUnconditionalParameters(clauses[0]))
            {
                var parameters = clauses[0].Patterns.Cast<Pattern.Variable>().Select(parameter => parameter.Name).ToArray();
                var sequence = clauses[0].Body as Expr.Sequence;
                Expr firstItem = sequence?.Items[0] ?? clauses[0].Body;
                var firstMatch = firstItem as Expr.Match;
                Expr caseExpression = firstMatch?.Value ?? firstItem;
                if (caseExpression is Expr.Case decision
                    && (firstMatch is null || sequence is not null && firstMatch.Pattern is Pattern.Variable))
                {
                    EntryCall? selectorCall = null;
                    EntryCall? prefix = null;
                    Expr.Binary? arithmetic = null;
                    Expr liveSelector = new Expr.Literal(Nil.Value);
                    if (decision.Value is Expr.Call selector)
                    {
                        selectorCall = ReadEntryCall(selector, parameters, allowConstructedArgument: recursiveClosure is null);
                        if (selectorCall is null && recursiveClosure is null
                            && ReadEntrySelector(selector, parameters, []) is
                            { Prefix: { } inner, Call: { SavedInputs: null or { Count: 0 } } outer })
                        {
                            prefix = inner;
                            selectorCall = outer;
                        }
                    }
                    else if (recursiveClosure is null && decision.Value is Expr.Binary binary
                        && ReadEntryCaseArithmetic(binary, parameters) is { } input)
                    {
                        arithmetic = binary;
                        selectorCall = input.Call;
                        liveSelector = input.Other;
                    }

                    Expr withoutSelector = decision with { Value = liveSelector };
                    Expr liveBody = sequence is null ? withoutSelector : new Expr.Sequence(
                        [firstMatch is null ? withoutSelector : firstMatch with { Value = withoutSelector },
                            .. sequence.Items.Skip(1)]);
                    if (ReadUsedEntryParameters(clauses[0] with { Body = liveBody }) is { } survivors)
                    {
                        if (selectorCall is null && recursiveClosure is null && entryInfo is null && sequence is null
                            && survivors.Count == 0 && decision.Value is Expr.Call constructed
                            && ReadConstructedSelectorCall(constructed, parameters) is { } selectorPlan)
                        {
                            selectorCall = selectorPlan.Call;
                            entryCaseArguments = selectorPlan.Arguments;
                        }

                        if (selectorCall is not null)
                        {
                            usedParameters = survivors;
                            firstCall = selectorCall;
                            entryCasePrefix = prefix;
                            entryCallCase = decision;
                            entryCaseArithmetic = arithmetic;
                            hasFailureEpilogue = false;
                        }
                    }
                }

                var callSequence = ReadEntryTupleSequence(clauses[0].Body, parameters) ?? clauses[0].Body as Expr.Sequence;
                Expr? first = callSequence?.Items.FirstOrDefault();
                var candidate = first as Expr.Call;
                if (first is Expr.Match { Pattern: Pattern.Variable result, Value: Expr.Call value }
                    && !parameters.Contains(result.Name, StringComparer.Ordinal))
                {
                    firstResult = result;
                    candidate = value;
                }

                var tupleMatch = recursiveClosure is null && first is Expr.Match
                { Pattern: Pattern.Tuple { }, Value: Expr.Call } tupleBinding ? tupleBinding : null;
                if (tupleMatch?.Value is Expr.Call tupleCall)
                {
                    candidate = tupleCall;
                }

                if (callSequence is { Items.Count: >= 2 } && candidate is not null
                    && ReadEntryCall(candidate, parameters, allowConstructedArgument: recursiveClosure is null) is { } plannedCall)
                {
                    var continuation = new Expr.Sequence(callSequence.Items.Skip(1).ToArray());
                    var bindings = firstResult is null ? clauses[0].Patterns : [.. clauses[0].Patterns, firstResult];
                    if (tupleMatch is not null)
                    {
                        if (ReadEntryTupleBinding(
                            tupleMatch,
                            parameters,
                            continuation,
                            plannedCall
                        ) is { } tuplePlan)
                        {
                            usedParameters = tuplePlan.Survivors;
                            firstTupleResult = (tupleMatch, tuplePlan.Pattern, tuplePlan.KnownShape, tuplePlan.ForwardedField);
                            forwardedCall = tuplePlan.NextCall;
                            hasFailureEpilogue = false;
                            firstCall = plannedCall;
                            afterFirstCall = continuation;
                        }
                    }
                    else if (ReadUsedEntryParameters(new Clause(bindings, null, continuation)) is { } survivors)
                    {
                        usedParameters = survivors;
                        saveFirstResult = firstResult is not null && survivors.Contains(firstResult.Name);
                        if (saveFirstResult && firstResult is { } boundResult)
                        {
                            forwardedCall = ReadForwardedCall(continuation, boundResult.Name, parameters);
                            saveFirstResult = forwardedCall is null;
                        }

                        hasFailureEpilogue = false;
                        firstCall = plannedCall;
                        afterFirstCall = continuation;
                    }
                }
            }

            int sharedConsInput = -1;
            if (recursiveClosure is null && function.Arity + 2 < FirstReservedXRegister)
            {
                for (int index = 0; index < function.Arity; index++)
                {
                    if ((sharedEntryTests?[index].Shape == true || entryPatterns?[index] is Pattern.List)
                        && clauses.All(clause => clause.Patterns[index] is Pattern.List { Items.Count: 1, Tail: not null }))
                    {
                        sharedConsInput = index;
                        break;
                    }
                }
            }

            int live = entryCaseArguments?.Live ?? entryWidth;
            int headRegister = -1;
            int tailRegister = -1;
            bool checkedConsHead = false;
            if (sharedConsInput >= 0)
            {
                bool needsHead = clauses.Any(clause => ((Pattern.List)clause.Patterns[sharedConsInput]).Items[0]
                    is not Pattern.Variable { Name: VariableScopeNames.Wildcard });
                bool needsTail = clauses.Any(clause => ((Pattern.List)clause.Patterns[sharedConsInput]).Tail
                    is not Pattern.Variable { Name: VariableScopeNames.Wildcard });
                if (needsHead)
                {
                    headRegister = live++;
                }

                if (needsTail)
                {
                    tailRegister = live++;
                }

                if (needsHead && needsTail)
                {
                    owner.EmitListParts(
                        sharedConsInput,
                        XRegisterTag,
                        headRegister,
                        XRegisterTag,
                        tailRegister
                    );
                }
                else if (needsHead || needsTail)
                {
                    owner.Op(needsHead ? GetHead : GetTail, XRegisterTag, sharedConsInput);
                    owner.Operand(XRegisterTag, needsHead ? headRegister : tailRegister);
                }

                if (headRegister >= 0
                    && EntryShape(((Pattern.List)clauses[0].Patterns[sharedConsInput]).Items[0]) is Pattern.Tuple tuple
                    && HasTupleTag(tuple, out Atom headTag)
                    && clauses.All(clause =>
                        EntryShape(((Pattern.List)clause.Patterns[sharedConsInput]).Items[0]) is Pattern.Tuple other
                        && other.Items.Count == tuple.Items.Count && HasTupleTag(other, out Atom tag) && headTag.Equals(tag)))
                {
                    EmitDetailRecordTest(
                        headRegister,
                        tuple.Items.Count,
                        headTag,
                        functionInfo
                    );
                    checkedConsHead = true;
                }
            }

            Pattern.Tuple? directConsHead = checkedConsHead && function.Clauses.Count == 1
                ? ReadDirectConsHead(clauses[0], sharedConsInput) : null;
            HashSet<string>? directUses = null;
            if (directConsHead is not null)
            {
                hasFailureEpilogue = false;
                var cons = (Pattern.List)clauses[0].Patterns[sharedConsInput];
                directUses = ReadUsedEntryParameters(clauses[0] with
                {
                    Patterns = [.. clauses[0].Patterns.OfType<Pattern.Variable>(),
                        .. directConsHead.Items.OfType<Pattern.Variable>(), cons.Tail!]
                });
            }

            int entryHeapWords = entryCaseArguments?.Constructions.Sum(construction => construction.HeapWords)
                ?? firstCall?.ConstructedArgument?.HeapWords ?? 0;
            EmitFrameAllocation(live, frameSize, heapWords: entryHeapWords);
            int[] arguments = new int[entryWidth];
            int argumentBase = nextSlot;
            Expr.Case? foldedEntryCase = entryCallCase is not null && ReferenceEquals(clauses[0].Body, entryCallCase)
                ? FoldEntryCaseFallback(entryCallCase, clauses[0].Patterns) : null;
            Expr.Case? terminalAtomCase = entryCallCase is not null && ReferenceEquals(clauses[0].Body, entryCallCase)
                ? ReadTerminalAtomCase(entryCallCase, clauses[0].Patterns.OfType<Pattern.Variable>().Select(parameter => parameter.Name)) : null;
            var returnedMap = entryWidth > function.Arity && !plannedReversedFrame
                ? ReadForwardedMapReturn(forwardedCall)
                : null;
            // Short-lived arguments are consumed preparing the next call.
            // Keep the map owner in the surviving suffix of the frame.
            int[]? slotOrder = returnedMap is null ? null : Enumerable.Range(0, entryWidth)
                .OrderBy(index => clauses[0].Patterns[index] is Pattern.Variable parameter && parameter.Name == returnedMap.Source)
                .ToArray();
            bool reverseEntryArguments = caughtApply is not null || foldedEntryCase is not null || terminalAtomCase is not null
                || recursiveClosure is null && clauses.Count == 1 && HasUnconditionalParameters(clauses[0])
                    && (clauses[0].Body is Expr.Sequence { Items: [var firstDynamicItem, ..] } ? firstDynamicItem : clauses[0].Body)
                        is Expr.Call { DynamicRemote: true } dynamicCall
                    && ReadForwardedDynamicModule(dynamicCall, name => clauses[0].Patterns.OfType<Pattern.Variable>()
                        .Any(parameter => parameter.Name == name)) is not null;
            for (int offset = 0; offset < arguments.Length; offset++)
            {
                int index = slotOrder?[offset] ?? (reverseEntryArguments ? arguments.Length - 1 - offset : offset);
                bool needed = directConsHead is not null
                    ? index != sharedConsInput && (directUses is null
                        || directUses.Contains(((Pattern.Variable)clauses[0].Patterns[index]).Name))
                    : neededAcrossClauses?[index] ?? (usedParameters is null
                        || usedParameters.Contains(((Pattern.Variable)clauses[0].Patterns[index]).Name));
                arguments[index] = needed ? Slot() : -1;
            }

            int sharedHead = headRegister >= 0 && directConsHead is null ? Slot() : -1;
            int sharedTail = tailRegister >= 0 && (directUses is null
                || directUses.Contains(((Pattern.Variable)((Pattern.List)clauses[0].Patterns[sharedConsInput]).Tail!).Name))
                ? Slot() : -1;
            List<(int Field, string Name, int Slot)> directFields = [];
            if (directConsHead is not null)
            {
                // These slots are written from the checked tuple before the body can allocate or call.
                for (int field = 1; field < directConsHead.Items.Count; field++)
                {
                    var member = (Pattern.Variable)directConsHead.Items[field];
                    if (member.Name != VariableScopeNames.Wildcard && (directUses is null || directUses.Contains(member.Name)))
                    {
                        directFields.Add((field, member.Name, Slot()));
                    }
                }
            }

            if (entryBindings == 0)
            {
                // The entry try writes its token before evaluating any protected operands.
                bool initializesTryToken = caughtApply is not null
                    || recursiveClosure is null && clauses.Count == 1 && clauses[0].Guard is null
                        && HasUnconditionalParameters(clauses[0]) && clauses[0].Body is Expr.Try { After: null };
                int initialized = nextSlot - argumentBase + (initializesTryToken ? 1 : 0);
                if (plannedReversedFrame)
                {
                    EmitFrameInitialization(0, frameSize - initialized);
                }
                else
                {
                    EmitFrameInitialization(initialized, frameSize);
                }
            }
            if (sharedHead >= 0)
            {
                owner.MoveRegister(
                    XRegisterTag,
                    headRegister,
                    YRegisterTag,
                    sharedHead
                );
            }

            if (sharedTail >= 0)
            {
                owner.MoveRegister(
                    XRegisterTag,
                    tailRegister,
                    YRegisterTag,
                    sharedTail
                );
            }

            for (int offset = 0; offset < arguments.Length; offset++)
            {
                int index = slotOrder?[offset] ?? (reverseEntryArguments ? arguments.Length - 1 - offset : offset);
                if (arguments[index] >= 0)
                {
                    owner.MoveRegister(
                        XRegisterTag,
                        index,
                        YRegisterTag,
                        arguments[index]
                    );
                }
            }

            PrepareClosureSelf(arguments, functionInfo + 1);
            if (entryPatterns is not null && entryGuard is null && HasUnconditionalParameters(clauses[0]))
            {
                // Every rejection edge targets function_info before allocation.
                hasFailureEpilogue = false;
            }
            var listFailures = new List<(int Label, int? Slot, Expr.Match Match)>();
            var tupleMatchFailures = new List<(int Label, BeamSourceLocation Location)>();
            var checkedStringFailures = new List<(int Label, BeamSourceLocation Location)>();
            int framedClauses = tupleFallback is null ? clauses.Count : 1;
            bool partition = recursiveClosure is null && !owner.ModuleOptimizationDisabled
                && owner.receiveScratchRegisters is null && listFallback is null && tupleFallback is null
                && sharedConsInput < 0 && sharedEntryTests is not null && sharedEntryTests.All(test => !test.Shape);
            foreach (var (clauseIndex, failure, inputs, markFailure) in EntryMatches(
                clauses,
                arguments,
                framedClauses,
                hasFailureEpilogue,
                partition
            ))
            {
                Clause clause = clauses[clauseIndex];
                variables = new(StringComparer.Ordinal);
                checkedRecordBindings.Clear();
                if (inputs is null)
                {
                    EmitPrecheckedPatterns(clause, failure);
                }
                else
                {
                    foreach (var input in inputs)
                    {
                        if (input.Slot >= 0)
                        {
                            Pattern(
                                input.Pattern,
                                input.Slot,
                                failure,
                                entryPatternScratch: true
                            );
                            RememberCheckedRecord(input.Pattern);
                        }
                    }
                }

                if (selfSlot >= 0 && recursiveClosure?.SelfName is { } self)
                {
                    variables.TryAdd(self, selfSlot);
                }
                Expr? emittedGuard = entryPatterns is null ? clause.Guard : entryGuard;
                // Keep equality edges available to optimize the entry projections before final selection.
                Guard(emittedGuard, failure, formAtomSelection: false);
                RememberRecordGuard(emittedGuard);
                guardedBinaryMatches = ReadGuardedBinaryMatches(clause.Body, clause.Guard);
                Expr body = clause.Body;
                if (entryBindings != 0 && body is Expr.Sequence entrySequence)
                {
                    foreach (Expr.Match match in entrySequence.Items.Take(entryBindings).Cast<Expr.Match>())
                    {
                        string binding = ((Pattern.Variable)match.Pattern).Name;
                        bool survives = entrySurvivors is null || entrySurvivors.Contains(binding);
                        int destinationTag = survives ? YRegisterTag : XRegisterTag;
                        int destination = survives ? Slot() : nextEntryRegister++;
                        if (AttributeLiteral.TryNormalizeConstant(match.Value, out Term constant))
                        {
                            owner.EmitConstant(constant, destination, destinationTag);
                        }
                        else
                        {
                            var call = (Expr.Call)match.Value;
                            if (call.Arguments is [var key])
                            {
                                owner.Op(BifOne, LabelTag, 0);
                                owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, call.Function, 1));
                                if (key is Expr.Variable variable && entryRegisters.TryGetValue(variable.Name, out int register))
                                {
                                    owner.Operand(XRegisterTag, register);
                                }
                                else
                                {
                                    GuardOperand(key, key is Expr.Variable saved ? variables[saved.Name] : null);
                                }
                            }
                            else
                            {
                                owner.Op(BifZero, BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, call.Function, 0));
                            }

                            owner.Operand(destinationTag, destination);
                        }

                        if (survives)
                        {
                            variables.Add(binding, destination);
                        }
                        else
                        {
                            entryRegisters.Add(binding, destination);
                        }
                    }

                    EmitFrameInitialization(nextSlot - argumentBase, frameSize);
                    body = new Expr.Sequence(entrySequence.Items.Skip(entryBindings).ToArray());
                }

                if (entryCallCase is null && body is Expr.Sequence
                    {
                        Items: [Expr.Match { Pattern: global::Erlang.Pattern.Variable reference, Value: Expr.Call producer }, .., Expr.Receive]
                    } sequenceWithReceive
                    && TryEmitFreshReferenceReceive(
                        producer,
                        reference,
                        new Expr.Sequence(sequenceWithReceive.Items.Skip(1).ToArray()),
                        clause.Patterns
                    ))
                {
                    if (markFailure && failure != 0)
                    {
                        Mark(failure);
                    }

                    continue;
                }

                if (entryCallCase is not null)
                {
                    if (entryCaseArguments is { } constructedArguments)
                    {
                        EmitCallArgumentConstructions(constructedArguments, -1, heapChecked: true);
                    }

                    if (entryCasePrefix is { } prefix)
                    {
                        EmitEntryCall(prefix);
                        EmitEntryCall(firstCall!, CallLocation(prefix.Call, location));
                    }
                    else
                    {
                        EmitEntryCall(firstCall!);
                    }

                    if (entryCaseArithmetic is { } arithmetic)
                    {
                        EmitEntryCaseArithmetic(arithmetic, firstCall!.Call);
                    }

                    if (body is Expr.Sequence sequence)
                    {
                        EmitWithContinuation(
                            sequence.Items[0],
                            sequence.Items.Skip(1),
                            null,
                            returnValue: false,
                            reuseCallSlots: true,
                            caseInputPrepared: true
                        );
                        if (EmitDecoderSequence(
                            sequence,
                            listFailures,
                            start: 1,
                            reuseCallSlots: true
                        ) is int sequenceFrame)
                        {
                            owner.EmitFrameReturn(sequenceFrame);
                        }
                    }
                    else if (!(foldedEntryCase is null && entryCaseArithmetic is null
                            && TryEmitTerminalSingletonListCase(entryCallCase, inputPrepared: true))
                        && (foldedEntryCase is not null
                            || !(entryCaseArithmetic is null && TryEmitTerminalIdentityCase(entryCallCase, firstCall!.Call))
                                && !TryEmitTerminalTaggedCase(entryCallCase))
                        && (terminalAtomCase is null || !TryCaseSelection(
                            terminalAtomCase,
                            input: null,
                            returnResult: true,
                            reuseBranchSlots: true,
                            branchContinuation: null,
                            deferredBooleanFailures: null,
                            reservedBooleanLabels: null,
                            preparedInput: true,
                            terminalAtomTails: true
                        )))
                    {
                        bool completedCase = EmitCase(
                            foldedEntryCase ?? entryCallCase,
                            null,
                            inputPrepared: true,
                            reuseBranchSlots: true,
                            returnResult: foldedEntryCase is not null,
                            tailFallback: foldedEntryCase is not null,
                            preparedProperList: foldedEntryCase is null && entryCaseArithmetic is null
                                && IsProperListProducer(firstCall!.Module, firstCall.Call.Function, firstCall.Call.Arguments.Count),
                            returningResult: foldedEntryCase is null
                        );
                        if (foldedEntryCase is null && !completedCase)
                        {
                            owner.EmitFrameReturn(frameSize);
                        }
                    }
                }
                else if (firstCall is not null && afterFirstCall is not null)
                {
                    EmitEntryCall(firstCall);
                    body = afterFirstCall;
                    if (firstTupleResult is { } tuple)
                    {
                        EmitEntryTupleBinding(
                            tuple.Match,
                            tuple.Pattern,
                            tuple.KnownShape,
                            tuple.ForwardedField,
                            CallLocation(firstCall.Call, location)
                        );
                    }

                    if (saveFirstResult)
                    {
                        if (entryWidth > function.Arity && TryEmitCapturedBooleanContinuation(
                            afterFirstCall,
                            firstResult!.Name,
                            CallLocation(firstCall.Call, location)
                        ))
                        {
                            return;
                        }

                        if (recursiveClosure is null
                            && TryEmitFirstResultTupleBinding(firstResult!, afterFirstCall) is { } remainder)
                        {
                            body = remainder;
                        }
                        else
                        {
                            variables.Add(firstResult!.Name, Save());
                        }
                    }
                    if (forwardedCall is not null)
                    {
                        if (EmitForwardedCall(forwardedCall, CallLocation(firstCall.Call, location), returnedMap))
                        {
                            return;
                        }

                        body = forwardedCall.Continuation!;
                    }
                }

                // A clause body runs only after its patterns and guard have succeeded.
                if (entryCallCase is null && body is Expr.Receive receive
                    && (receive.Clauses.Count > 0 || ReadHibernateCall(receive.After) is not null))
                {
                    EmitReceive(receive, terminal: true);
                }
                else if (entryCallCase is null && !TryEmitDiscardedDynamicReturn(body)
                    && !(recursiveClosure is null && firstCall is null && entryBindings == 0
                        && TryEmitFramedTupleMatchTail(body, tupleMatchFailures))
                    && !(recursiveClosure is null && firstCall is null && body is Expr.Sequence checkedString
                        && TryEmitCheckedPairStringCase(checkedString, checkedStringFailures))
                    && !TailLocal(body, reuseCallSlots: true, directFunctionReturn: true))
                {
                    int? returnFrame = frameSize;
                    if (clauses.Count == 1 && clause.Guard is null && HasUnconditionalParameters(clause)
                        && body is Expr.Sequence sequence)
                    {
                        returnFrame = EmitDecoderSequence(sequence, listFailures, reuseCallSlots: true);
                    }
                    else if (caughtApply is not null)
                    {
                        EmitEntryCaughtApply(caughtApply);

                        return;
                    }
                    else if (TryEmitComparisonEffect(body) || TryEmitTerminalSingletonListCase(body) || TryEmitTerminalNegatedBooleanCase(body))
                    {
                        returnFrame = null;
                    }
                    else if (EmitReturnExpression(body, reuseCallSlots: true, terminalCase: true) && body is Expr.Case)
                    {
                        returnFrame = null;
                    }
                    if (returnFrame is int remainingFrame)
                    {
                        owner.EmitFrameReturn(remainingFrame);
                    }
                }
                if (markFailure && failure != 0)
                {
                    Mark(failure);
                }
            }

            void EmitPrecheckedPatterns(Clause clause, int failure)
            {
                for (int index = 0; index < arguments.Length; index++)
                {
                    if (index == sharedConsInput && directConsHead is not null)
                    {
                        foreach (var (field, name, slot) in directFields)
                        {
                            owner.Op(GetTupleElement, XRegisterTag, headRegister);
                            owner.Operand(BeamWire.UnsignedTag, field);
                            owner.Operand(YRegisterTag, slot);
                            variables.Add(name, slot);
                        }

                        if (sharedTail >= 0)
                        {
                            Pattern(((Pattern.List)clause.Patterns[index]).Tail!, sharedTail, failure);
                        }
                        continue;
                    }

                    if (arguments[index] < 0)
                    {
                        continue;
                    }

                    Pattern pattern = clause.Patterns[index];
                    if (index == sharedConsInput && pattern is Pattern.List { Items: [var head], Tail: { } tail })
                    {
                        Pattern(
                            head,
                            sharedHead,
                            failure,
                            checkedConsHead ? EntryShape(head) : null
                        );
                        Pattern(tail, sharedTail, failure);
                        continue;
                    }

                    Pattern? checkedShape = sharedEntryTests?[index].Shape == true ? EntryShape(pattern) : entryPatterns?[index];
                    Pattern(
                        pattern,
                        arguments[index],
                        failure,
                        checkedShape,
                        sharedEntryTests?[index].Tag ?? true,
                        sharedEntryTests?[index].Arity ?? true,
                        entryPatternScratch: recursiveClosure is null,
                        checkedTupleLiterals: entryTupleLiterals?[index]
                    );
                    RememberCheckedRecord(pattern);
                }
            }

            checkedRecordBindings.Clear();
            guardedBinaryMatches.Clear();
            if (!hasFailureEpilogue)
            {
                if (tupleFallback is { } fallback)
                {
                    Mark(tupleFallbackLabel);
                    owner.EmitConstant(fallback.Value, 0);
                    owner.instructions.WriteByte(Return);
                }

                if (capturedEntryFailure != 0)
                {
                    Mark(capturedEntryFailure);
                    EmitClosureFailureCall(function.Arity - recursiveClosure!.CaptureCount);
                }

                EmitDecoderFailures(listFailures);
                EmitRegisterTupleMatchFailures(tupleMatchFailures);
                EmitRegisterTupleMatchFailures(checkedStringFailures);

                return;
            }

            int failureArity = recursiveClosure is { GuardFailure: not null } guarded
                ? guarded.Arity - guarded.CaptureCount
                : arguments.Length;
            for (int index = 0; index < failureArity; index++)
            {
                Load(arguments[index], index);
            }
            if (recursiveClosure?.GuardFailure is not null)
            {
                EmitClosureFailureCall(failureArity, framed: true);
            }
            else
            {
                owner.Op(Deallocate, BeamWire.UnsignedTag, frameSize);
                JumpTo(functionInfo);
            }
            EmitDecoderFailures(listFailures);
            EmitRegisterTupleMatchFailures(tupleMatchFailures);

            if (listFallback is { } empty)
            {
                EmitEmptyListReturn(empty, listFallbackLabel, functionInfo);
            }

            EmitRegisterTupleMatchFailures(checkedStringFailures);
        }

        private int CountSafeEntryBindings(Clause clause)
        {
            if (clause.Body is not Expr.Sequence sequence)
            {
                return 0;
            }

            var bound = clause.Patterns.Cast<Pattern.Variable>().Select(parameter => parameter.Name)
                .ToHashSet(StringComparer.Ordinal);
            int count = 0;
            foreach (Expr expression in sequence.Items.Take(sequence.Items.Count - 1))
            {
                if (expression is not Expr.Match { Pattern: Pattern.Variable { Name: not VariableScopeNames.Wildcard } variable } match
                    || bound.Contains(variable.Name))
                {
                    break;
                }

                if (!AttributeLiteral.TryNormalizeConstant(match.Value, out _)
                    && !(match.Value is Expr.Call { DynamicRemote: false, Module: null or ErlangModuleNames.Module } call
                        && owner.ResolvesErlangBif(call)
                        && (call is { Function: AutoImportNames.Self or AutoImportNames.Node, Arguments: [] }
                            || call is { Function: AutoImportNames.Get, Arguments: [var key] }
                            && (AttributeLiteral.TryNormalizeConstant(key, out _)
                                || key is Expr.Variable input && bound.Contains(input.Name)))))
                {
                    break;
                }

                bound.Add(variable.Name);
                count++;
            }

            return count;
        }

        private static (int Argument, Pattern.Tuple Pattern, Term Value)? ReadEntryTupleFallback(
            IReadOnlyList<Clause> clauses, (bool Shape, bool Arity, bool Tag)[] sharedTests)
        {
            if (clauses is not [{ Guard: null } first, { Guard: null, Body: Expr.Literal result } second])
            {
                return null;
            }

            int argument = -1;
            Pattern.Tuple? tuple = null;
            for (int index = 0; index < first.Patterns.Count; index++)
            {
                if (sharedTests[index].Shape && first.Patterns[index] is Pattern.Literal { Value: Atom or Integer })
                {
                    continue;
                }

                if (second.Patterns[index] is not Pattern.Variable { Name: VariableScopeNames.Wildcard })
                {
                    return null;
                }

                if (argument < 0 && first.Patterns[index] is Pattern.Tuple candidate
                    && candidate.Items.Skip(HasTupleTag(candidate, out _) ? 1 : 0).All(item => item is Pattern.Variable))
                {
                    argument = index;
                    tuple = candidate;
                }
                else if (first.Patterns[index] is not Pattern.Variable { })
                {
                    return null;
                }
            }

            var bindings = first.Patterns.SelectMany(Semantics.Variables).ToArray();

            return tuple is not null && bindings.Distinct(StringComparer.Ordinal).Count() == bindings.Length
                ? (argument, tuple, result.Value) : null;
        }

        private static bool[]? ReadNeededEntryArguments(IReadOnlyList<Clause> clauses)
        {
            var needed = new bool[clauses[0].Patterns.Count];
            foreach (Clause clause in clauses)
            {
                var counts = clause.Patterns.SelectMany(Semantics.Variables)
                    .GroupBy(name => name, StringComparer.Ordinal)
                    .ToDictionary(group => group.Key, group => group.Count(), StringComparer.Ordinal);
                HashSet<string> referenced;
                try
                {
                    referenced = ClosureCaptures.ReadEntryReferences(clause, counts.Keys);
                }
                catch (NotSupportedException)
                {
                    return null;
                }

                for (int index = 0; index < needed.Length; index++)
                {
                    if (clause.Patterns[index] is not Pattern.Variable variable)
                    {
                        needed[index] = true;
                    }
                    else if (variable.Name != VariableScopeNames.Wildcard
                        && (counts.GetValueOrDefault(variable.Name) > 1 || referenced.Contains(variable.Name)))
                    {
                        needed[index] = true;
                    }
                }
            }

            return needed;
        }

        private static HashSet<string>? ReadUsedEntryParameters(Clause clause)
        {
            var parameters = clause.Patterns.Cast<Pattern.Variable>()
                .Where(parameter => parameter.Name != VariableScopeNames.Wildcard)
                .ToDictionary(parameter => parameter.Name, _ => (Term)Nil.Value, StringComparer.Ordinal);
            try
            {
                var body = new Expr.Fun([new Clause([], null, clause.Body)]);

                return ClosureCaptures.Capture(body, parameters).Keys.ToHashSet(StringComparer.Ordinal);
            }
            catch (NotSupportedException)
            {
                return null;
            }
        }

        private bool TryEmitRegisterListClause(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null,
                    Patterns: [Pattern.List { Items.Count: >= 2, Tail: null } list],
                    Body: var body
                }] || list.Items.Count > FirstReservedXRegister - 2
                || list.Items.Any(item => item is not Erlang.Pattern.Variable))
            {
                return false;
            }

            var parameters = list.Items.Cast<Pattern.Variable>().ToArray();
            var named = parameters.Where(parameter => parameter.Name != VariableScopeNames.Wildcard).ToArray();
            if (!DistinctBindings(named))
            {
                return false;
            }

            var binaryTail = ReadRegisterListBinaryTail(body, parameters);
            var sequence = body as Expr.Sequence;
            if (binaryTail is null && sequence is null)
            {
                return false;
            }

            var referenced = ReadUsedEntryParameters(new Clause(named, null, body));
            var extracted = new List<(Pattern.Variable Variable, int Register)>();
            int failure = owner.nextLabel - 2;
            int nextRegister = 1;
            int source = 0;
            foreach (var parameter in parameters)
            {
                owner.EmitNonemptyList(source, failure);
                bool needsHead = parameter.Name != VariableScopeNames.Wildcard
                    && (referenced is null || referenced.Contains(parameter.Name));
                int destination = needsHead ? nextRegister++ : -1;
                int tail = source == 0 ? nextRegister++ : source;
                if (needsHead)
                {
                    owner.EmitListParts(
                        source,
                        XRegisterTag,
                        destination,
                        XRegisterTag,
                        tail
                    );
                    extracted.Add((parameter, destination));
                }
                else
                {
                    owner.Op(GetTail, XRegisterTag, source);
                    owner.Operand(XRegisterTag, tail);
                }

                source = tail;
            }

            owner.EmitNilTest(XRegisterTag, source, failure);

            var incoming = extracted.ToDictionary(binding => binding.Variable.Name, binding => binding.Register, StringComparer.Ordinal);
            if (binaryTail is { } tailPlan)
            {
                EmitRegisterListBinaryTail(tailPlan, incoming, nextRegister);

                return true;
            }

            if (TryEmitListEntryBifTuple(sequence!, incoming))
            {
                return true;
            }

            decoderSlotCount = frameSize;
            foreach (var (parameter, _) in extracted)
            {
                variables.Add(parameter.Name, Slot());
            }

            owner.Op(Allocate, BeamWire.UnsignedTag, frameSize);
            owner.Operand(BeamWire.UnsignedTag, nextRegister);
            int uninitialized = frameSize - extracted.Count;
            if (uninitialized > 0)
            {
                owner.instructions.WriteByte(InitYRegisters);
                owner.instructions.WriteByte(ExtendedListOperand);
                owner.Operand(BeamWire.UnsignedTag, uninitialized);
                for (int index = 0; index < uninitialized; index++)
                {
                    owner.Operand(YRegisterTag, index);
                }
            }

            for (int index = extracted.Count - 1; index >= 0; index--)
            {
                var (parameter, register) = extracted[index];
                owner.MoveRegister(
                    XRegisterTag,
                    register,
                    YRegisterTag,
                    variables[parameter.Name]
                );
            }

            if (!TryEmitLinearBindings(sequence!, incoming))
            {
                Expression(body);
            }
            owner.EmitFrameReturn(frameSize);

            return true;
        }

        private sealed record OptionalDecode(
            Integer Tag,
            Atom Absent,
            DecodeCall Call,
            IntegerCase? Enumeration = null,
            IReadOnlyList<TaggedOptionalChoice>? Choices = null,
            ForwardedChoiceMeasurement? Measurement = null
        );
        private sealed record DecodeCall(
            Expr.Call Decode,
            Expr.Call? Convert,
            Term Tags,
            int Entry,
            string? Module = null,
            Term? Names = null
        );

        private bool TryEmitOptionalDecode(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.Variable first, Pattern.Variable second],
                    Body: Expr.Sequence
                    {
                        Items: [
                    Expr.Match
                        {
                            Pattern: Pattern.Variable input, Value: Expr.Call
                            { Module: null, DynamicRemote: false, Arguments: [Expr.Variable left, Expr.Variable right] } read
                        },
                    .., var ignoredTail,
                    Expr.Match
                        {
                            Pattern: Pattern.Variable result, Value: Expr.Tuple
                            { Items: [Expr.Literal { Value: Atom record }, ..] } tuple
                        },
                    Expr.Variable returned
                ]
                    } sequence
                }]
                || !DistinctBindings(
                    first,
                    second,
                    input,
                    result
                )
                || left.Name != first.Name || right.Name != second.Name || returned.Name != result.Name
                || tuple.Items.Count < 2 || sequence.Items.Count < tuple.Items.Count + 3 || sequence.Items.Count > tuple.Items.Count + 4
                || !entries.TryGetValue((read.Function, 2), out int reader))
            {
                return false;
            }

            var bound = new HashSet<string>(StringComparer.Ordinal) { first.Name, second.Name, input.Name, result.Name };
            var fields = new List<OptionalDecode>();
            bool hasRequired = sequence.Items.Count == tuple.Items.Count + 4;
            bool leadingRequired = hasRequired && tuple.Items.Count == 4
                && sequence.Items[1] is Expr.Match { Pattern: Pattern.List { } };
            int requiredIndex = leadingRequired ? 1 : tuple.Items.Count - 2;
            DecodeCall? required = null;
            Expr.Match? requiredMatch = null;
            int offset = 0;
            string current = input.Name;
            for (int index = 1; index < tuple.Items.Count; index++)
            {
                if (hasRequired && index == requiredIndex)
                {
                    if (sequence.Items[index] is not Expr.Match
                        {
                            Pattern: Pattern.List { Items: [Pattern.Variable head], Tail: Pattern.Variable rest },
                            Value: Expr.Variable list
                        } match
                        || sequence.Items[index + 1] is not Expr.Match { Pattern: Pattern.Variable value, Value: var body }
                        || list.Name != current || tuple.Items[index] is not Expr.Variable returnedValue
                        || returnedValue.Name != value.Name || !DistinctBindings(head, rest, value)
                        || !bound.Add(head.Name) || !bound.Add(rest.Name) || !bound.Add(value.Name)
                        || ReadDecodeCall(body, head.Name) is not { } decoder)
                    {
                        return false;
                    }

                    required = decoder;
                    requiredMatch = match;
                    current = rest.Name;
                    offset = 1;
                    continue;
                }

                if (sequence.Items[index + offset] is not Expr.Match
                    { Pattern: Pattern.Tuple { Items: [Pattern.Variable field, Pattern.Variable tail] }, Value: Expr.Case decision }
                    || tuple.Items[index] is not Expr.Variable member || member.Name != field.Name
                    || !DistinctBindings(field, tail) || !bound.Add(field.Name) || !bound.Add(tail.Name)
                    || ReadOptionalDecode(decision, current, bound) is not { } optional)
                {
                    return false;
                }

                fields.Add(optional);
                current = tail.Name;
            }

            if (hasRequired != (required is not null) || !IsIgnoredListTail(ignoredTail, current))
            {
                return false;
            }

            int count = tuple.Items.Count - 1;
            int slots = count == 1 ? 0 : count;
            int failure = hasRequired ? owner.nextLabel + fields.Count * 2 : 0;
            EmitGeneralFrame(2, slots: slots);
            owner.EmitCallLine(read, location);
            owner.EmitFieldCall(2, reader);
            var previous = CallLocation(read, location);
            if (leadingRequired && required is { } leadingCall)
            {
                EmitRequiredDecode(
                    leadingCall,
                    failure,
                    tailSlot: 2,
                    resultSlot: 1,
                    previous
                );
            }

            for (int index = 0; index < fields.Count; index++)
            {
                bool last = index == fields.Count - 1;
                if (last && !leadingRequired && required is { } requiredCall)
                {
                    EmitRequiredDecode(
                        requiredCall,
                        failure,
                        tailSlot: 1,
                        resultSlot: 0,
                        previous
                    );
                }

                int slot = last ? 0 : count - index - 1;
                EmitOptionalDecode(
                    fields[index],
                    slot,
                    leadingRequired ? 0 : slot - 1,
                    index == 0 && !leadingRequired,
                    index == fields.Count - 2,
                    last && hasRequired && !leadingRequired ? 1 : null,
                    previous
                );
            }

            owner.Op(TestHeap, BeamWire.UnsignedTag, tuple.Items.Count + 1);
            owner.Operand(BeamWire.UnsignedTag, 1);
            owner.Op(PutTuple, XRegisterTag, 0);
            owner.instructions.WriteByte(ExtendedListOperand);
            owner.Operand(BeamWire.UnsignedTag, tuple.Items.Count);
            owner.LiteralOperand(record);
            for (int index = slots - 1; index > 0; index--)
            {
                int resultSlot = leadingRequired ? slots - index : hasRequired && index == 1 ? 0 : index;
                owner.Operand(YRegisterTag, resultSlot);
            }
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(slots);
            if (requiredMatch is { } matchFailure)
            {
                Mark(Label());
                var failureLocation = location;
                owner.EmitArithmeticLine(matchFailure.SourceLine, ref failureLocation);
                owner.Op(BadMatch, XRegisterTag, 0);
            }

            return true;
        }

        private OptionalDecode? ReadOptionalDecode(
            Expr.Case decision,
            string current,
            HashSet<string> bound,
            bool allowEnumeration = false,
            bool allowRemote = false,
            bool allowNamedOptions = false,
            bool allowMeasurement = false
        )
        {
            if (decision is not
                {
                    Value: Expr.Variable selector, Clauses: [
                    {
                        Guard: null, Patterns: [Pattern.List
                        {
                            Items: [Pattern.Tuple
                            { Items: [Pattern.Literal { Value: Integer tag }, Pattern.Variable bytes] }],
                            Tail: Pattern.Variable rest
                        }],
                        Body: Expr.Tuple { Items: [var body, Expr.Variable remaining] }
                    },
                    {
                        Guard: null, Patterns: [Pattern.Variable { Name: VariableScopeNames.Wildcard }],
                        Body: Expr.Tuple { Items: [Expr.Literal { Value: Atom absent }, Expr.Variable unchanged] }
                    }]
                }
                || selector.Name != current || unchanged.Name != current
                || !DistinctBindings(bytes, rest) || !bound.Add(bytes.Name) || !bound.Add(rest.Name)
                || remaining.Name != rest.Name)
            {
                return null;
            }

            var enumeration = allowEnumeration ? ReadIntegerCase(body, name => !bound.Contains(name)) : null;
            var call = ReadDecodeCall(enumeration?.Decode ?? body, bytes.Name, allowRemote);
            if (call is null && allowNamedOptions && body is Expr.Call
                { Module: null, DynamicRemote: false, Arguments: [Expr.Variable value, var names, var options] } reader
                && value.Name == bytes.Name && entries.TryGetValue((reader.Function, 3), out int entry)
                && AttributeLiteral.TryNormalizeConstant(names, out Term table) && IsClosedNamedNumberList(table)
                && AttributeLiteral.TryNormalizeConstant(options, out Term tags))
            {
                call = new(
                    reader,
                    null,
                    tags,
                    entry,
                    Names: table
                );
            }

            ForwardedChoiceMeasurement? measurement = null;
            if (call is null && allowMeasurement && body is Expr.Block
                {
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match { Pattern: Pattern.Variable decoded },
                            Expr.Match { Pattern: Pattern.Variable measured }, _
                        ]
                    }
                }
                && DistinctBindings(decoded, measured) && !bound.Contains(decoded.Name) && !bound.Contains(measured.Name)
                && ReadForwardedChoiceMeasurement(body, bytes.Name, rest.Name) is
                { Measure.Function: AutoImportNames.ByteSize, Convert: not null } sized)
            {
                bound.Add(decoded.Name);
                bound.Add(measured.Name);
                measurement = sized;
                call = sized.Decoder;
            }

            return call is null ? null : new(
                tag,
                absent,
                call,
                enumeration,
                Measurement: measurement
            );
        }

        private DecodeCall? ReadDecodeCall(Expr body, string payload, bool allowRemote = false)
        {
            if (body is Expr.Block block)
            {
                body = block.Body;
            }
            var convert = ReadMappingConversion(body);
            if (convert is { Module: null } && entries.ContainsKey((convert.Function, 1)))
            {
                return null;
            }

            var candidate = convert is null ? body : convert.Arguments[0];
            if (candidate is not Expr.Call
                {
                    DynamicRemote: false, Arguments: [Expr.Variable bytes, var tags]
                } decode
                || bytes.Name != payload || !AttributeLiteral.TryNormalizeConstant(tags, out Term decoderTags))
            {
                return null;
            }

            int entry = 0;
            string? module = null;
            if (decode.Module is null && entries.TryGetValue((decode.Function, 2), out entry))
            {
                return new(
                    decode,
                    convert,
                    decoderTags,
                    entry
                );
            }

            return allowRemote && TryResolveOrdinaryCallTarget(decode, out module)
                && module is not (null or ErlangModuleNames.Module)
                ? new(
                    decode,
                    convert,
                    decoderTags,
                    0,
                    module
                )
                : null;
        }

        private void EmitDecodeCall(DecodeCall call, BeamSourceLocation previous)
        {
            owner.EmitConstant(call.Tags, 1);
            EmitDecodeInvocation(call, previous);
        }

        private void EmitDecodeOptions(DecodeCall call)
        {
            if (call.Names is { } names)
            {
                owner.EmitConstant(call.Tags, 2);
                owner.EmitConstant(names, 1);
            }
            else
            {
                owner.EmitConstant(call.Tags, 1);
            }
        }

        private void EmitDecodeInvocation(DecodeCall call, BeamSourceLocation previous)
        {
            owner.EmitCallLine(call.Decode, previous);
            if (call.Module is null)
            {
                owner.EmitFieldCall(call.Names is null ? 2 : 3, call.Entry);
            }
            else
            {
                Call(call.Module, call.Decode.Function, 2);
            }

            if (call.Convert is { } convert)
            {
                owner.EmitCallLine(convert, CallLocation(call.Decode, previous));
                Call(convert.Module, convert.Function, 1);
            }
        }

        private void EmitRequiredDecode(
            DecodeCall call,
            int failure,
            int tailSlot,
            int resultSlot,
            BeamSourceLocation previous
        )
        {
            owner.EmitNonemptyList(0, failure);
            owner.EmitListParts(
                0,
                XRegisterTag,
                0,
                YRegisterTag,
                tailSlot
            );
            EmitDecodeCall(call, previous);
            owner.MoveRegister(
                XRegisterTag,
                0,
                YRegisterTag,
                resultSlot
            );
        }

        private void EmitOptionalDecode(
            OptionalDecode field,
            int slot,
            int tailSlot,
            bool first,
            bool forwardInX,
            int? finalTailSlot,
            BeamSourceLocation previous
        )
        {
            int missing = Label();
            int done = Label();
            bool last = slot == 0;
            int sourceTag = (first || last) && finalTailSlot is null ? XRegisterTag : YRegisterTag;
            int source = sourceTag == XRegisterTag ? 0 : finalTailSlot ?? slot;
            if (first && !last)
            {
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    YRegisterTag,
                    slot
                );
            }

            owner.Op(IsNonemptyList, LabelTag, missing);
            owner.Operand(sourceTag, source);
            owner.Op(last ? GetHead : GetList, sourceTag, source);
            owner.Operand(XRegisterTag, 0);
            if (!last)
            {
                owner.Operand(YRegisterTag, tailSlot);
            }
            owner.EmitTupleCheck(0, 2, missing);
            owner.EmitTupleElement(0, 1);
            owner.Op(ExactEqualTest, LabelTag, missing);
            owner.Operand(XRegisterTag, 1);
            owner.LiteralOperand(field.Tag);
            owner.EmitTupleElement(1, 0);
            owner.EmitConstant(field.Call.Tags, 1);
            if (!last || finalTailSlot.HasValue)
            {
                owner.instructions.WriteByte(InitYRegisters);
                owner.instructions.WriteByte(ExtendedListOperand);
                owner.Operand(BeamWire.UnsignedTag, 1);
                owner.Operand(YRegisterTag, finalTailSlot ?? slot);
            }

            EmitDecodeInvocation(field.Call, previous);
            if (!last)
            {
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    YRegisterTag,
                    slot
                );
                if (forwardInX)
                {
                    Load(tailSlot, 0);
                }
            }
            JumpTo(done);

            Mark(missing);
            if (!last)
            {
                owner.MoveRegister(
                    YRegisterTag,
                    slot,
                    forwardInX ? XRegisterTag : YRegisterTag,
                    forwardInX ? 0 : tailSlot
                );
            }
            owner.EmitConstant(field.Absent, last ? 0 : slot, last ? XRegisterTag : YRegisterTag);
            Mark(done);
        }

        private bool TryEmitSingletonListForwarding(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.List { Items: [Pattern.Variable head], Tail: null }],
                    Body: Expr.Call { Module: null, DynamicRemote: false, Arguments: [Expr.Variable item] } recur
                },
                { Guard: Expr.Call guard } identity,
                {
                    Guard: null, Patterns: [Pattern.Variable fallback],
                    Body: Expr.Call { Module: not null, DynamicRemote: false, Arguments: [Expr.Variable value] } finish
                }]
                || !DistinctBindings(head) || !DistinctBindings(fallback)
                || item.Name != head.Name || value.Name != fallback.Name
                || recur.Function != function.Name || !entries.TryGetValue((function.Name, 1), out int entry)
                || ReadIdentityGuard(identity) is not byte test
                || guard.Module is null && entries.ContainsKey((guard.Function, 1)))
            {
                return false;
            }

            int checkIdentity = Label();
            int callFallback = Label();
            owner.EmitNonemptyList(0, checkIdentity);
            owner.EmitListParts(
                0,
                XRegisterTag,
                1,
                XRegisterTag,
                2
            );
            owner.EmitNilTest(XRegisterTag, 2, checkIdentity);
            owner.MoveRegister(
                XRegisterTag,
                1,
                XRegisterTag,
                0
            );
            owner.Op(TailLocalCall, BeamWire.UnsignedTag, 1);
            owner.Operand(LabelTag, entry);

            Mark(checkIdentity);
            owner.Op(test, LabelTag, callFallback);
            owner.Operand(XRegisterTag, 0);
            owner.instructions.WriteByte(Return);

            Mark(callFallback);
            owner.EmitCallLine(finish, location);
            owner.EmitTailRemote(finish.Module, finish.Function, framed: false);

            return true;
        }

        private bool HasByteOctetAccumulator(FunctionDefinition function, OctetStep step) =>
            HasOnlyLocalCalls(
                function,
                2,
                (_, call) => ReferenceEquals(call, step.Recurse)
                || AttributeLiteral.TryNormalizeConstant(call.Arguments[1], out Term constant) && constant is Nil
            );

        private bool HasOctetSign(FunctionDefinition function, OctetStep step, bool negative) =>
            HasOnlyLocalCalls(
                function,
                2,
                (caller, call) => ReferenceEquals(call, step.Recurse)
                || IsSignDispatch(caller, call, negative) && HasOnlyLocalCalls(caller, 1, IsGuardedIntegerCall)
            );

        private int ReadOctetNumberType(FunctionDefinition function, bool negative)
        {
            PairFacts sign = negative ? PairFacts.NonpositiveNumber : PairFacts.NonnegativeNumber;

            PairFacts facts = ReadJoinedNumericArgument(function, 0);
            if ((facts & sign) != 0)
            {
                return NumberTypeBits;
            }

            return !negative && (facts & PairFacts.NonnegativeIfNumeric) != 0 ? AnyTypeBits : 0;
        }

        private static bool IsSignDispatch(FunctionDefinition function, Expr.Call target, bool negative)
        {
            if (function.Clauses is not [{ Guard: null, Patterns: [Pattern.Variable input], Body: var body }]
                || input.Name == VariableScopeNames.Wildcard
                || target.Arguments[0] is not Expr.Variable passed || passed.Name != input.Name)
            {
                return false;
            }

            if (body is Expr.Sequence { Items: [Expr.Match { Pattern: Pattern.Variable binding, Value: var value }, ..] }
                && binding.Name != input.Name)
            {
                body = value;
            }

            return body is Expr.If
            {
                Clauses: [
                {
                    Guard: Expr.Binary
                    {
                        Operator: ErlangOperators.GreaterOrEqual, Left: Expr.Variable tested,
                        Right: Expr.Literal { Value: Integer zero }
                    }, Body: var positive
                },
                { Guard: Expr.Literal { Value: Atom { Name: "true" } }, Body: var negativeBranch }]
            }
                && tested.Name == input.Name && zero.Value == 0
                && ReferenceEquals(target, negative ? negativeBranch : positive);
        }

        private bool IsGuardedIntegerCall(FunctionDefinition caller, Expr.Call target) =>
            target.Arguments is [Expr.Variable value]
            && caller.Clauses.Any(clause => clause.Guard is Expr.Call
            {
                Function: "is_integer", Module: null or ErlangModuleNames.Module, DynamicRemote: false,
                Arguments: [Expr.Variable tested]
            } guard
                && (guard.Module is not null || !entries.ContainsKey(("is_integer", 1)))
                && tested.Name == value.Name
                && (ReferenceEquals(clause.Body, target)
                    || clause.Body is Expr.Call { DynamicRemote: false } outer
                        && outer.Arguments.Any(argument => ReferenceEquals(argument, target))));

        private bool HasOnlyLocalCalls(
            FunctionDefinition function, int arity, Func<FunctionDefinition, Expr.Call, bool> accepts
        ) => HasOnlyLocalCalls(
            function,
            arity,
            owner.exportedFunctions,
            localFunctions,
            accepts
        );

        internal static bool HasOnlyLocalCalls(
            FunctionDefinition function,
            int arity,
            IReadOnlySet<(string Name, int Arity)> exports,
            IReadOnlyDictionary<(string Name, int Arity), FunctionDefinition> localFunctions,
            Func<FunctionDefinition, Expr.Call, bool> accepts
        )
        {
            if (exports.Contains((function.Name, arity)))
            {
                return false;
            }

            bool seeded = false;
            foreach (var caller in localFunctions.Values)
            {
                foreach (Expr expression in LocalFunctionEntries.ClauseExpressions(caller.Clauses).SelectMany(LocalFunctionEntries.Walk))
                {
                    if (expression is Expr.FunctionReference reference && reference.Arity == arity && reference.Name == function.Name)
                    {
                        return false;
                    }
                    if (expression is not Expr.Call { Module: null, DynamicRemote: false } call
                        || call.Function != function.Name || call.Arguments.Count != arity)
                    {
                        continue;
                    }
                    if (!accepts(caller, call))
                    {
                        return false;
                    }
                    seeded = true;
                }
            }

            return seeded;
        }

        private bool HasNaturalBitPartTotal(FunctionDefinition function, BitPartCollection flow)
        {
            if (owner.exportedFunctions.Contains((function.Name, 3)))
            {
                return false;
            }

            bool hasCaller = false;
            foreach (var caller in localFunctions.Values)
            {
                var collection = ReadPartCollection(caller);
                foreach (Expr expression in LocalFunctionEntries.ClauseExpressions(caller.Clauses).SelectMany(LocalFunctionEntries.Walk))
                {
                    if (expression is Expr.FunctionReference { Arity: 3 } reference && reference.Name == function.Name)
                    {
                        return false;
                    }
                    if (expression is not Expr.Call { Module: null, DynamicRemote: false, Arguments.Count: 3 } call
                        || call.Function != function.Name || ReferenceEquals(call, flow.Recur))
                    {
                        continue;
                    }
                    if (!ReferenceEquals(call, collection?.Bits))
                    {
                        return false;
                    }
                    hasCaller = true;
                }
            }

            return hasCaller;
        }

        private bool TryEmitListDecoderEntry(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.Variable first, Pattern.Variable second],
                    Body: Expr.Sequence sequence
                }]
                || sequence.Items is not [
                    Expr.Match
                {
                    Pattern: Pattern.Variable list, Value: Expr.Call
                    { Module: null, DynamicRemote: false, Arguments: [Expr.Variable left, Expr.Variable right] } read
                }, _, _, _, ..]
                || !DistinctBindings(first, second, list) || left.Name != first.Name || right.Name != second.Name
                || !entries.ContainsKey((read.Function, 2)))
            {
                return false;
            }

            if (TryEmitBoundedSelectedPairDecoder(
                sequence.Items,
                first,
                second,
                list,
                read
            ))
            {
                return true;
            }

            var suffix = sequence.Items.Skip(1).SelectMany(LocalFunctionEntries.Walk).ToArray();
            if (UsesDecoderBinding(suffix, first.Name) || UsesDecoderBinding(suffix, second.Name))
            {
                return false;
            }

            if (TryEmitPreparedOptionalFields(
                sequence.Items,
                first,
                second,
                list,
                read
            )
                || TryEmitDefaultPrefixedSequenceDecoder(
                    sequence.Items,
                    first,
                    second,
                    list,
                    read
                )
                || TryEmitFilteredNamedSequenceDecoder(
                    sequence.Items,
                    first,
                    second,
                    list,
                    read
                )
                || TryEmitOptionalBeforeRequiredField(
                    sequence.Items,
                    first,
                    second,
                    list,
                    read
                ))
            {
                return true;
            }

            if (sequence.Items[1] is not Expr.Match
                {
                    Pattern: Pattern.List { Items: [Pattern.Variable { }], Tail: Pattern.Variable { } },
                    Value: Expr.Variable input
                }
                || input.Name != list.Name)
            {
                return false;
            }

            if (TryEmitRequiredAndSizedOptional(
                sequence.Items,
                first,
                second,
                list,
                read
            )
                || TryEmitTerminalRequiredFields(
                    sequence.Items,
                    first,
                    second,
                    list,
                    read
                )
                || TryEmitCheckedListFields(
                    sequence.Items,
                    first,
                    second,
                    list,
                    read
                )
                || TryEmitRequiredAndTrailingOptional(
                    sequence.Items,
                    first,
                    second,
                    list,
                    read
                ))
            {
                return true;
            }

            decoderSlotCount = ReadDecoderSlotCount(sequence.Items);
            int lastLabel = owner.nextLabel + plannedLabels - 3;
            if (decoderSlotCount != 0 && plannedListFailures != 0)
            {
                // The failure blocks are emitted after all inline choices, in reverse match order.
                decoderListLabel = lastLabel;
                decoderRangeLabel = lastLabel - plannedListFailures;
            }
            peakSlot = Math.Max(peakSlot, decoderSlotCount);
            EmitGeneralFrame(function.Arity);
            owner.EmitCallLine(read, location);
            Call(read.Module, read.Function, 2);
            var failures = new List<(int Label, int? Slot, Expr.Match Match)>();
            int start = 1;
            if (TryEmitListDecodeStep(
                sequence.Items,
                start,
                failures,
                out int? returnFrame,
                list.Name
            ))
            {
                start += 2;
            }
            else
            {
                variables.Add(list.Name, Save());
            }
            if ((returnFrame ?? EmitDecoderSequence(sequence, failures, start)) is int remainingFrame)
            {
                owner.EmitFrameReturn(remainingFrame);
            }
            EmitDecoderFailures(failures);
            if (decoderListLabel.HasValue)
            {
                owner.nextLabel = lastLabel + 1;
            }

            return true;
        }

        private bool TryEmitTerminalRequiredFields(
            IReadOnlyList<Expr> items,
            Pattern.Variable first,
            Pattern.Variable second,
            Pattern.Variable list,
            Expr.Call read
        )
        {
            if (items is not [_, .., var ignored,
                Expr.Match
                {
                    Pattern: Pattern.Variable result, Value: Expr.Tuple
                    { Items: [Expr.Literal { Value: Atom record }, ..] } tuple
                },
                Expr.Variable returned]
                || tuple.Items.Count is not (3 or 4) || items.Count != tuple.Items.Count * 2 + 2
                || !DistinctBindings(
                    first,
                    second,
                    list,
                    result
                ) || returned.Name != result.Name)
            {
                return false;
            }

            int slots = tuple.Items.Count - 1;
            var bound = new HashSet<string>(StringComparer.Ordinal) { first.Name, second.Name, list.Name, result.Name };
            var fields = new List<(Expr.Match Split, DecodeCall Call)>();
            var measurements = new List<ForwardedChoiceMeasurement>();
            TaggedBranchRange? range = null;
            DecodedEnum? enumeration = null;
            string current = list.Name;
            foreach (var member in tuple.Items.Skip(1))
            {
                int index = 1 + fields.Count * 2;
                if (items[index] is not Expr.Match
                    {
                        Pattern: Pattern.List { Items: [Pattern.Variable head], Tail: Pattern.Variable rest },
                        Value: Expr.Variable source
                    } split
                    || items[index + 1] is not Expr.Match { Pattern: Pattern.Variable value, Value: var body }
                    || !DistinctBindings(head, rest, value) || !bound.Add(head.Name) || !bound.Add(rest.Name)
                    || !bound.Add(value.Name) || source.Name != current
                    || member is not Expr.Variable returnedField || returnedField.Name != value.Name)
                {
                    return false;
                }

                if (slots == 2 && owner.SsaTypeInferenceEnabled && !owner.ModuleOptimizationDisabled
                    && body is Expr.Block
                    {
                        Body: Expr.Sequence
                        {
                            Items: [
                                Expr.Match { Pattern: Pattern.Variable measuredValue },
                                Expr.Match { Pattern: Pattern.Variable length }, _
                            ]
                        }
                    }
                    && ReadForwardedChoiceMeasurement(body, head.Name, rest.Name) is
                    {
                        Measure.Function: AutoImportNames.ByteSize, Convert: not null
                    } measurement)
                {
                    if (!DistinctBindings(measuredValue, length) || !bound.Add(measuredValue.Name) || !bound.Add(length.Name))
                    {
                        return false;
                    }

                    fields.Add((split, measurement.Decoder));
                    measurements.Add(measurement);
                    current = rest.Name;

                    continue;
                }

                if (index == 1 && body is Expr.Block
                    {
                        Body: Expr.Sequence
                        {
                            Items: [
                        Expr.Match { Pattern: Pattern.Variable number, Value: var input }, Expr.If test]
                        }
                    })
                {
                    if (!DistinctBindings(number) || !bound.Add(number.Name)
                        || ReadTaggedBranchRange(test, number.Name) is not { } checkedRange)
                    {
                        return false;
                    }

                    range = checkedRange;
                    body = input;
                }
                else if (index == 1 && slots == 2 && body is Expr.Case)
                {
                    if (ReadDecodedEnum(body) is not { } decoded || !bound.Add(decoded.Fallback))
                    {
                        return false;
                    }

                    enumeration = decoded;
                    body = decoded.Call;
                }
                if (ReadDecodeCall(body, head.Name) is not { } call || index == 1 && range is not null && call.Convert is not null)
                {
                    return false;
                }
                fields.Add((split, call));
                current = rest.Name;
            }
            if (measurements.Count != 0)
            {
                return measurements is [var firstMeasurement, var secondMeasurement]
                    && ignored is Expr.Case tail && ReadTableUnexpectedFields(tail, current) is { } leftover
                    && EmitBoundedRequiredFields(
                        read,
                        record,
                        fields,
                        range: null,
                        leftover,
                        (firstMeasurement, secondMeasurement)
                    );
            }

            if (slots == 2 && range is not null && fields[1].Call.Convert is null
                && ignored is Expr.Case extra && ReadTableUnexpectedFields(extra, current) is { } unexpected)
            {
                return EmitBoundedRequiredFields(
                    read,
                    record,
                    fields,
                    range,
                    unexpected
                );
            }

            if ((slots == 3 && range is null) || !IsIgnoredListTail(ignored, current))
            {
                return false;
            }

            int rangeFailure = owner.nextLabel;
            int firstFailure = rangeFailure + slots - 1 + (range is null ? 0 : 1)
                + (enumeration is null ? 0 : enumeration.Alternatives.Count + 2);
            if (range is not null)
            {
                Label();
            }

            EmitGeneralFrame(2, slots: slots);
            owner.EmitCallLine(read, location);
            Call(read.Module, read.Function, 2);
            var failures = new List<(int Label, int? Slot, Expr.Match Match)>();
            var previous = CallLocation(read, location);
            for (int index = 0; index < fields.Count; index++)
            {
                var (split, call) = fields[index];
                int? source = index == 0 ? null : index == 1 ? slots - 1 : 0;
                int sourceTag = source.HasValue ? YRegisterTag : XRegisterTag;
                int failure = firstFailure - index;
                bool last = index == slots - 1;
                failures.Add((failure, source, split));
                owner.Op(IsNonemptyList, LabelTag, failure);
                owner.Operand(sourceTag, source.GetValueOrDefault());
                owner.Op(last ? GetHead : GetList, sourceTag, source.GetValueOrDefault());
                owner.Operand(XRegisterTag, 0);
                if (!last)
                {
                    owner.Operand(YRegisterTag, index == 0 ? slots - 1 : 0);
                }
                owner.EmitConstant(call.Tags, 1);
                if (last)
                {
                    if (slots == 2)
                    {
                        owner.MoveRegister(
                            YRegisterTag,
                            0,
                            YRegisterTag,
                            1
                        );
                    }
                    owner.Op(TrimFrame, BeamWire.UnsignedTag, 1);
                    owner.Operand(BeamWire.UnsignedTag, slots - 1);
                }
                else if (source is int dead)
                {
                    owner.InitStackSlot(dead);
                }

                EmitDecodeInvocation(call, previous);
                if (!last)
                {
                    int resultSlot = index == 0 ? slots - 2 : slots - 1;
                    if (index == 0 && enumeration is not null)
                    {
                        EmitDecodedEnum(enumeration, resultSlot);
                    }
                    else
                    {
                        owner.MoveRegister(
                            XRegisterTag,
                            0,
                            YRegisterTag,
                            resultSlot
                        );
                    }
                    if (index == 0 && range is not null)
                    {
                        EmitRangeTests(call.Decode, range, rangeFailure);
                    }
                }
            }

            owner.Op(TestHeap, BeamWire.UnsignedTag, tuple.Items.Count + 1);
            owner.Operand(BeamWire.UnsignedTag, 1);
            owner.Op(PutTuple, XRegisterTag, 0);
            owner.instructions.WriteByte(ExtendedListOperand);
            owner.Operand(BeamWire.UnsignedTag, tuple.Items.Count);
            owner.LiteralOperand(record);
            for (int slot = 0; slot < slots - 1; slot++)
            {
                owner.Operand(YRegisterTag, slot);
            }
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(slots - 1);
            owner.nextLabel = firstFailure + 1;
            if (range is not null)
            {
                Mark(rangeFailure);
                var callLocation = CallLocation(fields[0].Call.Decode, previous);
                EmitRangeExit(range, CallLocation(range.Exit, callLocation), slots);
            }
            EmitDecoderFailures(failures);

            return true;
        }

        private bool TryEmitRequiredAndTrailingOptional(
            IReadOnlyList<Expr> items,
            Pattern.Variable first,
            Pattern.Variable second,
            Pattern.Variable list,
            Expr.Call read
        )
        {
            if (items is not [_, ..,
                var ignored,
                Expr.Match
                {
                    Pattern: Pattern.Variable result, Value: Expr.Tuple
                    { Items: [Expr.Literal { Value: Atom record }, ..] } tuple
                },
                Expr.Variable returned]
                || !DistinctBindings(
                    first,
                    second,
                    list,
                    result
                ) || returned.Name != result.Name)
            {
                return false;
            }

            int requiredCount = items.Count - tuple.Items.Count - 3;
            int optionalCount = tuple.Items.Count - 1 - requiredCount;
            if ((requiredCount, optionalCount) is not ((2, 1) or (3, >= 1 and <= 3)))
            {
                return false;
            }

            var bound = new HashSet<string>(StringComparer.Ordinal)
                { first.Name, second.Name, list.Name, result.Name };
            var fields = new List<(Expr.Match Split, DecodeCall Call)>();
            bool hasRange = requiredCount == 2;
            TaggedBranchRange? range = null;
            DecodedEnum? enumeration = null;
            string current = list.Name;
            foreach (var member in tuple.Items.Skip(1).Take(requiredCount))
            {
                int index = 1 + fields.Count * 2;
                if (items[index] is not Expr.Match
                    {
                        Pattern: Pattern.List { Items: [Pattern.Variable head], Tail: Pattern.Variable rest },
                        Value: Expr.Variable source
                    } split
                    || items[index + 1] is not Expr.Match { Pattern: Pattern.Variable value, Value: var body }
                    || !DistinctBindings(head, rest, value) || !bound.Add(head.Name) || !bound.Add(rest.Name)
                    || !bound.Add(value.Name) || source.Name != current
                    || member is not Expr.Variable returnedField || returnedField.Name != value.Name)
                {
                    return false;
                }

                if (hasRange && index == 1)
                {
                    if (body is not Expr.Block
                        {
                            Body: Expr.Sequence
                            {
                                Items: [
                            Expr.Match { Pattern: Pattern.Variable number, Value: var input }, Expr.If test]
                            }
                        }
                        || !DistinctBindings(number) || !bound.Add(number.Name)
                        || ReadTaggedBranchRange(test, number.Name) is not { } checkedRange)
                    {
                        return false;
                    }

                    range = checkedRange;
                    body = input;
                }
                else if (index == 1 && body is Expr.Case)
                {
                    if (ReadDecodedEnum(body) is not { } decoded || !bound.Add(decoded.Fallback))
                    {
                        return false;
                    }

                    enumeration = decoded;
                    body = decoded.Call;
                }
                if (ReadDecodeCall(body, head.Name) is not { } call || index == 1 && hasRange && call.Convert is not null)
                {
                    return false;
                }
                fields.Add((split, call));
                current = rest.Name;
            }
            var optionalFields = new List<OptionalDecode>();
            for (int index = 0; index < optionalCount; index++)
            {
                if (items[1 + requiredCount * 2 + index] is not Expr.Match
                    { Pattern: Pattern.Tuple { Items: [Pattern.Variable field, Pattern.Variable tail] }, Value: Expr.Case decision }
                    || tuple.Items[1 + requiredCount + index] is not Expr.Variable member || member.Name != field.Name
                    || !DistinctBindings(field, tail) || !bound.Add(field.Name) || !bound.Add(tail.Name)
                    || ReadOptionalDecode(decision, current, bound) is not { } optional)
                {
                    return false;
                }

                optionalFields.Add(optional);
                current = tail.Name;
            }
            if (!IsIgnoredListTail(ignored, current))
            {
                return false;
            }

            int slots = tuple.Items.Count - 1;
            EmitGeneralFrame(2, slots: slots);
            owner.EmitCallLine(read, location);
            Call(read.Module, read.Function, 2);
            int firstFailure = owner.nextLabel + optionalCount * 2 + requiredCount - 1 + (hasRange ? 1 : 0)
                + (enumeration is null ? 0 : enumeration.Alternatives.Count + 2);
            var previous = CallLocation(read, location);
            var failures = new List<(int Label, int? Slot, Expr.Match Match)>();
            int rangeFailure = firstFailure - fields.Count;
            (int? Source, int Tail, int Result)[] registers = hasRange
                ? [(null, 2, 1), (2, 0, 2)]
                : [(null, slots - 1, slots - 2),
                   (slots - 1, slots - 3, slots - 1),
                   (slots - 3, slots - 4, slots - 3)];
            for (int index = 0; index < fields.Count; index++)
            {
                var (split, call) = fields[index];
                var (source, rest, resultSlot) = registers[index];
                int failure = firstFailure - index;
                failures.Add((failure, source, split));
                int sourceTag = source.HasValue ? YRegisterTag : XRegisterTag;
                owner.Op(IsNonemptyList, LabelTag, failure);
                owner.Operand(sourceTag, source.GetValueOrDefault());
                owner.Op(GetList, sourceTag, source.GetValueOrDefault());
                owner.Operand(XRegisterTag, 0);
                owner.Operand(YRegisterTag, rest);
                owner.EmitConstant(call.Tags, 1);
                if (source is int dead)
                {
                    owner.InitStackSlot(dead);
                }
                EmitDecodeInvocation(call, previous);
                if (index == 0 && enumeration is not null)
                {
                    EmitDecodedEnum(enumeration, resultSlot);
                }
                else
                {
                    owner.MoveRegister(
                        XRegisterTag,
                        0,
                        YRegisterTag,
                        resultSlot
                    );
                }
                if (index == 0 && range is not null)
                {
                    EmitRangeTests(call.Decode, range, rangeFailure);
                }
            }

            for (int index = 0; index < optionalFields.Count; index++)
            {
                int slot = optionalFields.Count - index - 1;
                EmitOptionalDecode(
                    optionalFields[index],
                    slot,
                    slot - 1,
                    first: false,
                    forwardInX: slot == 1,
                    finalTailSlot: optionalFields.Count == 1 ? 0 : null,
                    previous
                );
            }
            owner.Op(TestHeap, BeamWire.UnsignedTag, tuple.Items.Count + 1);
            owner.Operand(BeamWire.UnsignedTag, 1);
            owner.Op(PutTuple, XRegisterTag, 0);
            owner.instructions.WriteByte(ExtendedListOperand);
            owner.Operand(BeamWire.UnsignedTag, tuple.Items.Count);
            owner.LiteralOperand(record);
            foreach (var register in registers)
            {
                owner.Operand(YRegisterTag, register.Result);
            }
            for (int slot = optionalFields.Count - 1; slot > 0; slot--)
            {
                owner.Operand(YRegisterTag, slot);
            }
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(slots);
            owner.nextLabel = firstFailure + 1;
            if (range is not null)
            {
                Mark(rangeFailure);
                var callLocation = CallLocation(fields[0].Call.Decode, previous);
                EmitRangeExit(range, CallLocation(range.Exit, callLocation), slots);
            }
            EmitDecoderFailures(failures);

            return true;
        }

        private static int ReadDecoderSlotCount(IReadOnlyList<Expr> items)
        {
            if (items.Count < 8 || items[2] is not Expr.Match
                { Value: Expr.Block { Body: Expr.Call { Function: "binary_to_list" } } }
                || items[4] is not Expr.Match { Value: Expr.Case { Value: Expr.Call } })
            {
                return 0;
            }

            int index = 1;
            while (index + 1 < items.Count
                && items[index] is Expr.Match { Pattern: Pattern.List { Items.Count: 1, Tail: Pattern.Variable { } } }
                && items[index + 1] is Expr.Match { Pattern: Pattern.Variable { }, Value: Expr.Call or Expr.Block or Expr.Case })
            {
                index += 2;
            }

            return (index - 1) / 2;
        }

        private void EmitDecoderFailures(List<(int Label, int? Slot, Expr.Match Match)> listFailures)
        {
            ListFailureCount = listFailures.Count;
            foreach (var error in decoderRangeFailures.AsEnumerable().Reverse())
            {
                Mark(error.Label);
                EmitRangeExit(error.Range, error.Location, frameSize);
            }
            foreach (var error in listFailures.AsEnumerable().Reverse())
            {
                Mark(error.Label);
                var previous = location;
                owner.EmitArithmeticLine(error.Match.SourceLine, ref previous);
                owner.Op(BadMatch, error.Slot.HasValue ? YRegisterTag : XRegisterTag, error.Slot.GetValueOrDefault());
            }
        }

        private int? EmitDecoderSequence(
            Expr.Sequence sequence,
            List<(int Label, int? Slot, Expr.Match Match)> failures,
            int start = 0,
            bool reuseCallSlots = false
        )
        {
            if (start == 0 && reuseCallSlots && (TryEmitComparisonEffect(sequence) || TryEmitOrderedReceiveSequence(sequence)))
            {
                return null;
            }

            if (start == 0 && reuseCallSlots && TryEmitNestedSingletonConsCall(sequence.Items, failures))
            {
                start = 2;
            }

            for (int index = start; index < sequence.Items.Count - 1; index++)
            {
                if (index == sequence.Items.Count - 2)
                {
                    if (TryEmitBoundCallTuple(sequence.Items[index], sequence.Items[^1]))
                    {
                        return frameSize;
                    }
                    if (TryEmitCaseResultCall(sequence.Items[index], sequence.Items[^1]))
                    {
                        return null;
                    }
                }
                if (index == sequence.Items.Count - 2
                    && sequence.Items[index] is Expr.Match { Pattern: Pattern.Variable result, Value: Expr.Tuple tuple }
                    && sequence.Items[^1] is Expr.Variable returned && result.Name == returned.Name
                    && !variables.ContainsKey(result.Name)
                    && tuple.Items.All(item => item is Expr.Variable variable && variables.ContainsKey(variable.Name)
                        || AttributeLiteral.TryNormalizeConstant(item, out _)))
                {
                    Expression(tuple);

                    return frameSize;
                }
                if (index + 2 < sequence.Items.Count && TryEmitCaseResultBinding(sequence, index))
                {
                    index++;
                    continue;
                }
                if (TryEmitPositionedStrictMatchRegion(
                    sequence.Items,
                    index,
                    sequence.Items.Count - 1,
                    guardFailure: null
                ))
                {
                    index += PositionedStrictMatchRegionLength - 1;
                    continue;
                }

                if (index + 2 < sequence.Items.Count
                    && TryEmitListDecodeStep(
                        sequence.Items,
                        index,
                        failures,
                        out int? returnFrame
                    ))
                {
                    if (returnFrame is int size)
                    {
                        return size;
                    }
                    index++;
                }
                else
                {
                    DiscardSequenceItem(
                        sequence.Items,
                        index,
                        null,
                        reuseCallSlots
                    );
                    RememberRecordAccesses(sequence.Items[index]);
                }
            }
            if (reuseCallSlots && (TryEmitTerminalSingletonListCase(sequence.Items[^1])
                || TryEmitTerminalNegatedBooleanCase(sequence.Items[^1])))
            {
                return null;
            }

            bool terminal = EmitReturnExpression(sequence.Items[^1], reuseCallSlots, terminalCase: true);

            return terminal && sequence.Items[^1] is Expr.Case ? null : frameSize;
        }

        private bool TryEmitCaseResultBinding(Expr.Sequence sequence, int index)
        {
            if (sequence.Items[index] is not Expr.Match { Pattern: Pattern.Variable result, Value: Expr.Case decision }
                || sequence.Items[index + 1] is not Expr.Match
                {
                    Pattern: Pattern.Variable output,
                    Value: Expr.Call
                    {
                        Module: not null and not ErlangModuleNames.Module, DynamicRemote: false,
                        Arguments: [Expr.Variable first, Expr.Variable second]
                    } call
                }
                || result.Name != second.Name || output.Name == result.Name
                || output.Name == VariableScopeNames.Wildcard || variables.ContainsKey(output.Name)
                || variables.ContainsKey(result.Name) || deferredPairMembers.ContainsKey(result.Name)
                || deferredPairMembers.ContainsKey(output.Name) || deferredPairMembers.ContainsKey(first.Name)
                || !variables.TryGetValue(first.Name, out int firstSlot)
                || ClosureCaptures.ReadBranchExports([new Clause([], null, decision)],
                    variables.Keys.Concat(deferredPairMembers.Keys), [second, new Expr.Variable(output.Name)]).Length != 0
                || ReadUsedEntryParameters(new Clause([result], null,
                    sequence with { Items = sequence.Items.Skip(index + 2).ToArray() })) is not { Count: 0 })
            {
                return false;
            }

            if (!TryEmitTaggedCaseSecondArgument(decision))
            {
                EmitCase(
                    decision,
                    null,
                    reuseBranchSlots: true,
                    branchContinuation: sequence.Items.Skip(index + 1).ToArray()
                );
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    1
                );
            }
            Load(firstSlot);
            owner.EmitCallLine(call, location);
            Call(call.Module, call.Function, 2);
            variables.Add(output.Name, Save());

            return true;
        }

        private bool TryEmitTaggedCaseSecondArgument(Expr.Case decision)
        {
            if (decision.Value is not Expr.Call { DynamicRemote: false, Arguments.Count: 0 } selector
                || decision.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.Tuple
                    {
                        Items: [Pattern.Literal { Value: Atom tag },
                        Pattern.Any { } or Pattern.Variable { Name: VariableScopeNames.Wildcard }]
                    }],
                    Body: Expr.Literal first
                },
                {
                    Guard: null, Patterns: [Pattern.Any { } or Pattern.Variable { Name: VariableScopeNames.Wildcard }],
                    Body: var fallback
                }
                ]
                || fallback is not Expr.Literal && (fallback is not Expr.Call { DynamicRemote: false } fallbackCall
                    || !fallbackCall.Arguments.All(argument => AttributeLiteral.TryNormalizeConstant(argument, out _))))
            {
                return false;
            }

            int otherwise = Label();
            int done = Label();
            Expression(selector);
            owner.Op(IsTaggedTuple, LabelTag, otherwise);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.LiteralOperand(tag);
            owner.EmitConstant(first, 1);
            JumpTo(done);
            Mark(otherwise);
            if (fallback is Expr.Literal literal)
            {
                owner.EmitConstant(literal, 1);
            }
            else
            {
                Expression(fallback);
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    1
                );
            }
            Mark(done);

            return true;
        }

        private bool TryEmitCaseResultCall(Expr binding, Expr consumer)
        {
            if (binding is not Expr.Match { Pattern: Pattern.Variable result, Value: Expr.Case decision }
                || result.Name == VariableScopeNames.Wildcard || variables.ContainsKey(result.Name)
                || deferredPairMembers.ContainsKey(result.Name)
                || consumer is not Expr.Call
                {
                    Module: not null, DynamicRemote: false, Arguments: [Expr.Variable input, ..]
                } call
                || input.Name != result.Name
                || call.Module == ErlangModuleNames.Module && (call.Function != "load_nif" || call.Arguments.Count != 2)
                || !call.Arguments.Skip(1).All(argument => AttributeLiteral.TryNormalizeConstant(argument, out _))
                || ClosureCaptures.ReadBranchExports([new Clause([], null, decision)],
                    variables.Keys.Concat(deferredPairMembers.Keys), [input]).Length != 0)
            {
                return false;
            }

            var failures = new List<(int Label, BeamSourceLocation? Location)>();
            EmitCase(
                decision,
                null,
                reuseBranchSlots: true,
                deferredBooleanFailures: failures
            );
            for (int index = 1; index < call.Arguments.Count; index++)
            {
                owner.EmitConstant(call.Arguments[index], index);
            }
            owner.EmitCallLine(call, location);
            owner.Op(TailExternalCallWithFrame, BeamWire.UnsignedTag, call.Arguments.Count);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(call.Module, call.Function, call.Arguments.Count));
            owner.Operand(BeamWire.UnsignedTag, frameSize);
            foreach (var (label, failureLocation) in failures)
            {
                EmitBooleanCaseFailure(label, failureLocation);
            }

            return true;
        }

        private bool TryEmitListDecodeStep(
            IReadOnlyList<Expr> items,
            int index,
            List<(int Label, int? Slot, Expr.Match Match)> failures,
            out int? returnFrame,
            string? preparedInput = null
        )
        {
            returnFrame = null;
            if (items[index] is not Expr.Match
                {
                    Pattern: Pattern.List { Items: [Pattern.Variable head], Tail: Pattern.Variable tail },
                    Value: Expr.Variable input
                } split
                || items[index + 1] is not Expr.Match { Pattern: Pattern.Variable result, Value: var value }
                || !DistinctBindings(head, tail, result)
                || variables.ContainsKey(head.Name) || variables.ContainsKey(tail.Name) || variables.ContainsKey(result.Name)
                || input.Name == head.Name || input.Name == tail.Name || input.Name == result.Name)
            {
                return false;
            }

            int? source = null;
            if (preparedInput is null)
            {
                if (!variables.TryGetValue(input.Name, out int slot))
                {
                    return false;
                }
                source = slot;
            }
            Expr.Call? conversion = null;
            Expr.Call? decoder = value as Expr.Call;
            if (value is Expr.Block
                {
                    Body: Expr.Call
                    {
                        Module: null or ErlangModuleNames.Module,
                        DynamicRemote: false, Function: "binary_to_list", Arguments: [Expr.Call inner]
                    } convert
                }
                && (convert.Module is not null || !entries.ContainsKey(("binary_to_list", 1))))
            {
                conversion = convert;
                decoder = inner;
            }
            else if (value is Expr.Case { Value: Expr.Call select, Clauses.Count: > 0 } decision
                && decision.Clauses[^1].Patterns is [Pattern.Variable fallback]
                && fallback.Name != head.Name && fallback.Name != tail.Name && fallback.Name != input.Name)
            {
                decoder = select;
            }
            else if (value is Expr.Block
            {
                Body: Expr.Sequence
                {
                    Items: [
                    Expr.Match { Pattern: Pattern.Variable number, Value: Expr.Call read }, Expr.If]
                }
            }
                && number.Name != head.Name && number.Name != tail.Name && number.Name != input.Name)
            {
                decoder = read;
            }

            if (decoder is not { Module: null, DynamicRemote: false, Arguments: [Expr.Variable argument, var tag] } call
                || argument.Name != head.Name || !entries.ContainsKey((call.Function, 2))
                || !AttributeLiteral.TryNormalizeConstant(tag, out Term constant))
            {
                return false;
            }

            var suffix = items.Skip(index + 2).SelectMany(LocalFunctionEntries.Walk).ToArray();
            bool inputUsed = UsesDecoderBinding(suffix, input.Name);
            if (UsesDecoderBinding(suffix, head.Name) || (preparedInput is not null && (input.Name != preparedInput || inputUsed)))
            {
                return false;
            }
            bool reuseSource = source.HasValue && !inputUsed && variables.Values.Count(slot => slot == source) == 1;
            Expr.Tuple? returnTuple = value is Expr.Case || conversion is null && value is Expr.Block
                ? null : ReadDecoderReturnTuple(
                    items,
                    index + 2,
                    result.Name,
                    tail.Name
                );
            int trim = returnTuple is not null && source == 0 && frameSize > 0
                && !returnTuple.Items.OfType<Expr.Variable>().Any(variable =>
                    variables.TryGetValue(variable.Name, out int slot) && slot == 0) ? 1 : 0;
            int? resultSlot = decoderSlotCount != 0 && reuseSource && returnTuple is null ? source : null;

            void EmitRead(Expr.Call read)
            {
                int failure = decoderListLabel ?? Label();
                decoderListLabel--;
                failures.Add((failure, source, split));
                int sourceTag = source.HasValue ? YRegisterTag : XRegisterTag;
                owner.Op(IsNonemptyList, LabelTag, failure);
                owner.Operand(sourceTag, source.GetValueOrDefault());
                owner.Op(returnTuple is null ? GetList : GetHead, sourceTag, source.GetValueOrDefault());
                owner.Operand(XRegisterTag, 0);
                if (returnTuple is null)
                {
                    int tailSlot = reuseSource && resultSlot is null ? source!.Value : Slot();
                    owner.Operand(YRegisterTag, tailSlot);
                    if (reuseSource)
                    {
                        variables.Remove(input.Name);
                    }
                    variables.Add(tail.Name, tailSlot);
                }
                owner.EmitConstant(constant, 1);
                if (resultSlot is int deadTail)
                {
                    owner.InitStackSlot(deadTail);
                }
                if (trim != 0)
                {
                    owner.Op(TrimFrame, BeamWire.UnsignedTag, trim);
                    owner.Operand(BeamWire.UnsignedTag, frameSize - trim);
                }
                owner.EmitCallLine(read, location);
                Call(read.Module, read.Function, 2);
            }

            if (value is Expr.Case)
            {
                return TryBindDecodedEnum(
                    result.Name,
                    value,
                    EmitRead,
                    resultSlot
                );
            }
            if (conversion is null && value is Expr.Block)
            {
                return TryBindDecodedRange(
                    result.Name,
                    value,
                    EmitRead,
                    resultSlot
                );
            }

            EmitRead(call);
            if (conversion is not null)
            {
                owner.EmitCallLine(conversion, CallLocation(call, location));
                Call(conversion.Module, conversion.Function, 1);
            }
            if (returnTuple is null)
            {
                variables.Add(result.Name, SaveDecodedResult(resultSlot));
            }
            else
            {
                EmitDecoderReturnTuple(returnTuple, result.Name, trim);
                returnFrame = frameSize - trim;
            }

            return true;
        }

        private int SaveDecodedResult(int? slot)
        {
            if (slot is not int reused)
            {
                return Save();
            }

            owner.MoveRegister(
                XRegisterTag,
                0,
                YRegisterTag,
                reused
            );

            return reused;
        }

        private Expr.Tuple? ReadDecoderReturnTuple(
            IReadOnlyList<Expr> items,
            int start,
            string result,
            string tail
        )
        {
            if (IsIgnoredListTail(items[start], tail))
            {
                start++;
            }

            Expr.Tuple? tuple = null;
            if (start + 1 == items.Count && items[start] is Expr.Tuple direct)
            {
                tuple = direct;
            }
            else if (start + 2 == items.Count
                && items[start] is Expr.Match { Pattern: Pattern.Variable binding, Value: Expr.Tuple bound }
                && binding.Name != result && binding.Name != tail && !variables.ContainsKey(binding.Name)
                && items[start + 1] is Expr.Variable returned && returned.Name == binding.Name)
            {
                tuple = bound;
            }

            return tuple is not null
                && tuple.Items.Any(item => item is Expr.Variable variable && variable.Name == result)
                && tuple.Items.All(item => item is Expr.Variable variable
                    ? variable.Name == result || variables.ContainsKey(variable.Name)
                    : AttributeLiteral.TryNormalizeConstant(item, out _)) ? tuple : null;
        }

        private void EmitDecoderReturnTuple(Expr.Tuple tuple, string result, int trim)
        {
            owner.Op(TestHeap, BeamWire.UnsignedTag, tuple.Items.Count + 1);
            owner.Operand(BeamWire.UnsignedTag, 1);
            owner.Op(PutTuple, XRegisterTag, 0);
            owner.instructions.WriteByte(ExtendedListOperand);
            owner.Operand(BeamWire.UnsignedTag, tuple.Items.Count);
            foreach (Expr item in tuple.Items)
            {
                if (item is Expr.Variable variable && variable.Name == result)
                {
                    owner.Operand(XRegisterTag, 0);
                }
                else
                {
                    GuardOperand(item, item is Expr.Variable binding ? variables[binding.Name] - trim : null);
                }
            }
        }

        private static bool UsesDecoderBinding(IEnumerable<Expr> suffix, string name) => suffix.Any(expression => expression switch
        {
            Expr.Variable variable => variable.Name == name,
            Expr.Match match => !CanBindExactPair(match.Pattern, name, name),
            Expr.Case decision => decision.Clauses.Any(clause => clause.Patterns.Any(pattern => !CanBindExactPair(pattern, name, name))),
            Expr.Block or Expr.Sequence or Expr.Call { DynamicRemote: false } or Expr.Tuple or Expr.If
                or Expr.Binary or Expr.List or Expr.Literal or Expr.Bits => false,
            _ => true
        });

        private bool TryEmitSingleOptionalField(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.Variable input, Pattern.Variable tag],
                    Body: Expr.Sequence
                    {
                        Items: [
                    Expr.Match
                        {
                            Pattern: Pattern.Tuple
                            {
                                Items: [
                        Pattern.Variable { Name: VariableScopeNames.Wildcard }, Pattern.Variable field]
                            },
                            Value: Expr.Variable source
                        } initial,
                    Expr.Match
                        {
                            Pattern: Pattern.Tuple { Items: [Pattern.Variable bytes, Pattern.Variable size] },
                            Value: Expr.Case { Value: Expr.Variable selector } decision
                        },
                    Expr.Match { Pattern: Pattern.Variable list, Value: Expr.List { Items: [Expr.Variable item], Tail: null } },
                    Expr.Match { Pattern: Pattern.Variable length, Value: Expr.Variable count },
                    Expr.Call
                        {
                            Module: null, DynamicRemote: false, Arguments: [
                        Expr.Variable finalTag, Expr.Variable finalList, Expr.Variable finalLength]
                        } finish
                ]
                    }
                }]
                || !DistinctBindings(
                    input,
                    tag,
                    field,
                    bytes,
                    size,
                    list,
                    length
                )
                || source.Name != input.Name || selector.Name != field.Name || item.Name != bytes.Name
                || count.Name != size.Name || finalTag.Name != tag.Name || finalList.Name != list.Name
                || finalLength.Name != length.Name || !entries.TryGetValue((finish.Function, 3), out int entry)
                || ReadDeferredOptional(decision, allowTable: true) is not { Call: { Module: null, DynamicRemote: false } } optional
                || !entries.ContainsKey((optional.Call.Function, optional.Call.Arguments.Count))
                || optional.Call.Arguments.Count == 2 && !AttributeLiteral.TryNormalizeConstant(optional.Call.Arguments[1], out _)
                || optional.Call.Arguments.Count == 4 && (!CanEmitClosedTryTuple(function) || !HasOrdinaryClosedTryTarget(optional.Call))
                || !ReturnsTuple(
                    decision,
                    2,
                    [],
                    exact: true
                ))
            {
                return false;
            }

            int failure = owner.nextLabel + (optional.Second is null ? 2 : 3);
            owner.EmitTupleCheck(0, 2, failure);
            owner.Op(Allocate, BeamWire.UnsignedTag, 1);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.MoveRegister(
                XRegisterTag,
                1,
                YRegisterTag,
                0
            );
            owner.EmitTupleElement(1, 0);
            EmitDeferredOptional(optional, -1, null);
            owner.Op(TestHeap, BeamWire.UnsignedTag, 2);
            owner.Operand(BeamWire.UnsignedTag, 1);
            owner.EmitTupleElement(0, 1);
            owner.Op(PutList, XRegisterTag, 1);
            owner.Operand(AtomTag, NilAtomIndex);
            owner.Operand(XRegisterTag, 1);
            owner.EmitTupleElement(1, 2);
            owner.MoveRegister(
                YRegisterTag,
                0,
                XRegisterTag,
                0
            );
            owner.Op(TailLocalCallWithFrame, BeamWire.UnsignedTag, 3);
            owner.Operand(LabelTag, entry);
            owner.Operand(BeamWire.UnsignedTag, 1);

            Mark(Label());
            var previous = location;
            owner.EmitArithmeticLine(initial.SourceLine, ref previous);
            owner.Op(BadMatch, XRegisterTag, 0);

            return true;
        }

        private bool TryEmitDeferredTupleFields(FunctionDefinition function)
        {
            if (function.Clauses is not [var clause] || clause is not
                {
                    Guard: null, Patterns: [Pattern.Variable input, Pattern.Variable tag],
                    Body: Expr.Sequence sequence
                }
                || sequence.Items is not [Expr.Match
                { Pattern: Pattern.Tuple tuple, Value: Expr.Variable source } initial, ..]
                || !DistinctBindings(input, tag) || source.Name != input.Name || tuple.Items.Count < 2)
            {
                return false;
            }

            var fields = new Dictionary<string, int>(StringComparer.Ordinal);
            for (int index = 0; index < tuple.Items.Count; index++)
            {
                if (tuple.Items[index] is not Pattern.Variable field)
                {
                    return false;
                }
                if (field.Name != VariableScopeNames.Wildcard
                    && (field.Name == input.Name || field.Name == tag.Name || !fields.TryAdd(field.Name, index)))
                {
                    return false;
                }
            }

            var rest = sequence.Items.Skip(1).ToArray();
            if (TryEmitCheckedForeignFieldPairs(
                rest,
                initial,
                tuple.Items.Count,
                fields,
                input.Name,
                tag.Name
            ))
            {
                return true;
            }

            var projections = new List<int>();
            var optionalFields = new List<DeferredOptional?>();
            var nestedEnums = new Dictionary<int, OptionalPairEnumeration>();
            var bound = new HashSet<string>(StringComparer.Ordinal) { input.Name, tag.Name };
            foreach (Expr item in rest)
            {
                if (item is not Expr.Match
                    {
                        Pattern: Pattern.Tuple { Items: [Pattern.Variable first, Pattern.Variable second] },
                        Value: var value
                    }
                    || !DistinctBindings(first, second)
                    || fields.ContainsKey(first.Name) || fields.ContainsKey(second.Name)
                    || !bound.Add(first.Name) || !bound.Add(second.Name)
                    || !ReturnsTuple(
                        value,
                        2,
                        [],
                        exact: true
                    ))
                {
                    break;
                }
                var optional = ReadDeferredOptional(value, allowTable: CanEmitClosedTryTuple(function));
                var optionalEnum = ReadOptionalPairEnumeration(value);
                if (optionalEnum is not null && (!(projections.Count == 1 && rest.Length == 5)
                        && (!CanEmitClosedTryTuple(function)
                            || ReadPairEnumerationArms(optionalEnum.Decision, bound) is not { } arms
                            || arms.Branches.Any(arm => !HasOrdinaryClosedTryTarget(arm.Call)))))
                {
                    return false;
                }
                int? projected = optional?.Call.Arguments is [_, Expr.Variable member, _, _]
                    ? HasOrdinaryClosedTryTarget(optional.Call) && fields.TryGetValue(member.Name, out int position) ? position : null
                    : DeferredField(optional?.Call ?? optionalEnum?.Decision ?? value, fields, bound);
                if (projected is not int fieldIndex)
                {
                    break;
                }
                projections.Add(fieldIndex);
                optionalFields.Add(optional);
                if (optionalEnum is not null)
                {
                    nestedEnums.Add(projections.Count - 1, optionalEnum);
                }
            }
            int count = projections.Count;
            if (count < 2 || count == rest.Length)
            {
                return false;
            }
            // Keep pattern bindings outside the optimized prefix out of the deferred field namespace.
            var suffix = rest.Skip(count).SelectMany(LocalFunctionEntries.Walk).ToArray();
            if (suffix.Any(expression =>
                expression switch
                {
                    Expr.Variable variable => fields.ContainsKey(variable.Name),
                    Expr.Match { Pattern: Pattern.Variable variable } => fields.ContainsKey(variable.Name)
                        || (bound.Contains(variable.Name) && variable.Name != input.Name && variable.Name != tag.Name),
                    Expr.Call or Expr.List or Expr.Binary or Expr.Literal => false,
                    _ => true
                }))
            {
                return false;
            }

            bool inputNeeded = suffix.Any(expression => expression is Expr.Variable read && read.Name == input.Name
                || expression is Expr.Match { Pattern: Pattern.Variable target } && target.Name == input.Name);
            var tail = new Expr.Sequence(rest.Skip(count).ToArray());
            var pairNames = rest.Take(count).Cast<Expr.Match>()
                .SelectMany(match => ((Pattern.Tuple)match.Pattern).Items.Cast<Pattern.Variable>())
                .Select(variable => variable.Name).ToHashSet(StringComparer.Ordinal);
            var registerTail = ReadDeferredPairTail(
                tail,
                tag.Name,
                bound,
                pairNames
            );
            if (nestedEnums.Count > 0 && (inputNeeded || registerTail is null || count + 3 >= FirstReservedXRegister))
            {
                return false;
            }

            var nestedEnum = nestedEnums.GetValueOrDefault(1);
            bool reuseForFinalOptional = count >= 3 && registerTail is not null && !inputNeeded
                && ((Expr.Match)rest[count - 2]).Value is Expr.Call
                && optionalFields[^1] is { Second: null };
            bool reuseInput = registerTail is not null && !inputNeeded
                && ((Expr.Match)rest[count - 1]).Value is Expr.Call
                && ((Expr.Match)rest[count - 2]).Value is Expr.Call;
            if (!inputNeeded && count == 2 && !nestedEnums.ContainsKey(0) && registerTail is { } twoFields
                && (reuseInput || optionalFields[0] is { Second: null } && ((Expr.Match)rest[1]).Value is Expr.Call
                    || optionalFields[1] is { Second: null }
                    && (((Expr.Match)rest[0]).Value is Expr.Call || optionalFields[0] is { Second: null }
                        || optionalFields[0] is null && ((Expr.Match)rest[0]).Value is Expr.Case)
                    || optionalFields[0] is null && ((Expr.Match)rest[0]).Value is Expr.Case
                    && ((Expr.Match)rest[1]).Value is Expr.Call
                    || nestedEnum is not null && ((Expr.Match)rest[0]).Value is Expr.Call)
                && ((Expr.Match)rest[0]).Pattern is Pattern.Tuple
                { Items: [Pattern.Variable firstBytes, Pattern.Variable firstLength] }
                && ((Expr.Match)rest[1]).Pattern is Pattern.Tuple
                { Items: [Pattern.Variable secondBytes, Pattern.Variable secondLength] }
                && twoFields.List.Items is [Expr.Variable left, Expr.Variable right]
                && left.Name == firstBytes.Name && right.Name == secondBytes.Name
                && twoFields.Operands is [var leftLength, var rightLength]
                && leftLength == firstLength.Name && rightLength == secondLength.Name)
            {
                EmitTwoDeferredFields(
                    initial,
                    tuple.Items.Count,
                    projections,
                    ((Expr.Match)rest[0]).Value,
                    optionalFields[0],
                    ((Expr.Match)rest[1]).Value,
                    optionalFields[1],
                    twoFields.Sum,
                    twoFields.Entry,
                    nestedEnum
                );

                return true;
            }

            if (count == 2 && nestedEnums.Count > 0)
            {
                return false;
            }

            reuseInput |= reuseForFinalOptional;
            bool reverseOptionalSlots = registerTail is not null && !inputNeeded && !reuseInput
                && (optionalFields.Any(optional => optional is not null) || nestedEnums.Count > 0
                    || count >= 3 && ((Expr.Match)rest[count - 1]).Value is Expr.Case);

            int AssignPairSlot()
            {
                int slot = Slot();

                return reverseOptionalSlots ? count - slot : reuseInput ? count - 1 - slot : slot;
            }

            var decisions = rest.Take(count).Cast<Expr.Match>()
                .Select((match, index) => nestedEnums.GetValueOrDefault(index)?.Decision
                    ?? (optionalFields[index] is null ? match.Value as Expr.Case : null))
                .OfType<Expr.Case>().ToArray();

            // Only a completed join can release the input. The slot occupied by
            // the penultimate result moves into the root's hole before the trim.
            bool trimLastInput = reverseOptionalSlots && count >= 3
                && (count == 3 && ((Expr.Match)rest[0]).Value is Expr.Call
                    || count >= 4 && optionalFields[^3] is { Second: null })
                && optionalFields[^2] is { Second: null }
                && ((Expr.Match)rest[count - 1]).Value is Expr.Call;
            // Each nested enum merges its omitted value into the selection.
            int failure = owner.nextLabel + decisions.Sum(decision => decision.Clauses.Count) + decisions.Length
                + nestedEnums.Count
                + optionalFields.Sum(optional => optional is null ? 0 : optional.Second is null ? 2 : 3);
            int enumFailure = failure - 1;
            owner.EmitTupleCheck(0, tuple.Items.Count, failure);
            // The two highest slots are immediately filled from the arguments, before any call.
            EmitGeneralFrame(function.Arity, reuseInput || reverseOptionalSlots ? 2 : 0);
            int tupleSlot = AssignPairSlot();
            int tagSlot = AssignPairSlot();
            owner.MoveRegister(
                XRegisterTag,
                1,
                YRegisterTag,
                tagSlot
            );
            owner.MoveRegister(
                XRegisterTag,
                0,
                YRegisterTag,
                tupleSlot
            );
            variables.Add(input.Name, tupleSlot);
            variables.Add(tag.Name, tagSlot);
            var enumErrors = new List<(int Label, Expr.Call Call, List<Atom> Tags)>();
            int? pendingPairSlot = null;
            for (int index = 0; index < count; index++)
            {
                var match = (Expr.Match)rest[index];
                var pair = (Pattern.Tuple)match.Pattern;
                owner.Op(GetTupleElement, index == 0 ? XRegisterTag : YRegisterTag, index == 0 ? 0 : tupleSlot);
                owner.Operand(BeamWire.UnsignedTag, projections[index]);
                bool last = index + 1 == count;
                bool optionalInX1 = pendingPairSlot.HasValue && optionalFields[index] is { Second: null };
                owner.Operand(XRegisterTag, pendingPairSlot.HasValue ? 1 : 0);
                if (pendingPairSlot is int pending)
                {
                    owner.MoveRegister(
                        XRegisterTag,
                        0,
                        YRegisterTag,
                        pending
                    );
                    if (!optionalInX1)
                    {
                        owner.MoveRegister(
                            XRegisterTag,
                            1,
                            XRegisterTag,
                            0
                        );
                    }
                    pendingPairSlot = null;
                }
                int result = last && registerTail is not null ? -1
                    : reuseInput && index + 2 == count || last && !inputNeeded ? tupleSlot
                    : AssignPairSlot();
                if (optionalFields[index] is { } optional)
                {
                    bool savedFinalPair = last && reuseForFinalOptional;
                    EmitDeferredOptional(
                        optional,
                        result,
                        last && !inputNeeded && result == -1 && !savedFinalPair ? tupleSlot : null,
                        inputRegister: optionalInX1 ? 1 : 0
                    );
                }
                else if (match.Value is Expr.Call call)
                {
                    EmitDeferredPairCallConstants(call);
                    if (last && trimLastInput)
                    {
                        owner.MoveRegister(
                            YRegisterTag,
                            0,
                            YRegisterTag,
                            tupleSlot
                        );
                        owner.Op(TrimFrame, BeamWire.UnsignedTag, 1);
                        owner.Operand(BeamWire.UnsignedTag, frameSize - 1);
                        foreach (string name in deferredPairMembers.Keys.ToArray())
                        {
                            var member = deferredPairMembers[name];
                            int slot = member.Slot == 0 ? tupleSlot : member.Slot;
                            deferredPairMembers[name] = (slot - 1, member.Index);
                        }
                    }

                    owner.EmitCallLine(call, location);
                    Call(call.Module, call.Function, call.Arguments.Count);
                    if (result >= 0)
                    {
                        if (!last && (((Expr.Match)rest[index + 1]).Value is Expr.Call
                            || reuseForFinalOptional && index + 2 == count
                            || (reverseOptionalSlots || reuseInput) && index + 2 < count
                                && optionalFields[index + 1] is { Second: null }))
                        {
                            pendingPairSlot = result;
                        }
                        else
                        {
                            owner.MoveRegister(
                                XRegisterTag,
                                0,
                                YRegisterTag,
                                result
                            );
                        }
                    }
                }
                else if (nestedEnums.TryGetValue(index, out var nested))
                {
                    enumErrors.Add(EmitOptionalPairEnumeration(
                        nested,
                        0,
                        enumFailure--,
                        sourceTag: XRegisterTag,
                        result: result,
                        deadTupleSlot: last ? tupleSlot : null
                    ));
                }
                else
                {
                    enumErrors.Add(EmitDeferredEnum(
                        (Expr.Case)match.Value,
                        enumFailure--,
                        result,
                        deadTupleSlot: last && reverseOptionalSlots ? tupleSlot : null
                    ));
                }
                deferredPairMembers.Add(((Pattern.Variable)pair.Items[0]).Name, (result, 0));
                deferredPairMembers.Add(((Pattern.Variable)pair.Items[1]).Name, (result, 1));
            }

            owner.nextLabel = failure + 1;
            if (registerTail is { } plan)
            {
                var lengths = new Dictionary<string, PairAdditionType>(StringComparer.Ordinal);
                foreach (Expr.Match match in rest.Take(count))
                {
                    var pair = (Pattern.Tuple)match.Pattern;
                    lengths.Add(((Pattern.Variable)pair.Items[1]).Name, InferPairAdditionType(match.Value));
                }
                int trim = trimLastInput ? 1 : 0;
                EmitDeferredPairTail(
                    plan,
                    tagSlot - trim,
                    lengths,
                    frameSize - trim
                );
            }
            else if (!TailLocal(tail))
            {
                Expression(tail);
                owner.EmitFrameReturn(frameSize);
            }
            deferredPairMembers.Clear();
            foreach (var error in enumErrors.AsEnumerable().Reverse())
            {
                Mark(error.Label);
                EmitTaggedExit(
                    error.Call,
                    error.Tags,
                    location,
                    framed: true,
                    frameSlots: frameSize
                );
            }
            Mark(failure);
            var previous = location;
            owner.EmitArithmeticLine(initial.SourceLine, ref previous);
            owner.Op(BadMatch, XRegisterTag, 0);

            return true;
        }

        private void EmitTwoDeferredFields(
            Expr.Match initial,
            int arity,
            IReadOnlyList<int> projections,
            Expr first,
            DeferredOptional? firstOptional,
            Expr second,
            DeferredOptional? optional,
            Expr.Binary sum,
            int entry,
            OptionalPairEnumeration? lastEnumeration
        )
        {
            var enumeration = firstOptional is null ? first as Expr.Case : null;
            int failure = owner.nextLabel + (optional is null ? 0 : 2) + (firstOptional is null ? 0 : 2)
                + (enumeration is null ? 0 : enumeration.Clauses.Count + 1)
                + (lastEnumeration is null ? 0 : lastEnumeration.Decision.Clauses.Count + 2);
            bool saveFirstPair = optional is null && lastEnumeration is null
                && (enumeration is not null || firstOptional is not null);
            int slots = optional is null && lastEnumeration is null && !saveFirstPair ? 2 : 3;
            int tagSlot = slots - 1;
            int secondSlot = slots - 2;
            owner.EmitTupleCheck(0, arity, failure);
            EmitGeneralFrame(2, initializedByMoves: 2, slots: slots);
            owner.MoveRegister(
                XRegisterTag,
                1,
                YRegisterTag,
                tagSlot
            );
            owner.EmitTuplePart(0, projections[0], 1);
            owner.Op(GetTupleElement, XRegisterTag, 0);
            owner.Operand(BeamWire.UnsignedTag, projections[1]);
            owner.Operand(YRegisterTag, secondSlot);
            (int Label, Expr.Call Call, List<Atom> Tags)? enumError = null;
            if (enumeration is not null)
            {
                enumError = EmitDeferredEnum(
                    enumeration,
                    failure - 1,
                    0,
                    inputRegister: 1
                );
            }
            else if (firstOptional is not null)
            {
                EmitDeferredOptional(
                    firstOptional,
                    0,
                    null,
                    inputRegister: 1
                );
            }
            else
            {
                var call = (Expr.Call)first;
                EmitFirstProjectedPairArguments(call);
                owner.EmitCallLine(call, location);
                Call(call.Module, call.Function, call.Arguments.Count);
            }
            if (lastEnumeration is not null)
            {
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    YRegisterTag,
                    0
                );
                enumError = EmitOptionalPairEnumeration(lastEnumeration, secondSlot, failure - 1);
            }
            else if (optional is not null)
            {
                if (firstOptional is null && enumeration is null)
                {
                    owner.MoveRegister(
                        XRegisterTag,
                        0,
                        YRegisterTag,
                        0
                    );
                }
                EmitDeferredOptional(
                    optional,
                    -1,
                    secondSlot,
                    inputSlot: secondSlot
                );
            }
            else
            {
                var call = (Expr.Call)second;
                if (!saveFirstPair)
                {
                    owner.Op(Swap, YRegisterTag, secondSlot);
                    owner.Operand(XRegisterTag, 0);
                }
                EmitDeferredPairCallConstants(call);
                if (saveFirstPair)
                {
                    Load(secondSlot, 0);
                    owner.MoveRegister(
                        YRegisterTag,
                        0,
                        YRegisterTag,
                        1
                    );
                    owner.Op(TrimFrame, BeamWire.UnsignedTag, 1);
                    owner.Operand(BeamWire.UnsignedTag, 2);
                }
                owner.EmitCallLine(call, first is Expr.Call previousCall ? CallLocation(previousCall, location) : location);
                Call(call.Module, call.Function, call.Arguments.Count);
            }

            int trim = saveFirstPair ? 1 : 0;
            EmitTwoDeferredPairResult(
                sum,
                entry,
                slots - trim,
                tagSlot - trim,
                InferPairAdditionType(first),
                InferPairAdditionType(second)
            );

            if (enumError is { } error)
            {
                Mark(Label());
                EmitTaggedExit(
                    error.Call,
                    error.Tags,
                    location,
                    framed: true,
                    live: lastEnumeration is null ? 2 : 0,
                    source: 1,
                    frameSlots: slots,
                    sourceTag: lastEnumeration is null ? XRegisterTag : YRegisterTag
                );
            }
            Mark(Label());
            var previous = location;
            owner.EmitArithmeticLine(initial.SourceLine, ref previous);
            owner.Op(BadMatch, XRegisterTag, 0);
        }

        private void EmitTwoDeferredPairResult(
            Expr.Binary sum,
            int entry,
            int slots,
            int tagSlot,
            PairAdditionType first,
            PairAdditionType second,
            int firstPairSlot = 0
        )
        {
            owner.Op(TestHeap, BeamWire.UnsignedTag, 4);
            owner.Operand(BeamWire.UnsignedTag, 1);
            EmitDeferredPairMember((firstPairSlot, 0), 1);
            EmitDeferredPairMember((firstPairSlot, 1), 2);
            EmitDeferredPairMember((-1, 0), 3);
            EmitDeferredPairMember((-1, 1), 0);
            owner.Op(PutList, XRegisterTag, 3);
            owner.Operand(AtomTag, NilAtomIndex);
            owner.Operand(XRegisterTag, 3);
            owner.Op(PutList, XRegisterTag, 1);
            owner.Operand(XRegisterTag, 3);
            owner.Operand(XRegisterTag, 1);
            var previous = location;
            owner.EmitArithmeticLine(sum.SourceLine, ref previous);
            EmitPairAddition(
                owner.Import(ErlangModuleNames.Module, ErlangOperators.Plus, 2),
                3,
                2,
                0,
                first,
                second
            );
            Load(tagSlot, 0);
            owner.Op(TailLocalCallWithFrame, BeamWire.UnsignedTag, 3);
            owner.Operand(LabelTag, entry);
            owner.Operand(BeamWire.UnsignedTag, slots);
        }

        private (Expr.List List, Expr.Binary Sum, Expr.Call Call, int Entry, List<string> Operands)?
            ReadDeferredPairTail(
                Expr.Sequence tail,
                string tag,
                HashSet<string> bound,
                HashSet<string> pairNames
            )
        {
            if (tail.Items is not [
                    Expr.Match { Pattern: Pattern.Variable bytes, Value: Expr.List list },
                    Expr.Match { Pattern: Pattern.Variable length, Value: Expr.Binary sum },
                    Expr.Call
                {
                    Module: null, DynamicRemote: false,
                    Arguments: [Expr.Variable first, Expr.Variable second, Expr.Variable third]
                } call]
                || !DistinctBindings(bytes, length) || bound.Contains(bytes.Name) || bound.Contains(length.Name)
                || first.Name != tag || second.Name != bytes.Name || third.Name != length.Name
                || !entries.TryGetValue((call.Function, 3), out int entry)
                || list.Tail is not null || list.Items.Count == 0
                || !list.Items.All(item => item is Expr.Variable member && pairNames.Contains(member.Name)))
            {
                return null;
            }

            var operands = new List<string>();
            Expr left = sum;
            while (left is Expr.Binary { Operator: ErlangOperators.Plus } addition
                && addition.SourceLine == sum.SourceLine
                && addition.Right is Expr.Variable right
                && pairNames.Contains(right.Name))
            {
                operands.Add(right.Name);
                left = addition.Left;
            }
            if (left is not Expr.Variable initial || !pairNames.Contains(initial.Name))
            {
                return null;
            }

            operands.Add(initial.Name);
            operands.Reverse();

            return (list, sum, call, entry, operands);
        }

        private void EmitDeferredPairTail(
            (Expr.List List, Expr.Binary Sum, Expr.Call Call, int Entry, List<string> Operands) plan,
            int tagSlot,
            Dictionary<string, PairAdditionType> lengths,
            int slots
        )
        {
            var first = deferredPairMembers[plan.Operands[0]];
            var second = deferredPairMembers[plan.Operands[1]];
            bool scheduled = TrySchedulePairList(
                plan.List,
                first,
                second,
                out int firstRegister,
                out int secondRegister
            );
            if (!scheduled)
            {
                TryEmitDeferredPairList(plan.List, destination: 1);
                EmitDeferredPairMember(first, 2);
            }
            var previous = location;
            owner.EmitArithmeticLine(plan.Sum.SourceLine, ref previous);
            int add = owner.Import(ErlangModuleNames.Module, ErlangOperators.Plus, 2);
            int start = 1;
            PairAdditionType accumulator = lengths.GetValueOrDefault(plan.Operands[0]);
            if (scheduled)
            {
                PairAdditionType right = lengths.GetValueOrDefault(plan.Operands[1]);
                EmitPairAddition(
                    add,
                    firstRegister + 1,
                    firstRegister,
                    secondRegister,
                    accumulator,
                    right
                );
                accumulator = accumulator.Add(right);
                start = 2;
            }
            for (int index = start; index < plan.Operands.Count; index++)
            {
                var member = deferredPairMembers[plan.Operands[index]];
                int destination = scheduled && index + 1 == plan.Operands.Count && member.Slot == -1 ? 0 : 3;
                EmitDeferredPairMember(member, destination);
                PairAdditionType right = lengths.GetValueOrDefault(plan.Operands[index]);
                EmitPairAddition(
                    add,
                    destination == 0 ? 3 : 4,
                    2,
                    destination,
                    accumulator,
                    right
                );
                accumulator = accumulator.Add(right);
            }
            Load(tagSlot, 0);
            // OTP omits a call-site line for local tail calls.
            owner.Op(TailLocalCallWithFrame, BeamWire.UnsignedTag, 3);
            owner.Operand(LabelTag, plan.Entry);
            owner.Operand(BeamWire.UnsignedTag, slots);
        }

        private bool TrySchedulePairList(
            Expr.List list,
            (int Slot, int Index) first,
            (int Slot, int Index) second,
            out int firstRegister,
            out int secondRegister
        )
        {
            firstRegister = 0;
            secondRegister = 0;
            var members = list.Items.Cast<Expr.Variable>().Select(variable => deferredPairMembers[variable.Name]).ToArray();
            if (members.Length < 3 || members.Length + 2 >= FirstReservedXRegister
                || members[0] != (first.Slot, 0) || members[1] != (second.Slot, 0)
                || first.Index != 1 || second.Index != 1 || members[^1].Slot != -1
                || members.Take(members.Length - 1).Any(member => member.Slot == -1))
            {
                return false;
            }

            owner.Op(TestHeap, BeamWire.UnsignedTag, members.Length * 2);
            owner.Operand(BeamWire.UnsignedTag, 1);
            int register = 1;
            var heads = new int[members.Length];
            for (int index = members.Length - 2; index >= 0; index--)
            {
                heads[index] = register++;
                EmitDeferredPairMember(members[index], heads[index]);
                if (index == 1)
                {
                    secondRegister = register++;
                    EmitDeferredPairMember(second, secondRegister);
                }
                else if (index == 0)
                {
                    firstRegister = register++;
                    EmitDeferredPairMember(first, firstRegister);
                }
            }
            EmitDeferredPairMember(members[^1], register);
            owner.Op(PutList, XRegisterTag, register);
            owner.Operand(AtomTag, NilAtomIndex);
            owner.Operand(XRegisterTag, register);
            for (int index = members.Length - 2; index >= 0; index--)
            {
                owner.Op(PutList, XRegisterTag, heads[index]);
                owner.Operand(XRegisterTag, register);
                owner.Operand(XRegisterTag, 1);
                register = 1;
            }

            return true;
        }

        private void EmitPairAddition(
            int import,
            int live,
            int left,
            int right,
            PairAdditionType leftType,
            PairAdditionType rightType
        )
        {
            owner.Op(GcBifTwo, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, live);
            owner.Operand(BeamWire.UnsignedTag, import);
            EmitPairAdditionOperand(left, leftType);
            EmitPairAdditionOperand(right, rightType);
            owner.Operand(XRegisterTag, 2);
        }

        private void EmitPairAdditionOperand(int register, PairAdditionType type)
        {
            if ((type.Facts & PairFacts.Length) != 0)
            {
                owner.EmitTypedRegister(register, IntegerTypeBits, lower: type.Lower);
            }
            else if ((type.Facts & PairFacts.NumericLength) != 0)
            {
                owner.EmitTypedRegister(register, NumberTypeBits);
            }
            else
            {
                owner.Operand(XRegisterTag, register);
            }
        }

        private readonly record struct PairAdditionType(PairFacts Facts, long Lower = 0)
        {
            internal PairAdditionType Add(PairAdditionType right) => (Facts & right.Facts & PairFacts.Length) != 0
                ? new(PairFacts.Length, Lower + right.Lower)
                : new(PairFacts.NumericLength);
        }

        private bool inferNumericPairs;
        private bool inferNonemptyPairLengths;

        private PairAdditionType InferPairAdditionType(Expr expression)
        {
            PairFacts joined = ReadJoinedNumericPairFacts(expression);
            if ((joined & PairFacts.Length) == 0
                && (owner.SsaTypeInferenceEnabled || (joined & PairFacts.NumericLength) != 0))
            {
                return new(joined & PairFacts.NumericLength);
            }

            if ((InferPairFacts(expression) & PairFacts.Length) == 0)
            {
                return new(joined & PairFacts.NumericLength);
            }

            if (!owner.SsaTypeInferenceEnabled)
            {
                return new(PairFacts.Length);
            }

            inferNonemptyPairLengths = true;
            try
            {
                // OTP shares a local function's result type across all of its callers.
                PairFacts lengths = ReadJoinedNumericPairFacts(expression);

                return new(PairFacts.Length, (lengths & PairFacts.PositiveLength) == PairFacts.PositiveLength ? 1 : 0);
            }
            finally
            {
                inferNonemptyPairLengths = false;
            }
        }

        private PairFacts InferPairFacts(Expr expression)
        {
            const int maxContexts = 512;
            var contexts = new Dictionary<(string Function, string Arguments), PairFacts>();
            bool changed;
            PairFacts result;
            do
            {
                var previous = contexts.ToArray();
                result = ReadPairFacts(expression, new(StringComparer.Ordinal), contexts);
                changed = false;
                foreach (var (key, facts) in previous)
                {
                    var arguments = key.Arguments.Select(value => (PairFacts)value).ToArray();
                    var function = localFunctions[(key.Function, arguments.Length)];
                    PairFacts inferred = facts & ReadPairBranches(
                        function.Clauses,
                        arguments,
                        new(StringComparer.Ordinal),
                        contexts
                    );
                    contexts[key] = inferred;
                    changed |= inferred != facts;
                }
                if (contexts.Count > maxContexts)
                {
                    return PairFacts.Unknown;
                }
                changed |= contexts.Count != previous.Length;
            }
            while (changed);

            return result;
        }

        private bool observePairCalls;
        private bool observeListArithmeticCalls;
        private bool observeCapturedEntryCalls;

        private PairFacts PairAnalysisTop => PairFacts.NoReturn
            | (observeListArithmeticCalls ? PairFacts.BitValue | PairFacts.BitList : PairFacts.Unknown)
            | (inferFloatArguments ? PairFacts.Float : PairFacts.Unknown)
            | (inferNumericPairs ? PairFacts.Numeric | PairFacts.NumericLength
                | PairFacts.NonnegativeNumber | PairFacts.NonpositiveNumber | PairFacts.NonnegativeIfNumeric | PairFacts.Atom | PairFacts.List : PairFacts.Unknown)
            | (collectNumericPairCalls
                ? PairFacts.Tuple | PairFacts.AtomOrTuple | PairFacts.AtomInFirstPairField | PairFacts.AtomInSecondPairField
                : PairFacts.Unknown);

        private long? NaturalArgumentLowerBound(FunctionDefinition function, int index)
        {
            var facts = ReadLocalArgumentFacts(function, listArithmetic: false);
            PairFacts common = facts?[index] ?? PairFacts.Unknown;

            return (common & PairFacts.Positive) == PairFacts.Positive ? 1
                : (common & PairFacts.Natural) == PairFacts.Natural ? 0 : null;
        }


        internal long? ReadCapturedEntryIntegerLowerBound(FunctionDefinition function)
        {
            if (function.Clauses is not
                [{ Guard: null, Patterns: [Erlang.Pattern.Variable { Name: not VariableScopeNames.Wildcard }] }]
                || owner.IsDeclaredNative((function.Name, 1))
                || !HasOnlyLocalCalls(function, 1, static (_, _) => true))
            {
                return null;
            }

            PairFacts common = ReadLocalArgumentFacts(function, listArithmetic: false, capturedEntryCalls: true)?[0]
                ?? PairFacts.Unknown;

            return (common & PairFacts.Positive) == PairFacts.Positive ? 1
                : (common & PairFacts.Natural) == PairFacts.Natural ? 0 : null;
        }

        private PairFacts[]? ReadLocalArgumentFacts(
            FunctionDefinition function,
            bool listArithmetic,
            bool capturedEntryCalls = false
        )
        {
            if (listArithmetic && owner.IsDeclaredNative((function.Name, function.Arity)))
            {
                return null;
            }

            var top = listArithmetic ? PairFacts.NoReturn | PairFacts.BitValue | PairFacts.BitList : PairFacts.NoReturn;
            const int maxContexts = 512;
            const int maxListContexts = 2048;
            var contexts = new Dictionary<(string Function, string Arguments), PairFacts>();
            var roots = owner.exportedFunctions.Concat(localFunctions.Values
                .SelectMany(candidate => LocalFunctionEntries.ClauseExpressions(candidate.Clauses))
                .SelectMany(LocalFunctionEntries.Walk).OfType<Expr.FunctionReference>()
                .Select(reference => (reference.Name, reference.Arity)));
            if ((listArithmetic || capturedEntryCalls) && owner.OnLoadFunction is { } onLoad)
            {
                roots = roots.Append((onLoad, 0));
            }

            var ancestors = listArithmetic || capturedEntryCalls ? ReadLocalCallAncestors(function) : null;
            foreach (var root in roots)
            {
                if (localFunctions.ContainsKey(root) && (ancestors is null || ancestors.Contains(root)))
                {
                    contexts.TryAdd((root.Name, new string((char)PairFacts.Unknown, root.Arity)), top);
                }
            }

            observePairCalls = true;
            observeListArithmeticCalls = listArithmetic;
            observeCapturedEntryCalls = capturedEntryCalls;
            try
            {
                bool changed;
                do
                {
                    if (contexts.Count > (listArithmetic ? maxListContexts : maxContexts))
                    {
                        return null;
                    }

                    var previous = contexts.ToArray();
                    changed = false;
                    foreach (var (key, facts) in previous)
                    {
                        var arguments = key.Arguments.Select(value => (PairFacts)value).ToArray();
                        var candidate = localFunctions[(key.Function, arguments.Length)];
                        PairFacts inferred = facts & ReadPairBranches(
                            candidate.Clauses,
                            arguments,
                            new(StringComparer.Ordinal),
                            contexts
                        );
                        contexts[key] = inferred;
                        changed |= inferred != facts;
                    }
                    changed |= contexts.Count != previous.Length;
                }
                while (changed);
            }
            finally
            {
                observePairCalls = false;
                observeListArithmeticCalls = false;
                observeCapturedEntryCalls = false;
            }

            var calls = contexts.Keys.Where(key => key.Function == function.Name && key.Arguments.Length == function.Arity).ToArray();

            if (calls.Length == 0)
            {
                return null;
            }

            return Enumerable.Range(0, function.Arity).Select(index =>
                calls.Aggregate(top, (current, key) => current & (PairFacts)key.Arguments[index])).ToArray();
        }

        private HashSet<(string Name, int Arity)> ReadLocalCallAncestors(FunctionDefinition target)
        {
            var callers = new Dictionary<(string Name, int Arity), HashSet<(string Name, int Arity)>>();
            foreach (var (signature, function) in localFunctions)
            {
                foreach (var call in LocalFunctionEntries.ClauseExpressions(function.Clauses)
                    .SelectMany(LocalFunctionEntries.Walk).OfType<Expr.Call>())
                {
                    if (call is not { Module: null, DynamicRemote: false })
                    {
                        continue;
                    }

                    var callee = (call.Function, call.Arguments.Count);
                    if (!callers.TryGetValue(callee, out var sources))
                    {
                        sources = [];
                        callers.Add(callee, sources);
                    }

                    sources.Add(signature);
                }
            }

            var ancestors = new HashSet<(string Name, int Arity)>();
            var pending = new Stack<(string Name, int Arity)>();
            pending.Push((target.Name, target.Arity));
            while (pending.TryPop(out var callee))
            {
                if (!ancestors.Add(callee) || !callers.TryGetValue(callee, out var sources))
                {
                    continue;
                }

                foreach (var caller in sources)
                {
                    pending.Push(caller);
                }
            }

            return ancestors;
        }

        private PairFacts ReadPairFacts(
            Expr expression,
            Dictionary<string, PairFacts> bindings,
            Dictionary<(string Function, string Arguments), PairFacts> contexts
        )
        {
            PairFacts facts = ReadPairFactsCore(expression, bindings, contexts);
            if (collectNumericPairCalls)
            {
                if (expression is Expr.Tuple or Expr.Literal { Value: TupleTerm })
                {
                    facts |= PairFacts.Tuple;
                }

                // Arguments are joined by intersecting guarantees. Each concrete
                // kind implies the union, so an atom call and a tuple call retain it.
                if ((facts & (PairFacts.Atom | PairFacts.Tuple)) != 0)
                {
                    facts |= PairFacts.AtomOrTuple;
                }
            }

            if (inferNumericPairs)
            {
                if ((facts & PairFacts.Integer) != 0)
                {
                    facts |= PairFacts.Numeric;
                }
                if ((facts & PairFacts.Natural) == PairFacts.Natural)
                {
                    facts |= PairFacts.NonnegativeNumber;
                }
                if ((facts & PairFacts.NonnegativeNumber) != 0)
                {
                    facts |= PairFacts.NonnegativeIfNumeric;
                }
                if ((facts & PairFacts.Length) != 0)
                {
                    facts |= PairFacts.NumericLength;
                }
            }

            return facts;
        }

        private PairFacts ReadPairFactsCore(
            Expr expression,
            Dictionary<string, PairFacts> bindings,
            Dictionary<(string Function, string Arguments), PairFacts> contexts
        )
        {
            switch (expression)
            {
                case Expr.Literal { Value: Atom } when inferNumericPairs:
                    return PairFacts.Atom;
                case Expr.Literal { Value: Integer value }:
                    if (observeListArithmeticCalls && (value.Value.IsZero || value.Value.IsOne))
                    {
                        return value.Value.IsZero ? PairFacts.BitValue : PairFacts.BitValue | PairFacts.Positive;
                    }
                    if (value.Value > 0)
                    {
                        return PairFacts.Positive;
                    }

                    if (!inferNumericPairs)
                    {
                        return value.Value >= 0 ? PairFacts.Natural : PairFacts.Integer;
                    }

                    return value.Value.IsZero ? PairFacts.Natural | PairFacts.NonpositiveNumber
                        : PairFacts.Integer | PairFacts.NonpositiveNumber;
                case Expr.Literal { Value: FloatTerm } when inferNumericPairs:
                    return PairFacts.Numeric | (inferFloatArguments ? PairFacts.Float : PairFacts.Unknown);
                case Expr.Literal { Value: Nil }:
                    return observeListArithmeticCalls ? PairFacts.BitList : PairFacts.ProperList;
                case Expr.Literal { Value: Cons } when inferNonemptyPairLengths:
                    return PairFacts.NonemptyList;
                case Expr.Variable variable:
                    return bindings.GetValueOrDefault(variable.Name);
                case Expr.List list:
                    bool allBits = observeListArithmeticCalls;
                    if (observePairCalls)
                    {
                        foreach (var item in list.Items)
                        {
                            var itemFacts = ReadPairFacts(item, bindings, contexts);
                            allBits &= (itemFacts & PairFacts.BitValue) == PairFacts.BitValue;
                        }
                    }

                    PairFacts tailFacts = list.Tail is null ? PairFacts.BitList
                        : ReadPairFacts(list.Tail, bindings, contexts);
                    PairFacts listFacts = allBits && (tailFacts & PairFacts.BitList) == PairFacts.BitList
                        ? PairFacts.BitList : tailFacts & PairFacts.ProperList;

                    return (observePairCalls || inferNonemptyPairLengths) && list.Items.Count != 0
                        ? listFacts | PairFacts.NonemptyList : listFacts;
                case Expr.Tuple { Items: [var first, var second] }:
                    PairFacts firstFacts = observePairCalls ? ReadPairFacts(first, bindings, contexts) : PairFacts.Unknown;
                    PairFacts secondFacts = ReadPairFacts(second, bindings, contexts);
                    PairFacts pairAtoms = collectNumericPairCalls
                        ? ((firstFacts & PairFacts.Atom) != 0 ? PairFacts.AtomInFirstPairField : PairFacts.Unknown)
                            | ((secondFacts & PairFacts.Atom) != 0 ? PairFacts.AtomInSecondPairField : PairFacts.Unknown)
                        : PairFacts.Unknown;
                    if ((secondFacts & PairFacts.Positive) == PairFacts.Positive)
                    {
                        return pairAtoms | PairFacts.PositiveLength;
                    }

                    return pairAtoms | ((secondFacts & PairFacts.Natural) == PairFacts.Natural
                        ? PairFacts.Length : (secondFacts & PairFacts.Numeric) != 0 ? PairFacts.NumericLength : PairFacts.Unknown);
                case Expr.Tuple tuple when inferFloatArguments:
                    foreach (Expr item in tuple.Items)
                    {
                        ReadPairFacts(item, bindings, contexts);
                    }

                    return PairFacts.Unknown;
                case Expr.Fun fun when inferFloatArguments
                    && fun.Clauses.All(clause => clause.Patterns.All(IsRecursiveListPattern)):
                    foreach (Clause clause in fun.Clauses)
                    {
                        var closureScope = new Dictionary<string, PairFacts>(bindings, StringComparer.Ordinal);
                        foreach (string name in clause.Patterns.SelectMany(Semantics.Variables))
                        {
                            closureScope.Remove(name);
                        }

                        if (fun.SelfName is { } self)
                        {
                            closureScope.Remove(self);
                        }

                        ReadPairBranches(
                            [clause],
                            new PairFacts[clause.Patterns.Count],
                            closureScope,
                            contexts
                        );
                    }

                    return PairFacts.Unknown;
                case Expr.RecordConstruction { Wildcard: null } record when collectNumericPairCalls
                    && record.Definition.Fields.All(field => field.Value is Expr.Literal):
                    // The explicit field expressions use the surrounding bindings.
                    // Literal defaults cannot add unseen calls or introduce bindings.
                    foreach (RecordField field in record.Fields)
                    {
                        ReadPairFacts(field.Value, bindings, contexts);
                    }

                    return PairFacts.Unknown;
                case Expr.Binary { Operator: ErlangOperators.Divide } division when inferFloatArguments:
                    ReadPairFacts(division.Left, bindings, contexts);
                    ReadPairFacts(division.Right, bindings, contexts);

                    return PairFacts.Numeric | PairFacts.Float;
                case Expr.Binary { Operator: ErlangOperators.Multiply or ErlangOperators.Minus } numeric when inferFloatArguments:
                    PairFacts lhs = ReadPairFacts(numeric.Left, bindings, contexts);
                    PairFacts rhs = ReadPairFacts(numeric.Right, bindings, contexts);

                    return PairFacts.Numeric | ((lhs | rhs) & PairFacts.Float);
                case Expr.Binary binary when observeListArithmeticCalls
                    && binary.Operator != ErlangOperators.Plus && IsRegisterArithmeticOperator(binary.Operator):
                    var leftFacts = ReadPairFacts(binary.Left, bindings, contexts);
                    var rightFacts = ReadPairFacts(binary.Right, bindings, contexts);

                    return IsIntegerRegisterArithmetic(binary.Operator)
                        || binary.Operator != ErlangOperators.Divide
                            && (leftFacts & rightFacts & PairFacts.Integer) != 0
                        ? PairFacts.Integer : PairFacts.Unknown;
                case Expr.Binary { Operator: ErlangOperators.Append } append when observeCapturedEntryCalls || collectNumericPairCalls:
                    ReadPairFacts(append.Left, bindings, contexts);
                    ReadPairFacts(append.Right, bindings, contexts);

                    return PairFacts.Unknown;
                case Expr.ListComprehension
                {
                    Items: [var mappedItem],
                    Qualifiers: [ComprehensionQualifier.Generator
                    {
                        Pattern: Erlang.Pattern.Variable generatorBinding,
                        Source: var generatorSource
                    }]
                } when observeCapturedEntryCalls:
                    ReadPairFacts(generatorSource, bindings, contexts);
                    var elementScope = new Dictionary<string, PairFacts>(bindings, StringComparer.Ordinal);
                    elementScope.Remove(generatorBinding.Name);
                    BindPairFacts(generatorBinding, PairFacts.Unknown, elementScope);
                    ReadPairFacts(mappedItem, elementScope, contexts);

                    return PairFacts.ProperList;
                case Expr.Binary { Operator: ErlangOperators.Plus } addition:
                    PairFacts left = ReadPairFacts(addition.Left, bindings, contexts);
                    PairFacts right = ReadPairFacts(addition.Right, bindings, contexts);
                    if (inferFloatArguments && ((left | right) & PairFacts.Float) != 0)
                    {
                        return PairFacts.Numeric | PairFacts.Float;
                    }

                    if ((left & right & PairFacts.Natural) == PairFacts.Natural
                        && ((left | right) & PairFacts.Positive) == PairFacts.Positive)
                    {
                        return PairFacts.Positive;
                    }

                    PairFacts integerSum = left & right & PairFacts.Natural;
                    if (observeListArithmeticCalls)
                    {
                        integerSum |= left & right & PairFacts.Integer;
                    }

                    PairFacts sign = left & right & (PairFacts.NonnegativeNumber | PairFacts.NonpositiveNumber);

                    return inferNumericPairs ? integerSum | PairFacts.Numeric | sign : integerSum;
                case Expr.Block block:
                    return ReadPairFacts(block.Body, bindings, contexts);
                case Expr.Match match when observePairCalls || inferNumericPairs:
                    return ReadPairFacts(match.Value, bindings, contexts);
                case Expr.Binary { Operator: ErlangOperators.ShiftRight, Right: Expr.Literal { Value: Integer } } shift
                    when observePairCalls:
                    PairFacts shifted = ReadPairFacts(shift.Left, bindings, contexts);
                    PairFacts shiftSign = shifted & (PairFacts.NonnegativeNumber | PairFacts.NonpositiveNumber);
                    if ((shifted & PairFacts.NonnegativeIfNumeric) != 0)
                    {
                        shiftSign |= PairFacts.NonnegativeNumber;
                    }

                    if (inferNumericPairs && shiftSign != PairFacts.Unknown)
                    {
                        return PairFacts.Integer | shiftSign | (shifted & PairFacts.Natural);
                    }

                    return shifted & PairFacts.Natural;
                case Expr.Sequence sequence:
                    var scope = new Dictionary<string, PairFacts>(bindings, StringComparer.Ordinal);
                    foreach (Expr item in sequence.Items.SkipLast(1))
                    {
                        if (item is Expr.Match binding)
                        {
                            BindPairFacts(binding.Pattern, ReadPairFacts(binding.Value, scope, contexts), scope);
                        }
                        else if (observePairCalls)
                        {
                            ReadPairFacts(item, scope, contexts);
                        }
                    }

                    return ReadPairFacts(sequence.Items[^1], scope, contexts);
                case Expr.Catch caught when collectNumericPairCalls:
                    ReadPairFacts(caught.Operand, new(bindings, StringComparer.Ordinal), contexts);

                    return PairFacts.Unknown;
                case Expr.Try tried when collectNumericPairCalls:
                    var protectedFacts = ReadPairFacts(tried.Body, new(bindings, StringComparer.Ordinal), contexts);
                    PairFacts success = tried.Clauses.Count == 0 ? protectedFacts : ReadPairBranches(
                        tried.Clauses,
                        [protectedFacts],
                        bindings,
                        contexts
                    );
                    PairFacts caughtResult = ReadPairBranches(
                        tried.Catches,
                        [PairFacts.Unknown],
                        bindings,
                        contexts
                    );
                    if (tried.After is { } cleanup)
                    {
                        ReadPairFacts(cleanup, new(bindings, StringComparer.Ordinal), contexts);
                    }

                    // Cleanup can reject a successful result, but cannot change its term type.
                    return success & caughtResult & (PairFacts.Atom | PairFacts.Tuple | PairFacts.AtomOrTuple);
                case Expr.Case decision:
                    PairFacts selector = ReadPairFacts(decision.Value, bindings, contexts);

                    return ReadPairBranches(
                        decision.Clauses,
                        [selector],
                        bindings,
                        contexts
                    );
                case Expr.If decision:
                    return ReadPairBranches(
                        decision.Clauses,
                        [],
                        bindings,
                        contexts
                    );
                case Expr.Call { Module: null, DynamicRemote: false } call
                    when localFunctions.ContainsKey((call.Function, call.Arguments.Count)):
                    var arguments = call.Arguments.Select(argument => ReadPairFacts(argument, bindings, contexts)).ToArray();
                    if (activeNumericPairFlow is { } flow)
                    {
                        var signature = (call.Function, arguments.Length);
                        if (collectNumericPairCalls)
                        {
                            flow.Observe(signature, arguments);
                        }

                        return !owner.IsDeclaredNative(signature) && flow.Entries.TryGetValue(signature, out var entry)
                            ? entry.Result : PairFacts.Unknown;
                    }

                    var key = (call.Function, new string(arguments.Select(fact => (char)fact).ToArray()));
                    contexts.TryAdd(key, PairAnalysisTop);
                    if (owner.IsDeclaredNative((call.Function, call.Arguments.Count)))
                    {
                        return PairFacts.Unknown;
                    }

                    if (observePairCalls && call.Arguments.Count == 2
                        && ReadSignedOctetAccumulator(localFunctions[(call.Function, 2)]) is not null)
                    {
                        return contexts[key] | PairFacts.NonemptyList;
                    }

                    return contexts[key];
                case Expr.Call { Module: null or ErlangModuleNames.Module, DynamicRemote: false, Arguments.Count: 1 } call
                    when owner.ResolvesErlangBif(call):
                    if (observePairCalls || inferNonemptyPairLengths && call.Function == AutoImportNames.Length)
                    {
                        PairFacts argument = ReadPairFacts(call.Arguments[0], bindings, contexts);
                        if (call.Function == AutoImportNames.Length && (argument & PairFacts.NonemptyList) != 0)
                        {
                            return PairFacts.Positive;
                        }
                    }

                    return call.Function switch
                    {
                        "length" or "byte_size" => PairFacts.Natural,
                        AutoImportNames.ListToAtom or AutoImportNames.ListToExistingAtom
                            or AutoImportNames.BinaryToAtom or AutoImportNames.BinaryToExistingAtom when inferNumericPairs
                            => PairFacts.Atom,
                        AutoImportNames.Exit => PairAnalysisTop,
                        AutoImportNames.Error or AutoImportNames.Throw when collectNumericPairCalls => PairAnalysisTop,
                        _ => PairFacts.Unknown
                    };
                case Expr.Call
                {
                    Function: AutoImportNames.BinaryToAtom or AutoImportNames.BinaryToExistingAtom,
                    DynamicRemote: false, Arguments.Count: 2
                } conversion when inferNumericPairs && owner.ResolvesErlangBif(conversion):
                    foreach (Expr argument in conversion.Arguments)
                    {
                        ReadPairFacts(argument, bindings, contexts);
                    }

                    return PairFacts.Atom;
                case Expr.Call { Module: "lists", Function: "reverse", DynamicRemote: false, Arguments: [var value] }:
                    if (observePairCalls)
                    {
                        ReadPairFacts(value, bindings, contexts);
                    }

                    return PairFacts.ProperList;
                case Expr.Call
                {
                    Module: "lists", Function: "dropwhile", DynamicRemote: false,
                    Arguments: [var predicate, var list]
                }:
                    if (observePairCalls)
                    {
                        ReadPairFacts(predicate, bindings, contexts);
                    }

                    return ReadPairFacts(list, bindings, contexts) & PairFacts.ProperList;
                case Expr.Call call when observePairCalls:
                    foreach (var argument in call.Arguments)
                    {
                        ReadPairFacts(argument, bindings, contexts);
                    }

                    return PairFacts.Unknown;
                default:
                    if (observePairCalls)
                    {
                        foreach (var nested in LocalFunctionEntries.Walk(expression).OfType<Expr.Call>())
                        {
                            if (nested is { Module: null, DynamicRemote: false }
                                && localFunctions.ContainsKey((nested.Function, nested.Arguments.Count)))
                            {
                                if (activeNumericPairFlow is { } fallbackFlow)
                                {
                                    fallbackFlow.Observe((nested.Function, nested.Arguments.Count), new PairFacts[nested.Arguments.Count]);
                                }
                                else
                                {
                                    contexts.TryAdd((nested.Function, new string((char)PairFacts.Unknown, nested.Arguments.Count)),
                                        PairAnalysisTop);
                                }
                            }
                        }
                    }

                    return PairFacts.Unknown;
            }
        }

        private PairFacts ReadPairBranches(
            IReadOnlyList<Clause> clauses,
            IReadOnlyList<PairFacts> arguments,
            Dictionary<string, PairFacts> bindings,
            Dictionary<(string Function, string Arguments), PairFacts> contexts
        )
        {
            PairFacts facts = PairAnalysisTop;
            foreach (Clause clause in clauses)
            {
                var scope = new Dictionary<string, PairFacts>(bindings, StringComparer.Ordinal);
                for (int index = 0; index < arguments.Count; index++)
                {
                    BindPairFacts(clause.Patterns[index], arguments[index], scope);
                }
                if (observePairCalls && clause.Guard is { } guard)
                {
                    ReadPairFacts(guard, scope, contexts);
                    if (inferNumericPairs)
                    {
                        RefineNumericComparison(guard, scope, succeeded: true);
                        RefineEntryTypeGuard(guard, scope);
                    }
                }
                facts &= ReadPairFacts(clause.Body, scope, contexts);
                if (inferNumericPairs && clause.Guard is not null)
                {
                    if (arguments.Count == 0)
                    {
                        bindings = new(bindings, StringComparer.Ordinal);
                        RefineNumericComparison(clause.Guard, bindings, succeeded: false);
                    }
                    else
                    {
                        arguments = RefineFailedNumericClause(clause, bindings, arguments);
                    }
                }
            }

            return facts;
        }

        private void BindPairFacts(Pattern pattern, PairFacts facts, Dictionary<string, PairFacts> bindings)
        {
            if (pattern is Pattern.Variable { Name: not VariableScopeNames.Wildcard } variable)
            {
                bindings.TryAdd(variable.Name, facts);
            }
            else if (inferNonemptyPairLengths && pattern is AliasPattern alias
                && TryReadPatternAlias(alias, out var binding, out var shape)
                && shape is Pattern.List { Items.Count: > 0 })
            {
                BindPairFacts(binding, facts | PairFacts.NonemptyList, bindings);
            }
            else if (collectNumericPairCalls && pattern is AliasPattern tupleAlias
                && TryReadPatternAlias(tupleAlias, out var tupleBinding, out var tupleShape)
                && tupleShape is Pattern.Tuple)
            {
                // Entry tuple reuse forwards the checked tuple through its alias.
                BindPairFacts(tupleBinding, PairFacts.Tuple | PairFacts.AtomOrTuple, bindings);
            }
            else if (observeListArithmeticCalls && pattern is Pattern.List list)
            {
                PairFacts head = (facts & PairFacts.BitList) == PairFacts.BitList
                    ? PairFacts.BitValue : PairFacts.Unknown;
                foreach (var item in list.Items)
                {
                    BindPairFacts(item, head, bindings);
                }

                if (list.Tail is { } tail)
                {
                    BindPairFacts(tail, facts & PairFacts.BitList, bindings);
                }
            }
            else if (pattern is Pattern.Tuple tuple)
            {
                for (int index = 0; index < tuple.Items.Count; index++)
                {
                    PairFacts member = PairFacts.Unknown;
                    if (tuple.Items.Count == 2)
                    {
                        PairFacts atomField = index == 0 ? PairFacts.AtomInFirstPairField : PairFacts.AtomInSecondPairField;
                        if ((facts & atomField) != 0)
                        {
                            member = PairFacts.Atom;
                        }

                        if (index == 1)
                        {
                            member |= (facts & PairFacts.Length) != 0
                                ? (facts & PairFacts.PositiveLength) == PairFacts.PositiveLength ? PairFacts.Positive : PairFacts.Natural
                                : (facts & PairFacts.NumericLength) != 0 ? PairFacts.Numeric : PairFacts.Unknown;
                        }
                    }
                    BindPairFacts(tuple.Items[index], member, bindings);
                }
            }
            else if (pattern is BitPattern bits)
            {
                foreach (var segment in bits.Segments)
                {
                    PairFacts value = segment.Specification.Type == BitSegmentTypes.Integer
                        ? PairFacts.Integer : PairFacts.Unknown;
                    BindPairFacts(segment.Value, value, bindings);
                }
            }
        }

        private (int Label, Expr.Call Call, List<Atom> Tags) EmitDeferredEnum(
            Expr.Case decision,
            int failure,
            int result,
            int inputRegister = 0,
            int? continuation = null,
            int? deadTupleSlot = null
        )
        {
            var branches = decision.Clauses.SkipLast(1)
                .Select(clause => (Key: ((Pattern.Literal)clause.Patterns[0]).Value, Call: (Expr.Call)clause.Body))
                .OrderByDescending(branch => branch.Key, Comparer<Term>.Create(
                    (left, right) => TermOrder.Compare(left, right, exact: true)))
                .Select(branch => (branch.Key, branch.Call, Label: Label())).ToArray();
            int done = continuation ?? Label();
            owner.Op(SelectValue, XRegisterTag, inputRegister);
            owner.Operand(LabelTag, failure);
            owner.instructions.WriteByte(ExtendedListOperand);
            owner.Operand(BeamWire.UnsignedTag, branches.Length * 2);
            foreach (var branch in branches.Reverse())
            {
                owner.LiteralOperand(branch.Key);
                owner.Operand(LabelTag, branch.Label);
            }

            for (int index = 0; index < branches.Length; index++)
            {
                var branch = branches[index];
                Mark(branch.Label);
                var constants = new List<(int Destination, Term Value)>();
                for (int argument = 0; argument < branch.Call.Arguments.Count; argument++)
                {
                    if (!AttributeLiteral.TryNormalizeConstant(branch.Call.Arguments[argument], out Term value))
                    {
                        throw new NotSupportedException(Unsupported);
                    }
                    constants.Add((argument, value));
                }
                if (deadTupleSlot is int expired)
                {
                    owner.EmitOrderedTailMoves([], constants, expiredSlots: [expired]);
                }
                else
                {
                    owner.EmitIndependentCallMoves(constants);
                }

                owner.EmitCallLine(branch.Call, location);
                Call(branch.Call.Module, branch.Call.Function, branch.Call.Arguments.Count);
                if (result >= 0)
                {
                    owner.MoveRegister(
                        XRegisterTag,
                        0,
                        YRegisterTag,
                        result
                    );
                }
                if (continuation.HasValue || index + 1 < branches.Length)
                {
                    JumpTo(done);
                }
            }

            if (!continuation.HasValue)
            {
                Mark(done);
            }

            Clause fallback = decision.Clauses[^1];
            var error = ReadTaggedExit(fallback.Body, ((Pattern.Variable)fallback.Patterns[0]).Name)
                ?? throw new NotSupportedException(Unsupported);

            return (failure, error.Call, error.Tags);
        }

        private sealed record DeferredOptional(
            Atom First,
            Atom? Second,
            Term Default,
            Expr.Call Call
        );

        private static DeferredOptional? ReadDeferredOptional(Expr value, bool allowTable = false)
        {
            if (value is not Expr.Case { Value: Expr.Variable selector, Clauses: var clauses }
                || clauses.Count is not (2 or 3)
                || clauses[0] is not { Guard: null, Patterns: [Pattern.Literal { Value: Atom first }] }
                || clauses[^1] is not
                {
                    Guard: null, Patterns: [Pattern.Variable { Name: VariableScopeNames.Wildcard }],
                    Body: Expr.Call call
                }
                || !(call.Arguments is [Expr.Variable field, _] && field.Name == selector.Name
                    || allowTable && call.Arguments is [var initial, Expr.Variable data, var names, var tags]
                    && data.Name == selector.Name && AttributeLiteral.TryNormalizeConstant(initial, out _)
                    && AttributeLiteral.TryNormalizeConstant(names, out Term table) && IsClosedNamedNumberList(table)
                    && AttributeLiteral.TryNormalizeConstant(tags, out _))
                || !AttributeLiteral.TryNormalizeConstant(clauses[0].Body, out Term defaultPair))
            {
                return null;
            }

            if (clauses.Count == 2)
            {
                return new(
                    first,
                    null,
                    defaultPair,
                    call
                );
            }

            return clauses[1] is
            {
                Patterns: [Pattern.Variable { Name: VariableScopeNames.Wildcard }],
                Guard: Expr.Binary
                {
                    Operator: ErlangOperators.ExactEqual, Left: Expr.Variable checkedField,
                    Right: Expr.Literal { Value: Atom second }
                }, Body: var alternative
            }
                && checkedField.Name == selector.Name && first != second
                && AttributeLiteral.TryNormalizeConstant(alternative, out Term otherPair) && defaultPair.Equals(otherPair)
                ? new(
                    first,
                    second,
                    defaultPair,
                    call
                ) : null;
        }

        private void EmitDeferredOptional(
            DeferredOptional optional,
            int result,
            int? deadTupleSlot,
            int? inputSlot = null,
            int inputRegister = 0
        )
        {
            int absent = optional.Second is null ? 0 : Label();
            int encode = Label();
            int done = Label();
            if (optional.Second is { } second)
            {
                owner.Op(SelectValue, XRegisterTag, 0);
                owner.Operand(LabelTag, encode);
                owner.instructions.WriteByte(ExtendedListOperand);
                owner.Operand(BeamWire.UnsignedTag, 4);
                foreach (Atom tag in new[] { optional.First, second }.OrderBy(tag => tag,
                    Comparer<Atom>.Create((left, right) => TermOrder.Compare(left, right, exact: true))))
                {
                    owner.LiteralOperand(tag);
                    owner.Operand(LabelTag, absent);
                }
                Mark(absent);
            }
            else
            {
                owner.Op(ExactEqualTest, LabelTag, encode);
                owner.Operand(inputSlot.HasValue ? YRegisterTag : XRegisterTag, inputSlot ?? inputRegister);
                owner.LiteralOperand(optional.First);
            }
            owner.EmitConstant(optional.Default, Math.Max(result, 0), result < 0 ? XRegisterTag : YRegisterTag);
            JumpTo(done);

            Mark(encode);
            var call = optional.Call;
            if (call.Arguments is [var first, _, var names, var tags])
            {
                if (!AttributeLiteral.TryNormalizeConstant(first, out Term seed)
                    || !AttributeLiteral.TryNormalizeConstant(names, out Term table)
                    || !AttributeLiteral.TryNormalizeConstant(tags, out Term suffix))
                {
                    throw new NotSupportedException(Unsupported);
                }

                owner.EmitOrderedTailMoves(
                    inputSlot.HasValue || inputRegister == 1 ? [] : [(1, inputRegister)],
                    [(0, seed), (2, table), (3, suffix)],
                    inputSlot is int saved ? [(1, saved)] : [],
                    deadTupleSlot is int expired ? [expired] : null
                );
            }
            else
            {
                if (inputRegister != 0)
                {
                    owner.MoveRegister(
                        XRegisterTag,
                        inputRegister,
                        XRegisterTag,
                        0
                    );
                }
                owner.EmitConstant(call.Arguments[1], 1);
                if (inputSlot is int input)
                {
                    Load(input, 0);
                }
                if (deadTupleSlot is int slot)
                {
                    owner.InitStackSlot(slot);
                }
            }

            owner.EmitCallLine(call, location);
            Call(call.Module, call.Function, call.Arguments.Count);
            if (result >= 0)
            {
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    YRegisterTag,
                    result
                );
            }
            Mark(done);
        }

        private void EmitFirstProjectedPairArguments(Expr.Call call)
        {
            for (int index = call.Arguments.Count - 1; index > 1; index--)
            {
                owner.EmitConstant(call.Arguments[index], index);
            }

            owner.MoveToX0(XRegisterTag, 1);
            owner.EmitConstant(call.Arguments[1], 1);
        }

        private void EmitDeferredPairCallConstants(Expr.Call call)
        {
            for (int index = call.Arguments.Count - 1; index > 0; index--)
            {
                owner.EmitConstant(call.Arguments[index], index);
            }
        }

        private int? DeferredField(Expr value, Dictionary<string, int> fields, HashSet<string> bound)
        {
            if (value is Expr.Call { Module: null, DynamicRemote: false, Arguments: [Expr.Variable field, ..] } call
                && (call.Arguments is [_, var literal] && AttributeLiteral.TryNormalizeConstant(literal, out _)
                    || call.Arguments is [_, var names, var tags] && AttributeLiteral.TryNormalizeConstant(names, out Term table)
                        && IsClosedNamedNumberList(table) && AttributeLiteral.TryNormalizeConstant(tags, out _)))
            {
                return fields.TryGetValue(field.Name, out int fieldIndex) ? fieldIndex : null;
            }
            if (value is Expr.Case { Value: Expr.Variable selector } decision
                && decision.Clauses.Count >= 3
                && decision.Clauses[^1] is { Guard: null, Patterns: [Pattern.Variable key] } fallback
                && !fields.ContainsKey(key.Name) && !bound.Contains(key.Name)
                && ReadTaggedExit(fallback.Body, key.Name) is not null
                && decision.Clauses.SkipLast(1).All(branch => branch is
                {
                    Guard: null, Patterns: [Pattern.Literal { Value: Atom }],
                    Body: Expr.Call { Module: null, DynamicRemote: false } call
                }
                    && call.Arguments.All(argument => AttributeLiteral.TryNormalizeConstant(argument, out _)))
                && decision.Clauses.SkipLast(1).Select(branch => ((Pattern.Literal)branch.Patterns[0]).Value)
                    .Distinct().Count() == decision.Clauses.Count - 1)
            {
                return fields.TryGetValue(selector.Name, out int fieldIndex) ? fieldIndex : null;
            }

            return null;
        }

        private void EmitGeneralFrame(int arity, int initializedByMoves = 0, int? slots = null)
        {
            int size = slots ?? frameSize;
            EmitFrameAllocation(arity, size);
            EmitFrameInitialization(0, size - initializedByMoves);
        }

        private void EmitFrameAllocation(int arity, int size, int heapWords = 0)
        {
            owner.Op(heapWords == 0 ? Allocate : AllocateHeap, BeamWire.UnsignedTag, size);
            if (heapWords != 0)
            {
                owner.Operand(BeamWire.UnsignedTag, heapWords);
            }
            owner.Operand(BeamWire.UnsignedTag, arity);
        }

        private void EmitFrameInitialization(int first, int end, int? leading = null)
        {
            int count = Math.Max(0, end - first) + (leading.HasValue ? 1 : 0);
            if (count == 0)
            {
                return;
            }

            owner.instructions.WriteByte(InitYRegisters);
            owner.instructions.WriteByte(ExtendedListOperand);
            owner.Operand(BeamWire.UnsignedTag, count);
            if (leading is int slot)
            {
                owner.Operand(YRegisterTag, slot);
            }

            for (int index = first; index < end; index++)
            {
                owner.Operand(YRegisterTag, index);
            }
        }

        private bool TryEmitLiteralEncoder(FunctionDefinition function)
        {
            if (function.Arity != 2 || function.Clauses.Count < 3
                || function.Clauses[^1] is not
                {
                    Guard: null,
                    Patterns: [Pattern.Variable key, Pattern.Variable { Name: VariableScopeNames.Wildcard }]
                } fallback
                || ReadTaggedExit(fallback.Body, key.Name) is not { } error)
            {
                return false;
            }

            var branches = new List<(Atom Key, Term Payload, Integer Length, int Entry)>();
            var keys = new HashSet<string>(StringComparer.Ordinal);
            foreach (Clause clause in function.Clauses.SkipLast(1))
            {
                if (clause is not
                    {
                        Guard: null, Patterns: [Pattern.Literal { Value: Atom atom }, Pattern.Variable tag],
                        Body: Expr.Call
                        {
                            Module: null, DynamicRemote: false,
                            Arguments: [Expr.Variable forwarded, var payload, Expr.Literal { Value: Integer length }]
                        } call
                    }
                    || forwarded.Name != tag.Name || tag.Name == VariableScopeNames.Wildcard
                    || !keys.Add(atom.Name) || !entries.TryGetValue((call.Function, 3), out int entry)
                    || !AttributeLiteral.TryNormalizeConstant(payload, out Term constant))
                {
                    return false;
                }
                branches.Add((atom, constant, length, entry));
            }

            var ordered = branches.OrderByDescending(branch => branch.Key, Comparer<Atom>.Create(
                    (left, right) => TermOrder.Compare(left, right, exact: true)))
                .Select(branch => (Branch: branch, Label: Label())).ToArray();
            int failure = Label();
            owner.Op(SelectValue, XRegisterTag, 0);
            owner.Operand(LabelTag, failure);
            owner.instructions.WriteByte(ExtendedListOperand);
            owner.Operand(BeamWire.UnsignedTag, ordered.Length * 2);
            foreach (var item in ordered.Reverse())
            {
                owner.LiteralOperand(item.Branch.Key);
                owner.Operand(LabelTag, item.Label);
            }
            foreach (var item in ordered)
            {
                Mark(item.Label);
                owner.EmitConstant(item.Branch.Length, 2);
                owner.MoveRegister(
                    XRegisterTag,
                    1,
                    XRegisterTag,
                    0
                );
                owner.EmitConstant(item.Branch.Payload, 1);
                owner.Op(TailLocalCall, BeamWire.UnsignedTag, 3);
                owner.Operand(LabelTag, item.Branch.Entry);
            }
            Mark(failure);
            EmitTaggedExit(
                error.Call,
                error.Tags,
                location,
                framed: false
            );

            return true;
        }

        private bool TryEmitProjectedChoice(FunctionDefinition function)
        {
            if (function.Clauses is not [var clause] || clause is not
                {
                    Guard: null, Patterns: [Pattern.Variable input, Pattern.Variable saved],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match
                        {
                            Pattern: Pattern.Tuple { Items: [Pattern.Variable bytes, Pattern.Variable size] },
                            Value: Expr.Case decision
                        } projection,
                        Expr.Call
                        {
                            Module: null, DynamicRemote: false,
                            Arguments: [Expr.Variable forwarded, Expr.Variable data, Expr.Variable length]
                        } tail]
                    }
                }
                || !DistinctBindings(
                    input,
                    saved,
                    bytes,
                    size
                )
                || forwarded.Name != saved.Name || data.Name != bytes.Name || length.Name != size.Name
                || !IsElementOf(decision.Value, 1, input.Name)
                || !entries.TryGetValue((tail.Function, 3), out int tailEntry)
                || decision.Clauses.Count < 2
                || decision.Clauses[^1] is not { Guard: null, Patterns: [Pattern.Variable key] } fallback
                || !DistinctBindings(input, saved, key)
                || ReadTaggedExit(fallback.Body, key.Name) is not { } error)
            {
                return false;
            }

            var branches = new List<(Atom Key, Expr.Call Call, Term[] Constants, int Entry, string? Module, bool KnownPair)>();
            var enumerations = new Dictionary<Atom, Expr.Case>();
            var keys = new HashSet<string>(StringComparer.Ordinal);
            foreach (Clause branch in decision.Clauses.SkipLast(1))
            {
                if (branch is
                    {
                        Guard: null, Patterns: [Pattern.Literal { Value: Atom option }],
                        Body: Expr.Case { Value: Expr.Call member } nested
                    })
                {
                    if (decision.Clauses.Count < 3 || !CanEmitClosedTryTuple(function)
                        || !keys.Add(option.Name) || !IsElementOf(member, 2, input.Name)
                        || !owner.ResolvesErlangBif(member) || !owner.ResolvesErlangBif((Expr.Call)decision.Value)
                        || !IsDecoderIntrinsic(error.Call)
                        || ReadPairEnumerationArms(nested, new HashSet<string>(StringComparer.Ordinal)
                            { input.Name, saved.Name }) is not { } enumeration
                        || enumeration.Branches.Any(arm => !HasOrdinaryClosedTryTarget(arm.Call)))
                    {
                        return false;
                    }

                    enumerations.Add(option, nested);
                    branches.Add((option, member, [], 0, null, true));
                    continue;
                }

                if (branch is not
                    {
                        Guard: null, Patterns: [Pattern.Literal { Value: Atom atom }],
                        Body: Expr.Call { DynamicRemote: false, Arguments: [var projected, ..] and var arguments } call
                    }
                    || !keys.Add(atom.Name) || !IsElementOf(projected, 2, input.Name)
                    || arguments.Count is not (2 or 3)
                    || !TryResolveOrdinaryCallTarget(call, out string? module) || module == ErlangModuleNames.Module)
                {
                    return false;
                }
                var constants = new Term[arguments.Count - 1];
                for (int index = 0; index < constants.Length; index++)
                {
                    if (!AttributeLiteral.TryNormalizeConstant(arguments[index + 1], out Term constant))
                    {
                        return false;
                    }

                    constants[index] = constant;
                }

                if (constants.Length == 2 && !IsClosedNamedNumberList(constants[0]))
                {
                    return false;
                }

                int entry = 0;
                if (module is null && !entries.TryGetValue((call.Function, call.Arguments.Count), out entry))
                {
                    return false;
                }

                bool knownPair = module is null && ReturnsTuple(
                    call,
                    2,
                    [],
                    exact: true
                );
                branches.Add((atom, call, constants, entry, module, knownPair));
            }

            if (enumerations.Count > 0 && branches.Any(branch => !enumerations.ContainsKey(branch.Key)
                && !owner.ResolvesErlangBif((Expr.Call)branch.Call.Arguments[0])))
            {
                return false;
            }

            if (branches is [var single])
            {
                return (single.KnownPair || single.Module is not null) && single.Constants is [var constant] && TryEmitSingleProjectedChoice(
                    function,
                    decision,
                    (single.Key, single.Call with { Module = single.Module }, constant),
                    tailEntry,
                    error
                );
            }

            var ordered = branches.OrderByDescending(branch => branch.Key, Comparer<Atom>.Create(
                    (left, right) => TermOrder.Compare(left, right, exact: true)))
                .Select(branch => (Branch: branch, Label: Label())).ToArray();
            int done = Label();
            int failure = Label();
            bool returnedTupleRequiresCheck = branches.Any(branch => !branch.KnownPair);
            int malformed = returnedTupleRequiresCheck ? Label() : 0;
            bool emptyTag = AlwaysCalledWithEmptySecondArgument(function);
            bool keepNilArgument = emptyTag && branches.Any(branch => branch.Constants is [Nil]);
            int frameSlots = emptyTag ? 0 : 1;
            int selector = emptyTag && !keepNilArgument ? 1 : 2;
            int live = selector + 1;
            int element = owner.Import(ErlangModuleNames.Module, "element", 2);
            owner.EmitCallLine((Expr.Call)decision.Value, location);
            EmitChoiceElement(element, 1, selector);
            owner.Op(Allocate, BeamWire.UnsignedTag, frameSlots);
            owner.Operand(BeamWire.UnsignedTag, live);
            if (!emptyTag)
            {
                owner.MoveRegister(
                    XRegisterTag,
                    1,
                    YRegisterTag,
                    0
                );
            }
            owner.Op(SelectValue, XRegisterTag, selector);
            owner.Operand(LabelTag, failure);
            owner.instructions.WriteByte(ExtendedListOperand);
            owner.Operand(BeamWire.UnsignedTag, ordered.Length * 2);
            foreach (var item in ordered.Reverse())
            {
                owner.LiteralOperand(item.Branch.Key);
                owner.Operand(LabelTag, item.Label);
            }
            for (int index = 0; index < ordered.Length; index++)
            {
                var item = ordered[index];
                Mark(item.Label);
                // element/2 can still raise on a one-tuple. Its source position
                // precedes the call site and may refer to a different line.
                var projectionCall = enumerations.ContainsKey(item.Branch.Key)
                    ? item.Branch.Call : (Expr.Call)item.Branch.Call.Arguments[0];
                owner.EmitCallLine(projectionCall, location);
                EmitChoiceElement(element, 2, 0);
                if (enumerations.TryGetValue(item.Branch.Key, out var enumeration))
                {
                    var rejected = EmitDeferredEnum(
                        enumeration,
                        Label(),
                        -1,
                        continuation: done
                    );
                    Mark(rejected.Label);
                    EmitTaggedExit(
                        rejected.Call,
                        rejected.Tags,
                        location,
                        framed: true,
                        frameSlots: frameSlots
                    );
                    continue;
                }

                var constants = item.Branch.Constants;
                for (int option = constants.Length - 1; option >= 0; option--)
                {
                    if (!keepNilArgument || constants is not [Nil])
                    {
                        owner.EmitConstant(constants[option], option + 1);
                    }
                }

                owner.EmitCallLine(item.Branch.Call, CallLocation(projectionCall, location));
                int arity = item.Branch.Call.Arguments.Count;
                if (item.Branch.Module is { } module)
                {
                    Call(module, item.Branch.Call.Function, arity);
                }
                else
                {
                    owner.EmitFieldCall(arity, item.Branch.Entry);
                }

                if (index + 1 < ordered.Length)
                {
                    JumpTo(done);
                }
            }

            Mark(done);
            if (returnedTupleRequiresCheck)
            {
                owner.EmitTupleCheck(0, 2, malformed);
            }

            owner.EmitTupleElement(0, 1);
            owner.EmitTupleElement(1, 2);
            if (emptyTag)
            {
                owner.EmitConstant(Term.List(), 0);
            }
            else
            {
                owner.MoveRegister(
                    YRegisterTag,
                    0,
                    XRegisterTag,
                    0
                );
            }
            owner.Op(TailLocalCallWithFrame, BeamWire.UnsignedTag, 3);
            owner.Operand(LabelTag, tailEntry);
            owner.Operand(BeamWire.UnsignedTag, frameSlots);
            Mark(failure);
            EmitTaggedExit(
                error.Call,
                error.Tags,
                location,
                framed: true,
                live: live,
                source: selector,
                frameSlots: frameSlots
            );

            if (returnedTupleRequiresCheck)
            {
                Mark(malformed);
                var previous = location;
                owner.EmitArithmeticLine(projection.SourceLine, ref previous);
                owner.Op(BadMatch, XRegisterTag, 0);
            }

            return true;
        }

        private bool AlwaysCalledWithEmptySecondArgument(FunctionDefinition function)
        {
            if (owner.exportedFunctions.Contains((function.Name, function.Arity)))
            {
                return false;
            }

            bool called = false;
            var expressions = localFunctions.Values
                .SelectMany(definition => LocalFunctionEntries.ClauseExpressions(definition.Clauses))
                .SelectMany(LocalFunctionEntries.Walk);
            foreach (Expr expression in expressions)
            {
                if (expression is Expr.FunctionReference reference
                    && reference.Name == function.Name && reference.Arity == function.Arity)
                {
                    return false;
                }

                if (expression is Expr.Call { Module: null, DynamicRemote: false, Arguments: [_, var tag] } call
                    && call.Function == function.Name)
                {
                    if (!AttributeLiteral.TryNormalizeConstant(tag, out Term value) || value is not Nil)
                    {
                        return false;
                    }
                    called = true;
                }
            }

            return called;
        }

        private bool IsElementOf(Expr expression, int index, string variable) =>
            expression is Expr.Call
            {
                Function: "element", Module: null or ErlangModuleNames.Module,
                DynamicRemote: false, Arguments: [Expr.Literal { Value: Integer position }, Expr.Variable tuple]
            } call
            && position.Value == index && tuple.Name == variable
            && (call.Module is not null || !entries.ContainsKey(("element", 2)));

        private void EmitChoiceElement(int import, int index, int destination)
        {
            owner.Op(BifTwo, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, import);
            owner.Operand(BeamWire.IntegerTag, index);
            if (index == 1)
            {
                owner.Operand(XRegisterTag, 0);
            }
            else
            {
                owner.EmitTypedRegister(0, TupleTypeBits);
            }
            owner.Operand(XRegisterTag, destination);
        }

        private (byte Opcode, int Register)? ReadRegisterTypeGuard(Clause clause, bool allowList = false)
        {
            if (!HasUnconditionalParameters(clause)
                || clause.Guard is not Expr.Call
                {
                    Function: "is_atom" or "is_integer" or "is_list", DynamicRemote: false,
                    Module: null or ErlangModuleNames.Module, Arguments: [Expr.Variable tested]
                } guard
                || !allowList && guard.Function == "is_list"
                || guard.Module is null && entries.ContainsKey((guard.Function, 1)))
            {
                return null;
            }

            for (int index = 0; index < clause.Patterns.Count; index++)
            {
                if (clause.Patterns[index] is Pattern.Variable binding && binding.Name == tested.Name)
                {
                    return (TypeGuardOpcode(guard), index);
                }
            }

            return null;
        }

        private bool TryEmitGuardedConstantReturns(FunctionDefinition function)
        {
            var branches = new List<(byte Opcode, int Register, Term Value)>();
            foreach (Clause clause in function.Clauses)
            {
                Expr result = clause.Body;
                if (result is Expr.Sequence sequence && sequence.Items.SkipLast(1).All(item => item is Expr.Literal))
                {
                    result = sequence.Items[^1];
                }

                if (ReadRegisterTypeGuard(clause) is not { } guard || result is not Expr.Literal literal)
                {
                    return false;
                }

                branches.Add((guard.Opcode, guard.Register, literal.Value));
            }

            int functionInfo = owner.nextLabel - 2;
            for (int index = 0; index < branches.Count; index++)
            {
                var (opcode, register, value) = branches[index];
                bool last = index == branches.Count - 1;
                int failure = last ? functionInfo : Label();
                owner.Op(opcode, LabelTag, failure);
                owner.Operand(XRegisterTag, register);
                owner.EmitConstant(value, 0);
                owner.instructions.WriteByte(Return);
                if (!last)
                {
                    Mark(failure);
                }
            }

            return true;
        }

        private bool TryEmitRepeatedArgumentReturns(FunctionDefinition function)
        {
            if (function.Clauses is not
                [
                { Guard: null, Patterns: [Pattern.Variable left, Pattern.Variable right] } first,
                { Guard: null } fallback
                ]
                || left.Name == VariableScopeNames.Wildcard || left.Name != right.Name
                || !HasUnconditionalParameters(fallback)
                || !AttributeLiteral.TryNormalizeConstant(first.Body, out Term equal)
                || !AttributeLiteral.TryNormalizeConstant(fallback.Body, out Term unequal))
            {
                return false;
            }

            int failure = Label();
            owner.Op(ExactEqualTest, LabelTag, failure);
            owner.Operand(XRegisterTag, 1);
            owner.Operand(XRegisterTag, 0);
            owner.EmitConstant(equal, 0);
            owner.instructions.WriteByte(Return);
            Mark(failure);
            owner.EmitConstant(unequal, 0);
            owner.instructions.WriteByte(Return);

            return true;
        }

        private bool TryEmitLiteralConstantReturn(FunctionDefinition function)
        {
            if (function.Clauses is not [{ Guard: null } clause]
                || !AttributeLiteral.TryNormalizeConstant(clause.Body, out Term result))
            {
                return false;
            }

            var names = new HashSet<string>(StringComparer.Ordinal);
            var tests = new List<(int Register, Term Value)>();
            for (int index = 0; index < clause.Patterns.Count; index++)
            {
                switch (clause.Patterns[index])
                {
                    case Pattern.Variable { Name: VariableScopeNames.Wildcard }:
                        break;
                    case Pattern.Variable variable when names.Add(variable.Name):
                        break;
                    case Pattern.Literal { Value: Atom or Integer or Nil } literal:
                        tests.Add((index, literal.Value));
                        break;
                    default:
                        return false;
                }
            }

            if (tests.Count == 0)
            {
                return false;
            }

            int failure = owner.nextLabel - 2;
            foreach (var (register, value) in tests)
            {
                owner.Op(ExactEqualTest, LabelTag, failure);
                owner.Operand(XRegisterTag, register);
                owner.LiteralOperand(value);
            }

            owner.EmitConstant(result, 0);
            owner.instructions.WriteByte(Return);

            return true;
        }

        private bool TryEmitNilArgumentReturn(FunctionDefinition function)
        {
            if (function.Clauses is not [{ Guard: null, Body: Expr.Variable result } clause])
            {
                return false;
            }

            var names = new HashSet<string>(StringComparer.Ordinal);
            int nilRegister = -1;
            int returnRegister = -1;
            for (int index = 0; index < clause.Patterns.Count; index++)
            {
                switch (clause.Patterns[index])
                {
                    case Pattern.List { Items.Count: 0, Tail: null } or Pattern.Literal { Value: Nil } when nilRegister < 0:
                        nilRegister = index;
                        break;
                    case Pattern.Variable { Name: VariableScopeNames.Wildcard }:
                        break;
                    case Pattern.Variable variable when names.Add(variable.Name):
                        if (variable.Name == result.Name)
                        {
                            returnRegister = index;
                        }
                        break;
                    default:
                        return false;
                }
            }

            if (nilRegister < 0 || returnRegister < 0)
            {
                return false;
            }

            owner.EmitNilTest(XRegisterTag, nilRegister, owner.nextLabel - 2);
            if (returnRegister != 0)
            {
                owner.MoveToX0(XRegisterTag, returnRegister);
            }
            owner.instructions.WriteByte(Return);

            return true;
        }

        private bool TryEmitLiteralPatternTailCall(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null,
                    Patterns: [Pattern.Literal { Value: Atom }],
                    Body: Expr.Sequence
                    {
                        Items: [
                    Expr.Match { Pattern: Pattern.Variable binding, Value: var value },
                    Expr.Call { Module: not (null or ErlangModuleNames.Module), DynamicRemote: false } call
                ]
                    }
                } clause]
                || binding.Name == VariableScopeNames.Wildcard
                || !AttributeLiteral.TryNormalizeConstant(value, out Term constant))
            {
                return false;
            }

            var bindings = new Dictionary<string, Term>(StringComparer.Ordinal) { [binding.Name] = constant };
            var arguments = new List<Expr>(call.Arguments.Count);
            foreach (Expr argument in call.Arguments)
            {
                if (!AttributeLiteral.TryNormalizeConstant(argument, out Term literal, bindings))
                {
                    return false;
                }

                arguments.Add(new Expr.Literal(literal));
            }

            Expr.Call tail = call with { Arguments = arguments };
            owner.EmitLiteralTest(clause, owner.nextLabel - 2);
            owner.EmitCall(
                clause with { Body = tail },
                location,
                tail,
                entries
            );

            return true;
        }

        private bool TryEmitGuardedRemoteTailCall(FunctionDefinition function)
        {
            if (function.Clauses is not [var clause]
                || ReadRegisterTypeGuard(clause, allowList: true) is not { Opcode: IsAtom or IsList } guard
                || clause.Body is not Expr.Call
                {
                    Module: not (null or ErlangModuleNames.Module), DynamicRemote: false
                } tail
                || tail.Arguments.Any(argument => argument is not Expr.Variable
                    && !AttributeLiteral.TryNormalizeConstant(argument, out _)))
            {
                return false;
            }

            int functionInfo = owner.nextLabel - 2;
            owner.Op(guard.Opcode, LabelTag, functionInfo);
            owner.Operand(XRegisterTag, guard.Register);
            owner.EmitCall(
                clause,
                location,
                tail,
                entries
            );

            return true;
        }

        private bool TryEmitGuardedIntegerForward(FunctionDefinition function)
        {
            if (function.Arity != 2 || function.Clauses is not [var success, var fallback]
                || success is not
                {
                    Patterns: [Pattern.Variable value, Pattern.Variable saved],
                    Guard: Expr.Call
                    {
                        Function: "is_integer", Module: null or ErlangModuleNames.Module,
                        DynamicRemote: false, Arguments: [Expr.Variable tested]
                    } guard,
                    Body: Expr.Call
                    {
                        Module: null, DynamicRemote: false,
                        Arguments: [Expr.Variable forwarded, Expr.Call
                        {
                            Module: null, DynamicRemote: false,
                            Arguments: [Expr.Variable input]
                        } convert]
                    } tail
                }
                || fallback is not { Guard: null, Patterns: [Pattern.Variable rejected, Pattern.Variable { }] }
                || !HasUnconditionalParameters(fallback) || !DistinctBindings(value, saved)
                || tested.Name != value.Name || input.Name != value.Name || forwarded.Name != saved.Name
                || guard.Module is null && entries.ContainsKey(("is_integer", 1))
                || ReadTaggedExit(fallback.Body, rejected.Name) is not { } error
                || !entries.TryGetValue((convert.Function, 1), out int convertEntry)
                || !entries.TryGetValue((tail.Function, 2), out int tailEntry))
            {
                return false;
            }

            int failure = Label();
            owner.Op(IsInteger, LabelTag, failure);
            owner.Operand(XRegisterTag, 0);
            owner.Op(Allocate, BeamWire.UnsignedTag, 1);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.MoveRegister(
                XRegisterTag,
                1,
                YRegisterTag,
                0
            );
            owner.EmitCallLine(convert, location);
            owner.Op(LocalCall, BeamWire.UnsignedTag, 1);
            owner.Operand(LabelTag, convertEntry);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            owner.MoveRegister(
                YRegisterTag,
                0,
                XRegisterTag,
                0
            );
            owner.Op(TailLocalCallWithFrame, BeamWire.UnsignedTag, 2);
            owner.Operand(LabelTag, tailEntry);
            owner.Operand(BeamWire.UnsignedTag, 1);

            Mark(failure);
            EmitTaggedExit(
                error.Call,
                error.Tags,
                location,
                framed: false
            );

            return true;
        }

        private bool TryEmitMeasuredEncoder(FunctionDefinition function)
        {
            if (function.Arity != 2 || function.Clauses is not [var first, var second]
                || ReadMeasuredBranch(first, "is_binary", "byte_size") is not { } binary
                || ReadMeasuredBranch(second, second.Guard is null ? null : "is_list", "length") is not { } list)
            {
                return false;
            }

            int functionInfo = owner.nextLabel - 2;
            int fallback = Label();
            EmitMeasuredTail(
                binary.Measure,
                binary.Entry,
                IsBinary,
                MatchableTypeBits,
                fallback
            );
            Mark(fallback);
            const int listTypeBits = (1 << 2) | (1 << 7); // BEAM_TYPE_CONS | BEAM_TYPE_NIL
            EmitMeasuredTail(
                list.Measure,
                list.Entry,
                second.Guard is null ? null : IsList,
                second.Guard is null ? 0 : listTypeBits,
                functionInfo
            );

            return true;
        }

        private (Expr.Call Measure, int Entry)? ReadMeasuredBranch(Clause clause, string? guardName, string measureName)
        {
            if (clause is not
                {
                    Patterns: [Pattern.Variable value, Pattern.Variable tag],
                    Body: Expr.Call
                    {
                        Module: null, DynamicRemote: false, Arguments:
                        [Expr.Variable first, Expr.Variable second, Expr.Call
                        {
                            Module: null or ErlangModuleNames.Module, DynamicRemote: false,
                            Arguments: [Expr.Variable measured]
                        } measure]
                    } call
                }
                || !DistinctBindings(value, tag) || first.Name != tag.Name || second.Name != value.Name
                || measured.Name != value.Name || measure.Function != measureName || !owner.ResolvesErlangBif(measure)
                || !entries.TryGetValue((call.Function, 3), out int entry))
            {
                return null;
            }

            if (guardName is null)
            {
                return clause.Guard is null ? (measure, entry) : null;
            }

            return clause.Guard is Expr.Call { DynamicRemote: false, Arguments: [Expr.Variable tested] } guard
                && tested.Name == value.Name && guard.Function == guardName && owner.ResolvesErlangBif(guard)
                ? (measure, entry)
                : null;
        }

        private void EmitMeasuredTail(
            Expr.Call measure,
            int entry,
            byte? test,
            int typeBits,
            int failure,
            bool nilTag = false
        )
        {
            if (test is byte entryTest)
            {
                owner.Op(entryTest, LabelTag, failure);
                owner.Operand(XRegisterTag, 0);
            }

            owner.EmitCallLine(measure, location);
            owner.Op(GcBifOne, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, nilTag ? 1 : 2);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, measure.Function, 1));
            if (typeBits == 0)
            {
                owner.Operand(XRegisterTag, 0);
            }
            else
            {
                owner.EmitTypedRegister(0, typeBits, unit: test == IsBinary ? BitSyntaxDefaults.BinaryUnit : null);
            }

            owner.Operand(XRegisterTag, 2);
            if (nilTag)
            {
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    1
                );
                owner.EmitConstant(Nil.Value, 0);
            }
            else
            {
                owner.Op(Swap, XRegisterTag, 0);
                owner.Operand(XRegisterTag, 1);
            }

            owner.Op(TailLocalCall, BeamWire.UnsignedTag, 3);
            owner.Operand(LabelTag, entry);
        }

        private bool TryEmitSignedDecode(FunctionDefinition function)
        {
            if (function.Clauses is not [var clause] || !HasUnconditionalParameters(clause)
                || clause is not
                {
                    Guard: null, Patterns: [Pattern.Variable first, Pattern.Variable second],
                    Body: Expr.Sequence
                    {
                        Items:
                        [
                            Expr.Match
                        {
                            Pattern: Pattern.Variable bytes, Value: Expr.Call
                            { Module: null, DynamicRemote: false, Arguments: [Expr.Variable a, Expr.Variable b] } read
                        },
                            Expr.Match
                        {
                            Pattern: Pattern.Variable length, Value: Expr.Call
                            {
                                Module: null or ErlangModuleNames.Module, DynamicRemote: false, Function: "byte_size",
                                Arguments: [Expr.Variable measured]
                            } measure
                        },
                            Expr.Match
                        {
                            Pattern: BitPattern
                            {
                                Segments:
                                [
                                    {
                                        Value: Pattern.Variable number, Specification:
                                        {
                                            Type: BitSegmentTypes.Integer,
                                            Unit: BitSyntaxDefaults.BinaryUnit, Signed: true, Endian: BitByteOrders.Big,
                                            Size: Expr.Variable width
                                        }
                                    }]
                            }, Value: Expr.Variable matched
                        } match,
                            Expr.Variable result
                        ]
                    }
                }
                || a.Name != first.Name || b.Name != second.Name
                || measured.Name != bytes.Name || matched.Name != bytes.Name
                || width.Name != length.Name || number.Name != result.Name
                || !DistinctBindings(
                    first,
                    second,
                    bytes,
                    length,
                    number
                )
                || measure.Module is null && entries.ContainsKey(("byte_size", 1))
                || !entries.TryGetValue((read.Function, 2), out int target))
            {
                return false;
            }

            int failure = Label();
            owner.Op(Allocate, BeamWire.UnsignedTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.EmitCallLine(read, location);
            owner.EmitFieldCall(2, target);
            owner.EmitCallLine(measure, CallLocation(read, location));
            owner.Op(GcBifOne, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 1);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, "byte_size", 1));
            owner.Operand(XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);

            // Successful byte_size proves the input is a bitstring.
            owner.Op(StartBinaryMatchKnown, AtomTag, owner.Intern("no_fail"));
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(XRegisterTag, 2);
            owner.Op(GetBinaryInteger, LabelTag, failure);
            owner.EmitTypedRegister(2, MatchableTypeBits);
            owner.Operand(BeamWire.UnsignedTag, 3);
            owner.EmitTypedRegister(
                1,
                IntegerTypeBits,
                0,
                MaximumBitSize
            );
            owner.Operand(BeamWire.UnsignedTag, BitSyntaxDefaults.BinaryUnit);
            owner.Operand(BeamWire.UnsignedTag, 4); // signed, big-endian
            owner.Operand(XRegisterTag, 1);
            owner.Op(BinaryMatch, LabelTag, failure);
            owner.Operand(XRegisterTag, 2);
            owner.instructions.WriteByte(ExtendedListOperand);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.Operand(AtomTag, owner.Intern("ensure_exactly"));
            owner.Operand(BeamWire.UnsignedTag, 0);
            owner.MoveRegister(
                XRegisterTag,
                1,
                XRegisterTag,
                0
            );
            owner.EmitFrameReturn(0);

            Mark(failure);
            var previous = CallLocation(measure, location);
            owner.EmitArithmeticLine(match.SourceLine, ref previous);
            owner.Op(BadMatch, XRegisterTag, 0);

            return true;
        }

        private bool TryForwardingDispatch(FunctionDefinition function, out bool fallbackEmitted)
        {
            fallbackEmitted = false;
            if (function.Arity != 2 || function.Clauses.Count < 3
                || function.Clauses[^1] is not { Guard: null, Patterns: [Pattern.Variable first, Pattern.Variable second] }
                || first.Name == second.Name)
            {
                return false;
            }

            var destinations = new SortedDictionary<string, int>(StringComparer.Ordinal);
            foreach (Clause clause in function.Clauses.SkipLast(1))
            {
                if (clause is not
                    {
                        Guard: null,
                        Patterns: [Pattern.Literal { Value: Atom key }, Pattern.Variable argument],
                        Body: Expr.Call { Module: null, DynamicRemote: false, Arguments: [Expr.Variable input] } call
                    }
                    || argument.Name == VariableScopeNames.Wildcard || argument.Name != input.Name
                    || !entries.TryGetValue((call.Function, 1), out int entry)
                    || !destinations.TryAdd(key.Name, entry))
                {
                    return false;
                }
            }

            var branches = destinations.Reverse().Select(pair => (pair.Key, pair.Value, Label: Label())).ToArray();
            int fallback = Label();
            owner.Op(SelectValue, XRegisterTag, 0);
            owner.Operand(LabelTag, fallback);
            owner.instructions.WriteByte(ExtendedListOperand);
            owner.Operand(BeamWire.UnsignedTag, branches.Length * 2);
            foreach (var branch in branches.Reverse())
            {
                owner.Operand(AtomTag, owner.Intern(branch.Key));
                owner.Operand(LabelTag, branch.Label);
            }
            foreach (var branch in branches)
            {
                Mark(branch.Label);
                owner.MoveRegister(
                    XRegisterTag,
                    1,
                    XRegisterTag,
                    0
                );
                owner.Op(TailLocalCall, BeamWire.UnsignedTag, 1);
                owner.Operand(LabelTag, branch.Value);
            }
            Mark(fallback);
            fallbackEmitted = TryEmitDispatchExit(function.Clauses[^1].Body, first.Name);

            return true;
        }

        private bool TryEmitDispatchExit(Expr body, string key)
        {
            if (ReadTaggedExit(body, key) is not { } error)
            {
                return false;
            }
            EmitTaggedExit(
                error.Call,
                error.Tags,
                location,
                framed: false
            );

            return true;
        }

        private (Expr.Call Call, List<Atom> Tags)? ReadTaggedExit(Expr body, string key)
        {
            if (body is not Expr.Call
                {
                    Function: "exit", DynamicRemote: false,
                    Module: null or ErlangModuleNames.Module, Arguments: [var reason]
                } call
                || call.Module is null && entries.ContainsKey(("exit", 1)))
            {
                return null;
            }

            var tags = new List<Atom>();
            while (reason is Expr.Tuple { Items: [Expr.Literal { Value: Atom tag }, var inner] })
            {
                tags.Add(tag);
                reason = inner;
            }
            if (tags.Count == 0 || reason is not Expr.Variable variable || variable.Name != key)
            {
                return null;
            }

            return (call, tags);
        }

        private void EmitTaggedExit(
            Expr.Call call,
            List<Atom> tags,
            BeamSourceLocation previous,
            bool framed,
            int live = 1,
            int source = 0,
            int frameSlots = 0,
            int sourceTag = XRegisterTag
        )
        {
            owner.Op(TestHeap, BeamWire.UnsignedTag, tags.Count * 3);
            owner.Operand(BeamWire.UnsignedTag, live);
            foreach (Atom tag in tags.AsEnumerable().Reverse())
            {
                owner.Op(PutTuple, XRegisterTag, 0);
                owner.instructions.WriteByte(ExtendedListOperand);
                owner.Operand(BeamWire.UnsignedTag, 2);
                owner.LiteralOperand(tag);
                owner.Operand(sourceTag, source);
                source = 0;
                sourceTag = XRegisterTag;
            }
            owner.EmitCallLine(call, previous);
            owner.Op(framed ? TailExternalCallWithFrame : TailExternalCall, BeamWire.UnsignedTag, 1);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, "exit", 1));
            if (framed)
            {
                owner.Operand(BeamWire.UnsignedTag, frameSlots);
            }
        }

        private bool TryEmitFixedDecode(FunctionDefinition function)
        {
            if (function.Clauses is not [var clause] || !HasUnconditionalParameters(clause)
                || clause is not
                {
                    Guard: null, Patterns: [Pattern.Variable first, Pattern.Variable second],
                    Body: Expr.Sequence
                    {
                        Items:
                    [
                        Expr.Match
                    {
                        Pattern: Pattern.Variable value, Value: Expr.Call
                        { Module: null, DynamicRemote: false, Arguments: [Expr.Variable a, Expr.Variable b] } read
                    },
                        Expr.Case { Value: Expr.Variable input } choice
                    ]
                    }
                }
                || a.Name != first.Name || b.Name != second.Name || value.Name != input.Name
                || !DistinctBindings(first, second, value)
                || !entries.TryGetValue((read.Function, 2), out int target)
                || choice.Clauses.Count is not (2 or 3)
                || choice.Clauses[^1] is not { Guard: null, Patterns: [Pattern.Variable { Name: VariableScopeNames.Wildcard }] } fallback
                || ReadTaggedExit(fallback.Body, value.Name) is not { } error
                || ReadFixedBranch(choice.Clauses[0]) is not { } primary)
            {
                return false;
            }

            bool empty = choice.Clauses.Count == 2 && primary.Pattern.Segments.Count == 0;
            int expected = 0;
            Atom? other = null;
            if (!empty)
            {
                if (choice.Clauses.Count != 3
                    || primary.Pattern.Segments is not [{ Value: Pattern.Literal { Value: Integer literal } } firstByte]
                    || !IsByte(firstByte.Specification) || literal.Value < byte.MinValue || literal.Value > byte.MaxValue
                    || ReadFixedBranch(choice.Clauses[1]) is not { } secondary
                    || secondary.Pattern.Segments is not [{ Value: Pattern.Variable { Name: VariableScopeNames.Wildcard } } otherByte]
                    || !IsByte(otherByte.Specification))
                {
                    return false;
                }
                expected = (int)literal.Value;
                other = secondary.Result;
            }

            int alternative = empty ? 0 : Label();
            int failure = Label();
            owner.Op(Allocate, BeamWire.UnsignedTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.EmitCallLine(read, location);
            owner.EmitFieldCall(2, target);
            if (empty)
            {
                owner.Op(ExactEqualTest, LabelTag, failure);
                owner.Operand(XRegisterTag, 0);
                owner.LiteralOperand(new BitString([]));
            }
            else
            {
                EmitSingleByteDispatch(expected, alternative, failure);
                EmitExactBinaryTail(alternative);
            }
            owner.EmitConstant(primary.Result, 0);
            owner.EmitFrameReturn(0);
            if (other is not null)
            {
                Mark(alternative);
                EmitExactBinaryTail(failure);
                owner.EmitConstant(other, 0);
                owner.EmitFrameReturn(0);
            }
            Mark(failure);
            EmitTaggedExit(
                error.Call,
                error.Tags,
                CallLocation(read, location),
                framed: true
            );

            return true;
        }

        private static (BitPattern Pattern, Atom Result)? ReadFixedBranch(Clause clause) =>
            clause is { Guard: null, Patterns: [BitPattern bits], Body: Expr.Literal { Value: Atom result } }
                ? (bits, result)
                : null;

        private void EmitSingleByteDispatch(int expected, int alternative, int failure)
        {
            const int byteWidth = BitSyntaxDefaults.BinaryUnit;
            owner.Op(StartBinaryMatch, LabelTag, failure);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 1);
            owner.Operand(XRegisterTag, 1);
            owner.Op(BinaryMatch, LabelTag, failure);
            owner.Operand(XRegisterTag, 1);
            owner.instructions.WriteByte(ExtendedListOperand);
            owner.Operand(BeamWire.UnsignedTag, 9);
            owner.Operand(AtomTag, owner.Intern("ensure_at_least"));
            owner.Operand(BeamWire.UnsignedTag, byteWidth);
            owner.Operand(BeamWire.UnsignedTag, BitSyntaxDefaults.NumericUnit);
            owner.Operand(AtomTag, owner.Intern("integer"));
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.Operand(AtomTag, NilAtomIndex);
            owner.Operand(BeamWire.UnsignedTag, byteWidth);
            owner.Operand(BeamWire.UnsignedTag, BitSyntaxDefaults.NumericUnit);
            owner.Operand(XRegisterTag, 2);
            owner.Op(ExactEqualTest, LabelTag, alternative);
            owner.EmitTypedRegister(
                2,
                IntegerTypeBits,
                byte.MinValue,
                byte.MaxValue
            );
            owner.Operand(BeamWire.IntegerTag, expected);
        }

        private void EmitExactBinaryTail(int failure)
        {
            owner.Op(BinaryMatch, LabelTag, failure);
            owner.Operand(XRegisterTag, 1);
            owner.instructions.WriteByte(ExtendedListOperand);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.Operand(AtomTag, owner.Intern("ensure_exactly"));
            owner.Operand(BeamWire.UnsignedTag, 0);
        }

        private bool TailLocal(
            Expr body,
            bool reuseCallSlots = false,
            bool caseTail = false,
            bool directFunctionReturn = false
        )
        {
            if (directFunctionReturn && TryEmitTaggedTokenResultTail(body))
            {
                return true;
            }

            if (reuseCallSlots && body is Expr.Case { Value: Expr.Call selector } decision
                && ReadTerminalAtomCase(decision, variables.Keys) is { } terminal)
            {
                Expression(selector);

                return TryCaseSelection(
                    terminal,
                    input: null,
                    returnResult: true,
                    reuseBranchSlots: true,
                    branchContinuation: null,
                    deferredBooleanFailures: null,
                    reservedBooleanLabels: null,
                    preparedInput: true,
                    terminalAtomTails: true
                );
            }

            if (body is Expr.Try { After: null } protectedBody
                && (directFunctionReturn && TryEmitTerminalLocalProtectedFallback(protectedBody)
                    || TryEmitDirectExceptionMatch(protectedBody, reservedToken: null, terminal: true)))
            {
                return true;
            }

            Expr last = UnwrapWildcardMatch(body is Expr.Sequence sequence ? sequence.Items[^1] : body);
            if (last is Expr.Call thrown && ReadStackFreeThrow(thrown, requireCallerHandler: true) is { } raised)
            {
                if (body is Expr.Sequence throwPrefix)
                {
                    DiscardSequencePrefix(throwPrefix.Items, null, reuseCallSlots);
                }

                EmitStackFreeThrow(raised, tail: true);

                return true;
            }

            if (last is Expr.Binary { Operator: ErlangOperators.Append or ErlangOperators.SubtractList } append
                && (append.Operator == ErlangOperators.SubtractList || AppendPrefix(append.Left) is null))
            {
                if (body is Expr.Sequence appendPrefix)
                {
                    DiscardSequencePrefix(appendPrefix.Items, null, reuseCallSlots);
                }
                EmitAppend(append, tail: true);

                return true;
            }
            if (last is Expr.Call { DynamicRemote: true, Arguments: [_, _, Expr.List { Tail: null }] } dynamic)
            {
                if (body is Expr.Sequence dynamicPrefix)
                {
                    DiscardSequencePrefix(dynamicPrefix.Items, null, reuseCallSlots);
                }
                EmitDynamicRemote(dynamic, tail: true);

                return true;
            }
            if (last is Expr.Apply selfCall && IsClosureSelfCall(selfCall))
            {
                if (body is Expr.Sequence selfPrefix)
                {
                    DiscardSequencePrefix(selfPrefix.Items, null, reuseCallSlots);
                }
                EmitClosureSelfCall(selfCall, tail: true);

                return true;
            }
            if (last is not Expr.Call { Module: null, DynamicRemote: false } call
                || !entries.TryGetValue((call.Function, call.Arguments.Count), out int entry))
            {
                return false;
            }

            if (body is Expr.Sequence prefix)
            {
                DiscardSequencePrefix(prefix.Items, null, reuseCallSlots);
            }
            if (caseTail)
            {
                LoadCaseTailArguments(call.Arguments);
            }
            else
            {
                LoadCallArguments(call.Arguments, null, orderSimpleOperands: true);
            }
            EmitFramedLocalTail(call, entry);

            return true;
        }

        private void EmitFramedLocalTail(Expr.Call call, int entry)
        {
            // A preceding function can change size between the layout probe and emission.
            int arity = call.Arguments.Count;
            EmitTailLocal(owner.LocalCallTarget(call.Function, arity, entry), arity, frameSize);
        }

        private void EmitAppend(Expr.Binary append, bool tail)
        {
            int argumentBase = nextSlot;
            var previous = location;
            if (tail || !TryLoadOrderedAppendPrerequisites(append))
            {
                previous = LoadCallArguments(
                    [append.Left, append.Right],
                    null,
                    callSite: new BeamSourceLocation(location.File, append.SourceLine)
                );
            }
            if (previous.File != location.File)
            {
                previous = location;
            }
            owner.EmitArithmeticLine(append.SourceLine, ref previous);
            owner.Op(tail ? TailExternalCallWithFrame : ExternalCall, BeamWire.UnsignedTag, 2);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, append.Operator, 2));
            if (tail)
            {
                owner.Operand(BeamWire.UnsignedTag, frameSize);
            }
            nextSlot = Math.Max(argumentBase, variables.Values.Select(DecoderSlot).DefaultIfEmpty(-1).Max() + 1);
        }

        private bool TryEmitDiscardedDynamicReturn(Expr body)
        {
            if (body is not Expr.Sequence
                {
                    Items: [Expr.Call { DynamicRemote: true } call, var result]
                }
                || ReadForwardedDynamicModule(call, name => variables.ContainsKey(name)
                    && !deferredPairMembers.ContainsKey(name)) is null)
            {
                return false;
            }

            var tail = ReadEntryCaseExternalTail(result);
            if (result is not Expr.Literal && (tail is null || !tail.Value.Call.Arguments.All(
                argument => AttributeLiteral.TryNormalizeConstant(argument, out _))))
            {
                return false;
            }

            EmitDynamicRemote(call, tail: false, trimFrame: true);
            if (tail is { } external)
            {
                var argumentLocation = LoadCallArguments(external.Call.Arguments, null, orderSimpleOperands: true);
                owner.EmitCallLine(external.Call, argumentLocation);
                owner.Op(TailExternalCallWithFrame, BeamWire.UnsignedTag, external.Call.Arguments.Count);
                owner.Operand(BeamWire.UnsignedTag, owner.Import(external.Module, external.Call.Function, external.Call.Arguments.Count));
                owner.Operand(BeamWire.UnsignedTag, 0);
            }
            else
            {
                owner.EmitConstant(result, 0);
                owner.EmitFrameReturn(0);
            }

            return true;
        }

        private void EmitDynamicRemote(Expr.Call call, bool tail, bool trimFrame = false)
        {
            int argumentBase = nextSlot;
            var arguments = ((Expr.List)call.Arguments[2]).Items;
            var previous = location;
            Expr module = call.Arguments[0];
            Expr function = call.Arguments[1];
            if (ReadForwardedDynamicModule(call, name => variables.ContainsKey(name)
                && !deferredPairMembers.ContainsKey(name)) is { } moduleCall)
            {
                Expression(moduleCall);
                previous = CallLocation(moduleCall, previous);
                foreach (int register in OrderForwardedDynamicMoves(arguments))
                {
                    if (register == arguments.Count)
                    {
                        if (register != 0)
                        {
                            owner.MoveRegister(
                                XRegisterTag,
                                0,
                                XRegisterTag,
                                register
                            );
                        }
                    }
                    else
                    {
                        Expr operand = register < arguments.Count ? arguments[register] : function;
                        if (operand is Expr.Variable variable)
                        {
                            Load(variables[variable.Name], register);
                        }
                        else
                        {
                            owner.EmitConstant(operand, register);
                        }
                    }
                }
            }
            else if (!owner.ModuleOptimizationDisabled && owner.SsaTypeInferenceEnabled
                && owner.receiveScratchRegisters is null && deferredPairMembers.Count == 0
                && IsSimpleOperand(module) && IsSimpleOperand(function)
                && ReadCallArgumentConstructions(
                    [.. arguments, module, function],
                    -1,
                    variables,
                    inputs: new Dictionary<string, int>()
                ) is { Constructions.Count: > 0 } construction)
            {
                // Bound selectors have no evaluation effects. The construction
                // graph writes all argument values into their apply destinations.
                EmitCallArgumentConstructions(construction, -1);
            }
            else
            {
                Expr[] evaluationOrder = [module, function, .. arguments];
                int?[] slots = evaluationOrder.Select(expression => GuardSlot(expression, null)).ToArray();
                for (int register = 0; register < slots.Length; register++)
                {
                    int index = (register + 2) % slots.Length;
                    if (slots[index] is int slot)
                    {
                        Load(slot, register);
                    }
                    else
                    {
                        owner.EmitConstant(evaluationOrder[index], register);
                    }
                }
            }
            if (trimFrame && frameSize > 0)
            {
                owner.Op(TrimFrame, BeamWire.UnsignedTag, frameSize);
                owner.Operand(BeamWire.UnsignedTag, 0);
            }
            owner.EmitCallLine(call, previous);
            owner.Op(tail ? TailDynamicApply : DynamicApply, BeamWire.UnsignedTag, arguments.Count);
            if (tail)
            {
                owner.Operand(BeamWire.UnsignedTag, frameSize);
            }
            ReleaseOperandSlots(argumentBase);
        }

        private int[] OrderForwardedDynamicMoves(IReadOnlyList<Expr> arguments)
        {
            int[] order = IndependentCallMoveOrder(arguments.Count + 2);
            for (int start = 0; start < order.Length;)
            {
                if (!IsStackMove(order[start]))
                {
                    start++;
                    continue;
                }

                int end = start + 1;
                while (end < order.Length && IsStackMove(order[end]))
                {
                    end++;
                }

                // beam_block sorts each run by its Y source, leaving X0 and other moves in place.
                int[] sorted = order[start..end].Reverse()
                    .OrderBy(register => variables[((Expr.Variable)arguments[register]).Name]).ToArray();
                sorted.CopyTo(order, start);
                start = end;
            }

            return order;

            bool IsStackMove(int register) => register > 0 && register < arguments.Count
                && arguments[register] is Expr.Variable;
        }

        private FunctionDefinition FoldLeadingDynamicModule(FunctionDefinition function)
        {
            if (function.Clauses is not [{ Body: Expr.Sequence sequence } clause] || !HasUnconditionalParameters(clause)
                || sequence.Items is not [
                    Expr.Match
                {
                    Pattern: Pattern.Variable { Name: not VariableScopeNames.Wildcard } binding,
                    Value: Expr.Call { DynamicRemote: false, Arguments.Count: 0 } producer
                },
                    Expr.Call { DynamicRemote: true, Arguments: [Expr.Variable module, var member, Expr.List { Tail: null } args] } apply,
                    ..
                ] || module.Name != binding.Name)
            {
                return function;
            }

            var parameters = clause.Patterns.OfType<Pattern.Variable>().Select(parameter => parameter.Name)
                .ToHashSet(StringComparer.Ordinal);
            if (parameters.Contains(binding.Name))
            {
                return function;
            }

            var forwarded = apply with { Arguments = [producer, member, args] };
            var rest = sequence.Items.Skip(2).ToArray();
            if (ReadForwardedDynamicModule(forwarded, parameters.Contains) is null
                || rest.Length != 0 && ReadUsedEntryParameters(new Clause([binding], null,
                    sequence with { Items = rest })) is not { Count: 0 })
            {
                return function;
            }

            return function with
            {
                Clauses = [clause with
            {
                Body = rest.Length == 0 ? forwarded : sequence with { Items = [forwarded, .. rest] }
            }]
            };
        }

        private Expr.Call? ReadForwardedDynamicModule(Expr.Call call, Func<string, bool> isBound)
        {
            return call.Arguments is [Expr.Call { DynamicRemote: false } module, var function, Expr.List { Tail: null } arguments]
                && TryResolveOrdinaryCall(module, out _)
                && IsIndependentOperand(function) && arguments.Items.All(IsIndependentOperand)
                ? module : null;

            bool IsIndependentOperand(Expr operand) => operand is Expr.Variable variable
                ? isBound(variable.Name)
                : AttributeLiteral.TryNormalizeConstant(operand, out _);
        }

        private BeamSourceLocation LoadCallArguments(
            IReadOnlyList<Expr> expressions,
            int? failure,
            bool orderSimpleOperands = false,
            BeamSourceLocation? callSite = null,
            (int Index, EntryCall Call)? entryOperand = null
        )
        {
            if (expressions.Any(expression => !ReferenceEquals(FoldLiteralMatch(expression), expression)))
            {
                expressions = expressions.Select(FoldLiteralMatch).ToArray();
            }

            if (failure is null && expressions is [var argument])
            {
                int previousLineCount = owner.lineInstructions;
                if (argument is not Expr.List list || !TryEmitDeferredTupleListArgument(list))
                {
                    Expression(argument);
                }

                if (callSite is { } site && owner.lineInstructions != previousLineCount
                    && owner.lastEmittedLine == site && IsStraightAppendOperand(argument))
                {
                    return site;
                }

                // Direct calls and the constructors below leave the nested call's line active.
                Expr? producer = argument is Expr.List
                {
                    Tail: null, Items: [.., Expr.Tuple
                    { Items: [Expr.Literal { Value: Atom }, var member] }]
                } ? member : argument;
                if (producer is Expr.Call
                    {
                        Module: not null and not ErlangModuleNames.Module, DynamicRemote: false, SourceLine: > 0
                    } call)
                {
                    return CallLocation(call, location);
                }

                return location;
            }

            if (failure is null && entryOperand is null
                && TryLoadSingleComputedArgument(expressions, out BeamSourceLocation argumentLocation, callSite))
            {
                return argumentLocation;
            }

            if (failure is null && entryOperand is null
                && TryLoadComputedCheckedRecordArguments(expressions, out BeamSourceLocation computedAt))
            {
                return computedAt;
            }

            if (failure is null && entryOperand is null && TryLoadRecordFieldArguments(expressions))
            {
                return location;
            }

            // No argument evaluation can clobber X0 after the last computed operand.
            // Earlier computed operands still need slots across subsequent evaluation.
            int registerArgument = -1;
            if (failure is null && owner.receiveScratchRegisters is null)
            {
                for (int index = expressions.Count - 1; index >= 0; index--)
                {
                    Expr expression = expressions[index];
                    if (expression is Expr.Variable variable && variables.ContainsKey(variable.Name)
                        || AttributeLiteral.TryNormalizeConstant(expression, out _))
                    {
                        continue;
                    }

                    registerArgument = index;
                    break;
                }
            }

            var incomingRecords = checkedRecordBindings;
            var slots = new int?[expressions.Count];
            for (int index = 0; index < expressions.Count; index++)
            {
                if (entryOperand is { } operand && operand.Index == index)
                {
                    EmitEntryCall(operand.Call);
                    slots[index] = Save();
                }
                else if (index == registerArgument)
                {
                    EmitFinalCallOperand(expressions[index], index);
                }
                else
                {
                    slots[index] = GuardSlot(expressions[index], failure);
                }

                if (failure is null)
                {
                    RememberRecordAccesses(expressions[index]);
                }
            }

            checkedRecordBindings = incomingRecords;
            IEnumerable<int> order = failure is null && (linearBindings || orderSimpleOperands && expressions.All(argument =>
                argument is Expr.Variable || AttributeLiteral.TryNormalizeConstant(argument, out _)))
                ? IndependentCallMoveOrder(slots.Length)
                : Enumerable.Range(0, slots.Length);
            foreach (int index in order)
            {
                if (index == registerArgument)
                {
                    continue;
                }

                if (slots[index] is int slot)
                {
                    Load(slot, index);
                }
                else
                {
                    owner.EmitConstant(expressions[index], index);
                }
            }

            return location;
        }

        private bool TryLoadSingleComputedArgument(IReadOnlyList<Expr> expressions, out BeamSourceLocation argumentLocation,
            BeamSourceLocation? callSite = null)
        {
            argumentLocation = location;
            int computed = FindSingleComputedOperand(expressions, out var operands);
            if (computed < 0)
            {
                return false;
            }

            BeamSourceLocation? lengthLocation = expressions[computed] is Expr.Call { Function: AutoImportNames.Length } length
                ? TryEmitLengthArgument(length, computed) : null;
            if (lengthLocation is null)
            {
                int previousLineCount = owner.lineInstructions;
                EmitFinalCallOperand(expressions[computed], computed);
                argumentLocation = location;
                if (owner.lineInstructions != previousLineCount && owner.lastEmittedLine == callSite
                    && (IsStraightAppendOperand(expressions[computed])
                        || expressions[computed] is Expr.Call
                        { Module: not null and not ErlangModuleNames.Module, DynamicRemote: false, SourceLine: > 0 } call
                            && owner.lastEmittedLine == CallLocation(call, location)))
                {
                    argumentLocation = owner.lastEmittedLine;
                }
            }

            IEnumerable<int> order = linearBindings || lengthLocation.HasValue
                ? IndependentCallMoveOrder(expressions.Count)
                : Enumerable.Range(0, expressions.Count);
            foreach (int index in order)
            {
                if (index == computed)
                {
                    continue;
                }

                var (slot, constant) = operands[index];
                if (slot is int register)
                {
                    Load(register, index);
                }
                else
                {
                    owner.EmitConstant(constant!, index);
                }
            }

            argumentLocation = lengthLocation ?? argumentLocation;

            return true;
        }

        private BeamSourceLocation? TryEmitLengthArgument(Expr.Call call, int destination)
        {
            call = owner.ResolveImportedCall(call, entries);
            if (!IsGuardBif(call, AutoImportNames.Length) || !owner.ResolvesErlangBif(call))
            {
                return null;
            }

            int operandBase = nextSlot;
            Expr operand = call.Arguments[0];
            int? slot = GuardSlot(operand, null);
            owner.EmitCallLine(call, location);
            EmitSizeInstruction(call.Function, 0, ReceiveGuardLiveRegisters);
            GuardOperand(operand, slot);
            owner.Operand(XRegisterTag, destination);
            ReleaseOperandSlots(operandBase);

            return CallLocation(call, location);
        }

        private static bool IsStraightAppendOperand(Expr expression) =>
            expression is Expr.Binary { Operator: ErlangOperators.Append } && IsStraightOperand(expression);

        private static bool IsStraightOperand(Expr expression) => expression switch
        {
            Expr.Binary { Operator: ErlangOperators.Append } append =>
                IsStraightOperand(append.Left) && IsStraightOperand(append.Right),
            _ => IsPreparedOperand(expression)
        };

        private int FindSingleComputedOperand(
            IReadOnlyList<Expr> expressions,
            out (int? Slot, Term? Constant)[] operands)
        {
            int computed = -1;
            operands = new (int? Slot, Term? Constant)[expressions.Count];
            for (int index = 0; index < expressions.Count; index++)
            {
                Expr expression = expressions[index];
                if (expression is Expr.Variable variable && variables.TryGetValue(variable.Name, out int slot))
                {
                    operands[index] = (slot, null);
                }
                else if (AttributeLiteral.TryNormalizeConstant(expression, out Term constant))
                {
                    operands[index] = (null, constant);
                }
                else
                {
                    if (computed >= 0)
                    {
                        return -1;
                    }

                    computed = index;
                }
            }

            return computed;
        }

        private bool TryEmitTupleWithRegisterMember(Expr.Tuple tuple)
        {
            int computed = FindSingleComputedOperand(tuple.Items, out var operands);
            if (computed < 0)
            {
                return false;
            }

            Expression(tuple.Items[computed]);
            EmitTupleWithX0(operands);

            return true;
        }

        private bool TryEmitEntryCallComparison(Clause clause)
        {
            if (clause.Guard is not null || !HasUnconditionalParameters(clause)
                || ReadEntryComparison(clause.Body, out bool branchOnEqual) is not { } comparison)
            {
                return false;
            }

            bool callOnLeft = comparison.Left is Expr.Call;
            Expr computed = callOnLeft ? comparison.Left : comparison.Right;
            Expr operand = callOnLeft ? comparison.Right : comparison.Left;
            var parameters = clause.Patterns.Cast<Pattern.Variable>().Select(parameter => parameter.Name).ToArray();
            if (computed is not Expr.Call call || ReadEntryCall(call, parameters) is not { } plan)
            {
                return false;
            }

            int source = operand is Expr.Variable { Name: not VariableScopeNames.Wildcard } variable
                ? Array.IndexOf(parameters, variable.Name)
                : -1;
            if (source < 0 && !AttributeLiteral.TryNormalizeConstant(operand, out _))
            {
                return false;
            }

            int slots = source >= 0 ? 1 : 0;
            EmitFrameAllocation(parameters.Length, slots);
            if (source >= 0)
            {
                owner.MoveRegister(
                    XRegisterTag,
                    source,
                    YRegisterTag,
                    0
                );
            }

            EmitEntryCall(plan);
            if (branchOnEqual)
            {
                int unequal = Label();
                owner.Op(ExactEqualTest, LabelTag, unequal);
                owner.Operand(XRegisterTag, 0);
                GuardOperand(operand, 0);
                owner.EmitConstant(Term.A(ErlangBooleanAtoms.False), 0);
                owner.EmitFrameReturn(slots);
                Mark(unequal);
                owner.EmitConstant(Term.A(ErlangBooleanAtoms.True), 0);
                owner.EmitFrameReturn(slots);

                return true;
            }

            owner.Op(BifTwo, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, comparison.Operator, 2));
            // SSA places the variable before a literal for commutative comparisons.
            if (callOnLeft || source < 0 && owner.SsaTypeInferenceEnabled && !owner.ModuleOptimizationDisabled)
            {
                owner.Operand(XRegisterTag, 0);
                GuardOperand(operand, source >= 0 ? 0 : null);
            }
            else
            {
                GuardOperand(operand, source >= 0 ? 0 : null);
                owner.Operand(XRegisterTag, 0);
            }

            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(slots);

            return true;
        }

        private static Expr.Binary? ReadEntryComparison(Expr expression, out bool branchOnEqual)
        {
            branchOnEqual = false;
            if (expression is Expr.Binary { Operator: ErlangOperators.ExactEqual or ErlangOperators.ExactNotEqual } binary)
            {
                return binary;
            }

            if (expression is not Expr.Case
                {
                    Value: Expr.Call call,
                    Clauses:
                    [
                    {
                        Patterns: [Pattern.Variable { Name: not VariableScopeNames.Wildcard } expected], Guard: null,
                        Body: Expr.Literal { Value: Atom match }
                    },
                    {
                        Patterns: [Pattern.Variable { Name: VariableScopeNames.Wildcard }], Guard: null,
                        Body: Expr.Literal { Value: Atom fallback }
                    }
                    ]
                })
            {
                return null;
            }

            // The caller verifies that the pattern variable was bound on entry.
            branchOnEqual = (match.Name, fallback.Name) == (ErlangBooleanAtoms.False, ErlangBooleanAtoms.True);
            if (!branchOnEqual && (match.Name, fallback.Name) != (ErlangBooleanAtoms.True, ErlangBooleanAtoms.False))
            {
                return null;
            }

            return new Expr.Binary(ErlangOperators.ExactEqual, call, new Expr.Variable(expected.Name));
        }

        private bool TryEmitEntryCallTuple(Clause clause)
        {
            if (clause.Guard is not null || !HasUnconditionalParameters(clause)
                || clause.Body is not Expr.Sequence
                {
                    Items: [
                        Expr.Match
                    {
                        Pattern: Pattern.Variable { Name: not VariableScopeNames.Wildcard } result,
                        Value: Expr.Call { DynamicRemote: false } call
                    },
                        Expr.Tuple tuple
                    ]
                }
                || !HasSimpleDecodeArguments(call))
            {
                return false;
            }

            var parameters = clause.Patterns.Cast<Pattern.Variable>().Select(parameter => parameter.Name).ToArray();
            if (parameters.Contains(result.Name, StringComparer.Ordinal) || ReadEntryCall(call, parameters) is not { } plan)
            {
                return false;
            }

            var saved = new Dictionary<string, int>(StringComparer.Ordinal);
            var copies = new List<(int Source, int Slot)>();
            for (int source = parameters.Length - 1; source >= 0; source--)
            {
                string name = parameters[source];
                if (name != VariableScopeNames.Wildcard
                    && tuple.Items.Any(item => item is Expr.Variable variable && variable.Name == name))
                {
                    int slot = saved.Count;
                    saved.Add(name, slot);
                    copies.Add((source, slot));
                }
            }

            if (!TryReadBoundTupleOperands(
                tuple,
                result.Name,
                saved,
                out var operands
            ))
            {
                return false;
            }

            EmitFrameAllocation(parameters.Length, saved.Count);
            foreach (var (source, slot) in copies)
            {
                owner.MoveRegister(
                    XRegisterTag,
                    source,
                    YRegisterTag,
                    slot
                );
            }

            EmitEntryCall(plan);
            EmitTupleWithX0(operands);
            owner.EmitFrameReturn(saved.Count);

            return true;
        }

        private bool TryEmitEntryCallTupleTail(Clause clause)
        {
            if (clause.Guard is not null || !HasUnconditionalParameters(clause)
                || clause.Body is not Expr.Sequence
                {
                    Items:
                    [
                        Expr.Match
                    {
                        Pattern: Pattern.Variable { Name: not VariableScopeNames.Wildcard } binding,
                        Value: Expr.Tuple tuple
                    },
                        Expr.Call { Module: null, DynamicRemote: false } tail
                    ]
                }
                || !entries.TryGetValue((tail.Function, tail.Arguments.Count), out int entry))
            {
                return false;
            }

            var parameters = clause.Patterns.Cast<Pattern.Variable>().Select(parameter => parameter.Name).ToArray();
            var calls = tuple.Items.OfType<Expr.Call>().ToArray();
            if (parameters.Contains(binding.Name, StringComparer.Ordinal)
                || calls is not [var call] || ReadEntryCall(call, parameters) is not { } plan)
            {
                return false;
            }

            int destination = -1;
            var stackMoves = new List<(int Destination, int Source)>();
            var constants = new List<(int Destination, Term Value)>();
            var bindings = new Dictionary<string, int>(StringComparer.Ordinal);
            var copies = new List<int>();
            var tailNames = tail.Arguments.OfType<Expr.Variable>().Select(variable => variable.Name)
                .ToHashSet(StringComparer.Ordinal);
            foreach (Expr.Variable member in tuple.Items.OfType<Expr.Variable>())
            {
                if (!tailNames.Contains(member.Name))
                {
                    SaveParameter(member.Name);
                }
            }

            for (int index = tail.Arguments.Count - 1; index >= 0; index--)
            {
                Expr argument = tail.Arguments[index];
                if (argument is Expr.Variable variable && variable.Name == binding.Name && destination < 0)
                {
                    destination = index;
                }
                else if (argument is Expr.Variable saved && SaveParameter(saved.Name))
                {
                    stackMoves.Add((index, bindings[saved.Name]));
                }
                else if (AttributeLiteral.TryNormalizeConstant(argument, out Term constant))
                {
                    constants.Add((index, constant));
                }
                else
                {
                    return false;
                }
            }

            const string result = "\0tuple-tail";
            var prepared = tuple with
            {
                Items = tuple.Items.Select(item => ReferenceEquals(item, call) ? new Expr.Variable(result) : item).ToArray()
            };
            if (destination < 0 || !TryReadBoundTupleOperands(
                prepared,
                result,
                bindings,
                out var operands
            ))
            {
                return false;
            }

            EmitFrameAllocation(parameters.Length, copies.Count);
            for (int slot = 0; slot < copies.Count; slot++)
            {
                owner.MoveRegister(
                    XRegisterTag,
                    copies[slot],
                    YRegisterTag,
                    slot
                );
            }

            EmitEntryCall(plan);
            EmitTupleWithX0(operands, destination);
            owner.EmitOrderedTailMoves([], constants, stackMoves);
            EmitTailLocal(owner.LocalCallTarget(tail.Function, tail.Arguments.Count, entry), tail.Arguments.Count, copies.Count);

            return true;

            bool SaveParameter(string name)
            {
                int source = name == VariableScopeNames.Wildcard ? -1 : Array.IndexOf(parameters, name);
                if (source < 0)
                {
                    return false;
                }

                if (bindings.TryAdd(name, copies.Count))
                {
                    copies.Add(source);
                }

                return true;
            }
        }

        private bool TryEmitEntryTupleAndCallResult(Clause clause)
        {
            if (clause.Guard is not null || !HasUnconditionalParameters(clause)
                || clause.Body is not Expr.Sequence
                {
                    Items: [
                    Expr.Match { Pattern: Pattern.Variable result, Value: Expr.Call read },
                    Expr.Call { DynamicRemote: false, Arguments: [Expr.Tuple tuple, Expr.Variable forwarded] } finish
                ]
                }
                || result.Name == VariableScopeNames.Wildcard || forwarded.Name != result.Name)
            {
                return false;
            }

            var parameters = clause.Patterns.Cast<Pattern.Variable>().Select(parameter => parameter.Name).ToArray();
            if (parameters.Contains(result.Name, StringComparer.Ordinal) || ReadEntryCall(read, parameters) is not { } plan)
            {
                return false;
            }

            int? local = finish.Module is null && entries.TryGetValue((finish.Function, 2), out int entry) ? entry : null;
            string? module = local.HasValue ? null : finish.Module ?? owner.ResolveExternalModule(finish.Function, 2);
            if (!local.HasValue && (module is null or ErlangModuleNames.Module))
            {
                return false;
            }

            var members = tuple.Items.OfType<Expr.Variable>().Select(member => member.Name).ToHashSet(StringComparer.Ordinal);
            var saved = new Dictionary<string, int>(StringComparer.Ordinal);
            for (int index = parameters.Length - 1; index >= 0; index--)
            {
                if (parameters[index] != VariableScopeNames.Wildcard && members.Contains(parameters[index]))
                {
                    saved.Add(parameters[index], saved.Count);
                }
            }

            if (!TryReadBoundTupleOperands(
                tuple,
                result.Name,
                saved,
                out var operands,
                requireResult: false
            )
                || operands.Any(operand => operand is (null, null)))
            {
                return false;
            }

            EmitFrameAllocation(parameters.Length, saved.Count);
            for (int index = parameters.Length - 1; index >= 0; index--)
            {
                if (saved.TryGetValue(parameters[index], out int slot))
                {
                    owner.MoveRegister(
                        XRegisterTag,
                        index,
                        YRegisterTag,
                        slot
                    );
                }
            }

            EmitEntryCall(plan);
            EmitTupleWithX0(operands, forwardX0: true);
            if (local is int localEntry)
            {
                owner.Op(TailLocalCallWithFrame, BeamWire.UnsignedTag, 2);
                owner.Operand(LabelTag, localEntry);
            }
            else
            {
                owner.EmitCallLine(finish, CallLocation(read, location));
                owner.Op(TailExternalCallWithFrame, BeamWire.UnsignedTag, 2);
                owner.Operand(BeamWire.UnsignedTag, owner.Import(module!, finish.Function, 2));
            }

            owner.Operand(BeamWire.UnsignedTag, saved.Count);

            return true;
        }

        private Expr.Sequence? ReadEntryTupleSequence(Expr body, string[] parameters)
        {
            IReadOnlyList<Expr> sequence = body is Expr.Sequence block ? block.Items : [body];
            Expr? first = sequence.FirstOrDefault();
            Expr? selector = first is Expr.Match match ? match.Value : first;
            Expr? value = selector is Expr.Case decision ? decision.Value : selector;
            if (value is not Expr.Tuple tuple)
            {
                return null;
            }

            var prefix = new List<Expr>();
            var items = new Expr[tuple.Items.Count];
            for (int index = 0; index < items.Length; index++)
            {
                Expr item = tuple.Items[index];
                if (item is Expr.Call call && ReadEntryCall(call, parameters) is not null)
                {
                    // Source variables cannot contain a NUL character.
                    string temporary = $"\0tuple{index}";
                    prefix.Add(new Expr.Match(new Pattern.Variable(temporary), call));
                    items[index] = new Expr.Variable(temporary);
                }
                else if (item is Expr.Variable variable && variable.Name != VariableScopeNames.Wildcard
                    && parameters.Contains(variable.Name, StringComparer.Ordinal)
                    || AttributeLiteral.TryNormalizeConstant(item, out _))
                {
                    items[index] = item;
                }
                else
                {
                    return null;
                }
            }

            if (prefix.Count < 2)
            {
                return null;
            }

            Expr rewritten = new Expr.Tuple(items);
            if (selector is Expr.Case @case)
            {
                rewritten = @case with { Value = rewritten };
            }
            if (first is Expr.Match binding)
            {
                rewritten = binding with { Value = rewritten };
            }

            prefix.Add(rewritten);
            prefix.AddRange(sequence.Skip(1));

            return new Expr.Sequence(prefix);
        }

        private sealed record EntryCall(
            Expr.Call Call,
            string? Module,
            List<(int Destination, int Source)> Moves,
            List<(int Destination, Term Value)> Constants,
            List<(int Destination, int Source)>? SavedInputs = null,
            EntryConstructedArgument? ConstructedArgument = null,
            bool ConstructAfterMoves = false,
            (Expr.FunctionReference Reference, int Entry, int Destination, bool KeepsResult)? FunctionArgument = null,
            CallArgumentConstructions? RegisterConstructions = null
        );

        private sealed record EntryConstructedArgument(int Register, bool IsTuple, (int? Source, Term? Constant)[] Operands)
        {
            internal int HeapWords => IsTuple ? Operands.Length + 1 : 2;
        }

        private static EntryConstructedArgument? ReadEntryConstructedArgument(Expr expression, int destination, string[] parameters)
        {
            if (expression is Expr.List { Items: [Expr.Variable headVariable], Tail: Expr.Variable tailVariable }
                && headVariable.Name != VariableScopeNames.Wildcard && tailVariable.Name != VariableScopeNames.Wildcard
                && Array.IndexOf(parameters, headVariable.Name) is int headRegister && headRegister >= 0
                && Array.IndexOf(parameters, tailVariable.Name) is int tailRegister && tailRegister >= 0)
            {
                return new(destination, IsTuple: false, [(headRegister, null), (tailRegister, null)]);
            }

            if (expression is Expr.List { Items.Count: > 0 } list
                && list.Items[0] is Expr.Variable head && head.Name != VariableScopeNames.Wildcard
                && Array.IndexOf(parameters, head.Name) is int source && source >= 0
                && AttributeLiteral.TryNormalizeConstant(new Expr.List(list.Items.Skip(1).ToArray(), list.Tail), out Term tail))
            {
                return new(destination, IsTuple: false, [(source, null), (null, tail)]);
            }

            if (expression is not Expr.Tuple tuple || !tuple.Items.Any(item => item is Expr.Variable))
            {
                return null;
            }

            var operands = new (int? Source, Term? Constant)[tuple.Items.Count];
            for (int index = 0; index < operands.Length; index++)
            {
                Expr item = tuple.Items[index];
                if (item is Expr.Variable variable && variable.Name != VariableScopeNames.Wildcard
                    && Array.IndexOf(parameters, variable.Name) is int register && register >= 0)
                {
                    operands[index] = (register, null);
                }
                else if (AttributeLiteral.TryNormalizeConstant(item, out Term constant))
                {
                    operands[index] = (null, constant);
                }
                else
                {
                    return null;
                }
            }

            return new(destination, IsTuple: true, operands);
        }

        private EntryCall? ReadEntryCall(
            Expr.Call call,
            string[] parameters,
            string[]? savedParameters = null,
            bool allowTermToBinary = false,
            bool allowConstructedArgument = false,
            bool allowFunctionArgument = false,
            bool allowControlTransfer = false,
            int preparedOperand = -1,
            bool allowProtectedClockConversion = false
        )
        {
            string? module;
            int preparedArgument = preparedOperand;
            EntryConstructedArgument? constructed = null;
            (Expr.FunctionReference Reference, int Entry, int Destination, bool KeepsResult)? functionArgument = null;
            if (allowFunctionArgument && preparedArgument < 0)
            {
                for (int index = 0; index < call.Arguments.Count; index++)
                {
                    if (call.Arguments[index] is Expr.FunctionReference reference
                        && entries.TryGetValue((reference.Name, reference.Arity), out int entry))
                    {
                        bool keepsResult = parameters.Length == 1 && call.Arguments.OfType<Expr.Variable>()
                            .Any(argument => argument.Name == parameters[0]);
                        functionArgument = (reference, entry, index, keepsResult);
                        preparedArgument = index;
                        break;
                    }
                }
            }

            if (allowConstructedArgument && preparedArgument < 0)
            {
                for (int index = 0; index < call.Arguments.Count; index++)
                {
                    constructed = ReadEntryConstructedArgument(call.Arguments[index], index, parameters);
                    if (constructed is not null)
                    {
                        preparedArgument = index;
                        break;
                    }
                }
            }

            if (allowProtectedClockConversion && call is
                {
                    Module: ErlangModuleNames.Module, Function: ConvertClockUnitFunction,
                    DynamicRemote: false, Arguments.Count: 3
                } && call.Arguments.All(arg => arg is Expr.Variable || AttributeLiteral.TryNormalizeConstant(arg, out _)))
            {
                module = ErlangModuleNames.Module;
            }
            else if (allowTermToBinary && IsTermToBinaryCall(call) && HasSimpleDecodeArguments(call))
            {
                module = ErlangModuleNames.Module;
            }
            else if (!TryResolveOrdinaryCall(
                call,
                out module,
                preparedArgument,
                allowControlTransfer
            ))
            {
                return null;
            }
            int arity = call.Arguments.Count;
            var moves = new List<(int Destination, int Source)>();
            var constants = new List<(int Destination, Term Value)>();
            List<(int Destination, int Source)>? saved = null;
            for (int destination = 0; destination < arity; destination++)
            {
                if (destination == preparedArgument)
                {
                    continue;
                }
                if (call.Arguments[destination] is Expr.Variable variable)
                {
                    int source = Array.IndexOf(parameters, variable.Name);
                    if (variable.Name == VariableScopeNames.Wildcard)
                    {
                        return null;
                    }

                    if (source < 0)
                    {
                        int savedSource = savedParameters is null ? -1 : Array.IndexOf(savedParameters, variable.Name);
                        if (savedSource < 0)
                        {
                            return null;
                        }

                        (saved ??= []).Add((destination, savedSource));
                    }
                    else if (source != destination)
                    {
                        moves.Add((destination, source));
                    }
                }
                else if (AttributeLiteral.TryNormalizeConstant(call.Arguments[destination], out Term constant))
                {
                    constants.Add((destination, constant));
                }
            }

            if (constructed is not null && moves.Any(move => move.Source == preparedArgument))
            {
                int scratch = Math.Max(parameters.Length, arity);
                if (scratch >= FirstReservedXRegister)
                {
                    return null;
                }
                constructed = constructed with { Register = scratch };
                moves.Add((preparedArgument, scratch));
            }

            return new EntryCall(
                call,
                module,
                moves,
                constants,
                saved,
                constructed,
                FunctionArgument: functionArgument
            );
        }

        private void EmitEntryCall(EntryCall entry, BeamSourceLocation? previous = null)
        {
            EmitEntryCallArguments(entry);
            MarkPlannedMapDefault(entry.Call, entry.Module);
            owner.EmitCallLine(entry.Call, previous ?? location);
            Call(entry.Module, entry.Call.Function, entry.Call.Arguments.Count);
        }

        private void EmitEntryCallArguments(EntryCall entry)
        {
            if (entry.ConstructAfterMoves)
            {
                owner.EmitOrderedTailMoves(entry.Moves, entry.Constants);
            }

            if (entry.ConstructedArgument is { } argument)
            {
                EmitEntryConstruction(argument);
            }

            if (!entry.ConstructAfterMoves)
            {
                owner.EmitOrderedTailMoves(entry.Moves, entry.Constants);
            }
        }

        private void EmitEntryConstruction(EntryConstructedArgument argument)
        {
            if (argument.IsTuple)
            {
                owner.EmitTupleHeader(XRegisterTag, argument.Operands.Length, argument.Register);
            }
            else
            {
                owner.instructions.WriteByte(PutList);
            }

            foreach (var (source, constant) in argument.Operands)
            {
                if (source is int register)
                {
                    owner.Operand(XRegisterTag, register);
                }
                else
                {
                    owner.LiteralOperand(constant!);
                }
            }

            if (!argument.IsTuple)
            {
                owner.Operand(XRegisterTag, argument.Register);
            }
        }

        private bool TryResolveOrdinaryCall(
            Expr.Call call,
            out string? module,
            int preparedArgument = -1,
            bool allowControlTransfer = false
        )
        {
            return TryResolveOrdinaryCallTarget(call, out module, allowControlTransfer)
                && call.Arguments.Where((_, index) => index != preparedArgument)
                    .All(argument => argument is Expr.Variable || AttributeLiteral.TryNormalizeConstant(argument, out _));
        }

        private bool TryResolveOrdinaryCallTarget(Expr.Call call, out string? module, bool allowControlTransfer = false)
        {
            int arity = call.Arguments.Count;
            bool local = call.Module is null && entries.ContainsKey((call.Function, arity));
            module = local ? null : call.Module ?? owner.ResolveExternalModule(call.Function, arity);

            return !call.DynamicRemote && (local || module is not null
                    && (module != ErlangModuleNames.Module
                        || allowControlTransfer && IsControlTransfer(call.Function, arity)
                        || (call.Function, arity) is (SourceLoadNifNames.Function, 2)
                        || (call.Function, arity) is (AutoImportNames.Put or AutoImportNames.Monitor, 2) or ("function_exported", 3)
                            or (AutoImportNames.Statistics or AutoImportNames.Erase or AutoImportNames.Whereis, 1)
                            or (AutoImportNames.Processes, 0) or (BeamSystemInfoFunction, 1)
                            or (AutoImportNames.Demonitor, 1 or 2) or (AutoImportNames.Exit, 2)
                            or (AutoImportNames.TupleToList or AutoImportNames.ListToTuple
                                or AutoImportNames.AtomToList or AutoImportNames.ListToAtom
                                or AutoImportNames.IntegerToList or AutoImportNames.ListToInteger or AutoImportNames.IolistSize
                                or AutoImportNames.ListToBinary or AutoImportNames.IolistToBinary
                                or AutoImportNames.BinaryToList, 1)
                            or (AutoImportNames.IntegerToList or AutoImportNames.ListToInteger, 2)
                            or (AutoImportNames.Spawn or AutoImportNames.SpawnLink or AutoImportNames.SpawnMonitor, 1 or 2 or 3 or 4)
                            or (AutoImportNames.SpawnOpt, 2 or 3 or 4 or 5)
                            or (AutoImportNames.Apply, 2 or 3)
                            or (ErlangOperators.Append, 2)
                            or (DisplayFunction, 1) or (ErlangStandardStreamNames.DisplayString, 1 or 2)
                            or (ErlangBasicBifNames.AppendElement, 2)
                            or (ErlangBasicBifNames.InsertElement, 3)
                            or (AutoImportNames.BinaryToList, 3)));
        }

        private static bool IsControlTransfer(string function, int arity) =>
            (function, arity) is (AutoImportNames.Halt, 0 or 1 or 2)
                or (AutoImportNames.Exit or AutoImportNames.Throw, 1)
                or (HibernateFunction, 3)
                or (AutoImportNames.Error, 1 or 2 or 3);

        private sealed record ForwardedCall(
            Expr.Call Call,
            string? Module,
            string Input,
            string? Result,
            Expr.Sequence? Continuation,
            string? ReusedInput = null,
            int ConstructedArgument = -1,
            (string? Name, Term? Constant)[]? ReturnedTuple = null,
            bool Caught = false
        );

        private ForwardedCall? ReadForwardedCall(Expr.Sequence sequence, string input, string[] parameters)
        {
            Expr first = sequence.Items[0];
            var call = first as Expr.Call;
            bool caught = false;
            if (sequence.Items.Count == 1 && first is Expr.Catch { Operand: Expr.Call protectedCall })
            {
                call = protectedCall;
                caught = true;
            }

            Pattern.Variable? result = null;
            (string? Name, Term? Constant)[]? returnedTuple = null;
            if (sequence.Items is [Expr.Tuple tupleResult] && tupleResult.Items.OfType<Expr.Call>().ToArray() is [var nested])
            {
                returnedTuple = new (string?, Term?)[tupleResult.Items.Count];
                for (int index = 0; index < returnedTuple.Length; index++)
                {
                    Expr item = tupleResult.Items[index];
                    if (ReferenceEquals(item, nested))
                    {
                        continue;
                    }

                    if (item is Expr.Variable variable && variable.Name != input && IsBound(variable))
                    {
                        returnedTuple[index] = (variable.Name, null);
                    }
                    else if (AttributeLiteral.TryNormalizeConstant(item, out Term constant))
                    {
                        returnedTuple[index] = (null, constant);
                    }
                    else
                    {
                        return null;
                    }
                }

                call = nested;
            }

            if (sequence.Items.Count > 1 && first is Expr.Match { Pattern: Pattern.Variable target, Value: Expr.Call value }
                && target.Name != input && !parameters.Contains(target.Name, StringComparer.Ordinal))
            {
                call = value;
                result = target;
            }

            if (call is null)
            {
                return null;
            }

            bool consumesResult = call.Arguments.OfType<Expr.Variable>().Any(argument => argument.Name == input);
            int constructedArgument = -1;
            if (sequence.Items.Count == 1 && !caught)
            {
                for (int index = 0; index < call.Arguments.Count && index < FirstReservedXRegister; index++)
                {
                    Expr argument = call.Arguments[index];
                    bool listTail = index != 0 && argument is Expr.List { Items.Count: > 0, Tail: Expr.Variable tail } list
                        && tail.Name == input && list.Items.All(item => item is Expr.Variable head && IsBound(head));
                    bool tupleTail = (index != 0 || !consumesResult) && argument is Expr.Tuple tuple
                        && tuple.Items.OfType<Expr.Variable>().Any(field => field.Name == input)
                        && tuple.Items.All(field => field is Expr.Variable variable && IsBound(variable)
                            || AttributeLiteral.TryNormalizeConstant(field, out _));
                    if (listTail || tupleTail)
                    {
                        constructedArgument = index;
                        break;
                    }
                }
            }

            if (!TryResolveOrdinaryCall(call, out string? module, constructedArgument)
                || call.Arguments.OfType<Expr.Variable>().Any(argument => !IsBound(argument)))
            {
                return null;
            }

            if (sequence.Items.Count == 1)
            {
                return consumesResult || constructedArgument >= 0
                    ? new ForwardedCall(
                        call,
                        module,
                        input,
                        null,
                        null,
                        ConstructedArgument: constructedArgument,
                        ReturnedTuple: returnedTuple,
                        Caught: caught
                    )
                    : null;
            }

            var continuation = new Expr.Sequence(sequence.Items.Skip(1).ToArray());
            var bindings = parameters.Select(name => (Pattern)new Pattern.Variable(name)).ToList();
            bindings.Add(new Pattern.Variable(input));
            if (result is not null)
            {
                bindings.Add(result);
            }

            if (ReadUsedEntryParameters(new Clause(bindings, null, continuation)) is not { } used)
            {
                return null;
            }

            string? output = result is not null && used.Contains(result.Name) ? result.Name : null;
            if (consumesResult && !used.Contains(input))
            {
                return new ForwardedCall(
                    call,
                    module,
                    input,
                    output,
                    continuation
                );
            }

            if (!consumesResult && used.Contains(input)
                && call.Arguments is [Expr.Variable firstArgument, ..]
                && !used.Contains(firstArgument.Name)
                && !call.Arguments.Skip(1).OfType<Expr.Variable>().Any(argument => argument.Name == firstArgument.Name))
            {
                return new ForwardedCall(
                    call,
                    module,
                    input,
                    output,
                    continuation,
                    firstArgument.Name
                );
            }

            return null;

            bool IsBound(Expr.Variable variable) =>
                variable.Name != VariableScopeNames.Wildcard
                && (variable.Name == input || parameters.Contains(variable.Name, StringComparer.Ordinal));
        }

        private bool EmitForwardedCall(
            ForwardedCall plan,
            BeamSourceLocation previousCall,
            ForwardedMapReturn? returnedMap = null
        )
        {
            int arity = plan.Call.Arguments.Count;
            var registers = new List<(int Destination, int Source)>();
            var stack = new List<(int Destination, int Source)>();
            var constants = new List<(int Destination, Term Value)>();
            int catchToken = -1;
            int catchHandler = -1;
            if (plan.Caught)
            {
                catchToken = Slot();
                catchHandler = Label();
                EnterCatch(catchToken, catchHandler);
            }

            int firstArgument = 0;
            if (plan.ReusedInput is { } reused)
            {
                int slot = variables[reused];
                owner.Op(Swap, YRegisterTag, slot);
                owner.Operand(XRegisterTag, 0);
                variables.Remove(reused);
                variables.Add(plan.Input, slot);
                firstArgument = 1;
            }

            Expr? constructed = plan.ConstructedArgument >= 0 ? plan.Call.Arguments[plan.ConstructedArgument] : null;
            if (constructed is Expr.Tuple tupleArgument
                && TryReadBoundTupleOperands(
                    tupleArgument,
                    plan.Input,
                    variables,
                    out var tupleOperands
                ))
            {
                EmitTupleWithX0(tupleOperands, plan.ConstructedArgument);
            }
            else if (constructed is Expr.List list)
            {
                owner.Op(TestHeap, BeamWire.UnsignedTag, list.Items.Count * ConsHeapWords);
                owner.Operand(BeamWire.UnsignedTag, 1);
                int tailRegister = 0;
                for (int index = list.Items.Count - 1; index >= 0; index--)
                {
                    string head = ((Expr.Variable)list.Items[index]).Name;
                    if (head == plan.Input)
                    {
                        owner.Op(PutList, XRegisterTag, 0);
                    }
                    else
                    {
                        owner.Op(PutList, YRegisterTag, variables[head]);
                    }

                    owner.Operand(XRegisterTag, tailRegister);
                    owner.Operand(XRegisterTag, plan.ConstructedArgument);
                    tailRegister = plan.ConstructedArgument;
                }
            }

            for (int index = firstArgument; index < arity; index++)
            {
                if (plan.Call.Arguments[index] is Expr.Variable variable)
                {
                    if (variable.Name != plan.Input)
                    {
                        stack.Add((index, variables[variable.Name]));
                    }
                    else if (index != 0)
                    {
                        registers.Add((index, 0));
                    }
                }
                else if (AttributeLiteral.TryNormalizeConstant(plan.Call.Arguments[index], out Term constant))
                {
                    constants.Add((index, constant));
                }
            }

            owner.EmitOrderedTailMoves(registers, constants, stack);
            if (plan.Caught)
            {
                int[] clearedSlots = stack.Select(load => load.Source).Distinct().Order().ToArray();
                if (clearedSlots.Length != 0)
                {
                    owner.instructions.WriteByte(InitYRegisters);
                    owner.instructions.WriteByte(ExtendedListOperand);
                    owner.Operand(BeamWire.UnsignedTag, clearedSlots.Length);
                    foreach (int slot in clearedSlots)
                    {
                        owner.Operand(YRegisterTag, slot);
                    }
                }

                owner.EmitCallLine(plan.Call, previousCall);
                Call(plan.Module, plan.Call.Function, arity);
                EndCatch(catchToken, catchHandler);
                owner.EmitFrameReturn(frameSize);

                return true;
            }

            if (plan.ReturnedTuple is { } returned)
            {
                owner.EmitCallLine(plan.Call, previousCall);
                Call(plan.Module, plan.Call.Function, arity);
                EmitTupleWithX0(returned.Select(operand =>
                    (operand.Name is null ? (int?)null : variables[operand.Name], operand.Constant)).ToArray());
                owner.EmitFrameReturn(frameSize);

                return true;
            }

            if (plan.Continuation is null)
            {
                if (plan.Module is null)
                {
                    EmitFramedLocalTail(plan.Call, entries[(plan.Call.Function, arity)]);

                    return true;
                }
                else
                {
                    owner.EmitCallLine(plan.Call, previousCall);
                    owner.Op(TailExternalCallWithFrame, BeamWire.UnsignedTag, arity);
                    owner.Operand(BeamWire.UnsignedTag, owner.Import(plan.Module, plan.Call.Function, arity));
                }

                owner.Operand(BeamWire.UnsignedTag, frameSize);

                return true;
            }

            if (returnedMap is not null && variables.TryGetValue(returnedMap.Source, out int sourceSlot)
                && sourceSlot > 0 && sourceSlot == nextSlot - 1)
            {
                // All outgoing operands are in X. Only the proven map remains
                // live across the call, and its slot becomes Y0 after trim.
                EmitRangeTrim(sourceSlot, 1);
                owner.EmitCallLine(plan.Call, previousCall);
                Call(plan.Module, plan.Call.Function, arity);
                EmitMapInstruction(
                    exact: false,
                    failure: 0,
                    source: 0,
                    live: 1,
                    count: returnedMap.Fields.Count,
                    sourceTag: YRegisterTag
                );
                foreach (var (key, value) in returnedMap.Fields)
                {
                    owner.LiteralOperand(key);
                    if (value is null)
                    {
                        owner.Operand(XRegisterTag, 0);
                    }
                    else
                    {
                        owner.LiteralOperand(value);
                    }
                }

                owner.EmitFrameReturn(1);

                return true;
            }

            owner.EmitCallLine(plan.Call, previousCall);
            Call(plan.Module, plan.Call.Function, arity);
            if (plan.Result is { } result)
            {
                if (plan.Continuation.Items is [Expr.Tuple tuple]
                    && TryReadBoundTupleOperands(
                        tuple,
                        result,
                        variables,
                        out var operands
                    ))
                {
                    EmitTupleWithX0(operands);
                    owner.EmitFrameReturn(frameSize);

                    return true;
                }

                if (plan.Continuation.Items is [Expr.Case decision]
                    && TryEmitPreparedTupleCase(decision, x0Binding: result, returnResult: true))
                {
                    return true;
                }

                variables.Add(result, Save());
            }

            return false;
        }

        private bool TryEmitBoundCallTuple(Expr binding, Expr continuation)
        {
            if (binding is not Expr.Match
                {
                    Pattern: Pattern.Variable { Name: not VariableScopeNames.Wildcard } result,
                    Value: Expr.Call call
                }
                || variables.ContainsKey(result.Name)
                || !HasSimpleDecodeArguments(call)
                || continuation is not Expr.Tuple tuple)
            {
                return false;
            }

            if (!TryReadBoundTupleOperands(
                tuple,
                result.Name,
                variables,
                out var operands
            ))
            {
                return false;
            }

            Expression(call);
            EmitTupleWithX0(operands);

            return true;
        }

        private Expr.Sequence? TryEmitFirstResultTupleBinding(Pattern.Variable firstResult, Expr.Sequence continuation)
        {
            if (owner.receiveScratchRegisters is not null
                || continuation.Items is not
                    [Expr.Match { Pattern: Pattern.Variable binding, Value: var value }, .., Expr.Case]
                || binding.Name == firstResult.Name || binding.Name == VariableScopeNames.Wildcard
                || variables.ContainsKey(binding.Name) || deferredPairMembers.ContainsKey(binding.Name))
            {
                return null;
            }

            var tuple = value is Expr.RecordConstruction record ? RecordExpressions.Create(record) : value as Expr.Tuple;
            if (tuple is null || !TryReadBoundTupleOperands(
                tuple,
                firstResult.Name,
                variables,
                out var operands
            ))
            {
                return null;
            }

            var rest = continuation with { Items = continuation.Items.Skip(1).ToArray() };
            var tracked = variables.Keys.Select(name => (Pattern)new Pattern.Variable(name)).Append(firstResult).Append(binding).ToArray();
            if (ReadUsedEntryParameters(new Clause(tracked, null, rest)) is not { } used
                || !used.Contains(binding.Name))
            {
                return null;
            }

            foreach (var (name, slot) in variables.OrderByDescending(item => item.Value))
            {
                if (used.Contains(name) || variables.Any(alias => alias.Key != name && alias.Value == slot)
                    || deferredPairMembers.Values.Any(member => member.Slot == slot))
                {
                    continue;
                }

                EmitTupleWithX0(operands, slot, destinationTag: YRegisterTag);
                variables.Remove(name);
                variables.Add(binding.Name, slot);
                if (used.Contains(firstResult.Name))
                {
                    variables.Add(firstResult.Name, Save());
                }

                return rest;
            }

            return null;
        }

        private static bool TryReadBoundTupleOperands(
            Expr.Tuple tuple,
            string? result,
            Dictionary<string, int> bindings,
            out (int? Slot, Term? Constant)[] operands,
            bool requireResult = true
        )
        {
            operands = new (int? Slot, Term? Constant)[tuple.Items.Count];
            bool usesResult = false;
            for (int index = 0; index < operands.Length; index++)
            {
                Expr item = tuple.Items[index];
                if (item is Expr.Variable variable && variable.Name == result)
                {
                    usesResult = true;
                }
                else if (item is Expr.Variable saved && bindings.TryGetValue(saved.Name, out int slot))
                {
                    operands[index] = (slot, null);
                }
                else if (AttributeLiteral.TryNormalizeConstant(item, out Term constant))
                {
                    operands[index] = (null, constant);
                }
                else
                {
                    return false;
                }
            }

            return usesResult || !requireResult;
        }

        private void EmitTupleWithX0(
            (int? Slot, Term? Constant)[] operands,
            int destination = 0,
            bool forwardX0 = false,
            bool usesX0 = true,
            int destinationTag = XRegisterTag
        )
        {
            owner.Op(TestHeap, BeamWire.UnsignedTag, operands.Length + 1);
            owner.Operand(BeamWire.UnsignedTag, Math.Max(usesX0 ? 1 : 0, ReceiveGuardLiveRegisters));
            if (forwardX0)
            {
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    1
                );
            }

            owner.Op(PutTuple, destinationTag, destination);
            owner.instructions.WriteByte(ExtendedListOperand);
            owner.Operand(BeamWire.UnsignedTag, operands.Length);
            for (int index = 0; index < operands.Length; index++)
            {
                if (operands[index] is (null, null))
                {
                    owner.Operand(XRegisterTag, 0);
                }
                else if (operands[index].Slot is int register)
                {
                    owner.Operand(YRegisterTag, register);
                }
                else
                {
                    owner.LiteralOperand(operands[index].Constant!);
                }
            }
        }

        private void Guard(
            Expr? guard,
            int failure,
            string? selector = null,
            bool formAtomSelection = true
        )
        {
            if (guard is null or Expr.Literal { Value: Atom { Name: "true" } })
            {
                return;
            }
            if (guard is Expr.GuardAlternatives alternatives)
            {
                if (formAtomSelection && TryEmitAtomGuardAlternatives(alternatives, failure, selector))
                {
                    return;
                }

                if (selector is null && TryEmitProtectedTupleGuardAlternatives(alternatives, failure))
                {
                    return;
                }

                int accepted = Label();
                foreach (Expr item in alternatives.Items)
                {
                    int next = Label();
                    if (selector is not null || !TryEmitProtectedPairedGuardValue(item, alternatives.Items, next))
                    {
                        Guard(
                            item,
                            next,
                            selector,
                            formAtomSelection
                        );
                    }

                    JumpTo(accepted);
                    Mark(next);
                }
                JumpTo(failure);
                Mark(accepted);

                return;
            }

            if (guard is Expr.Binary { Operator: ErlangOperators.AndAlso } conjunction)
            {
                if (selector is null && (TryEmitListMapperTupleExclusions(conjunction, failure)
                    || TryEmitBoundTupleBitwiseGuard(conjunction, failure)))
                {
                    return;
                }

                Guard(
                    conjunction.Left,
                    failure,
                    selector,
                    formAtomSelection
                );
                Guard(
                    conjunction.Right,
                    failure,
                    selector,
                    formAtomSelection
                );

                return;
            }
            if (guard is Expr.Binary { Operator: ErlangOperators.OrElse } choices
                && owner.receiveScratchRegisters is null
                && TryEmitIntegerGuardSelection(
                    null,
                    choices,
                    failure,
                    selector
                ))
            {
                return;
            }

            if (guard is Expr.Binary { Operator: ErlangOperators.OrElse } disjunction
                && (owner.receiveScratchRegisters is not null || IsTotalTypeGuard(disjunction.Left)))
            {
                int right = Label();
                int accepted = Label();
                Guard(
                    disjunction.Left,
                    right,
                    selector,
                    formAtomSelection
                );
                JumpTo(accepted);
                Mark(right);
                Guard(
                    disjunction.Right,
                    failure,
                    selector,
                    formAtomSelection
                );
                Mark(accepted);

                return;
            }
            if (guard is Expr.Unary { Operator: ErlangOperators.Not } negation)
            {
                Expression(negation.Operand, failure);
                owner.EmitAtomTest(0, "false", failure);

                return;
            }
            if (guard is Expr.Call arityCall && IsFunctionArityCall(arityCall)
                && arityCall.Arguments[1] is Expr.Literal { Value: Integer arity }
                && arity.Value >= 0 && arity.Value <= byte.MaxValue)
            {
                int? slot = GuardSlot(arityCall.Arguments[0], failure);
                owner.Op(IsFunctionWithArity, LabelTag, failure);
                GuardOperand(arityCall.Arguments[0], slot);
                owner.LiteralOperand(arity);

                return;
            }
            if (ReadTupleArityGuard(guard) is { } arityGuard)
            {
                Expression(arityGuard.Value, failure);
                EmitTupleArityGuard(0, arityGuard.Arity, failure);

                return;
            }
            if (guard is Expr.Binary comparison && TryGuardComparison(comparison, failure, selector))
            {
                return;
            }
            if (owner.ReadRecordTest(guard) is { } record)
            {
                int? slot = PrepareRecordOperand(record.Value, failure);
                owner.EmitRecordTest(
                    failure,
                    slot.HasValue ? YRegisterTag : XRegisterTag,
                    slot.GetValueOrDefault(),
                    record.Name,
                    record.Arity
                );

                return;
            }
            if (guard is Expr.Call range && IsIntegerRangeCall(range)
                && range.Arguments is [var value, Expr.Literal { Value: Integer lower }, Expr.Literal { Value: Integer upper }]
                && lower.Value >= long.MinValue && upper.Value <= long.MaxValue && lower.Value <= upper.Value)
            {
                Expression(value, failure);
                EmitIntegerRangeTests(failure, (long)lower.Value, (long)upper.Value);

                return;
            }
            if (guard is Expr.Call { DynamicRemote: false, Arguments: [var argument] } test
                && test.Module is null or ErlangModuleNames.Module
                && (test.Module is not null || !entries.ContainsKey((test.Function, 1))))
            {
                byte opcode = TypeGuardOpcode(test);
                if (opcode != 0)
                {
                    int? slot = GuardSlot(argument, failure, selector);
                    owner.Op(opcode, LabelTag, failure);
                    GuardOperand(argument, slot, selector);

                    return;
                }
            }
            Expression(guard, failure);
            owner.EmitAtomTest(0, "true", failure);
        }

        private bool IsTotalTypeGuard(Expr guard) => guard switch
        {
            Expr.Binary { Operator: ErlangOperators.AndAlso or ErlangOperators.OrElse } binary =>
                IsTotalTypeGuard(binary.Left) && IsTotalTypeGuard(binary.Right),
            Expr.Call
            {
                DynamicRemote: false,
                Module: null or ErlangModuleNames.Module,
                Arguments: [Expr.Variable or Expr.Literal]
            } call => owner.ResolvesErlangBif(call) && TypeGuardOpcode(call) != 0,
            _ => false
        };

        private byte TypeGuardOpcode(Expr.Call test) => test.Function switch
        {
            "is_atom" => IsAtom,
            "is_binary" => IsBinary,
            "is_integer" => IsInteger,
            "is_list" => IsList,
            "is_tuple" => IsTuple,
            AutoImportNames.IsPid => IsPid,
            AutoImportNames.IsPort => IsPort,
            AutoImportNames.IsBitstring when owner.ResolvesErlangBif(test) => IsBitString,
            AutoImportNames.IsReference when owner.ResolvesErlangBif(test) => IsReference,
            RecordPredicateNames.IsRecord when owner.ResolvesErlangBif(test) => IsAnyNativeRecord,
            AutoImportNames.IsFloat => IsFloat,
            AutoImportNames.IsMap => IsMap,
            AutoImportNames.IsBoolean when owner.ResolvesErlangBif(test) => IsBoolean,
            AutoImportNames.IsNumber => IsNumber,
            AutoImportNames.IsFunction => IsFunction,
            _ => 0
        };

        private Expr? EmitEntryGuardPrefix(
            Clause clause,
            Expr? guard,
            int failure,
            Func<string, (long Lower, long Upper)?>? integerBounds = null,
            int? integerGuardRegister = null,
            int? integerCapture = null,
            FunctionDefinition? entryTypes = null
        )
        {
            if (guard is Expr.GuardAlternatives compoundAlternatives
                && TryEmitEntryTupleGuardAlternatives(clause, compoundAlternatives, failure))
            {
                return null;
            }

            if (guard is Expr.Binary { Operator: ErlangOperators.AndAlso } conjunction)
            {
                Expr? left = EmitEntryGuardPrefix(
                    clause,
                    conjunction.Left,
                    failure,
                    integerBounds,
                    integerGuardRegister,
                    integerCapture,
                    entryTypes
                );

                int? checkedInteger = ReadEntryTypeGuard(clause, conjunction.Left) is { Opcode: IsInteger } integerType
                    ? integerType.Register : null;

                return left is null
                    ? EmitEntryGuardPrefix(
                        clause,
                        conjunction.Right,
                        failure,
                        integerBounds,
                        checkedInteger,
                        integerCapture,
                        entryTypes
                    )
                    : conjunction with { Left = left };
            }

            if (guard is Expr.Binary { Operator: ErlangOperators.OrElse } alternatives
                && HasUnconditionalParameters(clause)
                && TryEmitIntegerGuardSelection(clause, alternatives, failure))
            {
                return null;
            }

            if (guard is not null && ReadTupleArityGuard(guard) is { Value: Expr.Variable tuple, Arity: var arity }
                && HasUnconditionalParameters(clause))
            {
                int register = Array.FindIndex(clause.Patterns.ToArray(),
                    pattern => pattern is Pattern.Variable parameter && parameter.Name == tuple.Name);
                if (register >= 0)
                {
                    EmitTupleArityGuard(register, arity, failure);

                    return null;
                }
            }

            if (guard is Expr.Binary { Operator: ErlangOperators.OrElse } typeAlternatives
                && ReadEntryTypeGuard(clause, typeAlternatives.Left) is { } firstType
                && ReadEntryTypeGuard(clause, typeAlternatives.Right) is { } secondType)
            {
                int otherwise = Label();
                int success = Label();
                owner.Op(firstType.Opcode, LabelTag, otherwise);
                owner.Operand(XRegisterTag, firstType.Register);
                JumpTo(success);
                Mark(otherwise);
                owner.Op(secondType.Opcode, LabelTag, failure);
                owner.Operand(XRegisterTag, secondType.Register);
                Mark(success);

                return null;
            }

            if (guard is Expr.Binary comparison && ReadEntryComparisonOpcode(clause, comparison) is byte opcode)
            {
                bool reverse = comparison.Operator is ErlangOperators.Greater or ErlangOperators.LessOrEqual;
                bool comparesIntegerLiteral = comparison.Left is Expr.Literal { Value: Integer }
                    || comparison.Right is Expr.Literal { Value: Integer };
                owner.Op(opcode, LabelTag, failure);
                EmitComparisonOperand(reverse ? comparison.Right : comparison.Left);
                EmitComparisonOperand(reverse ? comparison.Left : comparison.Right);

                return null;

                void EmitComparisonOperand(Expr operand)
                {
                    if ((opcode is IsLess or IsGreaterOrEqual) && operand is Expr.Variable variable
                        && integerBounds?.Invoke(variable.Name) is { } bounds && bounds.Lower < bounds.Upper)
                    {
                        int register = ArgumentRegister(clause, variable.Name);
                        owner.EmitTypedRegister(
                            register,
                            IntegerTypeBits,
                            bounds.Lower,
                            bounds.Upper
                        );
                    }
                    else if (opcode is IsLess or IsGreaterOrEqual && integerCapture is int captured
                        && operand is Expr.Variable parameter && ArgumentRegister(clause, parameter.Name) == captured)
                    {
                        owner.EmitTypedRegister(captured, IntegerTypeBits);
                    }
                    else if (opcode == IsGreaterOrEqual && comparesIntegerLiteral && integerGuardRegister is int checkedRegister
                        && operand is Expr.Variable checkedVariable && ArgumentRegister(clause, checkedVariable.Name) == checkedRegister)
                    {
                        // An is_integer guard refines the same SSA value along its success edge.
                        owner.EmitTypedRegister(checkedRegister, IntegerTypeBits);
                    }
                    else if (entryTypes is not null && opcode is ExactEqualTest or ExactNotEqualTest
                        && operand is Expr.Variable input && ArgumentRegister(clause, input.Name) is >= 0 and var source
                        && ReadAtomOrTupleEntryType(entryTypes, source) is > 0 and var type)
                    {
                        owner.EmitTypedRegister(source, type);
                    }
                    else
                    {
                        EmitDirectOperand(clause, operand);
                    }
                }
            }
            if (ReadEntryFunctionArityGuard(clause, guard) is { } function)
            {
                owner.Op(IsFunctionWithArity, LabelTag, failure);
                owner.Operand(XRegisterTag, function.Register);
                owner.LiteralOperand(function.Arity);

                return null;
            }

            if (ReadEntryTypeGuard(clause, guard) is not { } test)
            {
                return guard;
            }

            owner.Op(test.Opcode, LabelTag, failure);
            owner.Operand(XRegisterTag, test.Register);

            return null;

        }

        private bool TryEmitIntegerGuardSelection(
            Clause? clause,
            Expr.Binary guard,
            int failure,
            string? selector = null
        )
        {
            // All tests must be total, exact comparisons on the same entry
            // value. An arithmetic equality would also accept a float.
            if (ReadIntegerGuardKey(guard.Left) is not { } first)
            {
                return false;
            }

            int register;
            bool stack = false;
            if (clause is not null)
            {
                register = Array.FindIndex(clause.Patterns.ToArray(),
                    pattern => pattern is Pattern.Variable parameter && parameter.Name == first.Name);
                if (register < 0)
                {
                    return false;
                }
            }
            else if (owner.ModuleOptimizationDisabled || !owner.SsaTypeInferenceEnabled)
            {
                return false;
            }
            else if (selector == first.Name)
            {
                register = 0;
            }
            else if (variables.TryGetValue(first.Name, out register))
            {
                stack = true;
            }
            else
            {
                return false;
            }

            var keys = new HashSet<Integer> { first.Key };
            Expr remaining = guard.Right;
            while (remaining is Expr.Binary { Operator: ErlangOperators.OrElse } next)
            {
                if (owner.ModuleOptimizationDisabled || !owner.SsaTypeInferenceEnabled
                    || ReadIntegerGuardKey(next.Left) is not { } key || key.Name != first.Name || !keys.Add(key.Key))
                {
                    return false;
                }

                remaining = next.Right;
            }

            if (ReadIntegerGuardKey(remaining) is not { } last || last.Name != first.Name || !keys.Add(last.Key))
            {
                return false;
            }

            int success = Label();
            owner.Op(SelectValue, stack ? YRegisterTag : XRegisterTag, register);
            owner.EmitMembershipSelectTable(failure, keys.OrderBy(key => key.Value).Select(key => ((Term)key, success)).ToArray());
            Mark(success);

            return true;
        }

        private static (string Name, Integer Key)? ReadIntegerGuardKey(Expr guard) => guard switch
        {
            Expr.Binary
            {
                Operator: ErlangOperators.ExactEqual,
                Left: Expr.Variable variable, Right: Expr.Literal { Value: Integer key }
            } => (variable.Name, key),
            Expr.Binary
            {
                Operator: ErlangOperators.ExactEqual,
                Left: Expr.Literal { Value: Integer key }, Right: Expr.Variable variable
            } => (variable.Name, key),
            _ => null
        };

        private static byte? ReadEntryComparisonOpcode(Clause clause, Expr.Binary comparison)
        {
            byte opcode = GuardComparisonOpcode(comparison);

            return opcode != 0 && HasUnconditionalParameters(clause)
                && IsEntryOperand(comparison.Left) && IsEntryOperand(comparison.Right)
                ? opcode : null;

            bool IsEntryOperand(Expr operand) => operand is Expr.Variable variable
                ? variable.Name != VariableScopeNames.Wildcard
                    && clause.Patterns.OfType<Pattern.Variable>().Any(parameter => parameter.Name == variable.Name)
                : AttributeLiteral.TryNormalizeConstant(operand, out _);
        }

        private (int Register, Integer Arity)? ReadEntryFunctionArityGuard(Clause clause, Expr? guard)
        {
            if (guard is not Expr.Call { Arguments: [Expr.Variable function, Expr.Literal { Value: Integer arity }] } call
                || function.Name == VariableScopeNames.Wildcard || !IsFunctionArityCall(call) || !owner.ResolvesErlangBif(call)
                || arity.Value < 0 || arity.Value > byte.MaxValue)
            {
                return null;
            }

            for (int register = 0; register < clause.Patterns.Count; register++)
            {
                if (clause.Patterns[register] is Pattern.Variable parameter && parameter.Name == function.Name)
                {
                    return (register, arity);
                }
            }

            return null;
        }

        private (byte Opcode, int Register)? ReadEntryTypeGuard(Clause clause, Expr? guard)
        {
            if (guard is not Expr.Call
                {
                    Module: null or ErlangModuleNames.Module,
                    DynamicRemote: false,
                    Arguments: [Expr.Variable tested]
                } call
                || !owner.ResolvesErlangBif(call))
            {
                return null;
            }

            byte opcode = TypeGuardOpcode(call);
            if (opcode == 0)
            {
                return null;
            }

            for (int index = 0; index < clause.Patterns.Count; index++)
            {
                Pattern.Variable? parameter = clause.Patterns[index] switch
                {
                    Pattern.Variable variable => variable,
                    AliasPattern { Left: Pattern.Variable variable, Right: Pattern.Tuple { } } => variable,
                    AliasPattern { Left: Pattern.Tuple { }, Right: Pattern.Variable variable } => variable,
                    _ => null
                };
                if (parameter?.Name == tested.Name)
                {
                    return (opcode, index);
                }
            }

            return null;
        }

        private bool TryGuardComparison(Expr.Binary comparison, int failure, string? selector)
        {
            byte opcode = GuardComparisonOpcode(comparison);
            if (opcode == 0)
            {
                return false;
            }

            if (selector is null && owner.receiveScratchRegisters is null
                && TryEmitRegisterGuardArithmetic(comparison, opcode, failure))
            {
                return true;
            }

            int? left = GuardSlot(comparison.Left, failure, selector);
            int? right = GuardSlot(comparison.Right, failure, selector);
            if (selector is null && left is int counter && ReadGuardedIncreasingCounterLimit(comparison, update: false) is long limit)
            {
                owner.Op(IsGreaterOrEqual, LabelTag, failure);
                owner.EmitTypedRegister(
                    counter,
                    IntegerTypeBits,
                    lower: 0,
                    registerTag: YRegisterTag
                );
                owner.LiteralOperand(new Integer(limit + 1));

                return true;
            }

            owner.Op(opcode, LabelTag, failure);
            if (comparison.Operator is ErlangOperators.Greater or ErlangOperators.LessOrEqual)
            {
                GuardOperand(comparison.Right, right, selector);
                GuardOperand(comparison.Left, left, selector);
            }
            else
            {
                GuardOperand(comparison.Left, left, selector);
                GuardOperand(comparison.Right, right, selector);
            }

            return true;
        }

        private bool TryEmitRegisterGuardArithmetic(Expr.Binary comparison, byte opcode, int failure)
        {
            var (left, right) = EntryComparisonOperands(comparison);
            bool arithmeticOnLeft = left is Expr.Binary;
            Expr other = arithmeticOnLeft ? right : left;
            if ((arithmeticOnLeft ? left : right) is not Expr.Binary arithmetic
                || !IsRegisterArithmeticOperator(arithmetic.Operator)
                || !IsBoundOperand(arithmetic.Left) || !IsBoundOperand(arithmetic.Right) || !IsBoundOperand(other))
            {
                return false;
            }

            int? otherSlot = GuardSlot(other, failure);
            EmitArithmetic(arithmetic, failure);
            owner.Op(opcode, LabelTag, failure);
            if (arithmeticOnLeft)
            {
                EmitResultOperand();
                GuardOperand(other, otherSlot);
            }
            else
            {
                GuardOperand(other, otherSlot);
                EmitResultOperand();
            }

            return true;

            bool IsBoundOperand(Expr operand) => operand is Expr.Variable variable
                ? variables.ContainsKey(variable.Name)
                : AttributeLiteral.TryNormalizeConstant(operand, out _);

            void EmitResultOperand()
            {
                // A successful mask with a negative constant proves integer without a bounded range.
                if (owner.SsaTypeInferenceEnabled && arithmetic.Operator == ErlangOperators.BitwiseAnd
                    && (arithmetic.Left is Expr.Variable && IsNegativeInteger(arithmetic.Right)
                        || arithmetic.Right is Expr.Variable && IsNegativeInteger(arithmetic.Left)))
                {
                    owner.EmitTypedRegister(0, IntegerTypeBits);
                }
                else
                {
                    owner.Operand(XRegisterTag, 0);
                }
            }

            static bool IsNegativeInteger(Expr operand) =>
                AttributeLiteral.TryNormalizeConstant(operand, out Term constant)
                && constant is Integer { Value.Sign: < 0 };
        }

        private static byte GuardComparisonOpcode(Expr.Binary comparison) => comparison.Operator switch
        {
            ErlangOperators.ExactEqual => ExactEqualTest,
            ErlangOperators.ExactNotEqual => ExactNotEqualTest,
            ErlangOperators.NumericEqual => HasAtomOperand(comparison) ? ExactEqualTest : NumericEqualTest,
            ErlangOperators.NumericNotEqual => HasAtomOperand(comparison) ? ExactNotEqualTest : NumericNotEqualTest,
            ErlangOperators.Less or ErlangOperators.Greater => IsLess,
            ErlangOperators.LessOrEqual or ErlangOperators.GreaterOrEqual => IsGreaterOrEqual,
            _ => 0
        };

        private int? GuardSlot(Expr expression, int? failure, string? selector = null) =>
            IsGuardSelector(expression, selector) || AttributeLiteral.TryNormalizeConstant(expression, out _)
                ? null
                : ValueSlot(expression, failure);

        private static bool IsGuardSelector(Expr expression, string? selector) =>
            selector is not null && expression is Expr.Variable variable && variable.Name == selector;

        private void GuardOperand(Expr expression, int? slot, string? selector = null)
        {
            if (slot is int register)
            {
                owner.Operand(YRegisterTag, register);
            }
            else if (IsGuardSelector(expression, selector))
            {
                owner.Operand(XRegisterTag, 0);
            }
            else if (AttributeLiteral.TryNormalizeConstant(expression, out Term constant))
            {
                owner.LiteralOperand(constant);
            }
        }

        private Pattern?[] EmitEntryShapeTests(FunctionDefinition function, Clause clause, int failure)
        {
            var checkedShapes = new Pattern?[clause.Patterns.Count];
            for (int index = 0; index < checkedShapes.Length; index++)
            {
                Pattern pattern = EntryShape(clause.Patterns[index]);
                if (ListEntryTest(pattern) is { } listOpcode)
                {
                    if (listOpcode != IsNonemptyList || !HasProvenConsEntry(function, index))
                    {
                        owner.Op(listOpcode, LabelTag, failure);
                        owner.Operand(XRegisterTag, index);
                    }
                    checkedShapes[index] = pattern;
                    continue;
                }

                if (pattern is not Pattern.Tuple tuple)
                {
                    continue;
                }

                if (HasTupleTag(tuple, out Atom tag))
                {
                    EmitDetailRecordTest(
                        index,
                        tuple.Items.Count,
                        tag,
                        failure
                    );
                }
                else if (tuple.Items.Count != 2 || clause.Patterns[index] is not AliasPattern
                    || !CanEmitClosedTryTuple(function)
                    || !owner.HasTuplePairEntryFact((function.Name, function.Arity), index))
                {
                    EmitTupleShapeTest(
                        XRegisterTag,
                        index,
                        tuple.Items.Count,
                        failure
                    );
                }

                checkedShapes[index] = tuple;
            }

            return checkedShapes;
        }

        private static Pattern.Tuple? ReadDirectConsHead(Clause clause, int input)
        {
            if (clause.Guard is not null || clause.Patterns[input] is not Pattern.List
                { Items: [Pattern.Tuple tuple], Tail: Pattern.Variable tail }
                || tuple.Items.Skip(1).Any(item => item is not Erlang.Pattern.Variable)
                || clause.Patterns.Where((_, index) => index != input).Any(item => item is not Erlang.Pattern.Variable))
            {
                return null;
            }

            var bindings = clause.Patterns.OfType<Pattern.Variable>()
                .Concat(tuple.Items.OfType<Pattern.Variable>())
                .Append(tail)
                .Where(variable => variable.Name != VariableScopeNames.Wildcard)
                .ToArray();

            return DistinctBindings(bindings) ? tuple : null;
        }

        private (bool Shape, bool Arity, bool Tag)[] EmitSharedEntryTests(
            FunctionDefinition function, IReadOnlyList<Clause> clauses, int failure)
        {
            var checkedShapes = new (bool Shape, bool Arity, bool Tag)[clauses[0].Patterns.Count];
            for (int index = 0; index < checkedShapes.Length; index++)
            {
                Pattern first = EntryShape(clauses[0].Patterns[index]);
                if (ListEntryTest(first) is { } opcode
                    && clauses.All(clause => ListEntryTest(EntryShape(clause.Patterns[index])) == opcode))
                {
                    if (opcode != IsNonemptyList || !HasProvenConsEntry(function, index))
                    {
                        owner.Op(opcode, LabelTag, failure);
                        owner.Operand(XRegisterTag, index);
                    }
                    checkedShapes[index] = (true, false, false);
                }
                else if (first is Pattern.Literal { Value: Atom or Integer } literal && clauses.All(clause =>
                    clause.Patterns[index] is Pattern.Literal other && literal.Value.Equals(other.Value)))
                {
                    owner.Op(ExactEqualTest, LabelTag, failure);
                    owner.Operand(XRegisterTag, index);
                    owner.LiteralOperand(literal.Value);
                    checkedShapes[index] = (true, false, false);
                }
                else if (first is Pattern.Tuple tuple && clauses.All(clause =>
                    EntryShape(clause.Patterns[index]) is Pattern.Tuple))
                {
                    bool sharedArity = clauses.All(clause =>
                        ((Pattern.Tuple)EntryShape(clause.Patterns[index])).Items.Count == tuple.Items.Count);
                    bool hasTag = HasTupleTag(tuple, out Atom tag);
                    bool sharedTag = sharedArity && hasTag && clauses.All(clause =>
                        EntryShape(clause.Patterns[index]) is Pattern.Tuple other
                        && HasTupleTag(other, out Atom otherTag) && tag.Equals(otherTag));
                    if (sharedTag)
                    {
                        EmitDetailRecordTest(
                            index,
                            tuple.Items.Count,
                            tag,
                            failure
                        );
                    }
                    else if (sharedArity)
                    {
                        EmitTupleShapeTest(
                            XRegisterTag,
                            index,
                            tuple.Items.Count,
                            failure
                        );
                    }
                    else
                    {
                        owner.Op(IsTuple, LabelTag, failure);
                        owner.Operand(XRegisterTag, index);
                    }

                    checkedShapes[index] = (true, sharedArity, sharedTag);
                }
            }

            return checkedShapes;
        }

        private HashSet<int>?[] EmitSharedEntryTupleLiterals(IReadOnlyList<Clause> clauses, int failure)
        {
            int arity = clauses[0].Patterns.Count;
            var checkedFields = new HashSet<int>?[arity];
            for (int argument = 0; argument < arity; argument++)
            {
                if (clauses[0].Patterns[argument] is not Pattern.Tuple tuple
                    || clauses.Any(clause => clause.Patterns[argument] is not Pattern.Tuple other
                        || other.Items.Count != tuple.Items.Count))
                {
                    continue;
                }

                for (int field = 0; field < tuple.Items.Count; field++)
                {
                    if (tuple.Items[field] is not Pattern.Literal literal
                        || field == 0 && literal.Value is Atom
                        || clauses.Any(clause => ((Pattern.Tuple)clause.Patterns[argument]).Items[field]
                            is not Pattern.Literal other || !literal.Value.Equals(other.Value)))
                    {
                        continue;
                    }

                    owner.EmitTuplePart(argument, field, arity);
                    owner.Op(ExactEqualTest, LabelTag, failure);
                    owner.Operand(XRegisterTag, arity);
                    owner.LiteralOperand(literal.Value);
                    (checkedFields[argument] ??= []).Add(field);
                }
            }

            return checkedFields;
        }

        private static Pattern EntryShape(Pattern pattern) => pattern switch
        {
            AliasPattern { Left: Pattern.Variable { }, Right: Pattern.Tuple { } or Pattern.List { } } alias => alias.Right,
            AliasPattern { Left: Pattern.Tuple { } or Pattern.List { }, Right: Pattern.Variable { } } alias => alias.Left,
            _ => pattern
        };

        private static byte? ListEntryTest(Pattern pattern) => pattern switch
        {
            Pattern.List { Items.Count: > 0 } => IsNonemptyList,
            Pattern.List { Items.Count: 0, Tail: null } or Pattern.Literal { Value: Nil } => IsNil,
            _ => null
        };

        private static bool HasTupleTag(Pattern.Tuple tuple, out Atom tag)
        {
            if (tuple.Items.Count > 0 && tuple.Items[0] is Pattern.Literal { Value: Atom first })
            {
                tag = first;

                return true;
            }

            tag = null!;

            return false;
        }

        private void EmitTupleShapeTest(
            int registerTag,
            int value,
            int arity,
            int failure,
            int selectorType = 0
        )
        {
            owner.Op(IsTuple, LabelTag, failure);
            if (selectorType == 0)
            {
                owner.Operand(registerTag, value);
            }
            else
            {
                owner.EmitTypedRegister(value, selectorType, registerTag: registerTag);
            }

            owner.Op(TestArity, LabelTag, failure);
            owner.Operand(registerTag, value);
            owner.Operand(BeamWire.UnsignedTag, arity);
        }

        private void Pattern(
            Pattern pattern,
            int value,
            int failure,
            Pattern? checkedShape = null,
            bool checkedTupleTag = true,
            bool checkedTupleArity = true,
            bool entryPatternScratch = false,
            HashSet<int>? checkedTupleLiterals = null,
            int? receiveResultField = null,
            int valueTag = YRegisterTag,
            int? tupleScratch = null,
            bool properListValue = false,
            bool useLastBoundReceiveField = false
        )
        {
            switch (pattern)
            {
                case Pattern.Any { } or Pattern.Variable { Name: VariableScopeNames.Wildcard }:
                    return;
                case Pattern.Variable variable:
                    if (variables.TryGetValue(variable.Name, out int bound))
                    {
                        owner.Op(ExactEqualTest, LabelTag, failure);
                        owner.Operand(valueTag, value);
                        owner.Operand(YRegisterTag, bound);
                    }
                    else
                    {
                        if (valueTag == XRegisterTag)
                        {
                            int slot = Slot();
                            owner.MoveRegister(
                                XRegisterTag,
                                value,
                                YRegisterTag,
                                slot
                            );
                            value = slot;
                        }

                        variables.Add(variable.Name, value);
                    }

                    return;
                case AliasPattern alias:
                    Pattern(
                        alias.Left,
                        value,
                        failure,
                        checkedShape,
                        checkedTupleTag,
                        checkedTupleArity,
                        entryPatternScratch: valueTag == XRegisterTag && entryPatternScratch,
                        valueTag: valueTag,
                        tupleScratch: tupleScratch
                    );
                    Pattern(
                        alias.Right,
                        value,
                        failure,
                        checkedShape,
                        checkedTupleTag,
                        checkedTupleArity,
                        entryPatternScratch: valueTag == XRegisterTag && entryPatternScratch,
                        valueTag: valueTag,
                        tupleScratch: tupleScratch
                    );

                    return;
                case Pattern.Literal literal:
                    if (ReferenceEquals(literal, checkedShape))
                    {
                        return;
                    }

                    owner.Op(ExactEqualTest, LabelTag, failure);
                    owner.Operand(valueTag, value);
                    owner.LiteralOperand(literal.Value);

                    return;
                case Pattern.Tuple tuple:
                    bool prechecked = ReferenceEquals(tuple, checkedShape);
                    int firstMember = prechecked && checkedTupleTag && HasTupleTag(tuple, out _) ? 1 : 0;
                    if (!prechecked && receiveResultField != 0 && checkedTupleLiterals?.Contains(0) != true
                        && HasTupleTag(tuple, out Atom tupleTag))
                    {
                        owner.EmitRecordTest(
                            failure,
                            valueTag,
                            value,
                            tupleTag,
                            tuple.Items.Count
                        );
                        firstMember = 1;
                    }
                    else if (!prechecked)
                    {
                        EmitTupleShapeTest(
                            valueTag,
                            value,
                            tuple.Items.Count,
                            failure
                        );
                    }
                    else if (!checkedTupleArity)
                    {
                        owner.Op(TestArity, LabelTag, failure);
                        owner.Operand(valueTag, value);
                        owner.Operand(BeamWire.UnsignedTag, tuple.Items.Count);
                    }

                    for (int index = firstMember; index < tuple.Items.Count; index++)
                    {
                        Pattern item = tuple.Items[index];
                        if (item is Pattern.Any { } or Pattern.Variable { Name: VariableScopeNames.Wildcard }
                            || checkedTupleLiterals?.Contains(index) == true)
                        {
                            continue;
                        }

                        if (index == receiveResultField)
                        {
                            owner.Op(GetTupleElement, valueTag, value);
                            owner.Operand(BeamWire.UnsignedTag, index);
                            owner.Operand(XRegisterTag, 0);
                            continue;
                        }

                        if (useLastBoundReceiveField && index == tuple.Items.Count - 1
                            && item is Pattern.Variable boundField && variables.ContainsKey(boundField.Name))
                        {
                            owner.EmitTuplePart(
                                value,
                                index,
                                0,
                                valueTag
                            );
                            Pattern(
                                item,
                                0,
                                failure,
                                valueTag: XRegisterTag
                            );
                            continue;
                        }

                        bool simpleScratch = entryPatternScratch && (item is Pattern.Literal
                            || valueTag == XRegisterTag && item is Pattern.Variable name && variables.ContainsKey(name.Name));
                        bool nestedTuple = tupleScratch.HasValue && item is Pattern.Tuple nested && CanTestTupleInX0(nested);
                        int? scratch = tupleScratch is int available
                            ? available < FirstReservedXRegister && (nestedTuple || simpleScratch) ? available : null
                            : simpleScratch ? valueTag == XRegisterTag ? 1 : 0 : null;
                        int tag = scratch.HasValue ? XRegisterTag : YRegisterTag;
                        int member = scratch ?? Slot();
                        owner.Op(GetTupleElement, valueTag, value);
                        owner.Operand(BeamWire.UnsignedTag, index);
                        owner.Operand(tag, member);
                        Pattern(
                            item,
                            member,
                            failure,
                            entryPatternScratch: entryPatternScratch,
                            valueTag: tag,
                            tupleScratch: nestedTuple ? tupleScratch + 1 : null
                        );
                    }

                    return;
                case Pattern.List list:
                    int current = value;
                    int currentTag = YRegisterTag;
                    bool useScratch = entryPatternScratch
                        && list.Items.All(item => item is Pattern.Variable { } or Pattern.Literal { } or Pattern.Any { })
                        && list.Tail is null or Pattern.Variable { };
                    bool needsListTest = !ReferenceEquals(list, checkedShape);
                    for (int index = 0; index < list.Items.Count; index++)
                    {
                        Pattern item = list.Items[index];
                        bool needsHead = item is not (Pattern.Any { } or Pattern.Variable { Name: VariableScopeNames.Wildcard });
                        bool needsTail = index + 1 < list.Items.Count
                            || list.Tail is not (Pattern.Any { } or Pattern.Variable { Name: VariableScopeNames.Wildcard });
                        if (needsListTest)
                        {
                            owner.Op(IsNonemptyList, LabelTag, failure);
                            owner.Operand(currentTag, current);
                        }

                        needsListTest = true;
                        bool scratchHead = useScratch && item is Pattern.Literal { };
                        int headTag = scratchHead ? XRegisterTag : YRegisterTag;
                        int head = scratchHead ? 1 : needsHead ? Slot() : -1;
                        bool scratchTail = useScratch && list.Items.Count > 1
                            && (index + 1 < list.Items.Count || list.Tail is null);
                        int tailTag = scratchTail ? XRegisterTag : YRegisterTag;
                        int tail = needsTail ? scratchTail ? 0 : Slot() : -1;
                        if (needsHead && needsTail)
                        {
                            owner.Op(GetList, currentTag, current);
                            owner.Operand(headTag, head);
                            owner.Operand(tailTag, tail);
                        }
                        else if (needsHead || needsTail)
                        {
                            owner.Op(needsHead ? GetHead : GetTail, currentTag, current);
                            owner.Operand(needsHead ? headTag : tailTag, needsHead ? head : tail);
                        }

                        if (scratchHead && item is Pattern.Literal literalHead)
                        {
                            owner.Op(ExactEqualTest, LabelTag, failure);
                            owner.Operand(headTag, head);
                            owner.LiteralOperand(literalHead.Value);
                        }
                        else if (needsHead)
                        {
                            Pattern(item, head, failure);
                        }

                        current = tail;
                        currentTag = tailTag;
                    }

                    if (list.Tail is null && needsListTest)
                    {
                        if (properListValue && list.Items.Count != 0)
                        {
                            // The tail of a proper list is also proper after a successful cons test.
                            owner.Op(IsNil, LabelTag, failure);
                            owner.EmitTypedRegister(current, ProperListTypeBits, registerTag: currentTag);
                        }
                        else
                        {
                            owner.EmitNilTest(currentTag, current, failure);
                        }
                    }
                    else if (list.Tail is not null)
                    {
                        Pattern(list.Tail, current, failure);
                    }

                    return;
                case MapPattern map:
                    EmitMapPattern(map, value, failure);

                    return;
                case BitPattern bits:
                    BinaryPattern(bits, value, failure);

                    return;
                default:
                    throw new NotSupportedException(Unsupported);
            }
        }

        private void BinaryPattern(BitPattern bits, int value, int failure)
        {
            if (bits.Segments is [
                {
                    Value: var signed, Specification:
                    {
                        Type: BitSegmentTypes.Integer,
                        Signed: true, Endian: BitByteOrders.Big, Unit: BitSyntaxDefaults.BinaryUnit, Size: Expr.Variable width
                    }
                }]
                && variables.TryGetValue(width.Name, out int size))
            {
                SignedBytePattern(
                    signed,
                    value,
                    size,
                    failure
                );

                return;
            }
            if (owner.receiveScratchRegisters is null && bits.Segments is [var first, var tail]
                && IsByte(first.Specification)
                && tail.Specification is
                {
                    Type: BitSegmentTypes.Binary, Size: null, Unit: BitSyntaxDefaults.BinaryUnit,
                    Signed: false, Endian: BitByteOrders.Big
                })
            {
                ByteAndBinaryTail(
                    first.Value,
                    tail.Value,
                    value,
                    failure
                );

                return;
            }
            if (owner.receiveScratchRegisters is not null || bits.Segments.Any(segment => !IsByte(segment.Specification)))
            {
                EmitFixedBitPattern(bits, value, failure);

                return;
            }
            FixedBytePattern(bits, value, failure);
        }

        private static int FixedByteOperands(Pattern pattern, bool single) => pattern switch
        {
            Pattern.Variable { Name: VariableScopeNames.Wildcard } => single ? 0 : 2,
            Pattern.Literal { Value: Integer integer } when !single && integer.Value >= byte.MinValue && integer.Value <= byte.MaxValue => 4,
            _ => 6
        };

        private void FixedBytePattern(BitPattern bits, int value, int failure)
        {
            const int byteWidth = BitSyntaxDefaults.BinaryUnit;
            bool single = bits.Segments.Count == 1;
            Load(value);
            owner.Op(StartBinaryMatch, LabelTag, failure);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 1);
            owner.Operand(XRegisterTag, 1);
            owner.Op(BinaryMatch, LabelTag, failure);
            owner.Operand(XRegisterTag, 1);
            owner.instructions.WriteByte(ExtendedListOperand);
            owner.Operand(BeamWire.UnsignedTag, 2 + bits.Segments.Sum(segment => FixedByteOperands(segment.Value, single)));
            owner.Operand(AtomTag, owner.Intern("ensure_exactly"));
            owner.Operand(BeamWire.UnsignedTag, checked(bits.Segments.Count * byteWidth));

            var captures = new List<(Pattern Pattern, int Slot)>();
            foreach (var segment in bits.Segments)
            {
                switch (segment.Value)
                {
                    case Pattern.Variable { Name: VariableScopeNames.Wildcard }:
                        if (!single)
                        {
                            owner.Operand(AtomTag, owner.Intern("skip"));
                            owner.Operand(BeamWire.UnsignedTag, byteWidth);
                        }
                        break;
                    case Pattern.Literal { Value: Integer integer } when !single && integer.Value >= byte.MinValue && integer.Value <= byte.MaxValue:
                        owner.Operand(AtomTag, owner.Intern("=:="));
                        owner.Operand(AtomTag, NilAtomIndex);
                        owner.Operand(BeamWire.UnsignedTag, byteWidth);
                        owner.Operand(BeamWire.UnsignedTag, integer.Value);
                        break;
                    default:
                        int slot = Slot();
                        owner.Operand(AtomTag, owner.Intern("integer"));
                        owner.Operand(BeamWire.UnsignedTag, 2);
                        owner.Operand(AtomTag, NilAtomIndex);
                        owner.Operand(BeamWire.UnsignedTag, byteWidth);
                        owner.Operand(BeamWire.UnsignedTag, BitSyntaxDefaults.NumericUnit);
                        owner.Operand(YRegisterTag, slot);
                        captures.Add((segment.Value, slot));
                        break;
                }
            }
            foreach (var capture in captures)
            {
                Pattern(capture.Pattern, capture.Slot, failure);
            }
        }

        private static bool IsByte(BitSegment specification) =>
            specification is { Type: BitSegmentTypes.Integer, Unit: 1, Signed: false, Endian: BitByteOrders.Big }
                && (specification.Size is null
                    || specification.Size is Expr.Literal { Value: Integer size } && size.Value == 8);

        private void SignedBytePattern(
            Pattern pattern,
            int value,
            int size,
            int failure
        )
        {
            Load(value);
            owner.Op(StartBinaryMatch, LabelTag, failure);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 1);
            owner.Operand(XRegisterTag, 1);
            Load(size, 2);
            owner.Op(GetBinaryInteger, LabelTag, failure);
            owner.Operand(XRegisterTag, 1);
            owner.Operand(BeamWire.UnsignedTag, 3);
            owner.Operand(XRegisterTag, 2);
            owner.Operand(BeamWire.UnsignedTag, BitSyntaxDefaults.BinaryUnit);
            owner.Operand(BeamWire.UnsignedTag, 4); // signed, big-endian
            owner.Operand(XRegisterTag, 2);
            owner.Op(BinaryMatch, LabelTag, failure);
            owner.Operand(XRegisterTag, 1);
            owner.instructions.WriteByte(ExtendedListOperand);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.Operand(AtomTag, owner.Intern("ensure_exactly"));
            owner.Operand(BeamWire.UnsignedTag, 0);
            owner.MoveRegister(
                XRegisterTag,
                2,
                XRegisterTag,
                0
            );
            Pattern(pattern, Save(), failure);
        }

        private void ByteAndBinaryTail(
            Pattern first,
            Pattern tail,
            int value,
            int failure
        )
        {
            Load(value);
            owner.Op(StartBinaryMatch, LabelTag, failure);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 1);
            owner.Operand(XRegisterTag, 1);

            owner.Op(BinaryMatch, LabelTag, failure);
            owner.Operand(XRegisterTag, 1);
            owner.instructions.WriteByte(ExtendedListOperand);
            owner.Operand(BeamWire.UnsignedTag, 13);
            owner.Operand(AtomTag, owner.Intern("ensure_at_least"));
            owner.Operand(BeamWire.UnsignedTag, 8);
            owner.Operand(BeamWire.UnsignedTag, 8);
            owner.Operand(AtomTag, owner.Intern("integer"));
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.Operand(AtomTag, NilAtomIndex);
            owner.Operand(BeamWire.UnsignedTag, 8);
            owner.Operand(BeamWire.UnsignedTag, 1);
            owner.Operand(XRegisterTag, 2);
            owner.Operand(AtomTag, owner.Intern("get_tail"));
            owner.Operand(BeamWire.UnsignedTag, 3);
            owner.Operand(BeamWire.UnsignedTag, 8);
            owner.Operand(XRegisterTag, 3);

            owner.MoveRegister(
                XRegisterTag,
                2,
                XRegisterTag,
                0
            );
            int prefix = Save();
            owner.MoveRegister(
                XRegisterTag,
                3,
                XRegisterTag,
                0
            );
            int suffix = Save();
            Pattern(first, prefix, failure);
            Pattern(tail, suffix, failure);
        }

        private void Call(string? module, string name, int arity)
        {
            if (module is null && entries.TryGetValue((name, arity), out int entry))
            {
                owner.EmitFieldCall(arity, owner.LocalCallTarget(name, arity, entry));
            }
            else
            {
                module ??= owner.ResolveExternalModule(name, arity);
                if (module is null)
                {
                    throw new NotSupportedException(Unsupported);
                }
                owner.Op(ExternalCall, BeamWire.UnsignedTag, arity);
                owner.Operand(BeamWire.UnsignedTag, owner.Import(module, name, arity));
            }
        }

        private void EmitFinalCallOperand(Expr expression, int destination)
        {
            if (destination != 0 && owner.receiveScratchRegisters is null && expression is Expr.RecordAccess access)
            {
                EmitRecordAccess(access, destination);

                return;
            }

            bool constructInDestination = owner.receiveScratchRegisters is null
                && (expression is Expr.List || expression is Expr.Binary { Operator: ErlangOperators.Append } append
                    && AppendPrefix(append.Left) is not null);
            Expression(expression, listDestination: constructInDestination ? destination : 0);
            if (!constructInDestination && destination != 0)
            {
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    destination
                );
            }
        }

        private void Expression(
            Expr expression,
            int? guardFailure = null,
            int listDestination = 0,
            BeamSourceLocation? previousDiscardedCall = null
        )
        {
            if (ReferenceEquals(expression, preparedReceiveCall))
            {
                return;
            }
            if (ReadExternalFunctionLiteral(expression) is { } functionLiteral)
            {
                owner.EmitConstant(functionLiteral, 0);

                return;
            }
            if (AttributeLiteral.TryNormalizeConstant(expression, out Term constant))
            {
                owner.EmitConstant(constant, listDestination);

                return;
            }
            if (owner.ReadRecordTest(expression) is { } recordTest)
            {
                int? slot = PrepareRecordOperand(recordTest.Value, guardFailure);
                int failed = Label();
                int done = Label();
                owner.EmitRecordTest(
                    failed,
                    slot.HasValue ? YRegisterTag : XRegisterTag,
                    slot.GetValueOrDefault(),
                    recordTest.Name,
                    recordTest.Arity
                );
                owner.EmitConstant(Term.A("true"), 0);
                JumpTo(done);
                Mark(failed);
                owner.EmitConstant(Term.A("false"), 0);
                Mark(done);

                return;
            }
            switch (expression)
            {
                case Expr.Variable variable:
                    if (deferredPairMembers.TryGetValue(variable.Name, out var member))
                    {
                        EmitDeferredPairMember(member, 0);
                    }
                    else
                    {
                        Load(variables.TryGetValue(variable.Name, out int slot) ? slot : throw new NotSupportedException(Unsupported));
                    }

                    return;
                case Expr.Bits bits:
                    EmitBits(bits, guardFailure);

                    return;
                case Expr.Map map:
                    EmitMap(map, guardFailure);

                    return;
                case Expr.Tuple tuple:
                    if (TryEmitLinearCallListTuple(tuple) || TryEmitTupleWithConstantCallResult(tuple, guardFailure))
                    {
                        return;
                    }
                    if (guardFailure is null && tuple.Items is [Expr.Literal { Value: Atom tag }, Expr.Call or Expr.Block])
                    {
                        Expression(tuple.Items[1]);
                        owner.Op(TestHeap, BeamWire.UnsignedTag, 3);
                        owner.Operand(BeamWire.UnsignedTag, Math.Max(1, ReceiveGuardLiveRegisters));
                        owner.Op(PutTuple, XRegisterTag, 0);
                        owner.instructions.WriteByte(ExtendedListOperand);
                        owner.Operand(BeamWire.UnsignedTag, 2);
                        owner.LiteralOperand(tag);
                        owner.Operand(XRegisterTag, 0);

                        return;
                    }
                    if (guardFailure is null && (TryEmitWrappedCheckedRecordUpdate(tuple) || TryEmitTupleWithRegisterMember(tuple)))
                    {
                        return;
                    }

                    int tupleOperandBase = nextSlot;
                    bool finalCall = guardFailure is null && tuple.Items.Count > 0 && tuple.Items[^1] is Expr.Call;
                    int savedCount = tuple.Items.Count - (finalCall ? 1 : 0);
                    int?[] members = tuple.Items.Take(savedCount).Select(item => GuardSlot(item, guardFailure)).ToArray();
                    if (finalCall)
                    {
                        Expression(tuple.Items[^1]);
                    }

                    owner.Op(TestHeap, BeamWire.UnsignedTag, tuple.Items.Count + 1);
                    owner.Operand(BeamWire.UnsignedTag, Math.Max(finalCall ? 1 : 0, ReceiveGuardLiveRegisters));
                    owner.Op(PutTuple, XRegisterTag, 0);
                    owner.instructions.WriteByte(ExtendedListOperand);
                    owner.Operand(BeamWire.UnsignedTag, tuple.Items.Count);
                    for (int index = 0; index < members.Length; index++)
                    {
                        GuardOperand(tuple.Items[index], members[index]);
                    }

                    if (finalCall)
                    {
                        owner.Operand(XRegisterTag, 0);
                    }

                    ReleaseOperandSlots(tupleOperandBase);

                    return;
                case Expr.List list:
                    if (TryEmitDeferredPairList(list))
                    {
                        if (listDestination != 0)
                        {
                            owner.MoveRegister(
                                XRegisterTag,
                                0,
                                XRegisterTag,
                                listDestination
                            );
                        }

                        return;
                    }
                    if (list.Items.Count == 0)
                    {
                        Expression(list.Tail ?? new Expr.Literal(Nil.Value), guardFailure);
                        if (listDestination != 0)
                        {
                            owner.MoveRegister(
                                XRegisterTag,
                                0,
                                XRegisterTag,
                                listDestination
                            );
                        }

                        return;
                    }

                    Term? tailLiteral = list.Tail is null ? Nil.Value
                        : AttributeLiteral.TryNormalizeConstant(list.Tail, out Term constantTail) ? constantTail : null;
                    int count = list.Items.Count;
                    while (tailLiteral is not null && count > 0
                        && AttributeLiteral.TryNormalizeConstant(list.Items[count - 1], out Term suffixHead))
                    {
                        tailLiteral = new Cons(suffixHead, tailLiteral);
                        count--;
                    }
                    if (count == 0)
                    {
                        owner.EmitConstant(tailLiteral!, listDestination);

                        return;
                    }

                    int listOperandBase = nextSlot;
                    bool headInX = guardFailure is null && tailLiteral is not null
                        && list.Items[count - 1] is Expr.Call or Expr.Tuple;
                    int savedHeadCount = count - (headInX ? 1 : 0);
                    // v3_core:safe_list separates effects from safe constructors.
                    // A tuple of literals and rooted values can stay unbuilt across
                    // the final call. No tuple field may introduce another effect.
                    Expr.Tuple?[]? delayedHeads = savedHeadCount > 0 && headInX && owner.SsaTypeInferenceEnabled
                        && !owner.ModuleOptimizationDisabled && owner.receiveScratchRegisters is null
                        && list.Items[count - 1] is Expr.Call listProducer && TryResolveOrdinaryCall(listProducer, out _)
                        && list.Items.Take(savedHeadCount).All(IsSafeListHead)
                        ? new Expr.Tuple?[savedHeadCount] : null;
                    int listHeap = count * ConsHeapWords;
                    int?[] items = new int?[savedHeadCount];
                    for (int index = 0; index < savedHeadCount; index++)
                    {
                        Expr item = list.Items[index];
                        if (delayedHeads is not null && item is Expr.Tuple pending && !AttributeLiteral.TryNormalizeConstant(item, out _))
                        {
                            delayedHeads[index] = pending;
                            listHeap += pending.Items.Count + 1;
                            continue;
                        }

                        items[index] = GuardSlot(item, guardFailure);
                    }

                    Atom? listElementTag = null;
                    if (headInX)
                    {
                        if (list.Items[count - 1] is Expr.Tuple
                            { Items: [Expr.Literal { Value: Atom elementTag }, Expr.Call { Module: not null, DynamicRemote: false } elementCall] })
                        {
                            Expression(elementCall);
                            listElementTag = elementTag;
                        }
                        else
                        {
                            Expression(list.Items[count - 1]);
                        }
                    }

                    int? tailSlot = list.Tail is Expr.Variable tail && variables.TryGetValue(tail.Name, out int tailRegister)
                        ? tailRegister : null;
                    bool tailInX = tailSlot is null && tailLiteral is null;
                    if (tailInX)
                    {
                        Expression(list.Tail!, guardFailure);
                    }

                    if (listElementTag is not null)
                    {
                        EmitTaggedRegisterResult(listElementTag, additionalHeapWords: listHeap);
                    }
                    else
                    {
                        owner.Op(TestHeap, BeamWire.UnsignedTag, listHeap);
                        owner.Operand(BeamWire.UnsignedTag, Math.Max(tailInX || headInX ? 1 : 0, ReceiveGuardLiveRegisters));
                    }
                    for (int index = count - 1; index >= 0; index--)
                    {
                        Expr.Tuple? pending = index < savedHeadCount ? delayedHeads?[index] : null;
                        if (pending is not null)
                        {
                            owner.EmitTupleHeader(XRegisterTag, pending.Items.Count, 1);
                            foreach (Expr listMember in pending.Items)
                            {
                                GuardOperand(listMember, listMember is Expr.Variable variable ? variables[variable.Name] : null);
                            }
                        }

                        owner.instructions.WriteByte(PutList);
                        if (headInX && index == count - 1)
                        {
                            owner.Operand(XRegisterTag, 0);
                        }
                        else if (pending is not null)
                        {
                            owner.Operand(XRegisterTag, 1);
                        }
                        else
                        {
                            GuardOperand(list.Items[index], items[index]);
                        }

                        if (index != count - 1 || tailInX)
                        {
                            owner.Operand(XRegisterTag, 0);
                        }
                        else if (tailSlot is int savedTail)
                        {
                            owner.Operand(YRegisterTag, savedTail);
                        }
                        else
                        {
                            owner.LiteralOperand(tailLiteral!);
                        }
                        owner.Operand(XRegisterTag, index == 0 ? listDestination : 0);
                    }

                    ReleaseOperandSlots(listOperandBase);

                    return;
                case Expr.Sequence sequence:
                    var sequenceRecords = checkedRecordBindings;
                    var sequenceCopyHints = freshRecordUpdateOperands;
                    DiscardSequencePrefix(
                        sequence.Items,
                        guardFailure,
                        rememberRecords: guardFailure is null,
                        rememberFreshRecordOperands: guardFailure is null
                    );
                    Expression(sequence.Items[^1], guardFailure);
                    freshRecordUpdateOperands = sequenceCopyHints;
                    checkedRecordBindings = sequenceRecords;

                    return;
                case Expr.Block block:
                    Expression(block.Body, guardFailure);

                    return;
                case Expr.Match match:
                    Match(match, guardFailure, returnValue: true);

                    return;
                case Expr.Receive receive when guardFailure is null:
                    EmitReceive(receive);

                    return;
                case Expr.Case @case:
                    EmitCase(@case, guardFailure);

                    return;
                case Expr.Maybe conditional when guardFailure is null:
                    EmitMaybe(conditional);

                    return;
                case Expr.Fun closure when guardFailure is null:
                    EmitGeneralClosure(closure);

                    return;
                case Expr.FunctionReference reference when guardFailure is null
                    && entries.TryGetValue((reference.Name, reference.Arity), out int entry):
                    owner.EmitClosureAllocation(0, 0, 1);
                    owner.EmitDeclaredFunctionReference(reference, entry, 0);

                    return;
                case Expr.FunctionReference reference when guardFailure is null
                    && owner.ReadAutoImportedFunctionLiteral(reference, entries) is { } literalReference:
                    owner.EmitConstant(literalReference, 0);

                    return;
                case Expr.RecordConstruction record:
                    Expression(RecordExpressions.Create(record), guardFailure);

                    return;
                case Expr.RecordAccess access:
                    EmitRecordAccess(access, 0, guardFailure);

                    return;

                case Expr.RecordUpdate update when guardFailure is null:
                    EmitCheckedRecordUpdate(update);

                    return;
                case Expr.Try { After: { } cleanup } protectedBody when guardFailure is null:
                    EmitTryAfter(protectedBody, cleanup);

                    return;
                case Expr.Try { After: null } protectedBody when guardFailure is null:
                    ProtectedExpression(protectedBody);

                    return;
                case Expr.Catch caught when guardFailure is null:
                    EmitCatch(caught);

                    return;
                case Expr.If conditional when guardFailure is null:
                    Conditional(conditional);

                    return;
                case Expr.Binary { Operator: ErlangOperators.AndAlso or ErlangOperators.OrElse } logical:
                    ShortCircuit(logical, guardFailure);

                    return;
                case Expr.Binary { Operator: ErlangOperators.SubtractList } subtract when guardFailure is null:
                    EmitAppend(subtract, tail: false);

                    return;
                case Expr.Binary { Operator: ErlangOperators.Append } append when guardFailure is null:
                    if (AppendPrefix(append.Left) is { } prefix)
                    {
                        if (prefix.Count == 0)
                        {
                            EmitFinalCallOperand(append.Right, listDestination);
                        }
                        else
                        {
                            Expression(new Expr.List(prefix, append.Right), listDestination: listDestination);
                        }
                    }
                    else
                    {
                        EmitAppend(append, tail: false);
                    }

                    return;
                case Expr.Binary numeric when IsNumericEquality(numeric):
                    EmitNumericComparison(numeric, guardFailure);

                    return;
                case Expr.Binary { Operator: ErlangOperators.Send } send when guardFailure is null:
                    EmitSend(send);

                    return;
                case Expr.Unary { Operator: ErlangOperators.Not } booleanNot:
                    EmitBooleanNot(booleanNot, guardFailure);

                    return;
                case Expr.Unary { Operator: ErlangOperators.Minus or ErlangOperators.BitwiseNot } unaryArithmetic:
                    EmitUnaryArithmetic(unaryArithmetic, guardFailure);

                    return;
                case Expr.Binary { Operator: ErlangOperators.Divide } divide when guardFailure is null:
                    EmitFloatDivision(divide);

                    return;
                case Expr.Binary
                {
                    Operator: ErlangOperators.Plus or ErlangOperators.Minus or ErlangOperators.Multiply
                    or ErlangOperators.IntegerDivide or ErlangOperators.Divide or ErlangOperators.Remainder or ErlangOperators.ShiftLeft or ErlangOperators.ShiftRight
                    or ErlangOperators.BitwiseAnd or ErlangOperators.BitwiseOr or ErlangOperators.BitwiseXor or ErlangOperators.Xor
                } arithmetic:
                    EmitArithmetic(arithmetic, guardFailure);

                    return;
                case Expr.Binary
                {
                    Operator: ErlangOperators.ExactEqual or ErlangOperators.ExactNotEqual
                    or ErlangOperators.LessOrEqual or ErlangOperators.Less or ErlangOperators.Greater or ErlangOperators.GreaterOrEqual
                } binary:
                    EmitComparisonBif(binary, binary.Operator, guardFailure);

                    return;
                case Expr.Call
                {
                    Module: "lists", Function: "foldl",
                    Arguments: [Expr.Fun { SelfName: null } fun, var accumulator, var source]
                } fold:
                    Fold(
                        fold,
                        fun,
                        accumulator,
                        source
                    );

                    return;
                case Expr.Call
                {
                    Module: null or ErlangModuleNames.Module, DynamicRemote: false, Function: "binary_to_list",
                    Arguments: [Expr.Call { Module: null, DynamicRemote: false } inner]
                } convert
                    when guardFailure is null && (convert.Module is not null || !entries.ContainsKey(("binary_to_list", 1)))
                        && entries.ContainsKey((inner.Function, inner.Arguments.Count)):
                    Expression(inner);
                    owner.EmitCallLine(convert, CallLocation(inner, location));
                    Call(convert.Module, convert.Function, 1);

                    return;
                case Expr.Call
                {
                    Module: null or ErlangModuleNames.Module, DynamicRemote: false, Function: "iolist_to_binary",
                    Arguments: [Expr.Call { DynamicRemote: false, Arguments: [_, Expr.Call producer] } projection]
                } convert
                    when guardFailure is null && (convert.Module is not null || !entries.ContainsKey(("iolist_to_binary", 1)))
                        && TryTupleProjection(projection):
                    owner.EmitCallLine(convert, CallLocation(producer, location));
                    Call(convert.Module, convert.Function, 1);

                    return;
                case Expr.Apply apply when guardFailure is null:
                    EmitFunctionValueCall(apply);

                    return;
                case Expr.Call { DynamicRemote: true, Arguments: [_, _, Expr.List { Tail: null }] } dynamic
                    when guardFailure is null:
                    EmitDynamicRemote(dynamic, tail: false);

                    return;
                case Expr.Call { DynamicRemote: false } sourceCall:
                    Expr.Call call = owner.ResolveImportedCall(sourceCall, entries);
                    if (guardFailure is null && ReadStackFreeThrow(call, requireCallerHandler: true) is { } raised)
                    {
                        EmitStackFreeThrow(raised, tail: false);

                        return;
                    }

                    if (guardFailure is null && call is
                        {
                            Module: null or ErlangModuleNames.Module,
                            Function: AutoImportNames.Self or AutoImportNames.Node, Arguments: []
                        }
                        && owner.ResolvesErlangBif(call))
                    {
                        EmitZeroGuardBif(call.Function, 0);

                        return;
                    }
                    if (guardFailure is null && call is
                        {
                            Module: null or ErlangModuleNames.Module,
                            Function: AutoImportNames.Get, Arguments: [var key]
                        }
                        && owner.ResolvesErlangBif(call))
                    {
                        if (AttributeLiteral.TryNormalizeConstant(key, out Term literalKey))
                        {
                            owner.EmitDictionaryLookup(0, literalKey);
                        }
                        else
                        {
                            Expression(key);
                            owner.EmitDictionaryLookup(0);
                        }

                        return;
                    }
                    if (IsIntegerRangeCall(call))
                    {
                        EmitTernaryBifValue(call, guardFailure, needsGc: false);

                        return;
                    }
                    if (call is { Function: RecordPredicateNames.IsRecord, Arguments: [var recordValue] }
                        && owner.ResolvesErlangBif(call))
                    {
                        int? slot = GuardSlot(recordValue, guardFailure);
                        owner.Op(BifOne, LabelTag, guardFailure ?? 0);
                        owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, RecordPredicateNames.IsRecord, 1));
                        GuardOperand(recordValue, slot);
                        owner.Operand(XRegisterTag, 0);

                        return;
                    }
                    if (guardFailure is int partFailure && IsBinaryPartGuard(call))
                    {
                        EmitTernaryBifValue(call, partFailure, needsGc: true);

                        return;
                    }
                    if (guardFailure is int binaryGuardFailure && IsNonAllocatingBinaryGuardCall(call))
                    {
                        EmitNonAllocatingBinaryGuardValue(call, binaryGuardFailure);

                        return;
                    }
                    if (guardFailure is int gcUnaryFailure && IsGcUnaryGuardCall(call))
                    {
                        EmitGcUnaryGuard(call, gcUnaryFailure);

                        return;
                    }
                    if (guardFailure is null && IsGcUnaryGuardCall(call) && owner.ResolvesErlangBif(call))
                    {
                        EmitBodyUnaryBif(call, needsGc: true);

                        return;
                    }
                    if (guardFailure is int functionFailure && IsFunctionArityCall(call))
                    {
                        EmitFunctionArityGuardValue(call, functionFailure);

                        return;
                    }
                    if (guardFailure is int elementFailure && IsElementGuardCall(call))
                    {
                        EmitElementGuard(call, elementFailure);

                        return;
                    }
                    if (guardFailure is not null && IsZeroGuardBif(call))
                    {
                        EmitZeroGuardBif(call.Function, 0);

                        return;
                    }
                    if (guardFailure is int unaryFailure
                        && (call.Function is AutoImportNames.TupleSize or AutoImportNames.Hd or AutoImportNames.Tl or AutoImportNames.Node
                            && IsGuardBif(call, call.Function)
                            || call is { Function: AutoImportNames.IsBitstring or AutoImportNames.IsReference, Arguments.Count: 1 }
                            && owner.ResolvesErlangBif(call)))
                    {
                        EmitUnaryGuardBif(call, unaryFailure);

                        return;
                    }
                    if (guardFailure is null && TryTupleProjection(call))
                    {
                        return;
                    }
                    if (guardFailure is null && IsElementGuardCall(call) && owner.ResolvesErlangBif(call))
                    {
                        EmitBodyBinaryBif(call);

                        return;
                    }
                    if (guardFailure is null && call.Function is AutoImportNames.Hd or AutoImportNames.Tl or AutoImportNames.Node or AutoImportNames.TupleSize
                        && call.Arguments.Count == 1 && owner.ResolvesErlangBif(call))
                    {
                        EmitBodyUnaryBif(call, needsGc: false);

                        return;
                    }
                    if (guardFailure is null && IsNonAllocatingBinaryGuardCall(call))
                    {
                        EmitBodyBinaryBif(call);

                        return;
                    }
                    int argumentBase = nextSlot;
                    int arity = call.Arguments.Count;
                    var argumentLocation = LoadCallArguments(
                        call.Arguments,
                        guardFailure,
                        orderSimpleOperands: guardFailure is null,
                        callSite: CallLocation(call, location)
                    );
                    if (guardFailure is null)
                    {
                        MarkValueMapDefault(sourceCall, call);
                    }

                    if (IsRecursiveListGeneratorFailure(call))
                    {
                        owner.EmitCallLine(call, owner.lastEmittedLine);
                    }
                    else if (CallLocation(call, argumentLocation) != previousDiscardedCall)
                    {
                        owner.EmitCallLine(call, argumentLocation);
                    }
                    if (guardFailure is int failureLabel)
                    {
                        if (arity != 1 || call.Module is not (null or ErlangModuleNames.Module)
                            || call.Function is not ("is_atom" or "is_binary" or "is_integer" or "is_list" or "is_tuple" or "is_boolean" or AutoImportNames.IsPid or AutoImportNames.IsFunction or AutoImportNames.IsMap or AutoImportNames.IsNumber or AutoImportNames.IsPort or AutoImportNames.IsFloat)
                            || call.Module is null && entries.ContainsKey((call.Function, 1)))
                        {
                            throw new NotSupportedException(UnsupportedGuardCall(call));
                        }
                        owner.Op(BifOne, LabelTag, failureLabel);
                        owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, call.Function, arity));
                        owner.Operand(XRegisterTag, 0);
                        owner.Operand(XRegisterTag, 0);
                    }
                    else
                    {
                        Call(call.Module, call.Function, arity);
                    }
                    nextSlot = Math.Max(argumentBase, variables.Values.Select(DecoderSlot).DefaultIfEmpty(-1).Max() + 1);

                    return;
                case Expr.ListComprehension comprehension:
                    Comprehension(comprehension);

                    return;
                case Expr.MapComprehension comprehension:
                    EmitMapComprehension(comprehension);

                    return;
                case Expr.BinaryComprehension comprehension when guardFailure is null:
                    EmitBinaryComprehension(comprehension);

                    return;
                default:
                    throw new NotSupportedException(UnsupportedExpression(expression));
            }
        }

        private bool TryEmitProtectedProjection(FunctionDefinition function)
        {
            if (function.Clauses is not [var clause]
                || clause is not
                {
                    Guard: null, Patterns: [Pattern.Variable first, Pattern.Variable second],
                    Body: Expr.Try
                    {
                        Body: Expr.Call
                        {
                            Module: null or ErlangModuleNames.Module, DynamicRemote: false,
                            Function: "iolist_to_binary", Arguments: [Expr.Call projection]
                        } convert,
                        After: null,
                        Clauses: [
                            {
                                Guard: null, Patterns: [Pattern.Variable result],
                                Body: Expr.Tuple { Items: [Expr.Literal { Value: Atom tag }, Expr.Variable value] }
                            }],
                        Catches: [var handler]
                    }
                }
                || !DistinctBindings(first, second, result) || result.Name != value.Name
                || !ReadWrappedCatch(clause, handler)
                || !owner.ResolvesErlangBif(convert)
                || ReadTupleProjection(projection, requireShape: false) is not { } projected
                || projected.Producer.Arguments is not [Expr.Variable left, Expr.Variable right]
                || left.Name != first.Name || right.Name != second.Name
                || !entries.ContainsKey((projected.Producer.Function, 2)))
            {
                return false;
            }

            int token = Slot();
            int catchLabel = Label();
            owner.Op(Allocate, BeamWire.UnsignedTag, 1);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.Op(TryEnter, YRegisterTag, token);
            owner.Operand(LabelTag, catchLabel);
            owner.EmitCallLine(projected.Producer, location);
            Call(projected.Producer.Module, projected.Producer.Function, 2);
            var previous = CallLocation(projected.Producer, location);
            if (ReturnsTuple(projected.Producer, projected.Index + 1, []))
            {
                owner.EmitTupleElement(projected.Index, 0);
            }
            else
            {
                owner.EmitCallLine(projection, previous);
                int element = owner.Import(ErlangModuleNames.Module, AutoImportNames.Element, 2);
                EmitChoiceElement(element, projected.Index + 1, 0);
                previous = CallLocation(projection, previous);
            }

            owner.EmitCallLine(convert, previous);
            Call(convert.Module, convert.Function, 1);
            EmitWrappedCatchResult(tag, token, catchLabel);

            return true;
        }

        private bool TryEmitProtectedProjectionArgument(FunctionDefinition function)
        {
            if (function.Clauses is not [var clause]
                || clause is not
                {
                    Guard: null, Patterns: [Pattern.Variable first, Pattern.Variable second],
                    Body: Expr.Try
                    {
                        After: null, Clauses.Count: 0, Catches: [var handler],
                        Body: Expr.Sequence
                        {
                            Items:
                            [
                                Expr.Match
                            {
                                Pattern: Pattern.Variable result, Value: Expr.Call
                                {
                                    Module: null, DynamicRemote: false, Arguments: [Expr.Variable key, Expr.Call
                                    {
                                        Module: null or ErlangModuleNames.Module, DynamicRemote: false, Function: "element",
                                        Arguments: [Expr.Literal { Value: Integer index }, Expr.Call
                                        { Module: null, DynamicRemote: false, Arguments: [Expr.Variable data] } read]
                                    } projection]
                                } dispatch
                            },
                                Expr.Tuple { Items: [Expr.Literal { Value: Atom tag }, Expr.Variable value] }
                            ]
                        }
                    }
                }
                || !DistinctBindings(first, second, result) || result.Name != value.Name
                || key.Name != first.Name || data.Name != second.Name || index.Value != 1
                || projection.Module is null && entries.ContainsKey(("element", 2))
                || !entries.ContainsKey((read.Function, 1)) || !entries.ContainsKey((dispatch.Function, 2))
                || !ReadWrappedCatch(clause, handler))
            {
                return false;
            }

            int keySlot = Slot();
            int token = Slot();
            int catchLabel = Label();
            owner.Op(Allocate, BeamWire.UnsignedTag, 2);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.MoveRegister(
                XRegisterTag,
                0,
                YRegisterTag,
                keySlot
            );
            owner.Op(TryEnter, YRegisterTag, token);
            owner.Operand(LabelTag, catchLabel);
            owner.MoveRegister(
                XRegisterTag,
                1,
                XRegisterTag,
                0
            );
            owner.EmitCallLine(read, location);
            Call(read.Module, read.Function, 1);
            var readLocation = CallLocation(read, location);
            owner.EmitCallLine(projection, readLocation);
            EmitChoiceElement(owner.Import(ErlangModuleNames.Module, "element", 2), 1, 1);
            Load(keySlot);
            owner.InitStackSlot(keySlot);
            owner.EmitCallLine(dispatch, CallLocation(projection, readLocation));
            Call(dispatch.Module, dispatch.Function, 2);
            EmitWrappedCatchResult(tag, token, catchLabel);

            return true;
        }

        private void EmitWrappedCatchResult(Atom tag, int token, int catchLabel)
        {
            owner.Op(TryEnd, YRegisterTag, token);
            EmitTaggedRegisterResult(tag);
            owner.EmitFrameReturn(token + 1);
            owner.EmitWrappedCatch(catchLabel, token);
        }

        private (Expr.Call Producer, int Index)? ReadTupleProjection(Expr.Call call, bool requireShape = true)
        {
            if (call is not
                {
                    Function: "element", Module: null or ErlangModuleNames.Module, DynamicRemote: false,
                    Arguments: [Expr.Literal { Value: Integer index }, Expr.Call { Module: null, DynamicRemote: false } producer]
                }
                || index.Value < 1 || index.Value > int.MaxValue
                || !owner.ResolvesErlangBif(call)
                || requireShape && !ReturnsTuple(producer, (int)index.Value, []))
            {
                return null;
            }

            return (producer, (int)index.Value - 1);
        }

        private bool TryTupleProjection(Expr.Call call)
        {
            if (ReadTupleProjection(call) is not { } projected)
            {
                return false;
            }

            Expression(projected.Producer);
            owner.EmitTupleElement(projected.Index, 0);

            return true;
        }

        private void EmitDeferredPairMember((int Slot, int Index) member, int destination)
        {
            owner.Op(GetTupleElement, member.Slot == -1 ? XRegisterTag : YRegisterTag, Math.Max(0, member.Slot));
            owner.Operand(BeamWire.UnsignedTag, member.Index);
            owner.Operand(XRegisterTag, destination);
        }

        private bool IsSafeListHead(Expr item) =>
            IsRooted(item) || item is Expr.Tuple tuple && tuple.Items.All(IsRooted);

        private bool IsRooted(Expr item) =>
            AttributeLiteral.TryNormalizeConstant(item, out _)
            || item is Expr.Variable variable && variables.TryGetValue(variable.Name, out int slot)
                && slot >= 0 && !deferredPairMembers.ContainsKey(variable.Name);

        private bool TryEmitDeferredPairList(Expr.List list, int destination = 0)
        {
            if (deferredPairMembers.Count == 0 || list.Tail is not null || list.Items.Count == 0
                || !list.Items.All(item => item is Expr.Variable variable && deferredPairMembers.ContainsKey(variable.Name)))
            {
                return false;
            }

            int memberRegister = destination + 1;
            owner.EmitConstant(Nil.Value, destination);
            owner.Op(TestHeap, BeamWire.UnsignedTag, list.Items.Count * 2);
            owner.Operand(BeamWire.UnsignedTag, memberRegister);
            foreach (Expr.Variable variable in list.Items.Reverse())
            {
                EmitDeferredPairMember(deferredPairMembers[variable.Name], memberRegister);
                owner.Op(PutList, XRegisterTag, memberRegister);
                owner.Operand(XRegisterTag, destination);
                owner.Operand(XRegisterTag, destination);
            }

            return true;
        }

        private bool TryEmitTupleWithConstantCallResult(Expr.Tuple tuple, int? guardFailure)
        {
            if (guardFailure is not null
                || tuple.Items is not [Expr.Literal { Value: Atom tag }, Expr.Call call]
                || ReadConstantCallResult(call) is not { } value)
            {
                return false;
            }

            // The call still validates its argument and may raise.
            Expression(call);
            owner.EmitConstant(Term.Tuple(tag, value), 0);

            return true;
        }

        private Term? ReadConstantCallResult(Expr.Call call)
        {
            if (call is not { Module: null, DynamicRemote: false }
                || !localFunctions.TryGetValue((call.Function, call.Arguments.Count), out var function)
                || function.Clauses is not [var clause])
            {
                return null;
            }

            Expr result = clause.Body is Expr.Sequence sequence ? sequence.Items[^1] : clause.Body;
            if (result is not Expr.Case { Clauses: [var success, var failure] }
                || !AttributeLiteral.TryNormalizeConstant(success.Body, out Term value)
                || failure.Body is not Expr.Call
                {
                    Function: "exit", Module: null or ErlangModuleNames.Module, DynamicRemote: false, Arguments.Count: 1
                } exit
                || exit.Module is null && localFunctions.ContainsKey(("exit", 1)))
            {
                return null;
            }

            return value;
        }

        private bool ReturnsTuple(
            Expr expression,
            int minimumArity,
            HashSet<(string Name, int Arity)> active,
            bool exact = false
        )
        {
            switch (expression)
            {
                case Expr.Tuple tuple:
                    return exact ? tuple.Items.Count == minimumArity : tuple.Items.Count >= minimumArity;
                case Expr.Sequence sequence:
                    return ReturnsTuple(
                        sequence.Items[^1],
                        minimumArity,
                        active,
                        exact
                    );
                case Expr.Block block:
                    return ReturnsTuple(
                        block.Body,
                        minimumArity,
                        active,
                        exact
                    );
                case Expr.Case decision:
                    return decision.Clauses.All(clause => ReturnsTuple(
                        clause.Body,
                        minimumArity,
                        active,
                        exact
                    ));
                case Expr.If decision:
                    return decision.Clauses.All(clause => ReturnsTuple(
                        clause.Body,
                        minimumArity,
                        active,
                        exact
                    ));
                case Expr.Call { Module: null, DynamicRemote: false } call
                    when localFunctions.TryGetValue((call.Function, call.Arguments.Count), out var function):
                    var key = (function.Name, function.Arity);
                    // A native replacement can return a different shape from
                    // its Erlang stub, including through a local wrapper.
                    if (owner.IsDeclaredNative(key))
                    {
                        return false;
                    }

                    if (!active.Add(key))
                    {
                        // A recursive edge can only return a result from another checked clause.
                        return true;
                    }
                    bool proven = function.Clauses.All(clause => ReturnsTuple(
                        clause.Body,
                        minimumArity,
                        active,
                        exact
                    ));
                    active.Remove(key);

                    return proven;
                case Expr.Call { Module: null or ErlangModuleNames.Module, DynamicRemote: false, Function: "exit", Arguments.Count: 1 } exit
                    when owner.ResolvesErlangBif(exit):
                    return true;
                case Expr.Call
                {
                    Module: null or ErlangModuleNames.Module, DynamicRemote: false,
                    Function: AutoImportNames.Throw, Arguments.Count: 1
                } thrown when owner.ResolvesErlangBif(thrown):
                    return true;
                default:
                    return false;
            }
        }

        private bool EmitArithmetic(
            Expr.Binary expression,
            int? guardFailure,
            int destination = 0,
            BeamSourceLocation? previousLine = null
        )
        {
            int operandBase = nextSlot;
            bool needsGc = expression.Operator != ErlangOperators.Xor;
            bool keepRegister = needsGc && guardFailure is null && owner.receiveScratchRegisters is null;
            bool leftInX = keepRegister && CanKeepInX(expression.Left, expression.Right);
            bool rightInX = keepRegister && !leftInX && CanKeepInX(expression.Right, expression.Left);
            int? left = PrepareOperand(expression.Left, leftInX);
            int? right = PrepareOperand(expression.Right, rightInX);
            if (guardFailure is null)
            {
                var previous = previousLine ?? location;
                owner.EmitArithmeticLine(expression.SourceLine, ref previous);
            }

            if (keepRegister && owner.SsaTypeInferenceEnabled && !owner.ModuleOptimizationDisabled
                && ReceiveGuardLiveRegisters == 0 && expression.Operator == ErlangOperators.Multiply
                && (leftInX && AttributeLiteral.TryNormalizeConstant(expression.Right, out var rightLiteral) && rightLiteral is FloatTerm
                    || rightInX && AttributeLiteral.TryNormalizeConstant(expression.Left, out var leftLiteral) && leftLiteral is FloatTerm))
            {
                Expr constant = leftInX ? expression.Right : expression.Left;
                _ = AttributeLiteral.TryNormalizeConstant(constant, out Term scale);
                owner.Op(FloatConvert, XRegisterTag, 0);
                EmitFloatRegister(0);
                owner.instructions.WriteByte(FloatMove);
                owner.LiteralOperand(scale);
                EmitFloatRegister(1);
                EmitFloatArithmeticResult(FloatMultiply, live: 0, destination: destination);
                ReleaseOperandSlots(operandBase);

                return true;
            }

            owner.Op(needsGc ? GcBifTwo : BifTwo, LabelTag, guardFailure ?? 0);
            if (needsGc)
            {
                owner.Operand(BeamWire.UnsignedTag, Math.Max(ReceiveGuardLiveRegisters, leftInX || rightInX ? 1 : 0));
            }

            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, expression.Operator, 2));
            // OTP normalizes commutative arithmetic with the variable before the literal.
            if (rightInX && left is null && expression.Operator is ErlangOperators.Plus or ErlangOperators.Multiply
                or ErlangOperators.BitwiseAnd or ErlangOperators.BitwiseOr or ErlangOperators.BitwiseXor)
            {
                EmitOperand(expression.Right, right, inX: true);
                EmitOperand(expression.Left, left, inX: false);
            }
            else
            {
                EmitOperand(expression.Left, left, leftInX);
                EmitOperand(expression.Right, right, rightInX);
            }

            owner.Operand(XRegisterTag, destination);
            ReleaseOperandSlots(operandBase);

            return false;

            bool CanKeepInX(Expr value, Expr other) =>
                (value is Expr.Call { DynamicRemote: false }
                    || value is Expr.Binary binary && IsRegisterArithmeticOperator(binary.Operator))
                && !AttributeLiteral.TryNormalizeConstant(value, out _)
                && (other is Expr.Variable variable && variables.ContainsKey(variable.Name)
                    || AttributeLiteral.TryNormalizeConstant(other, out _));

            int? PrepareOperand(Expr value, bool inX)
            {
                if (!inX)
                {
                    return GuardSlot(value, guardFailure);
                }

                Expression(value);

                return null;
            }

            void EmitOperand(Expr value, int? slot, bool inX)
            {
                if (!inX && slot is int counter && guardFailure is null && ReferenceEquals(value, expression.Left)
                    && ReadGuardedIncreasingCounterLimit(expression, update: true) is long limit)
                {
                    owner.EmitTypedRegister(
                        counter,
                        IntegerTypeBits,
                        lower: 0,
                        upper: limit,
                        registerTag: YRegisterTag
                    );
                }
                else if (!inX && slot is int register && guardFailure is null
                    && ReferenceEquals(value, expression.Left) && IsClosedIntegerRecurrenceOperand(expression))
                {
                    owner.EmitTypedRegister(register, IntegerTypeBits, registerTag: YRegisterTag);
                }
                else if (!inX)
                {
                    GuardOperand(value, slot);
                }
                else if (value is Expr.Binary binary && IsIntegerRegisterArithmetic(binary.Operator))
                {
                    owner.EmitTypedRegister(0, IntegerTypeBits);
                }
                else
                {
                    EmitArithmeticCallResultOperand(value);
                }
            }
        }

        private void ReleaseOperandSlots(int operandBase) =>
            nextSlot = Math.Max(operandBase, variables.Values.Select(DecoderSlot).DefaultIfEmpty(-1).Max() + 1);

        private static bool IsIgnoredListTail(Expr expression, string name) =>
            expression is Expr.Case
            {
                Value: Expr.Variable input,
                Clauses:
                    [
                    {
                        Guard: null, Patterns: [Pattern.List { Items.Count: 0, Tail: null }],
                        Body: Expr.Literal { Value: Atom { Name: "true" } }
                    },
                    {
                        Guard: null, Patterns: [Pattern.Variable { Name: VariableScopeNames.Wildcard }],
                        Body: Expr.Literal { Value: Atom { Name: "true" } }
                    }
                    ]
            } && input.Name == name;

        private void DiscardSequencePrefix(
            IReadOnlyList<Expr> items,
            int? guardFailure,
            bool reuseCallSlots = false,
            bool rememberRecords = false,
            int trailingItems = 1,
            bool rememberFreshRecordOperands = false
        )
        {
            int discardedEnd = items.Count - trailingItems;
            for (int index = 0; index < discardedEnd; index++)
            {
                if (TryEmitPositionedStrictMatchRegion(
                    items,
                    index,
                    discardedEnd,
                    guardFailure
                ))
                {
                    index += PositionedStrictMatchRegionLength - 1;
                    continue;
                }

                if (rememberFreshRecordOperands && index == items.Count - 2)
                {
                    RememberFreshRecordOperand(items[index], items[^1]);
                }

                DiscardSequenceItem(
                    items,
                    index,
                    guardFailure,
                    reuseCallSlots
                );
                if (rememberRecords)
                {
                    RememberRecordAccesses(items[index]);
                }
            }
        }

        private void DiscardSequenceItem(
            IReadOnlyList<Expr> items,
            int index,
            int? guardFailure,
            bool reuseCallSlots = false
        )
        {
            EmitWithContinuation(
                items[index],
                items.Skip(index + 1),
                guardFailure,
                returnValue: false,
                reuseCallSlots: reuseCallSlots
            );
        }

        private void EmitWithContinuation(
            Expr item,
            IEnumerable<Expr> continuation,
            int? guardFailure,
            bool returnValue,
            bool reuseCallSlots = false,
            bool caseInputPrepared = false
        )
        {
            if (item is Expr.Block block)
            {
                EmitWithContinuation(
                    block.Body,
                    continuation,
                    guardFailure,
                    returnValue,
                    reuseCallSlots
                );

                return;
            }
            if (item is Expr.Sequence sequence)
            {
                int discardedEnd = sequence.Items.Count - 1;
                for (int index = 0; index < discardedEnd; index++)
                {
                    if (TryEmitPositionedStrictMatchRegion(
                        sequence.Items,
                        index,
                        discardedEnd,
                        guardFailure
                    ))
                    {
                        index += PositionedStrictMatchRegionLength - 1;
                        continue;
                    }

                    EmitWithContinuation(
                        sequence.Items[index],
                        sequence.Items.Skip(index + 1).Concat(continuation),
                        guardFailure,
                        returnValue: false,
                        reuseCallSlots: reuseCallSlots
                    );
                }

                EmitWithContinuation(
                    sequence.Items[^1],
                    continuation,
                    guardFailure,
                    returnValue,
                    reuseCallSlots
                );

                return;
            }

            if (!caseInputPrepared && reuseCallSlots && !returnValue && guardFailure is null
                && item is Expr.Match { Pattern: Pattern.Tuple tuple, Value: Expr.Call } nestedMatch
                && tuple.Items.Any(field => field is Pattern.Tuple) && IsPlainTuplePattern(tuple))
            {
                var scope = new Clause([tuple], null, new Expr.Sequence(continuation.ToArray()));
                Pattern pattern = OmitUnusedCaseBindings(scope, null, null).Patterns[0];
                item = nestedMatch with { Pattern = pattern };
            }

            if (!caseInputPrepared && reuseCallSlots && !returnValue && guardFailure is null
                && (TryBindOwnedCaseResult(item, continuation)
                    || TryBindSplitBinaryResult(item, continuation)
                    || TryReuseBindingSlot(
                        item,
                        continuation,
                        variables.Values.OrderDescending(),
                        allowOrderedCons: true
                    )))
            {
                return;
            }

            if (!caseInputPrepared && reuseCallSlots && !returnValue && guardFailure is null
                && item is Expr.Match
                {
                    Pattern: Pattern.Variable { Name: not VariableScopeNames.Wildcard } binding,
                    Value: Expr.Call { DynamicRemote: false } producer
                }
                && !variables.ContainsKey(binding.Name) && !deferredPairMembers.ContainsKey(binding.Name)
                && producer.Arguments.All(IsPreparedOperand))
            {
                var rest = continuation.ToArray();
                continuation = rest;
                if (ReadUsedEntryParameters(new Clause([binding], null, new Expr.Sequence(rest))) is { Count: 0 })
                {
                    item = producer;
                }
            }

            if (item is Expr.Match { Pattern: Pattern.Variable { Name: VariableScopeNames.Wildcard } } discarded)
            {
                item = discarded.Value;
            }

            var match = item as Expr.Match;
            Expr value = match?.Value ?? item;
            if (match is not null)
            {
                continuation = continuation.Prepend(match with { Value = new Expr.Literal(Nil.Value) });
            }

            string[] exports;
            bool reuseBranchSlots = reuseCallSlots && guardFailure is null
                && (match is null || match.Pattern is Pattern.Variable { });
            switch (value)
            {
                case Expr.Case decision:
                    exports = ReadExports(decision.Clauses);
                    if (!caseInputPrepared && exports.Length == 0)
                    {
                        if (!reuseBranchSlots || !returnValue && IsDiscardedListTail(item))
                        {
                            break;
                        }
                        if (!returnValue && match is not null && TryBindDecodedResult(match))
                        {
                            return;
                        }
                    }

                    EmitCase(
                        decision,
                        guardFailure,
                        inputPrepared: caseInputPrepared,
                        exports: exports.Length == 0 ? null : exports,
                        branchContinuation: reuseBranchSlots ? continuation.ToArray() : null
                    );
                    BindResult();

                    return;
                case Expr.If conditional when guardFailure is null:
                    exports = ReadExports(conditional.Clauses);
                    if (exports.Length == 0 && !returnValue && match is null
                        && TryEmitDiscardedLiteralConditional(conditional))
                    {
                        return;
                    }

                    if (exports.Length == 0 && !reuseBranchSlots)
                    {
                        break;
                    }

                    Conditional(conditional, exports, reuseBranchSlots ? continuation.ToArray() : null);
                    BindResult();

                    return;
                case Expr.Receive receive when guardFailure is null:
                    exports = ReadExports(receive.Clauses, receive.After);
                    if (exports.Length == 0)
                    {
                        break;
                    }

                    EmitReceive(receive, exports, discardResult: !returnValue && match is null && !owner.ModuleOptimizationDisabled);
                    BindResult();

                    return;
            }

            if (returnValue)
            {
                Expression(item, guardFailure);
            }
            else
            {
                Discard(item, guardFailure);
            }

            string[] ReadExports(IReadOnlyList<Clause> clauses, Expr? after = null) =>
                ClosureCaptures.ReadBranchExports(
                    clauses,
                    variables.Keys.Concat(deferredPairMembers.Keys),
                    continuation,
                    after
                );

            void BindResult()
            {
                if (match is not null)
                {
                    MatchValue(match, Save(), returnValue);
                }
            }
        }

        private static bool IsPlainTuplePattern(Pattern pattern) => pattern switch
        {
            Pattern.Tuple tuple => tuple.Items.All(IsPlainTuplePattern),
            Erlang.Pattern.Variable or Erlang.Pattern.Literal or Erlang.Pattern.Any => true,
            _ => false
        };

        private bool IsDiscardedListTail(Expr expression) =>
            expression is Expr.Case { Value: Expr.Variable input }
            && variables.ContainsKey(input.Name) && IsIgnoredListTail(expression, input.Name);

        private bool TryBindSplitBinaryResult(Expr item, IEnumerable<Expr> continuation)
        {
            if (ReadSplitBinaryBinding(item) is not { } binding)
            {
                return false;
            }

            var (call, fields) = binding;
            if (ReadUsedEntryParameters(new Clause(fields, null, new Expr.Sequence(continuation.ToArray()))) is not { } used)
            {
                return false;
            }

            Expression(call);
            for (int index = 0; index < fields.Length; index++)
            {
                string name = fields[index].Name;
                if (used.Contains(name))
                {
                    int slot = Slot();
                    owner.Op(GetTupleElement, XRegisterTag, 0);
                    owner.Operand(BeamWire.UnsignedTag, index);
                    owner.Operand(YRegisterTag, slot);
                    variables.Add(name, slot);
                }
            }

            return true;
        }

        private (Expr.Call Call, Pattern.Variable[] Fields)? ReadSplitBinaryBinding(Expr item)
        {
            if (owner.receiveScratchRegisters is not null || item is not Expr.Match
                {
                    Pattern: Pattern.Tuple { Items: [Pattern.Variable first, Pattern.Variable second] },
                    Value: Expr.Call { Function: AutoImportNames.SplitBinary, DynamicRemote: false, Arguments.Count: 2 } call
                }
                || call.Arguments.Any(argument => argument is not (Expr.Variable or Expr.Literal))
                || (call.Module ?? owner.ResolveExternalModule(call.Function, call.Arguments.Count)) != ErlangModuleNames.Module
                || call.Module is null && entries.ContainsKey((call.Function, call.Arguments.Count)))
            {
                return null;
            }

            Pattern.Variable[] fields = [first, second];
            if (!DistinctBindings(fields)
                || fields.Any(field => variables.ContainsKey(field.Name) || deferredPairMembers.ContainsKey(field.Name)))
            {
                return null;
            }

            return (call, fields);
        }

        private bool TryEmitSplitBinarySingleton(Expr body)
        {
            if (body is not Expr.Sequence
                {
                    Items: [.., var match, Expr.List { Items: [Expr.Variable returned], Tail: null }]
                } sequence)
            {
                return false;
            }

            // Prove freshness before emitting any prefix that could bind the fields.
            if (ReadSplitBinaryBinding(match) is not { } binding
                || sequence.Items.Take(sequence.Items.Count - 2).Any(expression =>
                    expression is not Expr.Call { DynamicRemote: false } call
                    || call.Arguments.Any(argument => argument is not (Expr.Variable or Expr.Literal))))
            {
                return false;
            }
            int index = Array.FindIndex(binding.Fields, field => field.Name == returned.Name);
            if (index < 0)
            {
                return false;
            }

            DiscardSequencePrefix(
                sequence.Items.Take(sequence.Items.Count - 1).ToArray(),
                null,
                reuseCallSlots: true,
                rememberRecords: true
            );
            Expression(binding.Call);
            owner.Op(TestHeap, BeamWire.UnsignedTag, ConsHeapWords);
            owner.Operand(BeamWire.UnsignedTag, 1);
            owner.EmitTuplePart(0, index, 0);
            owner.Op(PutList, XRegisterTag, 0);
            owner.LiteralOperand(Nil.Value);
            owner.Operand(XRegisterTag, 0);

            return true;
        }

        private void Discard(Expr expression, int? guardFailure)
        {
            switch (expression)
            {
                case Expr.If conditional when guardFailure is null && TryEmitDiscardedLiteralConditional(conditional):
                    return;
                case Expr.Receive receive when guardFailure is null && !owner.ModuleOptimizationDisabled:
                    EmitReceive(receive, discardResult: true);

                    return;
                case Expr.Literal:
                    return;
                case Expr.Variable variable when variables.ContainsKey(variable.Name) || deferredPairMembers.ContainsKey(variable.Name):
                    return;
                case Expr.Tuple or Expr.List:
                    BeamSourceLocation? previous = null;
                    DiscardConstructor(expression, ref previous);

                    return;
                case Expr.Match match:
                    Match(match, guardFailure, returnValue: false);

                    return;
            }

            if (!IsDiscardedListTail(expression))
            {
                Expression(expression, guardFailure);
            }

            void DiscardConstructor(Expr item, ref BeamSourceLocation? previous)
            {
                switch (item)
                {
                    case Expr.Tuple tuple:
                        foreach (Expr member in tuple.Items)
                        {
                            DiscardConstructor(member, ref previous);
                        }
                        break;
                    case Expr.List list:
                        foreach (Expr member in list.Items)
                        {
                            DiscardConstructor(member, ref previous);
                        }
                        if (list.Tail is { } tail)
                        {
                            DiscardConstructor(tail, ref previous);
                        }
                        break;
                    case Expr.Literal:
                    case Expr.Variable variable when variables.ContainsKey(variable.Name) || deferredPairMembers.ContainsKey(variable.Name):
                        break;
                    case Expr.Call { Module: not null and not ErlangModuleNames.Module, DynamicRemote: false } call
                        when guardFailure is null && call.Arguments.All(IsPreparedOperand):
                        // These calls execute in sequence with no control-flow join between them.
                        Expression(call, previousDiscardedCall: previous);
                        previous = CallLocation(call, location);
                        break;
                    default:
                        Discard(item, guardFailure);
                        previous = null;
                        break;
                }
            }
        }

        private (Expr.Call Call, string Module)? ReadEntryCaseExternalTail(Expr body)
        {
            if (body is not Expr.Call { DynamicRemote: false } source)
            {
                return null;
            }

            Expr.Call call = owner.ResolveImportedCall(source, entries);
            int arity = call.Arguments.Count;
            if (call.Module is null && entries.ContainsKey((call.Function, arity)))
            {
                return null;
            }

            string? module = call.Module ?? owner.ResolveExternalModule(call.Function, arity);

            return module is not null
                && (module != ErlangModuleNames.Module || call.Function == AutoImportNames.Apply && arity is 2 or 3)
                && call.Arguments.All(argument => argument is Expr.Variable { }
                    || AttributeLiteral.TryNormalizeConstant(argument, out _))
                ? (call, module) : null;
        }

        private Expr.Case? FoldEntryCaseFallback(Expr.Case decision, IReadOnlyList<Pattern> parameters)
        {
            if (decision.Clauses is not [
                { Guard: null, Patterns: [Pattern.Tuple { Items: [Pattern.Literal { Value: Atom }, Pattern.Literal { } or Pattern.Variable { }] }] } first,
                {
                    Guard: null, Patterns: [Pattern.Tuple { Items: [Pattern.Literal { Value: Atom }, Pattern.Variable { Name: VariableScopeNames.Wildcard }] }],
                    Body: Expr.Call { Module: null, DynamicRemote: false } skipped
                },
                { Guard: null, Patterns: [Pattern.Variable fallback], Body: Expr.Call { Module: null, DynamicRemote: false } target } last]
                || fallback.Name != VariableScopeNames.Wildcard && parameters.OfType<Pattern.Variable>()
                    .Any(parameter => parameter.Name == fallback.Name)
                || skipped.Function != target.Function || skipped.Arguments.Count != target.Arguments.Count
                || !entries.ContainsKey((target.Function, target.Arguments.Count))
                || !skipped.Arguments.Zip(target.Arguments).All(pair => SameOperand(pair.First, pair.Second)))
            {
                return null;
            }

            return decision with { Clauses = [first, last with { Patterns = [new Pattern.Variable(VariableScopeNames.Wildcard)] }] };

            bool SameOperand(Expr left, Expr right) => left is Expr.Variable variable
                ? right is Expr.Variable other && variable.Name == other.Name && variable.Name != fallback.Name
                : AttributeLiteral.TryNormalizeConstant(left, out Term literal)
                    && AttributeLiteral.TryNormalizeConstant(right, out Term otherLiteral) && literal.Equals(otherLiteral);
        }

        private bool EmitCase(
            Expr.Case decision,
            int? guardFailure,
            (int First, int Second)? destinations = null,
            bool inputPrepared = false,
            bool returnResult = false,
            IReadOnlyList<string>? exports = null,
            bool reuseBranchSlots = false,
            Expr[]? branchContinuation = null,
            bool tailFallback = false,
            List<(int Label, BeamSourceLocation? Location)>? deferredBooleanFailures = null,
            (int True, int False)? reservedBooleanLabels = null,
            bool terminalCase = false,
            bool preparedProperList = false,
            bool returningResult = false,
            List<(int Position, int? Source)>? ownedResult = null,
            (int Pair, int Payload)? closedStringPair = null
        )
        {
            bool sourceTerminalSelector = parentFunction?.Clauses.Any(clause =>
                ReferenceEquals(
                    (clause.Body is Expr.Sequence sequence ? sequence.Items[^1] : clause.Body),
                    decision
                )) == true;
            if (guardFailure is null)
            {
                decision = RewriteExhaustiveLocalCase(decision, inputPrepared);
            }

            if (!inputPrepared && guardFailure is null && destinations is null && exports is null
                && !returnResult && !returningResult && !terminalCase && !tailFallback
                && ownedResult is null && TryEmitNilShortcutCase(decision))
            {
                return false;
            }

            if (!inputPrepared && guardFailure is null
                && TryEmitPreparedTupleCase(
                    decision,
                    destinations: destinations,
                    returnResult: returnResult,
                    exports: exports,
                    reuseSelectorSlots: reuseBranchSlots,
                    reuseBranchSlots: reuseBranchSlots,
                    branchContinuation: branchContinuation,
                    ownedResult: ownedResult
                ))
            {
                return false;
            }

            if (exports is null && !inputPrepared && destinations is null && guardFailure is null && TryEmitSingletonUnwrap(decision))
            {
                RecordOwnedCaseResult(ownedResult);

                return false;
            }

            if (guardFailure is null)
            {
                decision = FoldClosedCasePatterns(decision);
            }

            var incomingRecords = checkedRecordBindings;
            int? savedInput = null;
            string? selectorBinding = null;
            if (!inputPrepared)
            {
                if (decision.Value is Expr.Variable variable && variables.TryGetValue(variable.Name, out int slot))
                {
                    savedInput = slot;
                    selectorBinding = variable.Name;
                }
                else
                {
                    Expression(decision.Value, guardFailure);
                    if (guardFailure is null)
                    {
                        RememberRecordAccesses(decision.Value);
                    }
                }
            }
            if (savedInput is null && exports is null && destinations is null && guardFailure is null
                && ownedResult is null && !returnResult && !tailFallback
                && TryEmitMatchedSingletonCase(decision))
            {
                checkedRecordBindings = incomingRecords;

                return false;
            }

            if (exports is null && destinations is null && guardFailure is null
                && TryCaseSelection(
                    decision,
                    savedInput,
                    returnResult,
                    reuseBranchSlots,
                    branchContinuation,
                    deferredBooleanFailures,
                    reservedBooleanLabels,
                    preparedInput: inputPrepared,
                    ownedResult: ownedResult
                ))
            {
                checkedRecordBindings = incomingRecords;

                return false;
            }
            bool testInX0 = savedInput is null && guardFailure is null
                && decision.Clauses is [
                {
                    Guard: null, Patterns: [Pattern.Literal { }
                        or Pattern.Tuple { Items: [Pattern.Literal { Value: Atom }, Pattern.Literal { } or Pattern.Variable { }] }]
                },
                { Guard: null, Patterns: [Pattern.Variable { Name: VariableScopeNames.Wildcard }] }
                ];
            bool registerSelector = !testInX0 && savedInput is null && guardFailure is null
                && destinations is null && exports is null && owner.receiveScratchRegisters is null;
            bool terminalResult = returningResult || returnResult || terminalCase;
            bool mixedTypeSelection = (terminalResult || sourceTerminalSelector) && branchContinuation is null && !tailFallback
                && registerSelector && owner.SsaTypeInferenceEnabled && !owner.ModuleOptimizationDisabled
                && decision.Value is Expr.Call { Module: not ErlangModuleNames.Module, DynamicRemote: false } selectorCall
                && TryResolveOrdinaryCallTarget(selectorCall, out string? selectorModule)
                && selectorModule != ErlangModuleNames.Module;
            // Only the function's terminal selector has a measured cold layout.
            var mixedClauses = mixedTypeSelection && sourceTerminalSelector
                ? OrderMixedTupleAtomClauses(decision.Clauses)
                : null;
            bool checkedRecordListPair = !inputPrepared && savedInput is null && guardFailure is null
                && destinations.HasValue && owner.receiveScratchRegisters is null && CanUseCheckedRecordListPairSelector(decision);
            bool registerPatterns = checkedRecordListPair || registerSelector
                && (mixedClauses is not null || decision.Clauses.All(CanTestCasePatternInX0));
            bool coveredTaggedPair = registerSelector && !registerPatterns && branchContinuation is null
                && ownedResult is null && !tailFallback && HasCoveredTaggedCallPair(decision);
            registerPatterns |= coveredTaggedPair;
            int? input = testInX0 || registerPatterns ? null : savedInput ?? Save();
            bool terminal = EmitCaseClauses(
                mixedClauses ?? decision.Clauses,
                input,
                guardFailure,
                destinations,
                returnResult,
                exports: exports,
                reuseBranchSlots: reuseBranchSlots,
                branchContinuation: branchContinuation,
                tailFallback: tailFallback,
                registerPatterns: registerPatterns,
                terminalCase: terminalCase,
                selectorBinding: selectorBinding,
                caseFailureLocation: CaseSourceLocation(decision),
                properListSelector: preparedProperList
                    || !inputPrepared && guardFailure is null
                        && (IsProperListSelector(decision.Value) || savedInput.HasValue && HasProperListCaseBinding(decision)),
                returningResult: terminalResult,
                mixedTypeSelection: mixedTypeSelection && registerPatterns,
                mixedTuplePartition: mixedClauses is not null,
                savedCallSelector: savedInput is null && input.HasValue
                    && decision.Value is Expr.Call { Module: not null, DynamicRemote: false },
                ownedResult: ownedResult,
                sourceDecision: decision,
                coveredTaggedPair: coveredTaggedPair,
                closedStringPair: closedStringPair
            );
            checkedRecordBindings = incomingRecords;

            return terminal;
        }

        private bool CanTestCasePatternInX0(Clause clause) =>
            clause.Patterns is [var pattern]
            && (pattern is Erlang.Pattern.Variable or Erlang.Pattern.Literal
                || pattern is (Erlang.Pattern.Tuple or AliasPattern)
                    && EntryShape(pattern) is Erlang.Pattern.Tuple tuple && CanTestTupleInX0(tuple))
            && (clause.Guard is null
                || CanTestCaseGuardInX0(clause.Guard)
                    && LocalFunctionEntries.Walk(clause.Guard).OfType<Expr.Variable>()
                        .All(variable => !deferredPairMembers.ContainsKey(variable.Name)));

        private bool CanTestCaseGuardInX0(Expr guard) => guard switch
        {
            Expr.Literal { Value: Atom { Name: "true" } } => true,
            Expr.GuardAlternatives alternatives => alternatives.Items.All(CanTestCaseGuardInX0),
            Expr.Binary { Operator: ErlangOperators.AndAlso } conjunction =>
                CanTestCaseGuardInX0(conjunction.Left) && CanTestCaseGuardInX0(conjunction.Right),
            Expr.Binary { Operator: ErlangOperators.OrElse } disjunction =>
                IsTotalTypeGuard(disjunction.Left) && CanTestCaseGuardInX0(disjunction.Right),
            Expr.Binary comparison when GuardComparisonOpcode(comparison) != 0 =>
                comparison.Left is Expr.Variable or Expr.Literal && comparison.Right is Expr.Variable or Expr.Literal
                || comparison.Operator is ErlangOperators.NumericEqual or ErlangOperators.ExactEqual
                    && (comparison.Left is Expr.Variable && IsNilExpression(comparison.Right)
                        || comparison.Right is Expr.Variable && IsNilExpression(comparison.Left)),
            _ => IsTotalTypeGuard(guard)
        };

        private static bool CanTestTupleInX0(Pattern.Tuple tuple) =>
            tuple.Items.All(item => item is Erlang.Pattern.Variable or Erlang.Pattern.Any or Erlang.Pattern.Literal
                || item is Pattern.Tuple nested && CanTestTupleInX0(nested));

        private bool EmitReturnExpression(
            Expr body,
            bool reuseCallSlots = false,
            bool terminalCase = false,
            bool returningResult = false
        )
        {
            var incomingRecords = checkedRecordBindings;
            if (reuseCallSlots && body is Expr.Sequence sequence)
            {
                if (TryEmitCheckedSelectorProjection(sequence))
                {
                    checkedRecordBindings = incomingRecords;

                    return false;
                }

                if ((terminalCase || returningResult) && TryEmitRegisterSelectorContinuation(sequence))
                {
                    checkedRecordBindings = incomingRecords;

                    return true;
                }

                body = ReadReturnSequence(sequence);
            }

            if ((terminalCase || returningResult) && TryEmitOrderedBranchCons(body))
            {
                checkedRecordBindings = incomingRecords;

                return false;
            }

            if (body is Expr.Case decision)
            {
                if (reuseCallSlots)
                {
                    bool terminal = EmitCase(
                        decision,
                        null,
                        reuseBranchSlots: true,
                        terminalCase: terminalCase,
                        returningResult: returningResult
                    );

                    checkedRecordBindings = incomingRecords;

                    return terminal;
                }
                if (TryEmitPreparedTupleCase(decision, reuseSelectorSlots: true))
                {
                    checkedRecordBindings = incomingRecords;

                    return false;
                }
            }

            if (reuseCallSlots && body is Expr.If conditional)
            {
                Conditional(conditional, branchContinuation: []);

                checkedRecordBindings = incomingRecords;

                return false;
            }

            Expression(body);
            checkedRecordBindings = incomingRecords;

            return false;
        }

        private Expr ReadReturnSequence(Expr.Sequence sequence)
        {
            if (sequence.Items is [.., Expr.Match
                {
                    Pattern: Pattern.Variable { Name: not VariableScopeNames.Wildcard } result,
                    Value: Expr.List list
                }, Expr.Tuple tuple] && HasLinearReads(list)
                && SubstituteTerminalList(tuple, result.Name, list) is { } forwarded)
            {
                DiscardSequencePrefix(
                    sequence.Items,
                    null,
                    reuseCallSlots: true,
                    rememberRecords: true,
                    trailingItems: 2
                );
                // Earlier matches can turn a source variable into a value check.
                if (!variables.ContainsKey(result.Name) && !deferredPairMembers.ContainsKey(result.Name))
                {
                    return forwarded;
                }

                DiscardSequenceItem(
                    sequence.Items,
                    sequence.Items.Count - 2,
                    null,
                    reuseCallSlots: true
                );
                RememberRecordAccesses(sequence.Items[^2]);

                return tuple;
            }

            DiscardSequencePrefix(
                sequence.Items,
                null,
                reuseCallSlots: true,
                rememberRecords: true
            );

            return sequence.Items[^1];
        }

        private static Expr.Tuple? SubstituteTerminalList(Expr.Tuple tuple, string result, Expr.List list)
        {
            // The other members are reads or constants, so moving the list here preserves its evaluation order.
            if (tuple.Items.Count == 0 || !tuple.Items.SkipLast(1).All(item => item is Expr.Variable variable
                    ? variable.Name != result : AttributeLiteral.TryNormalizeConstant(item, out _)))
            {
                return null;
            }

            Expr? last = tuple.Items[^1] switch
            {
                Expr.Variable variable when variable.Name == result => list,
                Expr.Tuple nested => SubstituteTerminalList(nested, result, list),
                _ => null
            };

            return last is null ? null : tuple with { Items = [.. tuple.Items.SkipLast(1), last] };
        }

        private bool TryEmitPreparedTupleCase(
            Expr.Case decision,
            string? x0Binding = null,
            (int First, int Second)? destinations = null,
            bool returnResult = false,
            IReadOnlyList<string>? exports = null,
            bool reuseSelectorSlots = false,
            bool reuseBranchSlots = false,
            Expr[]? branchContinuation = null,
            List<(int Position, int? Source)>? ownedResult = null
        )
        {
            if (decision.Value is not Expr.Tuple tuple
                || !tuple.Items.All(item => item is Expr.Variable variable
                    && (variable.Name == x0Binding || variables.ContainsKey(variable.Name)))
                || !decision.Clauses.All(clause => clause.Patterns is
                    [Pattern.Variable { Name: VariableScopeNames.Wildcard } or Pattern.Any { }]
                    || clause.Patterns is [Pattern.Tuple pattern] && pattern.Items.Count == tuple.Items.Count
                    && pattern.Items.All(item => item is Pattern.Variable { } or Pattern.Any { } or Pattern.Literal { })))
            {
                return false;
            }

            int?[] slots = tuple.Items.Cast<Expr.Variable>()
                .Select(variable => variable.Name == x0Binding ? (int?)null : variables[variable.Name]).ToArray();
            (int? Slot, Term? Constant)[]? failureOperands = null;
            if (x0Binding is not null)
            {
                var branches = decision with { Value = new Expr.Literal(Nil.Value) };
                if (ReadUsedEntryParameters(new Clause([new Pattern.Variable(x0Binding)], null, branches)) is not { Count: 0 }
                    || decision.Clauses.Any(clause => clause.Guard is not null
                        || clause.Patterns[0] is Pattern.Tuple pattern && pattern.Items.Where((_, index) => slots[index] is null)
                            .Any(item => item is Pattern.Variable { Name: not VariableScopeNames.Wildcard } variable
                                && !variables.ContainsKey(variable.Name)))
                    || !TryReadBoundTupleOperands(
                        tuple,
                        x0Binding,
                        variables,
                        out failureOperands
                    ))
                {
                    return false;
                }
            }

            EmitCaseClauses(
                decision.Clauses,
                input: 0,
                destinations: destinations,
                returnResult: returnResult,
                exports: exports,
                tupleInput: (tuple, slots, failureOperands, reuseSelectorSlots || returnResult),
                reuseBranchSlots: reuseBranchSlots || returnResult,
                branchContinuation: branchContinuation,
                caseFailureLocation: CaseSourceLocation(decision),
                ownedResult: ownedResult
            );

            return true;
        }

        private bool EmitCaseClauses(
            IReadOnlyList<Clause> clauses,
            int? input,
            int? guardFailure = null,
            (int First, int Second)? destinations = null,
            bool returnResult = false,
            string? failureReason = null,
            IReadOnlyList<string>? exports = null,
            (Expr.Tuple Value, int?[] Slots, (int? Slot, Term? Constant)[]? FailureOperands, bool ReuseSlots)? tupleInput = null,
            bool reuseBranchSlots = false,
            Expr[]? branchContinuation = null,
            bool tailFallback = false,
            bool registerPatterns = false,
            bool terminalCase = false,
            string? selectorBinding = null,
            BeamSourceLocation? caseFailureLocation = null,
            bool properListSelector = false,
            bool returningResult = false,
            bool mixedTypeSelection = false,
            bool mixedTuplePartition = false,
            bool savedCallSelector = false,
            List<(int Position, int? Source)>? ownedResult = null,
            Expr.Case? sourceDecision = null,
            PositionedCaseInput? positionedInput = null,
            bool coveredTaggedPair = false,
            (int Pair, int Payload)? closedStringPair = null
        )
        {
            int? firstAlternative = linearBindings && clauses is [
            { Guard: null, Patterns: [Pattern.Literal { }] },
            { Guard: null, Patterns: [Pattern.Variable { Name: VariableScopeNames.Wildcard }] }
            ] ? Label() : null;
            var externalTail = tailFallback ? ReadEntryCaseExternalTail(clauses[0].Body) : null;
            bool tailBoolean = tailFallback && clauses[0].Body is Expr.Case booleanCase && IsTailBooleanCase(booleanCase);
            int end = externalTail is null && !tailBoolean ? Label() : 0;
            List<(int Label, BeamSourceLocation? Location)>? booleanFailures = tailBoolean ? [] : null;
            (int True, int False)? booleanLabels = tailBoolean ? (Label(), Label()) : null;
            var original = new Dictionary<string, int>(variables, StringComparer.Ordinal);
            var originalRecordBindings = checkedRecordBindings;
            var joined = ReserveBranchExports(exports);
            int? taggedPayload = coveredTaggedPair ? Slot() : null;
            bool ownsTaggedGuard = taggedPayload.HasValue && sourceDecision?.Value is Expr.Call
            { Module: not null, DynamicRemote: false } selectorCall
                && (selectorCall.Module != ErlangModuleNames.Module
                    || selectorCall.Function == ErlangModuleNames.MapGet && owner.ResolvesErlangBif(selectorCall));
            var sharedMap = input is int mapSource && selectorBinding is not null
                && sourceDecision is not null && guardFailure is null
                && tupleInput is null && positionedInput is null && destinations is null
                && joined.Length == 0 && ownedResult is null && !tailFallback
                ? EmitSharedLiteralMapCase(clauses, mapSource)
                : null;

            int caseBase = nextSlot;
            int caseLimit = caseBase;
            if (positionedInput is { } positioned)
            {
                int failure = Label();
                var targets = positioned.Arms.Select(arm => (Arm: arm, Label: Label())).ToArray();
                EmitPositionedPaddingSkip(
                    positioned.Cursor,
                    positioned.Position,
                    positioned.Padding,
                    failure
                );
                EmitPositionedCaseDiscriminator(
                    targets,
                    0,
                    positioned.Cursor,
                    failure
                );
                foreach (var (arm, entry) in targets)
                {
                    Mark(entry);
                    variables = new(original, StringComparer.Ordinal);
                    checkedRecordBindings = new(originalRecordBindings, StringComparer.Ordinal);
                    nextSlot = caseBase;
                    EmitSequentialBitPatternFromContext(arm.Remainder, positioned.Cursor, failure);
                    Guard(arm.Clause.Guard, failure);
                    if (!EmitBranchResult(arm.Clause.Body))
                    {
                        JumpTo(end);
                    }

                    caseLimit = Math.Max(caseLimit, nextSlot);
                }

                Mark(failure);
                RestorePositionedBinarySuffix(positioned.Cursor, positioned.Position);
                EmitCaseEnd(caseFailureLocation);
                Mark(end);
                variables = original;
                checkedRecordBindings = originalRecordBindings;
                nextSlot = caseLimit;

                return false;
            }

            if (sourceDecision is not null && guardFailure is null && failureReason is null
                && destinations is null && tupleInput is null && !tailFallback && joined.Length == 0
                && branchContinuation is null && ownedResult is null && owner.receiveScratchRegisters is null
                && owner.SsaTypeInferenceEnabled && !owner.ModuleOptimizationDisabled
                && ReadClosedStringCase(clauses) is { } stringArms)
            {
                var entries = new int[stringArms.Length];
                for (int index = entries.Length - 1; index >= 0; index--)
                {
                    entries[index] = Label();
                }

                int fallback = Label();
                EmitClosedStringCaseSelector(
                    stringArms,
                    entries,
                    fallback,
                    input,
                    closedStringPair
                );
                int tailRegister = input.HasValue || closedStringPair.HasValue ? 0 : 2;
                for (int index = entries.Length - 1; index >= 0; index--)
                {
                    Mark(entries[index]);
                    owner.Op(ExactEqualTest, LabelTag, fallback);
                    owner.Operand(XRegisterTag, tailRegister);
                    owner.LiteralOperand(stringArms[index].Tail);

                    variables = new(original, StringComparer.Ordinal);
                    checkedRecordBindings = new(originalRecordBindings, StringComparer.Ordinal);
                    nextSlot = caseBase;
                    Clause branch = stringArms[index].Clause;
                    Guard(branch.Guard, fallback);
                    Expr arm = branch.Body;
                    bool emittedTail = closedStringPair.HasValue && returningResult
                        && TryEmitTaggedTokenResultTail(arm, closedStringPair);
                    if (!emittedTail && !EmitBranchResult(arm))
                    {
                        JumpTo(end);
                    }

                    caseLimit = Math.Max(caseLimit, nextSlot);
                }

                Mark(fallback);
                variables = new(original, StringComparer.Ordinal);
                checkedRecordBindings = new(originalRecordBindings, StringComparer.Ordinal);
                nextSlot = caseBase;
                EmitBranchResult(clauses[^1].Body);
                caseLimit = Math.Max(caseLimit, nextSlot);

                Mark(end);
                variables = original;
                checkedRecordBindings = originalRecordBindings;
                nextSlot = caseLimit;
                if (returnResult)
                {
                    owner.EmitFrameReturn(frameSize);
                }

                return false;
            }


            bool exhausted = true;
            int groupedClauses = 0;
            int arityFallback = 0;
            var arityEntries = new Dictionary<int, (int Label, (Atom Tag, int Label)[] Tags)>();
            var tagEntries = new Dictionary<int, int>();
            var groupEnds = new HashSet<int>();
            bool savedTupleSelector = input.HasValue && tupleInput is null && guardFailure is null
                && owner.receiveScratchRegisters is null;
            int literalBranch = 0;
            int mixedFailure = 0;
            bool closedNonTupleArm = false;
            if (mixedTypeSelection && clauses.Count == 2)
            {
                var atom = clauses.FirstOrDefault(clause => clause is
                { Guard: null, Patterns: [Pattern.Literal { Value: Atom matched }] }
                    && SkipDiscardedRegisterCaseLiterals(clause.Body) is Expr.Literal { Value: Atom returned }
                    && matched.Equals(returned));
                var tuple = ReferenceEquals(atom, clauses[0]) ? clauses[1] : clauses[0];
                if (atom is not null && tuple is
                    {
                        Guard: null,
                        Patterns: [Pattern.Tuple { Items: [Pattern.Literal { Value: Atom }, Pattern.Variable payload] }]
                    }
                    && !variables.ContainsKey(payload.Name) && !deferredPairMembers.ContainsKey(payload.Name)
                    && (payload.Name == VariableScopeNames.Wildcard
                        || ReadUsedEntryParameters(new Clause([payload], null, tuple.Body)) is { Count: 0 }))
                {
                    // Tuple and atom have disjoint domains. A tag or arity failure cannot reach the atom arm.
                    clauses = [tuple, atom];
                    literalBranch = Label();
                    mixedFailure = Label();
                    owner.Op(IsTuple, LabelTag, literalBranch);
                    owner.Operand(XRegisterTag, 0);
                }
            }

            if (mixedFailure == 0 && (registerPatterns || savedTupleSelector) && !tailFallback)
            {
                var groups = clauses.TakeWhile(clause => EntryShape(clause.Patterns[0]) is Pattern.Tuple)
                    .GroupBy(clause => ((Pattern.Tuple)EntryShape(clause.Patterns[0])).Items.Count)
                    .OrderByDescending(group => group.Key).ToArray();
                if (groups.Length > 1 || (groups.Length == 1 && groups[0].Count() > 1
                    && (groups[0].Any(clause => !HasCaseTupleTag(clause)) || groups[0].Select(TupleTag).Distinct().Skip(1).Any())))
                {
                    var dispatch = new List<(int Arity, int Label)>();
                    var orderedClauses = new List<Clause>();
                    foreach (var group in groups)
                    {
                        int label = groups.Length == 1 ? 0 : Label();
                        dispatch.Add((group.Key, label));
                        int arityStart = orderedClauses.Count;
                        if (group.Any(clause => !HasCaseTupleTag(clause)))
                        {
                            orderedClauses.AddRange(group);
                            groupEnds.Add(orderedClauses.Count - 1);
                            arityEntries.Add(arityStart, (label, []));
                            continue;
                        }

                        var tags = group.GroupBy(TupleTag)
                            .OrderBy(tag => tag.Key, Comparer<Atom>.Create((left, right) => TermOrder.Compare(left, right, exact: true)))
                            .ToArray();
                        var table = new (Atom Tag, int Label)[tags.Length > 1 ? tags.Length : 0];
                        for (int tagIndex = tags.Length - 1; tagIndex >= 0; tagIndex--)
                        {
                            if (table.Length != 0)
                            {
                                int tagLabel = Label();
                                table[tagIndex] = (tags[tagIndex].Key, tagLabel);
                                tagEntries.Add(orderedClauses.Count, tagLabel);
                            }

                            orderedClauses.AddRange(tags[tagIndex]);
                            groupEnds.Add(orderedClauses.Count - 1);
                        }

                        arityEntries.Add(arityStart, (label, table));
                    }

                    groupedClauses = orderedClauses.Count;
                    arityFallback = Label();
                    int selectorTag = input.HasValue ? YRegisterTag : XRegisterTag;
                    if (dispatch.Count == 1)
                    {
                        EmitTupleShapeTest(
                            selectorTag,
                            input ?? 0,
                            dispatch[0].Arity,
                            arityFallback
                        );
                    }
                    else
                    {
                        dispatch.Reverse();
                        if (mixedTuplePartition)
                        {
                            literalBranch = Label();
                            closedNonTupleArm = sourceDecision?.Value is Expr.Call selector
                                && clauses[groupedClauses].Patterns is [Pattern.Literal { Value: Atom alternative }]
                                && HasClosedLocalAtomTupleResult(selector, alternative);
                        }

                        owner.EmitTupleArityDispatch(
                            arityFallback,
                            dispatch,
                            input ?? 0,
                            selectorTag,
                            typeFailure: mixedTuplePartition ? literalBranch : null,
                            selectorType: closedNonTupleArm ? LocalAtomOrTupleType : 0
                        );
                    }

                    clauses = [.. orderedClauses, .. clauses.Skip(groupedClauses)];
                }
            }

            int literalIndex = mixedTuplePartition ? groupedClauses : 1;
            int arityFallbackIndex = groupedClauses + (mixedTuplePartition ? 1 : 0);
            Dictionary<int, int>? localTupleTagTypes = null;
            bool tagKnown = false;
            List<int>? payloadFailures = null;
            int payloadReturn = 0;
            int sharedPayloadArm = -1;
            int sharedPayloadSlot = -1;
            string? sharedPayloadName = null;
            for (int clauseIndex = 0; clauseIndex < clauses.Count; clauseIndex++)
            {
                if (literalBranch != 0 && clauseIndex == literalIndex)
                {
                    Mark(literalBranch);
                    tagKnown = false;
                }

                if (arityEntries.TryGetValue(clauseIndex, out var arityEntry))
                {
                    if (arityEntry.Label != 0)
                    {
                        Mark(arityEntry.Label);
                    }

                    tagKnown = arityEntry.Tags.Length != 0;
                    if (tagKnown)
                    {
                        EmitRegisterCaseTagSelection(
                            arityEntry.Tags,
                            arityFallback,
                            savedSelector: input,
                            savedPayload: taggedPayload,
                            tagType: LocalTagType(((Pattern.Tuple)EntryShape(clauses[clauseIndex].Patterns[0])).Items.Count)
                        );
                    }
                }

                if (tagEntries.TryGetValue(clauseIndex, out int tagEntry))
                {
                    Mark(tagEntry);
                }

                if (clauseIndex == arityFallbackIndex && arityFallback != 0)
                {
                    Mark(arityFallback);
                    tagKnown = false;
                }

                variables = new(original, StringComparer.Ordinal);
                checkedRecordBindings = new(originalRecordBindings, StringComparer.Ordinal);
                nextSlot = caseBase;
                Clause clause = OmitUnusedCaseBindings(clauses[clauseIndex], exports, branchContinuation);
                // A tag group already has a common arity and tag proof.
                // Group the next disjoint column only if all keys are unique,
                // no guards or bindings survive, and every body is terminal.
                if (tagKnown && tagEntries.ContainsKey(clauseIndex) && registerPatterns && input is null
                    && guardFailure is null && destinations is null && tupleInput is null
                    && branchContinuation is null && joined.Length == 0 && ownedResult is null
                    && owner.receiveScratchRegisters is null && recursiveClosure is null
                    && !tailFallback && taggedPayload is null && mixedFailure == 0
                    && owner.SsaTypeInferenceEnabled && !owner.ModuleOptimizationDisabled
                    && (returningResult || terminalCase || returnResult) && sourceDecision?.Value is Expr.Call)
                {
                    int last = clauseIndex;
                    while (last < groupedClauses && !groupEnds.Contains(last))
                    {
                        last++;
                    }

                    if (last < groupedClauses && arityFallbackIndex == clauses.Count
                        && TryEmitRecordPayloadColumn(
                            clauses,
                            clauseIndex,
                            last,
                            arityFallback,
                            ref payloadReturn,
                            out int nestedFailure
                        ))
                    {
                        (payloadFailures ??= []).Add(nestedFailure);
                        clauseIndex = last;
                        continue;
                    }

                    if (last < groupedClauses && last > clauseIndex
                        && TryEmitDisjointPayloadColumn(
                            clauses,
                            clauseIndex,
                            last,
                            arityFallback
                        ))
                    {
                        clauseIndex = last;
                        caseLimit = Math.Max(caseLimit, nextSlot);
                        continue;
                    }
                }

                var taggedGuard = ownsTaggedGuard ? ReadCoveredTaggedPairGuard(clause.Guard) : null;
                if (tupleInput is { } prepared && clause.Patterns[0] is Pattern.Tuple tuple)
                {
                    bool unconditional = clause.Guard is null && IsUnconditionalTuple(tuple);
                    int nextTupleClause = unconditional ? 0 : Label();
                    var indices = Enumerable.Range(0, prepared.Slots.Length)
                        .OrderBy(index => prepared.Slots[index] is null && tuple.Items[index] is Pattern.Literal { } ? 0 : 1);
                    foreach (int index in indices)
                    {
                        if (prepared.Slots[index] is int slot)
                        {
                            Pattern(tuple.Items[index], slot, nextTupleClause);
                        }
                        else if (tuple.Items[index] is Pattern.Literal literal)
                        {
                            owner.Op(ExactEqualTest, LabelTag, nextTupleClause);
                            owner.Operand(XRegisterTag, 0);
                            owner.LiteralOperand(literal.Value);
                        }
                        else if (tuple.Items[index] is Pattern.Variable { Name: not VariableScopeNames.Wildcard } bound)
                        {
                            owner.Op(ExactEqualTest, LabelTag, nextTupleClause);
                            owner.Operand(XRegisterTag, 0);
                            owner.Operand(YRegisterTag, variables[bound.Name]);
                        }
                    }

                    Guard(clause.Guard, nextTupleClause);
                    EmitBranchResult(clause.Body);
                    caseLimit = Math.Max(caseLimit, nextSlot);
                    if (unconditional)
                    {
                        exhausted = false;
                        break;
                    }

                    JumpTo(end);
                    Mark(nextTupleClause);
                    continue;
                }

                if (clause.Guard is null or Expr.Literal { Value: Atom { Name: "true" } }
                    && clause.Patterns[0] is Pattern.Variable variable
                    && (variable.Name == VariableScopeNames.Wildcard || !variables.ContainsKey(variable.Name)))
                {
                    if (registerPatterns && !tailFallback && destinations is null && joined.Length == 0 && branchContinuation is null
                        && clause.Body is Expr.Variable returnedSelector && returnedSelector.Name == variable.Name)
                    {
                        exhausted = false;
                        break;
                    }

                    if (registerPatterns && input is null && !tailFallback && returningResult
                        && guardFailure is null && destinations is null && joined.Length == 0
                        && branchContinuation is null && ownedResult is null
                        && sourceDecision?.Value is Expr.Catch
                        && TryEmitRetainedSelectorThrow(clause, variable.Name))
                    {
                        exhausted = false;
                        break;
                    }

                    if (input is int boundInput)
                    {
                        Pattern(variable, boundInput, 0);
                    }
                    else if (registerPatterns)
                    {
                        Pattern(
                            variable,
                            0,
                            0,
                            valueTag: XRegisterTag
                        );
                    }

                    if (!tailFallback || !TailLocal(clause.Body, caseTail: true))
                    {
                        EmitBranchResult(clause.Body);
                    }
                    caseLimit = Math.Max(caseLimit, nextSlot);
                    exhausted = false;
                    break;
                }

                bool arityKnown = clauseIndex < groupedClauses;
                bool lastInGroup = mixedFailure != 0 || groupEnds.Contains(clauseIndex)
                    || mixedTuplePartition && clauseIndex == literalIndex;
                int next = mixedFailure != 0 ? mixedFailure : lastInGroup ? arityFallback
                    : sharedMap is { } shared && clauseIndex == clauses.Count - 1 ? shared.Failure
                    : firstAlternative ?? Label();
                firstAlternative = null;
                if (input is int positionedSource && guardFailure is null && !lastInGroup
                    && !tailFallback && exports is null && branchContinuation is null && ownedResult is null
                    && TryEmitPositionedCaseOwner(
                        sourceDecision,
                        clause,
                        positionedSource,
                        next,
                        out Expr positionedBody
                    ))
                {
                    if (!EmitBranchResult(positionedBody))
                    {
                        JumpTo(end);
                    }

                    caseLimit = Math.Max(caseLimit, nextSlot);
                    Mark(next);
                    continue;
                }

                bool tailCall = branchContinuation is null && (terminalCase || returnResult) && clause.Body is Expr.Call;
                bool ownsPayload = sharedPayloadArm == clauseIndex;
                var sharedPayload = !taggedPayload.HasValue && !ownsPayload
                    && arityKnown && tagKnown && registerPatterns && input is null
                    && !lastInGroup && destinations is null && joined.Length == 0 && branchContinuation is null
                    && !tailFallback && owner.SsaTypeInferenceEnabled && !owner.ModuleOptimizationDisabled
                    ? ReadSharedCasePayload(clause, clauses[clauseIndex + 1])
                    : null;
                bool savedRegisterArm = savedTupleSelector && destinations is null && joined.Length == 0;
                bool projectedChoice = input is null && guardFailure is null && tupleInput is null && destinations is null
                    && joined.Length == 0 && branchContinuation is null && owner.receiveScratchRegisters is null
                    && clause.Body is Expr.Case { Value: Expr.Variable };
                if (!taggedPayload.HasValue && !ownsPayload && sharedPayload is null && mixedFailure == 0
                    && (savedRegisterArm || projectedChoice || registerPatterns && branchContinuation is null) && !tailFallback
                    && TryEmitRegisterTupleCaseArm(
                        clauses[clauseIndex],
                        next,
                        tailCall,
                        arityKnown,
                        tagKnown,
                        out bool emittedProvenThrow,
                        savedSelector: input,
                        returningCaughtResult: returningResult && sourceDecision?.Value is Expr.Catch,
                        tagType: arityKnown && !tagKnown && EntryShape(clause.Patterns[0]) is Pattern.Tuple typed
                            && HasTupleTag(typed, out _) ? LocalTagType(typed.Items.Count) : 0
                    ))
                {
                    if (savedRegisterArm)
                    {
                        caseLimit = Math.Max(caseLimit, nextSlot);
                    }
                    if (!tailCall && !emittedProvenThrow)
                    {
                        RecordOwnedCaseResult(ownedResult);
                        JumpTo(end);
                    }

                    if (!lastInGroup)
                    {
                        Mark(next);
                    }

                    continue;
                }
                string? guardSelector = registerPatterns && clause.Guard is not null
                    && clause.Patterns[0] is Pattern.Variable { Name: not VariableScopeNames.Wildcard } guarded
                    && !variables.ContainsKey(guarded.Name) ? guarded.Name : null;
                var guardedAlias = registerPatterns ? ReadRegisterCaseGuardAlias(clause) : null;
                if (ownsPayload)
                {
                    variables.Add(sharedPayloadName!, sharedPayloadSlot);
                    nextSlot = Math.Max(nextSlot, DecoderSlot(sharedPayloadSlot) + 1);
                }
                else if (sharedPayload is { } payload)
                {
                    int slot = Slot();
                    owner.Op(GetTupleElement, XRegisterTag, 0);
                    owner.Operand(BeamWire.UnsignedTag, 1);
                    owner.Operand(YRegisterTag, slot);
                    owner.Op(ExactEqualTest, LabelTag, next);
                    owner.Operand(YRegisterTag, slot);
                    owner.LiteralOperand(payload.Constant);
                    sharedPayloadArm = clauseIndex + 1;
                    sharedPayloadSlot = slot;
                    sharedPayloadName = payload.Variable;
                }
                else if (taggedPayload is int payloadSlot)
                {
                    var payloadPattern = ((Pattern.Tuple)clause.Patterns[0]).Items[1];
                    if (taggedGuard is null || !TryEmitCoveredTaggedPairPattern(
                        payloadPattern,
                        taggedGuard,
                        payloadSlot,
                        next
                    ))
                    {
                        Pattern(
                            payloadPattern,
                            payloadSlot,
                            next,
                            entryPatternScratch: true
                        );
                    }
                }
                else if (properListSelector && clauseIndex == 0 && ListEntryTest(clause.Patterns[0]) == IsNil)
                {
                    owner.Op(IsNil, LabelTag, next);
                    owner.EmitTypedRegister(input ?? 0, ProperListTypeBits, registerTag: input.HasValue ? YRegisterTag : XRegisterTag);
                }
                else if (sharedMap is { } sharedFields && clause.Patterns[0] is MapPattern map)
                {
                    foreach (MapPatternField field in map.Fields)
                    {
                        Term key = ((Expr.Literal)field.Key).Value;
                        int slot = sharedFields.Slots.TryGetValue(key, out int sharedSlot)
                            ? sharedSlot
                            : EmitLiteralMapCaseLookup(sharedFields.Source, key, next);
                        Pattern(
                            field.Value,
                            slot,
                            next
                        );
                    }
                }
                else if (input is int matchedInput)
                {
                    var checkedShape = arityKnown ? EntryShape(clause.Patterns[0]) : null;
                    bool checkedTag = tagKnown;
                    if (!checkedTag && checkedShape is Pattern.Tuple tupleShape && HasTupleTag(tupleShape, out Atom tupleTag))
                    {
                        EmitCaseTupleTest(
                            tupleShape.Items.Count,
                            tupleTag,
                            next,
                            arityKnown: true,
                            savedSelector: matchedInput,
                            tagType: LocalTagType(tupleShape.Items.Count)
                        );
                        checkedTag = true;
                    }

                    if (!savedCallSelector || !savedTupleSelector || tailFallback || clause.Guard is not null
                        || !owner.SsaTypeInferenceEnabled || owner.ModuleOptimizationDisabled
                        || !TryEmitSavedSelectorPayloadScratch(
                            clause.Patterns[0],
                            matchedInput,
                            next,
                            arityKnown && checkedTag
                        ))
                    {
                        Pattern(
                            clause.Patterns[0],
                            matchedInput,
                            next,
                            checkedShape: checkedShape,
                            checkedTupleTag: checkedTag,
                            entryPatternScratch: arityKnown,
                            tupleScratch: reuseBranchSlots && guardFailure is null && owner.receiveScratchRegisters is null ? 1 : null,
                            properListValue: properListSelector
                        );
                    }
                }
                else if (guardSelector is not null)
                {
                    Guard(clause.Guard, next, guardSelector);
                    Pattern(
                        clause.Patterns[0],
                        0,
                        next,
                        valueTag: XRegisterTag
                    );
                }
                else if (registerPatterns && destinations.HasValue && IsEmptyListPattern(clause.Patterns[0]))
                {
                    owner.EmitNilTest(XRegisterTag, 0, next);
                }
                else if (registerPatterns && destinations.HasValue
                    && clause.Patterns[0] is Erlang.Pattern.List
                    {
                        Items: [Erlang.Pattern.Variable head],
                        Tail: Erlang.Pattern.Variable deferredSelectorTail
                    })
                {
                    owner.EmitNonemptyList(0, next);
                    int headSlot = Slot();
                    int tailSlot = Slot();
                    owner.EmitListParts(
                        0,
                        YRegisterTag,
                        headSlot,
                        YRegisterTag,
                        tailSlot
                    );
                    variables.Add(head.Name, headSlot);
                    variables.Add(deferredSelectorTail.Name, tailSlot);
                }
                else if (registerPatterns)
                {
                    var pattern = clause.Patterns[0];
                    var shape = EntryShape(pattern) as Pattern.Tuple;
                    if (!tagKnown && shape is not null && HasTupleTag(shape, out Atom shapeTag))
                    {
                        if (mixedFailure != 0)
                        {
                            EmitDetailRecordTest(
                                0,
                                shape.Items.Count,
                                shapeTag,
                                next,
                                TupleTypeBits
                            );
                        }
                        else
                        {
                            EmitCaseTupleTest(
                                shape.Items.Count,
                                shapeTag,
                                next,
                                arityKnown,
                                tagType: arityKnown ? LocalTagType(shape.Items.Count) : 0
                            );
                        }
                    }

                    if (!closedNonTupleArm || clauseIndex != literalIndex)
                    {
                        Pattern(
                            guardedAlias is null ? pattern : shape!,
                            0,
                            next,
                            arityKnown || (shape is not null && HasTupleTag(shape, out _)) ? shape : null,
                            entryPatternScratch: true,
                            valueTag: XRegisterTag,
                            tupleScratch: 1
                        );
                    }
                }
                else if (clause.Patterns[0] is Pattern.Tuple { Items: [Pattern.Literal { Value: Atom tag }, var field] })
                {
                    EmitDetailRecordTest(
                        0,
                        2,
                        tag,
                        next
                    );
                    if (field is not Pattern.Variable { Name: VariableScopeNames.Wildcard })
                    {
                        owner.EmitTuplePart(0, 1, 0);
                        if (field is Pattern.Variable variableField && !variables.ContainsKey(variableField.Name))
                        {
                            variables.Add(variableField.Name, Save());
                        }
                        else
                        {
                            owner.Op(ExactEqualTest, LabelTag, next);
                            owner.Operand(XRegisterTag, 0);
                            if (field is Pattern.Variable boundField)
                            {
                                owner.Operand(YRegisterTag, variables[boundField.Name]);
                            }
                            else
                            {
                                owner.LiteralOperand(((Pattern.Literal)field).Value);
                            }
                        }
                    }
                }
                else
                {
                    owner.Op(ExactEqualTest, LabelTag, next);
                    owner.Operand(XRegisterTag, 0);
                    owner.LiteralOperand(((Pattern.Literal)clause.Patterns[0]).Value);
                }


                if (guardedAlias is not null)
                {
                    Guard(clause.Guard, next, guardedAlias.Name);
                    var body = branchContinuation is null ? clause.Body : new Expr.Sequence([clause.Body, .. branchContinuation]);
                    if (exports?.Contains(guardedAlias.Name) == true
                        || ReadUsedEntryParameters(new Clause([guardedAlias], null, body)) is not { Count: 0 })
                    {
                        variables.Add(guardedAlias.Name, Save());
                    }

                    guardSelector = guardedAlias.Name;
                }

                RememberCheckedRecord(clause.Patterns[0]);
                if (selectorBinding is not null && EntryShape(clause.Patterns[0]) is Pattern.Tuple testedTuple
                    && HasTupleTag(testedTuple, out Atom testedTag))
                {
                    RememberRecordShape(selectorBinding, testedTag.Name, testedTuple.Items.Count);
                }
                if (guardSelector is null && (taggedGuard is null || !TryEmitCoveredTaggedPairGuard(taggedGuard, next)))
                {
                    Guard(clause.Guard, next);
                }

                if (externalTail is { } tail)
                {
                    EmitCaseExternalTail(tail.Call, tail.Module);
                }
                else if (tailBoolean)
                {
                    EmitCase(
                        (Expr.Case)clause.Body,
                        null,
                        returnResult: true,
                        deferredBooleanFailures: booleanFailures,
                        reservedBooleanLabels: booleanLabels
                    );
                }
                else
                {
                    bool branchReturns = (mixedFailure == 0 || clauseIndex == 0) && EmitBranchResult(clause.Body);
                    if (!branchReturns)
                    {
                        JumpTo(end);
                    }
                }
                caseLimit = Math.Max(caseLimit, nextSlot);
                if (!lastInGroup)
                {
                    Mark(next);
                }
            }
            if (mixedFailure != 0)
            {
                Mark(mixedFailure);
            }
            else if (arityFallback != 0 && arityFallbackIndex == clauses.Count)
            {
                if (payloadFailures is not null)
                {
                    foreach (var rejected in payloadFailures)
                    {
                        EmitBooleanCaseFailure(rejected, null);
                    }
                }
                Mark(arityFallback);
            }

            checkedRecordBindings = originalRecordBindings;
            if (exhausted)
            {
                if (tupleInput is { } prepared)
                {
                    variables = original;
                    nextSlot = caseBase;
                    if (prepared.FailureOperands is { } operands)
                    {
                        EmitTupleWithX0(operands);
                    }
                    else
                    {
                        Expression(prepared.Value);
                    }
                    EmitCaseEnd(caseFailureLocation);
                }
                else if (failureReason is null)
                {
                    if (input is int failedInput)
                    {
                        Load(failedInput);
                    }

                    EmitCaseEnd(caseFailureLocation);
                }
                else
                {
                    ErrorTuple(failureReason, input!.Value);
                }
            }
            if (booleanFailures is not null)
            {
                foreach (var (label, failureLocation) in booleanFailures)
                {
                    EmitBooleanCaseFailure(label, failureLocation);
                }
            }
            if (end != 0)
            {
                Mark(end);
                // A terminal identity arm already owns the short return.
                // Other exits can reuse it without creating a second epilogue
                // beyond the case failures for beam_jump to share backwards.
                if (payloadReturn != 0)
                {
                    JumpTo(payloadReturn);
                }
            }
            variables = original;
            foreach (var (name, slot) in joined)
            {
                variables.Add(name, slot);
            }
            nextSlot = caseLimit;
            if (returnResult && end != 0 && payloadReturn == 0)
            {
                owner.EmitFrameReturn(frameSize);
            }

            return payloadReturn != 0;

            int LocalTagType(int arity)
            {
                if (arityEntries.Count == 0 || owner.ModuleOptimizationDisabled || !owner.SsaTypeInferenceEnabled
                    || sourceDecision?.Value is not Expr.Call { Module: null, DynamicRemote: false } selector)
                {
                    return 0;
                }

                localTupleTagTypes ??= new();
                if (!localTupleTagTypes.TryGetValue(arity, out int type))
                {
                    type = HasLocalCaseAtomTag(selector, arity) ? AtomTypeBits : 0;
                    localTupleTagTypes.Add(arity, type);
                }

                return type;
            }

            bool EmitBranchResult(Expr body)
            {
                if (ownedResult is not null)
                {
                    EmitOwnedCaseResult(body, ownedResult, branchContinuation);
                }
                else if (branchContinuation is not null && destinations is null && guardFailure is null)
                {
                    EmitExportingBranch(body, joined, branchContinuation: branchContinuation);
                }
                else if (joined.Length == 0)
                {
                    if (destinations is null && guardFailure is null
                        && tupleInput is { ReuseSlots: true } prepared)
                    {
                        body = ReuseSelectorSlot(body, prepared.Slots);
                    }

                    if (reuseBranchSlots && destinations is null && guardFailure is null)
                    {
                        if (returningResult && !tailFallback && body is Expr.Case nested
                            && TryEmitInheritedResultCase(nested))
                        {
                            return true;
                        }

                        if (EmitReturnExpression(body, reuseCallSlots: true, returningResult: returningResult))
                        {
                            return true;
                        }
                    }
                    else
                    {
                        EmitCaseResult(body, guardFailure, destinations);
                    }
                }
                else
                {
                    EmitExportingBranch(body, joined, guardFailure);
                }
                StoreBranchExports(joined);

                return false;
            }

            bool IsUnconditionalTuple(Pattern.Tuple tuple)
            {
                var names = new HashSet<string>(original.Keys, StringComparer.Ordinal);

                return tuple.Items.All(item => item is Pattern.Any { } or Pattern.Variable { Name: VariableScopeNames.Wildcard }
                    || item is Pattern.Variable variable && names.Add(variable.Name));
            }
        }

        private bool TryEmitDisjointPayloadColumn(
            IReadOnlyList<Clause> clauses,
            int start,
            int last,
            int failure
        )
        {
            var actions = new SortedDictionary<Atom, Expr.Call>(AtomDispatchOrder);
            for (int index = start; index <= last; index++)
            {
                if (clauses[index] is not
                    {
                        Guard: null, Patterns: [Pattern.Tuple { Items: [_, Pattern.Literal { Value: Atom key }] }],
                        Body: Expr.Call { Module: null, DynamicRemote: false } target
                    }
                    || !entries.ContainsKey((target.Function, target.Arguments.Count))
                    || !actions.TryAdd(key, target))
                {
                    return false;
                }
            }

            var table = actions.Reverse().Select(pair => (Key: pair.Key, Body: pair.Value, Label: Label())).ToArray();
            owner.EmitTuplePart(0, 1, 1);
            owner.Op(SelectValue, XRegisterTag, 1);
            owner.EmitMembershipSelectTable(failure, table.Reverse().Select(item => ((Term)item.Key, item.Label)).ToArray());
            var saved = variables;
            var bindings = checkedRecordBindings;
            int initial = nextSlot;
            int high = initial;
            foreach (var branch in table)
            {
                Mark(branch.Label);
                variables = new(saved, StringComparer.Ordinal);
                checkedRecordBindings = new(bindings, StringComparer.Ordinal);
                nextSlot = initial;
                if (!TailLocal(branch.Body, reuseCallSlots: true, caseTail: true))
                {
                    Expression(branch.Body);
                    owner.EmitFrameReturn(frameSize);
                }
                high = Math.Max(high, nextSlot);
            }
            variables = saved;
            checkedRecordBindings = bindings;
            nextSlot = high;

            return true;
        }

        // In a group of tagged pairs the whole input is still in X0.
        // Fail a shared record check on the original term. After it succeeds
        // a complete default row makes it safe to replace X0 by the field.
        private bool TryEmitRecordPayloadColumn(
            IReadOnlyList<Clause> clauses,
            int start,
            int last,
            int failure,
            ref int payloadReturn,
            out int caseError
        )
        {
            caseError = 0;
            if (last - start < 2 || clauses[last] is not
                {
                    Guard: null, Patterns: [Pattern.Tuple { Items: [_, Pattern.Tuple { Items: [Pattern.Literal { Value: Atom tag }, ..] } record] }],
                    Body: Expr.Case
                    {
                        Value: Expr.Call { Arguments: [Expr.Variable input] } test, Clauses: [
                        { Guard: null, Patterns: [Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }], Body: Expr.Literal yes },
                        { Guard: null, Patterns: [Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.False } }], Body: Expr.Literal no }]
                    }
                }
                || !record.Items.Skip(1).All(Unbound) || !TryResolveOrdinaryCallTarget(test, out _)
                || !variables.TryGetValue(input.Name, out int slot) || slot < 0 || deferredPairMembers.Count != 0
                || yes.Value is not Atom || no.Value is not Atom || yes.Value.Equals(no.Value))
            {
                return false;
            }

            int column = -1;
            var choices = new SortedDictionary<Atom, Atom>(AtomDispatchOrder);
            for (int index = start; index < last; index++)
            {
                if (clauses[index] is not
                    {
                        Guard: null, Patterns: [Pattern.Tuple { Items: [_, Pattern.Tuple row] }],
                        Body: Expr.Literal { Value: Atom value }
                    }
                    || row.Items.Count != record.Items.Count || row.Items[0] is not Pattern.Literal first || !first.Value.Equals(tag))
                {
                    return false;
                }

                int field = -1;
                for (int i = 1; i < row.Items.Count; i++)
                {
                    if (Unbound(row.Items[i]))
                    {
                        continue;
                    }

                    if (field >= 0 || row.Items[i] is not Pattern.Literal { Value: Atom key } || !choices.TryAdd(key, value))
                    {
                        return false;
                    }

                    field = i;
                }
                if (field < 0 || column >= 0 && column != field)
                {
                    return false;
                }
                column = field;
            }

            int otherwise = Label();
            int positive = Label();
            int negative = Label();
            caseError = Label();
            var labels = new Dictionary<Atom, int>();
            var arms = new List<(int Label, Atom Result, bool Identity)>();
            foreach (var (key, value) in choices.Reverse())
            {
                bool identity = key.Equals(value);
                if (!identity && (value.Equals(yes.Value) || value.Equals(no.Value)))
                {
                    labels.Add(key, value.Equals(yes.Value) ? positive : negative);
                }
                else
                {
                    int label = Label();
                    labels.Add(key, label);
                    arms.Add((label, value, identity));
                }
            }

            owner.EmitTuplePart(0, 1, 1);
            owner.EmitRecordTest(
                failure,
                XRegisterTag,
                1,
                tag,
                record.Items.Count
            );
            owner.EmitTuplePart(1, column, 0);
            owner.Op(SelectValue, XRegisterTag, 0);
            owner.EmitMembershipSelectTable(otherwise, choices.Keys.Select(key => ((Term)key, labels[key])).ToArray());
            foreach (var arm in arms)
            {
                Mark(arm.Label);
                if (arm.Identity)
                {
                    payloadReturn = arm.Label;
                }
                else
                {
                    owner.EmitConstant(arm.Result, 0);
                }
                owner.EmitFrameReturn(frameSize);
            }

            Mark(otherwise);
            Load(slot);
            owner.EmitSlotKills([slot]);
            EmitBranchCall(test, location);
            owner.EmitAtomSelection(
                0,
                caseError,
                ErlangBooleanAtoms.False,
                negative,
                ErlangBooleanAtoms.True,
                positive
            );
            Mark(positive);
            owner.EmitConstant(yes.Value, 0);
            owner.EmitFrameReturn(frameSize);
            Mark(negative);
            owner.EmitConstant(no.Value, 0);
            owner.EmitFrameReturn(frameSize);

            return true;

            static bool Unbound(Pattern item) => item is Pattern.Any || IsWildcard(item);
        }

        private Clause OmitUnusedCaseBindings(Clause clause, IReadOnlyList<string>? exports, Expr[]? continuation)
        {
            var pattern = clause.Patterns[0];
            bool pruneListBindings = owner.SsaTypeInferenceEnabled;
            if (pattern is not (Erlang.Pattern.Tuple or AliasPattern or Erlang.Pattern.Variable)
                && !(pruneListBindings && pattern is Erlang.Pattern.List))
            {
                return clause;
            }

            var removable = Semantics.Variables(pattern)
                .GroupBy(name => name, StringComparer.Ordinal)
                .Where(group => group.Count() == 1 && !variables.ContainsKey(group.Key)
                    && !deferredPairMembers.ContainsKey(group.Key) && exports?.Contains(group.Key) != true)
                .Select(group => group.Key)
                .ToHashSet(StringComparer.Ordinal);
            if (removable.Count == 0)
            {
                return clause;
            }

            Clause scope = continuation is { Length: > 0 }
                ? clause with { Body = new Expr.Sequence([clause.Body, .. continuation]) }
                : clause;
            try
            {
                removable.ExceptWith(ClosureCaptures.ReadEntryReferences(scope, removable));
            }
            catch (NotSupportedException)
            {
                return clause;
            }

            return removable.Count == 0 ? clause : clause with { Patterns = [WithoutUnusedBindings(pattern)] };

            Pattern WithoutUnusedBindings(Pattern current) => current switch
            {
                Pattern.Variable variable when removable.Contains(variable.Name) => new Pattern.Variable(VariableScopeNames.Wildcard),
                Pattern.Tuple tuple => tuple with { Items = tuple.Items.Select(WithoutUnusedBindings).ToArray() },
                Pattern.List list when pruneListBindings => list with
                {
                    Items = list.Items.Select(item => item is Erlang.Pattern.Variable ? item : WithoutUnusedBindings(item)).ToArray(),
                    Tail = list.Tail is null or Erlang.Pattern.Variable ? list.Tail : WithoutUnusedBindings(list.Tail)
                },
                AliasPattern alias => alias with
                {
                    Left = WithoutUnusedBindings(alias.Left),
                    Right = WithoutUnusedBindings(alias.Right)
                },
                _ => current
            };
        }

        private Pattern.Variable? ReadRegisterCaseGuardAlias(Clause clause)
        {
            if (clause.Guard is not { } guard || !CanTestCaseGuardInX0(guard)
                || clause.Patterns[0] is not AliasPattern alias
                || !TryReadPatternAlias(alias, out var binding, out var shape)
                || shape is not Pattern.Tuple { } || variables.ContainsKey(binding.Name)
                || Semantics.Variables(shape).Contains(binding.Name))
            {
                return null;
            }

            return binding;
        }

        private bool TryEmitTerminalIdentityCase(Expr.Case decision, Expr.Call selector)
        {
            if (decision.Clauses is not
                [
                {
                    Guard: null,
                    Patterns: [Pattern.Literal { Value: Atom key }],
                    Body: Expr.Literal { Value: Atom result }
                }
                ] || !key.Equals(result))
            {
                return false;
            }

            int failure = Label();
            owner.Op(ExactEqualTest, LabelTag, failure);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(key);
            owner.EmitFrameReturn(frameSize);
            var caseLocation = new BeamSourceLocation(decision.PreprocessorFile ?? location.File, decision.SourceLine);
            EmitBooleanCaseFailure(
                failure,
                caseLocation.Line == 0 || caseLocation == CallLocation(selector, location) ? null : caseLocation
            );

            return true;
        }

        private bool TryEmitTerminalTaggedCase(
            Expr.Case decision,
            bool requireNestedPayload = false,
            bool allowPreparedCallContinuation = false,
            bool requireSharedTail = false
        )
        {
            if (decision.Clauses.Count < 2)
            {
                return false;
            }

            int? payloadRegister = decision.Clauses.Any(ReturnsMatchedTaggedTuple) ? null : 2;
            bool nestedPayload = decision.Clauses.Any(clause => clause.Patterns is [var pattern]
                && EntryShape(pattern) is Pattern.Tuple { Items: [_, Erlang.Pattern.Tuple] });
            if ((requireNestedPayload && !nestedPayload) || (nestedPayload && payloadRegister is null))
            {
                return false;
            }

            var tags = new HashSet<Atom>();
            var branches = new List<(Atom Tag, Clause Clause, EntryCall? Continuation)>();
            foreach (Clause clause in decision.Clauses)
            {
                if (clause.Patterns is not [var pattern]
                    || EntryShape(pattern) is not Pattern.Tuple { Items: [Pattern.Literal { Value: Atom tag }, var payload] }
                    || !ConsumesTerminalTaggedPayload(
                        clause,
                        pattern,
                        payload,
                        nestedPayload
                    )
                    || !tags.Add(tag))
                {
                    return false;
                }

                EntryCall? continuation = allowPreparedCallContinuation && payloadRegister is int register
                    ? ReadPreparedCasePayloadCall(clause, payload, register)
                    : null;
                if (continuation is null && !TryEmitRegisterTupleCaseArm(
                    clause,
                    failure: 0,
                    tailCall: clause.Body is Expr.Call,
                    arityKnown: true,
                    tagKnown: true,
                    out _,
                    payloadRegister: payloadRegister,
                    validateOnly: true
                ))
                {
                    return false;
                }

                branches.Add((tag, clause, continuation));
            }

            branches.Sort((left, right) => TermOrder.Compare(left.Tag, right.Tag, exact: true));
            // Identical local tails have no call-site line instruction. Their
            // payload bindings can differ in name but must refer to the same
            // field, with the same saved inputs in every other position.
            int[] representatives = Enumerable.Range(0, branches.Count).ToArray();
            if (requireSharedTail)
            {
                if (payloadRegister.HasValue || !CanUseEntryTypeFacts() || recursiveClosure is not null)
                    return false;

                for (int index = branches.Count - 2; index >= 0; index--)
                {
                    var row = branches[index].Clause;
                    if (row is not
                        {
                            Guard: null, Patterns: [Pattern.Tuple { Items: [_, Pattern.Variable input] }],
                            Body: Expr.Call { DynamicRemote: false, Module: null } tail
                        }
                        || !entries.ContainsKey((tail.Function, tail.Arguments.Count))
                        || !tail.Arguments.All(arg => arg is Expr.Variable))
                        continue;

                    for (int candidate = index + 1; candidate < branches.Count; candidate++)
                    {
                        if (branches[candidate].Clause is
                            {
                                Guard: null, Patterns: [Pattern.Tuple { Items: [_, Pattern.Variable other] }],
                                Body: Expr.Call { DynamicRemote: false, Module: null } test
                            }
                            && test.Function == tail.Function && test.Arguments.Count == tail.Arguments.Count
                            && test.Arguments.Zip(tail.Arguments).All(pair => pair.First is Expr.Variable a
                                && pair.Second is Expr.Variable b && (a.Name == other.Name
                                    ? b.Name == input.Name : b.Name != input.Name && a.Name == b.Name)))
                        {
                            representatives[index] = representatives[candidate];
                            break;
                        }
                    }
                }
                // Sink a field used by only one distinct successor. Multiple
                // consuming successors share a single extraction before select.
                var consumers = branches.Where((row, index) => representatives[index] == index
                    && !ReturnsMatchedTaggedTuple(row.Clause)).ToArray();
                if (consumers.Length > 1 && consumers.All(row =>
                    row.Clause.Body is Expr.Call { Module: null, DynamicRemote: false } call
                    && entries.ContainsKey((call.Function, call.Arguments.Count))
                    && call.Arguments.All(item => item is Expr.Variable)))
                {
                    payloadRegister = 2;
                    foreach (var branch in branches)
                    {
                        if (!TryEmitRegisterTupleCaseArm(
                            branch.Clause,
                            0,
                            branch.Clause.Body is Expr.Call,
                            true,
                            true,
                            out _,
                            payloadRegister: payloadRegister,
                            validateOnly: true
                        ))
                            return false;
                    }
                }
                else if (representatives.Select((representative, index) => representative == index).All(same => same))
                    return false;
            }
            var table = new (Atom Tag, int Label)[branches.Count];
            for (int index = table.Length - 1; index >= 0; index--)
            {
                int representative = representatives[index];
                table[index] = (branches[index].Tag, representative == index ? Label() : table[representative].Label);
            }

            int failure = Label();
            owner.EmitTupleCheck(0, 2, failure);
            EmitRegisterCaseTagSelection(table, failure, payloadRegister);
            for (int index = table.Length - 1; index >= 0; index--)
            {
                if (representatives[index] != index)
                    continue;

                Clause clause = branches[index].Clause;
                bool tailCall = clause.Body is Expr.Call;
                Mark(table[index].Label);
                if (branches[index].Continuation is { } continuation)
                {
                    int priorSlot = nextSlot;
                    owner.EmitOrderedTailMoves(continuation.Moves, continuation.Constants, continuation.SavedInputs);
                    owner.EmitCallLine(continuation.Call, location);
                    Call(continuation.Module, continuation.Call.Function, continuation.Call.Arguments.Count);
                    EmitCase(
                        (Expr.Case)clause.Body,
                        null,
                        inputPrepared: true,
                        reuseBranchSlots: true,
                        returningResult: true
                    );
                    owner.EmitFrameReturn(frameSize);
                    nextSlot = priorSlot;
                    continue;
                }

                TryEmitRegisterTupleCaseArm(
                    clause,
                    failure,
                    tailCall,
                    arityKnown: true,
                    tagKnown: true,
                    out _,
                    payloadRegister: payloadRegister
                );
                if (!tailCall)
                {
                    owner.EmitFrameReturn(frameSize);
                }
            }

            EmitBooleanCaseFailure(
                failure,
                decision.SourceLine == 0 ? null : new BeamSourceLocation(decision.PreprocessorFile ?? location.File, decision.SourceLine)
            );

            return true;
        }

        private bool ConsumesTerminalTaggedPayload(
            Clause clause,
            Pattern pattern,
            Pattern payload,
            bool nestedPayload
        )
        {
            if (payload is Pattern.Tuple)
            {
                return pattern is Pattern.Tuple && clause.Guard is null;
            }

            if (payload is not Pattern.Variable { Name: not VariableScopeNames.Wildcard } field
                || variables.ContainsKey(field.Name) || deferredPairMembers.ContainsKey(field.Name))
            {
                return false;
            }

            if (pattern is Pattern.Tuple && clause.Guard is null)
            {
                return ReadUsedEntryParameters(new Clause([field], null, clause.Body)) is { Count: 1 };
            }

            return nestedPayload && ReadRegisterCaseGuardAlias(clause) is { } alias
                && !deferredPairMembers.ContainsKey(alias.Name)
                && clause.Body is Expr.Variable returned && returned.Name == alias.Name
                && clause.Guard is Expr.Call { Arguments: [Expr.Variable tested] } && tested.Name == field.Name;
        }

        private static bool ReturnsMatchedTaggedTuple(Clause clause) => clause is
        { Guard: null, Patterns: [Pattern.Tuple matched], Body: Expr.Tuple returned }
            && matched.Items.Any(item => item is Pattern.Variable { Name: not VariableScopeNames.Wildcard })
            && ReturnsMatchedValue(matched, returned);

        private bool TryEmitRegisterTupleCaseArm(
            Clause clause,
            int failure,
            bool tailCall,
            bool arityKnown,
            bool tagKnown,
            out bool emittedProvenThrow,
            int? payloadRegister = null,
            bool validateOnly = false,
            int? savedSelector = null,
            bool returningCaughtResult = false,
            int tagType = 0
        )
        {
            emittedProvenThrow = false;
            Pattern pattern = clause.Patterns[0];
            if (EntryShape(pattern) is not Pattern.Tuple tuple || !HasTupleTag(tuple, out Atom tag))
            {
                return false;
            }

            if (tuple.Items.Any(item => item is Pattern.Tuple))
            {
                return tagKnown && arityKnown && savedSelector is null && payloadRegister is int shared
                    && TryEmitSharedNestedPayload(
                        clause,
                        failure,
                        shared,
                        validateOnly
                    );
            }

            if (savedSelector.HasValue && (clause.Guard is not null || pattern is AliasPattern
                || tuple.Items.Any(item => item is not (Pattern.Variable { } or Pattern.Any { } or Pattern.Literal { }))))
            {
                return false;
            }

            var guardBinding = ReadRegisterCaseGuardAlias(clause);
            if (savedSelector is null && guardBinding is { } aliasBinding
                && clause.Body is Expr.Variable returnedAlias && returnedAlias.Name == aliasBinding.Name
                && tuple.Items is [_, Pattern.Variable { Name: not VariableScopeNames.Wildcard } payload]
                && !variables.ContainsKey(payload.Name) && !deferredPairMembers.ContainsKey(payload.Name)
                && clause.Guard is Expr.Call
                {
                    Module: null or ErlangModuleNames.Module, DynamicRemote: false,
                    Arguments: [Expr.Variable tested]
                } test && tested.Name == payload.Name && owner.ResolvesErlangBif(test)
                && TypeGuardOpcode(test) is byte testOpcode && testOpcode != 0)
            {
                if (validateOnly)
                {
                    return true;
                }

                if (!tagKnown)
                {
                    EmitCaseTupleTest(
                        tuple.Items.Count,
                        tag,
                        failure,
                        arityKnown,
                        tagType: tagType
                    );
                }

                const int freshPayloadRegister = 2;
                if (payloadRegister is null)
                {
                    owner.EmitTuplePart(0, 1, freshPayloadRegister);
                }

                // Only the projected field is tested. The alias returned on
                // success is still the original selector in X0.
                owner.Op(testOpcode, LabelTag, failure);
                owner.Operand(XRegisterTag, payloadRegister ?? freshPayloadRegister);

                return true;
            }

            if (clause.Guard is { } guard && (guardBinding is null
                || LocalFunctionEntries.Walk(guard).OfType<Expr.Variable>().Any(variable =>
                    variable.Name != guardBinding.Name && !variables.ContainsKey(variable.Name))))
            {
                return false;
            }

            var value = clause.Body is Expr.RecordConstruction record ? RecordExpressions.Create(record) : clause.Body;
            if (guardBinding is null && clause.Guard is null && savedSelector is null && pattern is Pattern.Tuple
                && value is Expr.Case choice
                && TryEmitProjectedTaggedChoice(
                    choice,
                    tuple,
                    tag,
                    failure,
                    arityKnown,
                    tagKnown,
                    payloadRegister,
                    validateOnly,
                    tagType
                ))
            {
                return true;
            }


            if (value is not (Expr.Variable or Expr.Tuple or Expr.List or Expr.Call))
            {
                return false;
            }

            bool returnSelector = savedSelector is null && ReturnsMatchedTaggedTuple(clause);
            var usedNames = LocalFunctionEntries.Walk(value).OfType<Expr.Variable>()
                .Select(variable => variable.Name).ToHashSet(StringComparer.Ordinal);
            var registers = new Dictionary<string, int>(StringComparer.Ordinal);
            if (pattern is AliasPattern alias)
            {
                if (!TryReadPatternAlias(alias, out var binding, out _) || variables.ContainsKey(binding.Name)
                    || tuple.Items.OfType<Pattern.Variable>().Any(field => field.Name == binding.Name))
                {
                    return false;
                }

                if (usedNames.Contains(binding.Name))
                {
                    registers.Add(binding.Name, 0);
                }
            }

            var fields = new List<(int Field, int Register)>();
            var fieldNames = new HashSet<string>(StringComparer.Ordinal);
            Pattern[] tests = tuple.Items.ToArray();
            for (int field = 1; field < tests.Length; field++)
            {
                if (tests[field] is not Pattern.Variable { Name: not VariableScopeNames.Wildcard } variable
                    || variables.ContainsKey(variable.Name))
                {
                    continue;
                }

                if (!fieldNames.Add(variable.Name))
                {
                    return false;
                }

                tests[field] = new Pattern.Variable(VariableScopeNames.Wildcard);
                if (returnSelector || !usedNames.Contains(variable.Name))
                {
                    continue;
                }

                int register = payloadRegister ?? fields.Count + 1;
                if (register >= FirstReservedXRegister)
                {
                    return false;
                }

                registers.Add(variable.Name, register);
                if (payloadRegister is null)
                {
                    fields.Add((field, register));
                }
            }

            if ((fieldNames.Count == 0 && registers.Count == 0) || (savedSelector.HasValue && fields.Count == 0))
            {
                return false;
            }

            // After the tuple tests the last extraction can destroy the
            // selector if all fields feed the nested result in extraction order.
            bool finalNestedPayload = fields.Count > 1 && fields.Count == registers.Count
                && savedSelector is null && guardBinding is null && clause.Guard is null
                && pattern is Erlang.Pattern.Tuple && arityKnown
                && value is Expr.Tuple { Items: [Expr.Literal, Expr.Tuple { Items: [Expr.Literal, ..] } nested] }
                && nested.Items.Count == fields.Count + 1
                && fields.Select((item, i) => nested.Items[i + 1] is Expr.Variable variable
                    && tuple.Items[item.Field] is Erlang.Pattern.Variable bound && variable.Name == bound.Name).All(match => match);
            if (fields.Count == 1 && registers.Count == 1 && value is not Expr.Call || finalNestedPayload)
            {
                var (field, _) = fields[^1];
                registers[((Erlang.Pattern.Variable)tuple.Items[field]).Name] = 0;
                fields[^1] = (field, 0);
            }

            int? result = returnSelector ? 0 : null;
            if (value is Expr.Variable returned && registers.TryGetValue(returned.Name, out int source))
            {
                result = source;
            }

            CallArgumentConstructions? construction = !returnSelector && value is (Expr.Tuple or Expr.List)
                ? ReadCallArgumentConstructions(
                    [value],
                    -1,
                    variables,
                    inputs: registers
                ) : null;
            EntryCall? call = null;
            if (value is Expr.Call invocation)
            {
                var parameters = Enumerable.Repeat(VariableScopeNames.Wildcard, Math.Max(fields.Count, payloadRegister.GetValueOrDefault()) + 1).ToArray();
                foreach (var (name, register) in registers)
                {
                    parameters[register] = name;
                }

                int savedSlotCount = variables.Count == 0 ? 0 : variables.Values.Max() + 1;
                string[] saved = Enumerable.Repeat(VariableScopeNames.Wildcard, savedSlotCount).ToArray();
                foreach (var (name, slot) in variables)
                {
                    saved[slot] = name;
                }

                call = ReadEntryCall(invocation, parameters, saved);
                if (call is null && TryResolveOrdinaryCallTarget(invocation, out string? module, allowControlTransfer: true)
                    && ReadCallArgumentConstructions(
                        invocation.Arguments,
                        -1,
                        variables,
                        inputs: registers
                    ) is { } arguments)
                {
                    construction = arguments;
                    call = new EntryCall(
                        invocation,
                        module,
                        [],
                        []
                    );
                }

                if (call is not null && construction is null && fields.Count != 0 && !registers.ContainsValue(0)
                    && invocation.Arguments is [Expr.Variable first, ..]
                    && registers.TryGetValue(first.Name, out int argumentRegister) && fields[^1].Register == argumentRegister
                    && !invocation.Arguments.Skip(1).OfType<Expr.Variable>().Any(argument => argument.Name == first.Name))
                {
                    fields[^1] = (fields[^1].Field, 0);
                    call.Moves.Remove((0, argumentRegister));
                }
            }

            if (result is null && construction is null && call is null)
            {
                return false;
            }

            if (validateOnly)
            {
                return true;
            }

            EntryCall? checkedRaise = null;
            // Nested arms can join a single enclosing return. A stack-free
            // throw proven outside an active handler never reaches that join.
            if ((tailCall || returningCaughtResult) && construction is not null && call is not null
                && pattern is Pattern.Tuple
                && clause.Guard is null && savedSelector is null && payloadRegister is null
                && owner.receiveScratchRegisters is null && registers.Count == 1 && fields is [var projection]
                && tuple.Items[projection.Field] is Pattern.Variable throwPayload
                && ReadTaggedThrowConstruction(call.Call, throwPayload.Name) is { } raisePlan)
            {
                checkedRaise = call with { Call = raisePlan.Call };
                construction = raisePlan.Arguments;
                fields[0] = (projection.Field, 0);
            }

            var checkedPattern = tuple with { Items = tests };
            if (!tagKnown)
            {
                EmitCaseTupleTest(
                    tuple.Items.Count,
                    tag,
                    failure,
                    arityKnown,
                    savedSelector,
                    tagType
                );
            }

            int selectorTag = savedSelector.HasValue ? YRegisterTag : XRegisterTag;
            Pattern(
                checkedPattern,
                savedSelector.GetValueOrDefault(),
                failure,
                checkedPattern,
                entryPatternScratch: true,
                valueTag: selectorTag
            );
            Guard(clause.Guard, failure, guardBinding?.Name);
            if (checkedRaise is not null)
            {
                // The checked tuple itself is the one live root until the
                // projection overwrites it with the reason's payload.
                owner.Op(TestHeap, BeamWire.UnsignedTag, construction!.Constructions.Sum(term => term.HeapWords));
                owner.Operand(BeamWire.UnsignedTag, construction.Live);
            }

            foreach (var (field, register) in fields)
            {
                owner.EmitTuplePart(
                    savedSelector.GetValueOrDefault(),
                    field,
                    register,
                    selectorTag
                );
            }

            if (construction is not null)
            {
                EmitCallArgumentConstructions(construction, -1, heapChecked: checkedRaise is not null);
            }

            if (checkedRaise is not null)
            {
                owner.EmitConstant(Term.A(ErlangExceptionClasses.Throw), 0);
                EmitPreparedFrameTail(checkedRaise, location, frameSize);
                emittedProvenThrow = true;

                return true;
            }

            if (call is not null)
            {
                if (construction is null)
                {
                    owner.EmitOrderedTailMoves(call.Moves, call.Constants, call.SavedInputs);
                }

                if (tailCall)
                {
                    EmitPreparedFrameTail(call, location, frameSize);
                }
                else
                {
                    owner.EmitCallLine(call.Call, location);
                    Call(call.Module, call.Call.Function, call.Call.Arguments.Count);
                }
            }
            else if (result is > 0)
            {
                owner.MoveRegister(
                    XRegisterTag,
                    result.Value,
                    XRegisterTag,
                    0
                );
            }

            return true;
        }

        private bool TryEmitSharedNestedPayload(
            Clause clause,
            int failure,
            int payload,
            bool validateOnly
        )
        {
            if (clause is not
                {
                    Guard: null,
                    Patterns: [Pattern.Tuple { Items: [_, Pattern.Tuple nested] }],
                    Body: Expr.Tuple { Items: [Expr.Literal { Value: Atom tag }, Expr.Variable returned] }
                }
                || nested.Items.Any(item => item is not (Erlang.Pattern.Any or Erlang.Pattern.Variable)))
            {
                return false;
            }

            var fresh = new HashSet<string>(StringComparer.Ordinal);
            int projection = -1;
            for (int field = 0; field < nested.Items.Count; field++)
            {
                if (nested.Items[field] is not Pattern.Variable { Name: not VariableScopeNames.Wildcard } member)
                {
                    continue;
                }

                if (!fresh.Add(member.Name) || variables.ContainsKey(member.Name) || deferredPairMembers.ContainsKey(member.Name))
                {
                    return false;
                }

                if (member.Name == returned.Name)
                {
                    projection = field;
                }
            }

            if (projection < 0 || validateOnly)
            {
                return projection >= 0;
            }

            owner.EmitTupleCheck(payload, nested.Items.Count, failure);
            // The payload and every earlier X register still contain terms at this heap check.
            owner.Op(TestHeap, BeamWire.UnsignedTag, 3);
            owner.Operand(BeamWire.UnsignedTag, payload + 1);
            owner.EmitTuplePart(payload, projection, 0);
            owner.EmitTagMatchTuple(0, (AtomTag, owner.Intern(tag.Name)), (XRegisterTag, 0));

            return true;
        }

        private static bool HasCaseTupleTag(Clause clause) =>
            HasTupleTag((Pattern.Tuple)EntryShape(clause.Patterns[0]), out _);

        private static Atom TupleTag(Clause clause)
        {
            var tuple = (Pattern.Tuple)EntryShape(clause.Patterns[0]);

            return (Atom)((Pattern.Literal)tuple.Items[0]).Value;
        }

        private void EmitRegisterCaseTagSelection(
            (Atom Tag, int Label)[] tags,
            int failure,
            int? payloadRegister = null,
            int? savedSelector = null,
            int? savedPayload = null,
            int tagType = 0
        )
        {
            int selector = EmitCaseTupleTag(savedSelector);
            if (savedPayload is int slot)
            {
                owner.Op(GetTupleElement, XRegisterTag, 0);
                owner.Operand(BeamWire.UnsignedTag, 1);
                owner.Operand(YRegisterTag, slot);
            }
            else if (savedSelector is null && payloadRegister is int register)
            {
                owner.EmitTuplePart(0, 1, register);
            }

            owner.instructions.WriteByte(SelectValue);
            EmitCaseTagRegister(selector, tagType);
            owner.Operand(LabelTag, failure);
            owner.instructions.WriteByte(ExtendedListOperand);
            owner.Operand(BeamWire.UnsignedTag, tags.Length * 2);
            foreach (var (tag, label) in tags)
            {
                owner.LiteralOperand(tag);
                owner.Operand(LabelTag, label);
            }
        }

        private int EmitCaseTupleTag(int? savedSelector)
        {
            int register = savedSelector.HasValue ? 0 : 1;
            owner.EmitTuplePart(
                savedSelector.GetValueOrDefault(),
                0,
                register,
                savedSelector.HasValue ? YRegisterTag : XRegisterTag
            );

            return register;
        }

        private void EmitCaseTupleTest(
            int arity,
            Atom tag,
            int failure,
            bool arityKnown,
            int? savedSelector = null,
            int tagType = 0
        )
        {
            if (!arityKnown)
            {
                owner.EmitRecordTest(
                    failure,
                    savedSelector.HasValue ? YRegisterTag : XRegisterTag,
                    savedSelector.GetValueOrDefault(),
                    tag,
                    arity
                );

                return;
            }

            int register = EmitCaseTupleTag(savedSelector);
            owner.Op(ExactEqualTest, LabelTag, failure);
            EmitCaseTagRegister(register, tagType);
            owner.LiteralOperand(tag);
        }

        private void EmitCaseTagRegister(int register, int tagType)
        {
            if (tagType == 0)
            {
                owner.Operand(XRegisterTag, register);
            }
            else
            {
                owner.EmitTypedRegister(register, tagType);
            }
        }

        private Expr ReuseSelectorSlot(Expr body, int?[] selectorSlots)
        {
            if (body is Expr.Sequence { Items.Count: > 1 } sequence)
            {
                Expr[] continuation = sequence.Items.Skip(1).ToArray();
                if (TryReuseBindingSlot(sequence.Items[0], continuation, selectorSlots.OfType<int>()))
                {
                    return new Expr.Sequence(continuation);
                }
            }

            return body;
        }

        private bool TryReuseBindingSlot(
            Expr item,
            IEnumerable<Expr> continuation,
            IEnumerable<int> candidateSlots,
            bool allowOrderedCons = false
        )
        {
            if (owner.receiveScratchRegisters is not null
                || item is not Expr.Match
                {
                    Pattern: Pattern.Variable { Name: not VariableScopeNames.Wildcard } result,
                    Value: var value
                }
                || variables.ContainsKey(result.Name) || deferredPairMembers.ContainsKey(result.Name)
                || value is Expr.Variable)
            {
                return false;
            }

            var ordered = allowOrderedCons && value is Expr.List { Items.Count: > 0 } list
                ? ReadLiveOrderedConsConstruction(list) : null;
            if (ordered is null && !HasPreparedBindingOperands(value))
            {
                return false;
            }

            var bindings = variables.Keys.Select(name => (Pattern)new Pattern.Variable(name)).Append(result).ToArray();
            if (ReadUsedEntryParameters(new Clause(bindings, null, new Expr.Sequence(continuation.ToArray()))) is not { } used
                || !used.Contains(result.Name))
            {
                return false;
            }

            foreach (int slot in candidateSlots.Distinct())
            {
                string[] aliases = variables.Where(binding => binding.Value == slot).Select(binding => binding.Key).ToArray();
                if (aliases.Any(used.Contains) || deferredPairMembers.Values.Any(member => member.Slot == slot))
                {
                    continue;
                }

                if (AttributeLiteral.TryNormalizeConstant(value, out Term literal))
                {
                    owner.EmitConstant(literal, slot, YRegisterTag);
                }
                else
                {
                    if (ordered is { } plan)
                    {
                        EmitLiveOrderedConsConstruction(plan.Construction, plan.Tail, plan.Slots);
                    }
                    else
                    {
                        Expression(value);
                    }

                    owner.MoveRegister(
                        XRegisterTag,
                        0,
                        YRegisterTag,
                        slot
                    );
                }
                foreach (string alias in aliases)
                {
                    variables.Remove(alias);
                }
                variables.Add(result.Name, slot);

                return true;
            }

            return false;
        }

        private static bool HasPreparedBindingOperands(Expr value) => value switch
        {
            Expr.Call call => HasSimpleDecodeArguments(call),
            Expr.Unary unary => IsPreparedOperand(unary.Operand),
            Expr.Binary binary => IsPreparedOperand(binary.Left) && IsPreparedOperand(binary.Right),
            Expr.Tuple tuple => tuple.Items.All(IsPreparedOperand),
            Expr.List list => list.Items.All(IsPreparedOperand) && (list.Tail is null || IsPreparedOperand(list.Tail)),
            Expr.RecordAccess access => IsPreparedOperand(access.Value),
            _ => AttributeLiteral.TryNormalizeConstant(value, out _)
        };

        private static bool IsPreparedOperand(Expr operand) =>
            operand is Expr.Variable || AttributeLiteral.TryNormalizeConstant(operand, out _);

        private bool TryEmitForwardedCaseInput(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.Variable first, Pattern.Variable second],
                    Body: Expr.Sequence
                    {
                        Items: [
                          Expr.Match
                        {
                            Pattern: Pattern.Variable result, Value: Expr.Call
                            { Module: null, DynamicRemote: false, Arguments: [Expr.Variable left, Expr.Variable right] } call
                        },
                          Expr.Case { Value: Expr.Case { Value: Expr.Variable input } unwrap } decision]
                    }
                }]
                || !DistinctBindings(first, second, result) || left.Name != first.Name || right.Name != second.Name
                || result.Name != input.Name || !entries.TryGetValue((call.Function, 2), out int entry)
                || LocalFunctionEntries.Walk(decision).Any(expression => expression switch
                {
                    Expr.Variable variable => variable.Name == first.Name || variable.Name == second.Name,
                    Expr.Match match => !CanBindExactPair(match.Pattern, first.Name, second.Name),
                    Expr.Case nested => nested.Clauses.Any(clause =>
                        clause.Patterns.Any(pattern => !CanBindExactPair(pattern, first.Name, second.Name))),
                    Expr.Block or Expr.Sequence or Expr.Call or Expr.Tuple or Expr.If or Expr.Binary or Expr.List
                        or Expr.Literal or Expr.Bits => false,
                    _ => true
                }))
            {
                return false;
            }

            if (CanUnwrapSingleton(unwrap) && TryEmitSingleForwardedTupleChoice(
                function.Arity,
                decision,
                call,
                entry,
                result
            ))
            {
                return true;
            }

            if (owner.SsaTypeInferenceEnabled && !owner.ModuleOptimizationDisabled
                && CanUnwrapSingleton(unwrap) && TryEmitForwardedTupleChoices(
                    decision,
                    call,
                    entry,
                    result.Name
                ))
            {
                return true;
            }

            EmitGeneralFrame(function.Arity);
            owner.EmitCallLine(call, location);
            owner.EmitFieldCall(2, entry);
            if (CanUnwrapSingleton(unwrap)
                && decision.Clauses.All(clause => clause.Patterns.All(pattern =>
                    CanBindExactPair(pattern, result.Name, result.Name)))
                && !LocalFunctionEntries.ClauseExpressions(decision.Clauses)
                    .SelectMany(LocalFunctionEntries.Walk).Any(expression => expression switch
                    {
                        Expr.Variable variable => variable.Name == result.Name,
                        Expr.Match match => !CanBindExactPair(match.Pattern, result.Name, result.Name),
                        Expr.Case nested => nested.Clauses.Any(clause => clause.Patterns.Any(pattern =>
                            !CanBindExactPair(pattern, result.Name, result.Name))),
                        _ => false
                    }))
            {
                EmitSingletonUnwrap();
                EmitCase(
                    decision,
                    null,
                    inputPrepared: true,
                    returnResult: true
                );
            }
            else
            {
                variables.Add(result.Name, Save());
                Expression(decision);
                owner.EmitFrameReturn(frameSize);
            }

            return true;
        }

        private bool TryEmitSingletonUnwrap(Expr.Case decision)
        {
            if (!CanUnwrapSingleton(decision))
            {
                return false;
            }

            Expression(decision.Value);
            EmitSingletonUnwrap();

            return true;
        }

        private bool CanUnwrapSingleton(Expr.Case decision)
        {
            if (decision.Value is not Expr.Variable input
                || decision.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.List { Items: [Pattern.Variable head], Tail: null }],
                    Body: Expr.Variable selected
                },
                { Guard: null, Patterns: [Pattern.Variable fallback], Body: Expr.Variable unchanged }]
                || head.Name == VariableScopeNames.Wildcard || head.Name == input.Name || selected.Name != head.Name
                || variables.ContainsKey(head.Name)
                || (fallback.Name != VariableScopeNames.Wildcard
                    && (fallback.Name == input.Name || variables.ContainsKey(fallback.Name)))
                || unchanged.Name != (fallback.Name == VariableScopeNames.Wildcard ? input.Name : fallback.Name))
            {
                return false;
            }

            return true;
        }

        private void EmitSingletonUnwrap()
        {
            int done = Label();
            owner.Op(IsNonemptyList, LabelTag, done);
            owner.Operand(XRegisterTag, 0);
            owner.Op(GetList, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            owner.Operand(XRegisterTag, 2);
            owner.EmitNilTest(XRegisterTag, 2, done);
            owner.MoveRegister(
                XRegisterTag,
                1,
                XRegisterTag,
                0
            );
            Mark(done);
        }

        private void EmitCaseResult(Expr body, int? guardFailure, (int First, int Second)? destinations)
        {
            if (destinations is not { } slots)
            {
                Expression(body, guardFailure);

                return;
            }

            if (body is Expr.Literal { Value: TupleTerm { Items: [var first, var second] } })
            {
                owner.EmitConstant(first, slots.First, YRegisterTag);
                owner.EmitConstant(second, slots.Second, YRegisterTag);

                return;
            }

            var tuple = (Expr.Tuple)body;
            StoreCaseMember(tuple.Items[0], slots.First);
            StoreCaseMember(tuple.Items[1], slots.Second);
        }

        private void StoreCaseMember(Expr expression, int destination)
        {
            if (expression is Expr.Variable variable && variables.TryGetValue(variable.Name, out int source))
            {
                owner.MoveRegister(
                    YRegisterTag,
                    source,
                    YRegisterTag,
                    destination
                );
            }
            else if (AttributeLiteral.TryNormalizeConstant(expression, out Term literal))
            {
                owner.EmitConstant(literal, destination, YRegisterTag);
            }
            else
            {
                Expression(expression);
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    YRegisterTag,
                    destination
                );
            }
        }

        private bool TryBindDecodedResult(Expr.Match match) =>
            match.Pattern is Pattern.Variable destination
            && destination.Name != VariableScopeNames.Wildcard && !variables.ContainsKey(destination.Name)
            && (TryBindDecodedEnum(destination.Name, match.Value) || TryBindDecodedRange(destination.Name, match.Value));

        private static Expr FoldLiteralMatch(Expr expression) =>
            expression is Expr.Match
            {
                Pattern: Pattern.Literal { Value: Atom or Integer } pattern,
                Value: Expr.Literal literal
            } && pattern.Value.Equals(literal.Value)
                ? literal
                : expression;

        private static Expr UnwrapWildcardMatch(Expr value)
        {
            while (value is Expr.Match { Pattern: Pattern.Variable { Name: VariableScopeNames.Wildcard } } match)
            {
                value = match.Value;
            }

            return value;
        }


        private void Match(Expr.Match match, int? guardFailure, bool returnValue)
        {
            if (match.Pattern is Pattern.Variable { Name: VariableScopeNames.Wildcard })
            {
                if (returnValue)
                {
                    Expression(match.Value, guardFailure);
                }
                else
                {
                    Discard(match.Value, guardFailure);
                }

                return;
            }

            if (FoldLiteralMatch(match) is Expr.Literal literal)
            {
                if (returnValue)
                {
                    owner.EmitConstant(literal.Value, 0);
                }

                return;
            }

            if (guardFailure is null && ReadCheckedListBinding(match) is { } binding
                && variables.TryGetValue(binding.Input.Name, out int input)
                && !variables.ContainsKey(binding.Alias.Name) && !deferredPairMembers.ContainsKey(binding.Alias.Name))
            {
                Match(binding.Check, null, returnValue: false);
                variables.Add(binding.Alias.Name, input);
                if (returnValue)
                {
                    Load(input);
                }

                return;
            }

            if (guardFailure is null && !returnValue
                && (TryBindConstructedTuple(match) || TryBindMixedConstructedCasePair(match) || TryBindDecodedResult(match)))
            {
                return;
            }

            if (guardFailure is null && !returnValue
                && match.Pattern is Pattern.Tuple { Items: [Pattern.Variable first, Pattern.Variable second] }
                && DistinctBindings(first, second)
                && !variables.ContainsKey(first.Name) && !variables.ContainsKey(second.Name)
                && CanBindExactPair(match.Value, first.Name, second.Name)
                && ReturnsTuple(
                    match.Value,
                    2,
                    [],
                    exact: true
                ))
            {
                if (match.Value is Expr.Case { Clauses.Count: 2 } decision
                    && decision.Clauses.All(clause => !AttributeLiteral.TryNormalizeConstant(clause.Body, out _)))
                {
                    int firstSlot = Slot();
                    int secondSlot = Slot();
                    EmitCase(decision, null, (firstSlot, secondSlot));
                    variables.Add(first.Name, firstSlot);
                    variables.Add(second.Name, secondSlot);
                }
                else
                {
                    Expression(match.Value);
                    BindExactPair(first, second);
                }

                return;
            }

            if (guardFailure is null && TryEmitRegisterTaggedMatch(match))
            {
                return;
            }

            if (guardFailure is null && !returnValue && TryBindConstructedBlockTuple(match))
            {
                return;
            }

            MatchValue(match, ValueSlot(match.Value, guardFailure), returnValue);
        }

        private bool TryBindMixedConstructedCasePair(Expr.Match match)
        {
            if (owner.ModuleOptimizationDisabled || !owner.SsaTypeInferenceEnabled
                || match is not
                {
                    Pattern: Pattern.Tuple { Items: [Pattern.Variable first, Pattern.Variable second] },
                    Value: Expr.Case { Clauses.Count: 2 } decision
                }
                || !DistinctBindings(first, second)
                || variables.ContainsKey(first.Name) || variables.ContainsKey(second.Name)
                || deferredPairMembers.ContainsKey(first.Name) || deferredPairMembers.ContainsKey(second.Name)
                || decision.Value is not Expr.Variable && !CanUseCheckedRecordListPairSelector(decision)
                || !CanJoinMixedConstructedCasePair(decision, first.Name, second.Name))
            {
                return false;
            }

            // Each successful arm produces this same constructor. Its members
            // can join as values before the two fresh source bindings enter scope.
            int firstSlot = Slot();
            int secondSlot = Slot();
            if (!TryEmitCountingListPair(decision, firstSlot, secondSlot))
            {
                EmitCase(decision, null, (firstSlot, secondSlot));
            }
            variables.Add(first.Name, firstSlot);
            variables.Add(second.Name, secondSlot);

            return true;
        }

        private static bool CanJoinMixedConstructedCasePair(Expr.Case decision, string first, string second) =>
            decision.Clauses.Count(branch => AttributeLiteral.TryNormalizeConstant(branch.Body, out _)) == 1
            && decision.Clauses.All(clause =>
                clause.Guard is null && clause.Patterns.Count == 1
                && CanBindExactPair(clause.Patterns[0], first, second)
                && (clause.Body is Expr.Literal { Value: TupleTerm { Items.Count: 2 } }
                    || clause.Body is Expr.Tuple { Items.Count: 2 }
                        && LocalFunctionEntries.Walk(clause.Body).All(expression => expression is
                            Expr.Tuple or Expr.Block or Expr.Call or Expr.Variable or Expr.Literal or Expr.List or Expr.Bits
                            or Expr.Binary { Operator: ErlangOperators.Plus or ErlangOperators.Minus or ErlangOperators.Multiply })));

        private bool TryBindConstructedTuple(Expr.Match match)
        {
            if (match is not { Pattern: Pattern.Tuple pattern, Value: Expr.Tuple tuple }
                || pattern.Items.Count != tuple.Items.Count
                || pattern.Items.Any(item => item is not Erlang.Pattern.Variable)
                || !DistinctBindings(pattern.Items.Cast<Pattern.Variable>().ToArray()))
            {
                return false;
            }

            var fields = pattern.Items.Cast<Pattern.Variable>().ToArray();
            if (fields.Any(field => variables.ContainsKey(field.Name) || deferredPairMembers.ContainsKey(field.Name))
                || tuple.Items.Any(item => !IsPreparedOperand(item)
                    && !(item is Expr.Call { DynamicRemote: false } call && HasSimpleDecodeArguments(call))))
            {
                return false;
            }

            // Evaluate the complete right-hand side before adding any bindings.
            // A tuple of this arity always matches distinct, fresh variables.
            int[] values = Values(tuple.Items, null);
            for (int index = 0; index < fields.Length; index++)
            {
                variables.Add(fields[index].Name, values[index]);
            }

            return true;
        }

        private void MatchValue(Expr.Match match, int matched, bool returnValue)
        {
            if (match.Pattern is Pattern.Variable variable
                && (variable.Name == VariableScopeNames.Wildcard || !variables.ContainsKey(variable.Name)))
            {
                Pattern(variable, matched, 0);
                if (returnValue)
                {
                    Load(matched);
                }

                return;
            }

            int failure = Label();
            int done = Label();
            if (match.Pattern is BitPattern bits
                && (guardedBinaryMatches.Contains(match) || match.Value is Expr.Bits && bits.Segments is
                    [
                    {
                        Specification:
                        {
                            Type: BitSegmentTypes.Integer,
                            Signed: false,
                            Endian: BitByteOrders.Big,
                            Unit: BitSyntaxDefaults.BitStringUnit,
                            Size: Expr.Variable
                        }
                    }]))
            {
                // Successful bit construction proves the input kind, regardless of its size.
                // The integer extraction and exhaustion checks still branch to badmatch.
                EmitFixedBitPattern(
                    bits,
                    matched,
                    failure,
                    knownBinary: true
                );
            }
            else
            {
                Pattern(
                    match.Pattern,
                    matched,
                    failure,
                    properListValue: match.Pattern is Pattern.List && IsProperListSelector(match.Value)
                );
            }

            if (returnValue)
            {
                Load(matched);
            }
            JumpTo(done);
            Mark(failure);
            Load(matched);
            owner.EmitArithmeticLine(match.SourceLine, ref location);
            owner.Op(BadMatch, XRegisterTag, 0);
            Mark(done);
        }

        private sealed record DecodedEnum(
            Expr.Call Call,
            Atom Tag,
            string Fallback,
            SortedDictionary<int, Atom> Alternatives
        );

        private DecodedEnum? ReadDecodedEnum(Expr value)
        {
            if (value is not Expr.Case { Value: Expr.Call { Module: null, DynamicRemote: false } call } decision
                || decision.Clauses.Count < 3
                || !HasSimpleDecodeArguments(call)
                || decision.Clauses[^1] is not
                {
                    Guard: null, Patterns: [Pattern.Variable fallback],
                    Body: Expr.Tuple { Items: [Expr.Literal { Value: Atom tag }, Expr.Variable payload] }
                }
                || fallback.Name == VariableScopeNames.Wildcard || variables.ContainsKey(fallback.Name)
                || fallback.Name != payload.Name)
            {
                return null;
            }

            return ReadDecodedAlternatives(decision) is { } alternatives
                ? new(
                    call,
                    tag,
                    fallback.Name,
                    alternatives
                )
                : null;
        }

        private static SortedDictionary<int, Atom>? ReadDecodedAlternatives(Expr.Case decision)
        {
            var alternatives = new SortedDictionary<int, Atom>();
            foreach (Clause clause in decision.Clauses.SkipLast(1))
            {
                if (clause is not
                    {
                        Guard: null, Patterns: [Pattern.Literal { Value: Integer key }],
                        Body: Expr.Literal { Value: Atom atom }
                    }
                    || key.Value < int.MinValue || key.Value > int.MaxValue || !alternatives.TryAdd((int)key.Value, atom))
                {
                    return null;
                }
            }

            return alternatives;
        }

        private bool TryBindDecodedEnum(
            string destination,
            Expr value,
            Action<Expr.Call>? emitCall = null,
            int? resultSlot = null
        )
        {
            if (ReadDecodedEnum(value) is not { } decoded)
            {
                return false;
            }

            if (emitCall is null)
            {
                Expression(decoded.Call);
            }
            else
            {
                emitCall(decoded.Call);
            }
            int result = resultSlot ?? Slot();
            variables.Add(destination, result);
            EmitDecodedEnum(decoded, result);

            return true;
        }

        private void EmitDecodedEnum(
            DecodedEnum decoded,
            int result,
            int destination = YRegisterTag,
            int? join = null,
            int? tail = null,
            Atom? outerTag = null
        )
        {
            var labels = decoded.Alternatives.Reverse().Select(branch => (branch.Key, branch.Value, Label: Label())).ToArray();
            int otherwise = Label();
            int done = outerTag is not null ? 0 : join ?? Label();
            owner.instructions.WriteByte(SelectValue);
            EmitRangeResultOperand((InferPairFacts(decoded.Call) & PairFacts.Integer) != 0);
            owner.Operand(LabelTag, otherwise);
            owner.instructions.WriteByte(ExtendedListOperand);
            owner.Operand(BeamWire.UnsignedTag, labels.Length * 2);
            foreach (var branch in labels.Reverse())
            {
                owner.Operand(BeamWire.IntegerTag, branch.Key);
                owner.Operand(LabelTag, branch.Label);
            }
            foreach (var branch in labels)
            {
                Mark(branch.Label);
                if (outerTag is not null)
                {
                    owner.EmitConstant(Term.Tuple(outerTag, branch.Value), 0);
                    owner.EmitFrameReturn(0);
                    continue;
                }

                if (tail.HasValue)
                {
                    owner.MoveRegister(
                        YRegisterTag,
                        tail.Value,
                        XRegisterTag,
                        0
                    );
                }

                owner.EmitConstant(branch.Value, result, destination);
                JumpTo(done);
            }
            Mark(otherwise);
            if (outerTag is not null)
            {
                EmitTaggedRegisterResult(decoded.Tag, additionalHeapWords: 3);
                EmitTaggedValue(outerTag, 0, 0);
                owner.EmitFrameReturn(0);

                return;
            }

            EmitTaggedRegisterResult(decoded.Tag);
            if (destination == YRegisterTag)
            {
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    YRegisterTag,
                    result
                );
            }

            if (tail.HasValue)
            {
                owner.MoveRegister(
                    YRegisterTag,
                    tail.Value,
                    XRegisterTag,
                    0
                );
            }

            if (join.HasValue)
            {
                JumpTo(done);
            }
            else
            {
                Mark(done);
            }
        }

        private bool TryEmitTerminalDecodedRange(FunctionDefinition function)
        {
            if (function.Clauses is not
                [
                {
                    Guard: null, Patterns: [Pattern.Variable input, Pattern.Variable tags],
                    Body: Expr.Block
                    {
                        Body: Expr.Sequence
                        {
                            Items:
                        [Expr.Match
                        {
                            Pattern: Pattern.Variable result, Value: Expr.Call
                            { Module: null, DynamicRemote: false, Arguments: [Expr.Variable first, Expr.Variable second] } call
                        },
                         Expr.If test]
                        }
                    }
                }
                ]
                || !DistinctBindings(input, tags, result)
                || first.Name != input.Name || second.Name != tags.Name
                || !entries.ContainsKey((call.Function, 2))
                || ReadTaggedBranchRange(test, result.Name) is not { } range)
            {
                return false;
            }

            owner.Op(Allocate, BeamWire.UnsignedTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.EmitCallLine(call, location);
            Call(call.Module, call.Function, 2);
            int failure = Label();
            EmitRangeTests(call, range, failure);
            owner.EmitFrameReturn(0);

            Mark(failure);
            var previous = CallLocation(call, location);
            var exitLocation = CallLocation(range.Exit, previous);
            EmitRangeExit(range, exitLocation == previous ? null : exitLocation, 0);

            return true;
        }

        private bool TryBindDecodedRange(
            string destination,
            Expr value,
            Action<Expr.Call>? emitCall = null,
            int? resultSlot = null
        )
        {
            if (value is not Expr.Block
                {
                    Body: Expr.Sequence
                    { Items: [Expr.Match { Pattern: Pattern.Variable number, Value: Expr.Call call }, Expr.If test] }
                }
                || number.Name == VariableScopeNames.Wildcard || variables.ContainsKey(number.Name)
                || !HasSimpleDecodeArguments(call)
                || ReadTaggedBranchRange(test, number.Name) is not { } range)
            {
                return false;
            }

            if (emitCall is null)
            {
                Expression(call);
            }
            else
            {
                emitCall(call);
            }
            int result = SaveDecodedResult(resultSlot);
            variables.Add(number.Name, result);
            if (destination != number.Name)
            {
                variables.Add(destination, result);
            }

            int failure = emitCall is null ? Label() : decoderRangeLabel ?? Label();
            if (emitCall is not null)
            {
                decoderRangeLabel--;
            }
            EmitRangeTests(call, range, failure);
            if (emitCall is not null)
            {
                decoderRangeFailures.Add((failure, range, CallLocation(range.Exit, CallLocation(call, location))));

                return true;
            }

            int done = Label();
            JumpTo(done);
            Mark(failure);
            owner.EmitConstant(range.Reason, 0);
            owner.EmitCallLine(range.Exit, CallLocation(call, location));
            Call(range.Exit.Module, range.Exit.Function, 1);
            Mark(done);

            return true;
        }

        private static bool HasSimpleDecodeArguments(Expr.Call call) =>
            call.Arguments.All(argument => argument is Expr.Variable || AttributeLiteral.TryNormalizeConstant(argument, out _));

        private static bool CanBindExactPair(Expr value, string first, string second) => value switch
        {
            Expr.Call call => call.Arguments.All(argument => argument is Expr.Variable
                || AttributeLiteral.TryNormalizeConstant(argument, out _)),
            Expr.Case { Value: Expr.Variable } decision => decision.Clauses.All(branch =>
                branch.Guard is null && branch.Patterns.All(pattern => CanBindExactPair(pattern, first, second))
                && branch.Body is Expr.Tuple
                && LocalFunctionEntries.Walk(branch.Body).All(expression => expression is
                    Expr.Tuple or Expr.Block or Expr.Call or Expr.Variable or Expr.Literal or Expr.List or Expr.Bits)),
            _ => false
        };

        private static bool CanBindExactPair(Pattern pattern, string first, string second) => pattern switch
        {
            Pattern.Variable variable => variable.Name != first && variable.Name != second,
            Pattern.Tuple tuple => tuple.Items.All(item => CanBindExactPair(item, first, second)),
            AliasPattern alias => CanBindExactPair(alias.Left, first, second) && CanBindExactPair(alias.Right, first, second),
            Pattern.List list => list.Items.All(item => CanBindExactPair(item, first, second))
                && (list.Tail is null || CanBindExactPair(list.Tail, first, second)),
            Pattern.Literal { } => true,
            _ => false
        };

        private void BindExactPair(Pattern.Variable first, Pattern.Variable second)
        {
            owner.EmitTupleElement(0, 1);
            owner.EmitTupleElement(1, 0);
            int firstSlot = Slot();
            int secondSlot = Slot();
            variables.Add(first.Name, firstSlot);
            variables.Add(second.Name, secondSlot);
            owner.MoveRegister(
                XRegisterTag,
                1,
                YRegisterTag,
                firstSlot
            );
            owner.MoveRegister(
                XRegisterTag,
                0,
                YRegisterTag,
                secondSlot
            );
        }

        private bool IsTailBooleanCase(Expr.Case expression) =>
            IsBooleanCase(expression) && expression.Clauses.All(clause =>
                ReadEntryCaseExternalTail(clause.Body) is not null
                || clause.Body is Expr.Call { Module: null, DynamicRemote: false } call
                    && entries.ContainsKey((call.Function, call.Arguments.Count))
                    && call.Arguments.All(argument => argument is Expr.Variable { }
                        || AttributeLiteral.TryNormalizeConstant(argument, out _)));

        private BeamSourceLocation LoadCaseTailArguments(IReadOnlyList<Expr> arguments)
        {
            if (!arguments.All(argument => argument is Expr.Variable variable
                && variables.ContainsKey(variable.Name) && !deferredPairMembers.ContainsKey(variable.Name)))
            {
                return LoadCallArguments(arguments, null, orderSimpleOperands: true);
            }

            var moves = arguments.Cast<Expr.Variable>()
                .Select((argument, destination) => (Source: variables[argument.Name], Destination: destination));
            foreach (var (source, destination) in moves.OrderBy(move => move.Source))
            {
                Load(source, destination);
            }

            return location;
        }

        private void EmitCaseExternalTail(Expr.Call call, string module)
        {
            var argumentLocation = LoadCaseTailArguments(call.Arguments);
            MarkValueMapDefault(call, call);
            owner.EmitCallLine(call, argumentLocation);
            owner.Op(TailExternalCallWithFrame, BeamWire.UnsignedTag, call.Arguments.Count);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(module, call.Function, call.Arguments.Count));
            owner.Operand(BeamWire.UnsignedTag, frameSize);
        }

        private static bool IsBooleanCase(Expr.Case expression) => expression.Clauses is [
        { Guard: null, Patterns: [Pattern.Literal { Value: Atom { Name: "true" } }] },
        { Guard: null, Patterns: [Pattern.Literal { Value: Atom { Name: "false" } }] }
            ] or [
            { Guard: null, Patterns: [Pattern.Literal { Value: Atom { Name: "false" } }] },
            { Guard: null, Patterns: [Pattern.Literal { Value: Atom { Name: "true" } }] }
            ];

        private bool TryEmitCaseCallClearingFrame(Expr body)
        {
            if (frameSize == 0 || body is not Expr.Call
                {
                    Module: not null and not ErlangModuleNames.Module, DynamicRemote: false,
                    Arguments: [Expr.Call
                    {
                        Module: not null and not ErlangModuleNames.Module, DynamicRemote: false,
                        Arguments: [Expr.Variable input, var constant]
                    } inner]
                } outer
                || !variables.ContainsKey(input.Name) || deferredPairMembers.ContainsKey(input.Name)
                || !AttributeLiteral.TryNormalizeConstant(constant, out _))
            {
                return false;
            }

            var argumentLocation = LoadCallArguments(inner.Arguments, null, orderSimpleOperands: true);
            // The selected branch and its tail continuation no longer read the frame.
            EmitFrameInitialization(0, frameSize);
            owner.EmitCallLine(inner, argumentLocation);
            Call(inner.Module, inner.Function, 2);
            owner.EmitCallLine(outer, CallLocation(inner, argumentLocation));
            Call(outer.Module, outer.Function, 1);

            return true;
        }

        // v3_core uses the case expression's annotation on its synthetic failure clause.
        private BeamSourceLocation? CaseSourceLocation(Expr.Case decision) =>
            decision.SourceLine == 0 ? null : new(decision.PreprocessorFile ?? location.File, decision.SourceLine);

        private void EmitBooleanCaseFailure(int label, BeamSourceLocation? failureLocation)
        {
            Mark(label);
            EmitCaseEnd(failureLocation);
        }

        private void EmitCaseEnd(BeamSourceLocation? failureLocation)
        {
            if (failureLocation is { } source)
            {
                owner.EmitLine(source);
            }
            owner.Op(CaseEnd, XRegisterTag, 0);
        }

        private Expr.Case? ReadTerminalAtomCase(Expr.Case decision, IEnumerable<string> bindings)
        {
            var names = bindings.ToHashSet(StringComparer.Ordinal);
            var keys = new HashSet<string>(StringComparer.Ordinal);
            bool hasTail = false;
            var branches = new List<Clause>();
            foreach (Clause branch in decision.Clauses)
            {
                if (branch is not { Guard: null, Patterns: [Pattern.Literal { Value: Atom key }] }
                    || !keys.Add(key.Name))
                {
                    return null;
                }

                Expr body = branch.Body;
                if (branch.Body is Expr.Case
                    {
                        Value: Expr.Call { Module: null, DynamicRemote: false } call,
                        Clauses: [
                        {
                            Guard: null, Patterns: [Pattern.Tuple
                            {
                                Items: [
                                Pattern.Literal { Value: Atom tag }, Pattern.Variable payload
                            ]
                            }], Body: Expr.Tuple
                            {
                                Items: [
                                Expr.Literal { Value: Atom returnedTag }, Expr.Variable returnedPayload
                            ]
                            }
                        },
                        { Guard: null, Patterns: [Pattern.Variable fallback], Body: Expr.Variable returnedFallback }
                        ]
                    }
                    && tag.Name == returnedTag.Name && payload.Name == returnedPayload.Name
                    && fallback.Name == returnedFallback.Name
                    && payload.Name != VariableScopeNames.Wildcard && fallback.Name != VariableScopeNames.Wildcard
                    && !names.Contains(payload.Name) && !names.Contains(fallback.Name))
                {
                    body = call;
                }

                var available = names;
                Expr tail = body;
                if (body is Expr.Sequence { Items.Count: > 1 } sequence)
                {
                    available = new HashSet<string>(names, StringComparer.Ordinal);
                    foreach (Expr item in sequence.Items.SkipLast(1))
                    {
                        if (item is not Expr.Match { Pattern: Pattern.Variable variable, Value: var value }
                            || variable.Name == VariableScopeNames.Wildcard
                            || !CanPrepareTerminalAtomArgument(value, available)
                            || !available.Add(variable.Name))
                        {
                            return null;
                        }
                    }

                    tail = sequence.Items[^1];
                }

                if (tail is Expr.Call { Module: null, DynamicRemote: false } local
                    && entries.ContainsKey((local.Function, local.Arguments.Count))
                    && local.Arguments.All(argument => CanPrepareTerminalAtomArgument(argument, available)))
                {
                    hasTail = true;
                }
                else if (body is not Expr.Literal && (body is not Expr.Variable returned || !names.Contains(returned.Name)))
                {
                    return null;
                }
                branches.Add(branch with { Body = body });
            }

            return hasTail && branches.Count >= 2 ? decision with { Clauses = branches } : null;
        }

        private static bool CanPrepareTerminalAtomArgument(Expr argument, HashSet<string> names) =>
            AttributeLiteral.TryNormalizeConstant(argument, out _) || argument switch
            {
                Expr.Variable variable => variable.Name != VariableScopeNames.Wildcard && names.Contains(variable.Name),
                Expr.Tuple tuple => tuple.Items.All(item => CanPrepareTerminalAtomArgument(item, names)),
                Expr.List list => list.Items.All(item => CanPrepareTerminalAtomArgument(item, names))
                    && (list.Tail is null || CanPrepareTerminalAtomArgument(list.Tail, names)),
                Expr.Call { DynamicRemote: false } call =>
                    call.Arguments.All(item => CanPrepareTerminalAtomArgument(item, names)),
                Expr.Unary unary => CanPrepareTerminalAtomArgument(unary.Operand, names),
                Expr.Binary binary => CanPrepareTerminalAtomArgument(binary.Left, names)
                    && CanPrepareTerminalAtomArgument(binary.Right, names),
                _ => false
            };

        private static Term? ReadExactPredicate(Expr.Case expression)
        {
            return expression.Clauses is [
            {
                Guard: null, Patterns: [var pattern],
                Body: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }
            },
            {
                Guard: null, Patterns: [Pattern.Variable { Name: VariableScopeNames.Wildcard }],
                Body: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.False } }
            }
            ] ? ReadClosedPattern(pattern) : null;
        }

        // A direct call can be planned before the selector enters the general
        // case emitter. Feed its comparison through the same entry-call logic.
        private bool TryEmitEntryPredicate(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure
                || function.Clauses is not [{ Guard: null, Body: Expr.Case { Value: Expr.Call producer } choice } clause]
                || ReadExactPredicate(choice) is not { } constant)
            {
                return false;
            }

            var predicate = new Expr.Binary(ErlangOperators.ExactEqual, producer, new Expr.Literal(constant));

            return TryEmitEntryCallComparison(clause with { Body = predicate });
        }

        private void EmitExactPredicate(Term key)
        {
            owner.Op(BifTwo, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, ErlangOperators.ExactEqual, 2));
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(key);
            owner.Operand(XRegisterTag, 0);
        }

        private bool TryCaseSelection(
            Expr.Case expression,
            int? input,
            bool returnResult,
            bool reuseBranchSlots,
            Expr[]? branchContinuation,
            List<(int Label, BeamSourceLocation? Location)>? deferredBooleanFailures,
            (int True, int False)? reservedBooleanLabels,
            bool preparedInput,
            bool terminalAtomTails = false,
            List<(int Position, int? Source)>? ownedResult = null
        )
        {
            // beam_ssa_opt:redundant_br. The selector is already evaluated.
            // Exact comparison is total and produces the value on both
            // edges. A guard, effect, binding or continuation needs its edge.
            if (input is null && branchContinuation is null && ownedResult is null
                && reservedBooleanLabels is null && deferredBooleanFailures is null
                && !owner.ModuleOptimizationDisabled && owner.SsaTypeInferenceEnabled
                && ReadExactPredicate(expression) is { } matchedConstant)
            {
                EmitExactPredicate(matchedConstant);
                if (returnResult)
                {
                    owner.EmitFrameReturn(frameSize);
                }

                return true;
            }

            bool booleanPair = IsBooleanCase(expression);
            var fallback = expression.Clauses[^1].Patterns is [Pattern.Variable final] ? final : null;
            bool directAtomCall = !preparedInput && !booleanPair && !owner.ModuleOptimizationDisabled
                && owner.SsaTypeInferenceEnabled && owner.receiveScratchRegisters is null
                && expression.Value is Expr.Call { DynamicRemote: false };
            bool unmatchedAtoms = (preparedInput || directAtomCall) && fallback is null && expression.Clauses.Count >= 2
                && expression.Clauses.All(clause => clause is { Guard: null, Patterns: [Pattern.Literal { Value: Atom }] });
            if (!booleanPair && !unmatchedAtoms && (expression.Clauses.Count < 3 || expression.Clauses[^1].Guard is not null
                || fallback is null || fallback.Name != VariableScopeNames.Wildcard && variables.ContainsKey(fallback.Name)))
            {
                return false;
            }
            bool tuple = expression.Clauses[0].Patterns is [Pattern.Tuple _];
            var keys = new HashSet<Term>();
            var branches = new List<(Term Key, Pattern.Variable? Field, Expr Body)>();
            foreach (Clause clause in expression.Clauses.SkipLast(booleanPair || unmatchedAtoms ? 0 : 1))
            {
                if (clause is not { Guard: null, Patterns: [var pattern] })
                {
                    return false;
                }
                var key = pattern as Pattern.Literal;
                Pattern.Variable? field = null;
                if (tuple && pattern is Pattern.Tuple { Items: [Pattern.Literal tag, Pattern.Variable variable] })
                {
                    key = tag;
                    field = variable;
                }
                if (tuple && field is null || key?.Value is not (Atom or Integer)
                    || key.Value is Integer integer && (integer.Value < int.MinValue || integer.Value > int.MaxValue)
                    || branches.Count != 0 && branches[0].Key.GetType() != key.Value.GetType()
                    || !keys.Add(key.Value)
                    || field is not null && field.Name != VariableScopeNames.Wildcard && variables.ContainsKey(field.Name))
                {
                    return false;
                }
                branches.Add((key.Value, field, clause.Body));
            }

            branches.Sort((left, right) => TermOrder.Compare(left.Key, right.Key, exact: true));
            if (tuple && returnResult && input is null && branchContinuation is null
                && fallback is { Name: not VariableScopeNames.Wildcard }
                && TryEmitSizeCheckedTaggedChoice(branches, fallback.Name, expression.Clauses[^1].Body))
            {
                return true;
            }
            var direct = branches.Select(branch => ReadDirectTaggedBranch(branch.Field, branch.Body, returnResult)).ToArray();
            bool sharedPayload = direct.Any(branch => branch.HasValue);
            bool keepTupleInX0 = tuple && input is null && fallback?.Name == VariableScopeNames.Wildcard;
            if (input is int saved)
            {
                Load(saved);
            }
            else if (!sharedPayload && fallback is { Name: not VariableScopeNames.Wildcard })
            {
                input = Save();
            }
            bool knownListBoolean = booleanPair && expression.Value is Expr.Call
                && HasProvenBooleanResult(expression.Value);
            bool exhaustiveBoolean = booleanPair && (knownListBoolean
                || deferredBooleanFailures is null && reservedBooleanLabels is null
                    && (IsExhaustiveLocalBooleanSelector(expression.Value)
                        || input.HasValue && IsExhaustiveBoundLocalBooleanSelector(expression)));
            bool tailBoolean = booleanPair && returnResult && IsTailBooleanCase(expression);
            // SSA reverse postorder visits independent boolean arms before their failure block.
            bool orderedBooleanLabels = booleanPair && preparedInput && expression.Value is Expr.Call
                && branchContinuation is null && deferredBooleanFailures is null && reservedBooleanLabels is null
                && branches.All(branch => LocalFunctionEntries.Walk(branch.Body).All(node => node is
                    Expr.Call or Expr.Sequence or Expr.Tuple or Expr.List or Expr.Literal or Expr.Variable or Expr.Block));
            bool orderedForwarded = tuple && preparedInput && returnResult && input is null
                && branchContinuation is null && fallback is { Name: not VariableScopeNames.Wildcard }
                && ReadTaggedFallbackCall(fallback, expression.Clauses[^1].Body) is not null
                && branches.All(branch => branch.Field is { } field && branch.Body is Expr.Tuple
                {
                    Items: [Expr.Literal { Value: Atom }, var value]
                } && ReadDecodeCall(value, field.Name, allowRemote: true) is { Convert: null });
            bool orderedLabels = terminalAtomTails || tailBoolean || orderedForwarded
                || returnResult && direct.All(branch => branch.HasValue);
            bool deferredContinuation = booleanPair && !returnResult && deferredBooleanFailures is not null;
            int otherwise = exhaustiveBoolean || orderedLabels || orderedBooleanLabels || deferredContinuation ? 0 : Label();
            int done = returnResult || orderedBooleanLabels || deferredContinuation ? 0 : Label();
            var labels = new int[branches.Count];
            int[]? sharedTails = terminalAtomTails ? FindSharedAtomTails(branches.Select(branch => branch.Body).ToArray()) : null;
            for (int index = labels.Length - 1; index >= 0; index--)
            {
                if (sharedTails is not null && sharedTails[index] != index)
                {
                    continue;
                }

                labels[index] = reservedBooleanLabels is { } reserved
                    ? index == 0 ? reserved.False : reserved.True
                    : Label();
                if (orderedLabels && direct[index]?.Range is not null)
                {
                    Label();
                }
            }
            if (sharedTails is not null)
            {
                for (int index = 0; index < labels.Length; index++)
                {
                    labels[index] = labels[sharedTails[index]];
                }
            }

            if (deferredContinuation || orderedBooleanLabels && !returnResult)
            {
                done = Label();
            }
            if (!exhaustiveBoolean && (orderedLabels || orderedBooleanLabels || deferredContinuation))
            {
                otherwise = Label();
            }
            if (tuple)
            {
                owner.EmitTupleCheck(0, 2, otherwise);
                owner.EmitTupleElement(0, sharedPayload || keepTupleInX0 ? 1 : 0);
                if (sharedPayload)
                {
                    owner.EmitTupleElement(1, 2);
                }
            }
            int selectorRegister = sharedPayload || keepTupleInX0 ? 1 : 0;
            if (exhaustiveBoolean)
            {
                // The false branch is the only possible rejecting value of this call.
                owner.Op(ExactEqualTest, LabelTag, labels[0]);
                owner.Operand(XRegisterTag, selectorRegister);
                owner.LiteralOperand(branches[1].Key);
            }
            else
            {
                owner.Op(SelectValue, XRegisterTag, selectorRegister);
                owner.Operand(LabelTag, otherwise);
                owner.instructions.WriteByte(ExtendedListOperand);
                owner.Operand(BeamWire.UnsignedTag, branches.Count * 2);
                for (int index = 0; index < branches.Count; index++)
                {
                    owner.LiteralOperand(branches[index].Key);
                    owner.Operand(LabelTag, labels[index]);
                }
            }
            int selectorLineCount = owner.lineInstructions;
            var original = variables;
            int fieldSlot = branches.Where((_, index) => direct[index] is null)
                .Any(branch => branch.Field is { Name: not VariableScopeNames.Wildcard }) ? Slot() : -1;
            int branchBase = nextSlot;
            int branchLimit = branchBase;
            for (int index = branches.Count - 1; index >= 0; index--)
            {
                if (sharedTails is not null && sharedTails[index] != index)
                {
                    continue;
                }

                Mark(labels[index]);
                variables = new(original, StringComparer.Ordinal);
                nextSlot = branchBase;
                var branch = branches[index];
                if (terminalAtomTails && branch.Body is Expr.Call or Expr.Sequence)
                {
                    TailLocal(branch.Body, reuseCallSlots: true, caseTail: true);
                    branchLimit = Math.Max(branchLimit, nextSlot);
                    continue;
                }
                if (terminalAtomTails && branch.Body is Expr.Literal literal && literal.Value.Equals(branch.Key))
                {
                    owner.EmitFrameReturn(frameSize);
                    continue;
                }
                if (tailBoolean)
                {
                    if (ReadEntryCaseExternalTail(branch.Body) is { } tail)
                    {
                        EmitCaseExternalTail(tail.Call, tail.Module);
                    }
                    else
                    {
                        TailLocal(branch.Body, caseTail: true);
                    }
                    branchLimit = Math.Max(branchLimit, nextSlot);
                    continue;
                }
                if (direct[index] is { } call)
                {
                    EmitDirectTaggedBranch(
                        call.Tag,
                        call.Call,
                        call.Argument,
                        call.Conversion,
                        call.Range,
                        orderedLabels ? labels[index] + 1 : null
                    );
                    RecordOwnedCaseResult(ownedResult);
                }
                else
                {
                    if (branch.Field is { Name: not VariableScopeNames.Wildcard } bound)
                    {
                        if (sharedPayload)
                        {
                            owner.MoveRegister(
                                XRegisterTag,
                                2,
                                YRegisterTag,
                                fieldSlot
                            );
                        }
                        else
                        {
                            owner.Op(GetTupleElement, keepTupleInX0 ? XRegisterTag : YRegisterTag, keepTupleInX0 ? 0 : input!.Value);
                            owner.Operand(BeamWire.UnsignedTag, 1);
                            owner.Operand(YRegisterTag, fieldSlot);
                        }
                        variables.Add(bound.Name, fieldSlot);
                    }
                    if (ownedResult is not null)
                    {
                        EmitOwnedCaseResult(branch.Body, ownedResult, branchContinuation);
                    }
                    else if ((booleanPair || unmatchedAtoms) && branchContinuation is not null)
                    {
                        EmitExportingBranch(branch.Body, [], branchContinuation: branchContinuation);
                    }
                    else if ((booleanPair || unmatchedAtoms) && reuseBranchSlots)
                    {
                        if (!booleanPair || deferredBooleanFailures is null || returnResult
                            || !TryEmitCaseCallClearingFrame(branch.Body))
                        {
                            Expr body = booleanPair && index == 0
                                ? ReuseRejectedSelectorSlot(expression.Value, branches[1].Body, branch.Body)
                                : branch.Body;
                            EmitReturnExpression(body, reuseCallSlots: true);
                        }
                    }
                    else
                    {
                        Expression(branch.Body);
                    }
                }
                branchLimit = Math.Max(branchLimit, nextSlot);
                if (direct[index]?.Range is not null)
                {
                    continue;
                }
                if (returnResult)
                {
                    owner.EmitFrameReturn(frameSize);
                }
                else if (!booleanPair || deferredBooleanFailures is null || index != 0)
                {
                    JumpTo(done);
                }
            }
            variables = new(original, StringComparer.Ordinal);
            nextSlot = branchBase;
            if (booleanPair && !exhaustiveBoolean)
            {
                if (CaseSourceLocation(expression) is { } source)
                {
                    owner.caseFailureLocations[otherwise] = source;
                }

                BeamSourceLocation? failureLocation = (tailBoolean || deferredBooleanFailures is not null && !returnResult
                        || orderedBooleanLabels && owner.lineInstructions != selectorLineCount)
                    && expression.Value is Expr.Call { SourceLine: not 0 } selector
                    ? CallLocation(selector, location) : null;
                if (failureLocation is null && branchContinuation is null
                    && expression.Value is Expr.Call { Module: null, DynamicRemote: false } local
                    && entries.ContainsKey((local.Function, local.Arguments.Count))
                    && owner.lineInstructions != selectorLineCount
                    && CaseSourceLocation(expression) is { } caseSource && owner.lastEmittedLine != caseSource)
                {
                    // The rejecting selector edge skips both arms and raises at the case keyword.
                    failureLocation = caseSource;
                }
                if (deferredBooleanFailures is null)
                {
                    EmitBooleanCaseFailure(otherwise, failureLocation);
                }
                else
                {
                    deferredBooleanFailures.Add((otherwise, failureLocation));
                }
            }
            else if (unmatchedAtoms && !exhaustiveBoolean)
            {
                BeamSourceLocation? failureLocation = directAtomCall ? CaseSourceLocation(expression)
                    : owner.lineInstructions != selectorLineCount
                        && expression.Value is Expr.Call { SourceLine: not 0 } selector
                        ? CallLocation(selector, location) : null;
                EmitBooleanCaseFailure(otherwise, failureLocation);
            }
            else if (!exhaustiveBoolean)
            {
                Mark(otherwise);
                Expr fallbackBody = expression.Clauses[^1].Body;
                if (input is not null || !TryEmitTaggedFallback(fallback!, fallbackBody))
                {
                    if (fallback is { Name: not VariableScopeNames.Wildcard } named)
                    {
                        // Tagged dispatch keeps X0 intact on its failure edge.
                        variables.Add(named.Name, input ?? Save());
                    }
                    if (ownedResult is not null)
                    {
                        EmitOwnedCaseResult(fallbackBody, ownedResult, branchContinuation);
                    }
                    else
                    {
                        Expression(fallbackBody);
                    }
                }
                else
                {
                    RecordOwnedCaseResult(ownedResult);
                }
                if (returnResult)
                {
                    owner.EmitFrameReturn(frameSize);
                }
            }
            nextSlot = Math.Max(branchLimit, nextSlot);
            if (!returnResult)
            {
                Mark(done);
            }
            variables = original;

            return true;
        }

        private static int[] FindSharedAtomTails(Expr[] bodies)
        {
            var representatives = new int[bodies.Length];
            for (int index = 0; index < bodies.Length; index++)
            {
                representatives[index] = index;
                if (bodies[index] is not Expr.Call call)
                {
                    continue;
                }

                for (int previous = 0; previous < index; previous++)
                {
                    if (bodies[previous] is Expr.Call other && call.Function == other.Function
                        && call.Arguments.Count == other.Arguments.Count
                        && call.Arguments.Zip(other.Arguments).All(pair => SameTailOperand(pair.First, pair.Second)))
                    {
                        representatives[index] = previous;
                        break;
                    }
                }
            }

            return representatives;

            static bool SameTailOperand(Expr left, Expr right) => left is Expr.Variable variable
                ? right is Expr.Variable other && variable.Name == other.Name
                : AttributeLiteral.TryNormalizeConstant(left, out Term value)
                    && AttributeLiteral.TryNormalizeConstant(right, out Term otherValue) && value.Equals(otherValue);
        }

        private bool TryEmitTaggedFallback(Pattern.Variable fallback, Expr body)
        {
            if (fallback.Name == VariableScopeNames.Wildcard)
            {
                return false;
            }
            if (body is Expr.Variable returned && returned.Name == fallback.Name)
            {
                return true;
            }
            if (ReadTaggedFallbackCall(fallback, body) is not { } tagged)
            {
                return false;
            }

            var (tag, call) = tagged;
            owner.EmitCallLine(call, location);
            Call(call.Module, call.Function, 1);
            EmitTaggedCallResult(tag, call);

            return true;
        }

        private (Atom Tag, Expr.Call Call)? ReadTaggedFallbackCall(Pattern.Variable fallback, Expr body) =>
            body is Expr.Tuple
            {
                Items: [Expr.Literal { Value: Atom tag }, Expr.Call
                {
                    Module: null, DynamicRemote: false, Arguments: [Expr.Variable payload]
                } call]
            }
            && payload.Name == fallback.Name && entries.ContainsKey((call.Function, 1)) ? (tag, call) : null;

        private sealed record TaggedBranchRange(
            Integer Lower,
            Integer? Upper,
            Expr.Call Exit,
            Term Reason
        );

        private (Atom Tag, Expr.Call Call, Term Argument, Expr.Call? Conversion, TaggedBranchRange? Range)?
            ReadDirectTaggedBranch(Pattern.Variable? field, Expr body, bool returnResult)
        {
            if (field is null || field.Name == VariableScopeNames.Wildcard
                || body is not Expr.Tuple { Items: [Expr.Literal { Value: Atom tag }, var value] })
            {
                return null;
            }

            Expr.Call? conversion = null;
            TaggedBranchRange? range = null;
            if (returnResult && value is Expr.Block
                {
                    Body: Expr.Sequence
                    { Items: [Expr.Match { Pattern: Pattern.Variable result, Value: Expr.Call read }, Expr.If test] }
                }
                && result.Name != field.Name && !variables.ContainsKey(result.Name)
                && ReadTaggedBranchRange(test, result.Name) is { } checkedRange)
            {
                range = checkedRange;
                value = read;
            }
            else if (value is Expr.Block
            {
                Body: Expr.Call
                {
                    Module: null or ErlangModuleNames.Module, Function: "binary_to_list", DynamicRemote: false,
                    Arguments: [Expr.Call inner]
                } convert
            }
                && (convert.Module is not null || !entries.ContainsKey(("binary_to_list", 1))))
            {
                conversion = convert;
                value = inner;
            }
            if (value is not Expr.Call
                { Module: null, DynamicRemote: false, Arguments: [Expr.Variable payload, var argument] } call
                || payload.Name != field.Name || !entries.ContainsKey((call.Function, 2))
                || !AttributeLiteral.TryNormalizeConstant(argument, out Term constant))
            {
                return null;
            }

            return (tag, call, constant, conversion, range);
        }

        private TaggedBranchRange? ReadTaggedBranchRange(Expr.If test, string result, bool integerResult = false)
        {
            if (test.Clauses is not
                [
                {
                    Guard: Expr.Binary
                    {
                        Operator: ErlangOperators.AndAlso,
                        Left: Expr.Binary
                        {
                            Operator: ErlangOperators.LessOrEqual,
                            Left: Expr.Literal { Value: Integer lower }, Right: Expr.Variable first
                        },
                        Right: Expr.Binary
                        {
                            Operator: ErlangOperators.LessOrEqual,
                            Left: Expr.Variable second, Right: Expr.Literal { Value: var upper }
                        }
                    },
                    Body: Expr.Variable accepted
                },
                {
                    Guard: Expr.Literal { Value: Atom { Name: "true" } }, Body: Expr.Call
                    {
                        Module: null or ErlangModuleNames.Module, DynamicRemote: false, Function: "exit",
                        Arguments: [var reason]
                    } exit
                }
                ]
                || (upper is not Integer && (!integerResult || upper is not Atom))
                || result != first.Name || result != second.Name || result != accepted.Name
                || exit.Module is null && entries.ContainsKey(("exit", 1))
                || !AttributeLiteral.TryNormalizeConstant(reason, out Term error))
            {
                return null;
            }

            return new(
                lower,
                upper as Integer,
                exit,
                error
            );
        }

        private void EmitDirectTaggedBranch(
            Atom tag,
            Expr.Call call,
            Term argument,
            Expr.Call? conversion,
            TaggedBranchRange? range,
            int? rangeFailure
        )
        {
            owner.EmitConstant(argument, 1);
            owner.MoveRegister(
                XRegisterTag,
                2,
                XRegisterTag,
                0
            );
            owner.EmitCallLine(call, location);
            Call(call.Module, call.Function, 2);
            if (conversion is not null)
            {
                owner.EmitCallLine(conversion, CallLocation(call, location));
                Call(conversion.Module, conversion.Function, 1);
            }
            if (range is null)
            {
                EmitTaggedCallResult(tag, conversion ?? call);

                return;
            }

            int failure = rangeFailure ?? Label();
            EmitRangeTests(call, range, failure);
            EmitTaggedCallResult(tag, call);
            owner.EmitFrameReturn(frameSize);

            Mark(failure);
            var previous = CallLocation(call, location);
            var exitLocation = CallLocation(range.Exit, previous);
            EmitRangeExit(range, exitLocation == previous ? null : exitLocation, frameSize);
        }

        private void EmitRangeExit(TaggedBranchRange range, BeamSourceLocation? exitLocation, int frameSlots)
        {
            owner.EmitConstant(range.Reason, 0);
            if (exitLocation is { } line)
            {
                owner.EmitLine(line);
            }
            owner.Op(TailExternalCallWithFrame, BeamWire.UnsignedTag, 1);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, range.Exit.Function, 1));
            owner.Operand(BeamWire.UnsignedTag, frameSlots);
        }

        private void EmitRangeTests(
            Expr.Call call,
            TaggedBranchRange range,
            int failure,
            bool provenInteger = false,
            int? upperSuccess = null
        )
        {
            bool integerResult = provenInteger || (InferPairFacts(call) & PairFacts.Integer) != 0;
            owner.Op(IsGreaterOrEqual, LabelTag, failure);
            EmitRangeResultOperand(integerResult);
            owner.LiteralOperand(range.Lower);
            if (range.Upper is { } upper)
            {
                long? lower = range.Lower.Value >= long.MinValue && range.Lower.Value <= long.MaxValue
                    ? (long)range.Lower.Value : null;
                if (integerResult && upperSuccess is int success)
                {
                    owner.Op(IsGreaterOrEqual, LabelTag, success);
                    EmitRangeResultOperand(integerResult, lower);
                    owner.LiteralOperand(new Integer(upper.Value + 1));
                }
                else
                {
                    owner.Op(IsGreaterOrEqual, LabelTag, failure);
                    owner.LiteralOperand(upper);
                    EmitRangeResultOperand(integerResult, lower);
                }
            }
        }

        private void EmitRangeResultOperand(bool integerResult, long? lower = null)
        {
            if (integerResult)
            {
                owner.EmitTypedRegister(0, IntegerTypeBits, lower);
            }
            else
            {
                owner.Operand(XRegisterTag, 0);
            }
        }

        private void EmitTaggedCallResult(Atom tag, Expr.Call call)
        {
            if (ReadConstantCallResult(call) is { } value)
            {
                owner.EmitConstant(Term.Tuple(tag, value), 0);

                return;
            }

            EmitTaggedRegisterResult(tag);
        }

        private void EmitTaggedRegisterResult(Atom tag, int additionalHeapWords = 0)
        {
            owner.Op(TestHeap, BeamWire.UnsignedTag, 3 + additionalHeapWords);
            owner.Operand(BeamWire.UnsignedTag, 1);
            owner.Op(PutTuple, XRegisterTag, 0);
            owner.instructions.WriteByte(ExtendedListOperand);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.LiteralOperand(tag);
            owner.Operand(XRegisterTag, 0);
        }

        private (string Name, int Slot)[] ReserveBranchExports(IReadOnlyList<string>? exports) =>
            exports is null ? [] : exports.Select(name => (name, Slot())).ToArray();

        private void EmitExportingBranch(
            Expr body,
            (string Name, int Slot)[] joined,
            int? guardFailure = null,
            Expr[]? branchContinuation = null
        )
        {
            if (joined.Length == 0 && branchContinuation is { Length: 0 } && guardFailure is null
                && TryEmitSplitBinarySingleton(body))
            {
                return;
            }

            if (joined.Length == 0 && branchContinuation is null)
            {
                Expression(body, guardFailure);

                return;
            }

            IEnumerable<Expr> continuation = joined.Select(binding => new Expr.Variable(binding.Name));
            if (branchContinuation is not null)
            {
                continuation = continuation.Concat(branchContinuation);
            }

            EmitWithContinuation(
                body,
                continuation,
                guardFailure,
                returnValue: true,
                reuseCallSlots: branchContinuation is not null
            );
        }

        private void StoreBranchExports((string Name, int Slot)[] joined)
        {
            foreach (var (name, slot) in joined)
            {
                if (!variables.TryGetValue(name, out int source))
                {
                    throw new NotSupportedException(Unsupported);
                }

                owner.MoveRegister(
                    YRegisterTag,
                    source,
                    YRegisterTag,
                    slot
                );
            }
        }

        private bool TryEmitDiscardedLiteralConditional(Expr.If expression)
        {
            if (owner.ModuleOptimizationDisabled || !owner.SsaTypeInferenceEnabled
                || expression.Clauses is not
                [
                {
                    Guard: { } guard,
                    Body: Expr.Call { Module: not ErlangModuleNames.Module, DynamicRemote: false } call
                },
                {
                    Guard: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } },
                    Body: Expr.Literal { Value: Atom }
                }
                ]
                || call.Module is null && !entries.ContainsKey((call.Function, call.Arguments.Count))
                || guard is Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } })
            {
                return false;
            }

            // In effect context the unconditional atom has no observable value.
            // The guarded call and rejected guard can use the same continuation.
            int done = Label();
            var original = variables;
            variables = new(original, StringComparer.Ordinal);
            if (call.Module is null && parentFunction is { Clauses: [var entry] } target
                && entry.Guard is null && entry.Body is Expr.Sequence { Items: [var first, ..] }
                && ReferenceEquals(first, expression) && HasUnconditionalParameters(entry)
                && CanEmitSeparateEntryGuard(entry, guard))
            {
                // The frame copies have not clobbered the entry X registers.
                // Keep the original arguments on the guard edge only.
                EmitEntryGuardPrefix(
                    entry,
                    guard,
                    done,
                    entryTypes: target
                );
            }
            else
            {
                Guard(guard, done);
            }
            Expression(call);
            Mark(done);
            variables = original;

            return true;
        }

        private void Conditional(Expr.If expression, IReadOnlyList<string>? exports = null, Expr[]? branchContinuation = null)
        {
            var clauses = expression.Clauses;
            if (!owner.ModuleOptimizationDisabled && owner.SsaTypeInferenceEnabled && exports is null or { Count: 0 }
                && clauses is
                [
                {
                    Guard: Expr.Binary
                    {
                        Operator: ErlangOperators.NumericNotEqual or ErlangOperators.ExactNotEqual,
                        Left: Expr.Variable left,
                        Right: Expr.Variable right
                    } comparison
                } different,
                { Guard: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } } } equal
                ]
                && variables.ContainsKey(left.Name) && variables.ContainsKey(right.Name))
            {
                // Core-to-SSA complements inequality in a branch terminator.
                // Both operands are already bound, so the test has only its two successors.
                var complementary = comparison with
                {
                    Operator = comparison.Operator == ErlangOperators.ExactNotEqual
                        ? ErlangOperators.ExactEqual : ErlangOperators.NumericEqual
                };
                clauses = [equal with { Guard = complementary }, different with { Guard = equal.Guard }];
            }

            int done = Label();
            var original = variables;
            var joined = ReserveBranchExports(exports);
            int branchBase = nextSlot;
            int branchLimit = branchBase;
            bool exhausted = true;
            foreach (Clause clause in clauses)
            {
                variables = new(original, StringComparer.Ordinal);
                nextSlot = branchBase;
                if (clause.Guard is Expr.Literal { Value: Atom { Name: "true" } })
                {
                    EmitExportingBranch(clause.Body, joined, branchContinuation: branchContinuation);
                    StoreBranchExports(joined);
                    branchLimit = Math.Max(branchLimit, nextSlot);
                    exhausted = false;
                    break;
                }
                int next = Label();
                Guard(clause.Guard, next);
                EmitExportingBranch(clause.Body, joined, branchContinuation: branchContinuation);
                StoreBranchExports(joined);
                branchLimit = Math.Max(branchLimit, nextSlot);
                JumpTo(done);
                Mark(next);
            }
            if (exhausted)
            {
                // v3_core locates the synthetic failure at the opening if token.
                if (expression.SourceLine != 0)
                {
                    owner.EmitLine(new BeamSourceLocation(expression.PreprocessorFile ?? location.File, expression.SourceLine));
                }

                owner.instructions.WriteByte(IfEnd);
            }
            Mark(done);
            variables = original;
            nextSlot = branchLimit;
            foreach (var (name, slot) in joined)
            {
                variables.Add(name, slot);
            }
        }

        private (int Head, Expr.Call Tail, Expr.Call Raise, Term Class, Term Reason)? ReadForwardedStackRaise(Expr body, string stack)
        {
            if (body is not Expr.Sequence
                {
                    Items: [
                Expr.Match { Pattern: Pattern.Variable binding, Value: Expr.List { Items: [Expr.Variable head], Tail: Expr.Call tail } },
                Expr.Call
                    {
                        Module: ErlangModuleNames.Module, Function: "raise", DynamicRemote: false,
                        Arguments: [var classArgument, var reasonArgument, Expr.Variable trace]
                    } raise
            ]
                }
                || binding.Name == VariableScopeNames.Wildcard || binding.Name == stack || binding.Name != trace.Name
                || variables.ContainsKey(binding.Name) || deferredPairMembers.ContainsKey(binding.Name)
                || !variables.TryGetValue(head.Name, out int headSlot) || deferredPairMembers.ContainsKey(head.Name)
                || tail.Arguments is not [Expr.Variable source] || source.Name != stack || stack == VariableScopeNames.Wildcard
                || !IsGuardBif(tail, AutoImportNames.Tl) || !owner.ResolvesErlangBif(tail)
                || !AttributeLiteral.TryNormalizeConstant(classArgument, out Term exceptionClass)
                || !AttributeLiteral.TryNormalizeConstant(reasonArgument, out Term reason))
            {
                return null;
            }

            return (headSlot, tail, raise, exceptionClass, reason);
        }

        private void EmitForwardedStackRaise((int Head, Expr.Call Tail, Expr.Call Raise, Term Class, Term Reason) plan)
        {
            owner.EmitCallLine(plan.Tail, location);
            owner.Op(BifOne, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, AutoImportNames.Tl, 1));
            owner.Operand(XRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            owner.Op(TestHeap, BeamWire.UnsignedTag, 2);
            owner.Operand(BeamWire.UnsignedTag, 1);
            owner.Op(PutList, YRegisterTag, plan.Head);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(XRegisterTag, 2);
            owner.EmitConstant(plan.Reason, 1);
            owner.EmitConstant(plan.Class, 0);
            owner.EmitCallLine(plan.Raise, CallLocation(plan.Tail, location));
            owner.Op(TailExternalCallWithFrame, BeamWire.UnsignedTag, 3);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, plan.Raise.Function, 3));
            owner.Operand(BeamWire.UnsignedTag, frameSize);
        }

        private bool TryEmitTerminalLocalProtectedFallback(Expr.Try expression)
        {
            if (owner.receiveScratchRegisters is not null
                || expression is not
                {
                    After: null,
                    Body: Expr.Call { DynamicRemote: false } body,
                    Clauses:
                    [
                    {
                        Guard: null,
                        Patterns: [Pattern.Literal { Value: Atom } literal],
                        Body: Expr.Call
                        {
                            Module: null,
                            DynamicRemote: false,
                            Arguments: [Expr.Variable input]
                        } fallback
                    },
                    {
                        Guard: null,
                        Patterns: [Pattern.Variable { Name: not VariableScopeNames.Wildcard } result],
                        Body: Expr.Variable returned
                    }
                    ],
                    Catches:
                    [
                        {
                            Guard: null,
                            Patterns: [Pattern.Tuple
                            {
                                Items:
                                [
                                    Pattern.Variable { Name: VariableScopeNames.Wildcard },
                                    Pattern.Variable { Name: VariableScopeNames.Wildcard },
                                    Pattern.Variable { Name: VariableScopeNames.Wildcard }
                                ]
                            }],
                            Body: Expr.Call
                            {
                                Module: null,
                                DynamicRemote: false,
                                Arguments: [Expr.Variable caughtInput]
                            } caught
                        }
                    ]
                }
                || input.Name != caughtInput.Name
                || fallback.Function != caught.Function
                || result.Name != returned.Name
                || variables.ContainsKey(result.Name)
                || deferredPairMembers.ContainsKey(result.Name)
                || deferredPairMembers.ContainsKey(input.Name)
                || !variables.TryGetValue(input.Name, out int saved)
                || !entries.TryGetValue((fallback.Function, fallback.Arguments.Count), out int entry)
                || !TryResolveOrdinaryCallTarget(body, out _)
                || !IsProtectedFallbackInput(body))
            {
                return false;
            }

            int token = Slot();
            int handler = Label();
            int identity = Label();
            owner.Op(TryEnter, YRegisterTag, token);
            owner.Operand(LabelTag, handler);
            Expression(body, null);
            owner.Op(TryEnd, YRegisterTag, token);

            Pattern(
                literal,
                0,
                identity,
                valueTag: XRegisterTag
            );
            Load(saved);
            EmitFramedLocalTail(fallback, entry);

            Mark(identity);
            owner.EmitFrameReturn(frameSize);

            Mark(handler);
            owner.Op(TryCase, YRegisterTag, token);
            Load(saved);
            EmitFramedLocalTail(fallback, entry);

            return true;
        }

        private bool IsProtectedFallbackInput(Expr expression) => expression switch
        {
            Expr.Variable variable => variables.ContainsKey(variable.Name),
            Expr.Literal => true,
            Expr.Call { DynamicRemote: false } call => call.Arguments.All(IsProtectedFallbackInput),
            _ => false
        };

        private bool TryEmitDirectExceptionMatch(Expr.Try expression, int? reservedToken, bool terminal = false)
        {
            if (expression.Body is not Expr.Call
                {
                    DynamicRemote: false, Module: null or ErlangModuleNames.Module, Arguments.Count: 1,
                    Function: AutoImportNames.Error or AutoImportNames.Exit or AutoImportNames.Throw
                } call || !owner.ResolvesErlangBif(call)
                || expression.Catches is not [
                {
                    Guard: null, Patterns: [Pattern.Tuple
                    {
                        Items: [
                        Pattern.Literal { Value: Atom exceptionClass }, Pattern.Literal reason, Pattern.Variable stack
                    ]
                    }]
                } clause]
                || variables.ContainsKey(stack.Name) || deferredPairMembers.ContainsKey(stack.Name)
                || ReadUsedEntryParameters(new Clause([stack], null, clause.Body)) is not { } used)
            {
                return false;
            }

            var forwardedRaise = terminal ? ReadForwardedStackRaise(clause.Body, stack.Name) : null;
            if (terminal && forwardedRaise is null)
            {
                return false;
            }

            var original = new Dictionary<string, int>(variables, StringComparer.Ordinal);
            int token = reservedToken ?? Slot();
            int handler = Label();
            int unmatched = Label();
            int done = terminal ? 0 : Label();
            owner.Op(TryEnter, YRegisterTag, token);
            owner.Operand(LabelTag, handler);
            Expression(call);

            Mark(handler);
            owner.Op(TryCase, YRegisterTag, token);
            owner.Op(ExactEqualTest, LabelTag, unmatched);
            owner.EmitTypedRegister(0, AtomTypeBits);
            owner.LiteralOperand(exceptionClass);
            owner.Op(ExactEqualTest, LabelTag, unmatched);
            owner.Operand(XRegisterTag, 1);
            owner.LiteralOperand(reason.Value);

            variables = new(original, StringComparer.Ordinal);
            if (used.Contains(stack.Name))
            {
                owner.MoveRegister(
                    XRegisterTag,
                    2,
                    XRegisterTag,
                    0
                );
                owner.instructions.WriteByte(BuildStacktrace);
                if (!terminal)
                {
                    variables.Add(stack.Name, Save());
                }
            }
            if (forwardedRaise is { } forwarded)
            {
                EmitForwardedStackRaise(forwarded);
            }
            else
            {
                Expression(clause.Body);
                JumpTo(done);
            }

            Mark(unmatched);
            owner.Op(Raise, XRegisterTag, 2);
            owner.Operand(XRegisterTag, 1);
            if (!terminal)
            {
                Mark(done);
            }
            variables = original;

            return true;
        }

        private bool TryEmitTerminalProtectedTuples(FunctionDefinition function)
        {
            if (function.Clauses is not [{ Guard: null } clause] || !HasUnconditionalParameters(clause))
            {
                return false;
            }

            Expr expression = clause.Body;
            Pattern.Variable? binding = null;
            Expr.Tuple? result = null;
            if (expression is Expr.Sequence
                {
                    Items: [Expr.Match { Pattern: Pattern.Variable assigned, Value: Expr.Try }, Expr.Tuple continuation]
                } sequence)
            {
                binding = assigned;
                result = continuation;
                expression = ((Expr.Match)sequence.Items[0]).Value;
            }

            if (expression is not Expr.Try
                {
                    After: null, Body: Expr.Call call,
                    Clauses: [{ Guard: null, Patterns: [Pattern.Variable success], Body: Expr.Tuple successful }],
                    Catches: [
                        {
                            Guard: null,
                            Patterns: [Pattern.Tuple
                            {
                                Items: [Pattern.Literal { Value: Atom exceptionClass },
                            Pattern.Variable reason, Pattern.Variable { Name: VariableScopeNames.Wildcard }]
                            }],
                            Body: Expr.Tuple caught
                        }]
                })
            {
                return false;
            }

            var parameters = clause.Patterns.Cast<Pattern.Variable>().Select(parameter => parameter.Name).ToArray();
            if (parameters.Contains(success.Name) || parameters.Contains(reason.Name)
                || ReadEntryCall(call, parameters) is not { } producer)
            {
                return false;
            }

            if (binding is not null)
            {
                if (binding.Name == VariableScopeNames.Wildcard || parameters.Contains(binding.Name)
                    || result!.Items.Count(item => item is Expr.Variable variable && variable.Name == binding.Name) != 1
                    || result.Items.Any(item => item is not Expr.Variable
                        && !AttributeLiteral.TryNormalizeConstant(item, out _)))
                {
                    return false;
                }

                successful = Wrap(successful);
                caught = Wrap(caught);
            }

            if (ReadCaseTuple(successful, success.Name, []) is not { UsesSelector: true } successPlan
                || ReadCaseTuple(
                    caught,
                    reason.Name,
                    [],
                    selectorRegister: 1,
                    reuseX0ForSelector: true
                ) is not { } catchPlan)
            {
                return false;
            }

            const int token = 0;
            const int frame = 1;
            int handler = Label();
            int unmatched = Label();
            EmitFrameAllocation(EntryCallLiveCount(producer, parameters), frame);
            owner.Op(TryEnter, YRegisterTag, token);
            owner.Operand(LabelTag, handler);
            EmitEntryCall(producer);
            owner.Op(TryEnd, YRegisterTag, token);
            EmitCaseTuple(successPlan);
            owner.EmitFrameReturn(frame);

            Mark(handler);
            owner.Op(TryCase, YRegisterTag, token);
            owner.Op(ExactEqualTest, LabelTag, unmatched);
            owner.EmitTypedRegister(0, AtomTypeBits);
            owner.LiteralOperand(exceptionClass);
            EmitCaseTuple(catchPlan);
            owner.EmitFrameReturn(frame);

            Mark(unmatched);
            owner.Op(Raise, XRegisterTag, 2);
            owner.Operand(XRegisterTag, 1);

            return true;

            Expr.Tuple Wrap(Expr.Tuple value) => result! with
            {
                Items = result.Items.Select(item => item is Expr.Variable variable && variable.Name == binding!.Name
                    ? value : item).ToArray()
            };
        }

        private bool TryEmitProtectedTaggedResult(FunctionDefinition function)
        {
            return function.Clauses is [{ Guard: null } clause] && HasUnconditionalParameters(clause)
                && TryEmitProtectedTaggedResult(
                    clause.Body,
                    clause.Patterns.Cast<Pattern.Variable>().Select(parameter => parameter.Name).ToArray()
                );
        }

        private bool TryEmitProtectedTaggedResult(
            Expr body,
            string[] parameters,
            (int Input, List<(int Index, int Register)> Fields)? entryTuple = null,
            bool validateOnly = false
        )
        {
            Expr[] prefix = [];
            if (body is Expr.Sequence { Items: [_, .., Expr.Try terminal] } sequence)
            {
                prefix = sequence.Items.SkipLast(1).ToArray();
                body = terminal;
            }

            if (body is not Expr.Try
                {
                    After: null,
                    Body: Expr.Call call,
                    Clauses: [
                    { Guard: null, Patterns: [Pattern.Tuple pattern], Body: var matched },
                    { Guard: null, Patterns: [Pattern.Variable fallbackBinding], Body: var fallback }
                    ],
                    Catches: [
                        {
                            Guard: null,
                            Patterns: [Pattern.Tuple
                            {
                                Items: [Pattern.Literal { Value: Atom exceptionClass },
                            Pattern.Variable reason, Pattern.Variable { Name: VariableScopeNames.Wildcard }]
                            }],
                            Body: var caught
                        }]
                }
                || ReadSingleTupleField(pattern) is not { Field: Pattern.Variable field } access
                || !AttributeLiteral.TryNormalizeConstant(fallback, out Term defaultValue)
                || !AttributeLiteral.TryNormalizeConstant(caught, out Term caughtValue)
                || !defaultValue.Equals(caughtValue))
            {
                return false;
            }

            if (ReadStraightCalls(FlattenCallArguments(prefix), parameters) is not { } calls)
            {
                return false;
            }

            var steps = new List<EntryCall>();
            string[] registers = parameters;
            foreach (var (step, binding) in calls)
            {
                if (ReadEntryCall(step, registers) is not { } planned)
                {
                    return false;
                }

                steps.Add(planned);
                registers = binding is null ? [] : [binding];
            }

            string[] saved = steps.Count == 0 ? [] : call.Arguments.OfType<Expr.Variable>()
                .Select(argument => argument.Name)
                .Where(name => name != VariableScopeNames.Wildcard && parameters.Contains(name))
                .Distinct(StringComparer.Ordinal).ToArray();
            if (parameters.Contains(field.Name) || calls.Any(step => step.Result == field.Name)
                || fallbackBinding.Name != VariableScopeNames.Wildcard
                    && (parameters.Contains(fallbackBinding.Name) || calls.Any(step => step.Result == fallbackBinding.Name))
                || reason.Name != VariableScopeNames.Wildcard
                    && (parameters.Contains(reason.Name) || calls.Any(step => step.Result == reason.Name))
                || ReadEntryCall(call, registers, saved) is not { } producer)
            {
                return false;
            }

            bool returnsField = matched is Expr.Variable variable && variable.Name == field.Name;
            var tuple = matched is Expr.Tuple result ? ReadCaseTuple(result, field.Name, []) : null;
            if (!returnsField && tuple is not { UsesSelector: true })
            {
                return false;
            }

            int live = Math.Max(
                EntryCallLiveCount(steps.Count == 0 ? producer : steps[0], parameters),
                saved.Select(name => Array.IndexOf(parameters, name) + 1).DefaultIfEmpty(0).Max()
            );
            int savedField = -1;
            int firstArgumentField = -1;
            if (entryTuple is { } input)
            {
                if (steps.Count == 0 || saved is not [var retained]
                    || input.Fields is not [var firstField, var secondField]
                    || parameters[input.Input] != VariableScopeNames.Wildcard
                    || steps[0].ConstructedArgument is not null)
                {
                    return false;
                }

                if (parameters[secondField.Register] == retained)
                {
                    (firstField, secondField) = (secondField, firstField);
                }

                var first = steps[0];
                if (parameters[firstField.Register] != retained
                    || first.Call.Arguments.FirstOrDefault() is not Expr.Variable argument
                    || argument.Name != parameters[secondField.Register]
                    || first.Moves.Count(move => move.Source == secondField.Register) != 1
                    || first.Moves.Any(move => move.Source == firstField.Register || move.Source == 0))
                {
                    return false;
                }

                savedField = firstField.Index;
                firstArgumentField = secondField.Index;
                live = Math.Max(
                    input.Input + 1,
                    first.Call.Arguments.Skip(1).OfType<Expr.Variable>()
                    .Select(variable => Array.IndexOf(parameters, variable.Name) + 1).DefaultIfEmpty(0).Max()
                );
                steps[0] = first with { Moves = first.Moves.Where(move => move.Destination != 0).ToList() };
            }

            if (validateOnly)
            {
                return true;
            }

            int token = saved.Length;
            int frame = token + 1;
            int handler = Label();
            int fallbackLabel = Label();
            int rethrow = Label();
            EmitFrameAllocation(live, frame);
            var previous = location;
            if (steps.Count != 0)
            {
                EmitFrameInitialization(token, frame);
                if (entryTuple is { } projected)
                {
                    owner.Op(GetTupleElement, XRegisterTag, projected.Input);
                    owner.Operand(BeamWire.UnsignedTag, savedField);
                    owner.Operand(YRegisterTag, 0);
                    owner.EmitTuplePart(projected.Input, firstArgumentField, 0);
                }
                else
                {
                    for (int slot = 0; slot < saved.Length; slot++)
                    {
                        owner.MoveRegister(
                            XRegisterTag,
                            Array.IndexOf(parameters, saved[slot]),
                            YRegisterTag,
                            slot
                        );
                    }
                }

                foreach (var step in steps)
                {
                    EmitEntryCall(step, previous);
                    previous = CallLocation(step.Call, previous);
                }
            }

            owner.Op(TryEnter, YRegisterTag, token);
            owner.Operand(LabelTag, handler);
            owner.EmitOrderedTailMoves(producer.Moves, producer.Constants, producer.SavedInputs);
            if (saved.Length != 0)
            {
                owner.EmitSlotKills(Enumerable.Range(0, saved.Length).ToArray());
            }
            owner.EmitCallLine(call, previous);
            Call(producer.Module, call.Function, call.Arguments.Count);
            owner.Op(TryEnd, YRegisterTag, token);
            EmitDetailRecordTest(
                0,
                pattern.Items.Count,
                access.Tag,
                fallbackLabel,
                RegisterCaseSelectorType(producer, IsTuple)
            );
            if (tuple is null)
            {
                owner.EmitTuplePart(0, access.Index, 0);
            }
            else
            {
                EmitCaseTuple(tuple, (access.Index, 0));
            }

            owner.EmitFrameReturn(frame);
            Mark(handler);
            owner.Op(TryCase, YRegisterTag, token);
            owner.Op(ExactEqualTest, LabelTag, rethrow);
            owner.EmitTypedRegister(0, AtomTypeBits);
            owner.LiteralOperand(exceptionClass);
            Mark(fallbackLabel);
            owner.EmitConstant(defaultValue, 0);
            owner.EmitFrameReturn(frame);
            Mark(rethrow);
            owner.Op(Raise, XRegisterTag, 2);
            owner.Operand(XRegisterTag, 1);

            return true;
        }

        private void ProtectedExpression(Expr.Try expression, int? reservedToken = null)
        {
            if (TryEmitDirectExceptionMatch(expression, reservedToken))
            {
                return;
            }
            int token = reservedToken ?? Slot();
            int handler = Label();
            int done = Label();
            var original = new Dictionary<string, int>(variables, StringComparer.Ordinal);
            owner.Op(TryEnter, YRegisterTag, token);
            owner.Operand(LabelTag, handler);
            int? outerHandler = preparedMapDefaultHandler;
            preparedMapDefaultHandler = handler;
            Expression(expression.Body, null);
            preparedMapDefaultHandler = outerHandler;
            owner.Op(TryEnd, YRegisterTag, token);
            int? mismatch = EmitPartitionedTryResult(expression.Clauses, done);
            if (!mismatch.HasValue)
            {
                if (expression.Clauses.Count == 0)
                {
                    JumpTo(done);
                }
                else if (expression.Clauses is [
                    {
                        Guard: null, Patterns: [Pattern.Variable success],
                        Body: Expr.Tuple { Items: [Expr.Literal { Value: Atom tag }, Expr.Variable value] }
                    }]
                    && success.Name != VariableScopeNames.Wildcard && success.Name == value.Name
                    && !variables.ContainsKey(success.Name))
                {
                    EmitTaggedRegisterResult(tag);
                    JumpTo(done);
                }
                else
                {
                    int result = Save();
                    var successScope = new Dictionary<string, int>(variables, StringComparer.Ordinal);
                    foreach (Clause clause in expression.Clauses)
                    {
                        int next = Label();
                        variables = new(successScope, StringComparer.Ordinal);
                        Pattern(clause.Patterns.Single(), result, next);
                        Guard(clause.Guard, next);
                        Expression(clause.Body);
                        JumpTo(done);
                        Mark(next);
                    }
                    Load(result);
                    EmitMismatch();
                }
            }

            Mark(handler);
            owner.Op(TryCase, YRegisterTag, token);
            // try_case leaves the reason in X1. The class and raw stack are unused for this catch.
            if (!owner.ModuleOptimizationDisabled && owner.SsaTypeInferenceEnabled
                && owner.receiveScratchRegisters is null
                && expression.Catches is
                [
                {
                    Guard: null,
                    Patterns: [Pattern.Tuple
                    {
                        Items:
                            [
                                Pattern.Variable { Name: VariableScopeNames.Wildcard },
                                Pattern.Variable { Name: not VariableScopeNames.Wildcard } reasonBinding,
                                Pattern.Variable { Name: VariableScopeNames.Wildcard }
                            ]
                    }],
                    Body: Expr.Tuple reasonTuple
                }
                ]
                && !original.ContainsKey(reasonBinding.Name) && !deferredPairMembers.ContainsKey(reasonBinding.Name)
                && ReadCaseTuple(
                    reasonTuple,
                    reasonBinding.Name,
                    original,
                    selectorRegister: 1
                ) is { UsesSelector: true } reasonOnly)
            {
                EmitCaseTuple(reasonOnly with { EntryLive = 2 });
                if (mismatch.HasValue)
                {
                    JumpTo(done);
                }
                FinishSelection();

                return;
            }

            if (expression.Catches is [
                {
                    Guard: null, Patterns: [Pattern.Tuple
                    {
                        Items: [Pattern.Literal { Value: Atom caughtClass }, Pattern.Variable caughtReason,
                            Pattern.Variable { Name: VariableScopeNames.Wildcard }]
                    }]
                } simpleCatch]
                && !original.ContainsKey(caughtReason.Name) && !deferredPairMembers.ContainsKey(caughtReason.Name)
                && ReadUsedEntryParameters(new Clause([caughtReason], null, simpleCatch.Body)) is { } reads)
            {
                int unmatched = Label();
                owner.Op(ExactEqualTest, LabelTag, unmatched);
                owner.EmitTypedRegister(0, AtomTypeBits);
                owner.LiteralOperand(caughtClass);
                variables = new(original, StringComparer.Ordinal);
                if (simpleCatch.Body is Expr.Tuple tupleResult
                    && ReadCaseTuple(
                        tupleResult,
                        caughtReason.Name,
                        original,
                        selectorRegister: 1
                    ) is { UsesSelector: true } tuplePlan)
                {
                    EmitCaseTuple(tuplePlan with { EntryLive = Math.Max(2, ReceiveGuardLiveRegisters) });
                }
                else
                {
                    if (reads.Contains(caughtReason.Name))
                    {
                        int reasonSlot = Slot();
                        owner.MoveRegister(
                            XRegisterTag,
                            1,
                            YRegisterTag,
                            reasonSlot
                        );
                        variables.Add(caughtReason.Name, reasonSlot);
                    }

                    Expression(simpleCatch.Body, null);
                }

                JumpTo(done);
                Mark(unmatched);
                owner.Op(Raise, XRegisterTag, 2);
                owner.Operand(XRegisterTag, 1);
                FinishSelection();

                return;
            }

            int exceptionClass = Save();
            int reason = Slot();
            owner.MoveRegister(
                XRegisterTag,
                1,
                YRegisterTag,
                reason
            );
            owner.MoveRegister(
                XRegisterTag,
                2,
                XRegisterTag,
                0
            );
            int rawStack = Save();
            bool unpacked = expression.Catches.All(clause => clause.Patterns is [Pattern.Tuple { Items.Count: 3 }]);
            bool needsStack = !unpacked || expression.Catches.Any(clause =>
                ((Pattern.Tuple)clause.Patterns[0]).Items[2] is not Pattern.Variable { Name: VariableScopeNames.Wildcard });
            int stack = rawStack;
            if (needsStack)
            {
                owner.instructions.WriteByte(BuildStacktrace);
                stack = Save();
            }

            int caught = -1;
            if (!unpacked)
            {
                owner.Op(TestHeap, BeamWire.UnsignedTag, 4);
                owner.Operand(BeamWire.UnsignedTag, 0);
                owner.Op(PutTuple, XRegisterTag, 0);
                owner.instructions.WriteByte(ExtendedListOperand);
                owner.Operand(BeamWire.UnsignedTag, 3);
                owner.Operand(YRegisterTag, exceptionClass);
                owner.Operand(YRegisterTag, reason);
                owner.Operand(YRegisterTag, stack);
                caught = Save();
            }
            foreach (Clause clause in expression.Catches)
            {
                int next = Label();
                variables = new(original, StringComparer.Ordinal);
                if (unpacked && clause.Patterns[0] is Pattern.Tuple tuple)
                {
                    Pattern(tuple.Items[0], exceptionClass, next);
                    Pattern(tuple.Items[1], reason, next);
                    Pattern(tuple.Items[2], stack, next);
                }
                else
                {
                    Pattern(clause.Patterns.Single(), caught, next);
                }
                Guard(clause.Guard, next);
                Expression(clause.Body, null);
                JumpTo(done);
                Mark(next);
            }
            Load(rawStack);
            Load(reason, 1);
            owner.Op(Raise, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            FinishSelection();

            void FinishSelection()
            {
                if (mismatch is int failure)
                {
                    Mark(failure);
                    EmitMismatch();
                }

                Mark(done);
                variables = original;
            }

            void EmitMismatch()
            {
                if (expression.SourceLine > 0 && expression.Clauses.All(clause => clause.Guard is not null
                    || clause.Patterns[0] is not (Erlang.Pattern.Variable or Erlang.Pattern.Any)))
                {
                    // A try-clause mismatch belongs to the protected expression's source location.
                    owner.EmitLine(new(expression.PreprocessorFile ?? location.File, expression.SourceLine));
                }

                owner.Op(TryCaseEnd, XRegisterTag, 0);
            }
        }

        private int ValueSlot(Expr expression, int? failure)
        {
            if (expression is Expr.Variable variable && variables.TryGetValue(variable.Name, out int slot))
            {
                return slot;
            }

            if (failure is null && owner.receiveScratchRegisters is null && expression is Expr.Call { DynamicRemote: false } sourceCall)
            {
                var call = owner.ResolveImportedCall(sourceCall, entries);
                if (IsRoundingCall(call) && call.Arguments is [Expr.Binary { Operator: ErlangOperators.Multiply }])
                {
                    return EmitSavedRounding(call);
                }
            }

            Expression(expression, failure);

            return Save();
        }

        private int[] Values(IReadOnlyList<Expr> expressions, int? failure)
        {
            var slots = new List<int>();
            foreach (Expr expression in expressions)
            {
                slots.Add(ValueSlot(expression, failure));
            }

            return slots.ToArray();
        }

        private void ShortCircuit(Expr.Binary binary, int? guardFailure)
        {
            Expression(binary.Left, guardFailure);
            int done = Label();
            string shortValue = binary.Operator == ErlangOperators.AndAlso ? "false" : "true";
            if (HasProvenBooleanResult(binary.Left))
            {
                owner.Op(ExactNotEqualTest, LabelTag, done);
                owner.Operand(XRegisterTag, 0);
                owner.Operand(AtomTag, owner.Intern(shortValue));
                EmitShortCircuitRight(binary.Right, guardFailure);
                Mark(done);

                return;
            }

            int evaluate = Label();
            owner.Op(ExactEqualTest, LabelTag, evaluate);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(AtomTag, owner.Intern(shortValue));
            JumpTo(done);
            Mark(evaluate);
            int invalid = Label();
            owner.Op(ExactEqualTest, LabelTag, invalid);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(AtomTag, owner.Intern(shortValue == "false" ? "true" : "false"));
            EmitShortCircuitRight(binary.Right, guardFailure);
            JumpTo(done);
            Mark(invalid);
            if (guardFailure is int fail)
            {
                JumpTo(fail);
            }
            else
            {
                owner.Op(TestHeap, BeamWire.UnsignedTag, 3);
                owner.Operand(BeamWire.UnsignedTag, 1);
                owner.EmitProtectedPair(AtomTag, owner.Intern(ErlangErrorReasons.BadArgument));
                Call(ErlangModuleNames.Module, "error", 1);
            }
            Mark(done);
        }

        private void EmitShortCircuitRight(Expr expression, int? guardFailure)
        {
            var outer = variables;
            variables = new(outer, StringComparer.Ordinal);
            Expression(expression, guardFailure);
            variables = outer;
        }

        private bool HasProvenBooleanResult(Expr expression)
        {
            if (owner.ModuleOptimizationDisabled || !owner.SsaTypeInferenceEnabled)
            {
                return false;
            }

            return HasBooleanOperatorResult(expression)
                || expression is Expr.Call call && owner.HasBooleanCallResult(
                    call,
                    localFunctions.ContainsKey((call.Function, call.Arguments.Count))
                );
        }

        private void Comprehension(Expr.ListComprehension comprehension)
        {
            if (comprehension is not
                {
                    Items: [var body],
                    Qualifiers: [ComprehensionQualifier.Generator { Strict: false, Pattern: var pattern, Source: var source }]
                })
            {
                EmitListQualifiers(comprehension);

                return;
            }

            Expression(source);
            int current = Save();
            owner.EmitConstant(Nil.Value, 0);
            int accumulator = Save();
            int loop = Label();
            int skip = Label();
            int end = Label();
            Mark(loop);
            Load(current);
            owner.EmitNonemptyList(0, end);
            owner.EmitListParts(
                0,
                XRegisterTag,
                1,
                XRegisterTag,
                0
            );
            owner.MoveRegister(
                XRegisterTag,
                0,
                YRegisterTag,
                current
            );
            owner.MoveRegister(
                XRegisterTag,
                1,
                XRegisterTag,
                0
            );
            int item = Save();
            var outer = variables;
            variables = new(outer, StringComparer.Ordinal);
            MatchGeneratorPattern(pattern, item, skip);
            Expression(body);
            owner.Op(TestHeap, BeamWire.UnsignedTag, 2);
            owner.Operand(BeamWire.UnsignedTag, 1);
            owner.Op(PutList, XRegisterTag, 0);
            owner.Operand(YRegisterTag, accumulator);
            owner.Operand(XRegisterTag, 0);
            owner.MoveRegister(
                XRegisterTag,
                0,
                YRegisterTag,
                accumulator
            );
            variables = outer;
            Mark(skip);
            JumpTo(loop);
            Mark(end);
            Load(current);
            int invalid = Label();
            owner.EmitNilTest(XRegisterTag, 0, invalid);
            Load(accumulator);
            owner.EmitConstant(Nil.Value, 1);
            Call("lists", "reverse", 2);
            int done = Label();
            JumpTo(done);
            Mark(invalid);
            ErrorTuple("bad_generator", current);
            Mark(done);
        }

        private void Fold(
            Expr.Call call,
            Expr.Fun fun,
            Expr initial,
            Expr source
        )
        {
            EmitGeneralClosure(fun, emitCapturedFailure: true);
            int callback = Save();
            int accumulator = ValueSlot(initial, null);
            int list = ValueSlot(source, null);
            Load(callback);
            Load(accumulator, 1);
            Load(list, 2);
            owner.EmitCallLine(call, location);
            Call(call.Module, call.Function, 3);
        }

        private void ShadowPattern(Pattern pattern)
        {
            switch (pattern)
            {
                case Pattern.Variable variable:
                    variables.Remove(variable.Name);
                    checkedRecordBindings.Remove(variable.Name);
                    break;
                case AliasPattern alias:
                    ShadowPattern(alias.Left);
                    ShadowPattern(alias.Right);
                    break;
                case Pattern.Tuple tuple:
                    foreach (Pattern item in tuple.Items)
                    {
                        ShadowPattern(item);
                    }
                    break;
                case Pattern.List list:
                    foreach (Pattern item in list.Items)
                    {
                        ShadowPattern(item);
                    }
                    if (list.Tail is { } tail)
                    {
                        ShadowPattern(tail);
                    }
                    break;
                case MapPattern map:
                    foreach (var field in map.Fields)
                    {
                        ShadowPattern(field.Value);
                    }
                    break;
                case BitPattern bits:
                    foreach (var segment in bits.Segments)
                    {
                        ShadowPattern(segment.Value);
                    }
                    break;
            }
        }

        private void Error(string reason)
        {
            owner.EmitConstant(Term.A(reason), 0);
            Call(ErlangModuleNames.Module, "error", 1);
        }

        private void ErrorTuple(string reason, int value)
        {
            Load(value);
            owner.Op(TestHeap, BeamWire.UnsignedTag, 3);
            owner.Operand(BeamWire.UnsignedTag, 1);
            owner.EmitProtectedPair(AtomTag, owner.Intern(reason));
            Call(ErlangModuleNames.Module, "error", 1);
        }
    }
}
