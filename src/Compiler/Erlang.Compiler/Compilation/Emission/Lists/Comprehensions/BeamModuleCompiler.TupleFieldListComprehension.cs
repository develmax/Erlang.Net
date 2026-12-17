using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private static (int Arity, Atom? Tag, int? Field)? ReadTupleListProjection(Pattern item, Expr body)
    {
        (Pattern, Pattern.Variable?) projection = item switch
        {
            AliasPattern { Left: Pattern.Tuple left, Right: Pattern.Variable variable } => (left, variable),
            AliasPattern { Left: Pattern.Variable variable, Right: Pattern.Tuple right } => (right, variable),
            _ => (item, null)
        };
        var (pattern, alias) = projection;
        if (pattern is not Pattern.Tuple tuple || body is not Expr.Variable { Name: not VariableScopeNames.Wildcard } value)
        {
            return null;
        }

        Atom? tag = tuple.Items.FirstOrDefault() is Pattern.Literal { Value: Atom atom } ? atom : null;
        if (alias is not null && (tag is null || alias.Name != value.Name))
        {
            return null;
        }

        int? field = null;
        var names = new HashSet<string>(StringComparer.Ordinal);
        if (alias is not null)
        {
            names.Add(alias.Name);
        }

        for (int index = tag is null ? 0 : 1; index < tuple.Items.Count; index++)
        {
            if (tuple.Items[index] is not Pattern.Variable binding
                || binding.Name != VariableScopeNames.Wildcard && !names.Add(binding.Name))
            {
                return null;
            }

            if (binding.Name == value.Name)
            {
                field = index;
            }
        }

        return alias is not null || field.HasValue ? (tuple.Items.Count, tag, field) : null;
    }

    private sealed partial class GeneralEmitter
    {
        // Fold immutable bindings before choosing the entry frame. No call can
        // observe these matches. Only the singleton head survives the producer.
        private bool TryEmitSingletonMapperInput(FunctionDefinition function, int failure)
        {
            if (function.Clauses is not [
                {
                    Patterns: [Pattern.List { Items: [Pattern.Variable head], Tail: null }],
                    Guard: Expr.Call guard, Body: Expr.Sequence
                    {
                        Items: [..,
                        Expr.Match { Pattern: Pattern.Variable seed, Value: Expr.Call { Arguments: [] } start },
                        Expr.Match
                        {
                            Pattern: Pattern.Variable result, Value: Expr.Call
                            {
                                Module: null, DynamicRemote: false,
                                Arguments: [Expr.Variable data, Expr.Variable context]
                            } map
                        },
                        Expr.Tuple { Items: [Expr.Literal wrapper, Expr.Tuple { Items: [Expr.Tuple parameters, Expr.Variable output] }] }]
                    } sequence
                }]
                || !MatchesDispatchGuard(guard, IsList, head.Name)
                || !DistinctBindings(head, seed, result) || head.Name != data.Name || seed.Name != context.Name
                || output.Name != result.Name || !TryResolveOrdinaryCallTarget(start, out _)
                || !localFunctions.TryGetValue((map.Function, 2), out var mapper) || !mapper.IsRecursiveListMapper)
            {
                return false;
            }

            var constants = new Dictionary<string, Term>(StringComparer.Ordinal);
            foreach (var expression in sequence.Items.SkipLast(3))
            {
                if (expression is not Expr.Match { Pattern: Pattern.Variable name, Value: var value }
                    || !DistinctBindings(
                        head,
                        seed,
                        result,
                        name
                    ) || !TryFoldSourceConstant(value, out var constant)
                    || !constants.TryAdd(name.Name, constant))
                {
                    return false;
                }
            }

            var values = new List<Term>();
            foreach (var parameter in parameters.Items)
            {
                if (parameter is Expr.Variable variable && constants.TryGetValue(variable.Name, out var bound))
                {
                    values.Add(bound);
                }
                else if (TryFoldSourceConstant(parameter, out var constant))
                {
                    values.Add(constant);
                }
                else
                {
                    return false;
                }
            }

            owner.EmitNonemptyList(0, failure);
            owner.Op(GetList, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            owner.Operand(XRegisterTag, 2);
            owner.Op(IsNil, LabelTag, failure);
            owner.Operand(XRegisterTag, 2);
            owner.Op(IsList, LabelTag, failure);
            owner.Operand(XRegisterTag, 1);
            EmitFrameAllocation(2, 1);
            SaveOutgoingX(1, 0);
            var at = EmitBranchCall(start, location);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            ReloadOutgoingY(0, 0);
            TrimConsumedInput(0);
            EmitBranchCall(map, at);
            EmitOwnedRecordHeap(6, 1);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(Term.Tuple(values.ToArray()));
            owner.Operand(XRegisterTag, 0);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(wrapper.Value);
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn();

            return true;
        }

        // A list mapper returning [] or cons cells supplies the list proof.
        // A failing singleton test must still report the complete list in X0.
        private bool TryEmitSingletonMapperResult(FunctionDefinition function, int failure)
        {
            if (function.Clauses is not [
                {
                    Patterns: [Pattern.Variable capture], Guard: Expr.Call guard,
                    Body: Expr.Sequence
                    {
                        Items: [
                    Expr.Match { Pattern: Pattern.Variable source, Value: Expr.Call { Arguments: [Expr.Literal seed] } producer },
                    Expr.Case
                        {
                            Value: Expr.Call { Module: null, DynamicRemote: false } map,
                            Clauses: [{ Guard: null, Patterns: [var nil], Body: var empty },
                            {
                                Guard: null, Patterns: [Pattern.List { Items: [Pattern.Variable element], Tail: null }],
                                Body: Expr.Case
                                {
                                    Value: Expr.Call action, Clauses: [
                                    { Guard: null, Patterns: [Pattern.Literal { Value: Atom ok }], Body: Expr.Call normal },
                                    {
                                        Guard: null, Patterns: [Pattern.Tuple
                                        {
                                            Items: [Pattern.Literal { Value: Atom tag },
                                        Pattern.Literal { Value: Atom special }]
                                        }], Body: Expr.Call alternative
                                    },
                                    {
                                        Guard: null, Patterns: [Pattern.Tuple
                                        {
                                            Items: [Pattern.Literal { Value: Atom fallback },
                                        Pattern.Variable reason]
                                        }], Body: Expr.Tuple
                                        {
                                            Items: [Expr.Literal returned,
                                            Expr.Variable why]
                                        }
                                    }]
                                } inner
                            }]
                        } outer]
                    }
                }]
                || !DistinctBindings(
                    capture,
                    source,
                    element,
                    reason
                ) || !MatchesDispatchGuard(guard, IsPid, capture.Name)
                || !IsEmptyListPattern(nil) || !TryFoldSourceConstant(empty, out var missing)
                || !tag.Equals(fallback) || !tag.Equals(returned.Value) || why.Name != reason.Name
                || !TryResolveOrdinaryCallTarget(producer, out _) || !MatchesVariables(map.Arguments, source, capture)
                || !localFunctions.TryGetValue((map.Function, 2), out var mapper) || !mapper.IsRecursiveListMapper
                || !mapper.HasProperListResult || owner.IsDeclaredNative((map.Function, 2))
                || !AcceptsElement(action, element.Name) || !AcceptsElement(normal, element.Name) || !AcceptsElement(alternative, element.Name))
            {
                return false;
            }

            int forward = Label();
            int atom = Label();
            int none = Label();
            int invalidReply = Label();
            int invalidRows = Label();
            owner.Op(IsPid, LabelTag, failure);
            owner.Operand(XRegisterTag, 0);
            EmitBranchFrame(1, 0);
            owner.EmitConstant(seed.Value, 0);
            var at = EmitBranchCall(producer, location);
            ReloadOutgoingY(0, 1);
            EmitFrameInitialization(0, 1);
            at = EmitBranchCall(map, at);
            owner.EmitNonemptyList(0, none);
            owner.Op(GetList, XRegisterTag, 0);
            owner.Operand(YRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            owner.Op(IsNil, LabelTag, invalidRows);
            owner.EmitTypedRegister(1, ProperListTypeBits);
            Arguments(action);
            at = EmitBranchCall(action, at);
            EmitCheckedPairSelector(tag, atom, invalidReply);
            owner.EmitTuplePart(0, 1, 1);
            owner.EmitAtomTest(1, special.Name, forward);
            Arguments(alternative);
            EmitBranchTail(alternative, 1, at);
            Mark(forward);
            owner.EmitFrameReturn(1);
            Mark(atom);
            owner.EmitAtomTest(0, ok.Name, invalidReply);
            Arguments(normal);
            EmitBranchTail(normal, 1, at);
            Mark(none);
            owner.EmitConstant(missing, 0);
            owner.EmitFrameReturn(1);
            EmitBooleanCaseFailure(invalidReply, CaseSourceLocation(inner));
            EmitBooleanCaseFailure(invalidRows, CaseSourceLocation(outer));

            return true;

            bool AcceptsElement(Expr.Call call, string name) =>
                call.Arguments is [Expr.Literal, Expr.Variable argument] && argument.Name == name
                && TryResolveOrdinaryCallTarget(call, out _);

            void Arguments(Expr.Call call)
            {
                ReloadOutgoingY(0, 1);
                owner.EmitConstant(((Expr.Literal)call.Arguments[0]).Value, 0);
            }
        }

        private bool TryEmitTupleFieldListComprehension(FunctionDefinition function)
        {
            if (TryEmitCheckedRecordListProjection(function))
            {
                return true;
            }

            if (!owner.SsaTypeInferenceEnabled || !function.IsRecursiveListMapper
                || function.Clauses[0] is not
                {
                    Guard: null,
                    Patterns: [Pattern.List { Items: [var item] }],
                    Body: Expr.List { Items: [var mapped] }
                }
                || ReadTupleListProjection(item, mapped) is not { } projection
                || !entries.TryGetValue((function.Name, 1), out int entry))
            {
                return false;
            }

            int empty = Label();
            if (function.HasProvenRecursiveTupleInput)
            {
                owner.EmitNonemptyList(0, empty);
                EmitFrameAllocation(1, 1);
                owner.EmitListParts(
                    0,
                    YRegisterTag,
                    0,
                    XRegisterTag,
                    0
                );
                EmitProjectedCons();
                EmitRecursiveListMappingEnd(function, empty);

                return true;
            }

            int skip = Label();
            owner.EmitNonemptyList(0, empty);
            owner.EmitListParts(
                0,
                XRegisterTag,
                1,
                XRegisterTag,
                0
            );
            if (projection.Tag is { } tag)
            {
                EmitDetailRecordTest(
                    1,
                    projection.Arity,
                    tag,
                    skip
                );
            }
            else
            {
                owner.EmitTupleCheck(1, projection.Arity, skip);
            }

            EmitFrameAllocation(2, 1);
            owner.MoveRegister(
                XRegisterTag,
                1,
                YRegisterTag,
                0
            );

            EmitProjectedCons();
            Mark(skip);
            EmitRecursiveListMappingRejection(function, entry, 1);
            EmitRecursiveListMappingEnd(function, empty);

            return true;

            void EmitProjectedCons()
            {
                if (projection.Field is not int field)
                {
                    owner.EmitRecursiveCons(entry, 1);

                    return;
                }

                EmitRecursiveFieldCons(entry, field);
            }
        }

        private bool TryEmitCheckedRecordListProjection(FunctionDefinition function)
        {
            if (!owner.SsaTypeInferenceEnabled || owner.ModuleOptimizationDisabled || !function.IsRecursiveListMapper
                || function.Clauses is not
                [
                {
                    Guard: null,
                    Patterns: [Pattern.List { Items: [Pattern.Variable item] }],
                    Body: Expr.List { Items: [Expr.RecordAccess { Value: Expr.Variable source } access] }
                },
                ..
                ] || source.Name != item.Name || source.Name == VariableScopeNames.Wildcard
                || function.Clauses is not [_, { Body: Expr.Variable }]
                    && !(function.HasProperListResult && function.Clauses is
                        [_, { Body: Expr.Literal { Value: Nil } }, { Body: Expr.Call }])
                || !entries.TryGetValue((function.Name, 1), out int entry))
            {
                return false;
            }

            // The tag test must precede recursion even when the tail has
            // no list proof. Only the now-infallible field read can sink.
            int empty = Label();
            int badRecord = Label();
            owner.EmitNonemptyList(0, empty);
            owner.EmitListParts(
                0,
                XRegisterTag,
                1,
                XRegisterTag,
                0
            );
            EmitDetailRecordTest(
                1,
                access.Arity,
                new Atom(access.Name),
                badRecord
            );
            EmitFrameAllocation(2, 1);
            owner.MoveRegister(
                XRegisterTag,
                1,
                YRegisterTag,
                0
            );
            EmitRecursiveFieldCons(entry, access.Index);
            EmitRecursiveListMappingEnd(function, empty);

            Mark(badRecord);
            BeamSourceLocation failure = access.SourceLine > 0
                ? new(access.PreprocessorFile ?? location.File, access.SourceLine)
                : location;
            if (failure != location)
            {
                owner.EmitLine(failure);
            }

            owner.Op(BadRecord, XRegisterTag, 1);

            return true;
        }

        private void EmitRecursiveFieldCons(int entry, int field)
        {
            // The checked field is read only to construct the result after recursion.
            owner.EmitFieldCall(1, entry);
            owner.Op(TestHeap, BeamWire.UnsignedTag, ConsHeapWords);
            owner.Operand(BeamWire.UnsignedTag, 1);
            owner.EmitTuplePart(
                0,
                field,
                1,
                inputTag: YRegisterTag
            );
            owner.Op(PutList, XRegisterTag, 1);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(1);
        }
    }
}
