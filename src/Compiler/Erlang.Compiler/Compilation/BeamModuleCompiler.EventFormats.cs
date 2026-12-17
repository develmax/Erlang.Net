using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitEventFormats(FunctionDefinition function, int failure)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null
                || function.IsInlineFailure || owner.IsDeclaredNative((function.Name, function.Arity)))
            {
                return false;
            }

            return function.Arity switch
            {
                1 => TryEmitConsRows(function, failure),
                2 => TryEmitConsRows(function, failure) || TryEmitSelectedMapCells(function, failure) || TryEmitInterpolatedTerm(function),
                3 or 4 => TryEmitNestedListDispatch(function, failure) || TryEmitSavedProductFormat(function, failure),
                _ => false
            };
        }

        // Select disjoint tuple widths before selecting the inner tag.
        // Every arm must be planned before emitting any label. An overlap
        // or a repeated binder needs the ordinary ordered matcher.
        private bool TryEmitNestedListDispatch(FunctionDefinition function, int failure)
        {
            if (function.Arity != 3 || function.Clauses.Count < 3)
            {
                return false;
            }

            var arms = new SortedDictionary<Atom, Action>(Comparer<Atom>.Create((a, b) => TermOrder.Compare(a, b, exact: true)));
            Atom? common = null;
            Atom? kind = null;
            Atom? group = null;
            Action? triple = null;
            foreach (var clause in function.Clauses)
            {
                if (clause is not
                    {
                        Guard: null,
                        Patterns: [Erlang.Pattern.Literal { Value: Atom selector }, Erlang.Pattern.Tuple tuple, Erlang.Pattern.Variable saved],
                        Body: Expr.Tuple
                        {
                            Items: [Expr.Call { Arguments: [Expr.Literal prefix, Expr.List { Tail: null } args] } call, Expr.Variable result]
                        }
                    }
                    || IsWildcard(saved) || saved.Name != result.Name || !TryResolveOrdinaryCallTarget(call, out _)
                    || !(common ??= selector).Equals(selector))
                {
                    return false;
                }

                void Finish()
                {
                    owner.EmitConstant(prefix.Value, 0);
                    EmitBranchCall(call, location);
                    EmitPairedFormatResult(0, 1);
                }

                if (tuple.Items is [Erlang.Pattern.Literal { Value: Atom tag }, var pattern, Erlang.Pattern.Variable value]
                    && triple is null && !IsWildcard(value) && saved.Name != value.Name
                    && ReadClosedPattern(pattern) is { } literal
                    && args.Items is [Expr.Variable source] && source.Name == value.Name)
                {
                    triple = () =>
                    {
                        EmitTag(tag);
                        owner.Op(ExactEqualTest, LabelTag, failure);
                        owner.Operand(XRegisterTag, 3);
                        owner.LiteralOperand(literal);
                        EmitFrameAllocation(3, 1, 2);
                        SaveOutgoingX(2, 0);
                        owner.EmitTuplePart(1, 2, 0);
                        EmitFormatCons(
                            XRegisterTag,
                            0,
                            null,
                            0,
                            1
                        );
                        Finish();
                    };
                }
                else if (tuple.Items is not [Erlang.Pattern.Literal { Value: Atom pair },
                    Erlang.Pattern.Tuple
                {
                    Items: [Erlang.Pattern.Literal { Value: Atom family },
                        Erlang.Pattern.Literal { Value: Atom key }, Erlang.Pattern.List list]
                }]
                    || !(kind ??= pair).Equals(pair) || !(group ??= family).Equals(family)
                    || PlanListProjection(
                        list,
                        args,
                        saved.Name,
                        failure,
                        Finish
                    ) is not { } emit
                    || !arms.TryAdd(key, emit))
                {
                    return false;
                }
            }

            if (common is null || triple is null || group is null || kind is null)
            {
                return false;
            }

            int pairLabel = Label();
            int tripleLabel = Label();
            owner.EmitAtomTest(0, common.Name, failure);
            EmitProjectionTest(IsTuple, 1, failure);
            owner.instructions.WriteByte(SelectTupleArity);
            owner.EmitTypedRegister(1, TupleTypeBits);
            owner.Operand(LabelTag, failure);
            owner.instructions.WriteByte(ExtendedListOperand);
            owner.Operand(BeamWire.UnsignedTag, 4);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.Operand(LabelTag, pairLabel);
            owner.Operand(BeamWire.UnsignedTag, 3);
            owner.Operand(LabelTag, tripleLabel);
            Mark(tripleLabel);
            triple();
            Mark(pairLabel);
            EmitTag(kind);
            EmitDetailRecordTest(
                3,
                3,
                group,
                failure
            );
            owner.EmitTuplePart(3, 1, 4);
            owner.EmitTuplePart(3, 2, 3);
            var labels = arms.Keys.Select(key => (Key: key, Target: Label())).ToArray();
            EmitAtomMatrixSelection(4, failure, labels);
            foreach (var branch in labels.Reverse())
            {
                Mark(branch.Target);
                arms[branch.Key]();
            }

            return true;

            void EmitTag(Atom tag)
            {
                owner.EmitTuplePart(1, 0, 3);
                owner.EmitAtomTest(3, tag.Name, failure);
                owner.EmitTuplePart(1, 1, 3);
            }
        }

        private Action? PlanListProjection(
            Erlang.Pattern.List list,
            Expr.List arguments,
            string saved,
            int failure,
            Action finish
        )
        {
            if (list.Items.Count == 0 || list.Items.Count + 4 >= FirstReservedXRegister
                || list.Tail is not null && (list.Tail is not Erlang.Pattern.Variable tail || !IsWildcard(tail)))
            {
                return null;
            }

            var used = arguments.Items.OfType<Expr.Variable>().Select(item => item.Name).ToHashSet(StringComparer.Ordinal);
            var seen = new HashSet<string>(StringComparer.Ordinal) { saved };
            var heads = new Dictionary<string, int>(StringComparer.Ordinal);
            var split = new List<int>();
            int live = 4;
            bool deferHead = false;
            EventRecord? record = null;
            foreach (var pattern in list.Items)
            {
                if (pattern is Erlang.Pattern.Variable variable)
                {
                    if (!IsWildcard(variable) && !seen.Add(variable.Name))
                    {
                        return null;
                    }

                    if (IsWildcard(variable) || !used.Contains(variable.Name))
                    {
                        split.Add(-1);
                    }
                    else if (list.Tail is not null && split.Count == list.Items.Count - 1)
                    {
                        heads.Add(variable.Name, 0);
                        deferHead = true;
                        split.Add(0);
                    }
                    else
                    {
                        heads.Add(variable.Name, live);
                        split.Add(live++);
                    }
                }
                else if (pattern is Erlang.Pattern.List { Items: [var first], Tail: Erlang.Pattern.Variable rest }
                    && IsWildcard(rest) && split.Count == list.Items.Count - 1 && list.Tail is null && live == 4
                    && ReadEventRecord(first) is { Alias: null } shape && shape.Fields.Keys.All(seen.Add))
                {
                    record = shape;
                    split.Add(live++);
                }
                else
                {
                    return null;
                }
            }

            // Move projections after the heap check when none is needed
            // by a pattern test. Do not move the record test past is_nil.
            if (record is not null)
            {
                if (arguments.Items is not [Expr.Variable left, Expr.Variable right]
                    || !record.Fields.TryGetValue(left.Name, out int a) || !record.Fields.TryGetValue(right.Name, out int b))
                {
                    return null;
                }

                return () =>
                {
                    Split();
                    EmitProjectionTest(IsNonemptyList, 4, failure);
                    owner.Op(GetHead, XRegisterTag, 4);
                    owner.Operand(XRegisterTag, 4);
                    EmitDetailRecordTest(
                        4,
                        record.Count,
                        record.Tag,
                        failure
                    );
                    EmitProjectionTest(IsNil, 3, failure);
                    EmitFrameAllocation(live, 1, 4);
                    SaveOutgoingX(2, 0);
                    owner.EmitTuplePart(4, a, 0);
                    owner.EmitTuplePart(4, b, 1);
                    EmitFormatCons(
                        XRegisterTag,
                        1,
                        null,
                        0,
                        1
                    );
                    EmitFormatCons(
                        XRegisterTag,
                        0,
                        XRegisterTag,
                        1,
                        1
                    );
                    finish();
                };
            }

            int length = arguments.Items.Count;
            var suffix = new Stack<Term>();
            while (length > 0 && AttributeLiteral.TryNormalizeConstant(arguments.Items[length - 1], out var literal))
            {
                suffix.Push(literal);
                length--;
            }

            if (length == 0 || !used.IsSubsetOf(heads.Keys))
            {
                return null;
            }

            var constants = new Dictionary<int, Term>();
            for (int i = 0; i < length; i++)
            {
                if (arguments.Items[i] is Expr.Variable argument)
                {
                    if (heads[argument.Name] == 0 && i != length - 1)
                    {
                        return null;
                    }
                }
                else if (AttributeLiteral.TryNormalizeConstant(arguments.Items[i], out var item))
                {
                    constants.Add(i, item);
                }
                else
                {
                    return null;
                }
            }

            return () =>
            {
                Split();
                if (list.Tail is null)
                {
                    EmitProjectionTest(IsNil, 3, failure);
                }

                EmitFrameAllocation(live, 1, 2 * length);
                SaveOutgoingX(2, 0);
                if (deferHead)
                {
                    owner.Op(GetHead, XRegisterTag, 3);
                    owner.Operand(XRegisterTag, 0);
                }

                for (int i = length - 1; i >= 0; i--)
                {
                    owner.instructions.WriteByte(PutList);
                    if (arguments.Items[i] is Expr.Variable argument)
                    {
                        owner.Operand(XRegisterTag, heads[argument.Name]);
                    }
                    else
                    {
                        owner.LiteralOperand(constants[i]);
                    }

                    if (i == length - 1)
                    {
                        owner.LiteralOperand(Cons.From(suffix.ToArray(), Nil.Value));
                    }
                    else
                    {
                        owner.Operand(XRegisterTag, 0);
                    }

                    owner.Operand(XRegisterTag, i == 0 ? 1 : 0);
                }

                finish();
            };

            void Split()
            {
                foreach (int destination in split)
                {
                    EmitProjectionTest(IsNonemptyList, 3, failure);
                    if (destination < 0)
                    {
                        owner.Op(GetTail, XRegisterTag, 3);
                        owner.Operand(XRegisterTag, 3);
                    }
                    else if (destination > 0)
                    {
                        owner.EmitListParts(
                            3,
                            XRegisterTag,
                            destination,
                            XRegisterTag,
                            3
                        );
                    }
                }
            }
        }

        private bool TryEmitSelectedMapCells(FunctionDefinition function, int failure)
        {
            if (function.Clauses is not [
                {
                    Patterns: [Erlang.Pattern.List { Items: [AliasPattern alias], Tail: Erlang.Pattern.Variable tail },
                        Erlang.Pattern.Variable context],
                    Guard: Expr.GuardAlternatives alternatives,
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable adjusted, Value: Expr.Binary
                            {
                                Operator: ErlangOperators.Minus, Left: Expr.Variable original, Right: var amount
                            } subtract
                        },
                            Expr.Match { Pattern: MapPattern required, Value: Expr.Variable subject } check,
                            Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable result, Value: Expr.Map
                            {
                                Base: Expr.Variable input, Fields: [
                                {
                                    Exact: true, Key: Expr.Literal { Value: Atom firstKey }, Value: Expr.Variable converted
                                },
                                {
                                    Exact: true, Key: Expr.Literal { Value: Atom secondKey }, Value: Expr.Binary
                                    {
                                        Operator: ErlangOperators.Append, Left: Expr.Variable collection,
                                        Right: Expr.List { Items: [Expr.Variable parameter], Tail: null }
                                    } append
                                }]
                            }
                        },
                            Expr.List
                        {
                            Items: [Expr.Variable head], Tail: Expr.Call { Module: null, DynamicRemote: false } recur
                        }]
                    }
                },
                {
                    Guard: null, Patterns: [
                        Erlang.Pattern.List { Items: [Erlang.Pattern.Variable item], Tail: Erlang.Pattern.Variable rest },
                        Erlang.Pattern.Variable forwarded],
                    Body: Expr.List { Items: [Expr.Variable retained], Tail: Expr.Call { Module: null, DynamicRemote: false } pass }
                },
                { Guard: null, Patterns: [var nil, Erlang.Pattern.Variable], Body: var done }]
                || !TryReadPatternAlias(alias, out var map, out var shape) || shape is not MapPattern test
                || ReadAtomMapFields(test) is not [(var selector, var selected)]
                || ReadAtomMapFields(required) is not [(var field, var values)]
                || !DistinctBindings(
                    map,
                    selected,
                    tail,
                    context,
                    adjusted,
                    values,
                    result
                ) || !DistinctBindings(item, rest, forwarded)
                || !selector.Equals(firstKey) || !field.Equals(secondKey) || field.Equals(selector)
                || selected.Name != original.Name || adjusted.Name != converted.Name || values.Name != collection.Name
                || subject.Name != map.Name || input.Name != map.Name || parameter.Name != context.Name || result.Name != head.Name
                || retained.Name != item.Name || !MatchesVariables(recur.Arguments, tail, context)
                || !MatchesVariables(pass.Arguments, rest, forwarded) || pass.Function != function.Name || recur.Function != function.Name
                || !entries.ContainsKey((function.Name, 2)) || ReadClosedListPattern(nil) is not Nil || !IsNilExpression(done)
                || !TryFoldSourceConstant(amount, out var delta) || delta is not Integer)
            {
                return false;
            }

            var keys = new SortedDictionary<long, Integer>();
            foreach (var option in alternatives.Items)
            {
                if (option is not Expr.Binary
                    {
                        Operator: ErlangOperators.ExactEqual, Left: Expr.Variable name, Right: Expr.Literal { Value: Integer key }
                    }
                    || name.Name != selected.Name || key.Value < long.MinValue || key.Value > long.MaxValue)
                {
                    return false;
                }

                keys[(long)key.Value] = key;
            }

            if (keys.Count < 2)
            {
                return false;
            }

            int modify = Label();
            int unchanged = Label();
            int empty = Label();
            int bad = Label();
            EmitProjectList(
                0,
                2,
                0,
                empty
            );
            EmitMapTypeTest(2, unchanged);
            EmitKnownMapFields(
                XRegisterTag,
                2,
                unchanged,
                (selector, XRegisterTag, 3)
            );
            EmitLiteralBranches(3, unchanged, keys.Values.Select(key => ((Term)key, modify)).ToArray());
            Mark(modify);
            var at = location;
            owner.EmitArithmeticLine(subtract.SourceLine, ref at);
            EmitCheckedArithmetic(subtract.Operator, 4);
            owner.EmitTypedRegister(
                3,
                IntegerTypeBits,
                keys.First().Key,
                keys.Last().Key
            );
            owner.LiteralOperand(delta);
            owner.Operand(XRegisterTag, 3);
            EmitKnownMapFields(
                XRegisterTag,
                2,
                bad,
                (field, XRegisterTag, 4)
            );
            EmitFrameAllocation(5, 4, 2);
            SaveOutgoingX(3, 0);
            SaveOutgoingX(2, 1);
            SaveOutgoingX(0, 2);
            SaveOutgoingX(1, 3);
            EmitFormatCons(
                XRegisterTag,
                1,
                null,
                0,
                1
            );
            owner.MoveToX0(XRegisterTag, 4);
            owner.EmitArithmeticLine(append.SourceLine, ref at);
            EmitAppend();
            EmitMapInstruction(
                true,
                0,
                1,
                1,
                2,
                1,
                YRegisterTag,
                YRegisterTag
            );
            foreach (var key in new[] { selector, field }.OrderBy(key => key, MapKeyOrder))
            {
                owner.LiteralOperand(key);
                owner.Operand(key.Equals(selector) ? YRegisterTag : XRegisterTag, 0);
            }

            ReloadOutgoingY(3, 1);
            ReloadOutgoingY(2, 0);
            owner.MoveRegister(
                YRegisterTag,
                1,
                YRegisterTag,
                3
            );
            EmitRangeTrim(3, 1);
            EmitBranchCall(recur, at);
            EmitSavedConsResult();
            Mark(unchanged);
            EmitFrameAllocation(3, 1);
            SaveOutgoingX(2, 0);
            EmitBranchCall(pass, location);
            EmitSavedConsResult();
            Mark(empty);
            EmitProjectionTest(IsNil, 0, failure);
            owner.instructions.WriteByte(Return);
            Mark(bad);
            owner.EmitLine(check.SourceLine == 0 ? location : new BeamSourceLocation(check.PreprocessorFile ?? location.File, check.SourceLine));
            owner.Op(BadMatch, XRegisterTag, 2);

            return true;
        }

        private void EmitSavedConsResult()
        {
            EmitOwnedRecordHeap(2, 1);
            EmitFormatCons(
                YRegisterTag,
                0,
                XRegisterTag,
                0,
                0
            );
            owner.EmitFrameReturn(1);
        }

        private sealed record InterpolatedParts(List<(Term Literal, int Line, int Insert)> Parts, Term End);

        private static InterpolatedParts? ReadInterpolatedParts(Expr expression, Erlang.Pattern.Variable token)
        {
            var parts = new List<(Term, int, int)>();
            while (expression is Expr.Binary
                {
                    Operator: ErlangOperators.Append, Left: var literal, Right: Expr.Binary
                    {
                        Operator: ErlangOperators.Append, Left: Expr.Variable name, Right: var rest
                    } insert
                } append)
            {
                if (!TryFoldSourceConstant(literal, out var value) || name.Name != token.Name)
                {
                    return null;
                }

                parts.Add((value, append.SourceLine, insert.SourceLine));
                expression = rest;
            }

            return parts.Count != 0 && TryFoldSourceConstant(expression, out var end) ? new(parts, end) : null;
        }

        private static Term[]? ReadShortFormatPrefix(Term list)
        {
            var items = new List<Term>();
            while (list is Cons cell)
            {
                items.Add(cell.Head);
                list = cell.Tail;
            }

            return list is Nil && items.Count is >= 1 and <= 4 ? items.ToArray() : null;
        }

        private void EmitFormatPrefix(Term[] prefix, int target, int targetTag = XRegisterTag)
        {
            for (int index = prefix.Length - 1; index >= 0; index--)
            {
                owner.instructions.WriteByte(PutList);
                owner.LiteralOperand(prefix[index]);
                owner.Operand(XRegisterTag, 0);
                owner.Operand(index == 0 ? targetTag : XRegisterTag, index == 0 ? target : 0);
            }
        }

        private sealed record ConsFormatRow(
            int Width,
            Term? Literal,
            InterpolatedParts? Format,
            Expr.Call Recur
        );

        private ConsFormatRow? ReadConsFormatRow(Clause row, FunctionDefinition function)
        {
            if (row is not
                {
                    Guard: null, Patterns: [Erlang.Pattern.List { Items: [var item], Tail: Erlang.Pattern.Variable tail }, ..],
                    Body: Expr.List
                    {
                        Items: [Expr.Tuple { Items: [var text, Expr.List { Tail: null } values] }],
                        Tail: Expr.Call { Module: null, DynamicRemote: false } recur
                    }
                }
                || recur.Function != function.Name || !entries.ContainsKey((function.Name, function.Arity))
                || row.Patterns.Skip(1).Any(extra => extra is not Erlang.Pattern.Variable))
            {
                return null;
            }

            var extras = row.Patterns.Skip(1).Cast<Erlang.Pattern.Variable>().ToArray();
            IReadOnlyList<Erlang.Pattern> fields = item is Erlang.Pattern.Tuple tuple ? tuple.Items : [item];
            if (fields.Count == 0 || fields.Count >= FirstReservedXRegister || fields.Any(field => field is not Erlang.Pattern.Variable)
                || !DistinctBindings([tail, .. fields.Cast<Erlang.Pattern.Variable>(), .. extras])
                || !MatchesVariables(values.Items, fields.Cast<Erlang.Pattern.Variable>().ToArray())
                || !MatchesVariables(recur.Arguments, [tail, .. extras]))
            {
                return null;
            }

            int width = item is Erlang.Pattern.Tuple ? fields.Count : 0;
            if (extras.Length == 0)
            {
                return TryFoldSourceConstant(text, out var literal) ? new(
                    width,
                    literal,
                    null,
                    recur
                ) : null;
            }

            if (ReadInterpolatedParts(text, extras[0]) is not { } plan
                || plan.Parts.Skip(1).Any(part => ReadShortFormatPrefix(part.Literal) is null))
            {
                return null;
            }

            return new(
                width,
                null,
                plan,
                recur
            );
        }

        private bool TryEmitConsRows(FunctionDefinition function, int failure)
        {
            if (function.Clauses is not [var first, var second, { Guard: null, Body: var done } empty]
                || !IsNilExpression(done) || ReadClosedListPattern(empty.Patterns[0]) is not Nil
                || empty.Patterns.Skip(1).Any(item => item is not Erlang.Pattern.Variable)
                || ReadConsFormatRow(first, function) is not { Width: > 0 } tuple
                || ReadConsFormatRow(second, function) is not { Width: 0 } scalar)
            {
                return false;
            }

            int other = Label();
            int nil = Label();
            int head = function.Arity;
            EmitProjectList(
                0,
                head,
                0,
                nil
            );
            EmitTupleArityGuard(head, tuple.Width, other);
            EmitRow(tuple);
            Mark(other);
            EmitRow(scalar);
            Mark(nil);
            EmitProjectionTest(IsNil, 0, failure);
            owner.instructions.WriteByte(Return);

            return true;

            void EmitRow(ConsFormatRow row)
            {
                var at = location;
                EmitFrameAllocation(head + 1, row.Format is null ? 1 : 3);
                SaveOutgoingX(head, 0);
                if (row.Format is { } plan)
                {
                    SaveOutgoingX(0, 1);
                    SaveOutgoingX(1, 2);
                    owner.MoveToX0(XRegisterTag, 1);
                    owner.EmitConstant(plan.End, 1);
                    for (int index = plan.Parts.Count - 1; index >= 0; index--)
                    {
                        var part = plan.Parts[index];
                        owner.EmitArithmeticLine(part.Insert, ref at);
                        EmitAppend();
                        if (index != 0)
                        {
                            var prefix = ReadShortFormatPrefix(part.Literal)!;
                            EmitOwnedRecordHeap(2 * prefix.Length, 1);
                            EmitFormatPrefix(prefix, 1);
                            ReloadOutgoingY(2, 0);
                        }
                        else
                        {
                            owner.MoveRegister(
                                XRegisterTag,
                                0,
                                XRegisterTag,
                                1
                            );
                            owner.EmitConstant(part.Literal, 0);
                            owner.EmitArithmeticLine(part.Line, ref at);
                            EmitAppend();
                        }
                    }

                    ReloadOutgoingY(1, 2);
                    ReloadOutgoingY(2, 1);
                    SaveOutgoingX(0, 2);
                    owner.MoveRegister(
                        YRegisterTag,
                        0,
                        YRegisterTag,
                        1
                    );
                    EmitRangeTrim(1, 2);
                    owner.MoveToX0(XRegisterTag, 2);
                }

                EmitBranchCall(row.Recur, at);
                EmitOwnedRecordHeap(5 + 2 * Math.Max(1, row.Width), 1);
                if (row.Width != 0)
                {
                    for (int index = 0; index < row.Width; index++)
                    {
                        owner.EmitTuplePart(
                            0,
                            index,
                            index + 1,
                            YRegisterTag
                        );
                    }

                    for (int index = row.Width; index > 0; index--)
                    {
                        EmitFormatCons(
                            XRegisterTag,
                            index,
                            index == row.Width ? null : XRegisterTag,
                            index + 1,
                            index
                        );
                    }
                }
                else
                {
                    EmitFormatCons(
                        YRegisterTag,
                        0,
                        null,
                        0,
                        1
                    );
                }

                owner.EmitTupleHeader(XRegisterTag, 2, 1);
                if (row.Literal is { } literal)
                {
                    owner.LiteralOperand(literal);
                }
                else
                {
                    owner.Operand(YRegisterTag, 1);
                }

                owner.Operand(XRegisterTag, 1);
                EmitFormatCons(
                    XRegisterTag,
                    1,
                    XRegisterTag,
                    0,
                    0
                );
                owner.EmitFrameReturn(row.Format is null ? 1 : 2);
            }
        }

        private bool TryEmitSavedProductFormat(FunctionDefinition function, int failure)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Tuple
                    {
                        Items: [Erlang.Pattern.Tuple left, Erlang.Pattern.Tuple right]
                    } product, Erlang.Pattern.Variable title, Erlang.Pattern.Variable suffix, ..],
                    Body: Expr.Call { Arguments: [var text, Expr.List { Items: [.., Expr.Variable last] } arguments] } render
                } row]
                || suffix.Name != last.Name || row.Patterns.Skip(1).Any(item => item is not Erlang.Pattern.Variable)
                || left.Items.Concat(right.Items).Any(item => item is not Erlang.Pattern.Variable)
                || !DistinctBindings(row.Patterns.Skip(1).Concat(left.Items).Concat(right.Items).Cast<Erlang.Pattern.Variable>().ToArray()))
            {
                return false;
            }

            // Drop the extra suffix for the shared product matcher. Restore
            // it explicitly as the last list cell once the conversions return.
            var plain = row with
            {
                Patterns = [title, product, new Erlang.Pattern.Variable(VariableScopeNames.Wildcard)],
                Body = render with
                {
                    Arguments = [new Expr.Literal(Nil.Value), arguments with { Items = arguments.Items.SkipLast(1).ToArray() }]
                }
            };
            if (ReadProductFormat(plain) is not { } plan)
            {
                return false;
            }

            Term? format = null;
            Term[]? prefix = null;
            InterpolatedParts? interpolation = null;
            if (function.Arity == 4)
            {
                interpolation = ReadInterpolatedParts(text, (Erlang.Pattern.Variable)row.Patterns[3]);
                if (interpolation is not { Parts.Count: 1 } || (prefix = ReadShortFormatPrefix(interpolation.Parts[0].Literal)) is null)
                {
                    return false;
                }
            }
            else if (!TryFoldSourceConstant(text, out format))
            {
                return false;
            }

            int converted = plan.Items[Enumerable.Range(0, plan.Left).Single(index => arguments.Items[index + 1] is Expr.Call)];
            int input = function.Arity;
            int formatSlot = plan.Right - 1;
            int leftSlot = formatSlot + (prefix is null ? 0 : 1);
            int rightSlot = leftSlot + 1;
            int slots = rightSlot + 3;
            EmitTupleArityGuard(0, 2, failure);
            owner.EmitTuplePart(0, 0, input);
            EmitTupleArityGuard(input, plan.Left, failure);
            owner.EmitTuplePart(0, 1, input + 1);
            EmitTupleArityGuard(input + 1, plan.Right, failure);
            EmitFrameAllocation(input + 2, slots);
            EmitFrameInitialization(0, leftSlot);
            SaveOutgoingX(input, leftSlot);
            SaveOutgoingX(input + 1, rightSlot);
            SaveOutgoingX(2, slots - 2);
            SaveOutgoingX(1, slots - 1);
            var at = location;
            if (prefix is not null)
            {
                owner.EmitConstant(interpolation!.End, 1);
                owner.MoveToX0(XRegisterTag, 3);
                owner.EmitArithmeticLine(interpolation.Parts[0].Insert, ref at);
                EmitAppend();
                EmitOwnedRecordHeap(prefix.Length * 2, 1);
                EmitFormatPrefix(prefix, formatSlot, YRegisterTag);
                owner.EmitTuplePart(
                    leftSlot,
                    converted,
                    0,
                    YRegisterTag
                );
            }
            else
            {
                owner.EmitTuplePart(input, converted, 0);
            }

            at = EmitBranchCall(plan.Calls[0], at);
            var sources = new Dictionary<int, (int Tag, int Index)>();
            int prior = converted;
            for (int index = 0; index < plan.Right; index++)
            {
                owner.EmitTuplePart(
                    rightSlot,
                    index,
                    1,
                    YRegisterTag
                );
                int nextSlot = index + 1 == plan.Right ? rightSlot : plan.Right - 2 - index;
                SaveOutgoingX(0, nextSlot);
                sources.Add(prior, (YRegisterTag, nextSlot));
                owner.MoveToX0(XRegisterTag, 1);
                prior = plan.Left + index;
                at = EmitBranchCall(plan.Calls[index + 1], at);
            }

            EmitOwnedRecordHeap(2 * arguments.Items.Count, 1);
            int register = 1;
            for (int field = 0; field < plan.Left; field++)
            {
                if (field != converted)
                {
                    owner.EmitTuplePart(
                        leftSlot,
                        field,
                        register,
                        YRegisterTag
                    );
                    sources.Add(field, (XRegisterTag, register++));
                }
            }

            EmitFormatCons(
                YRegisterTag,
                slots - 2,
                null,
                0,
                register
            );
            EmitFormatCons(
                XRegisterTag,
                0,
                XRegisterTag,
                register,
                0
            );
            foreach (int field in plan.Items.SkipLast(1).Reverse())
            {
                var operand = sources[field];
                EmitFormatCons(
                    operand.Tag,
                    operand.Index,
                    XRegisterTag,
                    0,
                    0
                );
            }

            EmitFormatCons(
                YRegisterTag,
                slots - 1,
                XRegisterTag,
                0,
                1
            );
            if (format is not null)
            {
                owner.EmitConstant(format, 0);
            }
            else
            {
                ReloadOutgoingY(formatSlot, 0);
            }

            EmitBranchTail(render, slots, at);

            return true;
        }

        private bool TryEmitInterpolatedTerm(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: var guard, Patterns: [Erlang.Pattern.Variable input, Erlang.Pattern.Variable token],
                    Body: Expr.Case
                    {
                        Value: Expr.Call { Arguments: [Expr.Call outer] } test,
                        Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom yes }],
                            Body: var success
                        },
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom no }],
                            Body: Expr.Call alternate
                        }]
                    } choice
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable value, Erlang.Pattern.Variable option],
                    Body: var other
                }]
                || !DistinctBindings(input, token) || !DistinctBindings(value, option)
                || !IsUnaryEntryTest(guard, AutoImportNames.IsList, input) || !MatchesVariables(outer.Arguments, input)
                || !TryResolveOrdinaryCallTarget(outer, out _) || !TryResolveOrdinaryCallTarget(test, out _)
                || !MatchesVariables(alternate.Arguments, input, token) || !TryResolveOrdinaryCallTarget(alternate, out _)
                || yes.Equals(no) || ReadTemplate(success, input, token) is not { } match
                || ReadTemplate(other, value, option) is not { } fallback)
            {
                return false;
            }

            int accepted = Label();
            int rejected = Label();
            int ordinary = Label();
            int invalid = Label();
            EmitProjectionTest(IsList, 0, ordinary);
            EmitFrameAllocation(2, 2);
            SaveOutgoingX(1, 0);
            SaveOutgoingX(0, 1);
            var at = EmitBranchCall(outer, location);
            at = EmitBranchCall(test, at);
            EmitLiteralBranches(
                0,
                invalid,
                (no, rejected),
                (yes, accepted)
            );
            Mark(accepted);
            owner.EmitConstant(match.End, 1);
            ReloadOutgoingY(0, 0);
            EmitRangeTrim(1, 1);
            EmitTemplate(match, at);
            Mark(rejected);
            ReloadOutgoingY(0, 1);
            ReloadOutgoingY(1, 0);
            EmitBranchTail(alternate, 2, at);
            Mark(ordinary);
            EmitFrameAllocation(2, 1);
            SaveOutgoingX(0, 0);
            owner.MoveToX0(XRegisterTag, 1);
            owner.EmitConstant(fallback.End, 1);
            EmitTemplate(fallback, location);
            EmitBooleanCaseFailure(invalid, CaseSourceLocation(choice));

            return true;

            static InterpolatedParts? ReadTemplate(Expr expression, Erlang.Pattern.Variable term, Erlang.Pattern.Variable marker)
            {
                if (expression is Expr.List
                    {
                        Tail: null, Items: [Expr.Tuple
                        {
                            Items: [var text, Expr.List { Tail: null, Items: [Expr.Variable stored] }]
                        }]
                    }
                    && term.Name == stored.Name && ReadInterpolatedParts(text, marker) is { Parts.Count: 1 } plan
                    && ReadShortFormatPrefix(plan.Parts[0].Literal) is not null)
                {
                    return plan;
                }

                return null;
            }

            void EmitTemplate(InterpolatedParts plan, BeamSourceLocation previous)
            {
                var prefix = ReadShortFormatPrefix(plan.Parts[0].Literal)!;
                owner.EmitArithmeticLine(plan.Parts[0].Insert, ref previous);
                EmitAppend();
                EmitOwnedRecordHeap(prefix.Length * 2 + 7, 1);
                EmitFormatPrefix(prefix, 0);
                EmitFormatCons(
                    YRegisterTag,
                    0,
                    null,
                    0,
                    1
                );
                owner.EmitTagMatchTuple(0, (XRegisterTag, 0), (XRegisterTag, 1));
                EmitFormatCons(
                    XRegisterTag,
                    0,
                    null,
                    0,
                    0
                );
                owner.EmitFrameReturn(1);
            }
        }
    }
}
