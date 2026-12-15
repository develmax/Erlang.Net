using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // BuildRecursiveMapping has two kinds of terminal blocks for a nil-terminated
        // result. A filter, a different base value, a continuation or an extra row
        // must keep the ordinary generator's dispatch instead.
        private static bool HasBoxedMapExit(FunctionDefinition function)
        {
            return function.Clauses switch
            {
                [_,
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable bound], Body: Expr.Variable identity
                }] => DistinctBindings(bound) && identity.Name == bound.Name,
                [_,
                {
                    Guard: null, Patterns: [var nil], Body: Expr.Literal { Value: Nil }
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input],
                    Body: Expr.Call
                    {
                        Module: ErlangModuleNames.Module, Function: AutoImportNames.Error, DynamicRemote: false,
                        Arguments: [Expr.Tuple
                        {
                            Items: [
                            Expr.Literal { Value: Atom { Name: ErlangErrorReasons.BadGenerator } }, Expr.Variable bad]
                        }]
                    }
                }] => IsEmptyListPattern(nil) && DistinctBindings(input) && input.Name == bad.Name,
                _ => false
            };
        }

        private void EmitHeadChoices(List<(Term Value, bool Exact)> comparisons, int pass, int finish)
        {
            for (int i = 0; i < comparisons.Count; i++)
            {
                var (value, exact) = comparisons[i];
                bool last = i + 1 == comparisons.Count;
                byte test = (last, exact) switch
                {
                    (true, true) => ExactEqualTest,
                    (true, false) => NumericEqualTest,
                    (false, true) => ExactNotEqualTest,
                    _ => NumericNotEqualTest
                };
                EmitListHeadTest(test, value, last ? finish : pass);
            }
        }

        private sealed record GuardedScan(
            List<(Term Value, bool Exact)> Tests,
            Expr.Call Next,
            Term Empty,
            Term Other
        );

        private GuardedScan? ReadGuardedScan(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Variable head], Tail: Erlang.Pattern.Variable tail }],
                    Guard: { } guard, Body: Expr.Call { Module: null, DynamicRemote: false } step
                },
                { Patterns: [var nil], Guard: null, Body: Expr.Literal empty },
                { Patterns: [Erlang.Pattern.Variable], Guard: null, Body: Expr.Literal other }]
                || !DistinctBindings(head, tail) || !IsEmptyListPattern(nil)
                || !MatchesVariables(step.Arguments, tail) || step.Function != function.Name || !entries.ContainsKey((step.Function, 1))
                || ReadHeadEqualityGuards(guard, head.Name) is not { Count: > 0 } comparisons)
                return null;

            return new(
                comparisons,
                step,
                empty.Value,
                other.Value
            );
        }

        private bool TryEmitGuardedScan(FunctionDefinition function)
        {
            if (ReadGuardedScan(function) is not { } scan)
                return false;

            int pass = Label();
            int notCons = Label();
            int other = Label();
            owner.EmitNonemptyList(0, notCons);
            // A failed comparison already excludes nil. The fallback cannot
            // read the original cons, so its register can hold the tail.
            owner.EmitListParts(
                0,
                XRegisterTag,
                1,
                XRegisterTag,
                0
            );
            EmitHeadChoices(scan.Tests, pass, other);
            Mark(pass);
            EmitTerminalCallTail(
                scan.Next,
                null,
                false,
                0
            );
            Mark(notCons);
            owner.EmitNilTest(XRegisterTag, 0, other);
            owner.EmitLiteralReturn(scan.Empty);
            Mark(other);
            owner.EmitLiteralReturn(scan.Other);

            return true;
        }

        private bool TryEmitGuardedFieldAccumulator(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Guard: null, Patterns: [AliasPattern alias, Erlang.Pattern.Variable acc, Erlang.Pattern.Variable state],
                    Body: Expr.Case
                    {
                        Value: Expr.Call { Module: null, DynamicRemote: false } check, Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom keep }],
                            Body: Expr.Tuple
                            {
                                Items: [Expr.List
                                {
                                    Items: [Expr.RecordUpdate
                                    {
                                        Value: Expr.Variable source,
                                        Fields: [
                                            {
                                                Value: Expr.Call
                                                {
                                                    Module: ListModuleNames.Module, Function: ListModuleNames.Flatten,
                                                    DynamicRemote: false
                                                } flatten
                                            }]
                                    } update], Tail: Expr.Variable prior
                                }, Expr.Variable saved]
                            }
                        },
                        { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom skip }], Body: Expr.Tuple ignored }]
                    }
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable item, Erlang.Pattern.Variable list, Erlang.Pattern.Variable context],
                    Body: Expr.Tuple { Items: [Expr.List { Items: [Expr.Variable element], Tail: Expr.Variable rest }, Expr.Variable returned] }
                }]
                || !TryReadPatternAlias(alias, out var whole, out var shape)
                || !ReadSingletonRecordPattern(
                    shape,
                    out var tag,
                    out int width,
                    out int index,
                    out var field
                )
                || field is not Erlang.Pattern.Variable value || !DistinctBindings(
                    whole,
                    acc,
                    state,
                    value
                )
                || !DistinctBindings(item, list, context) || element.Name != item.Name || list.Name != rest.Name || returned.Name != context.Name
                || !MatchesVariables(ignored.Items, acc, state) || prior.Name != acc.Name || saved.Name != state.Name
                || source.Name != whole.Name || update.Arity != width || update.Name != tag.Name || update.Fields[0].Index != index
                || !MatchesVariables(check.Arguments, value) || !MatchesVariables(flatten.Arguments, value)
                || !localFunctions.TryGetValue((check.Function, 1), out var callee) || ReadGuardedScan(callee) is not { } plan
                || !plan.Empty.Equals(skip) || !plan.Other.Equals(keep) || skip == keep)
                return false;

            // Both return atoms are covered. Preserve the untyped comparison
            // that replaces the exhausted two-key selection in beam_ssa_codegen.
            owner.exhaustedAtomSelections.Add((owner.nextLabel - 1, check.Function, 1));
            int second = Label();
            int fallback = Label();
            owner.EmitRecordTest(
                fallback,
                XRegisterTag,
                0,
                tag,
                width
            );
            EmitFrameAllocation(3, 4);
            SaveOutgoingX(2, 1);
            SaveOutgoingX(1, 2);
            SaveOutgoingX(0, 3);
            SaveRequestField(0, index, 0);
            ReloadOutgoingY(0, 0);
            var at = EmitBranchCall(check, location);
            bool takeFirst = MapKeyOrder.Compare(keep, skip) > 0;
            owner.EmitAtomTest(0, takeFirst ? keep.Name : skip.Name, second);
            EmitBranch(takeFirst);
            Mark(second);
            EmitBranch(!takeFirst);
            Mark(fallback);
            EmitOwnedRecordHeap(5, 3);
            EmitFormatCons(
                XRegisterTag,
                0,
                XRegisterTag,
                1,
                0
            );
            owner.EmitTupleHeader(XRegisterTag, 2, 0);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(XRegisterTag, 2);
            owner.instructions.WriteByte(Return);

            return true;

            void EmitBranch(bool take)
            {
                if (take)
                {
                    ReloadOutgoingY(0, 0);
                    EmitRangeTrim(1, 3);
                    EmitBranchCall(flatten, at);
                    EmitOwnedRecordHeap(width + 6, 1);
                    EmitStackRecordUpdate(
                        width,
                        2,
                        width < RecordUpdateArityLimit,
                        (index, XRegisterTag, 0, ProperListTypeBits)
                    );
                    EmitFormatCons(
                        XRegisterTag,
                        0,
                        YRegisterTag,
                        1,
                        0
                    );
                }
                else
                    EmitOwnedRecordHeap(3, 0);

                owner.EmitTupleHeader(XRegisterTag, 2, 0);
                owner.Operand(take ? XRegisterTag : YRegisterTag, take ? 0 : 2);
                owner.Operand(YRegisterTag, take ? 0 : 1);
                owner.EmitFrameReturn(take ? 3 : 4);
            }
        }

        private bool TryEmitCallbackOptions(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || parentFunction is null || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable data, Erlang.Pattern.Variable source, Erlang.Pattern.Variable context, Erlang.Pattern.Variable options],
                    Body: Expr.Sequence
                    {
                        Items: [
                    Expr.Match { Pattern: Erlang.Pattern.Variable pair, Value: Expr.Tuple { Items: [Expr.Call build, Expr.Variable state] } },
                    Expr.Match { Pattern: Erlang.Pattern.Variable first, Value: Expr.Fun { SelfName: null } left },
                    Expr.Match { Pattern: Erlang.Pattern.Variable second, Value: Expr.Fun { SelfName: null } right },
                    Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable result, Value: Expr.Call
                            {
                                Arguments: [Expr.Variable baseOptions,
                        Expr.List
                                {
                                    Items: [
                            Expr.Tuple { Items: [Expr.Literal a, Expr.Variable x] },
                            Expr.Tuple { Items: [Expr.Literal b, Expr.Variable y] },
                            Expr.Tuple { Items: [Expr.Literal c, Expr.Variable z] }], Tail: null
                                }]
                            } merge
                        },
                    Expr.Call { Arguments: [Expr.Variable original, Expr.Variable combined] } finish]
                    }
                }]
                || !DistinctBindings(
                    data,
                    source,
                    context,
                    options,
                    pair,
                    first,
                    second,
                    result
                )
                || !MatchesVariables(build.Arguments, source) || context.Name != state.Name || options.Name != baseOptions.Name
                || x.Name != first.Name || y.Name != second.Name || z.Name != pair.Name || original.Name != data.Name || combined.Name != result.Name
                || !HasClosureInputs(left, [data, source, context, options, pair])
                || !HasClosureInputs(right, [data, source, context, options, pair, first])
                || !TryResolveOrdinaryCallTarget(build, out _) || !TryResolveOrdinaryCallTarget(merge, out _)
                || !TryResolveOrdinaryCallTarget(finish, out var module))
                return false;

            EmitFrameAllocation(4, 3);
            SaveOutgoingX(3, 0);
            SaveOutgoingX(2, 1);
            SaveOutgoingX(0, 2);
            owner.MoveToX0(XRegisterTag, 1);
            var at = EmitBranchCall(build, location);
            Term[] keys = [a.Value, b.Value, c.Value];
            owner.instructions.WriteByte(TestHeap);
            owner.EmitClosureHeap(3 + keys.Length * (3 + ConsHeapWords), 1, 2);
            owner.EmitTupleHeader(XRegisterTag, 2, 0);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(YRegisterTag, 1);
            EmitGeneralClosure(left, heapChecked: true, destination: 1);
            EmitGeneralClosure(right, heapChecked: true, destination: 2);
            for (int i = keys.Length - 1; i >= 0; i--)
            {
                bool initial = i == keys.Length - 1;
                int register = initial ? 0 : i + 1;
                owner.EmitTupleHeader(XRegisterTag, 2, register);
                owner.LiteralOperand(keys[i]);
                owner.Operand(XRegisterTag, register);
                EmitFormatCons(
                    XRegisterTag,
                    register,
                    initial ? null : XRegisterTag,
                    0,
                    i == 0 ? 1 : 0
                );
            }

            ReloadOutgoingY(0, 0);
            EmitRangeTrim(2, 1);
            at = EmitBranchCall(merge, at);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            ReloadOutgoingY(0, 0);
            if (module is not null)
                owner.EmitCallLine(finish, at);

            EmitTerminalCallTail(
                finish,
                module,
                true,
                1
            );

            return true;
        }

        private bool TryEmitCheckedCallbackResult(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || function.IsInlineFailure || owner.IsDeclaredNative((function.Name, function.Arity))
                || recursiveClosure is { CaptureCount: > 0 } or { SelfName: not null }
                || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable entity, Erlang.Pattern.Variable state],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match { Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable methods, Erlang.Pattern.Variable arg] }, Value: Expr.Call read },
                        Expr.Case
                        {
                            Value: Expr.Variable input, Clauses: [
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom ignore }, ..] fields }],
                                Body: Expr.Tuple { Items: [var empty, Expr.Variable original] }
                            },
                            {
                                Guard: null, Patterns: [var other], Body: Expr.Case
                                {
                                    Value: Expr.Call invoke, Clauses: [
                                    {
                                        Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom error }, Erlang.Pattern.Variable reason] }],
                                        Body: Expr.Call
                                        {
                                            Function: AutoImportNames.Throw, Arguments: [Expr.Tuple
                                            {
                                                Items: [Expr.Literal exception, Expr.Variable why]
                                            }]
                                        } raise
                                    },
                                    {
                                        Guard: null, Patterns: [Erlang.Pattern.Variable result], Body: Expr.Tuple
                                        {
                                            Items: [
                                    Expr.Variable kept, Expr.Call { Arguments: [Expr.Tuple pair, Expr.Variable initial] } update]
                                        }
                                    }]
                                }
                            }]
                        }]
                    }
                }]
                || !DistinctBindings(
                    entity,
                    state,
                    methods,
                    arg,
                    reason
                ) || !DistinctBindings(
                    entity,
                    state,
                    methods,
                    arg,
                    result
                )
                || !MatchesVariables(read.Arguments, state) || input.Name != entity.Name || !fields.Skip(1).All(IsWildcard)
                || !IsWildcard(other) || state.Name != original.Name || !TryFoldSourceConstant(empty, out var constant)
                || !MatchesVariables(
                    invoke.Arguments,
                    entity,
                    methods,
                    arg
                ) || !exception.Value.Equals(error) || reason.Name != why.Name
                || !owner.ResolvesErlangBif(raise) || result.Name != kept.Name || !MatchesVariables(pair.Items, methods, result)
                || initial.Name != state.Name || !TryResolveOrdinaryCallTarget(read, out _)
                || !TryResolveOrdinaryCallTarget(invoke, out _) || !TryResolveOrdinaryCallTarget(update, out _))
                return false;

            int process = Label();
            int success = Label();
            int bad = Label();
            EmitFrameAllocation(2, 3);
            EmitFrameInitialization(0, 1);
            SaveOutgoingX(0, 1);
            SaveOutgoingX(1, 2);
            owner.MoveToX0(XRegisterTag, 1);
            var failure = EmitBranchCall(read, location);
            EmitTupleArityGuard(0, 2, bad);
            owner.EmitRecordTest(
                process,
                YRegisterTag,
                1,
                ignore,
                fields.Count
            );
            EmitOwnedRecordHeap(3, 0);
            owner.EmitTupleHeader(XRegisterTag, 2, 0);
            owner.LiteralOperand(constant);
            owner.Operand(YRegisterTag, 2);
            owner.EmitFrameReturn(3);
            Mark(process);
            SaveRequestField(0, 0, 0);
            owner.EmitTuplePart(0, 1, 2);
            ReloadOutgoingY(0, 1);
            ReloadOutgoingY(1, 0);
            EmitFrameInitialization(1, 2);
            var at = EmitBranchCall(invoke, failure);
            SaveOutgoingX(0, 1);
            owner.EmitRecordTest(
                success,
                XRegisterTag,
                0,
                error,
                2
            );
            owner.EmitCallLine(raise, at);
            EmitTerminalCallTail(
                raise,
                ErlangModuleNames.Module,
                true,
                3
            );
            Mark(success);
            EmitOwnedRecordHeap(3, 0);
            owner.EmitTupleHeader(XRegisterTag, 2, 0);
            owner.Operand(YRegisterTag, 0);
            owner.Operand(YRegisterTag, 1);
            ReloadOutgoingY(2, 1);
            owner.MoveRegister(
                YRegisterTag,
                1,
                YRegisterTag,
                2
            );
            EmitRangeTrim(2, 1);
            EmitBranchCall(update, at);
            EmitOwnedRecordHeap(3, 1);
            owner.EmitTupleHeader(XRegisterTag, 2, 0);
            owner.Operand(YRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(1);
            EmitRegisterTupleMatchFailures([(bad, failure)]);

            return true;
        }

        private bool TryEmitGuardedProjectionScan(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not
                [
                { Patterns: [Erlang.Pattern.Variable source], Guard: { } guard, Body: var prepare },
                {
                    Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Variable head], Tail: Erlang.Pattern.Variable tail }],
                    Guard: { } condition, Body: Expr.Call { Arguments: [Expr.Variable rest] } step
                },
                { Patterns: [Erlang.Pattern.Variable input], Guard: null, Body: var fallback }
                ]
                || !DistinctBindings(source) || !DistinctBindings(head, tail) || !DistinctBindings(input)
                || !IsDirectStateBif(guard, AutoImportNames.IsBinary, source.Name)
                || ReadProjectionChain(prepare, source.Name) is not { Length: >= 2 } initial
                || !HasOrdinaryClosedTryTarget(step) || step.Function != function.Name || rest.Name != tail.Name
                || ReadHeadEqualityGuards(condition, head.Name) is not { Count: > 1 } comparisons
                || ReadProjectionChain(fallback, input.Name) is not { Length: >= 2 } terminal)
            {
                return false;
            }

            int retry = Label();
            int pass = Label();
            int finish = Label();
            owner.Op(IsBinary, LabelTag, retry);
            owner.Operand(XRegisterTag, 0);
            EmitProjectionExit(initial, 1, 0);
            Mark(retry);
            // The final clause consumes the entire incoming value. Keep the
            // source in X0 up to the last failing head comparison.
            owner.EmitNonemptyList(0, finish);
            owner.EmitListParts(
                0,
                XRegisterTag,
                1,
                XRegisterTag,
                2
            );
            EmitHeadChoices(comparisons, pass, finish);
            Mark(pass);
            owner.MoveToX0(XRegisterTag, 2);
            EmitRegisterTailTarget(step, 1);
            Mark(finish);
            EmitProjectionExit(terminal, 1, 0);

            return true;
        }

        private void EmitProjectionExit(EntryCall[] calls, int live, int source)
        {
            EmitFrameAllocation(live, 0);
            if (source != 0)
            {
                owner.MoveToX0(XRegisterTag, source);
            }

            var at = EmitProjectionChain(calls[..^1]);
            EmitPreparedFrameTail(calls[^1], at, 0);
        }

        private bool TryEmitPairedCellAccumulator(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not
                [
                { Guard: null, Patterns: [var empty, Erlang.Pattern.Variable initial], Body: var result },
                {
                    Guard: null,
                    Patterns: [
                            Erlang.Pattern.List { Items: [Erlang.Pattern.Variable a, Erlang.Pattern.Variable b], Tail: Erlang.Pattern.Variable tail },
                            Erlang.Pattern.Variable saved],
                    Body: Expr.Call
                    {
                        Module: null, DynamicRemote: false, Arguments: [
                                Expr.Variable rest, Expr.List
                        {
                            Items: [Expr.Call { Arguments: [Expr.List { Tail: null } pair, var parameter] } convert],
                            Tail: Expr.Variable accumulator
                        }]
                    } recur
                }
                ]
                || !IsEmptyListPattern(empty) || !DistinctBindings(initial) || !DistinctBindings(
                    a,
                    b,
                    tail,
                    saved
                )
                || ReadProjectionChain(result, initial.Name) is not { Length: >= 2 } finish
                || tail.Name != rest.Name || saved.Name != accumulator.Name || recur.Function != function.Name
                || !MatchesVariables(pair.Items, a, b) || !AttributeLiteral.TryNormalizeConstant(parameter, out var literal)
                || !TryResolveOrdinaryCallTarget(convert, out var module)
                || !entries.TryGetValue((function.Name, function.Arity), out int entry))
            {
                return false;
            }

            int failed = owner.nextLabel - 2;
            int done = Label();
            owner.EmitNonemptyList(0, done);
            owner.EmitListParts(
                0,
                XRegisterTag,
                2,
                XRegisterTag,
                3
            );
            // The second cell test must retain the original arguments on
            // failure. Only a complete pair can allocate its call frame.
            owner.EmitNonemptyList(3, failed);
            EmitFrameAllocation(4, 2, 2 * ConsHeapWords);
            SaveOutgoingX(1, 1);
            owner.EmitListParts(
                3,
                XRegisterTag,
                0,
                YRegisterTag,
                0
            );
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 0);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 2), 0, 0);
            owner.EmitConstant(literal, 1);
            EmitBranchCall(convert with { Module = module }, location);
            EmitOwnedRecordHeap(ConsHeapWords, 1);
            owner.Op(PutList, XRegisterTag, 0);
            owner.Operand(YRegisterTag, 1);
            owner.Operand(XRegisterTag, 1);
            ReloadOutgoingY(0, 0);
            EmitTailLocal(entry, function.Arity, 2);
            Mark(done);
            owner.EmitNilTest(XRegisterTag, 0, failed);
            EmitProjectionExit(finish, function.Arity, 1);

            return true;
        }

        private bool TryEmitBoxedMapCall(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || !function.IsRecursiveListMapper || function.IsStrictRecursiveListMapper
                || !function.HasNilTerminatedMapperResult || !HasBoxedMapExit(function) || function.Arity != 1 || function.RecursiveGenerator is not
                {
                    Qualifiers: [ComprehensionQualifier.Generator { Strict: false, Source: var source }]
                }
                || function.Clauses[0] is not
                {
                    Guard: null, Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Variable item], Tail: Erlang.Pattern.Variable tail }],
                    Body: Expr.List
                    {
                        Items: [Expr.List { Tail: null, Items: [Expr.Call convert] }],
                        Tail: Expr.Call { Module: null, DynamicRemote: false } recur
                    }
                }
                || !DistinctBindings(item, tail) || !MatchesVariables(convert.Arguments, item)
                || !TryResolveOrdinaryCallTarget(convert, out var module)
                || recur.Function != function.Name || !MatchesVariables(recur.Arguments, tail)
                || !entries.TryGetValue((function.Name, 1), out int entry))
            {
                return false;
            }

            int done = Label();
            owner.EmitNonemptyList(0, done);
            EmitFrameAllocation(1, 1);
            owner.EmitListParts(
                0,
                XRegisterTag,
                0,
                YRegisterTag,
                0
            );
            var at = EmitBranchCall(convert with { Module = module }, location);
            owner.Op(Swap, YRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            if (at != location)
            {
                owner.EmitLine(location);
            }

            owner.EmitFieldCall(1, entry);
            EmitOwnedRecordHeap(2 * ConsHeapWords, 1);
            EmitBranchCons(() => owner.Operand(YRegisterTag, 0), null, 1);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 1), 0, 0);
            owner.EmitFrameReturn(1);
            if (source is Expr.Call
                {
                    Function: AutoImportNames.BinaryToList, Arguments.Count: 1, DynamicRemote: false
                } producer && owner.ResolvesErlangBif(producer))
            {
                Mark(done);
                owner.instructions.WriteByte(Return);
            }
            else
            {
                EmitRecursiveListMappingEnd(function, done);
            }

            return true;
        }

        private bool TryEmitMixedBinarySelector(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Arity != 1 || function.Clauses.Count < 4)
            {
                return false;
            }

            var atoms = new SortedDictionary<Atom, Term>(AtomDispatchOrder);
            Term? tuple = null;
            Term? alternative = null;
            foreach (var row in function.Clauses)
            {
                if (row.Guard is not null || !AttributeLiteral.TryNormalizeConstant(row.Body, out var value)
                    || value is not BitString)
                {
                    return false;
                }

                if (row.Patterns[0] is Erlang.Pattern.Literal { Value: Atom atom })
                {
                    if (!atoms.TryAdd(atom, value))
                    {
                        return false;
                    }
                }
                else if (tuple is null && row.Patterns[0] is Erlang.Pattern.Tuple fields
                    && ReadClosedTuplePatternLiteral(fields) is { } literal)
                {
                    tuple = literal;
                    alternative = value;
                }
                else
                {
                    return false;
                }
            }

            if (tuple is null || alternative is null)
            {
                return false;
            }

            int failure = owner.nextLabel - 2;
            int ordinary = Label();
            var branches = new Dictionary<Term, int>();
            foreach (var value in atoms.Values.Reverse().Distinct())
            {
                branches.Add(value, Label());
            }

            // The tuple domain is disjoint from atoms. An exact comparison
            // against a ground tuple preserves the incoming X0 on failure.
            owner.Op(ExactEqualTest, LabelTag, ordinary);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(tuple);
            owner.EmitLiteralReturn(alternative);
            Mark(ordinary);
            EmitAtomMatrixSelection(0, failure, atoms.Select(pair => (pair.Key, branches[pair.Value])));
            foreach (var branch in branches)
            {
                Mark(branch.Value);
                owner.EmitLiteralReturn(branch.Key);
            }

            return true;
        }
    }
}
