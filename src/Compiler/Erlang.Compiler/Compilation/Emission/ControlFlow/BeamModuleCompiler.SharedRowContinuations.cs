using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitProjectedListRows(FunctionDefinition function, int failure)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null
                || function.IsInlineFailure || owner.IsDeclaredNative((function.Name, function.Arity)))
                return false;

            return function.Arity switch
            {
                2 => TryEmitSharedRowContinuation(function, failure),
                4 => TryEmitLookupRowContinuation(function, failure),
                _ => false
            };
        }

        private sealed record ListRowContinuation(
            Expr.Call Format,
            Term Template,
            Term[] Constants,
            Expr.Call Next
        );

        private ListRowContinuation? ReadListRowContinuation(
            Expr body,
            Erlang.Pattern.Variable[] values,
            Erlang.Pattern.Variable rest,
            Erlang.Pattern.Variable state
        )
        {
            if (body is not Expr.List
                {
                    Items: [Expr.Call { Arguments: [var template, Expr.List { Tail: null } input] } format, ..],
                    Tail: Expr.Call { Module: null } next
                } list || !MatchesVariables(input.Items, values) || !MatchesVariables(next.Arguments, rest, state)
                || !TryFoldSourceConstant(template, out var prefix) || !TryResolveOrdinaryCallTarget(format, out _)
                || !TryResolveOrdinaryCallTarget(next, out var target) || target is not null)
                return null;

            var constants = new List<Term>();
            foreach (var item in list.Items.Skip(1))
            {
                if (!TryFoldSourceConstant(item, out var value))
                    return null;

                constants.Add(value);
            }

            return new(
                format,
                prefix,
                constants.ToArray(),
                next
            );
        }

        private void EmitListRowContinuation(ListRowContinuation row, int slots)
        {
            Call(null, row.Next.Function, 2);
            EmitOwnedRecordHeap(ConsHeapWords * (1 + row.Constants.Length), 1);
            for (int i = row.Constants.Length - 1; i >= 0; i--)
            {
                owner.instructions.WriteByte(PutList);
                owner.LiteralOperand(row.Constants[i]);
                owner.Operand(XRegisterTag, 0);
                owner.Operand(XRegisterTag, 0);
            }

            EmitFormatCons(
                YRegisterTag,
                0,
                XRegisterTag,
                0,
                0
            );
            owner.EmitFrameReturn(slots);
        }

        private bool TryEmitSharedRowContinuation(FunctionDefinition function, int failure)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [
                    Erlang.Pattern.List { Items: [var pattern], Tail: Erlang.Pattern.Variable rest },
                    Erlang.Pattern.Variable state]
                } first, _, ..,
                {
                    Guard: null, Patterns: [
                    Erlang.Pattern.List { Items: [Erlang.Pattern.Variable item], Tail: Erlang.Pattern.Variable tail },
                    Erlang.Pattern.Variable acc]
                } fallback,
                { Guard: null, Patterns: [var nil, Erlang.Pattern.Variable], Body: var result }]
                || ReadClosedListPattern(nil) is not Nil || !TryFoldSourceConstant(result, out var empty) || empty is not Nil
                || !DistinctBindings(item, tail, acc) || !DistinctBindings(rest, state)
                || ReadEventRecord(pattern) is not { Alias: null, Fields.Count: 1 } row
                || row.Fields.ContainsKey(rest.Name) || row.Fields.ContainsKey(state.Name)
                || ReadListRowContinuation(
                    first.Body,
                    [new(row.Fields.Single().Key)],
                    rest,
                    state
                ) is not { } tagged
                || ReadListRowContinuation(
                    fallback.Body,
                    [item],
                    tail,
                    acc
                ) is not { } generic
                || tagged.Next.Function != function.Name || generic.Next.Function != function.Name)
                return false;

            var shared = new SortedDictionary<int, Atom[]>();
            Expr.Call? effect = null;
            int selected = -1;
            foreach (var arm in function.Clauses.Skip(1).SkipLast(2))
            {
                if (arm.Patterns is not [Erlang.Pattern.List { Items: [AliasPattern alias], Tail: Erlang.Pattern.Variable suffix },
                        Erlang.Pattern.Variable context] || !TryReadPatternAlias(alias, out var whole, out var shape)
                    || shape is not Erlang.Pattern.Tuple { Items: [var key, _, ..] } tuple || tuple.Items.Count <= row.Count
                    || !DistinctBindings(whole, suffix, context)
                    || !IndependentVariables(
                        tuple.Items.Skip(1),
                        whole,
                        suffix,
                        context
                    )
                    || arm.Body is not Expr.Call { Arguments: [Expr.Variable field, _, _, _] } call
                    || !MatchesVariables(
                        call.Arguments,
                        new Erlang.Pattern.Variable(field.Name),
                        whole,
                        suffix,
                        context
                    )
                    || !TryResolveOrdinaryCallTarget(call, out var target) || target is not null
                    || effect is not null && effect.Function != call.Function)
                    return false;

                int index = Enumerable.Range(1, tuple.Items.Count - 1).SingleOrDefault(i =>
                    tuple.Items[i] is Erlang.Pattern.Variable v && !IsWildcard(v) && v.Name == field.Name);
                if (index == 0 || selected >= 0 && selected != index)
                    return false;

                Atom[] tags;
                if (key is Erlang.Pattern.Literal { Value: Atom keyAtom } && arm.Guard is null)
                    tags = [keyAtom];
                else if (key is Erlang.Pattern.Variable variable && !IsWildcard(variable)
                    && IndependentVariables(
                        tuple.Items,
                        whole,
                        suffix,
                        context
                    )
                    && arm.Guard is Expr.GuardAlternatives { Items.Count: > 1 } alternatives)
                {
                    var keys = new HashSet<Atom>();
                    foreach (var test in alternatives.Items)
                    {
                        if (test is not Expr.Binary
                            {
                                Operator: ErlangOperators.ExactEqual, Left: Expr.Variable left,
                                Right: Expr.Literal { Value: Atom atom }
                            } || left.Name != variable.Name || !keys.Add(atom))
                            return false;
                    }

                    tags = keys.ToArray();
                }
                else
                    return false;

                if (!shared.TryAdd(tuple.Items.Count, tags))
                    return false;

                effect = call;
                selected = index;
            }

            if (effect is null || shared.Count < 2)
                return false;

            var choices = shared.Reverse().Select(kv => (Width: kv.Key, Tags: kv.Value, Target: Label())).ToArray();
            int common = Label();
            int projected = Label();
            int other = Label();
            int end = Label();
            EmitProjectList(
                0,
                2,
                0,
                end
            );
            owner.EmitTupleArityDispatch(other, [(row.Count, projected), .. choices.Reverse().Select(c => (c.Width, c.Target))], register: 2);
            foreach (var choice in choices)
            {
                Mark(choice.Target);
                owner.EmitTuplePart(2, 0, 3);
                if (choice.Tags is [var key])
                {
                    owner.EmitAtomTest(3, key.Name, other);
                    if (choice.Target != choices[^1].Target)
                        owner.Op(Jump, LabelTag, common);
                }
                else
                    EmitLiteralBranches(3, other, choice.Tags.Select(tag => ((Term)tag, common)).ToArray());
            }

            Mark(common);
            owner.EmitTuplePart(2, selected, 3);
            SwapInputs(1, 3);
            SwapInputs(2, 1);
            SwapInputs(0, 2);
            EmitPreparedTail(effect, location);

            Mark(projected);
            owner.EmitTuplePart(2, 0, 3);
            owner.EmitAtomTest(3, row.Tag.Name, other);
            EmitArm(tagged, row.Fields.Single().Value);
            Mark(other);
            EmitArm(generic, null);
            Mark(end);
            EmitProjectionTest(IsNil, 0, failure);
            owner.instructions.WriteByte(BeamEmissionFormat.Return);

            return true;

            void SwapInputs(int x, int y)
            {
                owner.Op(Swap, XRegisterTag, x);
                owner.Operand(XRegisterTag, y);
            }

            void EmitArm(ListRowContinuation branch, int? field)
            {
                EmitFrameAllocation(3, 2, ConsHeapWords);
                SaveOutgoingX(0, 0);
                SaveOutgoingX(1, 1);
                if (field is { } index)
                    owner.EmitTuplePart(2, index, 0);

                EmitFormatCons(
                    XRegisterTag,
                    field is null ? 2 : 0,
                    null,
                    0,
                    1
                );
                owner.EmitConstant(branch.Template, 0);
                EmitBranchCall(branch.Format, location);
                ReloadOutgoingY(0, 2);
                ReloadOutgoingY(1, 1);
                SaveOutgoingX(0, 1);
                EmitRangeTrim(1, 1);
                owner.MoveRegister(
                    XRegisterTag,
                    2,
                    XRegisterTag,
                    0
                );
                EmitListRowContinuation(branch, 1);
            }
        }

        private bool TryEmitLookupRowContinuation(FunctionDefinition function, int failure)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [var pattern, Erlang.Pattern.Variable row, Erlang.Pattern.Variable rest,
                    Erlang.Pattern.Variable state],
                    Body: Expr.Sequence
                    {
                        Items: [Expr.Match
                        {
                            Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable a, Erlang.Pattern.Variable b] },
                            Value: Expr.Call
                            {
                                DynamicRemote: false, Function: AutoImportNames.MapGet,
                                Arguments: [Expr.Variable key, Expr.Variable map]
                            } lookup
                        }, var body]
                    }
                }]
                || ReadEventRecord(pattern) is not { Alias: null, Fields.Count: 1 } record
                || !record.Fields.TryGetValue(key.Name, out int index) || map.Name != state.Name
                || !DistinctBindings(
                    new Erlang.Pattern.Variable(key.Name),
                    row,
                    rest,
                    state,
                    a,
                    b
                )
                || !owner.ResolvesErlangBif(lookup) || ReadListRowContinuation(
                    body,
                    [row, a, b],
                    rest,
                    state
                ) is not { } continuation)
                return false;

            bool typed = owner.HasMapEntryFact((function.Name, function.Arity), 3) || HasIncomingFoldMap(function, 3);
            int bad = Label();
            EmitDetailRecordTest(
                0,
                record.Count,
                record.Tag,
                failure
            );
            owner.EmitTuplePart(0, index, 0);
            owner.EmitCallLine(lookup, location);
            owner.Op(BifTwo, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, lookup.Function, 2));
            owner.Operand(XRegisterTag, 0);
            if (typed)
                owner.EmitTypedRegister(3, MapTypeBits);
            else
                owner.Operand(XRegisterTag, 3);

            owner.Operand(XRegisterTag, 0);
            EmitTupleArityGuard(0, 2, bad);
            EmitFrameAllocation(4, 2, 3 * ConsHeapWords);
            SaveOutgoingX(3, 0);
            SaveOutgoingX(2, 1);
            owner.EmitTuplePart(0, 0, 2);
            owner.EmitTuplePart(0, 1, 0);
            EmitFormatCons(
                XRegisterTag,
                0,
                null,
                0,
                0
            );
            EmitFormatCons(
                XRegisterTag,
                2,
                XRegisterTag,
                0,
                0
            );
            EmitFormatCons(
                XRegisterTag,
                1,
                XRegisterTag,
                0,
                1
            );
            owner.EmitConstant(continuation.Template, 0);
            EmitBranchCall(continuation.Format, CallLocation(lookup, location));
            owner.Op(Swap, YRegisterTag, 1);
            owner.Operand(XRegisterTag, 0);
            ReloadOutgoingY(0, 1);
            EmitRangeTrim(1, 1);
            EmitListRowContinuation(continuation, 1);
            Mark(bad);
            owner.EmitLine(CallLocation(lookup, location));
            owner.Op(BadMatch, XRegisterTag, 0);

            return true;
        }

        // The final argument is forwarded through mutually recursive local
        // rows. Every edge must forward an unchanged parameter, or originate
        // from a fold whose seed and every successful callback result are maps.
        private bool HasIncomingFoldMap(FunctionDefinition entry, int argument)
        {
            var visited = new HashSet<(string Name, int Arity, int Parameter)>();
            var pending = new Queue<(FunctionDefinition Function, int Parameter)>();
            pending.Enqueue((entry, argument));
            bool seeded = false;
            while (pending.TryDequeue(out var node))
            {
                var (function, parameter) = node;
                if (!visited.Add((function.Name, function.Arity, parameter)))
                    continue;

                if (owner.IsDeclaredNative((function.Name, function.Arity))
                    || !HasOnlyLocalCalls(
                        function,
                        function.Arity,
                        (caller, site) =>
                    {
                        if (site.Arguments[parameter] is not Expr.Variable input || input.Name == VariableScopeNames.Wildcard)
                            return false;

                        foreach (var row in caller.Clauses)
                        {
                            // A match before the final cons does not rebind a parameter.
                            // Follow the recursive call in the tail of the last expression.
                            var result = row.Body is Expr.Sequence steps ? steps.Items[^1] : row.Body;
                            if (ReferenceEquals(result, site) || result is Expr.List list && ReferenceEquals(list.Tail, site))
                            {
                                for (int i = 0; i < row.Patterns.Count; i++)
                                {
                                    if (row.Patterns[i] is Erlang.Pattern.Variable v && v.Name == input.Name)
                                    {
                                        pending.Enqueue((caller, i));

                                        return true;
                                    }
                                }
                            }

                            if (row.Body is not Expr.Sequence
                                {
                                    Items: [.., Expr.Match
                                    {
                                        Pattern: Erlang.Pattern.Variable bound, Value: Expr.Call
                                        {
                                            Function: ListModuleNames.FoldLeft or ListModuleNames.FoldRight,
                                            Arguments: [Expr.Fun { SelfName: null, Clauses: [{ Body: Expr.Map }] }, Expr.Map or Expr.Literal { Value: MapTerm }, _]
                                        } fold
                                    }, Expr.Call { Arguments: [Expr.Fun { SelfName: null, Clauses: [var callback] }, _] }]
                                } || bound.Name != input.Name || !TryResolveOrdinaryCallTarget(fold, out var module)
                                || module != ListModuleNames.Module || callback.Patterns.SelectMany(Semantics.Variables).Contains(input.Name)
                                || callback.Body is not Expr.Sequence
                                {
                                    Items: [_, Expr.Call { Arguments: [_, Expr.Call nested] }]
                                } || !ReferenceEquals(nested, site))
                                continue;

                            seeded = true;

                            return true;
                        }

                        return false;
                    }
                    ))
                    return false;
            }

            return seeded;
        }
    }
}
