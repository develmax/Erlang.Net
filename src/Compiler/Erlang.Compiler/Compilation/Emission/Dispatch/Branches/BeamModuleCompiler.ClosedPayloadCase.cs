using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record PayloadReturn(
            Term? Literal = null,
            int Input = -1,
            bool Singleton = false,
            Expr.Call? Transfer = null
        );

        private bool TryEmitClosedPayloadCase(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null
                || function.IsInlineFailure || owner.IsDeclaredNative((function.Name, function.Arity))
                || function.Clauses is not [{ Guard: null, Body: Expr.Case { Value: Expr.Call call, Clauses: [var head, .., var fallback] } decision } row]
                || !IndependentVariables(row.Patterns)
                || head.Patterns is not [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom tag }, var field] }]
                || fallback.Guard is not null || fallback.Patterns is not [var last])
                return false;

            var inputs = row.Patterns.Cast<Erlang.Pattern.Variable>().Select(v => v.Name).ToArray();
            if (ReadEntryCall(call, inputs) is not { } selector || !HasExactAtomOrTaggedTupleResult(selector, tag, 2)
                || !(last is Erlang.Pattern.Variable unused && IsWildcard(unused)
                    || last is Erlang.Pattern.Literal { Value: Atom absent } && OnlyOtherAtom(call, absent))
                || ReadReturn(fallback.Body) is not { } otherwise)
                return false;

            if (decision.Clauses.Count == 2 && head.Guard is null
                && field is Erlang.Pattern.Variable payload && !IsWildcard(payload) && !inputs.Contains(payload.Name)
                && head.Body is Expr.List { Items: [Expr.Variable element], Tail: Expr.Variable rest }
                && element.Name == payload.Name && otherwise.Input >= 0 && !otherwise.Singleton && otherwise.Transfer is null
                && inputs[otherwise.Input] == rest.Name)
            {
                // The tagged result is the only tuple in the closed domain.
                // Keep the original tail across the call on both paths.
                int unchanged = Label();
                EmitFrameAllocation(function.Arity, 1);
                SaveOutgoingX(otherwise.Input, 0);
                EmitEntryCall(selector);
                owner.Op(IsTuple, LabelTag, unchanged);
                owner.EmitTypedRegister(0, LocalAtomOrTupleType);
                EmitOwnedRecordHeap(ConsHeapWords, 1);
                owner.EmitTuplePart(0, 1, 0);
                EmitRecordCons(YRegisterTag, 0);
                owner.EmitFrameReturn(1);
                Mark(unchanged);
                ReloadOutgoingY(0, 0);
                owner.EmitFrameReturn(1);

                return true;
            }

            var arms = new List<(Atom Key, PayloadReturn Result)>();
            var guards = new List<byte>();
            bool decompose = false;
            (Term Outer, Term Inner, Expr.Call Transfer)? invalid = null;
            if (field is Erlang.Pattern.Literal)
            {
                var keys = new HashSet<Atom>();
                foreach (var arm in decision.Clauses.SkipLast(1))
                {
                    if (arm.Guard is not null || arm.Patterns is not [Erlang.Pattern.Tuple
                        {
                            Items: [
                            Erlang.Pattern.Literal { Value: Atom name }, Erlang.Pattern.Literal { Value: Atom key }]
                        }]
                        || !name.Equals(tag) || !keys.Add(key) || ReadReturn(arm.Body) is not { } result)
                        return false;

                    if (result != otherwise)
                        arms.Add((key, result));
                }

                if (arms.Count == 0)
                    return false;
            }
            else
            {
                if (head.Body is not Expr.Variable returned || inputs.Contains(returned.Name))
                    return false;

                if (field is Erlang.Pattern.Variable direct && !IsWildcard(direct) && direct.Name == returned.Name)
                {
                    if (head.Guard is not null && !TypeTest(head.Guard, direct))
                        return false;
                }
                else if (field is AliasPattern alias && TryReadPatternAlias(alias, out var tuple, out var pattern)
                    && !IsWildcard(tuple) && tuple.Name == returned.Name && pattern is Erlang.Pattern.Tuple { Items.Count: > 0 } parts
                    && IndependentVariables(parts.Items, tuple) && head.Guard is { } guard)
                {
                    var tests = new List<Expr>();
                    Flatten(guard, tests);
                    if (tests.Count != parts.Items.Count)
                        return false;

                    for (int i = 0; i < tests.Count; i++)
                    {
                        var variable = (Erlang.Pattern.Variable)parts.Items[i];
                        if (IsWildcard(variable) || inputs.Contains(variable.Name) || !TypeTest(tests[i], variable))
                            return false;
                    }

                    decompose = true;
                }
                else
                    return false;

                if (decision.Clauses.Count != 2)
                {
                    if (guards.Count == 0 || decision.Clauses is not [_,
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple
                            {
                                Items: [
                                Erlang.Pattern.Literal { Value: Atom same }, Erlang.Pattern.Variable bad]
                            }],
                            Body: Expr.Call
                            {
                                Arguments: [Expr.Tuple
                                {
                                    Items: [
                                var outer, Expr.Tuple { Items: [var inner, Expr.Variable value] }]
                                }]
                            } reject
                        }, _]
                        || !tag.Equals(same) || IsWildcard(bad) || inputs.Contains(bad.Name) || value.Name != bad.Name
                        || !TryFoldSourceConstant(outer, out var outerKey) || !TryFoldSourceConstant(inner, out var innerKey)
                        || !TryResolveOrdinaryCallTarget(reject, out _, allowControlTransfer: true))
                        return false;

                    invalid = (outerKey, innerKey, reject);
                }
            }

            int[] saved = arms.Select(a => a.Result.Input).Append(otherwise.Input).Where(id => id >= 0).Distinct().ToArray();
            if (saved.Length > 1)
                return false;

            int frame = saved.Length;
            int other = Label();
            EmitFrameAllocation(function.Arity, frame);
            if (frame > 0)
                SaveOutgoingX(saved[0], 0);

            EmitEntryCall(selector);
            var at = CallLocation(call, location);
            owner.Op(IsTuple, LabelTag, other);
            owner.EmitTypedRegister(0, AtomTypeBits | TupleTypeBits);
            owner.EmitTuplePart(0, 1, 0);
            if (arms.Count == 0)
            {
                int miss = invalid is null ? other : Label();
                if (decompose)
                    EmitTupleArityGuard(0, guards.Count, miss);

                for (int i = 0; i < guards.Count; i++)
                {
                    if (decompose)
                        owner.EmitTuplePart(0, i, 1);

                    EmitProjectionTest(guards[i], decompose ? 1 : 0, miss);
                }

                owner.EmitFrameReturn(frame);
                if (invalid is { } error)
                {
                    Mark(miss);
                    EmitOwnedRecordHeap(6, 1);
                    foreach (var key in new[] { error.Inner, error.Outer })
                    {
                        owner.EmitTupleHeader(XRegisterTag, 2);
                        owner.LiteralOperand(key);
                        owner.Operand(XRegisterTag, 0);
                    }

                    EmitProtectedProjectionTail(error.Transfer, frame, at);
                }
            }
            else if (arms.Count == 1)
            {
                if (arms[0].Result.Literal is Atom { Name: ErlangBooleanAtoms.True }
                    && otherwise.Literal is Atom { Name: ErlangBooleanAtoms.False })
                {
                    EmitGuardValueEquality(0, arms[0].Key, 0);
                    owner.EmitFrameReturn(frame);
                }
                else
                {
                    owner.Op(ExactEqualTest, LabelTag, other);
                    owner.Operand(XRegisterTag, 0);
                    owner.LiteralOperand(arms[0].Key);
                    Finish(arms[0].Result);
                }
            }
            else
            {
                var ordered = arms.OrderBy(a => a.Key, Comparer<Atom>.Create(CompareAtoms)).ToArray();
                int[] labels = ordered.Select(_ => Label()).ToArray();
                EmitAtomMatrixSelection(0, other, ordered.Select((item, i) => (item.Key, labels[i])));
                for (int i = labels.Length - 1; i >= 0; i--)
                {
                    Mark(labels[i]);
                    Finish(ordered[i].Result);
                }
            }

            Mark(other);
            Finish(otherwise);

            return true;

            static void Flatten(Expr guard, List<Expr> tests)
            {
                if (guard is Expr.Binary { Operator: ErlangOperators.AndAlso } both)
                {
                    Flatten(both.Left, tests);
                    Flatten(both.Right, tests);
                }
                else
                    tests.Add(guard);
            }

            bool TypeTest(Expr guard, Erlang.Pattern.Variable value)
            {
                if (guard is not Expr.Call test || !owner.ResolvesErlangBif(test) || !MatchesVariables(test.Arguments, value)
                    || TypeGuardOpcode(test) is not (IsInteger or IsAtom or IsList or IsTuple or IsBinary or IsFloat or IsNumber or IsMap))
                    return false;

                guards.Add(TypeGuardOpcode(test));

                return true;
            }

            PayloadReturn? ReadReturn(Expr result)
            {
                if (TryFoldSourceConstant(result, out var literal))
                    return new(literal);

                if (result is Expr.Call { Arguments: [var reason] } transfer && TryFoldSourceConstant(reason, out var constant)
                    && TryResolveOrdinaryCallTarget(transfer, out _, allowControlTransfer: true))
                    return new(constant, Transfer: transfer);

                bool singleton = result is Expr.List { Items.Count: 1, Tail: null };
                if (singleton)
                    result = ((Expr.List)result).Items[0];

                if (result is not Expr.Variable variable || variable.Name == VariableScopeNames.Wildcard)
                    return null;

                int index = Array.IndexOf(inputs, variable.Name);

                return index < 0 ? null : new(Input: index, Singleton: singleton);
            }

            void Finish(PayloadReturn branch)
            {
                if (branch.Literal is { } literal)
                    owner.EmitConstant(literal, 0);
                else if (branch.Singleton)
                {
                    EmitOwnedRecordHeap(ConsHeapWords, 0);
                    EmitWindowSingleton(YRegisterTag, 0, 0);
                }
                else
                    ReloadOutgoingY(0, 0);

                if (branch.Transfer is { } transfer)
                    EmitProtectedProjectionTail(transfer, frame, at);
                else
                    owner.EmitFrameReturn(frame);
            }

            bool OnlyOtherAtom(Expr.Call target, Atom expected)
            {
                var seen = new HashSet<(string Name, int Arity)>();

                return Visit(target);

                bool Visit(Expr output)
                {
                    switch (output)
                    {
                        case Expr.Call { Module: null, DynamicRemote: false } local
                            when localFunctions.TryGetValue((local.Function, local.Arguments.Count), out var callee):
                            return !owner.IsDeclaredNative((callee.Name, callee.Arity))
                                && (!seen.Add((callee.Name, callee.Arity)) || callee.Clauses.All(c => Visit(c.Body)));
                        case Expr.Sequence { Items.Count: > 0 } seq:
                            return Visit(seq.Items[^1]);
                        case Expr.Case choice:
                            return choice.Clauses.All(c => Visit(c.Body));
                        case Expr.If test:
                            return test.Clauses.All(c => Visit(c.Body));
                        case Expr.Tuple or Expr.Literal { Value: TupleTerm }:
                            return true;
                        default:
                            return output is Expr.Literal atom && expected.Equals(atom.Value);
                    }
                }
            }
        }
    }
}
