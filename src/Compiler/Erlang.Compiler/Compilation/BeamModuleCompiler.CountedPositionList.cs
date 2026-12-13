using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitTaggedRewriteGroups(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null
                || owner.IsDeclaredNative((function.Name, function.Arity)))
            {
                return false;
            }

            return function.Arity switch
            {
                1 => TryEmitReportedTuplePipeline(function) || TryEmitTupleRewriteGroups(function) || TryEmitPrefixRewriteGroups(function),
                2 => TryEmitRememberedHeads(function),
                _ => function.Arity > 2 && TryEmitListComparisonTuples(function)
            };
        }

        private bool TryEmitReportedTuplePipeline(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Tuple input],
                    Body: Expr.Try
                    {
                        After: null, Clauses: [], Body: Expr.Sequence { Items: [Expr.Match { }, .., Expr.Tuple output] } pipeline,
                        Catches: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple
                            {
                                Items: [
                            Erlang.Pattern.Variable kind, Erlang.Pattern.Variable reason, Erlang.Pattern.Variable trace
                        ]
                            }],
                            Body: Expr.Sequence
                            {
                                Items: [
                            Expr.Call { Arguments: [var message, Expr.List { Tail: null } details] } log,
                            Expr.Call
                                {
                                    Module: ErlangModuleNames.Module, Function: ErlangRaiseBifNames.Raise, DynamicRemote: false,
                                    Arguments: [Expr.Variable cls, Expr.Variable why, Expr.Variable stack]
                                }
                        ]
                            }
                        }]
                    }
                }] || !HasTupleTag(input, out var tag) || input.Items.Count < 5 || input.Items.Count >= FirstReservedXRegister
                || output.Items.Count != input.Items.Count || output.Items[0] is not Expr.Literal { Value: Atom resultTag }
                || !tag.Equals(resultTag) || output.Items[^1] is not Expr.Variable result
                || !AttributeLiteral.TryNormalizeConstant(message, out var constant) || !TryResolveOrdinaryCallTarget(log, out var module)
                || cls.Name != kind.Name || why.Name != reason.Name || stack.Name != trace.Name)
            {
                return false;
            }

            var fields = input.Items.Skip(1).OfType<Erlang.Pattern.Variable>().ToArray();
            if (fields.Length != input.Items.Count - 1 || !DistinctBindings([kind, reason, trace, .. fields])
                || !output.Items.Skip(1).SkipLast(1).SequenceEqual(fields.SkipLast(1).Select(field => (Expr)new Expr.Variable(field.Name)))
                || details.Items.Count != fields.Length - 2 || !details.Items.SequenceEqual(output.Items.Skip(1).Take(details.Items.Count)))
            {
                return false;
            }

            var names = fields.Select(item => item.Name).ToHashSet(StringComparer.Ordinal);
            var calls = new List<EntryCall>();
            string source = fields[^1].Name;
            foreach (var item in pipeline.Items.SkipLast(1))
            {
                if (item is not Expr.Match { Pattern: Erlang.Pattern.Variable variable, Value: Expr.Call call }
                    || !BindOnce(names, variable) || ReadEntryCall(call, [source]) is not { } plan)
                {
                    return false;
                }
                calls.Add(plan);
                source = variable.Name;
            }
            if (source != result.Name)
            {
                return false;
            }

            int fail = owner.nextLabel - 2;
            int handler = Label();
            int token = fields.Length;
            int size = token + 1;
            owner.EmitRecordTest(
                fail,
                XRegisterTag,
                0,
                tag,
                size
            );
            EmitGeneralFrame(1, size - 1, size);
            for (int field = 1; field < token; field++)
            {
                EmitRangeProjection(0, field, token - field);
            }
            owner.Op(TryEnter, YRegisterTag, token);
            owner.Operand(LabelTag, handler);
            owner.EmitTuplePart(0, token, 0);
            var at = location;
            foreach (var call in calls)
            {
                EmitEntryCall(call, at);
                at = CallLocation(call.Call, at);
            }
            owner.Op(TryEnd, YRegisterTag, token);
            EmitOwnedRecordHeap(size + 1, 1);
            owner.EmitTupleHeader(XRegisterTag, size);
            owner.LiteralOperand(tag);
            for (int slot = token - 1; slot > 0; slot--)
            {
                owner.Operand(YRegisterTag, slot);
            }
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(size);

            Mark(handler);
            owner.Op(TryCase, YRegisterTag, token);
            EmitOwnedRecordHeap(details.Items.Count * ConsHeapWords, 3);
            owner.MoveRegister(
                XRegisterTag,
                0,
                YRegisterTag,
                0
            );
            owner.MoveRegister(
                XRegisterTag,
                1,
                YRegisterTag,
                1
            );
            owner.MoveRegister(
                XRegisterTag,
                2,
                YRegisterTag,
                token
            );
            for (int slot = 2; slot < token; slot++)
            {
                EmitBranchCons(() => owner.Operand(YRegisterTag, slot), slot == 2 ? null : 0, slot + 1 == token ? 1 : 0);
            }
            EmitFrameInitialization(2, token);
            owner.EmitConstant(constant, 0);
            EmitEntryCall(new EntryCall(
                log,
                module,
                [],
                []
            ));
            owner.EmitOrderedTailMoves([], [], [(0, 0), (1, 1), (2, token)]);
            owner.instructions.WriteByte(RawRaise);
            owner.EmitFrameReturn(size);

            return true;
        }

        private bool TryEmitListComparisonTuples(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [.., AliasPattern alias],
                    Body: Expr.Case
                    {
                        Value: Expr.Binary
                        {
                            Operator: ErlangOperators.ExactEqual,
                            Left: Expr.Call { Arguments: [Expr.List { Tail: null } left] } first,
                            Right: Expr.Call { Arguments: [Expr.List { Tail: null } right] } second
                        },
                        Clauses: [
                        { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }] } yes,
                        { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.False } }] } no
                        ]
                    }
                } matched,
                { Guard: null, Patterns: [.., Erlang.Pattern.Variable original] } other
            ] || !TryReadPatternAlias(alias, out var all, out var shape)
                || shape is not Erlang.Pattern.List { Items: [Erlang.Pattern.Tuple tuple], Tail: Erlang.Pattern.Variable rest }
                || !HasTupleTag(tuple, out var tag) || !TryResolveOrdinaryCallTarget(first, out var firstModule)
                || !TryResolveOrdinaryCallTarget(second, out var secondModule) || firstModule != ListModuleNames.Module
                || secondModule != firstModule || first.Function != ListModuleNames.Sort || second.Function != first.Function
                || left.Items.Count < 2 || right.Items.Count != tuple.Items.Count - 1 || left.Items.Count != right.Items.Count
                || function.Arity + tuple.Items.Count >= FirstReservedXRegister)
            {
                return false;
            }

            var args = matched.Patterns.SkipLast(1).OfType<Erlang.Pattern.Variable>().ToArray();
            var defaults = other.Patterns.OfType<Erlang.Pattern.Variable>().ToArray();
            var fields = tuple.Items.Skip(1).OfType<Erlang.Pattern.Variable>().ToArray();
            int saved = function.Arity - 1;
            if (args.Length != saved || defaults.Length != function.Arity || !DistinctBindings(defaults)
                || fields.Length != right.Items.Count || !DistinctBindings([.. args, all, rest, .. fields])
                || !right.Items.SequenceEqual(fields.Select(field => (Expr)new Expr.Variable(field.Name)))
                || left.Items.Any(item => item is not Expr.Variable v || !args.Any(arg => arg.Name == v.Name))
                || Read(yes, args, rest) is not { } take || Read(no, args, all) is not { } keep
                || Read(other, defaults[..^1], original) is not { } fallback)
            {
                return false;
            }

            int different = Label();
            int unmatched = Label();
            int head = function.Arity;
            int tail = head + 1;
            int heap = fields.Length * ConsHeapWords;
            owner.EmitNonemptyList(saved, unmatched);
            owner.EmitListParts(
                saved,
                XRegisterTag,
                head,
                XRegisterTag,
                tail
            );
            owner.EmitRecordTest(
                unmatched,
                XRegisterTag,
                head,
                tag,
                tuple.Items.Count
            );
            EmitFrameAllocation(tail + 1, saved + 3, heap);
            owner.MoveRegister(
                XRegisterTag,
                head,
                YRegisterTag,
                0
            );
            owner.MoveRegister(
                XRegisterTag,
                tail,
                YRegisterTag,
                1
            );
            SaveInputs(2, saved);
            var operands = left.Items.Cast<Expr.Variable>().Select(v => Array.FindIndex(args, a => a.Name == v.Name)).ToArray();
            for (int i = operands.Length - 1; i >= 0; i--)
            {
                int source = operands[i];
                int register = source == 0 && i + 1 < operands.Length ? saved + 2 : source;
                int sourceTag = register != source ? YRegisterTag : XRegisterTag;
                EmitBranchCons(() => owner.Operand(sourceTag, register), i + 1 == operands.Length ? null : 0, 0);
            }
            EmitEntryCall(new EntryCall(
                first,
                firstModule,
                [],
                []
            ));
            EmitOwnedRecordHeap(heap, 1);
            for (int i = 1; i <= fields.Length; i++)
            {
                EmitSavedRecordField(0, i, i);
            }
            for (int i = fields.Length; i >= 1; i--)
            {
                EmitBranchCons(() => owner.Operand(XRegisterTag, i), i == fields.Length ? null : i + 1, i);
            }
            owner.MoveRegister(
                XRegisterTag,
                0,
                YRegisterTag,
                0
            );
            owner.MoveToX0(XRegisterTag, 1);
            EmitEntryCall(new EntryCall(
                second,
                secondModule,
                [],
                []
            ), CallLocation(first, location));
            owner.Op(ExactEqualTest, LabelTag, different);
            owner.EmitTypedRegister(0, ConsTypeBits, registerTag: YRegisterTag);
            owner.EmitTypedRegister(0, ConsTypeBits);
            take(1);
            Mark(different);
            keep(2);
            Mark(unmatched);
            EmitFrameAllocation(function.Arity, saved);
            SaveInputs(0, saved - 1);
            fallback(-1);

            return true;

            void SaveInputs(int slot, int register)
            {
                for (int x = register; x >= 0; x--)
                {
                    owner.MoveRegister(
                        XRegisterTag,
                        x,
                        YRegisterTag,
                        slot++
                    );
                }
            }

            Action<int>? Read(Clause branch, Erlang.Pattern.Variable[] parameters, Erlang.Pattern.Variable list)
            {
                if (branch.Body is not Expr.List
                    {
                        Items: [Expr.Tuple { Items: [Expr.Literal key, ..] } result],
                        Tail: Expr.Call { Arguments: [Expr.Variable actual] } call
                    } || actual.Name != list.Name || ReadEntryCall(call, [list.Name]) is not { } plan
                    || result.Items.Skip(1).Any(value => value is not Expr.Variable variable
                        || !parameters.Any(parameter => parameter.Name == variable.Name)))
                {
                    return null;
                }
                var slots = result.Items.Skip(1).Cast<Expr.Variable>()
                    .Select(field => saved - 1 - Array.FindIndex(parameters, item => item.Name == field.Name)).ToArray();

                return source =>
                {
                    owner.MoveToX0(source < 0 ? XRegisterTag : YRegisterTag, source < 0 ? saved : source);
                    if (source >= 0)
                    {
                        EmitRangeTrim(3, saved);
                    }
                    EmitEntryCall(plan);
                    EmitOwnedRecordHeap(result.Items.Count + 1 + ConsHeapWords, 1);
                    owner.EmitTupleHeader(XRegisterTag, result.Items.Count, 1);
                    owner.LiteralOperand(key.Value);
                    foreach (int slot in slots)
                    {
                        owner.Operand(YRegisterTag, slot);
                    }
                    EmitBranchCons(() => owner.Operand(XRegisterTag, 1), 0, 0);
                    owner.EmitFrameReturn(saved);
                };
            }
        }


        private sealed class RewriteLabels(int first)
        {
            internal int Next { get; private set; } = first;

            internal int Reserve() => Next++;

            internal int Failure { get; set; }
        }

        private sealed record RewriteRow(Clause Clause, Erlang.Pattern.Tuple Tuple, Atom Tag);

        private bool EmitRewriteWidths(
            List<RewriteRow> rows,
            int tuple,
            Func<RewriteLabels, RewriteRow[], Action?> lower,
            Action fallback,
            bool proper = false,
            Action? complete = null
        )
        {
            var labels = new RewriteLabels(owner.nextLabel);
            var table = new List<(int Width, int Target, Action Emit)>();
            foreach (var group in rows.GroupBy(row => row.Tuple.Items.Count).OrderByDescending(group => group.Key))
            {
                int target = labels.Reserve();
                if (group.Key < 2 || group.Key + 4 >= FirstReservedXRegister || lower(labels, group.ToArray()) is not { } emit)
                {
                    return false;
                }
                table.Add((group.Key, target, emit));
            }
            if (table.Count < 2)
            {
                return false;
            }

            labels.Failure = labels.Reserve();
            int empty = tuple == 0 ? -1 : labels.Reserve();
            int info = owner.nextLabel - 2;
            owner.nextLabel = labels.Next;
            if (tuple != 0)
            {
                owner.EmitNonemptyList(0, empty);
                owner.EmitListParts(
                    0,
                    XRegisterTag,
                    tuple,
                    XRegisterTag,
                    0
                );
            }
            owner.EmitTupleArityDispatch(labels.Failure, table.AsEnumerable().Reverse().Select(r => (r.Width, r.Target)).ToArray(), tuple);
            foreach (var arm in table)
            {
                Mark(arm.Target);
                arm.Emit();
            }
            Mark(labels.Failure);
            fallback();
            if (tuple != 0)
            {
                Mark(empty);
                if (!proper)
                {
                    owner.EmitNilTest(XRegisterTag, 0, info);
                }
                complete?.Invoke();
                owner.instructions.WriteByte(Return);
            }

            return true;
        }

        private Action? ReadRewriteKeys<T>(
            RewriteLabels labels,
            int input,
            IEnumerable<IGrouping<Atom, T>> alternatives,
            Func<T[], Action?> lower
        )
        {
            var groups = alternatives.OrderByDescending(group => group.Key, AtomDispatchOrder).ToArray();
            var arms = new List<(Atom Key, int Target, Action Emit)>();
            foreach (var group in groups)
            {
                int target = groups.Length == 1 ? -1 : labels.Reserve();
                if (lower(group.ToArray()) is not { } emit)
                {
                    return null;
                }
                arms.Add((group.Key, target, emit));
            }

            return () =>
            {
                if (arms.Count == 1)
                {
                    owner.EmitAtomTest(input, arms[0].Key.Name, labels.Failure);
                    arms[0].Emit();

                    return;
                }
                EmitAtomMatrixSelection(input, labels.Failure, arms.AsEnumerable().Reverse().Select(arm => (arm.Key, arm.Target)));
                foreach (var arm in arms)
                {
                    Mark(arm.Target);
                    arm.Emit();
                }
            };
        }

        private void CheckRewriteLiteral(int input, Term value, int failure)
        {
            owner.Op(ExactEqualTest, LabelTag, failure);
            owner.Operand(XRegisterTag, input);
            owner.LiteralOperand(value);
        }

        private bool TryEmitTupleRewriteGroups(FunctionDefinition function)
        {
            if (function.Clauses.Count < 3 || function.Clauses[^1] is not
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable any], Body: Expr.Variable returned
                } || any.Name != returned.Name || IsWildcard(any))
            {
                return false;
            }

            var rows = new List<RewriteRow>();
            foreach (var clause in function.Clauses.SkipLast(1))
            {
                if (clause is not { Guard: null, Patterns: [Erlang.Pattern.Tuple tuple], Body: Expr.Tuple }
                    || !HasTupleTag(tuple, out var tag))
                {
                    return false;
                }
                rows.Add(new(clause, tuple, tag));
            }
            var effective = rows.Where(row => !Identity(row.Tuple, row.Clause.Body)
                || rows.Count(other => other.Tag.Equals(row.Tag) && other.Tuple.Items.Count == row.Tuple.Items.Count) != 1).ToList();

            return EmitRewriteWidths(
                effective,
                0,
                ReadWidth,
                () => owner.instructions.WriteByte(Return)
            );

            static bool Identity(Pattern pattern, Expr body) => (pattern, body) switch
            {
                (Erlang.Pattern.Tuple tuple, Expr.Tuple result) => tuple.Items.Count == result.Items.Count
                    && tuple.Items.Zip(result.Items).All(pair => Identity(pair.First, pair.Second)),
                (Erlang.Pattern.Variable variable, Expr.Variable value) => !IsWildcard(variable) && variable.Name == value.Name,
                (Erlang.Pattern.Literal a, Expr.Literal b) => a.Value.Equals(b.Value),
                _ => false
            };

            Action? ReadWidth(RewriteLabels labels, RewriteRow[] arms)
            {
                var input = arms[0].Tuple;
                int last = input.Items.Count - 1;
                if (arms.Any(row => !row.Tag.Equals(arms[0].Tag)))
                {
                    return null;
                }

                Action? body;
                if (arms.Length == 1)
                {
                    var fields = Enumerable.Range(1, last).Select(i => (input.Items[i], i == last ? 0 : i)).ToArray();
                    var reads = Enumerable.Range(1, last).Select(i => (0, i, i == last ? 0 : i)).ToArray();
                    body = ReadMatrixTupleResult(new(
                        [],
                        input,
                        input,
                        arms[0].Clause.Body
                    ), fields, reads);
                }
                else
                {
                    int key = Enumerable.Range(1, last).FirstOrDefault(i => arms.All(row => row.Tuple.Items[i] is Erlang.Pattern.Literal { Value: Atom }));
                    if (key == 0)
                    {
                        return null;
                    }

                    body = ReadRewriteKeys(
                        labels,
                        key,
                        arms.GroupBy(row => (Atom)((Erlang.Pattern.Literal)row.Tuple.Items[key]).Value),
                        group => group.Length == 1 ? ReadArm(group[0], key) : null
                    );
                }
                if (body is null)
                {
                    return null;
                }

                return () =>
                {
                    owner.EmitTuplePart(0, 0, 1);
                    owner.EmitAtomTest(1, arms[0].Tag.Name, labels.Failure);
                    if (arms.Length > 1)
                    {
                        for (int field = 1; field <= last; field++)
                        {
                            owner.EmitTuplePart(0, field, field);
                        }
                    }
                    body();
                };

                Action? ReadArm(RewriteRow row, int key)
                {
                    var fields = Enumerable.Range(1, last).Where(i => i != key).Select(i => (row.Tuple.Items[i], i)).ToArray();
                    if (row.Tuple.Items[last] is not Erlang.Pattern.List { Items: [Erlang.Pattern.Variable head, ..] } list)
                    {
                        return ReadMatrixTupleResult(new(
                            [],
                            input,
                            input,
                            row.Clause.Body
                        ), fields);
                    }

                    string[] inputs = Enumerable.Repeat(string.Empty, last + 1).ToArray();
                    var names = new HashSet<string>(StringComparer.Ordinal);
                    foreach (var (field, index) in fields.SkipLast(1))
                    {
                        if (field is not Erlang.Pattern.Variable variable || !BindOnce(names, variable))
                        {
                            return null;
                        }
                        inputs[index] = variable.Name;
                    }
                    if (!BindOnce(names, head))
                    {
                        return null;
                    }

                    var result = (Expr.Tuple)row.Clause.Body;
                    bool open = list.Tail is Erlang.Pattern.Variable;
                    int destination = open ? key : 0;
                    inputs[open ? 0 : key] = head.Name;
                    if (list.Tail is Erlang.Pattern.Variable tail)
                    {
                        if (list.Items.Count != 1 || !BindOnce(names, tail))
                        {
                            return null;
                        }
                        inputs[key] = tail.Name;
                    }
                    else if (list.Tail is not null || list.Items.Skip(1).Any(item => item is not Erlang.Pattern.Literal))
                    {
                        return null;
                    }

                    const string temporary = "$listWrapper";
                    var nested = result.Items.Where(item => item is Expr.Tuple or Expr.List).ToArray();
                    if (nested is not [var wrapper] || names.Contains(temporary)
                        || ReadEntryConstructedArgument(wrapper, destination, inputs) is not { } wrapped
                        || result.Items.OfType<Expr.Variable>().Any(v => v.Name == inputs[destination]))
                    {
                        return null;
                    }
                    inputs[destination] = temporary;
                    var outer = new Expr.Tuple(result.Items.Select(item => ReferenceEquals(item, wrapper)
                        ? new Expr.Variable(temporary) : item).ToArray());
                    if (ReadEntryConstructedArgument(outer, 0, inputs) is not { } output)
                    {
                        return null;
                    }

                    return () =>
                    {
                        owner.EmitNonemptyList(last, labels.Failure);
                        if (!open)
                        {
                            owner.EmitListParts(
                                last,
                                XRegisterTag,
                                key,
                                XRegisterTag,
                                last
                            );
                            CheckRewriteLiteral(last, Term.List(list.Items.Skip(1).Cast<Erlang.Pattern.Literal>().Select(p => p.Value).ToArray()), labels.Failure);
                        }
                        EmitOwnedRecordHeap(output.HeapWords + wrapped.HeapWords, open ? last + 1 : last);
                        if (open)
                        {
                            owner.EmitListParts(
                                last,
                                XRegisterTag,
                                0,
                                XRegisterTag,
                                key
                            );
                        }
                        EmitEntryConstruction(wrapped);
                        EmitEntryConstruction(output);
                        owner.instructions.WriteByte(Return);
                    };
                }
            }
        }

        private void ReturnCons(Action head, int size)
        {
            EmitBranchCons(head, 0, 0);
            owner.EmitFrameReturn(size);
        }

        private void ReturnSavedHead()
        {
            EmitOwnedRecordHeap(ConsHeapWords, 1);
            ReturnCons(() => owner.Operand(YRegisterTag, 0), 1);
        }

        private bool TryEmitRememberedHeads(FunctionDefinition function)
        {
            if (function.Clauses.Count < 4 || function.Clauses[^1] is not
                {
                    Guard: null, Patterns: [Erlang.Pattern.List { Items: [], Tail: null } or Erlang.Pattern.Literal { Value: Nil }, Erlang.Pattern.Variable { }]
                } empty || !IsNilExpression(empty.Body) || function.Clauses[^2] is not
                {
                    Guard: null, Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Variable current], Tail: Erlang.Pattern.Variable rest }, Erlang.Pattern.Variable state]
                } other || !DistinctBindings(current, rest, state)
                || ReadKeep(
                    other.Body,
                    current,
                    rest,
                    state,
                    1
                ) is not { } fallback)
            {
                return false;
            }

            var rows = new List<RewriteRow>();
            foreach (var clause in function.Clauses.SkipLast(2))
            {
                if (clause is not
                    {
                        Guard: null, Patterns: [
                    Erlang.Pattern.List { Items: [AliasPattern alias], Tail: Erlang.Pattern.Variable tail }, Erlang.Pattern.Variable previous
                ]
                    } || !TryReadPatternAlias(alias, out var name, out var shape) || shape is not Erlang.Pattern.Tuple tuple
                    || !HasTupleTag(tuple, out var tag) || !DistinctBindings(name, tail, previous))
                {
                    return false;
                }
                rows.Add(new(clause, tuple, tag));
            }

            return EmitRewriteWidths(
                rows,
                2,
                ReadWidth,
                fallback,
                HasOnlyLocalCalls(function, 2, IsProperEntry)
            );

            bool IsProperEntry(FunctionDefinition caller, Expr.Call call)
            {
                if (caller.Name == function.Name && caller.Arity == function.Arity)
                {
                    // All recursive edges were checked to pass the tail of the current nonempty input.
                    return true;
                }
                if (call.Arguments[0] is Expr.Variable argument)
                {
                    foreach (var clause in caller.Clauses)
                    {
                        if (clause.Body is not Expr.Try { Body: Expr.Sequence pipeline })
                        {
                            continue;
                        }
                        for (int i = 1; i < pipeline.Items.Count; i++)
                        {
                            if (pipeline.Items[i] is Expr.Match match && ReferenceEquals(match.Value, call)
                                && pipeline.Items[i - 1] is Expr.Match { Pattern: Erlang.Pattern.Variable bound } binding
                                && bound.Name == argument.Name)
                            {
                                return ProvesProperListReturn(binding.Value, [], includeCons: true);
                            }
                        }
                    }
                }

                return ProvesProperListReturn(call.Arguments[0], [], includeCons: true);
            }

            bool Recursive(Expr.Call call, Erlang.Pattern.Variable tail) =>
                call is { DynamicRemote: false, Module: null, Arguments: [Expr.Variable next, _] }
                && next.Name == tail.Name && call.Function == function.Name;

            Action? ReadKeep(
                Expr expression,
                Erlang.Pattern.Variable head,
                Erlang.Pattern.Variable tail,
                Erlang.Pattern.Variable previous,
                int register
            )
            {
                if (expression is not Expr.List { Items: [Expr.Variable saved], Tail: Expr.Call recurse }
                    || saved.Name != head.Name || !Recursive(recurse, tail)
                    || (register < 0 ? recurse.Arguments[1] is not Expr.Literal
                        : recurse.Arguments[1] is not Expr.Variable value || value.Name != previous.Name))
                {
                    return null;
                }

                return () =>
                {
                    EmitFrameAllocation(register == 3 ? 4 : 3, 1);
                    owner.MoveRegister(
                        XRegisterTag,
                        2,
                        YRegisterTag,
                        0
                    );
                    if (register < 0)
                    {
                        owner.EmitConstant(((Expr.Literal)recurse.Arguments[1]).Value, 1);
                    }
                    else if (register != 1)
                    {
                        owner.MoveRegister(
                            XRegisterTag,
                            register,
                            XRegisterTag,
                            1
                        );
                    }
                    EmitEntryCall(new EntryCall(
                        recurse,
                        null,
                        [],
                        []
                    ));
                    ReturnSavedHead();
                };
            }

            Action? ReadWidth(RewriteLabels labels, RewriteRow[] group)
            {
                if (group is not [var row] || row.Clause.Patterns is not [
                    Erlang.Pattern.List { Items: [AliasPattern alias], Tail: Erlang.Pattern.Variable tail }, Erlang.Pattern.Variable previous
                ] || !TryReadPatternAlias(alias, out var head, out _))
                {
                    return null;
                }

                int field = -1;
                int keep = -1;
                Expr.Call? skip = null;
                Action? body;
                if (row.Tuple.Items.Skip(1).All(IsWildcard))
                {
                    body = ReadKeep(
                        row.Clause.Body,
                        head,
                        tail,
                        previous,
                        -1
                    );
                }
                else if (ReadOnlyField(row.Tuple, out field, out _) && row.Tuple.Items[field] is Erlang.Pattern.Variable value
                    && DistinctBindings(
                        head,
                        tail,
                        previous,
                        value
                    ) && row.Clause.Body is Expr.If
                    {
                        Clauses: [
                        {
                            Guard: Expr.Binary { Operator: ErlangOperators.ExactEqual, Left: Expr.Variable left, Right: Expr.Variable right },
                            Body: Expr.Call call
                        },
                        { Guard: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }, Body: var unequal }
                    ]
                    } && left.Name == value.Name && right.Name == previous.Name && Recursive(call, tail)
                    && call.Arguments[1] is Expr.Variable next && next.Name == value.Name)
                {
                    skip = call;
                    keep = labels.Reserve();
                    body = ReadKeep(
                        unequal,
                        head,
                        tail,
                        value,
                        3
                    );
                }
                else
                {
                    return null;
                }
                if (body is null)
                {
                    return null;
                }

                return () =>
                {
                    owner.EmitTuplePart(2, 0, 3);
                    owner.EmitAtomTest(3, row.Tag.Name, labels.Failure);
                    if (skip is not null)
                    {
                        owner.EmitTuplePart(2, field, 3);
                        owner.EmitRegisterEquality(3, 1, keep);
                        owner.MoveRegister(
                            XRegisterTag,
                            3,
                            XRegisterTag,
                            1
                        );
                        EmitRegisterTailTarget(skip, 2);
                        Mark(keep);
                    }
                    body();
                };
            }
        }


        private bool TryEmitPrefixRewriteGroups(FunctionDefinition function)
        {
            if (function.Clauses.Count < 4 || function.Clauses[^1] is not
                {
                    Guard: null, Patterns: [Erlang.Pattern.List { Items: [], Tail: null } or Erlang.Pattern.Literal { Value: Nil }]
                } empty || !IsNilExpression(empty.Body) || function.Clauses[^2] is not
                {
                    Guard: null, Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Variable head], Tail: Erlang.Pattern.Variable tail }],
                    Body: Expr.List { Items: [Expr.Call { Arguments: [Expr.Variable argument] } map], Tail: Expr.Call recurse }
                } || !DistinctBindings(head, tail) || head.Name != argument.Name || !Self(recurse, tail.Name)
                || !TryResolveOrdinaryCallTarget(map, out var module))
            {
                return false;
            }

            var rows = new List<RewriteRow>();
            foreach (var clause in function.Clauses.SkipLast(2))
            {
                if (clause.Patterns is not [Erlang.Pattern.List { Items: [var first, ..], Tail: Erlang.Pattern.Variable { } }])
                {
                    return false;
                }
                if (first is AliasPattern alias && TryReadPatternAlias(alias, out _, out var shape))
                {
                    first = shape;
                }
                if (first is not Erlang.Pattern.Tuple tuple || !HasTupleTag(tuple, out var tag))
                {
                    return false;
                }
                rows.Add(new(clause, tuple, tag));
            }

            return EmitRewriteWidths(
                rows,
                1,
                ReadWidth,
                Fallback
            );

            bool Self(Expr.Call call, string name) =>
                call is { DynamicRemote: false, Module: null, Arguments: [Expr.Variable input] }
                && call.Function == function.Name && input.Name == name && name != VariableScopeNames.Wildcard;

            void Fallback()
            {
                EmitFrameAllocation(2, 1);
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    YRegisterTag,
                    0
                );
                owner.MoveToX0(XRegisterTag, 1);
                EmitEntryCall(new EntryCall(
                    map,
                    module,
                    [],
                    []
                ));
                owner.Op(Swap, YRegisterTag, 0);
                owner.Operand(XRegisterTag, 0);
                EmitEntryCall(new EntryCall(
                    recurse,
                    null,
                    [],
                    []
                ), CallLocation(map, location));
                ReturnSavedHead();
            }

            Action? ReadWidth(RewriteLabels labels, RewriteRow[] group)
            {
                if (group is [var only] && only.Clause.Patterns[0] is Erlang.Pattern.List { Items: [AliasPattern alias], Tail: Erlang.Pattern.Variable input })
                {
                    if (only.Clause is not
                        {
                            Guard: null, Body: Expr.Sequence
                            {
                                Items: [
                        Expr.Match { Pattern: Erlang.Pattern.Variable result, Value: Expr.Call { Arguments: [Expr.Fun predicate, Expr.Variable source] } transform },
                        Expr.List { Items: [Expr.Variable saved], Tail: Expr.Call next }
                    ]
                            }
                        } || !TryReadPatternAlias(alias, out var named, out _) || !DistinctBindings(named, input, result)
                        || saved.Name != named.Name || source.Name != input.Name || !Self(next, result.Name)
                        || !TryResolveOrdinaryCallTarget(transform, out var target)
                        || ReadUsedEntryParameters(new Clause([named, input], null, predicate)) is not { Count: 0 }
                        || only.Tuple.Items.Any(item => item is not Erlang.Pattern.Literal && !IsWildcard(item)))
                    {
                        return null;
                    }

                    return () =>
                    {
                        for (int field = 0; field < only.Tuple.Items.Count; field++)
                        {
                            if (only.Tuple.Items[field] is Erlang.Pattern.Literal literal)
                            {
                                owner.EmitTuplePart(1, field, 2);
                                CheckRewriteLiteral(2, literal.Value, labels.Failure);
                            }
                        }
                        owner.Op(AllocateHeap, BeamWire.UnsignedTag, 1);
                        owner.EmitClosureHeap(0, 2, 1);
                        owner.MoveRegister(
                            XRegisterTag,
                            1,
                            YRegisterTag,
                            0
                        );
                        EmitGeneralClosure(predicate, heapChecked: true, destination: 1);
                        owner.EmitOrderedTailMoves([(0, 1), (1, 0)], []);
                        EmitEntryCall(new EntryCall(
                            transform,
                            target,
                            [],
                            []
                        ));
                        EmitEntryCall(new EntryCall(
                            next,
                            null,
                            [],
                            []
                        ), CallLocation(transform, location));
                        ReturnSavedHead();
                    };
                }
                if (group.Any(row => ((Erlang.Pattern.List)row.Clause.Patterns[0]).Items[0] is not Erlang.Pattern.Tuple)
                    || ReadRewriteKeys(
                        labels,
                        2,
                        group.GroupBy(row => row.Tag),
                        arms => ReadTag(labels, arms)
                    ) is not { } dispatch)
                {
                    return null;
                }

                return () =>
                {
                    for (int i = 0; i < group[0].Tuple.Items.Count; i++)
                    {
                        owner.EmitTuplePart(1, i, 2 + i);
                    }
                    dispatch();
                };
            }

            Action? ReadTag(RewriteLabels labels, RewriteRow[] group)
            {
                if (group is [var only] && only.Clause.Guard is not null)
                {
                    return ReadGuardedPair(labels, only);
                }

                var paths = new List<RewritePath>();
                var literals = new List<(RewriteRow Row, Expr.Literal Result, Expr.Call Call, int Fail)>();
                foreach (var row in group)
                {
                    if (row.Clause is not
                        {
                            Guard: null, Patterns: [Erlang.Pattern.List { Tail: Erlang.Pattern.Variable rest } prefix],
                            Body: Expr.List { Items: [var value], Tail: Expr.Call call }
                        } || !Self(call, rest.Name))
                    {
                        return null;
                    }
                    if (prefix.Items.Count == 1 && value is Expr.Literal literal && paths.Count == 0
                        && row.Tuple.Items.Skip(1).All(item => item is Erlang.Pattern.Literal))
                    {
                        literals.Add((row, literal, call, labels.Reserve()));

                        continue;
                    }

                    var parameters = row.Tuple.Items.Skip(1).OfType<Erlang.Pattern.Variable>().ToArray();
                    if (parameters.Length != row.Tuple.Items.Count - 1 || !DistinctBindings([rest, .. parameters])
                        || prefix.Items.Count == 1 || value is not Expr.Tuple { Items: [Expr.Literal key, ..] } result
                        || !result.Items.Skip(1).Take(parameters.Length).SequenceEqual(parameters.Select(parameter => (Expr)new Expr.Variable(parameter.Name))))
                    {
                        return null;
                    }
                    paths.Add(new(
                        prefix.Items.Skip(1).ToArray(),
                        parameters,
                        rest,
                        key.Value,
                        result,
                        call
                    ));
                }
                if (paths.Count == 0 || ReadRewriteSuffix(labels, paths.ToArray(), 0) is not { } suffix)
                {
                    return null;
                }

                return () =>
                {
                    foreach (var (row, result, call, fail) in literals)
                    {
                        for (int field = 1; field < row.Tuple.Items.Count; field++)
                        {
                            CheckRewriteLiteral(2 + field, ((Erlang.Pattern.Literal)row.Tuple.Items[field]).Value, fail);
                        }
                        EmitFrameAllocation(1, 0);
                        EmitEntryCall(new EntryCall(
                            call,
                            null,
                            [],
                            []
                        ));
                        EmitOwnedRecordHeap(ConsHeapWords, 1);
                        ReturnCons(() => owner.LiteralOperand(result.Value), 0);
                        Mark(fail);
                    }
                    suffix();
                };
            }
        }

        private Action? ReadGuardedPair(RewriteLabels labels, RewriteRow row)
        {
            if (row.Tuple.Items is not [_, Erlang.Pattern.Variable shared, Erlang.Pattern.Variable first] || row.Clause is not
                {
                    Patterns: [Erlang.Pattern.List
                    {
                        Items: [_, Erlang.Pattern.Tuple
                        {
                            Items: [
                    Erlang.Pattern.Literal { Value: Atom other }, Erlang.Pattern.Variable repeated, Erlang.Pattern.Variable second
                ]
                        }], Tail: Erlang.Pattern.Variable rest
                    }],
                    Guard: Expr.Binary { Operator: ErlangOperators.ExactNotEqual, Left: Expr.Variable left, Right: Expr.Variable right },
                    Body: Expr.Call { Arguments: [Expr.Variable source, Expr.Variable a, Expr.Variable b, Expr.Variable tail] } call
                } || !DistinctBindings(
                    shared,
                    first,
                    second,
                    rest
                ) || repeated.Name != shared.Name
                || left.Name != shared.Name || right.Name != first.Name || source.Name != shared.Name || tail.Name != rest.Name
                || !((a.Name == first.Name && b.Name == second.Name) || (b.Name == first.Name && a.Name == second.Name))
                || !TryResolveOrdinaryCallTarget(call, out var module))
            {
                return null;
            }

            return () =>
            {
                owner.EmitNonemptyList(0, labels.Failure);
                owner.EmitListParts(
                    0,
                    XRegisterTag,
                    2,
                    XRegisterTag,
                    5
                );
                owner.EmitRecordTest(
                    labels.Failure,
                    XRegisterTag,
                    2,
                    other,
                    3
                );
                owner.EmitTuplePart(2, 1, 6);
                owner.EmitRegisterEquality(6, 3, labels.Failure);
                owner.Op(ExactNotEqualTest, LabelTag, labels.Failure);
                owner.Operand(XRegisterTag, 3);
                owner.Operand(XRegisterTag, 4);
                int fresh = a.Name == second.Name ? 1 : 2;
                owner.EmitTuplePart(2, 2, fresh);
                owner.EmitOrderedTailMoves([(3 - fresh, 4), (0, 3), (3, 5)], []);
                EmitRegisterTailTarget(call with { Module = module }, call.Arguments.Count);
            };
        }

        private sealed record RewritePath(
            Pattern[] Suffix,
            Erlang.Pattern.Variable[] Parameters,
            Erlang.Pattern.Variable Rest,
            Term Tag,
            Expr.Tuple Output,
            Expr.Call Call
        );

        private Action? ReadRewriteSuffix(RewriteLabels labels, RewritePath[] paths, int source)
        {
            int tail = paths[0].Parameters.Length + 3;
            int temp = tail + 1;
            var terminal = paths.Where(path => path.Suffix is [Erlang.Pattern.Literal { Value: Atom }]).ToArray();
            var pairs = paths.Where(path => path.Suffix is [
                Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom }, _] }, _, ..
            ]).ToArray();
            if (pairs.Length + terminal.Length != paths.Length || terminal.Length > 1)
            {
                return null;
            }

            var groups = pairs.GroupBy(path => (Atom)((Erlang.Pattern.Literal)((Erlang.Pattern.Tuple)path.Suffix[0]).Items[0]).Value).ToArray();
            Action? dispatch = null;
            bool split = pairs.Length != 0 && terminal.Length != 0;
            if (groups.Length > 1)
            {
                dispatch = ReadRewriteKeys(
                    labels,
                    temp,
                    groups,
                    ReadPair
                );
            }
            else if (groups.Length == 1)
            {
                dispatch = ReadPair(pairs);
            }
            if (pairs.Length > 0 && dispatch is null)
            {
                return null;
            }

            int literal = split ? labels.Reserve() : -1;
            if (terminal.Length > 0 && terminal[0].Output.Items.Count != terminal[0].Parameters.Length + 1)
            {
                return null;
            }

            return () =>
            {
                owner.EmitNonemptyList(source, labels.Failure);
                owner.EmitListParts(
                    source,
                    XRegisterTag,
                    2,
                    XRegisterTag,
                    tail
                );
                if (dispatch is not null)
                {
                    if (split || groups.Length > 1)
                    {
                        owner.Op(IsTuple, LabelTag, split ? literal : labels.Failure);
                        owner.Operand(XRegisterTag, 2);
                    }
                    if (groups.Length > 1)
                    {
                        owner.Op(TestArity, LabelTag, labels.Failure);
                        owner.Operand(XRegisterTag, 2);
                        owner.Operand(BeamWire.UnsignedTag, 2);
                        owner.EmitTuplePart(2, 0, temp);
                        owner.EmitTuplePart(2, 1, 2);
                    }
                    else if (split)
                    {
                        owner.Op(IsTaggedTuple, LabelTag, labels.Failure);
                        owner.EmitTypedRegister(2, TupleTypeBits);
                        owner.Operand(BeamWire.UnsignedTag, 2);
                        owner.LiteralOperand(groups[0].Key);
                    }
                    else
                    {
                        owner.EmitRecordTest(
                            labels.Failure,
                            XRegisterTag,
                            2,
                            groups[0].Key,
                            2
                        );
                    }
                    dispatch();
                }
                if (split)
                {
                    Mark(literal);
                }
                if (terminal is [var end])
                {
                    CheckRewriteLiteral(2, ((Erlang.Pattern.Literal)end.Suffix[0]).Value, labels.Failure);
                    EmitRewriteResult(
                        end,
                        tail,
                        false,
                        false
                    );
                }
            };

            Action? ReadPair(RewritePath[] branch)
            {
                var child = ((Erlang.Pattern.Tuple)branch[0].Suffix[0]).Items[1];
                if (child is Erlang.Pattern.Variable field)
                {
                    if (branch is not [var path] || path.Suffix is not [_, Erlang.Pattern.Literal { Value: Atom finish }]
                        || !DistinctBindings([path.Rest, field, .. path.Parameters]) || path.Output.Items.Count != path.Parameters.Length + 2
                        || path.Output.Items[^1] is not Expr.Variable value || value.Name != field.Name)
                    {
                        return null;
                    }

                    return () =>
                    {
                        owner.EmitNonemptyList(tail, labels.Failure);
                        owner.EmitListParts(
                            tail,
                            XRegisterTag,
                            temp,
                            XRegisterTag,
                            tail
                        );
                        CheckRewriteLiteral(temp, finish, labels.Failure);
                        EmitRewriteResult(
                            path,
                            tail,
                            true,
                            groups.Length == 1
                        );
                    };
                }

                var projections = new List<(Atom Tag, int Width, int Field)>();
                while (child is Erlang.Pattern.Tuple tuple && ReadOnlyField(tuple, out int index, out var tag))
                {
                    projections.Add((tag, tuple.Items.Count, index));
                    child = tuple.Items[index];
                }
                if (child is not Erlang.Pattern.Literal leaf || !branch.All(path =>
                    SameMarker(((Erlang.Pattern.Tuple)path.Suffix[0]).Items[1], projections, leaf.Value)))
                {
                    return null;
                }

                var stripped = branch.Select(path => path with { Suffix = path.Suffix[1..] }).ToArray();
                if (ReadRewriteSuffix(labels, stripped, tail) is not { } next)
                {
                    return null;
                }

                return () =>
                {
                    if (groups.Length == 1)
                    {
                        owner.EmitTuplePart(2, 1, 2);
                    }
                    foreach (var (name, width, fieldIndex) in projections)
                    {
                        owner.EmitRecordTest(
                            labels.Failure,
                            XRegisterTag,
                            2,
                            name,
                            width
                        );
                        owner.EmitTuplePart(2, fieldIndex, 2);
                    }
                    CheckRewriteLiteral(2, leaf.Value, labels.Failure);
                    next();
                };
            }
        }

        private static bool SameMarker(Pattern marker, List<(Atom Tag, int Width, int Field)> projections, Term leaf)
        {
            foreach (var (expected, width, field) in projections)
            {
                if (marker is not Erlang.Pattern.Tuple tuple || tuple.Items.Count != width || !ReadOnlyField(tuple, out int index, out var tag)
                    || !tag.Equals(expected) || index != field)
                {
                    return false;
                }
                marker = tuple.Items[field];
            }

            return marker is Erlang.Pattern.Literal literal && literal.Value.Equals(leaf);
        }

        private void EmitRewriteResult(
            RewritePath path,
            int tail,
            bool extra,
            bool deferred
        )
        {
            int first = extra ? 1 : 0;
            int count = path.Parameters.Length + first;
            EmitFrameAllocation(tail + 1, count);
            for (int slot = 0; slot < count; slot++)
            {
                owner.MoveRegister(
                    XRegisterTag,
                    3 + slot - first,
                    YRegisterTag,
                    slot
                );
            }
            owner.MoveToX0(XRegisterTag, tail);
            EmitEntryCall(new EntryCall(
                path.Call,
                null,
                [],
                []
            ));
            EmitOwnedRecordHeap(path.Output.Items.Count + 1 + ConsHeapWords, 1);
            if (deferred)
            {
                EmitSavedRecordField(0, 1, 1);
            }
            owner.EmitTupleHeader(XRegisterTag, path.Output.Items.Count, 1);
            owner.LiteralOperand(path.Tag);
            for (int slot = first; slot < count; slot++)
            {
                owner.Operand(YRegisterTag, slot);
            }
            if (extra)
            {
                owner.Operand(deferred ? XRegisterTag : YRegisterTag, deferred ? 1 : 0);
            }
            ReturnCons(() => owner.Operand(XRegisterTag, 1), count);
        }

        private const string SortListFunction = "sort";

        private bool TryEmitCountedPositionList(FunctionDefinition function)
        {
            if (!owner.SsaTypeInferenceEnabled || owner.ModuleOptimizationDisabled || recursiveClosure is not null
                || owner.OnLoadFunction is not null || owner.IsDeclaredNative((function.Name, 3))
                || function.Clauses is not
                [
                {
                    Guard: null,
                    Patterns: [
                            Pattern.Literal { Value: Integer zero },
                            Pattern.List { Items.Count: 0, Tail: null } or Pattern.Literal { Value: Nil },
                            Pattern.Variable { }
                        ],
                    Body: { } empty
                },
                {
                    Guard: null,
                    Patterns: [Pattern.Literal { Value: Integer done }, Pattern.Variable ignored, Pattern.Variable unused],
                    Body: Expr.Call
                    {
                        Function: AutoImportNames.Exit, DynamicRemote: false, Arguments: [{ } reason]
                    } exit
                },
                { } selected,
                { } skipped,
                { } exhausted
                ]
                || !zero.Value.IsZero || !done.Value.IsZero
                || ignored.Name != VariableScopeNames.Wildcard && ignored.Name == unused.Name
                || !AttributeLiteral.TryNormalizeConstant(empty, out Term emptyValue) || emptyValue is not Nil
                || !owner.ResolvesErlangBif(exit) || !AttributeLiteral.TryNormalizeConstant(reason, out Term error)
                || ReadStep(selected, list: true, matched: true) is not { } onSelected
                || ReadStep(skipped, list: true, matched: false) is not { } onSkipped
                || ReadStep(exhausted, list: false, matched: false) is not { } onExhausted
                || !onSkipped.Value.Equals(onExhausted.Value)
                || !entries.TryGetValue((function.Name, 3), out int entry))
            {
                return false;
            }

            bool entryWitnessSeen = false;
            if (!HasOnlyLocalCalls(
                function,
                3,
                (caller, call) =>
                {
                    if (ReferenceEquals(caller, function))
                    {
                        return ReferenceEquals(call, onSelected.Call) || ReferenceEquals(call, onSkipped.Call)
                            || ReferenceEquals(call, onExhausted.Call);
                    }

                    entryWitnessSeen = true;

                    return ResolveBinding(caller, call, call.Arguments[0]) is
                        (Expr.Binary { Operator: ErlangOperators.Plus or ErlangOperators.Minus } or Expr.Literal { Value: Integer or FloatTerm })
                        && ProvesProperListReturn(ResolveBinding(caller, call, call.Arguments[1]), [])
                        && ResolveBinding(caller, call, call.Arguments[2]) is Expr.Literal { Value: Integer initial }
                        && initial.Value.IsZero;
                }
            ) || !entryWitnessSeen)
            {
                return false;
            }

            int rejected = Label();
            int nonzero = Label();
            int skip = Label();
            int emptyPositions = Label();
            owner.Op(ExactEqualTest, LabelTag, nonzero);
            owner.EmitTypedRegister(0, NumberTypeBits);
            owner.LiteralOperand(zero);
            owner.Op(IsNil, LabelTag, rejected);
            owner.EmitTypedRegister(1, ProperListTypeBits);
            owner.EmitConstant(Nil.Value, 0);
            owner.instructions.WriteByte(Return);
            Mark(rejected);
            owner.EmitConstant(error, 0);
            owner.EmitCallLine(exit, location);
            owner.Op(TailExternalCall, BeamWire.UnsignedTag, 1);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, exit.Function, 1));

            Mark(nonzero);
            owner.Op(IsNonemptyList, LabelTag, emptyPositions);
            owner.Operand(XRegisterTag, 1);
            owner.Op(GetList, XRegisterTag, 1);
            owner.Operand(XRegisterTag, 3);
            owner.Operand(XRegisterTag, 4);
            owner.Op(ExactEqualTest, LabelTag, skip);
            owner.EmitTypedRegister(2, IntegerTypeBits, lower: 0);
            owner.Operand(XRegisterTag, 3);
            EmitStep(
                onSelected,
                live: 5,
                position: 3,
                output: 2
            );
            EmitFrameAllocation(5, 0);
            owner.MoveRegister(
                XRegisterTag,
                4,
                XRegisterTag,
                1
            );
            EmitResult(onSelected);

            Mark(skip);
            EmitStep(
                onSkipped,
                live: 3,
                position: 2,
                output: 2
            );
            EmitFrameAllocation(3, 0);
            EmitResult(onSkipped);

            Mark(emptyPositions);
            EmitStep(
                onExhausted,
                live: 3,
                position: 2,
                output: 1
            );
            EmitFrameAllocation(2, 0);
            owner.MoveRegister(
                XRegisterTag,
                1,
                XRegisterTag,
                2
            );
            owner.EmitConstant(Nil.Value, 1);
            EmitResult(onExhausted);

            return true;

            (Expr.Call Call, Expr.Binary Decrement, Expr.Binary Increment, Term Value)? ReadStep(
                Clause branch,
                bool list,
                bool matched
            )
            {
                if (branch is not
                    {
                        Guard: null,
                        Patterns: [Pattern.Variable size, var positions, Pattern.Variable index],
                        Body: Expr.List
                        {
                            Items: [Expr.Literal { Value: Integer prepend }],
                            Tail: Expr.Call
                            {
                                Module: null, DynamicRemote: false,
                                Arguments: [
                                    Expr.Binary
                                {
                                    Operator: ErlangOperators.Minus, Left: Expr.Variable count,
                                    Right: Expr.Literal { Value: Integer decrement }
                                } decreased,
                                    var remaining,
                                    Expr.Binary
                                {
                                    Operator: ErlangOperators.Plus, Left: Expr.Variable position,
                                    Right: Expr.Literal { Value: Integer increment }
                                } increased
                                ]
                            } recur
                        }
                    }
                    || !DistinctBindings(size, index) || count.Name != size.Name || position.Name != index.Name
                    || !decrement.Value.IsOne || !increment.Value.IsOne || recur.Function != function.Name)
                {
                    return null;
                }

                if (list)
                {
                    if (positions is not Pattern.List { Items: [Pattern.Variable next], Tail: Pattern.Variable rest }
                        || !DistinctBindings(size, next, rest) || rest.Name == index.Name
                        || matched != (next.Name == index.Name)
                        || (matched
                            ? remaining is not Expr.Variable tail || tail.Name != rest.Name
                            : remaining is not Expr.List { Items: [Expr.Variable head], Tail: Expr.Variable oldTail }
                                || head.Name != next.Name || oldTail.Name != rest.Name))
                    {
                        return null;
                    }
                }
                else if (positions is not (Pattern.List { Items.Count: 0, Tail: null } or Pattern.Literal { Value: Nil })
                    || !AttributeLiteral.TryNormalizeConstant(remaining, out Term noPositions) || noPositions is not Nil)
                {
                    return null;
                }

                return (recur, decreased, increased, prepend);
            }

            void EmitStep(
                (Expr.Call Call, Expr.Binary Decrement, Expr.Binary Increment, Term Value) step,
                int live,
                int position,
                int output
            )
            {
                var previous = location;
                owner.EmitArithmeticLine(step.Decrement.SourceLine, ref previous);
                owner.GcArithmetic(
                    GcBifTwo,
                    step.Decrement.Operator,
                    live,
                    0,
                    (XRegisterTag, 0, NumberTypeBits),
                    (BeamWire.IntegerTag, 1, 0)
                );
                owner.EmitArithmeticLine(step.Increment.SourceLine, ref previous);
                owner.Op(GcBifTwo, LabelTag, 0);
                owner.Operand(BeamWire.UnsignedTag, live);
                owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, step.Increment.Operator, 2));
                owner.EmitTypedRegister(position, IntegerTypeBits, lower: 0);
                owner.LiteralOperand(((Expr.Literal)step.Increment.Right).Value);
                owner.Operand(XRegisterTag, output);
            }

            void EmitResult((Expr.Call Call, Expr.Binary Decrement, Expr.Binary Increment, Term Value) step)
            {
                owner.EmitCallLine(step.Call, location);
                owner.EmitFieldCall(3, entry);
                owner.Op(TestHeap, BeamWire.UnsignedTag, ConsHeapWords);
                owner.Operand(BeamWire.UnsignedTag, 1);
                owner.instructions.WriteByte(PutList);
                owner.LiteralOperand(step.Value);
                owner.Operand(XRegisterTag, 0);
                owner.Operand(XRegisterTag, 0);
                owner.EmitFrameReturn(0);
            }
        }

        private Expr ResolveBinding(FunctionDefinition caller, Expr.Call consumer, Expr expression)
        {
            if (expression is not Expr.Variable variable)
            {
                return expression;
            }

            foreach (Clause clause in caller.Clauses)
            {
                if (clause.Body is not Expr.Sequence sequence)
                {
                    continue;
                }

                Expr? binding = null;
                foreach (Expr statement in sequence.Items)
                {
                    if (ReferenceEquals(statement, consumer)
                        || statement is Expr.Match { Value: var value } && ReferenceEquals(value, consumer))
                    {
                        return binding ?? expression;
                    }

                    if (statement is Expr.Match
                        {
                            Pattern: Pattern.Variable assigned,
                            Value: var bound
                        } && assigned.Name == variable.Name)
                    {
                        binding = bound;
                    }
                }
            }

            return expression;
        }

        private const string FlattenListFunction = "flatten";

        private bool ProvesProperListReturn(
            Expr expression,
            HashSet<(string Name, int Arity)> active,
            bool includeFlatten = false,
            bool includeCons = false
        )
        {
            if (AttributeLiteral.TryNormalizeConstant(expression, out Term constant))
            {
                while (constant is Cons item)
                {
                    constant = item.Tail;
                }

                return constant is Nil;
            }

            if (expression is Expr.Call
                {
                    Module: ListModuleNames.Module, DynamicRemote: false, Arguments.Count: 1, Function: var function
                } && (function == SortListFunction || includeFlatten && function == FlattenListFunction))
            {
                return true;
            }

            if (expression is Expr.Call
                {
                    Function: AutoImportNames.Exit, DynamicRemote: false, Arguments.Count: 1
                } exit && owner.ResolvesErlangBif(exit))
            {
                return true;
            }

            if (includeCons && expression is Expr.List list)
            {
                return list.Tail is null || ProvesProperListReturn(
                    list.Tail,
                    active,
                    includeFlatten,
                    includeCons
                );
            }
            if (includeCons && expression is Expr.Sequence { Items: [.., var final] })
            {
                return ProvesProperListReturn(
                    final,
                    active,
                    includeFlatten,
                    includeCons
                );
            }

            if (expression is Expr.Case choice)
            {
                return choice.Clauses.All(clause => ProvesProperListReturn(
                    clause.Body,
                    active,
                    includeFlatten,
                    includeCons
                ));
            }

            if (expression is not Expr.Call { Module: null, DynamicRemote: false } local)
            {
                return false;
            }

            var signature = (local.Function, local.Arguments.Count);
            if (owner.IsDeclaredNative(signature) || !localFunctions.TryGetValue(signature, out var target))
            {
                return false;
            }

            if (!active.Add(signature))
            {
                return true;
            }

            bool proven = target.Clauses.All(clause => ProvesProperListReturn(
                clause.Body,
                active,
                includeFlatten,
                includeCons
            ));
            active.Remove(signature);

            return proven;
        }
    }
}
