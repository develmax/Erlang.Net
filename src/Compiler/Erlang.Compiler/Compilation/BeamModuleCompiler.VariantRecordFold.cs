using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // Follow all local inputs of a record fold and all successful returns.
        // Each recursive edge is a constraint, not evidence of a concrete value.
        // The union requires a real atom and a finite integer interval at its leaves.
        private sealed record FoldRecordType(Atom Tag, int Arity);

        private sealed class FoldValueDomain
        {
            internal bool HasAtom { get; set; }
            internal long Lower { get; set; } = long.MaxValue;
            internal long Upper { get; set; } = long.MinValue;

            internal bool Include(Term value)
            {
                if (value is Atom)
                {
                    HasAtom = true;

                    return true;
                }

                if (value is Integer number && number.Value >= long.MinValue && number.Value <= long.MaxValue)
                {
                    Lower = Math.Min(Lower, (long)number.Value);
                    Upper = Math.Max(Upper, (long)number.Value);

                    return true;
                }

                return false;
            }
        }

        private static Expr.Tuple? ReadFoldTuple(Expr value) => value switch
        {
            Expr.Tuple tuple => tuple,
            Expr.RecordConstruction record => RecordExpressions.Create(record),
            _ => null
        };

        private static IEnumerable<Expr> FoldConjuncts(Expr guard)
        {
            if (guard is Expr.Binary { Operator: ErlangOperators.AndAlso, Left: var left, Right: var right })
            {
                return FoldConjuncts(left).Concat(FoldConjuncts(right));
            }

            return [guard];
        }

        private (long Lower, long Upper)? ReadBoundedField(Expr? guard, Erlang.Pattern.Variable variable)
        {
            if (guard is null || FoldConjuncts(guard).ToArray() is not [
                var integer,
                Expr.Binary
                {
                    Operator: ErlangOperators.Greater, Left: Expr.Variable first, Right: Expr.Literal { Value: Integer lower }
                },
                Expr.Binary
                {
                    Operator: ErlangOperators.LessOrEqual, Left: Expr.Variable second, Right: Expr.Literal { Value: Integer upper }
                }]
                || !IsUnaryEntryTest(integer, AutoImportNames.IsInteger, variable)
                || first.Name != variable.Name || second.Name != variable.Name || IsWildcard(variable)
                || lower.Value < long.MinValue || upper.Value > long.MaxValue || lower.Value >= upper.Value)
            {
                return null;
            }

            return ((long)lower.Value + 1, (long)upper.Value);
        }

        private FoldValueDomain? ReadFoldDomain(FunctionDefinition function, int position, FoldRecordType? expected = null)
        {
            var visited = new HashSet<(string Name, int Arity, int Position, FoldRecordType? Shape)>();
            var domain = new FoldValueDomain();
            if (!(position < 0 ? Result(function, expected) : Input(function, position, expected)) || !domain.HasAtom || domain.Lower > domain.Upper)
            {
                return null;
            }

            return domain;

            bool Input(FunctionDefinition target, int index, FoldRecordType? shape)
            {
                if (!visited.Add((target.Name, target.Arity, index, shape)))
                {
                    return true;
                }

                return !owner.IsDeclaredNative((target.Name, target.Arity)) && !target.IsInlineFailure
                    && HasOnlyLocalCalls(
                        target,
                        target.Arity,
                        (caller, site) =>
                    {
                        bool found = false;
                        foreach (var clause in caller.Clauses)
                        {
                            if (!LocalFunctionEntries.ClauseExpressions([clause]).SelectMany(LocalFunctionEntries.Walk)
                                .Any(node => ReferenceEquals(node, site)))
                            {
                                continue;
                            }

                            // Follow only top-level ordered bindings. Calls in a closure,
                            // a guard or a branch need the corresponding lexical scope.
                            Expr body = clause.Body is Expr.Try attempt ? attempt.Body : clause.Body;
                            IReadOnlyList<Expr> items = body is Expr.Sequence block ? block.Items : [body];
                            int offset = -1;
                            for (int i = 0; i < items.Count; i++)
                            {
                                if (ReferenceEquals(items[i], site) || items[i] is Expr.Match match && ReferenceEquals(match.Value, site))
                                {
                                    if (offset >= 0)
                                    {
                                        return false;
                                    }

                                    offset = i;
                                }
                            }

                            if (offset < 0 || !Value(
                                caller,
                                clause,
                                site.Arguments[index],
                                items.Take(offset).ToArray(),
                                shape
                            ))
                            {
                                return false;
                            }

                            found = true;
                        }

                        return found;
                    }
                    );
            }

            bool Result(FunctionDefinition target, FoldRecordType? shape)
            {
                if (!visited.Add((target.Name, target.Arity, -1, shape)))
                {
                    return true;
                }

                if (owner.IsDeclaredNative((target.Name, target.Arity)) || target.IsInlineFailure)
                {
                    return false;
                }

                foreach (var row in target.Clauses)
                {
                    IReadOnlyList<Expr> items = row.Body is Expr.Sequence sequence ? sequence.Items : [row.Body];
                    if (items[^1] is Expr.Call { Function: AutoImportNames.Throw, Arguments.Count: 1 } thrown
                        && owner.ResolvesErlangBif(thrown))
                    {
                        continue;
                    }

                    if (!Value(
                        target,
                        row,
                        items[^1],
                        items.SkipLast(1).ToArray(),
                        shape
                    ))
                    {
                        return false;
                    }
                }

                return true;
            }

            bool Value(
                FunctionDefinition parent,
                Clause row,
                Expr expression,
                IReadOnlyList<Expr> previous,
                FoldRecordType? shape
            )
            {
                if (expression is Expr.Call { Module: null, DynamicRemote: false } call)
                {
                    return localFunctions.TryGetValue((call.Function, call.Arguments.Count), out var definition)
                        && Result(definition, shape);
                }

                if (expression is Expr.RecordAccess field && shape is null)
                {
                    return Value(
                        parent,
                        row,
                        field.Value,
                        previous,
                        new(Term.A(field.Name), field.Arity)
                    );
                }

                if (expression is Expr.Variable variable)
                {
                    if (variable.Name == VariableScopeNames.Wildcard)
                    {
                        return false;
                    }

                    for (int index = 0; index < row.Patterns.Count; index++)
                    {
                        if (row.Patterns[index] is Erlang.Pattern.Variable input && input.Name == variable.Name)
                        {
                            return Input(parent, index, shape);
                        }

                        if (shape is null && row.Patterns[index] is AliasPattern alias
                            && (alias.Left as Erlang.Pattern.Variable ?? alias.Right as Erlang.Pattern.Variable)?.Name == variable.Name
                            && (alias.Left as Erlang.Pattern.Literal ?? alias.Right as Erlang.Pattern.Literal) is { } pinned)
                        {
                            return domain.Include(pinned.Value);
                        }
                    }

                    for (int index = 0; index < previous.Count; index++)
                    {
                        if (previous[index] is not Expr.Match binding)
                        {
                            continue;
                        }

                        if (binding.Pattern is Erlang.Pattern.Variable name && name.Name == variable.Name)
                        {
                            return Value(
                                parent,
                                row,
                                binding.Value,
                                previous.Take(index).ToArray(),
                                shape
                            );
                        }

                        if (shape is null && binding.Pattern is Erlang.Pattern.Tuple
                            {
                                Items: [Erlang.Pattern.Literal { Value: Atom tag }, ..]
                            } tuple && tuple.Items.Skip(1).Any(member => member is Erlang.Pattern.Variable found && found.Name == variable.Name))
                        {
                            return Value(
                                parent,
                                row,
                                binding.Value,
                                previous.Take(index).ToArray(),
                                new(tag, tuple.Items.Count)
                            );
                        }
                    }

                    if (shape is null && ReadBoundedField(row.Guard, new(variable.Name)) is { } bounds)
                    {
                        domain.Lower = Math.Min(domain.Lower, bounds.Lower);
                        domain.Upper = Math.Max(domain.Upper, bounds.Upper);

                        return true;
                    }

                    return false;
                }

                if (shape is not null && ReadFoldTuple(expression) is { } record)
                {
                    return record.Items.Count == shape.Arity && record.Items[0] is Expr.Literal first && shape.Tag.Equals(first.Value)
                        && record.Items.Skip(1).All(field => Value(
                            parent,
                            row,
                            field,
                            previous,
                            null
                        ));
                }

                if (!TryFoldSourceConstant(expression, out var literal))
                {
                    return false;
                }

                return shape is null ? domain.Include(literal)
                    : literal is TupleTerm data && data.Items.Count == shape.Arity
                    && shape.Tag.Equals(data.Items[0]) && data.Items.Skip(1).All(domain.Include);
            }
        }

        private void EmitFoldOperand(int input, FoldValueDomain domain) =>
            owner.EmitTypedRegister(
                input,
                AtomTypeBits | IntegerTypeBits,
                domain.Lower,
                domain.Upper
            );

        private bool TryEmitVariantRecordFold(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null
                || function.IsInlineFailure || owner.IsDeclaredNative((function.Name, function.Arity)))
            {
                return false;
            }

            return function.Arity switch
            {
                1 => TryEmitAtomRecordTable(function) || TryEmitFoldSentinel(function),
                2 => TryEmitValidatedCases(function) || TryEmitFieldFold(function) || TryEmitFoldProjection(function),
                3 => TryEmitCompatibleField(function) || TryEmitForwardedValidation(function),
                _ => function.Arity > 3 && TryEmitOrderedDefaults(function)
            };
        }

        private bool TryEmitAtomRecordTable(FunctionDefinition function)
        {
            if (function.Clauses.Count < 5 || function.Clauses[^1] is not
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input], Body: var other
                }
                || ReadNestedRaise(other, input) is not { } failure)
            {
                return false;
            }

            var tuples = function.Clauses.SkipLast(1).Where(row => row.Patterns[0] is Erlang.Pattern.Tuple).ToArray();
            if (tuples is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Tuple
                    {
                        Items: [Erlang.Pattern.Literal { Value: Atom key }, Erlang.Pattern.Literal { Value: Atom sentinel }]
                    }], Body: var defaultValue
                },
                {
                    Guard: var guard, Patterns: [Erlang.Pattern.Tuple
                    {
                        Items: [Erlang.Pattern.Literal { Value: Atom repeated }, Erlang.Pattern.Variable field]
                    }], Body: var dynamicValue
                }]
                || !key.Equals(repeated) || ReadBoundedField(guard, field) is not { } bounds
                || !TryFoldSourceConstant(ReadFoldTuple(defaultValue) ?? defaultValue, out var initial)
                || ReadFoldTuple(dynamicValue) is not { } record || record.Items.Count == 0
                || !record.Items.All(item => item is Expr.Literal || item is Expr.Variable variable && variable.Name == field.Name))
            {
                return false;
            }

            var cases = new Dictionary<Atom, Term>();
            foreach (var row in function.Clauses.SkipLast(1))
            {
                if (row.Patterns[0] is Erlang.Pattern.Tuple)
                {
                    continue;
                }

                if (row is not { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom tag }] }
                    || !TryFoldSourceConstant(ReadFoldTuple(row.Body) ?? row.Body, out var constant) || !cases.TryAdd(tag, constant))
                {
                    return false;
                }
            }

            int integer = Label();
            int atom = Label();
            var labels = new Dictionary<Term, int>();
            foreach (var item in cases.OrderByDescending(item => item.Key,
                Comparer<Atom>.Create((left, right) => TermOrder.Compare(left, right, exact: true))))
            {
                if (!labels.ContainsKey(item.Value))
                {
                    labels.Add(item.Value, Label());
                }
            }

            int reject = Label();
            EmitCheckedPairSelector(key, atom, reject);
            owner.EmitTuplePart(0, 1, 1);
            owner.EmitAtomTest(1, sentinel.Name, integer);
            owner.EmitLiteralReturn(initial);

            Mark(integer);
            EmitProjectionTest(IsInteger, 1, reject);
            owner.Op(IsGreaterOrEqual, LabelTag, reject);
            owner.EmitTypedRegister(1, IntegerTypeBits);
            owner.LiteralOperand(Term.I(bounds.Lower));
            owner.Op(IsGreaterOrEqual, LabelTag, reject);
            owner.LiteralOperand(Term.I(bounds.Upper));
            owner.EmitTypedRegister(1, IntegerTypeBits, lower: bounds.Lower);
            EmitOwnedRecordHeap(record.Items.Count + 1, 2);
            owner.EmitTupleHeader(XRegisterTag, record.Items.Count, 0);
            foreach (var item in record.Items)
            {
                if (item is Expr.Literal literal)
                {
                    owner.LiteralOperand(literal.Value);
                }
                else
                {
                    owner.Operand(XRegisterTag, 1);
                }
            }

            owner.instructions.WriteByte(Return);
            Mark(atom);
            EmitLiteralBranches(0, reject, cases.Select(item => ((Term)item.Key, labels[item.Value])).ToArray());
            foreach (var (value, label) in labels.OrderBy(pair => pair.Value))
            {
                Mark(label);
                owner.EmitLiteralReturn(value);
            }

            Mark(reject);
            EmitOwnedRecordHeap(6, 1);
            EmitWrappingPair(failure.Inner, 0);
            owner.EmitTupleHeader(XRegisterTag, 2, 1);
            owner.LiteralOperand(failure.Outer);
            owner.Operand(XRegisterTag, 0);
            owner.EmitConstant(Nil.Value, 2);
            owner.EmitConstant(Term.A(ErlangExceptionClasses.Throw), 0);
            EmitPreparedTail(failure.Raise, location);

            return true;
        }

        private void EmitFoldRejection(Expr.Call raised, Term reason)
        {
            owner.EmitConstant(reason, 1);
            owner.EmitConstant(Nil.Value, 2);
            owner.EmitConstant(Term.A(ErlangExceptionClasses.Throw), 0);
            EmitPreparedTail(raised, location);
        }

        private bool TryEmitFoldSentinel(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom sentinel }], Body: Expr.Literal value
                },
                { Guard: null, Patterns: [Erlang.Pattern.Variable], Body: Expr.Call { Arguments: [var reason] } reject }]
                || !TryFoldSourceConstant(reason, out var error) || ReadStackFreeThrow(reject, requireCallerHandler: true) is not { } raised
                || ReadFoldDomain(function, 0) is not { } domain)
            {
                return false;
            }

            int bad = Label();
            owner.Op(ExactEqualTest, LabelTag, bad);
            EmitFoldOperand(0, domain);
            owner.LiteralOperand(sentinel);
            owner.EmitLiteralReturn(value.Value);
            Mark(bad);
            EmitFoldRejection(raised, error);

            return true;
        }

        private bool TryEmitValidatedCases(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable primary, Erlang.Pattern.Variable secondary],
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Case
                        {
                            Value: Expr.Variable a, Clauses: [..,
                            { Guard: null, Patterns: [var rest], Body: Expr.Call { Arguments: [var first] } invalid }]
                        } choice,
                            Expr.Case
                        {
                            Value: Expr.Variable b, Clauses: [
                            { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom sentinel }], Body: Expr.Literal value },
                            { Guard: null, Patterns: [var ignored], Body: Expr.Call { Arguments: [var last] } reject }]
                        }]
                    }
                }]
                || !DistinctBindings(primary, secondary) || a.Name != primary.Name || b.Name != secondary.Name
                || !IsWildcard(rest) || !IsWildcard(ignored) || !TryFoldSourceConstant(first, out var initialError)
                || !TryFoldSourceConstant(last, out var finalError)
                || ReadStackFreeThrow(invalid, requireCallerHandler: true) is not { } firstRaise
                || ReadStackFreeThrow(reject, requireCallerHandler: true) is not { } finalRaise)
            {
                return false;
            }

            var atoms = new HashSet<Atom>();
            var tuples = new HashSet<Atom>();
            Atom? common = null;
            foreach (var row in choice.Clauses.SkipLast(1))
            {
                if (row is not { Guard: null, Body: Expr.Literal })
                {
                    return false;
                }

                if (row.Patterns is [Erlang.Pattern.Literal { Value: Atom tag }])
                {
                    atoms.Add(tag);
                }
                else if (row.Patterns is [Erlang.Pattern.Tuple
                {
                    Items: [Erlang.Pattern.Literal { Value: Atom key }, var wildcard, Erlang.Pattern.Literal { Value: Atom field }]
                }] && IsWildcard(wildcard) && (common is null || common.Equals(field)))
                {
                    common = field;
                    tuples.Add(key);
                }
                else
                {
                    return false;
                }
            }

            if (atoms.Count < 2 || tuples.Count < 2 || ReadFoldDomain(function, 1) is not { } domain)
            {
                return false;
            }

            int match = Label();
            int scalar = Label();
            int next = Label();
            int failed = Label();
            int bad = Label();
            EmitProjectionTest(IsTuple, 0, scalar);
            owner.Op(TestArity, LabelTag, bad);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 3);
            owner.EmitTuplePart(0, 0, 2);
            EmitLiteralBranches(2, bad, tuples.Select(tag => ((Term)tag, match)).ToArray());
            Mark(match);
            owner.EmitTuplePart(0, 2, 0);
            EmitConfigurationAtomTest(common!, bad);
            JumpTo(next);
            Mark(scalar);
            EmitLiteralBranches(0, bad, atoms.Select(tag => ((Term)tag, next)).ToArray());
            Mark(next);
            owner.Op(ExactEqualTest, LabelTag, failed);
            EmitFoldOperand(1, domain);
            owner.LiteralOperand(sentinel);
            owner.EmitLiteralReturn(value.Value);
            Mark(failed);
            EmitFoldRejection(finalRaise, finalError);
            Mark(bad);
            EmitFoldRejection(firstRaise, initialError);

            return true;
        }

        private bool TryEmitForwardedValidation(FunctionDefinition function)
        {
            if (function.Clauses.Count < 3 || function.Clauses[^1] is not
                {
                    Guard: null, Body: Expr.Literal value
                } fallback || !HasUnconditionalParameters(fallback))
            {
                return false;
            }

            var tags = new HashSet<Atom>();
            Expr.Call? target = null;
            foreach (var row in function.Clauses.SkipLast(1))
            {
                if (row is not
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable first,
                            Erlang.Pattern.Variable second],
                        Body: Expr.Call { Module: null, DynamicRemote: false } call
                    }
                    || !DistinctBindings(first, second) || !MatchesVariables(call.Arguments, first, second)
                    || !entries.ContainsKey((call.Function, 2)) || target is not null && target.Function != call.Function)
                {
                    return false;
                }

                tags.Add(tag);
                target = call;
            }

            if (tags.Count < 2 || ReadFoldDomain(function, 0) is not { } domain)
            {
                return false;
            }

            int matched = Label();
            int other = Label();
            owner.instructions.WriteByte(SelectValue);
            EmitFoldOperand(0, domain);
            owner.EmitMembershipSelectTable(
                other,
                tags.OrderBy(tag => tag, Comparer<Atom>.Create(
                (a, b) => TermOrder.Compare(a, b, exact: true))).Select(tag => ((Term)tag, matched)).ToArray()
            );
            Mark(matched);
            owner.EmitOrderedTailMoves([(0, 1), (1, 2)], []);
            EmitPreparedTail(target!, location);
            Mark(other);
            owner.EmitLiteralReturn(value.Value);

            return true;
        }

        private bool TryEmitFieldFold(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable left, Erlang.Pattern.Variable right],
                    Body: Expr.Sequence { Items: [.., var value] } body
                }]
                || body.Items.Count < 4 || !DistinctBindings(left, right)
                || ReadFoldTuple(value) is not { Items: [Expr.Literal { Value: Atom tag }, ..] } tuple
                || tuple.Items.Count != body.Items.Count || tuple.Items.Skip(1).Any(field => field is not Expr.Variable))
            {
                return false;
            }

            var steps = new List<(string Name, Expr.RecordAccess Left, Expr.RecordAccess Right, Term Key, Expr.Call Call)>();
            var names = new HashSet<string> { left.Name, right.Name };
            foreach (var stage in body.Items.SkipLast(1))
            {
                if (stage is not Expr.Match
                    {
                        Pattern: Erlang.Pattern.Variable target,
                        Value: Expr.Call
                        {
                            Arguments: [
                                Expr.RecordAccess { Value: Expr.Variable first } a,
                                Expr.RecordAccess { Value: Expr.Variable second } b,
                                Expr.Literal key]
                        } combine
                    }
                    || IsWildcard(target) || !names.Add(target.Name) || !TryResolveOrdinaryCallTarget(combine, out _)
                    || first.Name != left.Name || second.Name != right.Name || a.Name != tag.Name || b.Name != tag.Name
                    || a.Arity != tuple.Items.Count || b.Arity != tuple.Items.Count)
                {
                    return false;
                }

                steps.Add((target.Name, a, b, key.Value, combine));
            }

            int[] order = tuple.Items.Skip(1).Cast<Expr.Variable>().Select(field => steps.FindIndex(step => step.Name == field.Name)).ToArray();
            if (order.Any(index => index < 0) || order.Distinct().Count() != order.Length
                || ReadFoldDomain(function, 0, new(tag, tuple.Items.Count)) is null
                || ReadFoldDomain(function, 1, new(tag, tuple.Items.Count)) is null)
            {
                return false;
            }

            // The two original tuples remain live through the final projections.
            // Only then can their slots be reused for the last two saved results.
            int slots = steps.Count;
            var saved = new int[slots - 1];
            EmitFrameAllocation(2, slots);
            EmitFrameInitialization(0, slots - 2);
            SaveOutgoingX(1, slots - 2);
            SaveOutgoingX(0, slots - 1);
            var at = location;
            for (int index = 0; index < slots; index++)
            {
                var step = steps[index];
                if (index == 0)
                {
                    owner.EmitTuplePart(1, step.Right.Index, 1);
                    owner.EmitTuplePart(0, step.Left.Index, 0);
                }
                else
                {
                    owner.EmitTuplePart(
                        slots - 2,
                        step.Right.Index,
                        1,
                        YRegisterTag
                    );
                    owner.EmitTuplePart(
                        slots - 1,
                        step.Left.Index,
                        2,
                        YRegisterTag
                    );
                    int slot = index == slots - 1 ? slots - 1 : slots - 2 - index;
                    SaveOutgoingX(0, slot);
                    saved[index - 1] = slot;
                    owner.MoveToX0(XRegisterTag, 2);
                }

                owner.EmitConstant(step.Key, 2);
                if (index == slots - 1)
                {
                    owner.MoveRegister(
                        YRegisterTag,
                        0,
                        YRegisterTag,
                        slots - 2
                    );
                    saved[slots - 3] = slots - 2;
                    EmitRangeTrim(1, slots - 1);
                }

                at = EmitBranchCall(step.Call, at);
            }

            EmitOwnedRecordHeap(tuple.Items.Count + 1, 1);
            owner.EmitTupleHeader(XRegisterTag, tuple.Items.Count, 0);
            owner.LiteralOperand(tag);
            foreach (int index in order)
            {
                if (index == slots - 1)
                {
                    owner.Operand(XRegisterTag, 0);
                }
                else
                {
                    owner.Operand(YRegisterTag, saved[index] - 1);
                }
            }

            owner.EmitFrameReturn(slots - 1);

            return true;
        }

        private bool TryEmitCompatibleField(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom a }, Erlang.Pattern.Variable first, var ignored],
                    Body: Expr.Variable one
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable second, Erlang.Pattern.Literal { Value: Atom b }, var unused],
                    Body: Expr.Variable two
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable same, Erlang.Pattern.Variable repeated, var wildcard],
                    Body: Expr.Variable three
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable left, Erlang.Pattern.Variable right, Erlang.Pattern.Variable detail],
                    Body: Expr.Call
                    {
                        Arguments: [Expr.Tuple
                        {
                            Items: [Expr.Literal outer, Expr.Tuple
                            {
                                Items: [Expr.Literal inner, Expr.Variable x, Expr.Variable y, Expr.Call convert]
                            }]
                        }]
                    } raise
                }]
                || IsWildcard(first) || IsWildcard(second) || IsWildcard(same)
                || !IsWildcard(ignored) || !IsWildcard(unused) || !IsWildcard(wildcard)
                || first.Name != one.Name || second.Name != two.Name || same.Name != repeated.Name || same.Name != three.Name
                || !DistinctBindings(left, right, detail) || x.Name != left.Name || y.Name != right.Name
                || !MatchesVariables(convert.Arguments, detail) || !TryResolveOrdinaryCallTarget(convert, out _)
                || ReadStackFreeThrow(raise, requireCallerHandler: true) is not { } raised
                || ReadFoldDomain(function, 0) is not { } leftDomain || ReadFoldDomain(function, 1) is not { } rightDomain)
            {
                return false;
            }

            int other = Label();
            int done = Label();
            int bad = Label();
            owner.Op(ExactEqualTest, LabelTag, other);
            EmitFoldOperand(0, leftDomain);
            owner.LiteralOperand(a);
            owner.MoveToX0(XRegisterTag, 1);
            owner.instructions.WriteByte(Return);
            Mark(other);
            owner.Op(ExactNotEqualTest, LabelTag, done);
            EmitFoldOperand(1, rightDomain);
            owner.LiteralOperand(b);
            owner.Op(ExactEqualTest, LabelTag, bad);
            EmitFoldOperand(1, rightDomain);
            EmitFoldOperand(0, leftDomain);
            Mark(done);
            owner.instructions.WriteByte(Return);
            Mark(bad);
            EmitFrameAllocation(3, 2);
            SaveOutgoingX(1, 0);
            SaveOutgoingX(0, 1);
            owner.MoveToX0(XRegisterTag, 2);
            var at = EmitBranchCall(convert, location);
            EmitOwnedRecordHeap(8, 1);
            owner.EmitTupleHeader(XRegisterTag, 4, 0);
            owner.LiteralOperand(inner.Value);
            owner.Operand(YRegisterTag, 1);
            owner.Operand(YRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            owner.EmitTupleHeader(XRegisterTag, 2, 1);
            owner.LiteralOperand(outer.Value);
            owner.Operand(XRegisterTag, 0);
            owner.EmitConstant(Nil.Value, 2);
            owner.EmitConstant(Term.A(ErlangExceptionClasses.Throw), 0);
            EmitBranchTail(raised, 2, at);

            return true;
        }

        private bool TryEmitFoldProjection(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable initial, Erlang.Pattern.Literal { Value: Atom marker }],
                    Body: Expr.Call { Module: null, DynamicRemote: false, Arguments: [Expr.Variable previous, var seed] } recur
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable argument, Erlang.Pattern.Variable input],
                    Body: Expr.Try
                    {
                        Body: Expr.Sequence
                        {
                            Items: [Expr.Match
                            {
                                Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom tag }, ..] } fields,
                                Value: Expr.Call { Module: null, DynamicRemote: false } producer
                            }, Expr.Call consume]
                        },
                        Clauses: [], After: null, Catches: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple
                            {
                                Items: [Erlang.Pattern.Literal { Value: Atom kind }, Erlang.Pattern.Variable reason, var stack]
                            }], Body: Expr.Variable result
                        }]
                    }
                }]
                || IsWildcard(initial) || previous.Name != initial.Name || !IsNilExpression(seed)
                || recur.Function != function.Name || !entries.ContainsKey((function.Name, 2))
                || !DistinctBindings(argument, input, reason) || !IsWildcard(stack) || result.Name != reason.Name
                || !MatchesVariables(producer.Arguments, input) || !entries.ContainsKey((producer.Function, 1))
                || !localFunctions.TryGetValue((producer.Function, 1), out var target)
                || fields.Items.Count < 3 || fields.Items.Count >= FirstReservedXRegister || !TryResolveOrdinaryCallTarget(consume, out _))
            {
                return false;
            }

            var parameters = fields.Items.Skip(1).OfType<Erlang.Pattern.Variable>().ToArray();
            if (parameters.Length != fields.Items.Count - 1 || !DistinctBindings([argument, input, .. parameters])
                || !MatchesVariables(consume.Arguments, [parameters[0], argument, .. parameters.Skip(1)])
                || ReadFoldDomain(target, -1, new(tag, fields.Items.Count)) is null)
            {
                return false;
            }

            int ordinary = Label();
            int handler = Label();
            int propagate = Label();
            owner.EmitAtomTest(1, marker.Name, ordinary);
            owner.EmitConstant(Nil.Value, 1);
            EmitPreparedTail(recur, location);
            Mark(ordinary);
            EmitFrameAllocation(2, 2);
            SaveOutgoingX(0, 0);
            owner.Op(TryEnter, YRegisterTag, 1);
            owner.Operand(LabelTag, handler);
            owner.MoveToX0(XRegisterTag, 1);
            var at = EmitBranchCall(producer, location);
            for (int field = 1; field < fields.Items.Count; field++)
            {
                owner.EmitTuplePart(0, field, field);
            }

            owner.MoveToX0(XRegisterTag, 1);
            ReloadOutgoingY(0, 1);
            EmitFrameInitialization(0, 1);
            EmitBranchCall(consume, at);
            owner.Op(TryEnd, YRegisterTag, 1);
            owner.EmitFrameReturn(2);
            Mark(handler);
            owner.Op(TryCase, YRegisterTag, 1);
            owner.EmitAtomTest(
                0,
                kind.Name,
                propagate,
                AtomTypeBits
            );
            owner.MoveToX0(XRegisterTag, 1);
            owner.EmitFrameReturn(2);
            Mark(propagate);
            owner.Op(Raise, XRegisterTag, 2);
            owner.Operand(XRegisterTag, 1);

            return true;
        }

        private sealed record DefaultRule(
            Atom? Column,
            int TestIndex,
            Atom? Expected,
            Term?[] Replacements,
            Expr.Call? Check,
            int CheckedInput
        );

        private DefaultRule? ReadDefaultRule(Clause row, FunctionDefinition function)
        {
            if (row.Guard is not null)
            {
                return null;
            }

            var parameters = new string?[function.Arity];
            var names = new HashSet<string>();
            Atom? column = null;
            Atom? expected = null;
            int test = -1;
            for (int index = 0; index < function.Arity; index++)
            {
                var parameter = row.Patterns[index];
                if (parameter is Erlang.Pattern.Variable variable)
                {
                    if (IsWildcard(variable) || !names.Add(variable.Name))
                    {
                        return null;
                    }

                    parameters[index] = variable.Name;
                    continue;
                }

                if (index == 0 && parameter is AliasPattern alias
                    && (alias.Left as Erlang.Pattern.Variable ?? alias.Right as Erlang.Pattern.Variable) is { } bound
                    && (alias.Left as Erlang.Pattern.Literal ?? alias.Right as Erlang.Pattern.Literal) is { Value: Atom literal }
                    && !IsWildcard(bound) && names.Add(bound.Name))
                {
                    parameters[index] = bound.Name;
                    column = literal;
                }
                else if (parameter is Erlang.Pattern.Literal { Value: Atom tag })
                {
                    if (index == 0)
                    {
                        column = tag;
                    }
                    else if (test < 0)
                    {
                        test = index;
                        expected = tag;
                    }
                    else
                    {
                        return null;
                    }
                }
                else
                {
                    return null;
                }
            }

            Expr body = row.Body;
            Expr.Call? check = null;
            int tested = -1;
            if (body is Expr.Sequence
                {
                    Items: [Expr.Call { Arguments: [Expr.Variable input] } validate, var continuation]
                })
            {
                tested = Array.IndexOf(parameters, input.Name);
                if (tested < 0 || !TryResolveOrdinaryCallTarget(validate, out _))
                {
                    return null;
                }

                check = validate;
                body = continuation;
            }

            if (body is not Expr.Call { Module: null, DynamicRemote: false } recur
                || recur.Function != function.Name || recur.Arguments.Count != function.Arity
                || column is null && expected is null)
            {
                return null;
            }

            var replacements = new Term?[function.Arity];
            for (int index = 0; index < function.Arity; index++)
            {
                if (recur.Arguments[index] is Expr.Variable supplied && supplied.Name == parameters[index])
                {
                    continue;
                }

                if (recur.Arguments[index] is not Expr.Literal constant)
                {
                    return null;
                }

                replacements[index] = constant.Value;
            }

            return new(
                column,
                test,
                expected,
                replacements,
                check,
                tested
            );
        }

        private bool TryEmitOrderedDefaults(FunctionDefinition function)
        {
            if (function.Clauses.Count < 4 || !entries.TryGetValue((function.Name, function.Arity), out var entry)
                || function.Clauses[^1] is not
                {
                    Guard: null, Body: Expr.Sequence
                    {
                        Items: [Expr.Call verify, Expr.Tuple { Items: [Expr.Literal, Expr.Variable, _] } output]
                    }
                } final
                || !HasUnconditionalParameters(final) || !TryResolveOrdinaryCallTarget(verify, out _))
            {
                return false;
            }

            var parameters = final.Patterns.Cast<Erlang.Pattern.Variable>().ToArray();
            if (!DistinctBindings(parameters) || verify.Arguments.Count > parameters.Length
                || !MatchesVariables(verify.Arguments, parameters[..verify.Arguments.Count])
                || ReadCallArgumentConstructions(
                    [output],
                    -1,
                    parameters.Select((p, index) => (p.Name, Slot: parameters.Length - 1 - index)).ToDictionary(item => item.Name, item => item.Slot),
                    inputs: new Dictionary<string, int>()
                ) is not { Moves.Count: 0 } result)
            {
                return false;
            }

            var columns = new Dictionary<Atom, List<DefaultRule>>();
            var suffix = new List<DefaultRule>();
            foreach (var clause in function.Clauses.SkipLast(1))
            {
                if (ReadDefaultRule(clause, function) is not { } rule)
                {
                    return false;
                }

                if (rule.Column is not { } key)
                {
                    suffix.Add(rule);
                    continue;
                }

                if (suffix.Count != 0)
                {
                    return false;
                }

                if (!columns.TryGetValue(key, out var rules))
                {
                    rules = [];
                    columns.Add(key, rules);
                }

                if (rules.Any(previous => previous.Expected is null))
                {
                    return false;
                }

                rules.Add(rule);
            }

            if (columns.Count < 2 || suffix.Count == 0 || ReadFoldDomain(function, 0) is not { } principal)
            {
                return false;
            }

            var domains = new Dictionary<int, FoldValueDomain>();
            foreach (var index in columns.Values.SelectMany(group => group).Concat(suffix)
                .Select(rule => rule.TestIndex).Where(index => index >= 0).Distinct())
            {
                if (ReadFoldDomain(function, index) is { } domain)
                {
                    domains.Add(index, domain);
                }
            }

            // Keep source priority within a key. Pure tests with identical
            // argument substitutions can share a continuation across keys.
            var groups = new List<(List<Atom> Keys, List<DefaultRule> Rows, int[] Labels)>();
            foreach (var item in columns.OrderByDescending(column => column.Key,
                Comparer<Atom>.Create((a, b) => TermOrder.Compare(a, b, exact: true))))
            {
                int shared = groups.FindIndex(group => group.Rows.Count == item.Value.Count
                    && group.Rows.Zip(item.Value).All(pair => pair.First.Check is null && pair.Second.Check is null
                        && pair.First.TestIndex == pair.Second.TestIndex && Equals(pair.First.Expected, pair.Second.Expected)
                        && Enumerable.SequenceEqual(pair.First.Replacements, pair.Second.Replacements)));
                if (shared >= 0)
                {
                    groups[shared].Keys.Add(item.Key);
                }
                else
                {
                    groups.Add(([item.Key], item.Value, item.Value.Select(_ => Label()).ToArray()));
                }
            }

            int[] remaining = Enumerable.Range(0, suffix.Count + 1).Select(_ => Label()).ToArray();
            owner.instructions.WriteByte(SelectValue);
            EmitFoldOperand(0, principal);
            owner.EmitMembershipSelectTable(
                remaining[0],
                groups.SelectMany(group => group.Keys.Select(key => (Key: (Term)key, Label: group.Labels[0])))
                    .OrderBy(item => item.Key, Comparer<Term>.Create((a, b) => TermOrder.Compare(a, b, exact: true))).ToArray()
            );
            foreach (var group in groups)
            {
                for (int index = 0; index < group.Rows.Count; index++)
                {
                    Mark(group.Labels[index]);
                    EmitRule(group.Rows[index], index + 1 == group.Rows.Count ? remaining[0] : group.Labels[index + 1]);
                }
            }

            for (int index = 0; index < suffix.Count; index++)
            {
                Mark(remaining[index]);
                EmitRule(suffix[index], remaining[index + 1]);
            }

            Mark(remaining[^1]);
            EmitFrameAllocation(function.Arity, function.Arity);
            for (int index = function.Arity - 1; index >= 0; index--)
            {
                SaveOutgoingX(index, function.Arity - 1 - index);
            }

            EmitBranchCall(verify, location);
            EmitCallArgumentConstructions(result, -1);
            owner.EmitFrameReturn(function.Arity);

            return true;

            void EmitRule(DefaultRule rule, int next)
            {
                if (rule.Expected is not null)
                {
                    owner.Op(ExactEqualTest, LabelTag, next);
                    if (domains.TryGetValue(rule.TestIndex, out var domain))
                    {
                        EmitFoldOperand(rule.TestIndex, domain);
                    }
                    else
                    {
                        owner.Operand(XRegisterTag, rule.TestIndex);
                    }

                    owner.LiteralOperand(rule.Expected);
                }

                int? slots = null;
                var indices = Enumerable.Range(0, function.Arity).ToArray();
                if (rule.Check is not null)
                {
                    var saved = indices.Where(index => rule.Replacements[index] is null).Reverse().ToArray();
                    slots = saved.Length;
                    EmitFrameAllocation(function.Arity, slots.Value);
                    for (int slot = 0; slot < saved.Length; slot++)
                    {
                        SaveOutgoingX(saved[slot], slot);
                    }

                    if (rule.CheckedInput != 0)
                    {
                        owner.MoveToX0(XRegisterTag, rule.CheckedInput);
                    }

                    EmitBranchCall(rule.Check, location);
                    foreach (int target in IndependentCallMoveOrder(indices.Length))
                    {
                        if (rule.Replacements[target] is { } constant)
                        {
                            owner.EmitConstant(constant, target);
                        }
                        else
                        {
                            ReloadOutgoingY(Array.IndexOf(saved, target), target);
                        }
                    }
                }
                else
                {
                    owner.EmitOrderedTailMoves([], indices.Where(index => rule.Replacements[index] is not null)
                        .Select(index => (index, rule.Replacements[index]!)).ToList());
                }

                EmitTailLocal(owner.LocalCallTarget(function.Name, function.Arity, entry), function.Arity, slots);
            }
        }
    }
}
