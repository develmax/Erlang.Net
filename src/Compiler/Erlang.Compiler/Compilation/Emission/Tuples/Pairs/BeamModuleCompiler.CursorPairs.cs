using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // Flatten the append of two map scans into a scan carrying the
        // already collected right hand side. Match failure skips the current
        // pair. The only normal return is a proper list of two-tuples.
        internal static (FunctionDefinition Parent, IReadOnlyList<(FunctionDefinition Function, BeamSourceLocation Location)> Helpers)?
            ExtractCursorPairs(
                BeamModuleCompiler compiler,
                FunctionDefinition function,
                BeamSourceLocation location,
                HashSet<(string Name, int Arity)> declared,
                IReadOnlyDictionary<(string Name, int Arity), FunctionDefinition> localFunctions
            )
        {
            if (compiler.ModuleOptimizationDisabled || !compiler.SsaTypeInferenceEnabled || compiler.OnLoadFunction is not null
                || compiler.IsDeclaredNative((function.Name, function.Arity)) || function.Clauses is not
                [
                {
                    Guard: null,
                    Patterns: [Erlang.Pattern.Variable a, Erlang.Pattern.Variable b, Erlang.Pattern.Variable c, Erlang.Pattern.Variable d],
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable joined,
                            Value: Expr.Binary
                            {
                                Operator: ErlangOperators.Append,
                                Left: Expr.ListComprehension left,
                                Right: Expr.ListComprehension right
                            }
                        } append,
                            Expr.Match { Pattern: Erlang.Pattern.Variable mapped, Value: Expr.ListComprehension single } fromMap,
                            Expr.Match { Pattern: Erlang.Pattern.Variable converted, Value: Expr.ListComprehension pairs } fromList,
                            ..
                        ]
                    } sequence
                } clause] || !DistinctBindings(
                    a,
                    b,
                    c,
                    d,
                    joined,
                    mapped,
                    converted
                ))
            {
                return null;
            }

            var nodes = LocalFunctionEntries.Walk(sequence).ToArray();
            if (nodes.Any(node => node is Expr.Fun or Expr.Try or Expr.Catch or Expr.Receive or Expr.Maybe
                    or Expr.MapComprehension or Expr.BinaryComprehension)
                || nodes.OfType<Expr.ListComprehension>().Count() != 4)
            {
                return null;
            }

            const string suffix = "@BeamCollectedPairs";
            var steps = sequence.Items.ToArray();
            var helpers = new List<(FunctionDefinition Function, BeamSourceLocation Location)>();
            var loops = new List<PairLoop>();
            var outer = new HashSet<string>(StringComparer.Ordinal) { a.Name, b.Name, c.Name, d.Name };
            if (Scan(right, b, false) is not { } tail || Scan(left, a, true) is not { } front)
            {
                return null;
            }

            outer.Add(joined.Name);
            if (Scan(single, c, false) is not { } middle)
            {
                return null;
            }

            outer.Add(mapped.Name);
            if (pairs is not
                {
                    Items: [Expr.Tuple
                    {
                        Items: [Expr.Variable k, Expr.Call
                        { DynamicRemote: false, Arguments: [Expr.Variable v] } convert]
                    } element],
                    Qualifiers: [ComprehensionQualifier.Generator
                    {
                        Strict: false,
                        Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable key, Erlang.Pattern.Variable value] } pattern,
                        Source: Expr.Variable source
                    } generator]
                } || source.Name != joined.Name || generator.GeneratorLine <= 0 || !DistinctBindings(key, value)
                || outer.Contains(key.Name) || outer.Contains(value.Name)
                || k.Name != key.Name || v.Name != value.Name || !Ordinary(convert))
            {
                return null;
            }

            var name = MappingName(
                function.Name,
                function.Arity,
                loops.Count,
                loops.Count
            );
            if (declared.Contains((name, 1)))
            {
                return null;
            }

            var helper = BuildRecursiveMapping(
                name,
                pattern,
                element,
                [],
                properInput: true
            );
            var file = generator.GeneratorFile ?? pairs.PreprocessorFile ?? location.File;
            loops.Add(new PairLoop(name, 1, convert));
            helpers.Add((helper, new BeamSourceLocation(file, generator.GeneratorLine)));
            steps[0] = append with
            {
                Value = new Expr.Sequence([new Expr.Match(new Erlang.Pattern.Variable(suffix), tail), front])
            };
            steps[1] = fromMap with { Value = middle };
            steps[2] = fromList with
            {
                Value = new Expr.Call(null, name, [source]) { SourceLine = generator.GeneratorLine, PreprocessorFile = file }
            };
            var parent = function with { Clauses = [clause with { Body = sequence with { Items = steps } }] };
            RegisterPairLoops(
                compiler,
                function,
                declared,
                loops.ToArray()
            );

            return (parent, helpers);

            bool Ordinary(Expr.Call transform) => transform.Module != ErlangModuleNames.Module
                && compiler.CanUseRecursiveListOperand(transform, localFunctions)
                && (transform.Module is not null || localFunctions.ContainsKey((transform.Function, 1))
                    && !compiler.IsDeclaredNative((transform.Function, 1)));

            Expr.Case? Scan(Expr.ListComprehension item, Erlang.Pattern.Variable input, bool appendToTail)
            {
                if (item is not
                    {
                        Items: [Expr.Tuple { Items: [Expr.Variable projected, var output] } pair],
                        Qualifiers: [ComprehensionQualifier.MapGenerator
                        {
                            Strict: false, Pattern: Erlang.Pattern.Tuple { Items: [var leftPattern, var rightPattern] },
                            Source: Expr.Variable collection
                        } cursor]
                    }
                    || cursor.SourceLine <= 0 || collection.Name != input.Name)
                {
                    return null;
                }

                string id = MappingName(
                    function.Name,
                    function.Arity,
                    loops.Count,
                    loops.Count
                );
                int width = appendToTail ? 2 : 1;
                if (declared.Contains((id, width)))
                {
                    return null;
                }

                var bindings = new HashSet<string>(outer, StringComparer.Ordinal);
                PairLoop loop;
                if (leftPattern is Erlang.Pattern.Tuple keys && rightPattern is Erlang.Pattern.Tuple values && output is Expr.Variable selected
                    && ReadField(keys, projected.Name) is int x && ReadField(values, selected.Name) is int y)
                {
                    loop = new PairLoop(
                        id,
                        width,
                        null,
                        true,
                        keys.Items.Count,
                        x,
                        values.Items.Count,
                        y
                    );
                }
                else if (loops.Count >= 2 && !appendToTail && leftPattern is Erlang.Pattern.Variable keyBinding && rightPattern is Erlang.Pattern.Variable valueBinding
                    && BindOnce(bindings, keyBinding, valueBinding) && keyBinding.Name == projected.Name
                    && output is Expr.Call { DynamicRemote: false, Arguments: [Expr.Variable argument] } apply
                    && valueBinding.Name == argument.Name && Ordinary(apply))
                {
                    loop = new PairLoop(
                        id,
                        width,
                        apply,
                        true
                    );
                }
                else
                {
                    return null;
                }

                var lifted = BuildMapIteratorHelper(
                    id,
                    leftPattern,
                    rightPattern,
                    pair,
                    null,
                    skipRejectedPair: loop.Transform is null
                );
                if (appendToTail)
                {
                    var pass = new Expr.Variable(suffix);
                    lifted = lifted with
                    {
                        Arity = width,
                        Clauses = lifted.Clauses.Select(row => row with
                        {
                            Patterns = [.. row.Patterns, new Erlang.Pattern.Variable(suffix)],
                            Body = IsNilExpression(row.Body) ? pass : BeamTargetedInlining.Rewrite(
                                row.Body,
                                expr => expr is Expr.Call { Module: null } call && call.Function == id
                                    ? call with { Arguments = [.. call.Arguments, pass] } : expr
                            )
                        }).ToArray()
                    };
                }

                string variable = MapIteratorCursor + loops.Count;
                var current = new Expr.Variable(variable);
                var sourceFile = item.PreprocessorFile ?? location.File;
                loops.Add(loop);
                helpers.Add((lifted, new BeamSourceLocation(sourceFile, cursor.SourceLine)));
                var start = new Expr.Call(MapIteratorModule, MapIteratorStart, [collection])
                {
                    SourceLine = cursor.SourceLine,
                    PreprocessorFile = sourceFile
                };
                var reject = MapIteratorGeneratorError(collection) with
                {
                    SourceLine = cursor.SourceLine,
                    PreprocessorFile = sourceFile
                };
                var collect = new Expr.Call(null, id, appendToTail ? [current, new Expr.Variable(suffix)] : [current])
                {
                    SourceLine = cursor.SourceLine,
                    PreprocessorFile = sourceFile
                };

                return new Expr.Case(
                    start,
                    [
                    new Clause([new Erlang.Pattern.Literal(Nil.Value)], null, reject),
                    new Clause([new Erlang.Pattern.Variable(variable)], null, collect)
                ]
                );

                int? ReadField(Erlang.Pattern.Tuple tuple, string expected)
                {
                    int? found = null;
                    for (int i = 0; i < tuple.Items.Count; i++)
                    {
                        if (IsEffectWildcard(tuple.Items[i]))
                        {
                            continue;
                        }

                        if (tuple.Items[i] is not Erlang.Pattern.Variable field || !BindOnce(bindings, field))
                        {
                            return null;
                        }

                        if (field.Name == expected)
                        {
                            found = i;
                        }
                    }

                    return found;
                }
            }
        }

        private bool TryEmitCursorPairs(FunctionDefinition function)
        {
            if (!owner.pairLoops.TryGetValue((function.Name, function.Arity), out var plan)
                || !plan.Loops[0].Iterator)
            {
                return false;
            }

            if (plan.Index < 0)
            {
                return TryEmitCursorAppend(function, plan.Loops);
            }

            var loop = plan.Loops[plan.Index];
            string? module = null;
            if (!entries.TryGetValue((loop.Name, loop.Arity), out int entry)
                || loop.Transform is { } apply && !TryResolveOrdinaryCallTarget(apply, out module))
            {
                return false;
            }

            if (!loop.Iterator)
            {
                // The sole first caller consumes the concatenated pair scans.
                // Both scans either raise or construct a proper list of pairs.
                // The recursive edge receives a tail of that same list.
                if (loop.Transform is not { } conversion)
                {
                    return false;
                }

                int empty = Label();
                owner.EmitNonemptyList(0, empty);
                EmitFrameAllocation(1, 2);
                owner.EmitListParts(
                    0,
                    XRegisterTag,
                    0,
                    YRegisterTag,
                    1
                );
                EmitRangeProjection(0, 0, 0);
                owner.EmitTuplePart(0, 1, 0);
                var previous = EmitBranchCall(conversion with { Module = module }, location);
                owner.Op(Swap, YRegisterTag, 1);
                owner.Operand(XRegisterTag, 0);
                owner.EmitArithmeticLine(location.Line, ref previous);
                owner.EmitFieldCall(1, entry);
                EmitSavedPairCons();
                Mark(empty);
                owner.instructions.WriteByte(Return);

                return true;
            }

            const int continuation = 2;
            const int cursorWidth = 3;
            int frame = loop.Arity - 1;
            int tuple = Label();
            int skip = loop.Transform is null ? Label() : 0;
            int end = Label();
            int invalid = Label();
            owner.EmitNonemptyList(0, tuple);
            EmitFrameAllocation(loop.Arity, frame);
            if (frame != 0)
            {
                SaveOutgoingX(1, 0);
            }

            Call(MapIteratorModule, MapIteratorRefill, 1);
            if (frame != 0)
            {
                ReloadOutgoingY(0, 1);
            }

            EmitTailLocal(entry, loop.Arity, frame);
            Mark(tuple);
            owner.Op(IsTuple, LabelTag, end);
            owner.Operand(XRegisterTag, 0);
            owner.Op(TestArity, LabelTag, invalid);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(BeamWire.UnsignedTag, cursorWidth);
            if (loop.Transform is { } transform)
            {
                // The value must be converted before advancing the cursor.
                // Keep the entire cursor to project its key after recursion.
                EmitGeneralFrame(1, 1, 2);
                SaveOutgoingX(0, 1);
                owner.EmitTuplePart(0, 1, 0);
                var at = EmitBranchCall(transform with { Module = module }, location);
                EmitSavedRecordField(1, continuation, 1);
                SaveOutgoingX(0, 0);
                owner.MoveToX0(XRegisterTag, 1);
                owner.EmitArithmeticLine(location.Line, ref at);
                owner.EmitFieldCall(loop.Arity, entry);
                EmitOwnedRecordHeap(3 + ConsHeapWords, 1);
                EmitSavedRecordField(1, 0, 1);
                owner.EmitTupleHeader(XRegisterTag, 2, 1);
                owner.Operand(XRegisterTag, 1);
                owner.Operand(YRegisterTag, 0);
            }
            else
            {
                // Save the two checked containers, not the deferred fields.
                // Extract the continuation before either test can reject.
                int key = loop.Arity;
                int next = key + 1;
                owner.EmitTuplePart(0, 0, key);
                owner.EmitTuplePart(0, continuation, next);
                EmitTupleArityGuard(key, loop.KeyWidth, skip);
                owner.EmitTuplePart(0, 1, 0);
                EmitTupleArityGuard(0, loop.ValueWidth, skip);
                EmitFrameAllocation(next + 1, 2);
                SaveOutgoingX(key, 0);
                SaveOutgoingX(0, 1);
                owner.MoveToX0(XRegisterTag, next);
                owner.EmitFieldCall(loop.Arity, entry);
                EmitOwnedRecordHeap(3 + ConsHeapWords, 1);
                EmitSavedRecordField(1, loop.ValueField, 1);
                EmitSavedRecordField(0, loop.KeyField, 2);
                owner.EmitTupleHeader(XRegisterTag, 2, 1);
                owner.Operand(XRegisterTag, 2);
                owner.Operand(XRegisterTag, 1);
            }

            EmitBranchCons(() => owner.Operand(XRegisterTag, 1), 0, 0);
            owner.EmitFrameReturn(2);
            if (skip != 0)
            {
                Mark(skip);
                owner.MoveToX0(XRegisterTag, loop.Arity + 1);
                EmitTailLocal(entry, loop.Arity, null);
            }

            Mark(end);
            owner.EmitAtomTest(0, MapIteratorEnd, invalid);
            if (frame == 0)
            {
                owner.EmitConstant(Nil.Value, 0);
            }
            else
            {
                owner.MoveToX0(XRegisterTag, 1);
            }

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


        private bool TryEmitCursorAppend(FunctionDefinition function, PairLoop[] loops)
        {
            if (loops.Length != 4 || loops.Any(loop => !entries.ContainsKey((loop.Name, loop.Arity)))
                || function.Clauses is not
                [
                    {
                        Patterns: [Erlang.Pattern.Variable a, Erlang.Pattern.Variable b, Erlang.Pattern.Variable c, Erlang.Pattern.Variable d],
                        Body: Expr.Sequence
                        {
                            Items: [
                            Expr.Match
                            {
                                Pattern: Erlang.Pattern.Variable joined,
                                Value: Expr.Sequence
                                {
                                    Items: [
                                        Expr.Match { Pattern: Erlang.Pattern.Variable saved, Value: Expr.Case tail },
                                        Expr.Case front]
                                }
                            },
                            Expr.Match { Pattern: Erlang.Pattern.Variable mapped, Value: Expr.Case middle },
                            Expr.Match { Pattern: Erlang.Pattern.Variable converted, Value: Expr.Call convert },
                            Expr.Match { Pattern: Erlang.Pattern.Variable suffix, Value: var project },
                            Expr.Match
                            {
                                Pattern: Erlang.Pattern.Variable all, Value: Expr.Binary
                                {
                                    Operator: ErlangOperators.Append, Left: Expr.Variable x,
                                    Right: Expr.Binary
                                    {
                                        Operator: ErlangOperators.Append, Left: Expr.Variable y, Right: Expr.Variable z
                                    } inner
                                } outer
                            }, ..]
                        } sequence
                    }]
                || !DistinctBindings(
                    a,
                    b,
                    c,
                    d,
                    joined,
                    mapped,
                    converted,
                    suffix,
                    all
                )
                || x.Name != converted.Name || y.Name != mapped.Name || z.Name != suffix.Name
                || ReadProjectionChain(project, d.Name) is not { } finalList
                || convert.Module is not null || convert.DynamicRemote || convert.Function != loops[3].Name
                || !MatchesVariables(convert.Arguments, joined)
                || ReadStart(
                    tail,
                    loops[0],
                    b,
                    null
                ) is not { } readTail
                || ReadStart(
                    front,
                    loops[1],
                    a,
                    saved
                ) is not { } readFront
                || ReadStart(
                    middle,
                    loops[2],
                    c,
                    null
                ) is not { } readMiddle)
            {
                return false;
            }

            var used = new HashSet<string>(StringComparer.Ordinal)
            {
                a.Name, b.Name, c.Name, d.Name, joined.Name, mapped.Name, converted.Name, suffix.Name, all.Name
            };
            string current = all.Name;
            var reductions = new List<EntryCall>();
            for (int i = 5; i < sequence.Items.Count; i++)
            {
                var step = sequence.Items[i];
                if (i + 1 == sequence.Items.Count && step is Expr.Variable result && result.Name == current)
                {
                    break;
                }

                if (step is Expr.Match { Pattern: Erlang.Pattern.Variable binding, Value: Expr.Call call }
                    && i + 1 < sequence.Items.Count && BindOnce(used, binding)
                    && ReadEntryCall(call, [current]) is { } reduce)
                {
                    reductions.Add(reduce);
                    current = binding.Name;
                }
                else if (step is Expr.Call finish && i + 1 == sequence.Items.Count && ReadEntryCall(finish, [current]) is { } last)
                {
                    reductions.Add(last);
                }
                else
                {
                    return false;
                }
            }

            if (reductions.Count == 0)
            {
                return false;
            }

            EmitBranchFrame(function.Arity, 0);
            owner.MoveToX0(XRegisterTag, 1);
            var at = Start(
                readTail,
                loops[0],
                2,
                location
            );
            SaveOutgoingX(0, 2);
            ReloadOutgoingY(3, 0);
            at = Start(
                readFront,
                loops[1],
                3,
                at
            );
            SaveOutgoingX(0, 3);
            ReloadOutgoingY(1, 0);
            at = Start(
                readMiddle,
                loops[2],
                1,
                at
            );
            owner.Op(Swap, YRegisterTag, 3);
            owner.Operand(XRegisterTag, 0);
            at = EmitBranchCall(convert, at);
            SaveOutgoingX(0, 2);
            ReloadOutgoingY(0, 0);
            EmitRangeTrim(2, 2);
            at = EmitProjectionChain(finalList, at);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            ReloadOutgoingY(1, 0);
            EmitFrameInitialization(1, 2);
            owner.EmitArithmeticLine(inner.SourceLine, ref at);
            EmitAppend();
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            ReloadOutgoingY(0, 0);
            EmitRangeTrim(2, 0);
            owner.EmitArithmeticLine(outer.SourceLine, ref at);
            EmitAppend();
            at = EmitProjectionChain(reductions.SkipLast(1).ToArray(), at);
            EmitEntryCallArguments(reductions[^1]);
            EmitPreparedFrameTail(reductions[^1], at, 0);

            return true;

            static Expr.Call? ReadStart(
                Expr.Case site,
                PairLoop loop,
                Erlang.Pattern.Variable input,
                Erlang.Pattern.Variable? retained
            )
            {
                if (site is not
                    {
                        Value: Expr.Call { Module: MapIteratorModule, Function: MapIteratorStart, DynamicRemote: false } start,
                        Clauses: [
                        { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Nil }] },
                        { Guard: null, Patterns: [Erlang.Pattern.Variable cursor], Body: Expr.Call { Module: null, DynamicRemote: false } call }]
                    }
                    || !MatchesVariables(start.Arguments, input) || call.Function != loop.Name
                    || !MatchesVariables(call.Arguments, retained is null ? [cursor] : [cursor, retained]))
                {
                    return null;
                }

                return start;
            }

            BeamSourceLocation Start(
                Expr.Call start,
                PairLoop loop,
                int slot,
                BeamSourceLocation previous
            )
            {
                int proceed = Label();
                var line = EmitBranchCall(start, previous);
                owner.EmitNilTest(XRegisterTag, 0, proceed);
                EmitOwnedRecordHeap(3, 0);
                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.Operand(AtomTag, owner.Intern(ComprehensionErrorReasons.BadGenerator));
                owner.Operand(YRegisterTag, slot);
                owner.Op(TailExternalCallWithFrame, BeamWire.UnsignedTag, 1);
                owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, AutoImportNames.Error, 1));
                owner.Operand(BeamWire.UnsignedTag, function.Arity);
                Mark(proceed);
                if (loop.Arity == 2)
                {
                    ReloadOutgoingY(slot - 1, 1);
                }

                EmitFrameInitialization(slot + 1 - loop.Arity, slot + 1);
                owner.EmitFieldCall(loop.Arity, entries[(loop.Name, loop.Arity)]);

                return line;
            }
        }
    }
}
