using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private (Expr.Call First, Expr.Call Second, int Left, int Right, Term FillLeft, Term FillRight)? ReadPairedTupleChoices(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || function.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.Variable a, Pattern.Variable b], Body: Expr.Case
                    {
                        Value: Expr.Tuple
                        {
                            Items: [
                        Expr.Call { Arguments: [Expr.Variable left] } first,
                        Expr.Call { Arguments: [Expr.Variable right] } second]
                        },
                        Clauses: [
                        { Guard: null, Patterns: [AliasPattern both], Body: Expr.Variable unchanged },
                        var leftOnly,
                        var rightOnly,
                        {
                            Guard: null, Patterns: [Pattern.Tuple { Items: [Pattern.Variable x, Pattern.Variable y] }],
                            Body: Expr.Tuple
                            {
                                Items: [
                              Expr.Tuple { Items: [Expr.Variable vx, var defaultLeft] },
                              Expr.Tuple { Items: [Expr.Variable vy, var defaultRight] }]
                            }
                        }
                    ]
                    }
                }
            ] || !DistinctBindings(
                a,
                b,
                x,
                y
            ) || left.Name != a.Name || right.Name != b.Name
                || !TryResolveOrdinaryCallTarget(first, out _) || !TryResolveOrdinaryCallTarget(second, out _)
                || !TryReadPatternAlias(both, out var alias, out var pattern)
                || pattern is not Pattern.Tuple { Items: [Pattern.Tuple { Items.Count: 2 } p, Pattern.Tuple { Items.Count: 2 } q] }
                || unchanged.Name != alias.Name || !DistinctBindings(a, b, alias)
                || vx.Name != x.Name || vy.Name != y.Name || !TryFoldSourceConstant(defaultLeft, out var fillLeft)
                || !TryFoldSourceConstant(defaultRight, out var fillRight))
            {
                return null;
            }

            var bound = new HashSet<string> { a.Name, b.Name, alias.Name };
            foreach (var item in p.Items.Concat(q.Items))
            {
                if (item is not Erlang.Pattern.Any && (item is not Pattern.Variable field || !IsWildcard(field) && !bound.Add(field.Name)))
                {
                    return null;
                }
            }

            int leftField = SharedPairField(leftOnly, 0);
            int rightField = SharedPairField(rightOnly, 1);
            if (leftField < 0 || rightField < 0)
            {
                return null;
            }

            return (first, second, leftField, rightField, fillLeft, fillRight);

            int SharedPairField(Clause row, int side)
            {
                if (row is not
                    {
                        Guard: null, Patterns: [Pattern.Tuple { Items.Count: 2 } inputs],
                        Body: Expr.Tuple { Items.Count: 2 } outputs
                    }
                    || inputs.Items[side] is not Pattern.Tuple { Items: [Pattern.Variable key, Pattern.Variable value] }
                    || inputs.Items[1 - side] is not Pattern.Variable other || !DistinctBindings(
                        a,
                        b,
                        key,
                        value,
                        other
                    )
                    || outputs.Items[side] is not Expr.Tuple pair || !MatchesVariables(pair.Items, key, value)
                    || outputs.Items[1 - side] is not Expr.Tuple { Items: [Expr.Variable original, Expr.Variable shared] }
                    || original.Name != other.Name)
                {
                    return -1;
                }

                return shared.Name == key.Name ? 0 : shared.Name == value.Name ? 1 : -1;
            }

        }

        private bool TryEmitIdentifierPair(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || function.Clauses is not [
                { Patterns: [Pattern.Tuple first], Guard: { } guard, Body: Expr.Tuple { Items: [Expr.Variable key, Expr.Variable a] } },
                { Patterns: [Pattern.Tuple second], Guard: null, Body: Expr.Tuple { Items: [Expr.Variable otherwise, Expr.Variable b] } },
                {
                    Patterns: [Pattern.Variable input], Guard: Expr.GuardAlternatives { Items: [var pid, var port] },
                    Body: Expr.Tuple { Items: [Expr.Variable original, var node] }
                },
                { Patterns: [Pattern.Variable fallback], Guard: null, Body: Expr.Variable same }
            ] || first.Items.Count != second.Items.Count || !ReadFields(
                first,
                key,
                a,
                out int checkedField,
                out int shared
            )
                || !ReadFields(
                    second,
                    otherwise,
                    b,
                    out int alternate,
                    out int repeated
                )
                || shared != repeated || alternate == checkedField || checkedField >= shared
                || !IsDirectStateBif(guard, AutoImportNames.IsAtom, key.Name)
                || input.Name != original.Name || fallback.Name != same.Name || IsWildcard(input) || IsWildcard(fallback)
                || !IsDirectStateBif(pid, AutoImportNames.IsPid, input.Name)
                || !IsDirectStateBif(port, AutoImportNames.IsPort, input.Name)
                || !IsDirectStateBif(node, AutoImportNames.Node, input.Name))
            {
                return false;
            }

            int retry = Label();
            int identifier = Label();
            int testPort = Label();
            int matched = Label();
            int other = Label();
            EmitTupleShapeTest(
                XRegisterTag,
                0,
                first.Items.Count,
                identifier
            );
            owner.EmitTuplePart(0, checkedField, 1);
            owner.EmitTuplePart(0, shared, 2);
            owner.Op(IsAtom, LabelTag, retry);
            owner.Operand(XRegisterTag, 1);
            EmitOwnedRecordHeap(3, 3);
            ReturnPair(1, 2);
            Mark(retry);
            EmitOwnedRecordHeap(3, 3);
            owner.EmitTuplePart(0, alternate, 0);
            ReturnPair(0, 2);

            // Both incoming edges prove that node/1 cannot raise badarg.
            // The unmatched input retains its original identity in X0.
            Mark(identifier);
            owner.Op(IsPid, LabelTag, testPort);
            owner.Operand(XRegisterTag, 0);
            JumpTo(matched);
            Mark(testPort);
            owner.Op(IsPort, LabelTag, other);
            owner.Operand(XRegisterTag, 0);
            Mark(matched);
            EmitOwnedRecordHeap(3, 1);
            owner.Op(BifOne, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, AutoImportNames.Node, 1));
            owner.EmitTypedRegister(0, PidTypeBits | PortTypeBits);
            owner.Operand(XRegisterTag, 1);
            ReturnPair(0, 1);
            Mark(other);
            owner.instructions.WriteByte(Return);

            return true;

            void ReturnPair(int left, int right)
            {
                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.Operand(XRegisterTag, left);
                owner.Operand(XRegisterTag, right);
                owner.instructions.WriteByte(Return);
            }

            static bool ReadFields(
                Pattern.Tuple tuple,
                Expr.Variable name,
                Expr.Variable value,
                out int left,
                out int right
            )
            {
                left = right = -1;
                var bound = new HashSet<string>();
                for (int i = 0; i < tuple.Items.Count; i++)
                {
                    if (tuple.Items[i] is Erlang.Pattern.Any or Erlang.Pattern.Variable { Name: VariableScopeNames.Wildcard })
                    {
                        continue;
                    }
                    if (tuple.Items[i] is not Pattern.Variable field || !bound.Add(field.Name))
                    {
                        return false;
                    }

                    if (field.Name == name.Name)
                    {
                        left = i;
                    }
                    if (field.Name == value.Name)
                    {
                        right = i;
                    }
                }

                return left >= 0 && right >= 0 && left != right;
            }
        }

        private bool TryEmitPairedRecordLists(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || function.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.Variable input], Body: Expr.Sequence
                    {
                        Items: [
                    Expr.Match { Pattern: Pattern.Variable carrier, Value: Expr.Call { Arguments: [Expr.Variable original] } prepare },
                    Expr.Match
                        {
                            Pattern: Pattern.Tuple
                            {
                                Items: [
                        Pattern.Tuple { Items: [Pattern.Variable a, Pattern.Variable b] },
                        Pattern.Tuple { Items: [Pattern.Variable c, Pattern.Variable d] }]
                            },
                            Value: Expr.Call
                            {
                                Arguments: [
                            Expr.RecordAccess { Value: Expr.Variable first } left, Expr.RecordAccess { Value: Expr.Variable second } right]
                            } split
                        },
                    Expr.Tuple
                        {
                            Items: [Expr.Literal { Value: Atom tag }, Expr.RecordUpdate
                            {
                                Value: Expr.Variable root,
                                Fields: [
                                { Value: Expr.Call { Arguments: [var firstKey, Expr.List { Items: var xs, Tail: null }] } one } x,
                                { Value: Expr.Call { Arguments: [var secondKey, Expr.List { Items: var ys, Tail: null }] } two } y
                        ]
                            } update]
                        }
                ]
                    }
                }
            ] || !DistinctBindings(
                input,
                carrier,
                a,
                b,
                c,
                d
            ) || original.Name != input.Name || root.Name != carrier.Name
                || first.Name != carrier.Name || second.Name != carrier.Name || left.Index >= right.Index
                || left.Name != update.Name || right.Name != update.Name || left.Arity != update.Arity || right.Arity != update.Arity
                || x.Index >= y.Index || update.Arity >= RecordUpdateArityLimit
                || !MatchesVariables(xs, a, b) || !MatchesVariables(ys, c, d)
                || !TryFoldSourceConstant(firstKey, out var key) || !TryFoldSourceConstant(secondKey, out var other)
                || !TryResolveOrdinaryCallTarget(one, out _) || !TryResolveOrdinaryCallTarget(two, out _)
                || !HasOrdinaryClosedTryTarget(prepare) || !HasOrdinaryClosedTryTarget(split)
                || ReadPairedTupleChoices(localFunctions[(split.Function, 2)]) is null
                || !ProveRecordShape(
                    localFunctions[(prepare.Function, 1)],
                    -1,
                    update.Name,
                    update.Arity,
                    owner.exportedFunctions,
                    localFunctions,
                    owner.IsDeclaredNative,
                    owner.ResolvesErlangBif
                ))
            {
                return false;
            }

            EmitFrameAllocation(1, 2);
            EmitFrameInitialization(0, 2);
            var at = EmitBranchCall(prepare, location);
            owner.EmitTuplePart(0, left.Index, 1);
            owner.EmitTuplePart(0, right.Index, 2);
            SaveOutgoingX(0, 1);
            owner.MoveToX0(XRegisterTag, 1);
            owner.MoveRegister(
                XRegisterTag,
                2,
                XRegisterTag,
                1
            );
            at = EmitBranchCall(split, at);

            // Keep only the second pair across the first conversion.
            // Its last projection releases the slot for the first result.
            EmitOwnedRecordHeap(2 * ConsHeapWords, 1);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitTuplePart(1, 0, 2);
            owner.EmitTuplePart(1, 1, 1);
            owner.EmitTuplePart(
                0,
                1,
                0,
                XRegisterTag,
                YRegisterTag
            );
            EmitBranchCons(() => owner.Operand(XRegisterTag, 1), null, 0);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 2), 0, 1);
            owner.EmitConstant(key, 0);
            at = EmitBranchCall(one, at);
            EmitOwnedRecordHeap(2 * ConsHeapWords, 1);
            owner.EmitTuplePart(
                0,
                0,
                1,
                YRegisterTag
            );
            owner.EmitTuplePart(
                0,
                1,
                2,
                YRegisterTag
            );
            EmitBranchCons(() => owner.Operand(XRegisterTag, 2), null, 2);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 1), 2, 1);
            SaveOutgoingX(0, 0);
            owner.EmitConstant(other, 0);
            EmitBranchCall(two, at);

            EmitOwnedRecordHeap(update.Arity + 1 + 3, 1);
            EmitStackRecordUpdateTo(
                update.Arity,
                1,
                0,
                false,
                (x.Index, YRegisterTag, 0, 0),
                (y.Index, XRegisterTag, 0, 0)
            );
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(tag);
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(2);

            return true;
        }

        private bool TryEmitPairedTupleChoices(FunctionDefinition function)
        {
            if (ReadPairedTupleChoices(function) is not { } choices)
            {
                return false;
            }

            var (first, second, leftField, rightField, fillLeft, fillRight) = choices;
            // Evaluate both operands before testing either result. Keep
            // the matching operand intact on single and double hits.
            int leftHit = Label();
            int leftMiss = Label();
            int neither = Label();
            EmitFrameAllocation(2, 1);
            SaveOutgoingX(1, 0);
            var at = EmitBranchCall(first, location);
            owner.Op(Swap, YRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            EmitBranchCall(second, at);
            EmitTupleShapeTest(
                YRegisterTag,
                0,
                2,
                leftMiss
            );
            EmitTupleShapeTest(
                XRegisterTag,
                0,
                2,
                leftHit
            );
            EmitOwnedRecordHeap(3, 1);
            Finish(YRegisterTag, 0);

            Mark(leftHit);
            EmitOwnedRecordHeap(6, 1);
            owner.EmitTuplePart(
                0,
                leftField,
                1,
                YRegisterTag
            );
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            Finish(YRegisterTag, 0);

            Mark(leftMiss);
            EmitTupleShapeTest(
                XRegisterTag,
                0,
                2,
                neither
            );
            EmitOwnedRecordHeap(6, 1);
            owner.EmitTuplePart(0, rightField, 1);
            owner.EmitTupleHeader(XRegisterTag, 2, 1);
            owner.Operand(YRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            Finish(XRegisterTag, 1);

            Mark(neither);
            EmitOwnedRecordHeap(9, 1);
            owner.EmitTupleHeader(XRegisterTag, 2, 1);
            owner.Operand(YRegisterTag, 0);
            owner.LiteralOperand(fillLeft);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(fillRight);
            Finish(XRegisterTag, 1);

            return true;

            void Finish(int tag, int register)
            {
                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.Operand(tag, register);
                owner.Operand(XRegisterTag, 0);
                owner.EmitFrameReturn(1);
            }
        }

        private bool TryEmitForwardedRecordFields(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || function.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.Variable record, Pattern.Variable context], Body: Expr.Sequence
                    {
                        Items: [
                    Expr.Match
                        {
                            Pattern: Pattern.Tuple { Items: [Pattern.Variable a, Pattern.Variable b] },
                            Value: Expr.Call
                            {
                                Arguments: [
                            Expr.RecordAccess { Value: Expr.Variable first } left,
                            Expr.RecordAccess { Value: Expr.Variable second } right]
                            } select
                        },
                    Expr.Call { Arguments: var args } forward
                ]
                    }
                }
            ] || !DistinctBindings(
                record,
                context,
                a,
                b
            ) || !MatchesVariables(
                args,
                record,
                a,
                b,
                context
            )
                || record.Name != first.Name || record.Name != second.Name || left.Name != right.Name || left.Arity != right.Arity
                || !HasOrdinaryClosedTryTarget(select) || !HasFixedTupleCallResult(select, 2)
                || !TryResolveOrdinaryCallTarget(forward, out var target))
            {
                return false;
            }

            int bad = Label();
            owner.EmitRecordTest(
                bad,
                XRegisterTag,
                0,
                Term.A(left.Name),
                left.Arity
            );
            EmitFrameAllocation(2, 2);
            SaveOutgoingX(1, 0);
            SaveOutgoingX(0, 1);
            owner.EmitTuplePart(0, left.Index, 0);
            owner.EmitTuplePart(
                1,
                right.Index,
                1,
                YRegisterTag
            );
            var at = EmitBranchCall(select, location);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitTuplePart(0, 1, 2);
            ReloadOutgoingY(0, 3);
            ReloadOutgoingY(1, 0);
            EmitPreparedFrameTail(new EntryCall(
                forward,
                target,
                [],
                []
            ), at, 2);
            Mark(bad);
            owner.Op(BadRecord, XRegisterTag, 0);

            return true;
        }

        private sealed record CallbackFieldResult(
            Term Tag,
            Expr.Call? LabelCall,
            Term? Constant,
            RecordUpdateField LabelField,
            RecordUpdateField FirstField,
            RecordUpdateField SecondField,
            Expr.Apply First,
            Expr.Apply Second,
            bool UsePayloadFirst
        );

        private sealed record CallbackFieldRow(
            Atom Key,
            int Field,
            Expr.RecordAccess Read,
            Expr.Match Binding,
            Expr.Case Choice,
            Expr.Call Lookup,
            Expr.Call Compute,
            Atom Outer,
            int Width,
            Atom? Missing,
            CallbackFieldResult Hit,
            CallbackFieldResult Miss
        );

        private CallbackFieldRow? ReadCallbackFieldRow(Clause clause)
        {
            if (clause is not
                {
                    Guard: null, Patterns: [var shape, Pattern.Variable a, Pattern.Variable b, Pattern.Variable callback],
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match
                        {
                            Pattern: Pattern.Variable data,
                            Value: Expr.RecordAccess { Value: Expr.Variable source } read
                        },
                            Expr.Match { Value: Expr.Call first } binding,
                            Expr.Case { Value: Expr.Call second, Clauses: [var hit, var miss] } choice]
                    }
                }
                || ReadSelectedRecordAlias(shape, read.Name, read.Arity) is not
                { Item: Pattern.Literal { Value: Atom key } } record
                || record.State.Name != source.Name || read.Arity >= RecordUpdateArityLimit
                || hit is not { Guard: null, Patterns: [var accepted] }
                || miss is not { Guard: null, Patterns: [var rejected] }
                || !TryResolveOrdinaryCallTarget(first, out _) || !TryResolveOrdinaryCallTarget(second, out _))
            {
                return null;
            }

            // Either the nested tuple is a checked match before the case,
            // or the outer pair is common to both case arms.
            bool checkedMatch = binding.Pattern is Pattern.Tuple;
            var lookup = checkedMatch ? first : second;
            var compute = checkedMatch ? second : first;
            if (lookup.Arguments is not [Expr.Literal, Expr.Literal, Expr.Variable input] || input.Name != data.Name
                || !MatchesVariables(compute.Arguments, data)
                || (checkedMatch ? binding.Pattern : accepted) is not Pattern.Tuple
                {
                    Items: [Pattern.Literal { Value: Atom outer }, Pattern.Tuple { Items: [var ignored, AliasPattern alias] }]
                }
                || !IsEffectWildcard(ignored) || !TryReadPatternAlias(alias, out var payload, out var inner)
                || inner is not Pattern.Tuple tuple)
            {
                return null;
            }

            Atom? missing = null;
            Pattern.Variable current;
            var names = new List<Pattern.Variable> { record.State, a, b, callback, data, payload };
            if (checkedMatch)
            {
                if (accepted is not AliasPattern selected || !TryReadPatternAlias(selected, out current, out var test)
                    || test is not Pattern.Tuple checkedTuple || checkedTuple.Items.Count != tuple.Items.Count
                    || !CollectUnused(checkedTuple) || rejected is not Pattern.Literal { Value: Atom absent })
                {
                    return null;
                }

                missing = absent;
            }
            else
            {
                if (binding.Pattern is not Pattern.Variable bound || rejected is not Pattern.Tuple
                    {
                        Items: [Pattern.Literal { Value: Atom fallback }, Pattern.Tuple pair]
                    } || !outer.Equals(fallback) || pair.Items.Count != 2 || !pair.Items.All(IsEffectWildcard))
                {
                    return null;
                }

                current = bound;
            }

            names.Add(current);
            if (!CollectUnused(tuple) || !DistinctBindings(names.ToArray())
                || ReadResult(hit.Body, false) is not { } found || ReadResult(miss.Body, true) is not { } other)
            {
                return null;
            }

            return new(
                key,
                record.Field,
                read,
                binding,
                choice,
                lookup,
                compute,
                outer,
                tuple.Items.Count,
                missing,
                found,
                other
            );

            bool CollectUnused(Pattern.Tuple pattern)
            {
                foreach (var item in pattern.Items)
                {
                    if (!IsEffectWildcard(item))
                    {
                        if (item is not Pattern.Variable variable)
                        {
                            return false;
                        }

                        names.Add(variable);
                    }
                }

                return true;
            }

            CallbackFieldResult? ReadResult(Expr body, bool alternative)
            {
                if (body is not Expr.Tuple
                    {
                        Items: [Expr.Literal tag, Expr.RecordUpdate
                        {
                            Value: Expr.Variable target,
                            Fields: [var field, { Value: Expr.Apply { Function: Expr.Variable left } x } one,
                            { Value: Expr.Apply { Function: Expr.Variable right } y } two]
                        } update]
                    }
                    || target.Name != source.Name || update.Arity != read.Arity || update.Name != read.Name
                    || field.Index != record.Field || one.Index >= two.Index || two.Index >= field.Index
                    || left.Name != callback.Name || right.Name != callback.Name)
                {
                    return null;
                }

                bool useFirst = MatchesVariables(x.Arguments, payload, a);
                if (alternative)
                {
                    var repeated = checkedMatch ? payload : current;
                    if (!MatchesVariables(x.Arguments, repeated, a) || !MatchesVariables(y.Arguments, repeated, b))
                    {
                        return null;
                    }
                }
                else if (!useFirst && (checkedMatch || !MatchesVariables(x.Arguments, current, a))
                    || !MatchesVariables(y.Arguments, useFirst ? current : payload, b))
                {
                    return null;
                }

                if (alternative && checkedMatch)
                {
                    return field.Value is Expr.Literal literal
                        ? new(
                            tag.Value,
                            null,
                            literal.Value,
                            field,
                            one,
                            two,
                            x,
                            y,
                            useFirst
                        )
                        : null;
                }

                if (field.Value is not Expr.Call { Arguments: [Expr.Literal, Expr.Variable arg] } label
                    || arg.Name != current.Name || !TryResolveOrdinaryCallTarget(label, out _))
                {
                    return null;
                }

                return new(
                    tag.Value,
                    label,
                    null,
                    field,
                    one,
                    two,
                    x,
                    y,
                    useFirst
                );
            }
        }

        private bool TryEmitCallbackFieldSelection(FunctionDefinition function)
        {
            if (function.Arity != 4 || function.Clauses.Count < 4 || !CanEmitClosedTryTuple(function)
                || function.IsInlineFailure || function.Clauses[^1] is not { Guard: null, Body: Expr.Literal fallback } last
                || !HasUnconditionalParameters(last))
            {
                return false;
            }

            var rows = new List<CallbackFieldRow>();
            foreach (var clause in function.Clauses.SkipLast(1))
            {
                if (ReadCallbackFieldRow(clause) is not { } row
                    || rows.Any(other => other.Key.Equals(row.Key) || other.Field != row.Field
                        || other.Read.Name != row.Read.Name || other.Read.Arity != row.Read.Arity))
                {
                    return false;
                }

                rows.Add(row);
            }

            if (!HasDirectCallbackArity(function, 3, 2) || !ProvesForwardedRecord(function, 0, rows[0].Read))
            {
                return false;
            }

            rows.Sort((a, b) => TermOrder.Compare(a.Key, b.Key, exact: true));
            var blocks = rows.AsEnumerable().Reverse().Select(row => (Row: row, Entry: Label(), Other: Label())).ToArray();
            int reject = Label();
            var failures = new List<Action>();
            owner.EmitTuplePart(0, rows[0].Field, 4);
            EmitAtomMatrixSelection(4, reject, blocks.Reverse().Select(block => (block.Row.Key, block.Entry)));
            foreach (var (row, entry, other) in blocks)
            {
                Mark(entry);
                int invalid = Label();
                failures.Add(() =>
                {
                    Mark(invalid);
                    EmitCaseEnd(CaseSourceLocation(row.Choice));
                });

                int bad = invalid;
                if (row.Missing is not null)
                {
                    bad = Label();
                    failures.Add(() => EmitBinaryDetailBadMatch(bad, row.Binding, row.Lookup));
                }

                EmitFrameAllocation(4, 6);
                EmitFrameInitialization(0, 1);
                for (int x = 3; x >= 0; x--)
                {
                    SaveOutgoingX(x, 5 - x);
                }

                owner.EmitTuplePart(
                    0,
                    row.Read.Index,
                    1,
                    outputTag: YRegisterTag
                );
                var at = location;
                if (row.Missing is null)
                {
                    ReloadOutgoingY(1, 0);
                    at = EmitBranchCall(row.Compute, at);
                    ReloadOutgoingY(1, 2);
                    SaveOutgoingX(0, 1);
                }

                owner.EmitConstant(((Expr.Literal)row.Lookup.Arguments[1]).Value, 1);
                if (row.Missing is not null)
                {
                    ReloadOutgoingY(1, 2);
                }
                owner.EmitConstant(((Expr.Literal)row.Lookup.Arguments[0]).Value, 0);
                at = EmitBranchCall(row.Lookup, at);

                // Keep the whole selector in X0 until the last failing edge.
                EmitDetailRecordTest(
                    0,
                    2,
                    row.Outer,
                    bad
                );
                owner.EmitTuplePart(0, 1, 1);
                owner.EmitTupleCheck(1, 2, bad);
                owner.EmitTuplePart(
                    1,
                    1,
                    0,
                    outputTag: YRegisterTag
                );
                EmitTupleShapeTest(
                    YRegisterTag,
                    0,
                    row.Width,
                    row.Missing is null ? other : bad
                );
                if (row.Missing is not null)
                {
                    ReloadOutgoingY(1, 0);
                    owner.EmitSlotKills([1]);
                    at = EmitBranchCall(row.Compute, at);
                    SaveOutgoingX(0, 1);
                    owner.Op(IsTuple, LabelTag, other);
                    owner.Operand(XRegisterTag, 0);
                    owner.Op(TestArity, LabelTag, invalid);
                    owner.Operand(XRegisterTag, 0);
                    owner.Operand(BeamWire.UnsignedTag, row.Width);
                }

                EmitCallbackFieldResult(
                    row,
                    row.Hit,
                    at,
                    false
                );
                Mark(other);
                if (row.Missing is not null)
                {
                    owner.EmitAtomTest(0, row.Missing.Name, invalid);
                }

                EmitCallbackFieldResult(
                    row,
                    row.Miss,
                    at,
                    true
                );
            }

            Mark(reject);
            owner.EmitConstant(fallback.Value, 0);
            owner.instructions.WriteByte(Return);
            foreach (var emit in failures)
            {
                emit();
            }

            return true;
        }

        private void EmitCallbackFieldResult(
            CallbackFieldRow row,
            CallbackFieldResult result,
            BeamSourceLocation at,
            bool alternative
        )
        {
            // The first callback releases its context slot for the label.
            // The second releases its slot for the first callback result.
            int retained;
            if (result.LabelCall is { } label)
            {
                if (row.Missing is null)
                {
                    ReloadOutgoingY(1, 1);
                }
                else
                {
                    owner.MoveRegister(
                        XRegisterTag,
                        0,
                        XRegisterTag,
                        1
                    );
                }

                int trimmed = alternative ? 1 : 0;
                if (alternative)
                {
                    EmitRangeTrim(1, 5);
                }

                owner.EmitConstant(((Expr.Literal)label.Arguments[0]).Value, 0);
                at = EmitBranchCall(label, at);
                PrepareCallback(result.UsePayloadFirst ? 0 : 1 - trimmed, 4 - trimmed, 2 - trimmed);
                if (!alternative)
                {
                    if (!result.UsePayloadFirst)
                    {
                        owner.MoveRegister(
                            YRegisterTag,
                            0,
                            YRegisterTag,
                            1
                        );
                    }

                    EmitRangeTrim(1, 5);
                }

                EmitKnownCallback(result.First, at);
                PrepareCallback(0, 2, 1);
                EmitRangeTrim(2, 3);
                retained = 3;
            }
            else
            {
                ReloadOutgoingY(2, 2);
                ReloadOutgoingY(4, 1);
                owner.EmitSlotKills([1, 4]);
                ReloadOutgoingY(0, 0);
                EmitKnownCallback(result.First, at);
                ReloadOutgoingY(0, 2);
                SaveOutgoingX(0, 4);
                ReloadOutgoingY(3, 1);
                owner.MoveRegister(
                    XRegisterTag,
                    2,
                    XRegisterTag,
                    0
                );
                ReloadOutgoingY(2, 2);
                EmitRangeTrim(4, 2);
                retained = 2;
            }

            EmitKnownCallback(result.Second, owner.lastEmittedLine);
            EmitOwnedRecordHeap(row.Read.Arity + 1 + 3, 1);
            EmitStackUpdateHeader(
                row.Read.Arity,
                retained - 1,
                0,
                false,
                3
            );
            owner.Operand(BeamWire.UnsignedTag, result.FirstField.Index + 1);
            owner.Operand(YRegisterTag, 0);
            owner.Operand(BeamWire.UnsignedTag, result.SecondField.Index + 1);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(BeamWire.UnsignedTag, result.LabelField.Index + 1);
            if (result.Constant is { } literal)
            {
                owner.LiteralOperand(literal);
            }
            else
            {
                owner.Operand(YRegisterTag, 1);
            }

            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(result.Tag);
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(retained);

            void PrepareCallback(int argument, int context, int callback)
            {
                ReloadOutgoingY(argument, 2);
                ReloadOutgoingY(context, 1);
                SaveOutgoingX(0, context);
                owner.MoveRegister(
                    XRegisterTag,
                    2,
                    XRegisterTag,
                    0
                );
                ReloadOutgoingY(callback, 2);
            }
        }

        private sealed record NestedPayload(Atom Outer, Atom Inner, Erlang.Pattern Value);

        private static NestedPayload? ReadNestedPayload(Clause clause)
        {
            if (clause is not
                {
                    Guard: null, Patterns: [Pattern.Tuple
                    {
                        Items: [
                    Pattern.Literal { Value: Atom outer }, Pattern.Tuple
                        {
                            Items: [
                        Pattern.Literal { Value: Atom inner }, var value]
                        }]
                    }]
                })
            {
                return null;
            }

            return new(outer, inner, value);
        }

        private void EmitNestedPayload(NestedPayload payload, int alternative, int invalid)
        {
            // The atom arm accepts only non-tuples. A failed inner tag
            // must report the original selector, so leave X0 untouched.
            owner.Op(IsTuple, LabelTag, alternative);
            owner.Operand(XRegisterTag, 0);
            EmitDetailRecordTest(
                0,
                2,
                payload.Outer,
                invalid,
                TupleTypeBits
            );
            owner.EmitTuplePart(0, 1, 1);
            owner.EmitRecordTest(
                invalid,
                XRegisterTag,
                1,
                payload.Inner,
                2
            );
        }

        private bool TryEmitNestedPayloadChoice(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || function.Clauses is not [
                {
                    Guard: null, Patterns: [var shape],
                    Body: Expr.Case
                    {
                        Value: Expr.Call { Arguments: [var key, var index, Expr.Variable values] } call,
                        Clauses: [var hit, .., var miss]
                    } choice
                }]
                || ReadNestedPayload(hit) is not { } payload
                || miss is not { Guard: null, Patterns: [Pattern.Literal { Value: Atom absent }] }
                || !TryFoldSourceConstant(key, out var selector) || !TryFoldSourceConstant(index, out var position)
                || !TryResolveOrdinaryCallTarget(call, out _))
            {
                return false;
            }

            if (choice.Clauses.Count == 2 && ReadEventRecord(shape) is { Alias: { } original, Fields.Count: 2 } record
                && record.Count < RecordUpdateArityLimit && record.Fields.TryGetValue(values.Name, out int source)
                && payload.Value is Pattern.Variable selected && !IsWildcard(selected) && selected.Name != original.Name
                && !record.Fields.ContainsKey(selected.Name) && miss.Body is Expr.Variable same && same.Name == original.Name
                && hit.Body is Expr.RecordUpdate
                {
                    Value: Expr.Variable target, Fields: [
                    { Value: Expr.Call { Arguments: [Expr.Variable prior, Expr.Variable value] } combine } field]
                } update
                && target.Name == original.Name && update.Name == record.Tag.Name && update.Arity == record.Count
                && record.Fields.TryGetValue(prior.Name, out int saved) && saved != source && value.Name == selected.Name
                && TryResolveOrdinaryCallTarget(combine, out _))
            {
                int failure = owner.nextLabel - 2;
                int no = Label();
                int invalid = Label();
                owner.EmitRecordTest(
                    failure,
                    XRegisterTag,
                    0,
                    record.Tag,
                    record.Count
                );
                EmitFrameAllocation(1, 1);
                SaveOutgoingX(0, 0);
                owner.EmitTuplePart(0, source, 2);
                owner.EmitConstant(position, 1);
                owner.EmitConstant(selector, 0);
                var at = EmitBranchCall(call, location);
                EmitNestedPayload(payload, no, invalid);
                owner.EmitTuplePart(1, 1, 1);
                owner.EmitTuplePart(
                    0,
                    saved,
                    0,
                    YRegisterTag
                );
                EmitBranchCall(combine, at);
                EmitOwnedRecordHeap(record.Count + 1, 1);
                int type = HasFixedTupleCallResult(combine, 2) ? TupleTypeBits : 0;
                EmitStackRecordUpdateTo(
                    record.Count,
                    0,
                    0,
                    true,
                    (field.Index, XRegisterTag, 0, type)
                );
                owner.EmitFrameReturn(1);
                Mark(no);
                owner.EmitAtomTest(0, absent.Name, invalid);
                ReloadOutgoingY(0, 0);
                owner.EmitFrameReturn(1);
                Mark(invalid);
                EmitCaseEnd(CaseSourceLocation(choice));

                return true;
            }

            if (shape is not Pattern.Variable input || values.Name != input.Name || IsWildcard(input)
                || choice.Clauses is not [_, var special, var rest, _]
                || ReadNestedPayload(special) is not { Value: Pattern.Literal { Value: Atom sentinel } } literal
                || ReadNestedPayload(rest) is not { Value: Pattern.Variable other } fallback
                || !literal.Outer.Equals(payload.Outer) || !literal.Inner.Equals(payload.Inner)
                || !fallback.Outer.Equals(payload.Outer) || !fallback.Inner.Equals(payload.Inner)
                || other.Name == input.Name || payload.Value is not Pattern.Tuple tuple
                || hit.Body is not Expr.Tuple result || result.Items.Count != tuple.Items.Count
                || tuple.Items.Count < 2 || tuple.Items.Count >= FirstReservedXRegister
                || !TryFoldSourceConstant(special.Body, out var exact) || !TryFoldSourceConstant(rest.Body, out var missing)
                || !TryFoldSourceConstant(miss.Body, out var empty) || missing is not Atom || !missing.Equals(empty))
            {
                return false;
            }

            if (ReadTupleReplacement(tuple, result, input) is not { } replacement)
            {
                return false;
            }

            var (selectedIndex, edit) = replacement;
            int atom = Label();
            int noTuple = Label();
            int otherValue = Label();
            int rejected = Label();
            EmitFrameAllocation(1, 1);
            EmitFrameInitialization(0, 1);
            owner.EmitConstant(position, 1);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                2
            );
            owner.EmitConstant(selector, 0);
            var previous = EmitBranchCall(call, location);
            EmitNestedPayload(payload, noTuple, rejected);
            owner.EmitTuplePart(
                1,
                1,
                0,
                XRegisterTag,
                YRegisterTag
            );
            owner.Op(IsTuple, LabelTag, atom);
            owner.Operand(YRegisterTag, 0);
            owner.Op(TestArity, LabelTag, otherValue);
            owner.Operand(YRegisterTag, 0);
            owner.Operand(BeamWire.UnsignedTag, tuple.Items.Count);
            owner.EmitTuplePart(
                0,
                selectedIndex,
                0,
                YRegisterTag
            );
            EmitReplacedTuple(
                tuple,
                selectedIndex,
                edit,
                previous
            );

            Mark(atom);
            owner.Op(ExactEqualTest, LabelTag, otherValue);
            owner.Operand(YRegisterTag, 0);
            owner.LiteralOperand(sentinel);
            owner.EmitConstant(exact, 0);
            owner.EmitFrameReturn(1);
            Mark(noTuple);
            owner.EmitAtomTest(0, absent.Name, rejected);
            Mark(otherValue);
            owner.EmitConstant(missing, 0);
            owner.EmitFrameReturn(1);
            Mark(rejected);
            EmitCaseEnd(CaseSourceLocation(choice));

            return true;
        }

        private (int Index, Expr.Call Edit)? ReadTupleReplacement(Pattern.Tuple tuple, Expr.Tuple updated, Pattern.Variable input)
        {
            int selected = -1;
            Expr.Call? edit = null;
            var bound = new HashSet<string> { input.Name };
            for (int i = 0; i < tuple.Items.Count; i++)
            {
                if (tuple.Items[i] is not Pattern.Variable field || !BindOnce(bound, field))
                {
                    return null;
                }

                if (updated.Items[i] is Expr.Variable value && value.Name == field.Name)
                {
                    continue;
                }

                if (edit is not null || updated.Items[i] is not Expr.Call { Arguments: [Expr.Variable argument] } call
                    || argument.Name != field.Name || !TryResolveOrdinaryCallTarget(call, out _))
                {
                    return null;
                }

                edit = call;
                selected = i;
            }

            if (edit is null)
            {
                return null;
            }

            return (selected, edit);
        }

        private void EmitReplacedTuple(
            Pattern.Tuple tuple,
            int selected,
            Expr.Call edit,
            BeamSourceLocation at
        )
        {
            EmitBranchCall(edit, at);
            EmitOwnedRecordHeap(tuple.Items.Count + 1, 1);
            int next = 1;
            for (int i = 0; i < tuple.Items.Count; i++)
            {
                if (i != selected)
                {
                    owner.EmitTuplePart(
                        0,
                        i,
                        next++,
                        YRegisterTag
                    );
                }
            }

            owner.EmitTupleHeader(XRegisterTag, tuple.Items.Count);
            next = 1;
            for (int i = 0; i < tuple.Items.Count; i++)
            {
                owner.Operand(XRegisterTag, i == selected ? 0 : next++);
            }
            owner.EmitFrameReturn(1);
        }

        private bool TryEmitProjectedTupleReplacement(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || function.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.Variable input], Body: Expr.Case
                    {
                        Value: Expr.Call { Arguments: [Expr.Variable source] } read,
                        Clauses: [
                        { Guard: null, Patterns: [Pattern.Tuple tuple], Body: Expr.Tuple updated },
                        { Guard: null, Patterns: [Pattern.Variable other], Body: Expr.Variable same }
                    ]
                    }
                }
            ] || !DistinctBindings(input, other) || source.Name != input.Name || same.Name != other.Name
                || !TryResolveOrdinaryCallTarget(read, out _) || tuple.Items.Count != updated.Items.Count
                || tuple.Items.Count < 2 || tuple.Items.Count >= FirstReservedXRegister)
            {
                return false;
            }

            if (ReadTupleReplacement(tuple, updated, input) is not { } replacement)
            {
                return false;
            }

            var (selected, edit) = replacement;
            // Keep the whole selector across the update. The other edge
            // returns the original X0, even when the value is not a tuple.
            int unchanged = Label();
            EmitFrameAllocation(1, 1);
            EmitFrameInitialization(0, 1);
            var at = EmitBranchCall(read, location);
            SaveOutgoingX(0, 0);
            EmitTupleShapeTest(
                XRegisterTag,
                0,
                tuple.Items.Count,
                unchanged
            );
            owner.EmitTuplePart(0, selected, 0);
            EmitReplacedTuple(
                tuple,
                selected,
                edit,
                at
            );
            Mark(unchanged);
            owner.EmitFrameReturn(1);

            return true;
        }

        private bool TryEmitPairedProjectionCalls(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || owner.IsDeclaredNative((function.Name, function.Arity))
                || function.Clauses is not [
                {
                    Guard: null, Patterns: [], Body: Expr.Sequence
                    {
                        Items: [
                    Expr.Match { Pattern: Erlang.Pattern.Variable source, Value: Expr.Call { Arguments.Count: 0 } load },
                    Expr.Match { Pattern: Erlang.Pattern.Variable saved, Value: var first },
                    Expr.Match { Pattern: Erlang.Pattern.Variable next, Value: var second }, ..,
                    Expr.Match { Pattern: Erlang.Pattern.Variable binding, Value: Expr.Fun { SelfName: null } closure },
                    Expr.Match { Pattern: Erlang.Pattern.Variable mapped, Value: Expr.Call { Module: null, DynamicRemote: false } convert },
                    Expr.Call { Arguments: [var constant, Expr.Tuple { Items: [var left, var right] }] } send,
                    var result]
                    } body
                }]
                || !DistinctBindings(
                    source,
                    saved,
                    next,
                    binding,
                    mapped
                )
                || !TryResolveOrdinaryCallTarget(load, out _) || !TryResolveOrdinaryCallTarget(send, out _)
                || !(owner.layoutProbeSource ?? owner).filteredTupleClosureTargets.ContainsKey((convert.Function, convert.Arguments.Count))
                || !TryFoldSourceConstant(constant, out var identifier) || !TryFoldSourceConstant(result, out var terminal)
                || ReadProjectionChain(first, source.Name) is not { } preserve
                || ReadProjectionChain(second, source.Name) is not { } stream
                || ReadProjectionChain(left, saved.Name) is not { } projectLeft
                || ReadProjectionChain(right, mapped.Name) is not { } projectRight)
                return false;

            var names = new HashSet<string>(StringComparer.Ordinal) { source.Name, saved.Name, next.Name, binding.Name, mapped.Name };
            var chains = new List<EntryCall[]> { stream };
            var incoming = next;
            foreach (var step in body.Items.Skip(3).SkipLast(4))
            {
                if (step is not Expr.Match { Pattern: Erlang.Pattern.Variable output, Value: var rhs }
                    || IsWildcard(output) || !names.Add(output.Name) || ReadProjectionChain(rhs, incoming.Name) is not { } calls)
                    return false;

                incoming = output;
                chains.Add(calls);
            }

            if (!MatchesVariables(convert.Arguments, incoming, binding)
                || ClosureCaptures.Capture(closure, names.ToDictionary(name => name, _ => (Term)Nil.Value, StringComparer.Ordinal)).Count != 0)
                return false;

            // A single stack root holds the unused input, then each left
            // projection. The closure is built only after the stream succeeds.
            EmitFrameAllocation(0, 1);
            EmitFrameInitialization(0, 1);
            var at = EmitBranchCall(load, location);
            SaveOutgoingX(0, 0);
            at = EmitProjectionChain(preserve, at);
            Exchange();
            foreach (var chain in chains)
                at = EmitProjectionChain(chain, at);

            owner.EmitClosureAllocation(0, 1, 1);
            EmitOrderedCapture(closure, 1);
            at = EmitBranchCall(convert, at);
            Exchange();
            at = EmitProjectionChain(projectLeft, at);
            Exchange();
            at = EmitProjectionChain(projectRight, at);
            EmitOwnedRecordHeap(3, 1);
            owner.EmitTagMatchTuple(1, (YRegisterTag, 0), (XRegisterTag, 0));
            EmitRangeTrim(1, 0);
            owner.EmitConstant(identifier, 0);
            EmitBranchCall(send, at);
            owner.EmitConstant(terminal, 0);
            owner.EmitFrameReturn(0);

            return true;

            void Exchange()
            {
                owner.Op(Swap, YRegisterTag, 0);
                owner.Operand(XRegisterTag, 0);
            }
        }
    }
}
