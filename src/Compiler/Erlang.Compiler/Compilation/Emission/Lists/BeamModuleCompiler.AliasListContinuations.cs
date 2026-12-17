using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitAliasListContinuations(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function))
            {
                return false;
            }

            if (function.IsRecursiveListMapper)
            {
                return TryEmitAliasedElementCall(function);
            }

            if (function.Clauses is not
                [
                { Guard: null, Patterns: [Erlang.Pattern.Variable callback, Erlang.Pattern.Variable input], Body: Expr.Case selected }
                ] || !DistinctBindings(callback, input))
            {
                return false;
            }

            var names = new HashSet<string>([callback.Name, input.Name], StringComparer.Ordinal);
            if (ReadPairInspection(selected, names) is not { Body: Expr.Sequence { Items: [_, .., Expr.Case choice] } stages } pair
                || !MatchesVariables(pair.Read.Arguments, input)
                || ReadUnchangedPair(pair.Otherwise, names) is not { } rejected || rejected.Equals(pair.Tag)
                || !HasDirectCallbackArity(function, 0, 1)
                || choice is not
                {
                    Value: Expr.Call last,
                    Clauses: [
                    {
                        Guard: null,
                        Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Variable only], Tail: null }],
                        Body: Expr.Apply { Function: Expr.Variable called, Arguments: [Expr.Variable arg] } apply
                    },
                    {
                        Guard: null,
                        Patterns: [Erlang.Pattern.List { Items: [var a, var b], Tail: { } remainder }],
                        Body: var many
                    },
                    { Guard: null, Patterns: [var nil], Body: var none }
                    ]
                }
                || !IsEmptyListPattern(nil) || !IsEffectWildcard(a) || !IsEffectWildcard(b) || !IsEffectWildcard(remainder)
                || called.Name != callback.Name || only.Name != arg.Name
                || !AttributeLiteral.TryNormalizeConstant(many, out var ambiguous)
                || !AttributeLiteral.TryNormalizeConstant(none, out var absent))
            {
                return false;
            }

            // Only mapping helpers whose terminal branch is nil (or the
            // already-proved nil input) preserve the proper-list property.
            var calls = new List<EntryCall>();
            var current = pair.Value;
            bool proper = false;
            foreach (var item in stages.Items.SkipLast(1))
            {
                if (item is not Expr.Match { Pattern: Erlang.Pattern.Variable next, Value: Expr.Call call }
                    || !BindOnce(names, next) || !Append(call))
                {
                    return false;
                }
                current = next;
            }
            if (!Append(last) || !proper || !BindOnce(names, only))
            {
                return false;
            }

            int success = Label();
            int single = Label();
            int empty = Label();
            int forward = Label();
            int invalid = Label();
            EmitFrameAllocation(2, 1);
            SaveOutgoingX(0, 0);
            owner.MoveToX0(XRegisterTag, 1);
            var at = EmitBranchCall(pair.Read, location);
            EmitSelectedPair(
                pair.Tag,
                success,
                rejected,
                forward,
                invalid
            );
            owner.EmitTuplePart(0, 1, 0);
            at = EmitProjectionChain(calls.ToArray(), at);
            owner.EmitNonemptyList(0, empty);
            owner.EmitListParts(
                0,
                XRegisterTag,
                1,
                XRegisterTag,
                0
            );
            owner.EmitNonemptyList(0, single);
            owner.EmitConstant(ambiguous, 0);
            owner.EmitFrameReturn(1);
            Mark(single);
            owner.MoveToX0(XRegisterTag, 1);
            ReloadOutgoingY(0, 1);
            EmitKnownCallback(apply, at);
            owner.EmitFrameReturn(1);
            Mark(empty);
            owner.EmitConstant(absent, 0);
            owner.EmitFrameReturn(1);
            Mark(forward);
            owner.EmitFrameReturn(1);
            EmitBooleanCaseFailure(invalid, CaseSourceLocation(selected));

            return true;

            bool Append(Expr.Call call)
            {
                if (!MatchesVariables(call.Arguments, current) || ReadEntryCall(call, [current.Name]) is not { } step)
                {
                    return false;
                }

                calls.Add(step);
                if (step.Module is not null || !localFunctions.TryGetValue((call.Function, 1), out var helper)
                    || !helper.IsRecursiveListMapper || owner.IsDeclaredNative((call.Function, 1)))
                {
                    proper = false;

                    return true;
                }

                proper = helper.Clauses is [.., { Guard: null, Patterns: [var pattern], Body: var body }, _]
                    && IsEmptyListPattern(pattern) && IsNilExpression(body)
                    || proper && helper.Clauses[^1] is
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Variable terminal], Body: Expr.Variable returned
                    } && terminal.Name == returned.Name;

                return true;
            }
        }

        // A generator that projects only its whole aliased head can reuse X0
        // as the cursor. Failed predicates recurse on that cursor unchanged.
        private bool TryEmitAliasedElementCall(FunctionDefinition function)
        {
            if (!function.IsRecursiveListMapper || function.IsStrictRecursiveListMapper || function.Arity != 1
                || function.Clauses is not
                [
                {
                    Guard: null,
                    Patterns: [Erlang.Pattern.List { Items: [AliasPattern alias], Tail: Erlang.Pattern.Variable tail }],
                    Body: Expr.List { Items: [Expr.Call project], Tail: Expr.Call recur }
                },
                {
                    Guard: null,
                    Patterns: [Erlang.Pattern.List { Items: [var skipped], Tail: Erlang.Pattern.Variable rest }],
                    Body: Expr.Call advance
                },
                { Guard: null, Patterns: [var emptyPattern], Body: var end },
                { Guard: null, Body: Expr.Call invalid }
                ]
                || !TryReadPatternAlias(alias, out var head, out var shape) || !DistinctBindings(head, tail)
                || shape is not Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom tag }, _, ..] } tuple
                || !MatchesVariables(project.Arguments, head) || !TryResolveOrdinaryCallTarget(project, out var module)
                || !IsEffectWildcard(skipped) || !MatchesVariables(recur.Arguments, tail) || !MatchesVariables(advance.Arguments, rest)
                || recur.Function != function.Name || advance.Function != function.Name
                || recur.Module is not null || advance.Module is not null || recur.DynamicRemote || advance.DynamicRemote
                || !IsEmptyListPattern(emptyPattern) || !IsNilExpression(end) || !entries.TryGetValue((function.Name, 1), out int entry))
            {
                return false;
            }

            var tests = new List<(int Index, Atom Expected)>();
            for (int index = 1; index < tuple.Items.Count; index++)
            {
                if (tuple.Items[index] is Erlang.Pattern.Literal { Value: Atom expected })
                {
                    tests.Add((index, expected));
                }
                else if (!IsEffectWildcard(tuple.Items[index]))
                {
                    return false;
                }
            }

            if (tests.Count == 0)
            {
                return false;
            }

            int reject = Label();
            int empty = Label();
            owner.EmitNonemptyList(0, empty);
            owner.EmitListParts(
                0,
                XRegisterTag,
                1,
                XRegisterTag,
                0
            );
            owner.EmitRecordTest(
                reject,
                XRegisterTag,
                1,
                tag,
                tuple.Items.Count
            );
            foreach (var (index, expected) in tests)
            {
                owner.EmitTuplePart(1, index, 2);
                owner.EmitAtomTest(2, expected.Name, reject);
            }
            EmitFrameAllocation(2, 1);
            SaveOutgoingX(0, 0);
            owner.MoveToX0(XRegisterTag, 1);
            var at = EmitBranchCall(project with { Module = module }, location);
            owner.Op(Swap, YRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            var line = invalid.SourceLine == 0 ? location : CallLocation(invalid, location);
            if (line != at)
            {
                owner.EmitLine(line);
            }
            EmitBranchCall(recur, line);
            EmitOwnedRecordHeap(ConsHeapWords, 1);
            EmitBranchCons(() => owner.Operand(YRegisterTag, 0), 0, 0);
            owner.EmitFrameReturn(1);

            Mark(reject);
            EmitRecursiveListMappingRejection(function, entry, 1);
            owner.EmitMappingEnd(empty, Label());

            return true;
        }
    }
}
