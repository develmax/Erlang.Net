using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record MapIteratorCheck(
            Erlang.Pattern.Variable Key,
            Erlang.Pattern.Variable Value,
            Expr.Match Match,
            Atom Expected,
            Expr.Call Effect,
            ComprehensionQualifier.MapGenerator Generator
        );

        private static MapIteratorCheck? ReadMapIteratorCheck(
            Expr.ListComprehension scan,
            Erlang.Pattern.Variable retained
        )
        {
            if (scan is not
                {
                    Items: [Expr.Match
                    {
                        Pattern: Erlang.Pattern.Literal { Value: Atom expected },
                        Value: Expr.Call { DynamicRemote: false } effect
                    } check],
                    Qualifiers: [ComprehensionQualifier.MapGenerator
                    {
                        Strict: false, Source: Expr.Variable source,
                        Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable key, Erlang.Pattern.Variable value] }
                    } generator]
                }
                || generator.SourceLine <= 0 || !DistinctBindings(retained, key, value)
                || source.Name == key.Name || source.Name == value.Name
                || !MatchesVariables(
                    effect.Arguments,
                    retained,
                    key,
                    value
                ))
            {
                return null;
            }

            return new(
                key,
                value,
                check,
                expected,
                effect,
                generator
            );
        }

        // A discarded map-generator result still performs each call and
        // checks its pattern. Lift the captured binding explicitly so that
        // local reachability and ordinary helper numbering see the loop.
        internal static (FunctionDefinition Parent, IReadOnlyList<(FunctionDefinition Function, BeamSourceLocation Location)> Helpers)?
            ExtractCheckedMapIteratorEffects(
                BeamModuleCompiler compiler,
                FunctionDefinition function,
                BeamSourceLocation location,
                HashSet<(string Name, int Arity)> declared
            )
        {
            if (!compiler.SsaTypeInferenceEnabled || compiler.ModuleOptimizationDisabled || function.IsInlineFailure
                || compiler.IsDeclaredNative((function.Name, function.Arity)) || function.Arity != 2 || function.Clauses.Count < 2)
            {
                return null;
            }

            var rewritten = new List<Clause>();
            var helpers = new List<(FunctionDefinition, BeamSourceLocation)>();
            var tags = new HashSet<Atom>();
            foreach (var row in function.Clauses)
            {
                if (row is not
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable input],
                        Body: Expr.Sequence
                        {
                            Items: [
                                Expr.Match
                            {
                                Pattern: Erlang.Pattern.Variable state,
                                Value: Expr.Tuple { Items: [Expr.Literal, Expr.Call { DynamicRemote: false, Arguments: [] }] }
                            },
                                Expr.ListComprehension scan,
                                Expr.Tuple { Items: [Expr.Literal, Expr.Variable result] }
                            ]
                        }
                    }
                    || !tags.Add(tag) || result.Name != state.Name || !DistinctBindings(input, state)
                    || ReadMapIteratorCheck(scan, state) is not { } plan
                    || plan.Generator.Source is not Expr.Variable source || source.Name != input.Name)
                {
                    return null;
                }

                string name = MappingName(
                    function.Name,
                    function.Arity,
                    helpers.Count,
                    helpers.Count
                );
                const int arity = 2;
                if (declared.Contains((name, arity)) || compiler.IsDeclaredNative((name, arity)))
                {
                    return null;
                }

                var lifted = BuildMapIteratorHelper(
                    name,
                    plan.Key,
                    plan.Value,
                    plan.Match,
                    null
                );
                lifted = lifted with
                {
                    Arity = arity,
                    RecursiveGenerator = scan,
                    Clauses = lifted.Clauses.Select(clause => clause with
                    {
                        Patterns = [.. clause.Patterns, state],
                        Body = clause.Body switch
                        {
                            Expr.List { Items: [var check], Tail: Expr.Call next } => new Expr.Sequence([check, Carry(next)]),
                            Expr.Call { Module: null } next when next.Function == name => Carry(next),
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
                var rewrittenSite = ReplaceMapIteratorSite(
                    function with
                    {
                        Clauses = [row]
                    },
                    scan,
                    source,
                    collect,
                    at.Line,
                    at.File
                );
                rewritten.Add(rewrittenSite.Clauses.Single());
                helpers.Add((lifted, at));

                Expr.Call Carry(Expr.Call step) => step with
                {
                    Arguments = [.. step.Arguments, result]
                };
            }

            foreach (var (helper, _) in helpers)
            {
                declared.Add((helper.Name, helper.Arity));
            }

            // The shared lift pass reverses the pending helper list.
            // Preserve Core order within this group of sibling generators.
            helpers.Reverse();

            return (function with
            {
                Clauses = rewritten
            }, helpers);
        }

        private bool TryEmitCheckedMapIteratorLoop(FunctionDefinition function)
        {
            if (function.RecursiveGenerator is not { } scan || function.Arity != 2 || function.Clauses.Count != 4
                || function.Clauses[1] is not
                {
                    Patterns: [_, Erlang.Pattern.Variable state],
                    Body: Expr.Sequence { Items: [Expr.Match, Expr.Call] }
                }
                || ReadMapIteratorCheck(scan, state) is not { } plan
                || !entries.TryGetValue((function.Name, function.Arity), out int entry)
                || !TryResolveOrdinaryCallTarget(plan.Effect, out var module))
            {
                return false;
            }

            int tuple = Label();
            int end = Label();
            int invalid = Label();
            int failed = Label();
            owner.EmitNonemptyList(0, tuple);
            EmitFrameAllocation(2, 1);
            SaveOutgoingX(1, 0);
            Call(MapIteratorModule, MapIteratorRefill, 1);
            ReloadOutgoingY(0, 1);
            EmitTailLocal(entry, 2, 1);

            Mark(tuple);
            EmitProjectionTest(IsTuple, 0, end);
            owner.Op(TestArity, LabelTag, invalid);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 3);
            EmitFrameAllocation(2, 2);
            SaveOutgoingX(1, 1);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitTuplePart(0, 1, 2);
            EmitRangeProjection(0, 2, 0);
            ReloadOutgoingY(1, 0);
            EmitBranchCall(plan.Effect with
            {
                Module = module
            }, location);
            owner.EmitAtomTest(0, plan.Expected.Name, failed);
            ReloadOutgoingY(1, 1);
            ReloadOutgoingY(0, 0);
            EmitTailLocal(entry, 2, 2);

            Mark(end);
            owner.EmitAtomTest(0, MapIteratorEnd, invalid);
            owner.EmitLiteralReturn(Nil.Value);
            Mark(invalid);
            owner.EmitListMappingError(
                1,
                0,
                ComprehensionErrorReasons.BadGenerator,
                default(BeamSourceLocation)
            );
            EmitColumnMatchFailure(
                failed,
                plan.Match,
                XRegisterTag,
                0
            );

            return true;
        }

        private bool TryEmitCheckedMapIteratorOwner(FunctionDefinition function, int failure)
        {
            if (function.Arity != 2 || function.Clauses.Count < 2 || recursiveClosure is not null)
            {
                return false;
            }

            var rows = new SortedDictionary<Atom, Action>(MapKeyOrder);
            foreach (var row in function.Clauses)
            {
                if (row is not
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable input],
                        Body: Expr.Sequence
                        {
                            Items: [
                                Expr.Match
                            {
                                Pattern: Erlang.Pattern.Variable state,
                                Value: Expr.Tuple { Items: [Expr.Literal kind, Expr.Call { Arguments: [] } acquire] }
                            },
                                Expr.Case
                            {
                                Value: Expr.Call { Module: MapIteratorModule, Function: MapIteratorStart } start,
                                Clauses: [
                                {
                                    Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Nil }],
                                    Body: Expr.Call
                                    {
                                        Module: ErlangModuleNames.Module, Function: AutoImportNames.Error,
                                        Arguments: [Expr.Tuple
                                        {
                                            Items: [
                                                        Expr.Literal { Value: Atom { Name: ComprehensionErrorReasons.BadGenerator } },
                                                        Expr.Variable rejected
                                                    ]
                                        }]
                                    }
                                },
                                {
                                    Guard: null, Patterns: [Erlang.Pattern.Variable cursor],
                                    Body: Expr.Call { Module: null, DynamicRemote: false } collect
                                }]
                            },
                                Expr.Tuple { Items: [Expr.Literal status, Expr.Variable result] }
                            ]
                        }
                    }
                    || result.Name != state.Name || !DistinctBindings(state, input, cursor)
                    || rejected.Name != input.Name || !MatchesVariables(start.Arguments, input)
                    || !MatchesVariables(collect.Arguments, cursor, state)
                    || !TryResolveOrdinaryCallTarget(acquire, out var module)
                    || !localFunctions.TryGetValue((collect.Function, 2), out var helper)
                    || helper.RecursiveGenerator is not { } scan || ReadMapIteratorCheck(scan, state) is null
                    || !entries.ContainsKey((collect.Function, 2)) || rows.ContainsKey(tag))
                {
                    return false;
                }

                rows.Add(
                    tag,
                    () =>
                {
                    EmitGeneralFrame(2, 1, 2);
                    SaveOutgoingX(1, 1);
                    var at = EmitBranchCall(acquire with
                    {
                        Module = module
                    }, location);
                    EmitOwnedRecordHeap(3, 1);
                    owner.EmitTupleHeader(YRegisterTag, 2, 0);
                    owner.LiteralOperand(kind.Value);
                    owner.Operand(XRegisterTag, 0);
                    ReloadOutgoingY(1, 0);
                    at = EmitBranchCall(start, at);
                    int valid = Label();
                    EmitProjectionTest(IsNil, 0, valid);
                    EmitOwnedRecordHeap(3, 0);
                    owner.EmitTagMatchTuple(0, (AtomTag, owner.Intern(ComprehensionErrorReasons.BadGenerator)), (YRegisterTag, 1));
                    owner.Op(TailExternalCallWithFrame, BeamWire.UnsignedTag, 1);
                    owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, AutoImportNames.Error, 1));
                    owner.Operand(BeamWire.UnsignedTag, 2);

                    Mark(valid);
                    ReloadOutgoingY(0, 1);
                    owner.MoveRegister(
                        YRegisterTag,
                        0,
                        YRegisterTag,
                        1
                    );
                    EmitRangeTrim(1, 1);
                    EmitBranchCall(collect, at);
                    EmitOwnedRecordHeap(3, 0);
                    owner.EmitTupleHeader(XRegisterTag, 2);
                    owner.LiteralOperand(status.Value);
                    owner.Operand(YRegisterTag, 0);
                    owner.EmitFrameReturn(1);
                }
                );
            }

            var labels = rows.Keys.Reverse().ToDictionary(key => key, _ => Label());
            EmitAtomMatrixSelection(0, failure, rows.Keys.Select(key => (key, labels[key])));
            foreach (var (key, emit) in rows.Reverse())
            {
                Mark(labels[key]);
                emit();
            }

            return true;
        }
    }
}
