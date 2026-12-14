using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record VectorFormat(
            Atom Depth,
            Atom? Flag,
            Term? Required,
            Action Emit
        );

        private bool TryEmitMapVectorFormat(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || function.Clauses.Count is not (2 or 3)
                || ReadTaggedMapVector(function.Clauses[0]) is not { Variant: { } tag, Head: null, Source: null } first
                || ReadTaggedMapVector(function.Clauses[1]) is not { Variant: null, Head: null, Source: null } second
                || !SameVectorKeys(first, second) || ReadVectorFormat(function.Clauses[0], first, true) is not { } a
                || ReadVectorFormat(function.Clauses[1], second, false) is not { } b)
                return false;

            Expr.Call? fallback = null;
            if (function.Clauses.Count == 3)
            {
                if (function.Clauses[2] is not
                    {
                        Guard: null, Patterns: [
                        Erlang.Pattern.Variable value, Erlang.Pattern.Variable opts], Body: Expr.Call call
                    }
                    || !DistinctBindings(value, opts) || !MatchesVariables(call.Arguments, value, opts)
                    || !TryResolveOrdinaryCallTarget(call, out _))
                    return false;

                fallback = call;
            }

            int miss = fallback is null ? failure : Label();
            int retry = Label();
            bool known = HasClosedMapSource(function, 1) || ProvesVectorMap(function, 1, []);
            EmitVectorHead(first, miss);
            owner.EmitAtomTest(2, tag.Name, retry);
            EmitVectorCells(
                first,
                miss,
                retry,
                true
            );
            EmitOptions(
                a,
                4,
                first.Tags.Length + 4,
                retry
            );
            Mark(retry);
            EmitVectorCells(
                second,
                miss,
                miss,
                false
            );
            EmitOptions(
                b,
                3,
                second.Tags.Length + 3,
                miss
            );
            if (fallback is not null)
            {
                Mark(miss);
                EmitPreparedTail(fallback, location);
            }

            return true;

            void EmitOptions(
                VectorFormat plan,
                int depth,
                int extra,
                int reject
            )
            {
                if (!known)
                    EmitMapTypeTest(1, reject);

                if (plan.Flag is { } flag)
                {
                    EmitKnownMapFields(
                        XRegisterTag,
                        1,
                        reject,
                        (plan.Depth, XRegisterTag, depth),
                        (flag, XRegisterTag, extra)
                    );
                    owner.Op(ExactEqualTest, LabelTag, reject);
                    owner.Operand(XRegisterTag, extra);
                    owner.LiteralOperand(plan.Required!);
                }
                else
                    EmitKnownMapFields(
                        XRegisterTag,
                        1,
                        reject,
                        (plan.Depth, XRegisterTag, depth)
                    );

                plan.Emit();
            }
        }

        // Follow only unshadowed references bound before the invocation.
        // Failure of merge has no normal successor and cannot supply a
        // non-map to any later call.
        private bool ProvesVectorMap(FunctionDefinition function, int parameter, HashSet<(string, int, int)> path)
        {
            var signature = (function.Name, function.Arity, parameter);
            if (!path.Add(signature) || owner.IsDeclaredNative((function.Name, function.Arity)))
                return false;

            bool valid = HasOnlyLocalCalls(
                function,
                function.Arity,
                (caller, site) =>
            {
                if (site.Arguments[parameter] is not Expr.Variable argument)
                    return false;

                foreach (var clause in caller.Clauses)
                {
                    if (!HasUnshadowedInvocation(clause, site))
                        continue;

                    for (int i = 0; i < clause.Patterns.Count; i++)
                    {
                        if (clause.Patterns[i] is Erlang.Pattern.Variable param && param.Name == argument.Name)
                            return ProvesVectorMap(caller, i, path);

                        if (clause.Patterns[i] is AliasPattern alias && TryReadPatternAlias(alias, out var value, out var body)
                            && body is MapPattern && value.Name == argument.Name)
                            return true;
                    }

                    if (clause.Body is not Expr.Sequence sequence)
                        return false;

                    foreach (var item in sequence.Items)
                    {
                        if (LocalFunctionEntries.Walk(item).Any(node => ReferenceEquals(node, site)))
                            break;

                        if (item is Expr.Match { Pattern: Erlang.Pattern.Variable binding, Value: var source } && binding.Name == argument.Name)
                            return source is Expr.Map or Expr.Literal { Value: MapTerm }
                                or Expr.Call
                            {
                                DynamicRemote: false, Module: MapModuleNames.Module,
                                Function: MapModuleNames.Merge, Arguments.Count: 2
                            };
                    }
                }

                return false;
            }
            );
            path.Remove(signature);

            return valid;
        }

        private VectorFormat? ReadVectorFormat(Clause clause, TaggedMapVector vector, bool retained)
        {
            if (clause.Patterns[1] is not AliasPattern alias || !TryReadPatternAlias(alias, out var options, out var input)
                || input is not MapPattern map || map.Fields.Count is not (1 or 2)
                || map.Fields.Last() is not { Key: Expr.Literal { Value: Atom key }, Value: Erlang.Pattern.Variable depth }
                || clause.Body is not Expr.Sequence
                {
                    Items: [
                    Expr.Match { Pattern: Erlang.Pattern.Variable token, Value: Expr.Call make }, ..,
                    Expr.Match
                    {
                        Pattern: Erlang.Pattern.Variable arguments, Value: Expr.Case
                        {
                            Value: Expr.Variable tested, Clauses: [
                            { Guard: null, Patterns: [Erlang.Pattern.Literal sentinel], Body: Expr.List { Tail: null } brief },
                            { Guard: null, Patterns: [var any], Body: Expr.List { Tail: null } longForm }]
                        }
                    },
                    Expr.Tuple { Items: [var left, var right] }]
                } sequence
                || !MatchesVariables(make.Arguments, options) || !TryResolveOrdinaryCallTarget(make, out _)
                || tested.Name != depth.Name || !IsEffectWildcard(any))
                return null;

            Atom? flag = null;
            Term? required = null;
            if (map.Fields.Count == 2)
            {
                if (map.Fields[0] is not { Key: Expr.Literal { Value: Atom selector }, Value: Erlang.Pattern.Literal mode }
                    || selector.Equals(key))
                    return null;

                flag = selector;
                required = mode.Value;
            }

            var names = new HashSet<string>(StringComparer.Ordinal);
            if (!BindOnce(
                names,
                options,
                depth,
                token,
                arguments
            ) || !BindOnce(names, vector.Values)
                || vector.Alternative is { } ignored && !IsWildcard(ignored) && !BindOnce(names, ignored))
                return null;

            int length = vector.Values.Length;
            var middle = sequence.Items.Skip(1).SkipLast(2).ToArray();
            bool wrap = middle.Length == 2;
            int columns = wrap ? length - 1 : length;
            var values = vector.Values.Take(columns).ToArray();
            if (middle.Length is not (1 or 2) || !MatchesVariables(brief.Items, values)
                || !MatchesVariables(longForm.Items, values.SelectMany(field => new[] { field, depth }).ToArray()))
                return null;

            bool early = wrap && middle[0] is Expr.Match { Pattern: Erlang.Pattern.Tuple };
            // A deferred child retains the format in Y1 until the arguments are ready.
            if (wrap && !early && length == 2)
            {
                return null;
            }

            if (middle[early ? 1 : 0] is not Expr.Match { Pattern: Erlang.Pattern.Variable format, Value: var expression }
                || !BindOnce(names, format))
                return null;

            Func<BeamSourceLocation, BeamSourceLocation>? join;
            if (early)
            {
                if (expression is not Expr.Binary
                    {
                        Operator: ErlangOperators.Append, Left: var heading, Right: Expr.Binary
                        {
                            Operator: ErlangOperators.Append, Left: Expr.Variable middleTerm, Right: var ending
                        } append
                    }
                    || middleTerm.Name != token.Name || !TryFoldSourceConstant(heading, out var header)
                    || !TryFoldSourceConstant(ending, out var suffix))
                    return null;

                join = at =>
                {
                    EmitSurroundedResult(
                        header,
                        suffix,
                        append.SourceLine,
                        ref at
                    );

                    return at;
                };
            }
            else
            {
                join = ReadRepeatedTokenList(expression, token);
                if (join is null)
                    return null;
            }

            Expr.Call? child = null;
            Term? caption = null;
            int firstLine = 0;
            int secondLine = 0;
            if (!wrap)
            {
                if (left is not Expr.Variable text || text.Name != format.Name || right is not Expr.Variable tail || tail.Name != arguments.Name)
                    return null;
            }
            else
            {
                if (middle[early ? 0 : 1] is not Expr.Match
                    {
                        Pattern: Erlang.Pattern.Tuple
                        {
                            Items: [
                        Erlang.Pattern.Variable title, Erlang.Pattern.Variable parts]
                        }, Value: Expr.Call
                        {
                            Arguments: [Expr.Variable last, var label, ..]
                        } nested
                    }
                    || !BindOnce(names, title, parts) || !TryFoldSourceConstant(label, out caption) || last.Name != vector.Values[^1].Name
                    || !HasOrdinaryClosedTryTarget(nested) || !HasFixedTupleCallResult(nested, 2)
                    || (early ? nested.Arguments is not [_, _, Expr.Variable config] || config.Name != options.Name : nested.Arguments.Count != 2)
                    || left is not Expr.Binary { Operator: ErlangOperators.Append, Left: Expr.Variable a, Right: Expr.Variable b } header
                    || right is not Expr.Binary { Operator: ErlangOperators.Append, Left: Expr.Variable x, Right: Expr.Variable y } suffix
                    || a.Name != format.Name || b.Name != title.Name || x.Name != arguments.Name || y.Name != parts.Name)
                    return null;

                child = nested;
                firstLine = header.SourceLine;
                secondLine = suffix.SourceLine;
            }

            return new(
                key,
                flag,
                required,
                () =>
            {
                int frame = length + (early ? 2 : 1);
                EmitFrameAllocation(length + (retained ? 4 : 3), frame);
                SaveOutgoingX(retained ? 4 : 3, 0);
                for (int i = length - 1; i > 0; i--)
                    SaveOutgoingX(i + (retained ? 4 : 3), length - i);

                SaveOutgoingX(2, length);
                if (early)
                    SaveOutgoingX(1, frame - 1);

                owner.MoveToX0(XRegisterTag, 1);
                var at = EmitBranchCall(make, location);
                if (!early)
                    at = join(at);

                if (child is not null)
                {
                    EmitSavedRecordField(1, 1, 1);
                    if (early)
                        ReloadOutgoingY(frame - 1, 2);

                    SaveOutgoingX(0, early ? frame - 1 : 1);
                    owner.MoveToX0(XRegisterTag, 1);
                    owner.EmitConstant(caption!, 1);
                    if (early)
                        ClearDetailSlots(1);

                    at = EmitBranchCall(child, at);
                    if (early)
                    {
                        owner.Op(Swap, YRegisterTag, frame - 1);
                        owner.Operand(XRegisterTag, 0);
                        at = join(at);
                    }
                }

                for (int i = 1; i <= columns; i++)
                    EmitSavedRecordField(i + (wrap ? 1 : 0), 1, i);

                if (wrap && !early)
                    SaveOutgoingX(0, frame - 1);

                int alternate = Label();
                int merge = wrap ? Label() : 0;
                owner.Op(ExactEqualTest, LabelTag, alternate);
                owner.Operand(YRegisterTag, 0);
                owner.LiteralOperand(sentinel.Value);
                EmitFormatArguments(
                    columns,
                    frame,
                    wrap,
                    early,
                    false
                );
                if (wrap)
                    owner.Op(Jump, LabelTag, merge);

                Mark(alternate);
                EmitFormatArguments(
                    columns,
                    frame,
                    wrap,
                    early,
                    true
                );
                if (wrap)
                {
                    Mark(merge);
                    EmitSavedRecordField(frame - 1, 0, 1);
                    if (!early)
                        ReloadOutgoingY(1, 0);

                    EmitRangeTrim(frame - 2, 2);
                    owner.EmitArithmeticLine(firstLine, ref at);
                    EmitAppend();
                    EmitSavedRecordField(1, 1, 1);
                    SaveOutgoingX(0, 1);
                    ReloadOutgoingY(0, 0);
                    EmitRangeTrim(1, 1);
                    owner.EmitArithmeticLine(secondLine, ref at);
                    EmitAppend();
                    EmitOwnedRecordHeap(3, 1);
                    owner.EmitTagMatchTuple(0, (YRegisterTag, 0), (XRegisterTag, 0));
                    owner.EmitFrameReturn(1);
                }
            }
            );
        }

        // A single call produces a token used several times in a constructed
        // list. Its last use can write X0. Fold the terminal constant suffix
        // once, preserving the list nesting expected by the consumer.
        private Func<BeamSourceLocation, BeamSourceLocation>? ReadRepeatedTokenList(Expr expression, Erlang.Pattern.Variable token)
        {
            if (expression is not Expr.Call { Arguments: [Expr.List { Tail: null } pieces] } call
                || !TryResolveOrdinaryCallTarget(call, out _))
                return null;

            int first = -1;
            int last = -1;
            var parts = new List<Term?>();
            foreach (var item in pieces.Items)
            {
                if (item is Expr.Variable name && name.Name == token.Name)
                {
                    if (first < 0)
                        first = parts.Count;

                    last = parts.Count;
                    parts.Add(null);
                }
                else if (TryFoldSourceConstant(item, out var term))
                    parts.Add(term);
                else
                    return null;
            }

            if (first < 0 || last == first)
                return null;

            var tail = Term.List(parts.Skip(last + 1).Cast<Term>().ToArray());

            return at =>
            {
                EmitOwnedRecordHeap((last + 1) * ConsHeapWords, 1);
                for (int i = last; i >= 0; i--)
                {
                    owner.instructions.WriteByte(PutList);
                    if (parts[i] is { } term)
                        owner.LiteralOperand(term);
                    else
                        owner.Operand(XRegisterTag, 0);

                    if (i == last)
                        owner.LiteralOperand(tail);
                    else
                        owner.Operand(XRegisterTag, i < first ? 0 : 1);

                    owner.Operand(XRegisterTag, i <= first ? 0 : 1);
                }

                return EmitBranchCall(call, at);
            };
        }

        private void EmitFormatArguments(
            int count,
            int frame,
            bool nested,
            bool retained,
            bool extended
        )
        {
            int words = count * (extended ? 2 : 1) * ConsHeapWords + (nested ? 0 : 3);
            EmitOwnedRecordHeap(words, count + 1);
            int target = nested && !retained ? 0 : 1;
            int? tail = null;
            for (int register = 1; register <= count; register++)
            {
                if (extended)
                {
                    int dest = register == 1 && target != 0 ? count + 1 : target;
                    EmitBranchCons(() => owner.Operand(YRegisterTag, 0), tail, dest);
                    tail = dest;
                }

                int current = register;
                EmitBranchCons(() => owner.Operand(XRegisterTag, current), tail, target);
                tail = target;
            }

            if (nested)
                SaveOutgoingX(target, frame - 2);
            else
            {
                owner.EmitTagMatchTuple(0, (XRegisterTag, 0), (XRegisterTag, target));
                owner.EmitFrameReturn(frame);
            }
        }
    }
}
