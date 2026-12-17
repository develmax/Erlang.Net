using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed record MappedEffectFamily(
        string Outer,
        string Inner,
        string Local,
        Expr.Call ForEach,
        Expr.Call LocalEffect,
        Expr.Fun Initial,
        Expr.Fun Next,
        Expr.Call Project,
        Expr.Call Unzip,
        Expr.Call More,
        Expr.Call Split,
        Expr.Call Recur,
        Expr.Call Traverse,
        Expr.Binary AppendLeft,
        Expr.Binary AppendRight,
        Term Constants,
        string InitialCapture,
        string NextCapture
    );

    private readonly Dictionary<(string Name, int Arity), MappedEffectFamily> mappedEffects = [];

    private sealed partial class GeneralEmitter
    {
        // A discarded product generator advances the outer list only when
        // its inner list is exhausted. unzip/1 and a proper literal supply
        // the two proper-list facts, including inside a mapped closure.
        internal static (FunctionDefinition Parent, IReadOnlyList<(FunctionDefinition Function, BeamSourceLocation Location)> Helpers)?
            ExtractMappedEffects(
                BeamModuleCompiler compiler,
                FunctionDefinition function,
                BeamSourceLocation fallback,
                HashSet<(string Name, int Arity)> declared,
                IReadOnlyDictionary<(string Name, int Arity), FunctionDefinition> localFunctions
            )
        {
            if (!compiler.SsaTypeInferenceEnabled || compiler.ModuleOptimizationDisabled || compiler.OnLoadFunction is not null
                || compiler.IsDeclaredNative((function.Name, function.Arity)) || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable context, Erlang.Pattern.Variable items, Erlang.Pattern.Literal { Value: Atom { Name: "false" } }],
                    Body: Expr.Call
                    {
                        DynamicRemote: false, Module: ListModuleNames.Module, Function: ListModuleNames.Unzip,
                        Arguments: [Expr.Call
                        {
                            DynamicRemote: false, Module: ListModuleNames.Module, Function: ListModuleNames.Map,
                            Arguments: [Expr.Fun { SelfName: null, Clauses: [{ Guard: null, Patterns: [Erlang.Pattern.Tuple] }] } first,
                                    Expr.Variable initialRows]
                        } project]
                    } unzip
                } left,
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable nextContext, Erlang.Pattern.Variable rows, Erlang.Pattern.Literal { Value: Atom { Name: "true" } }],
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match
                        {
                            Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable a, Erlang.Pattern.Variable b] },
                            Value: Expr.Call
                            {
                                Module: null, DynamicRemote: false,
                                Arguments: [Expr.Variable input, Expr.Variable source, Expr.Literal { Value: Atom { Name: "false" } }]
                            } recur
                        },
                            Expr.Match { Pattern: Erlang.Pattern.Variable bound, Value: var fixedList },
                            Expr.ListComprehension
                        {
                            Items: [Expr.Call { Module: not null, DynamicRemote: false } effect],
                            Qualifiers: [
                                    ComprehensionQualifier.Generator { Strict: false, Pattern: Erlang.Pattern.Variable element, Source: Expr.Variable outerSource } outer,
                                    ComprehensionQualifier.Generator { Strict: false, Pattern: Erlang.Pattern.Variable item, Source: Expr.Variable innerSource } inner]
                        } product,
                            Expr.Match
                        {
                            Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable c, Erlang.Pattern.Variable d] },
                            Value: Expr.Call
                            {
                                DynamicRemote: false, Module: ListModuleNames.Module, Function: ListModuleNames.Unzip,
                                Arguments: [Expr.Call
                                {
                                    DynamicRemote: false, Module: ListModuleNames.Module, Function: ListModuleNames.Map,
                                    Arguments: [Expr.Fun
                                    {
                                        SelfName: null, Clauses: [
                                        { Guard: null, Patterns: [Erlang.Pattern.Tuple tuple], Body: Expr.Sequence steps } callback]
                                    } second,
                                            Expr.Variable moreRows]
                                } more]
                            } split
                        },
                            Expr.Tuple
                        {
                            Items: [
                                Expr.Binary { Operator: ErlangOperators.Append } appendLeft,
                                Expr.Binary { Operator: ErlangOperators.Append } appendRight]
                        }]
                    }
                } right]
                || !DistinctBindings(context, items) || items.Name != initialRows.Name
                || !DistinctBindings(
                    nextContext,
                    rows,
                    a,
                    b,
                    bound,
                    c,
                    d
                )
                || recur.Function != function.Name || input.Name != nextContext.Name || source.Name != rows.Name || moreRows.Name != rows.Name
                || effect.Module == ErlangModuleNames.Module || outerSource.Name != b.Name || innerSource.Name != bound.Name
                || !DistinctBindings(element, item, bound) || !MatchesVariables(effect.Arguments, element, item)
                || !MatchesVariables(
                    [appendLeft.Left, appendLeft.Right, appendRight.Left, appendRight.Right],
                    a,
                    c,
                    b,
                    d
                )
                || !TryFoldSourceConstant(fixedList, out var constants) || !Proper(constants)
                || steps.Items.SkipLast(1).OfType<Expr.ListComprehension>().ToArray() is not [
                {
                    Items: [Expr.Call { Module: not null, DynamicRemote: false, Arguments: [Expr.Variable target, Expr.Variable actual] } localEffect],
                    Qualifiers: [ComprehensionQualifier.Generator
                    { Strict: false, Pattern: Erlang.Pattern.Variable worker, Source: Expr.Variable localSource } local]
                } query]
                || localEffect.Module == ErlangModuleNames.Module || worker.Name != actual.Name || IsWildcard(worker)
                || bound.Name != localSource.Name || target.Name == worker.Name || target.Name == bound.Name
                || tuple.Items.Any(field => field is not Erlang.Pattern.Variable)
                || tuple.Items.OfType<Erlang.Pattern.Variable>().Any(field => field.Name == bound.Name || field.Name == nextContext.Name)
                || !steps.Items.TakeWhile(step => !ReferenceEquals(step, query)).Any(step =>
                    step is Expr.Match { Pattern: Erlang.Pattern.Variable variable } && variable.Name == target.Name)
                || LocalFunctionEntries.Walk(steps).OfType<Expr.Variable>().Count(v => v.Name == bound.Name) != 1
                || LocalFunctionEntries.Walk(steps).OfType<Expr.Match>().Any(match =>
                    match.Pattern is not Erlang.Pattern.Variable v || v.Name == bound.Name || v.Name == nextContext.Name)
                || LocalFunctionEntries.Walk(left.Body).Concat(LocalFunctionEntries.Walk(right.Body)).Count(node =>
                    node is Expr.Fun or Expr.ListComprehension or Expr.BinaryComprehension or Expr.MapComprehension) != 4
                || !HasOnlyLocalCalls(
                    function,
                    function.Arity,
                    compiler.exportedFunctions,
                    localFunctions,
                    BooleanInput
                ))
            {
                return null;
            }

            // Core counts generator definitions. SSA also gives the
            // non-total closure heads their own match-fail identities.
            const string remainder = "@BeamProductRemainder";
            const int firstOrdinal = 0;
            const int outerOrdinal = firstOrdinal + 1;
            const int innerOrdinal = outerOrdinal + 1;
            const int localOrdinal = innerOrdinal + 1;
            const int secondOrdinal = localOrdinal + 1;
            string outerName = MappingName(
                function.Name,
                function.Arity,
                outerOrdinal,
                outerOrdinal
            );
            string innerName = MappingName(
                function.Name,
                function.Arity,
                innerOrdinal,
                innerOrdinal
            );
            string localName = MappingName(
                function.Name,
                function.Arity,
                localOrdinal,
                localOrdinal + 1
            );
            if (declared.Contains((outerName, 1)) || declared.Contains((innerName, 3)) || declared.Contains((localName, 2))
                || declared.Contains((AnonymousClosureName(function, firstOrdinal), 2))
                || declared.Contains((AnonymousClosureName(function, secondOrdinal), 2)))
            {
                return null;
            }

            var traverse = Site(outerName, outer, [outerSource]);
            var innerCall = Site(innerName, inner, [new Expr.Literal(constants), new Expr.Variable(remainder), new Expr.Variable(element.Name)]);
            var localCall = Site(localName, local, [new Expr.Literal(constants), target]);
            var resume = Site(outerName, outer, [new Expr.Variable(remainder)]);
            var outerFunction = new FunctionDefinition(
                outerName,
                1,
                [
                new([new Erlang.Pattern.List([element], new Erlang.Pattern.Variable(remainder))], null, innerCall),
                new([new Erlang.Pattern.List([], null)], null, new Expr.Literal(Nil.Value))]
            );
            var remaining = new Erlang.Pattern.Variable(remainder);
            var innerFunction = BuildRecursiveMapping(
                innerName,
                item,
                effect,
                [remaining, element],
                properInput: true,
                discardResult: true,
                appendTail: resume
            );
            var innerClauses = innerFunction.Clauses.ToArray();
            innerClauses[^1] = innerClauses[^1] with
            {
                Patterns = [innerClauses[^1].Patterns[0], remaining, innerClauses[^1].Patterns[2]]
            };
            innerFunction = innerFunction with
            {
                Clauses = innerClauses
            };
            var localFunction = BuildRecursiveMapping(
                localName,
                worker,
                localEffect,
                [new Erlang.Pattern.Variable(target.Name)],
                properInput: true,
                discardResult: true
            );
            var initial = first with
            {
                CoreOrdinal = firstOrdinal
            };
            var next = second with
            {
                CoreOrdinal = secondOrdinal,
                Clauses = [callback with
            {
                Body = steps with { Items = steps.Items.Select(step => ReferenceEquals(step, query) ? localCall : step).ToArray() }
            }]
            };
            if (!OnlyCapture(initial, [context, items], context) || !OnlyCapture(next, [nextContext, rows, a, b, bound], nextContext))
            {
                return null;
            }

            var family = new MappedEffectFamily(
                outerName,
                innerName,
                localName,
                effect,
                localEffect,
                initial,
                next,
                project,
                unzip,
                more,
                split,
                recur,
                traverse,
                appendLeft,
                appendRight,
                constants,
                context.Name,
                nextContext.Name
            );
            var rewritten = function with
            {
                Clauses = [
                left with { Body = Rewrite(left.Body) },
                right with { Body = Rewrite(right.Body) }]
            };
            compiler.mappedEffects.Add((function.Name, function.Arity), family);
            foreach (var helper in new[] { innerFunction, outerFunction, localFunction })
            {
                declared.Add((helper.Name, helper.Arity));
                compiler.mappedEffects.Add((helper.Name, helper.Arity), family);
            }
            compiler.recursiveClosureFailureOrdinals.Add((function.Name, function.Arity, firstOrdinal), firstOrdinal);
            compiler.recursiveClosureFailureOrdinals.Add((function.Name, function.Arity, secondOrdinal), localOrdinal);
            compiler.recursiveDefinitionOrder.Add(
                (function.Name, function.Arity),
                [
                (innerName, innerFunction.Arity), (outerName, outerFunction.Arity), (localName, localFunction.Arity),
                (AnonymousClosureName(function, secondOrdinal), null), (AnonymousClosureName(function, firstOrdinal), null)]
            );
            compiler.hasMixedRecursiveDefinitions = true;

            return (rewritten, [(innerFunction, SiteLocation(inner)), (outerFunction, SiteLocation(outer)), (localFunction, SiteLocation(local))]);

            static bool Proper(Term value)
            {
                while (value is Cons cons)
                {
                    value = cons.Tail;
                }

                return value is Nil;
            }

            static bool OnlyCapture(Expr.Fun closure, Erlang.Pattern.Variable[] visible, Erlang.Pattern.Variable expected)
            {
                var scope = visible.ToDictionary(v => v.Name, _ => (Term)Nil.Value, StringComparer.Ordinal);
                try
                {
                    var boundNames = ClosureCaptures.Capture(closure, scope);

                    return boundNames.Count == 1 && boundNames.ContainsKey(expected.Name);
                }
                catch (NotSupportedException)
                {
                    return false;
                }
            }

            static bool BooleanInput(FunctionDefinition caller, Expr.Call invocation)
            {
                if (invocation.Arguments[2] is Expr.Literal { Value: Atom { Name: "true" or "false" } })
                {
                    return true;
                }

                return invocation.Arguments[2] is Expr.Variable name && caller.Clauses.Any(clause =>
                    clause.Body is Expr.Sequence sequence && HasUnshadowedInvocation(clause, invocation)
                    && sequence.Items.TakeWhile(step => !LocalFunctionEntries.Walk(step).Any(node => ReferenceEquals(node, invocation)))
                        .Any(step => step is Expr.Match { Pattern: Erlang.Pattern.Variable result, Value: Expr.Case choice }
                            && result.Name == name.Name && choice.Clauses.All(alternative =>
                                alternative.Body is Expr.Literal { Value: Atom { Name: "true" or "false" } })));
            }

            Expr Rewrite(Expr body) => BeamTargetedInlining.Rewrite(
                body,
                node => node,
                rewriteScope: node => ReferenceEquals(node, product) ? traverse : ReferenceEquals(node, first) ? initial
                    : ReferenceEquals(node, second) ? next : null
            );

            BeamSourceLocation SiteLocation(ComprehensionQualifier.Generator site) =>
                new(site.GeneratorFile ?? fallback.File, site.GeneratorLine == 0 ? fallback.Line : site.GeneratorLine);

            Expr.Call Site(string name, ComprehensionQualifier.Generator site, Expr[] operands) =>
                new(null, name, operands)
                {
                    SourceLine = SiteLocation(site).Line,
                    PreprocessorFile = SiteLocation(site).File
                };
        }

        private bool TryEmitMappedEffects(FunctionDefinition function)
        {
            if (!owner.mappedEffects.TryGetValue((function.Name, function.Arity), out var plan))
            {
                return false;
            }

            if (function.Name == plan.Outer || function.Name == plan.Inner || function.Name == plan.Local)
            {
                EmitMappedEffectGenerator(function, plan);

                return true;
            }

            int single = Label();
            owner.EmitAtomTest(2, ErlangBooleanAtoms.True, single);
            EmitFrameAllocation(2, 4);
            EmitFrameInitialization(0, 2);
            SaveOutgoingX(1, 2);
            SaveOutgoingX(0, 3);
            owner.EmitConstant(Term.A(ErlangBooleanAtoms.False), 2);
            var at = EmitBranchCall(plan.Recur, location);
            EmitSavedTupleField(
                XRegisterTag,
                0,
                0,
                1
            );
            EmitSavedTupleField(
                XRegisterTag,
                0,
                1,
                0
            );
            ReloadOutgoingY(0, 0);
            at = EmitBranchCall(plan.Traverse, at);
            variables.Add(plan.NextCapture, 3);
            EmitGeneralClosure(plan.Next);
            variables.Remove(plan.NextCapture);
            ReloadOutgoingY(2, 1);
            owner.EmitSlotKills([2, 3]);
            at = EmitBranchCall(plan.More, at);
            at = EmitBranchCall(plan.Split, at);
            owner.EmitTuplePart(0, 0, 1);
            SaveOutgoingX(0, 3);
            ReloadOutgoingY(1, 0);
            owner.EmitSlotKills([1]);
            at = EmitBranchCall(FoldAppendCall(plan.AppendLeft), at);
            owner.EmitTuplePart(
                3,
                1,
                1,
                YRegisterTag
            );
            SaveOutgoingX(0, 3);
            ReloadOutgoingY(0, 0);
            EmitRangeTrim(3, 1);
            EmitBranchCall(FoldAppendCall(plan.AppendRight), at);
            EmitOwnedRecordHeap(3, 1);
            owner.EmitTagMatchTuple(0, (YRegisterTag, 0), (XRegisterTag, 0));
            owner.EmitFrameReturn(1);
            Mark(single);
            owner.Op(AllocateHeap, BeamWire.UnsignedTag, 0);
            owner.EmitClosureHeap(1, 2, 1);
            EmitGeneralClosure(plan.Initial, heapChecked: true, x0Capture: plan.InitialCapture);
            at = EmitBranchCall(plan.Project, location);
            EmitProtectedProjectionTail(plan.Unzip, 0, at);

            return true;
        }

        private void EmitMappedEffectGenerator(FunctionDefinition function, MappedEffectFamily plan)
        {
            int done = Label();
            owner.EmitNonemptyList(0, done);
            if (function.Name == plan.Outer)
            {
                owner.EmitListParts(
                    0,
                    XRegisterTag,
                    2,
                    XRegisterTag,
                    1
                );
                owner.EmitConstant(plan.Constants, 0);
                Tail(plan.Inner, 3);
                Mark(done);
                owner.instructions.WriteByte(Return);

                return;
            }

            bool nested = function.Name == plan.Inner;
            int arity = function.Arity;
            EmitFrameAllocation(arity, arity);
            for (int i = arity - 1; i > 0; i--)
            {
                SaveOutgoingX(i, arity - i);
            }
            owner.EmitListParts(
                0,
                XRegisterTag,
                1,
                YRegisterTag,
                0
            );
            if (nested)
            {
                owner.MoveToX0(XRegisterTag, arity - 1);
            }
            else
            {
                ReloadOutgoingY(1, 0);
            }
            EmitBranchCall(nested ? plan.ForEach : plan.LocalEffect, location);
            for (int i = arity - 1; i > 0; i--)
            {
                ReloadOutgoingY(arity - i, i);
            }
            ReloadOutgoingY(0, 0);
            Tail(function.Name, arity, arity);
            Mark(done);
            if (nested)
            {
                owner.MoveToX0(XRegisterTag, 1);
                Tail(plan.Outer, 1);
            }
            else
            {
                owner.instructions.WriteByte(Return);
            }

            void Tail(string name, int width, int? frame = null) =>
                EmitTailLocal(owner.LocalCallTarget(name, width, entries[(name, width)]), width, frame);
        }
    }
}
