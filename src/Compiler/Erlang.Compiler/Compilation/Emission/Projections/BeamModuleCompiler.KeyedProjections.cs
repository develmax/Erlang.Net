using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private (FunctionDefinition Parent, IReadOnlyList<(FunctionDefinition Function, BeamSourceLocation Location)> Helpers)?
        ExtractKeyedRows(FunctionDefinition function, BeamSourceLocation location, HashSet<(string Name, int Arity)> declared)
    {
        if (!SsaTypeInferenceEnabled || ModuleOptimizationDisabled || function.Clauses is not [
            {
                Guard: null,
                Body: Expr.Sequence sequence
            } clause]
            || sourceModule?.DeclaredFunctions.FirstOrDefault(f => f.Name == function.Name && f.Arity == function.Arity)
                is not { Clauses: [var original] }
            || LocalFunctionEntries.Walk(original.Body).OfType<Expr.ListComprehension>().Count() != 1
            || OrderedLocalDefinitions(function.Clauses, ListComprehensionOrder.Ssa).ToArray() is not [
                Expr.ListComprehension
            {
                Items: [Expr.Variable label], Qualifiers: [
                    ComprehensionQualifier.Generator { Strict: true, Pattern: Pattern.Tuple first, Source: Expr.Variable input } a
                ]
            } order,
                Expr.MapComprehension
            {
                Fields: [{ Exact: false, Key: Expr.Variable key, Value: Expr.Variable row }], Qualifiers: [
                    ComprehensionQualifier.Generator { Strict: true, Pattern: AliasPattern alias, Source: Expr.Variable same } b
                ]
            } map,
                Expr.ListComprehension
            {
                Items: [Expr.Call
                {
                    DynamicRemote: false, Function: AutoImportNames.MapGet,
                    Arguments: [Expr.Variable selected, Expr.Variable table]
                } read], Qualifiers: [
                        ComprehensionQualifier.Generator { Strict: false, Pattern: Pattern.Variable item, Source: Expr.Variable keys } c,
                        ComprehensionQualifier.Filter
                {
                    Expression: Expr.Call
                    {
                        Module: not null, DynamicRemote: false, Arguments: [
                            Expr.Variable tested, Expr.Variable set
                        ]
                    } predicate
                }
                    ]
            } filtered
            ] || !ResolvesErlangBif(read) || ComprehensionGuard.IsTest(predicate, sourceModule)
            || sequence.Items.OfType<Expr.Match>().Count(match => ReferenceEquals(match.Value, order)
                || ReferenceEquals(match.Value, map) || ReferenceEquals(match.Value, filtered)) != 3
            || !GeneralEmitter.ReadKeyedAlias(alias, out var whole, out var second)
            || first.Items.Concat(second.Items).Any(field => field is not (Pattern.Variable or Pattern.Literal))
            || !Semantics.Variables(first).Contains(label.Name) || !Semantics.Variables(second).Contains(key.Name)
            || row.Name != whole.Name || input.Name != same.Name || item.Name != selected.Name || tested.Name != item.Name
            || !DistinctBindings(item, new Pattern.Variable(table.Name), new Pattern.Variable(set.Name)))
        {
            return null;
        }

        var helpers = new Dictionary<Expr, (FunctionDefinition Function, BeamSourceLocation Location)>(ReferenceEqualityComparer.Instance);
        var replacements = new Dictionary<Expr, Expr>(ReferenceEqualityComparer.Instance);
        // The inlined comprehension keeps its own Core scope. The lifted SSA
        // ordinals span all sibling definitions in evaluation order.
        Expr[] core = OrderedLocalDefinitions(function.Clauses, ListComprehensionOrder.Core).ToArray();
        Expr[] definitions = OrderedLocalDefinitions(function.Clauses, ListComprehensionOrder.Definition).ToArray();
        if (definitions.Length != 3 || !Add(
            order,
            a,
            label,
            [],
            null
        )
            || !Add(
                map,
                b,
                new Expr.Tuple([key, row]),
                [],
                null
            )
            || !Add(
                filtered,
                c,
                read,
                [new Pattern.Variable(table.Name), new Pattern.Variable(set.Name)],
                predicate
            )
            || !definitions.All(helpers.ContainsKey))
        {
            return null;
        }
        var ordered = definitions.Select(e => helpers[e]).ToArray();
        recursiveDefinitionOrder.Add((function.Name, function.Arity),
            ordered.Select(h => (h.Function.Name, (int?)h.Function.Arity)).ToArray());
        foreach (var helper in ordered)
        {
            declared.Add((helper.Function.Name, helper.Function.Arity));
        }
        var parent = function with
        {
            Clauses = [clause with { Body = BeamTargetedInlining.Rewrite(clause.Body, expression => expression,
                rewriteScope: expr => replacements.GetValueOrDefault(expr)) }]
        };

        return (parent, ordered);

        bool Add(
            Expr node,
            ComprehensionQualifier.Generator generator,
            Expr element,
            Pattern.Variable[] captures,
            Expr? filter
        )
        {
            int ordinal = filter is null ? Array.FindIndex(core, expr => ReferenceEquals(expr, node)) : 0;
            string name = MappingName(
                function.Name,
                function.Arity,
                ordinal,
                helpers.Count
            );
            if (ordinal < 0 || declared.Contains((name, captures.Length + 1)) || generator.GeneratorLine == 0)
            {
                return false;
            }
            var at = new BeamSourceLocation(generator.GeneratorFile ?? location.File, generator.GeneratorLine);
            var helper = BuildRecursiveMapping(
                name,
                generator.Pattern,
                element,
                captures,
                filter: filter is null ? null : (filter, false),
                strictGeneratorLocation: generator.Strict ? at : null,
                invalidSourceLocation: at
            ) with
            {
                IsRecursiveListMapper = true,
                IsStrictRecursiveListMapper = generator.Strict,
                HasProperListResult = true
            };
            Expr.Call call = new(null, name, [generator.Source, .. captures.Select(v => new Expr.Variable(v.Name))])
            {
                SourceLine = at.Line,
                PreprocessorFile = at.File
            };
            if (node is Expr.MapComprehension)
            {
                call = new Expr.Call(MapModuleNames.Module, MapModuleNames.FromList, [call])
                {
                    SourceLine = at.Line,
                    PreprocessorFile = at.File
                };
            }
            helpers.Add(node, (helper, at));
            replacements.Add(node, call);

            return true;
        }
    }

    private sealed partial class GeneralEmitter
    {
        internal static bool ReadKeyedAlias(AliasPattern pattern, out Erlang.Pattern.Variable whole, out Erlang.Pattern.Tuple row)
        {
            if (TryReadPatternAlias(pattern, out whole, out var shape) && shape is Erlang.Pattern.Tuple tuple)
            {
                row = tuple;

                return true;
            }
            row = null!;

            return false;
        }

        private bool TryEmitFilteredProjection(FunctionDefinition function)
        {
            if (!function.IsRecursiveListMapper || !function.HasNilTerminatedMapperResult
                || function.Clauses[0] is not
                {
                    Guard: null, Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Variable element], Tail: Erlang.Pattern.Variable tail },
                        Erlang.Pattern.Variable map, Erlang.Pattern.Variable context],
                    Body: Expr.Case
                    {
                        Value: Expr.Call { Arguments: [Expr.Variable first, Expr.Variable second] } predicate,
                        Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } yes }],
                            Body: Expr.List
                            {
                                Items: [Expr.Call
                                {
                                    DynamicRemote: false, Function: AutoImportNames.MapGet,
                                    Arguments: [Expr.Variable key, Expr.Variable table]
                                } lookup], Tail: Expr.Call loop
                            }
                        },
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.False } no }],
                            Body: Expr.Call skip
                        },
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Variable invalid], Body: Expr.Call
                            {
                                Module: ErlangModuleNames.Module,
                                Function: AutoImportNames.Error, DynamicRemote: false, Arguments: [Expr.Tuple
                                {
                                    Items: [
                                    Expr.Literal { Value: Atom { Name: ComprehensionErrorReasons.BadFilter } tag }, Expr.Variable actual
                                ]
                                }]
                            } error
                        }
                        ]
                    }
                } || !DistinctBindings(
                    element,
                    tail,
                    map,
                    context,
                    invalid
                ) || invalid.Name != actual.Name
                || first.Name != element.Name || second.Name != context.Name || key.Name != element.Name || table.Name != map.Name
                || !owner.ResolvesErlangBif(lookup) || !TryResolveOrdinaryCallTarget(predicate, out var source)
                || !Self(
                    loop,
                    tail.Name,
                    map.Name,
                    context.Name
                ) || !Self(
                    skip,
                    tail.Name,
                    map.Name,
                    context.Name
                )
                || !ProvesStructuralValue(function, 0, new RequiredList())
                || !ProvesStructuralValue(function, 1, new RequiredMap(new AnyProjection())))
            {
                return false;
            }

            int accept = Label();
            int reject = Label();
            int fail = Label();
            int finish = Label();
            owner.EmitNonemptyList(0, finish);
            EmitFrameAllocation(3, 4);
            owner.MoveRegister(
                XRegisterTag,
                2,
                YRegisterTag,
                2
            );
            owner.MoveRegister(
                XRegisterTag,
                1,
                YRegisterTag,
                3
            );
            owner.EmitListParts(
                0,
                YRegisterTag,
                1,
                YRegisterTag,
                0
            );
            owner.MoveRegister(
                XRegisterTag,
                2,
                XRegisterTag,
                1
            );
            owner.MoveToX0(YRegisterTag, 1);
            EmitEntryCall(new EntryCall(
                predicate,
                source,
                [],
                []
            ));
            EmitAtomMatrixSelection(0, fail, [(no, reject), (yes, accept)]);
            Mark(accept);
            owner.EmitCallLine(lookup, CallLocation(predicate, location));
            owner.Op(BifTwo, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, ErlangModuleNames.MapGet, 2));
            owner.Operand(YRegisterTag, 1);
            owner.EmitTypedRegister(3, MapTypeBits, registerTag: YRegisterTag);
            owner.Operand(YRegisterTag, 1);
            Restore();
            owner.MoveRegister(
                YRegisterTag,
                1,
                YRegisterTag,
                3
            );
            EmitRangeTrim(3, 1);
            EmitEntryCall(new EntryCall(
                loop,
                null,
                [],
                []
            ));
            ReturnSavedHead();
            Mark(reject);
            Restore();
            EmitPreparedFrameTail(new EntryCall(
                skip,
                null,
                [],
                []
            ), location, 4);
            Mark(fail);
            EmitTaggedRegisterResult(tag);
            EmitPreparedFrameTail(new EntryCall(
                error,
                ErlangModuleNames.Module,
                [],
                []
            ), location, 4);
            Mark(finish);
            owner.instructions.WriteByte(Return);

            return true;

            void Restore()
            {
                owner.MoveRegister(
                    YRegisterTag,
                    2,
                    XRegisterTag,
                    2
                );
                owner.MoveRegister(
                    YRegisterTag,
                    3,
                    XRegisterTag,
                    1
                );
                owner.MoveToX0(YRegisterTag, 0);
            }

            bool Self(
                Expr.Call call,
                string rest,
                string same,
                string captured
            ) =>
                call is { Module: null, DynamicRemote: false, Arguments: [Expr.Variable arg, Expr.Variable m, Expr.Variable c] }
                && call.Function == function.Name && arg.Name == rest && m.Name == same && c.Name == captured;
        }

        private sealed record AnyProjection : ShapeDemand;


        private bool TryEmitKeyedPipeline(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [
                        Erlang.Pattern.Tuple
                    {
                        Items: [
                            Erlang.Pattern.Variable a, Erlang.Pattern.Variable b, Erlang.Pattern.Variable c,
                            Erlang.Pattern.Variable d, Erlang.Pattern.Variable input, var discarded
                        ]
                    }, Erlang.Pattern.Variable options
                    ],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match { Pattern: Erlang.Pattern.Variable rows, Value: Expr.Call { Arguments: [Expr.Variable inArg] } init },
                        Expr.Match { Pattern: Erlang.Pattern.Variable order, Value: Expr.Call { Arguments: [Expr.Variable listArg] } keys },
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable table, Value: Expr.Call
                            {
                                Module: MapModuleNames.Module,
                                Function: MapModuleNames.FromList, DynamicRemote: false, Arguments: [
                                Expr.Call { Arguments: [Expr.Variable sameArg] } pairs
                            ]
                            } build
                        },
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable work, Value: Expr.Call
                            {
                                Arguments: [
                            Expr.Variable data, Expr.Variable left, Expr.Variable right
                        ]
                            } start
                        },
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable used, Value: Expr.Call
                            {
                                Arguments: [
                            Expr.Variable arg, Expr.Variable mapArg, Expr.Call { Arguments: [Expr.Variable seed] } create
                        ]
                            } visit
                        },
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable selected, Value: Expr.Call
                            {
                                Arguments: [
                            Expr.Variable original, Expr.Variable index, Expr.Variable context
                        ]
                            } filter
                        },
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable changed, Erlang.Pattern.Variable size] },
                            Value: Expr.Call { Module: null, DynamicRemote: false, Arguments: [Expr.Variable source] } reduce
                        },
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable result, Value: Expr.Case
                            {
                                Value: Expr.Call { Arguments: [Expr.Literal option, Expr.Variable opts] } test,
                                Clauses: [
                                { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom negative }], Body: Expr.Variable keep },
                                {
                                    Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom positive }], Body: Expr.Call
                                    {
                                        Arguments: [
                                    Expr.FunctionReference reference, Expr.Variable relevant
                                ]
                                    } transform
                                }
                            ]
                            }
                        },
                        Expr.Tuple
                        {
                            Items: [Expr.Literal tag, Expr.Tuple
                            {
                                Items: [
                            Expr.Variable first, Expr.Variable second, Expr.Variable third, Expr.Variable fourth,
                            Expr.Variable output, Expr.Variable count
                        ]
                            }]
                        }
                    ]
                    }
                }
            ] || !IsEffectWildcard(discarded) || !DistinctBindings(
                a,
                b,
                c,
                d,
                input,
                options,
                rows,
                order,
                table,
                work,
                used,
                selected,
                changed,
                size,
                result
            ) || inArg.Name != input.Name || listArg.Name != rows.Name
                || sameArg.Name != rows.Name || data.Name != rows.Name || left.Name != b.Name || right.Name != c.Name
                || arg.Name != work.Name || mapArg.Name != table.Name || seed.Name != work.Name || original.Name != order.Name
                || index.Name != table.Name || context.Name != used.Name || source.Name != selected.Name
                || opts.Name != options.Name || keep.Name != changed.Name || relevant.Name != changed.Name
                || first.Name != a.Name || second.Name != b.Name || third.Name != c.Name || fourth.Name != d.Name
                || output.Name != result.Name || count.Name != size.Name || AtomDispatchOrder.Compare(positive, negative) <= 0
                || !entries.TryGetValue((reference.Name, reference.Arity), out int callback)
                || !TryResolveOrdinaryCallTarget(init, out var initial) || !TryResolveOrdinaryCallTarget(keys, out var keySource)
                || !TryResolveOrdinaryCallTarget(pairs, out var pairSource) || !TryResolveOrdinaryCallTarget(start, out var roots)
                || !TryResolveOrdinaryCallTarget(create, out var constructor) || !TryResolveOrdinaryCallTarget(visit, out var traverse)
                || !TryResolveOrdinaryCallTarget(filter, out var choose) || !TryResolveOrdinaryCallTarget(test, out var decide)
                || !TryResolveOrdinaryCallTarget(transform, out var convert)
                || !localFunctions.TryGetValue((reduce.Function, 1), out var reducer)
                || !ProvesStructuralValue(reducer, -1, new RequiredTuple(2)))
            {
                return false;
            }

            int info = owner.nextLabel - 2;
            int apply = Label();
            int unchanged = Label();
            int join = Label();
            int fail = Label();
            EmitTupleArityGuard(0, 6, info);
            EmitGeneralFrame(2, 2, 7);
            owner.MoveRegister(
                XRegisterTag,
                1,
                YRegisterTag,
                5
            );
            owner.MoveRegister(
                XRegisterTag,
                0,
                YRegisterTag,
                6
            );
            owner.EmitTuplePart(0, 4, 0);
            EmitEntryCall(new EntryCall(
                init,
                initial,
                [],
                []
            ));
            owner.MoveRegister(
                XRegisterTag,
                0,
                YRegisterTag,
                4
            );
            EmitEntryCall(new EntryCall(
                keys,
                keySource,
                [],
                []
            ), CallLocation(init, location));
            owner.MoveRegister(
                XRegisterTag,
                0,
                YRegisterTag,
                3
            );
            owner.MoveToX0(YRegisterTag, 4);
            EmitEntryCall(new EntryCall(
                pairs,
                pairSource,
                [],
                []
            ), CallLocation(keys, location));
            EmitEntryCall(new EntryCall(
                build,
                MapModuleNames.Module,
                [],
                []
            ), CallLocation(pairs, location));
            for (int i = 1; i <= 2; ++i)
            {
                owner.Op(GetTupleElement, YRegisterTag, 6);
                owner.Operand(BeamWire.UnsignedTag, i);
                owner.Operand(YRegisterTag, 3 - i);
            }
            // Keep the temporary in codegen order through swap_opt. Sorting
            // the loads now would manufacture a pair of adjacent moves.
            owner.MoveRegister(
                YRegisterTag,
                4,
                XRegisterTag,
                3
            );
            owner.MoveRegister(
                YRegisterTag,
                2,
                XRegisterTag,
                1
            );
            owner.MoveRegister(
                XRegisterTag,
                0,
                YRegisterTag,
                4
            );
            owner.MoveRegister(
                YRegisterTag,
                1,
                XRegisterTag,
                2
            );
            owner.MoveToX0(XRegisterTag, 3);
            EmitEntryCall(new EntryCall(
                start,
                roots,
                [],
                []
            ), CallLocation(build, location));
            owner.MoveRegister(
                XRegisterTag,
                0,
                YRegisterTag,
                0
            );
            EmitEntryCall(new EntryCall(
                create,
                constructor,
                [],
                []
            ), CallLocation(start, location));
            owner.MoveRegister(
                YRegisterTag,
                4,
                XRegisterTag,
                1
            );
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                2
            );
            owner.MoveToX0(YRegisterTag, 0);
            EmitFrameInitialization(0, 1);
            EmitEntryCall(new EntryCall(
                visit,
                traverse,
                [],
                []
            ), CallLocation(create, location));
            owner.MoveRegister(
                YRegisterTag,
                4,
                XRegisterTag,
                1
            );
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                2
            );
            owner.MoveToX0(YRegisterTag, 3);
            EmitFrameInitialization(3, 5);
            EmitEntryCall(new EntryCall(
                filter,
                choose,
                [],
                []
            ), CallLocation(visit, location));
            EmitEntryCall(new EntryCall(
                reduce,
                null,
                [],
                []
            ), CallLocation(filter, location));
            EmitRangeProjection(0, 1, 4);
            owner.MoveRegister(
                YRegisterTag,
                5,
                XRegisterTag,
                1
            );
            owner.MoveRegister(
                XRegisterTag,
                0,
                YRegisterTag,
                5
            );
            owner.EmitConstant(option.Value, 0);
            EmitEntryCall(new EntryCall(
                test,
                decide,
                [],
                []
            ), CallLocation(reduce, location));
            owner.Op(GetTupleElement, YRegisterTag, 5);
            owner.Operand(BeamWire.UnsignedTag, 0);
            owner.Operand(YRegisterTag, 5);
            EmitAtomMatrixSelection(0, fail, [(negative, unchanged), (positive, apply)]);
            Mark(apply);
            owner.EmitClosureAllocation(0, 0, 1);
            owner.EmitDeclaredFunctionReference(reference, callback, 0);
            owner.MoveRegister(
                YRegisterTag,
                5,
                XRegisterTag,
                1
            );
            EmitFrameInitialization(5, 6);
            EmitEntryCall(new EntryCall(
                transform,
                convert,
                [],
                []
            ), CallLocation(test, location));
            JumpTo(join);
            Mark(unchanged);
            owner.MoveToX0(YRegisterTag, 5);
            Mark(join);
            EmitOwnedRecordHeap(7 + 3, 1);
            EmitSavedRecordField(6, 0, 1);
            EmitSavedRecordField(6, 3, 2);
            owner.EmitTupleHeader(XRegisterTag, 6);
            owner.Operand(XRegisterTag, 1);
            owner.Operand(YRegisterTag, 2);
            owner.Operand(YRegisterTag, 1);
            owner.Operand(XRegisterTag, 2);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(YRegisterTag, 4);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(tag.Value);
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(7);
            Mark(fail);
            EmitCaseEnd(CallLocation(test, location));

            return true;
        }
    }
}
