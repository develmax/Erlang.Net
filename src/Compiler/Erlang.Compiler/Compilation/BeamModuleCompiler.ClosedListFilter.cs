using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed record ListMapperFilter(Expr Expression, IReadOnlyList<ListMapperCall> Calls, bool Negate);

    private sealed partial class GeneralEmitter
    {
        private bool TryEmitCapturedFilterCall(FunctionDefinition function)
        {
            if (!function.IsRecursiveListMapper || function.IsStrictRecursiveListMapper
                || !function.HasProperListResult || function.Arity >= FirstReservedXRegister
                || function.RecursiveGenerator is not { Qualifiers: [ComprehensionQualifier.Generator, ComprehensionQualifier.Filter] }
                || function.Clauses[0] is not
                {
                    Guard: null,
                    Patterns: [Pattern.List { Items: [Pattern.Variable item], Tail: Pattern.Variable tail }, ..] patterns,
                    Body: Expr.Case
                    {
                        Value: var test,
                        Clauses: [{ Body: Expr.List { Items: [Expr.Variable value], Tail: Expr.Call keep } },
                        { Body: Expr.Call skip }, _]
                    }
                }
                || value.Name != item.Name || !IsThreadEdge(keep, function) || !IsThreadEdge(skip, function)
                || patterns.Skip(1).Any(pattern => pattern is not Erlang.Pattern.Variable))
            {
                return false;
            }

            var captures = patterns.Skip(1).Cast<Pattern.Variable>().ToArray();
            if (!DistinctBindings([item, tail, .. captures])
                || !MatchesVariables(keep.Arguments, [tail, .. captures])
                || !MatchesVariables(skip.Arguments, [tail, .. captures]))
            {
                return false;
            }

            if (captures.Length == 0 && test is Expr.Unary { Operator: ErlangOperators.Not, Operand: Expr.Call operand })
            {
                var stages = new List<ListMapperCall>();
                if (AppendListMapperCalls(operand, item.Name, stages)
                    && stages.All(stage => stage.Call.Module is not null || owner.ResolvesErlangBif(stage.Call)))
                {
                    EmitClosedListFilter([], new(test, stages, Negate: true), (function, null));

                    return true;
                }
            }

            // A comparison always produces a boolean. For a direct predicate
            // prove the result on every normal return before removing bad_filter.
            Expr.Call predicate;
            bool compare;
            if (captures.Length == 1 && test is Expr.Binary
                {
                    Operator: ErlangOperators.NumericNotEqual,
                    Left: Expr.Variable key,
                    Right: Expr.Call { Module: null, DynamicRemote: false, Arguments: [Expr.Variable head] } project
                } && key.Name == captures[0].Name && head.Name == item.Name
                && localFunctions.ContainsKey((project.Function, 1)) && !owner.ResolvesErlangBif(project))
            {
                predicate = project;
                compare = true;
            }
            else if (captures.Length != 0 && test is Expr.Call call && IsExhaustiveLocalBooleanSelector(call)
                && MatchesVariables(call.Arguments, [item, .. captures]))
            {
                predicate = call;
                compare = false;
            }
            else
            {
                return false;
            }

            int arity = function.Arity;
            int width = arity + 1;
            int entry = owner.nextLabel - 1;
            int empty = Label();
            int alternate = Label();
            owner.EmitNonemptyList(0, empty);
            EmitFrameAllocation(arity, width);
            for (int register = arity - 1; register > 0; register--)
            {
                SaveOutgoingX(register, width - register);
            }

            owner.EmitListParts(
                0,
                YRegisterTag,
                1,
                YRegisterTag,
                0
            );
            ReloadOutgoingY(1, 0);
            var at = CallLocation(predicate, location);
            if (at != location)
            {
                owner.EmitLine(at);
            }

            Call(null, predicate.Function, predicate.Arguments.Count);
            if (compare)
            {
                owner.Op(NumericEqualTest, LabelTag, alternate);
                owner.Operand(YRegisterTag, width - 1);
                owner.Operand(XRegisterTag, 0);
                EmitContinuation(false);
                Mark(alternate);
                EmitContinuation(true);
            }
            else
            {
                owner.EmitAtomTest(0, ErlangBooleanAtoms.True, alternate);
                EmitContinuation(true);
                Mark(alternate);
                EmitContinuation(false);
            }

            EmitRecursiveListMappingEnd(function, empty);

            return true;

            void EmitContinuation(bool retain)
            {
                for (int register = arity - 1; register > 0; register--)
                {
                    ReloadOutgoingY(width - register, register);
                }

                ReloadOutgoingY(0, 0);
                if (!retain)
                {
                    owner.Op(TailLocalCallWithFrame, BeamWire.UnsignedTag, arity);
                    owner.Operand(LabelTag, entry);
                    owner.Operand(BeamWire.UnsignedTag, width);

                    return;
                }

                // Once the invariants have been restored to X, the head
                // is the only root needed to cons the recursive result.
                owner.MoveRegister(
                    YRegisterTag,
                    1,
                    YRegisterTag,
                    width - 1
                );
                EmitRangeTrim(width - 1, 1);
                if (at != location)
                {
                    owner.EmitLine(location);
                }

                owner.EmitFieldCall(arity, entry);
                EmitOwnedRecordHeap(ConsHeapWords, 1);
                EmitBranchCons(() => owner.Operand(YRegisterTag, 0), 0, 0);
                owner.EmitFrameReturn(1);
            }
        }

        private bool TryEmitRecursiveListBooleanFilter(FunctionDefinition function)
        {
            if (!function.IsRecursiveListMapper || function.Clauses[0] is not
                {
                    Guard: null,
                    Patterns: [Pattern.List { Items: [Pattern.Variable item] }],
                    Body: Expr.Case
                    {
                        Value: Expr.Call predicate,
                        Clauses: [{ Body: Expr.List { Items: [var value] } }, _, _]
                    }
                })
            {
                return false;
            }

            var calls = new List<ListMapperCall>();
            if (value is Expr.Variable returned && returned.Name == item.Name && function.Arity == 1
                && !function.IsStrictRecursiveListMapper && IsExhaustiveLocalBooleanSelector(predicate)
                && AppendListMapperCalls(predicate, item.Name, calls))
            {
                EmitClosedListFilter([], new(predicate, calls, Negate: false), (function, null));

                return true;
            }

            if (value is not Expr.Tuple tuple)
            {
                return false;
            }

            var fields = new Term?[tuple.Items.Count];
            for (int index = 0; index < tuple.Items.Count; index++)
            {
                Expr field = tuple.Items[index];
                if (AttributeLiteral.TryNormalizeConstant(field, out Term constant))
                {
                    fields[index] = constant;
                }
                else if (field is not Expr.Variable variable || variable.Name != item.Name)
                {
                    return false;
                }
            }

            if (fields.All(field => field is not null) || !AppendListMapperCalls(predicate, item.Name, calls))
            {
                return false;
            }

            EmitClosedListFilter([], new(predicate, calls, Negate: false), (function, fields));

            return true;
        }

        private void EmitClosedListFilter(
            IReadOnlyList<ListMapperCall> mapperCalls,
            ListMapperFilter filter,
            (FunctionDefinition Function, Term?[]? Fields)? projection = null
        )
        {
            var predicate = filter.Calls[^1].Call;
            int arity = predicate.Arguments.Count;
            var signature = (predicate.Function, arity);
            bool local = predicate.Module is null && localFunctions.ContainsKey(signature);
            string? module = local ? null : predicate.Module ?? owner.ResolveExternalModule(predicate.Function, arity);
            bool listMembership = module == ListModuleNames.Module && signature is
                (ListModuleNames.Member, 2) or (ListModuleNames.KeyMember, 3);
            bool boolean = listMembership || local && !owner.IsDeclaredNative(signature)
                && localFunctions[signature].Clauses.All(clause => IsBooleanResult(clause.Body));

            int entry = owner.nextLabel - 1;
            int first = Label();
            int second = boolean ? 0 : Label();
            int invalid = boolean ? 0 : Label();
            int empty = Label();
            int badGenerator = projection is null ? Label() : 0;
            owner.EmitNonemptyList(0, empty);
            EmitFrameAllocation(1, 2);
            owner.EmitListParts(
                0,
                YRegisterTag,
                1,
                YRegisterTag,
                0
            );
            bool loadAfterConstants = listMembership && filter.Calls is [{ Arguments: [null, ..] } stage]
                && stage.Arguments.Skip(1).All(argument => argument is not null);
            if (!loadAfterConstants)
            {
                Load(1);
            }

            var current = EmitListMapperCalls(filter.Calls, location, loadAfterConstants);
            if (boolean)
            {
                owner.EmitAtomTest(0, "true", first);
            }
            else
            {
                owner.Op(SelectValue, XRegisterTag, 0);
                owner.Operand(LabelTag, invalid);
                owner.instructions.WriteByte(ExtendedListOperand);
                owner.Operand(BeamWire.UnsignedTag, 4);
                owner.LiteralOperand(Term.A("false"));
                owner.Operand(LabelTag, second);
                owner.LiteralOperand(Term.A("true"));
                owner.Operand(LabelTag, first);
                Mark(first);
            }

            if (filter.Negate)
            {
                EmitSkip();
                Mark(boolean ? first : second);
                EmitKeep();
            }
            else
            {
                EmitKeep();
                Mark(boolean ? first : second);
                EmitSkip();
            }

            if (!boolean)
            {
                Mark(invalid);
                if (filter.Negate)
                {
                    owner.EmitConstant(Term.A(ErlangErrorReasons.BadArgument), 0);
                    if (current != location)
                    {
                        owner.EmitLine(current);
                    }
                }
                else
                {
                    owner.Op(TestHeap, BeamWire.UnsignedTag, 3);
                    owner.Operand(BeamWire.UnsignedTag, 1);
                    owner.EmitProtectedPair(AtomTag, owner.Intern(ComprehensionErrorReasons.BadFilter));
                }

                owner.Op(TailExternalCallWithFrame, BeamWire.UnsignedTag, 1);
                owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, AutoImportNames.Error, 1));
                owner.Operand(BeamWire.UnsignedTag, 2);
            }

            if (projection is { } projected)
            {
                EmitRecursiveListMappingEnd(projected.Function, empty);
            }
            else
            {
                owner.EmitMappingEnd(empty, badGenerator);
            }

            void EmitKeep()
            {
                var active = current;
                if (mapperCalls.Count != 0)
                {
                    Load(1);
                    EmitFrameInitialization(1, 2);
                    active = EmitListMapperCalls(mapperCalls, active);
                    owner.MoveRegister(
                        XRegisterTag,
                        0,
                        YRegisterTag,
                        1
                    );
                }

                Load(0);
                owner.Op(TrimFrame, BeamWire.UnsignedTag, 1);
                owner.Operand(BeamWire.UnsignedTag, 1);
                if (active != location)
                {
                    owner.EmitLine(location);
                }

                owner.EmitFieldCall(1, entry);
                owner.Op(TestHeap, BeamWire.UnsignedTag, ConsHeapWords + (projection?.Fields is { } fields ? fields.Length + 1 : 0));
                owner.Operand(BeamWire.UnsignedTag, 1);
                if (projection?.Fields is { } tupleFields)
                {
                    owner.Op(PutTuple, XRegisterTag, 1);
                    owner.instructions.WriteByte(ExtendedListOperand);
                    owner.Operand(BeamWire.UnsignedTag, tupleFields.Length);
                    foreach (Term? field in tupleFields)
                    {
                        if (field is null)
                        {
                            owner.Operand(YRegisterTag, 0);
                        }
                        else
                        {
                            owner.LiteralOperand(field);
                        }
                    }
                }

                owner.Op(PutList, projection?.Fields is null ? YRegisterTag : XRegisterTag, projection?.Fields is null ? 0 : 1);
                owner.Operand(XRegisterTag, 0);
                owner.Operand(XRegisterTag, 0);
                owner.EmitFrameReturn(1);
            }

            void EmitSkip()
            {
                Load(0);
                owner.Op(TailLocalCallWithFrame, BeamWire.UnsignedTag, 1);
                owner.Operand(LabelTag, entry);
                owner.Operand(BeamWire.UnsignedTag, 2);
            }
        }

        private bool IsExhaustiveLocalBooleanSelector(Expr expression, bool allowNegation = false)
        {
            if (!owner.SsaTypeInferenceEnabled || owner.ModuleOptimizationDisabled
                || owner.OnLoadFunction is not null || owner.SourceModule?.DeclaredNifs is { Count: > 0 }
                || expression is not Expr.Call { Module: null, DynamicRemote: false } call
                || owner.ResolvesErlangBif(call))
            {
                return false;
            }

            var target = (call.Function, call.Arguments.Count);

            return localFunctions.TryGetValue(target, out var function)
                && !owner.IsDeclaredNative(target)
                && function.Clauses.All(clause => IsBooleanResult(clause.Body, allowNegation)
                    || HasBooleanOperatorResult(clause.Body));
        }

        private bool IsExhaustiveBoundLocalBooleanSelector(Expr.Case decision)
        {
            if (decision.Value is not Expr.Variable selector || parentFunction is null)
            {
                return false;
            }

            foreach (Clause clause in parentFunction.Clauses)
            {
                if (clause.Body is Expr.Sequence
                    {
                        Items:
                        [
                            Expr.Match { Pattern: Erlang.Pattern.Variable producer, Value: Expr.Call call },
                            Expr.Match { Pattern: Erlang.Pattern.Variable, Value: Expr.Case use },
                            _,
                            ..
                        ]
                    } && ReferenceEquals(use, decision) && selector.Name == producer.Name
                    && selector.Name != VariableScopeNames.Wildcard
                    && clause.Patterns.All(pattern => pattern is Erlang.Pattern.Any
                        || pattern is Erlang.Pattern.Variable variable && variable.Name != selector.Name))
                {
                    // This is the first binding in its clause and the next expression
                    // selects the same immutable result. Exceptions from the call still propagate.
                    return IsExhaustiveLocalBooleanSelector(call, allowNegation: true);
                }
            }

            return false;
        }

        private static bool IsBooleanResult(Expr expression, bool allowNegation = false) => expression switch
        {
            Expr.Literal { Value: Atom { Name: "true" or "false" } } => true,
            Expr.Block block => IsBooleanResult(block.Body, allowNegation),
            Expr.Sequence { Items: [.., var result] } => IsBooleanResult(result, allowNegation),
            Expr.Case decision => decision.Clauses.All(branch => IsBooleanResult(branch.Body, allowNegation)),
            Expr.If decision => decision.Clauses.All(branch => IsBooleanResult(branch.Body, allowNegation)),
            Expr.Unary { Operator: ErlangOperators.Not } when allowNegation => true,
            _ => false
        };
    }
}
