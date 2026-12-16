using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record RecoveredAppendPlan(
            Expr.Call Transform,
            Term End,
            Term[] Prefix,
            Atom Class,
            Term Tag,
            Expr.Call Raise
        );

        private static Term[]? ReadFoldedSeparator(Expr expression)
        {
            if (AppendPrefix(expression) is not { Count: > 0 and <= MaximumFoldedLiteralAppendLength } prefix
                || prefix.Any(item => item is not Expr.Literal))
            {
                return null;
            }

            return prefix.Cast<Expr.Literal>().Select(item => item.Value).ToArray();
        }

        private void EmitFoldedSeparator(Term[] prefix)
        {
            EmitOwnedRecordHeap(ConsHeapWords * prefix.Length, 1);
            for (int i = prefix.Length - 1; i >= 0; --i)
            {
                EmitBranchCons(() => owner.LiteralOperand(prefix[i]), 0, i == 0 ? 1 : 0);
            }
        }

        private RecoveredAppendPlan? ReadRecoveredAppend(FunctionDefinition function)
        {
            if (owner.IsDeclaredNative((function.Name, 2)) || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable a, Erlang.Pattern.Variable b],
                    Body: Expr.Try
                    {
                        After: null, Body: Expr.Binary
                        {
                            Operator: ErlangOperators.Append, Left: Expr.Variable first,
                            Right: Expr.Binary
                            {
                                Operator: ErlangOperators.Append, Left: var separator, Right: Expr.Binary
                                {
                                    Operator: ErlangOperators.Append, Left: Expr.Call convert, Right: var suffix
                                }
                            }
                        },
                        Clauses: [{ Guard: null, Patterns: [Erlang.Pattern.Variable value], Body: Expr.Variable same }],
                        Catches: [
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Tuple
                                {
                                    Items: [
                                Erlang.Pattern.Literal { Value: Atom kind }, var reason, var stack]
                                }],
                                Body: Expr.Call
                                {
                                    Function: AutoImportNames.Throw, Arguments: [Expr.Tuple
                                    {
                                        Items: [
                                    Expr.Literal tag, Expr.Tuple { Items: var arguments }]
                                    }]
                                } raise
                            }]
                    }
                }]
                || !DistinctBindings(a, b, value) || first.Name != a.Name || same.Name != value.Name
                || !MatchesVariables(convert.Arguments, b) || !TryResolveOrdinaryCallTarget(convert, out _)
                || !MatchesVariables(arguments, a, b) || !owner.ResolvesErlangBif(raise) || !IsWildcard(reason) || !IsWildcard(stack)
                || ReadFoldedSeparator(separator) is not { } prefix || !TryFoldSourceConstant(suffix, out var tail))
            {
                return null;
            }
            var rest = tail;
            while (rest is Cons cell)
            {
                rest = cell.Tail;
            }

            return rest is Nil ? new(
                convert,
                tail,
                prefix,
                kind,
                tag.Value,
                raise with { Module = ErlangModuleNames.Module }
            ) : null;
        }

        private bool TryEmitRecoveredAppend(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || ReadRecoveredAppend(function) is not { } plan)
            {
                return false;
            }
            int caught = Label();
            int rethrow = Label();
            EmitBranchFrame(2, 0, 1);
            owner.Op(TryEnter, YRegisterTag, 2);
            owner.Operand(LabelTag, caught);
            owner.MoveToX0(XRegisterTag, 1);
            EmitBranchCall(plan.Transform, location);
            owner.EmitConstant(plan.End, 1);
            Call(ErlangModuleNames.Module, ErlangOperators.Append, 2);
            EmitFoldedSeparator(plan.Prefix);
            ReloadOutgoingY(1, 0);
            Call(ErlangModuleNames.Module, ErlangOperators.Append, 2);
            owner.Op(TryEnd, YRegisterTag, 2);
            owner.EmitFrameReturn(3);
            Mark(caught);
            owner.Op(TryCase, YRegisterTag, 2);
            owner.EmitAtomTest(
                0,
                plan.Class.Name,
                rethrow,
                AtomTypeBits
            );
            EmitOwnedRecordHeap(6, 0);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.Operand(YRegisterTag, 1);
            owner.Operand(YRegisterTag, 0);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(plan.Tag);
            owner.Operand(XRegisterTag, 0);
            EmitBranchTail(plan.Raise, 3, location);
            Mark(rethrow);
            owner.Op(Raise, XRegisterTag, 2);
            owner.Operand(XRegisterTag, 1);

            return true;
        }

        private bool TryEmitConditionalAppendTable(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || function.Clauses.Count < 3
                || function.Clauses[^1] is not
                {
                    Guard: null, Patterns: [var ignore, Erlang.Pattern.Variable host, Erlang.Pattern.Variable input],
                    Body: Expr.Binary
                    {
                        Operator: ErlangOperators.Append, Left: Expr.Variable original,
                        Right: Expr.Binary { Operator: ErlangOperators.Append, Left: var separator, Right: Expr.Call convert }
                    }
                }
                || !DistinctBindings(host, input) || !IndependentVariables([ignore], host, input)
                || original.Name != host.Name || !MatchesVariables(convert.Arguments, input)
                || ReadFoldedSeparator(separator) is not { } prefix)
            {
                return false;
            }
            if (convert.Function == AutoImportNames.IntegerToList && owner.ResolvesErlangBif(convert))
            {
                convert = convert with { Module = ErlangModuleNames.Module };
            }
            else if (!TryResolveOrdinaryCallTarget(convert, out _))
            {
                return false;
            }
            var tests = new SortedDictionary<Atom, Term>(Comparer<Atom>.Create(CompareAtoms));
            foreach (var row in function.Clauses.SkipLast(1))
            {
                if (row is not
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom name }, Erlang.Pattern.Variable selected, var test],
                        Body: Expr.Variable result
                    } || selected.Name != result.Name || IsWildcard(selected))
                {
                    return false;
                }
                if (test is AliasPattern alias && TryReadPatternAlias(alias, out var unused, out var pattern)
                    && unused.Name != selected.Name)
                {
                    test = pattern;
                }
                if (test is not Erlang.Pattern.Literal literal || !tests.TryAdd(name, literal.Value))
                {
                    return false;
                }
            }
            var labels = tests.Keys.Reverse().ToDictionary(key => key, _ => Label());
            int success = Label();
            int fallback = Label();
            owner.EmitMembershipSelect(0, fallback, tests.Select(pair => ((Term)pair.Key, labels[pair.Key])));
            int left = tests.Count;
            foreach (var (key, value) in tests.Reverse())
            {
                Mark(labels[key]);
                owner.Op(ExactEqualTest, LabelTag, fallback);
                owner.Operand(XRegisterTag, 2);
                owner.LiteralOperand(value);
                if (--left > 0)
                {
                    JumpTo(success);
                }
            }
            Mark(success);
            owner.MoveToX0(XRegisterTag, 1);
            owner.instructions.WriteByte(Return);
            Mark(fallback);
            EmitFrameAllocation(3, 1);
            SaveOutgoingX(1, 0);
            owner.MoveToX0(XRegisterTag, 2);
            EmitBranchCall(convert, location);
            EmitFoldedSeparator(prefix);
            ReloadOutgoingY(0, 0);
            EmitAppendTail(1);

            return true;
        }

        private bool TryEmitOptionalProjectionCons(FunctionDefinition function)
        {
            if (recursiveClosure is not { SelfName: null, CaptureCount: 1, GuardFailure: null }
                || !owner.SsaTypeInferenceEnabled || owner.ModuleOptimizationDisabled || owner.OnLoadFunction is not null || function.Clauses is not [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Variable key, Erlang.Pattern.Variable acc, Erlang.Pattern.Variable input],
                        Body: Expr.Case
                        {
                            Value: Expr.Call { Module: null, DynamicRemote: false } project, Clauses: [
                            { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom absent }], Body: Expr.Variable same },
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Variable selected], Body: Expr.List
                                {
                                    Items: [Expr.Variable head], Tail: Expr.Variable tail
                                }
                            }]
                        }
                    }]
                || !DistinctBindings(
                    key,
                    acc,
                    input,
                    selected
                ) || same.Name != acc.Name || head.Name != selected.Name
                || tail.Name != acc.Name || !MatchesVariables(project.Arguments, key, input)
                || !localFunctions.TryGetValue((project.Function, 2), out var lookup)
                || ReadProjectedKey(lookup) is not { Combine: { Module: null, DynamicRemote: false } join } converter
                || !localFunctions.TryGetValue((join.Function, 2), out var combine) || ReadRecoveredAppend(combine) is null
                || !absent.Equals(converter.Absent) || !TryResolveOrdinaryCallTarget(project, out _))
            {
                return false;
            }

            int append = Label();
            EmitFrameAllocation(3, 1);
            SaveOutgoingX(1, 0);
            owner.MoveRegister(
                XRegisterTag,
                2,
                XRegisterTag,
                1
            );
            EmitBranchCall(project, location);
            owner.EmitAtomTest(
                0,
                absent.Name,
                append,
                AtomTypeBits | ProperListTypeBits
            );
            ReloadOutgoingY(0, 0);
            owner.EmitFrameReturn(1);
            Mark(append);
            EmitOwnedRecordHeap(ConsHeapWords, 1);
            owner.Op(PutList, XRegisterTag, 0);
            owner.Operand(YRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(1);

            return true;
        }
    }
}
