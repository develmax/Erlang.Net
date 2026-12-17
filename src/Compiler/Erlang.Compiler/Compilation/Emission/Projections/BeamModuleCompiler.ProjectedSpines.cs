using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed record GeneratorProjection(int Width, int Field);

    private sealed record ProjectedSpine(
        int Width,
        int Field,
        Atom Tag,
        Expr.Call Source,
        Expr.Call Finish,
        Expr.Call First,
        Expr.Call Second,
        GeneratorProjection[] Path,
        Expr.Call? Distinct = null,
        Expr.Call? Keys = null,
        Atom? Required = null
    );

    private readonly Dictionary<(string Name, int Arity), ProjectedSpine> projectedSpines = [];

    private sealed partial class GeneralEmitter
    {
        // A dependent generator resumes the outer cursor after the inner
        // source runs out. A separate key scan instead captures the original
        // input, which is live throughout the group-producing loop.
        internal static (FunctionDefinition Parent, IReadOnlyList<(FunctionDefinition Function, BeamSourceLocation Location)> Helpers)?
            ExtractProjectedSpines(
                BeamModuleCompiler compiler,
                FunctionDefinition function,
                BeamSourceLocation location,
                HashSet<(string Name, int Arity)> declared,
                IReadOnlyDictionary<(string Name, int Arity), FunctionDefinition> localFunctions
            )
        {
            if (compiler.ModuleOptimizationDisabled || !compiler.SsaTypeInferenceEnabled || compiler.OnLoadFunction is not null
                || compiler.IsDeclaredNative((function.Name, function.Arity)) || function.IsInlineFailure
                || function.Clauses is not [{ Guard: null, Patterns: [var head, ..] } clause])
            {
                return null;
            }

            Pattern.Variable? retained = null;
            if (head is AliasPattern alias && !TryReadPatternAlias(alias, out retained, out head))
            {
                return null;
            }

            if (head is not Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom tag }, ..] fields }
                || FindProjectedBinding(fields, 1) is not int field || fields[field] is not Erlang.Pattern.Variable bound)
            {
                return null;
            }

            var names = new HashSet<string>(StringComparer.Ordinal);
            if (!BindOnce(names, bound))
            {
                return null;
            }

            if (retained is null && clause.Patterns.Count == 1 && clause.Body is Expr.MapComprehension
                {
                    SourceLine: > 0,
                    Fields: [{ Exact: false, Key: Expr.Variable k, Value: Expr.Variable v }],
                    Qualifiers: [
                        ComprehensionQualifier.Generator
                    {
                        Strict: false, GeneratorLine: > 0,
                        Pattern: Erlang.Pattern.Tuple tuple,
                        Source: Expr.Call { Arguments: [Expr.Variable input] } read
                    } rows,
                        ComprehensionQualifier.Generator
                    {
                        Strict: false, GeneratorLine: > 0, Source: Expr.Variable nested,
                        Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable key, Erlang.Pattern.Variable value] } pair
                    } pairs]
                } map
                && input.Name == bound.Name && SafeTarget(read)
                && k.Name == key.Name && v.Name == value.Name
                && tuple.Items.All(item => IsWildcard(item) || item is Erlang.Pattern.Any
                    || item is Erlang.Pattern.Variable binding && BindOnce(names, binding))
                && BindOnce(names, key, value))
            {
                int column = Array.FindIndex(tuple.Items.ToArray(), item => item is Erlang.Pattern.Variable name && name.Name == nested.Name);
                if (column < 0 || nested.Name == VariableScopeNames.Wildcard)
                {
                    return null;
                }

                string outerName = MappingName(
                    function.Name,
                    function.Arity,
                    0,
                    0
                );
                string innerName = MappingName(
                    function.Name,
                    function.Arity,
                    1,
                    1
                );
                var remainder = new Erlang.Pattern.Variable("@BeamOuterRemainder");
                if (names.Contains(remainder.Name))
                {
                    return null;
                }

                var outer = BuildRecursiveMapping(
                    outerName,
                    tuple,
                    nested,
                    []
                );
                var outerClauses = outer.Clauses.ToArray();
                var tail = (Erlang.Pattern.Variable)((Erlang.Pattern.List)outerClauses[0].Patterns[0]).Tail!;
                var second = Invoke(innerName, [nested, new Expr.Variable(tail.Name)], pairs);
                outerClauses[0] = outerClauses[0] with
                {
                    Body = second
                };
                outer = outer with
                {
                    Clauses = outerClauses
                };

                var inner = BuildRecursiveMapping(
                    innerName,
                    pair,
                    new Expr.Tuple([k, v]),
                    [remainder]
                );
                var innerClauses = inner.Clauses.ToArray();
                innerClauses[^2] = innerClauses[^2] with
                {
                    Patterns = [innerClauses[^2].Patterns[0], remainder],
                    Body = new Expr.Call(null, outerName, [new Expr.Variable(remainder.Name)])
                };
                inner = inner with
                {
                    Clauses = innerClauses
                };

                var first = Invoke(outerName, [read], rows);
                var finish = new Expr.Call(MapModuleNames.Module, MapModuleNames.FromList, [first])
                {
                    SourceLine = map.SourceLine,
                    PreprocessorFile = map.PreprocessorFile ?? location.File
                };
                var plan = new ProjectedSpine(
                    fields.Count,
                    field,
                    tag,
                    read,
                    finish,
                    first,
                    second,
                    [new(tuple.Items.Count, column)]
                );

                return Register(plan, finish, [(inner, Where(pairs)), (outer, Where(rows))]);
            }

            if (retained is null || clause.Patterns is not [_, Erlang.Pattern.Variable source]
                || clause.Body is not Expr.Sequence
                {
                    Items: [
                        Expr.Match
                    {
                        Pattern: Erlang.Pattern.Variable data,
                        Value: Expr.Call { Arguments: [Expr.Variable arg] } fetch
                    } bindData,
                        Expr.Match
                    {
                        Pattern: Erlang.Pattern.Variable groups,
                        Value: Expr.ListComprehension
                        {
                            Items: [Expr.Tuple { Items: [Expr.Variable groupKey, Expr.ListComprehension members] }],
                            Qualifiers: [ComprehensionQualifier.Generator
                            {
                                Strict: false, GeneratorLine: > 0, Pattern: Erlang.Pattern.Variable selected,
                                Source: Expr.Call
                                {
                                    Module: ListModuleNames.Module, Function: ListModuleNames.UniqueSort, DynamicRemote: false,
                                    Arguments: [Expr.ListComprehension keys]
                                } distinct
                            } grouping]
                        }
                    } bindGroups,
                        Expr.Match
                    {
                        Pattern: Erlang.Pattern.Literal { Value: Atom expected },
                        Value: Expr.Call { Arguments: [Expr.Variable target, Expr.Variable result] } publish
                    } checkedCall,
                        Expr.Variable returned]
                } sequence
                || !BindOnce(
                    names,
                    retained,
                    source,
                    data,
                    groups,
                    selected
                )
                || !SafeTarget(fetch) || !SafeTarget(publish) || arg.Name != source.Name
                || target.Name != bound.Name || result.Name != groups.Name || returned.Name != retained.Name
                || groupKey.Name != selected.Name || keys is not
                {
                    Items: [Expr.Variable projected],
                    Qualifiers: [ComprehensionQualifier.Generator
                    {
                        Strict: false, GeneratorLine: > 0, Source: Expr.Variable keyInput
                    } scan]
                }
                || members is not
                {
                    Items: [Expr.Variable row],
                    Qualifiers: [
                        ComprehensionQualifier.Generator
                    {
                        Strict: false, GeneratorLine: > 0, Pattern: AliasPattern capture, Source: Expr.Variable memberInput
                    } select,
                        ComprehensionQualifier.Filter
                    {
                        Expression: Expr.Binary
                        {
                            Operator: ErlangOperators.ExactEqual, Left: Expr.Variable candidate, Right: Expr.Variable requested
                        } equal
                    }]
                }
                || keyInput.Name != data.Name || memberInput.Name != data.Name || requested.Name != selected.Name
                || !TryReadPatternAlias(capture, out var item, out var shape) || row.Name != item.Name
                || ReadGeneratorPath(scan.Pattern, projected.Name) is not { } path
                || ReadGeneratorPath(shape, candidate.Name) is not { } filterPath || !path.SequenceEqual(filterPath)
                || projected.Name == VariableScopeNames.Wildcard
                || projected.Name != selected.Name && names.Contains(projected.Name)
                || !BindOnce(names, item, new Erlang.Pattern.Variable(candidate.Name)))
            {
                return null;
            }

            // Core numbers the source computation first. SSA visits the
            // enclosing generator then the filter, before its input loop.
            string keyName = MappingName(
                function.Name,
                function.Arity,
                0,
                2
            );
            string groupName = MappingName(
                function.Name,
                function.Arity,
                1,
                0
            );
            string memberName = MappingName(
                function.Name,
                function.Arity,
                2,
                1
            );
            var keyLoop = BuildRecursiveMapping(
                keyName,
                scan.Pattern,
                projected,
                []
            );
            var memberLoop = BuildRecursiveMapping(
                memberName,
                capture,
                row,
                [selected],
                filter: (equal, true)
            );
            var membersCall = Invoke(memberName, [memberInput, groupKey], select);
            var groupingLoop = BuildRecursiveMapping(
                groupName,
                selected,
                new Expr.Tuple([groupKey, membersCall]),
                [data],
                properInput: true
            );
            var keysCall = Invoke(keyName, [keyInput], scan);
            var sorted = distinct with
            {
                Arguments = [keysCall]
            };
            var grouped = Invoke(groupName, [sorted, new Expr.Variable(data.Name)], grouping);
            var body = sequence with
            {
                Items = [bindData, bindGroups with { Value = grouped }, checkedCall, returned]
            };
            var groupingPlan = new ProjectedSpine(
                fields.Count,
                field,
                tag,
                fetch,
                publish,
                grouped,
                membersCall,
                path,
                sorted,
                keysCall,
                expected
            );

            return Register(groupingPlan, body, [(memberLoop, Where(select)), (groupingLoop, Where(grouping)), (keyLoop, Where(scan))]);

            BeamSourceLocation Where(ComprehensionQualifier.Generator generator) =>
                new(generator.GeneratorFile ?? location.File, generator.GeneratorLine);

            Expr.Call Invoke(string name, IReadOnlyList<Expr> parameters, ComprehensionQualifier.Generator generator) =>
                new(null, name, parameters)
                {
                    SourceLine = generator.GeneratorLine,
                    PreprocessorFile = Where(generator).File
                };

            bool SafeTarget(Expr.Call call) =>
                !call.DynamicRemote && call.Module != ErlangModuleNames.Module && compiler.CanUseRecursiveListOperand(call, localFunctions)
                && (call.Module is not null || localFunctions.ContainsKey((call.Function, call.Arguments.Count))
                    && !compiler.IsDeclaredNative((call.Function, call.Arguments.Count)));

            (FunctionDefinition Parent, IReadOnlyList<(FunctionDefinition Function, BeamSourceLocation Location)> Helpers)? Register(
                ProjectedSpine plan,
                Expr rewritten,
                (FunctionDefinition Function, BeamSourceLocation Location)[] helpers
            )
            {
                var parent = (function.Name, function.Arity);
                var signatures = helpers.Select(h => (h.Function.Name, h.Function.Arity)).ToArray();
                if (signatures.Any(declared.Contains))
                {
                    return null;
                }

                compiler.projectedSpines.Add(parent, plan);
                foreach (var signature in signatures)
                {
                    compiler.projectedSpines.Add(signature, plan);
                    declared.Add(signature);
                }
                compiler.recursiveDefinitionOrder.Add(parent, signatures.Select(s => (s.Name, (int?)s.Arity)).ToArray());

                return (function with
                {
                    Clauses = [clause with { Body = rewritten }]
                }, helpers);
            }
        }

        private static int? FindProjectedBinding(IReadOnlyList<Erlang.Pattern> patterns, int start)
        {
            int? index = null;
            for (int i = start; i < patterns.Count; i++)
            {
                if (IsWildcard(patterns[i]) || patterns[i] is Erlang.Pattern.Any)
                {
                    continue;
                }

                if (index.HasValue)
                {
                    return null;
                }
                index = i;
            }

            return index;
        }

        private static GeneratorProjection[]? ReadGeneratorPath(Erlang.Pattern pattern, string selected)
        {
            var steps = new List<GeneratorProjection>();
            while (pattern is Erlang.Pattern.Tuple tuple && FindProjectedBinding(tuple.Items, 0) is int index)
            {
                steps.Add(new(tuple.Items.Count, index));
                pattern = tuple.Items[index];
            }

            return steps.Count != 0 && pattern is Erlang.Pattern.Variable variable && variable.Name == selected
                ? steps.ToArray() : null;
        }

        private bool TryEmitProjectedSpine(FunctionDefinition function, int failure)
        {
            if (!owner.projectedSpines.TryGetValue((function.Name, function.Arity), out var plan)
                || !entries.TryGetValue((plan.First.Function, plan.First.Arguments.Count), out int first)
                || !entries.TryGetValue((plan.Second.Function, plan.Second.Arguments.Count), out int second))
            {
                return false;
            }

            if (function.Name == plan.First.Function)
            {
                if (plan.Keys is null)
                {
                    EmitDependentSource(plan.Path[0], first, second);
                }
                else
                {
                    EmitCapturedRows(plan.Second, first);
                }

                return true;
            }
            if (function.Name == plan.Second.Function)
            {
                EmitFilteredSpineRow(second, plan.Keys is null ? null : plan.Path, first);

                return true;
            }
            if (function.Name == plan.Keys?.Function)
            {
                EmitProjectedKeyScan(plan.Path, entries[(function.Name, function.Arity)]);

                return true;
            }

            EmitDetailRecordTest(
                0,
                plan.Width,
                plan.Tag,
                failure
            );
            if (plan.Keys is not { } keys)
            {
                EmitFrameAllocation(1, 0);
                owner.EmitTuplePart(0, plan.Field, 0);
                var previous = EmitBranchCall(plan.Source, location);
                owner.EmitFieldCall(1, first);
                EmitRetiredBranch(plan.Finish, 0, previous);

                return true;
            }

            int bad = Label();
            EmitFrameAllocation(2, 2);
            EmitFrameInitialization(0, 1);
            SaveOutgoingX(0, 1);
            owner.MoveToX0(XRegisterTag, 1);
            var at = EmitBranchCall(plan.Source, location);
            SaveOutgoingX(0, 0);
            at = EmitBranchCall(keys, at);
            at = EmitBranchCall(plan.Distinct!, at);
            ReloadOutgoingY(0, 1);
            EmitRangeTrim(1, 1);
            owner.EmitFieldCall(2, first);
            EmitSavedRecordField(0, plan.Field, 1);
            owner.Op(Swap, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            EmitBranchCall(plan.Finish, at);
            owner.EmitAtomTest(0, plan.Required!.Name, bad);
            ReloadOutgoingY(0, 0);
            owner.EmitFrameReturn(1);
            Mark(bad);
            owner.Op(BadMatch, XRegisterTag, 0);

            return true;
        }

        private void EmitDependentSource(GeneratorProjection source, int entry, int inner)
        {
            int skip = Label();
            int empty = Label();
            EmitRelaxedGeneratorHead(1, empty);
            EmitTupleArityGuard(1, source.Width, skip);
            owner.EmitTuplePart(1, source.Field, 1);
            owner.Op(Swap, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            EmitTailLocal(inner, 2, null);
            Mark(skip);
            EmitTailLocal(entry, 1, null);
            owner.EmitMappingEnd(empty, Label());
        }

        private void EmitCapturedRows(Expr.Call select, int entry)
        {
            // The source is the successful result of lists:usort/1; its
            // tails are proper. The retained input dies at the recursive call.
            int done = Label();
            owner.EmitNonemptyList(0, done);
            EmitFrameAllocation(2, 3);
            SaveOutgoingX(1, 2);
            owner.EmitListParts(
                0,
                YRegisterTag,
                1,
                YRegisterTag,
                0
            );
            owner.MoveToX0(XRegisterTag, 1);
            ReloadOutgoingY(1, 1);
            var at = EmitBranchCall(select, location);
            ReloadOutgoingY(0, 2);
            ReloadOutgoingY(2, 1);
            SaveOutgoingX(0, 2);
            EmitRangeTrim(1, 2);
            owner.MoveToX0(XRegisterTag, 2);
            owner.EmitArithmeticLine(location.Line, ref at);
            owner.EmitFieldCall(2, entry);
            EmitSavedPairCons();
            Mark(done);
            owner.instructions.WriteByte(Return);
        }

        private void EmitRelaxedGeneratorHead(int arity, int empty)
        {
            owner.EmitNonemptyList(0, empty);
            owner.EmitListParts(
                0,
                XRegisterTag,
                arity,
                XRegisterTag,
                0
            );
        }

        private void EmitFilteredSpineRow(int entry, GeneratorProjection[]? filter, int outer)
        {
            int skip = Label();
            int empty = Label();
            int invalid = Label();
            EmitRelaxedGeneratorHead(2, empty);
            if (filter is null)
            {
                // Rebuilding a pair from its two unmodified fields can reuse
                // that pair, but only after the complete shape test.
                EmitTupleArityGuard(2, 2, skip);
            }
            else
            {
                int input = 2;
                foreach (var projection in filter)
                {
                    EmitTupleArityGuard(input, projection.Width, skip);
                    owner.EmitTuplePart(input, projection.Field, 3);
                    input = 3;
                }
                owner.Op(ExactEqualTest, LabelTag, skip);
                owner.Operand(XRegisterTag, input);
                owner.Operand(XRegisterTag, 1);
            }
            EmitFrameAllocation(3, 1);
            SaveOutgoingX(2, 0);
            owner.EmitRecursiveCons(entry, 2);
            Mark(skip);
            EmitTailLocal(entry, 2, null);
            if (filter is not null)
            {
                owner.EmitMappingEnd(empty, invalid);

                return;
            }

            Mark(empty);
            owner.EmitNilTest(XRegisterTag, 0, invalid);
            owner.MoveToX0(XRegisterTag, 1);
            EmitTailLocal(outer, 1, null);
            Mark(invalid);
            owner.EmitListMappingError(1, 0, ComprehensionErrorReasons.BadGenerator);
        }

        private void EmitProjectedKeyScan(GeneratorProjection[] path, int entry)
        {
            int skip = Label();
            int empty = Label();
            EmitRelaxedGeneratorHead(1, empty);
            for (int i = 0; i < path.Length; i++)
            {
                EmitTupleArityGuard(1, path[i].Width, skip);
                if (i != path.Length - 1)
                {
                    owner.EmitTuplePart(1, path[i].Field, 1);
                }
            }

            // Shape tests dominate the call. The final projection has no
            // remaining failure edge and can sink to the list constructor.
            EmitFrameAllocation(2, 1);
            SaveOutgoingX(1, 0);
            owner.EmitFieldCall(1, entry);
            EmitOwnedRecordHeap(ConsHeapWords, 1);
            EmitSavedRecordField(0, path[^1].Field, 1);
            EmitDigitCons(XRegisterTag, 1);
            owner.EmitFrameReturn(1);
            Mark(skip);
            EmitTailLocal(entry, 1, null);
            owner.EmitMappingEnd(empty, Label());
        }
    }
}
