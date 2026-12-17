using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitRepeatedRecordChoice(FunctionDefinition function)
        {
            if (function.Arity != 2 || function.IsInlineFailure || !CanEmitClosedTryTuple(function)
                || function.Clauses is not [
                { Guard: null, Patterns: [var literal, Erlang.Pattern.Variable], Body: var empty },
                { Guard: null, Patterns: [Erlang.Pattern.Variable x, Erlang.Pattern.Variable y], Body: var equal },
                { Guard: null, Patterns: [Erlang.Pattern.Tuple tuple, Erlang.Pattern.Variable], Body: var noValue },
                { Guard: null, Patterns: [Erlang.Pattern.Tuple repeated, Erlang.Pattern.Variable key], Body: var matches },
                { Guard: null, Patterns: var rest, Body: var rejected }]
                || !IndependentVariables(rest) || IsWildcard(x) || x.Name != y.Name || IsWildcard(key)
                || ReadClosedTuplePatternLiteral(literal) is not { } initial
                || ReadSingleTupleField(tuple) is not { } member || ReadClosedTuplePatternLiteral(member.Field) is not { } absent
                || repeated.Items.Count != tuple.Items.Count || repeated.Items[0] is not Erlang.Pattern.Literal { Value: Atom tag }
                || !member.Tag.Equals(tag) || repeated.Items[member.Index] is not Erlang.Pattern.Variable field || field.Name != key.Name
                || !TryFoldSourceConstant(rejected, out var miss)
                || !TryFoldSourceConstant(empty, out var first) || !miss.Equals(first)
                || !TryFoldSourceConstant(noValue, out var other) || !miss.Equals(other)
                || !TryFoldSourceConstant(equal, out var hit) || !TryFoldSourceConstant(matches, out var accepted)
                || !hit.Equals(accepted))
            {
                return false;
            }

            var checks = new List<(int Column, Term Value)>();
            for (int i = 1; i < repeated.Items.Count; i++)
            {
                if (i == member.Index || IsEffectWildcard(repeated.Items[i]))
                {
                    continue;
                }

                if (ReadClosedTuplePatternLiteral(repeated.Items[i]) is not { } constant)
                {
                    return false;
                }

                checks.Add((i, constant));
            }

            int success = Label();
            int fallback = Label();
            EmitColumnComparison(
                0,
                initial,
                fallback,
                ExactNotEqualTest
            );
            owner.Op(ExactNotEqualTest, LabelTag, success);
            owner.Operand(XRegisterTag, 1);
            owner.Operand(XRegisterTag, 0);
            owner.EmitRecordTest(
                fallback,
                XRegisterTag,
                0,
                tag,
                tuple.Items.Count
            );
            owner.EmitTuplePart(0, member.Index, 2);
            EmitColumnComparison(
                2,
                absent,
                fallback,
                ExactNotEqualTest
            );
            for (int i = 0; i < checks.Count; i++)
            {
                int target = i + 1 == checks.Count ? 0 : 3;
                owner.EmitTuplePart(0, checks[i].Column, target);
                EmitColumnComparison(target, checks[i].Value, fallback);
            }

            owner.Op(ExactEqualTest, LabelTag, fallback);
            owner.Operand(XRegisterTag, 1);
            owner.Operand(XRegisterTag, 2);
            Mark(success);
            owner.EmitLiteralReturn(hit);
            Mark(fallback);
            owner.EmitLiteralReturn(miss);

            return true;
        }

        private bool TryEmitHeadProjectionSearch(FunctionDefinition function, int failure)
        {
            if (function.Arity != 2 || function.IsInlineFailure || !CanEmitClosedTryTuple(function)
                || function.Clauses is not [
                { Guard: null, Patterns: [Erlang.Pattern.Variable, var nil], Body: var absent },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable key,
                        Erlang.Pattern.List { Items: [var element], Tail: { } ignored }], Body: var matched
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable sought, Erlang.Pattern.List
                    {
                        Items: [var skip], Tail: Erlang.Pattern.Variable tail
                    }], Body: Expr.Call { Module: null, DynamicRemote: false } next
                }]
                || !IsEmptyListPattern(nil) || IsWildcard(key) || !IsEffectWildcard(ignored) || !IsEffectWildcard(skip)
                || !DistinctBindings(sought, tail) || next.Function != function.Name || !MatchesVariables(next.Arguments, sought, tail)
                || !TryFoldSourceConstant(absent, out var miss) || !TryFoldSourceConstant(matched, out var hit))
            {
                return false;
            }

            var path = new List<Action<int>>();
            while (true)
            {
                if (element is MapPattern { Fields: [{ Key: Expr.Literal { Value: Atom name }, Value: var field }] })
                {
                    path.Add(retry =>
                    {
                        owner.Op(IsMap, LabelTag, retry);
                        owner.Operand(XRegisterTag, 2);
                        EmitKnownMapFields(
                            XRegisterTag,
                            2,
                            retry,
                            (name, XRegisterTag, 2)
                        );
                    });
                    element = field;
                }
                else if (element is Erlang.Pattern.List { Items: [var head], Tail: { } suffix } && IsEffectWildcard(suffix))
                {
                    path.Add(retry =>
                    {
                        owner.EmitNonemptyList(2, retry);
                        owner.Op(GetHead, XRegisterTag, 2);
                        owner.Operand(XRegisterTag, 2);
                    });
                    element = head;
                }
                else
                {
                    break;
                }
            }

            if (path.Count == 0 || element is not Erlang.Pattern.Variable reference || reference.Name != key.Name)
            {
                return false;
            }

            int retry = Label();
            int exhausted = Label();
            owner.EmitNonemptyList(1, exhausted);
            owner.EmitListParts(
                1,
                XRegisterTag,
                2,
                XRegisterTag,
                1
            );
            foreach (var read in path)
            {
                read(retry);
            }

            owner.Op(ExactEqualTest, LabelTag, retry);
            owner.Operand(XRegisterTag, 2);
            owner.Operand(XRegisterTag, 0);
            owner.EmitLiteralReturn(hit);
            Mark(retry);
            EmitPreparedTail(next, location);
            Mark(exhausted);
            owner.EmitNilTest(XRegisterTag, 1, failure);
            owner.EmitLiteralReturn(miss);

            return true;
        }

        private bool HasAliasedEntryPattern(FunctionDefinition function, int index, Func<Erlang.Pattern, bool> proof)
        {
            return HasOnlyLocalCalls(
                function,
                function.Arity,
                (caller, site) =>
                site.Arguments[index] is Expr.Variable input
                && caller.Clauses.FirstOrDefault(row => HasUnshadowedInvocation(row, site)) is { } row
                && row.Patterns.Any(pattern => Binds(pattern, input.Name))
            );

            bool Binds(Erlang.Pattern pattern, string name) => pattern switch
            {
                AliasPattern alias => TryReadPatternAlias(alias, out var binding, out var shape)
                    && (binding.Name == name && proof(shape) || Binds(shape, name)),
                Erlang.Pattern.Tuple tuple => tuple.Items.Any(item => Binds(item, name)),
                Erlang.Pattern.List list => list.Items.Any(item => Binds(item, name)) || list.Tail is { } rest && Binds(rest, name),
                MapPattern map => map.Fields.Any(field => Binds(field.Value, name)),
                _ => false
            };
        }

        private static (Atom Key, Atom Default, Atom Other, Expr Positive, Expr Negative)? ReadDefaultedAtomChoice(
            Expr.Case decision, string name)
        {
            if (decision.Value is not Expr.Call
                {
                    DynamicRemote: false, Module: MapModuleNames.Module, Function: MapModuleNames.Get,
                    Arguments: [Expr.Literal { Value: Atom key }, Expr.Variable source, Expr.Literal { Value: Atom missing }]
                }
                || source.Name != name || decision.Clauses is not [
                { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom first }], Body: var yes },
                { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom second }], Body: var no }]
                || first.Equals(second))
            {
                return null;
            }

            if (first.Equals(missing))
            {
                return (key, first, second, yes, no);
            }

            return second.Equals(missing) ? (key, second, first, no, yes) : null;
        }

        private void EmitDefaultedAtomChoice(
            int input,
            Atom key,
            (Atom Token, int Label) whenMissing,
            (Atom Token, int Label) other,
            int invalid
        )
        {
            EmitKnownMapFields(
                XRegisterTag,
                input,
                whenMissing.Label,
                (key, XRegisterTag, 0)
            );
            owner.EmitMembershipSelect(0, invalid, new[] { whenMissing, other }
                .OrderBy(row => row.Token, AtomDispatchOrder).Select(row => ((Term)row.Token, row.Label)));
        }

        private bool TryEmitDefaultedAtomChoice(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure)
            {
                return false;
            }
            if (function.Clauses is [{ Guard: null, Patterns: [Erlang.Pattern.Variable input], Body: Expr.Case decision }]
                && !IsWildcard(input) && ReadDefaultedAtomChoice(decision, input.Name) is { } choice
                && choice.Positive is Expr.Call { Arguments: [] } call && BindActionCall(ref call)
                && TryFoldSourceConstant(choice.Negative, out var alternative))
            {
                int normal = Label();
                int ready = Label();
                int badMap = Label();
                int invalid = Label();
                owner.Op(IsMap, LabelTag, badMap);
                owner.Operand(XRegisterTag, 0);
                EmitDefaultedAtomChoice(
                    0,
                    choice.Key,
                    (choice.Default, ready),
                    (choice.Other, normal),
                    invalid
                );
                Mark(normal);
                owner.EmitLiteralReturn(alternative);
                Mark(ready);
                EmitPreparedTail(call, location);
                Mark(badMap);
                EmitIndexedBadMap(0, null, default);
                EmitBinaryCaseFailure(decision, invalid, 0);

                return true;
            }

            if (function.Clauses is not [
                { Guard: null, Patterns: [var token, var alias, Erlang.Pattern.Variable map], Body: Expr.Case selected },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable a, Erlang.Pattern.Variable retained,
                    Erlang.Pattern.Variable b], Body: Expr.Variable original
                }]
                || ReadClosedTuplePatternLiteral(token) is not { } expected
                || !IndependentVariables([a, retained, b]) || IsWildcard(retained) || retained.Name != original.Name
                || ReadDefaultedAtomChoice(selected, map.Name) is not { } change
                || change.Positive is not Expr.RecordUpdate
                {
                    Value: Expr.Variable receiver,
                    Fields: [{ Value: Expr.Call { Arguments: [] } invoke } field]
                } update
                || change.Negative is not Expr.Variable keep || !BindActionCall(ref invoke)
                || ReadSelectedRecordAlias(alias, update.Name, update.Arity) is not { } check
                || !DistinctBindings(check.State, map) || keep.Name != check.State.Name || receiver.Name != check.State.Name
                || ReadClosedTuplePatternLiteral(check.Item) is not { } value
                || !owner.HasMapEntryFact((function.Name, function.Arity), 2)
                    && !HasAliasedEntryPattern(function, 2, pattern => pattern is MapPattern))
            {
                return false;
            }

            int apply = Label();
            int unchanged = Label();
            int reject = Label();
            EmitColumnComparison(0, expected, unchanged);
            owner.EmitRecordTest(
                unchanged,
                XRegisterTag,
                1,
                Term.A(update.Name),
                update.Arity
            );
            owner.EmitTuplePart(1, check.Field, 0);
            EmitColumnComparison(0, value, unchanged);
            EmitDefaultedAtomChoice(
                2,
                change.Key,
                (change.Default, apply),
                (change.Other, unchanged),
                reject
            );
            Mark(apply);
            EmitFrameAllocation(2, 1);
            SaveOutgoingX(1, 0);
            EmitBranchCall(invoke, location);
            EmitOwnedRecordHeap(update.Arity + 1, 1);
            EmitOwnedRecordUpdate(
                update.Arity,
                YRegisterTag,
                0,
                0,
                [(field.Index, XRegisterTag, 0, null)]
            );
            owner.EmitFrameReturn(1);
            Mark(unchanged);
            owner.MoveToX0(XRegisterTag, 1);
            owner.instructions.WriteByte(Return);
            EmitBinaryCaseFailure(selected, reject, 0);

            return true;
        }
    }
}
