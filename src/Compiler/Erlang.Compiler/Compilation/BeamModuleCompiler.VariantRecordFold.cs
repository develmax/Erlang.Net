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

        private sealed record OptionFold(
            Pattern.Variable Key,
            Pattern.Variable Value,
            Pattern.Variable Tail,
            Pattern.Variable State,
            Atom Tag,
            int Width,
            FunctionDefinition Function,
            int Entry
        );

        private bool TryEmitOptionFold(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Patterns: [Pattern.List { Items: [Pattern.Tuple { Items: [Pattern.Variable key, Pattern.Variable value] }], Tail: Pattern.Variable tail },
                        Pattern.Variable state], Guard: { } guard, Body: Expr.Case
                        {
                            Value: Expr.Variable test,
                            Clauses: [_, _, .., { Guard: null, Patterns: [var ignored], Body: var otherwise }]
                        } decision
                },
                { Patterns: [var nil, var result] } terminal,
                {
                    Guard: { } check, Patterns: [Pattern.Variable bad, Pattern.Variable last],
                    Body: Expr.Call
                    {
                        Function: AutoImportNames.Exit, DynamicRemote: false,
                        Arguments: [Expr.Tuple { Items: [var error, Expr.Variable original] }]
                    } exit
                }]
                || !DistinctBindings(
                    key,
                    value,
                    tail,
                    state
                ) || key.Name != test.Name || !IsEffectWildcard(ignored)
                || owner.ReadRecordTest(guard) is not (Expr.Variable input, var tag, int width) || input.Name != state.Name
                || !DistinctBindings(bad, last) || original.Name != bad.Name || !owner.ResolvesErlangBif(exit)
                || !TryFoldSourceConstant(error, out var reason)
                || owner.ReadRecordTest(check) is not (Expr.Variable tested, var other, int size) || other.Name != tag.Name
                || size != width || tested.Name != last.Name || !IsEmptyListPattern(nil)
                || !entries.TryGetValue((function.Name, 2), out int entry))
            {
                return false;
            }

            var fold = new OptionFold(
                key,
                value,
                tail,
                state,
                tag,
                width,
                function,
                entry
            );
            var cold = new List<Action>();
            if (ReadOptionFinish(
                fold,
                terminal,
                result,
                cold
            ) is not { } finish
                || ReadOptionFailure(fold, otherwise) is not { } reject
                || ReadOptionDispatch(
                    fold,
                    decision.Clauses.SkipLast(1).ToArray(),
                    reject,
                    cold
                ) is not { } dispatch)
            {
                return false;
            }

            int failure = owner.nextLabel - 2;
            int empty = Label();
            int invalid = Label();
            owner.EmitNonemptyList(0, empty);
            owner.EmitListParts(
                0,
                XRegisterTag,
                2,
                XRegisterTag,
                3
            );
            EmitTupleArityGuard(2, 2, invalid);
            CheckRecord();
            owner.EmitTuplePart(2, 0, 0);
            owner.EmitTuplePart(2, 1, 4);
            dispatch();

            Mark(empty);
            owner.Op(IsNil, LabelTag, invalid);
            owner.Operand(XRegisterTag, 0);
            CheckRecord();
            finish();

            Mark(invalid);
            CheckRecord();
            EmitOwnedRecordHeap(3, 1);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(reason);
            owner.Operand(XRegisterTag, 0);
            EmitPreparedTail(exit with { Module = ErlangModuleNames.Module }, location);
            foreach (var emit in cold)
            {
                emit();
            }

            return true;

            void CheckRecord() => owner.EmitRecordTest(
                failure,
                XRegisterTag,
                1,
                tag,
                width
            );
        }

        private static bool FreshOptionBindings(OptionFold fold, params Pattern.Variable[] vars) =>
            DistinctBindings([fold.Key, fold.Value, fold.State, fold.Tail, .. vars]);

        private static bool IsOptionField(OptionFold fold, Expr.RecordAccess field) =>
            field.Name == fold.Tag.Name && field.Arity == fold.Width && field.Value is Expr.Variable source && source.Name == fold.State.Name;

        private static bool IsOptionStep(OptionFold fold, Expr call, out Expr next)
        {
            next = call;
            if (call is not Expr.Call { Module: null, DynamicRemote: false, Arguments: [Expr.Variable list, var state] } recur
                || recur.Function != fold.Function.Name || list.Name != fold.Tail.Name)
            {
                return false;
            }

            next = state;

            return true;
        }

        private static Expr.RecordUpdate? OptionUpdate(OptionFold fold, Expr value)
        {
            if (value is Expr.Sequence { Items: [Expr.Match { Pattern: Pattern.Variable temp, Value: var update }, var step] }
                && FreshOptionBindings(fold, temp) && IsOptionStep(fold, step, out var saved)
                && saved is Expr.Variable read && read.Name == temp.Name)
            {
                value = update;
            }
            else if (!IsOptionStep(fold, value, out value))
            {
                return null;
            }

            return value is Expr.RecordUpdate { Value: Expr.Variable source } result
                && result.Name == fold.Tag.Name && result.Arity == fold.Width && source.Name == fold.State.Name ? result : null;
        }

        private Action? ReadOptionFailure(OptionFold fold, Expr value)
        {
            if (value is not Expr.Call
                {
                    Function: AutoImportNames.Exit, DynamicRemote: false, Arguments: [
                    Expr.Tuple { Items: [var label, Expr.Tuple pair] }]
                } exit
                || !MatchesVariables(pair.Items, fold.Key, fold.Value) || !TryFoldSourceConstant(label, out var reason)
                || !owner.ResolvesErlangBif(exit))
            {
                return null;
            }

            return () =>
            {
                EmitOwnedRecordHeap(3, 3);
                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.LiteralOperand(reason);
                owner.Operand(XRegisterTag, 2);
                EmitPreparedTail(exit with { Module = ErlangModuleNames.Module }, location);
            };
        }

        private void EmitOptionUpdate(
            OptionFold fold,
            int index,
            int register,
            Term? constant = null,
            int type = 0,
            long? lower = null,
            bool copy = false,
            bool framed = false
        )
        {
            Dictionary<int, (int Type, long? Lower)>? types = type == 0 ? null : new() { [index] = (type, lower) };
            EmitOwnedRecordUpdate(
                fold.Width,
                framed ? YRegisterTag : XRegisterTag,
                1,
                1,
                [(index, XRegisterTag, register, constant)],
                forceCopy: copy,
                fieldTypes: types
            );
            if (framed)
            {
                ReloadOutgoingY(0, 0);
            }
            else
            {
                owner.MoveToX0(XRegisterTag, 3);
            }
            EmitTailLocal(fold.Entry, 2, framed ? 2 : null);
        }

        private Action? ReadOptionDispatch(
            OptionFold fold,
            Clause[] rows,
            Action reject,
            List<Action> cold
        )
        {
            // A variable clause splits the atom column. A failed guard on
            // an atom can bypass a list-only row but not subsequent atoms.
            int branch = 0;

            int Entry() => branch;
            int split = Array.FindIndex(rows, row => row.Patterns is [var p] && IsEffectWildcard(p));
            var first = new SortedDictionary<Atom, Action<int>>(Comparer<Atom>.Create(CompareAtoms));
            var last = new SortedDictionary<Atom, Action<int>>(Comparer<Atom>.Create(CompareAtoms));
            Action<int>? between = null;
            for (int i = 0; i < rows.Length; i++)
            {
                var row = rows[i];
                if (i == split)
                {
                    if (ReadOptionListAction(fold, row) is not { } action)
                    {
                        return null;
                    }

                    between = action;
                    continue;
                }

                if (row.Patterns is not [Pattern.Literal { Value: Atom atom }] || first.ContainsKey(atom) || last.ContainsKey(atom))
                {
                    return null;
                }

                var emit = ReadOptionRow(
                    fold,
                    row,
                    atom,
                    Entry,
                    cold
                );
                if (emit is null)
                {
                    return null;
                }

                (split < 0 || i < split ? first : last).Add(atom, emit);
            }

            if (first.Count < 2 || between is not null && last.Count < 2)
            {
                return null;
            }

            return () =>
            {
                int fallback = Label();
                int remaining = between is null ? fallback : Label();
                int error = between is null ? fallback : Label();
                Column(first, fallback, remaining);
                Mark(fallback);
                if (between is not null)
                {
                    between(remaining);
                    Mark(remaining);
                    Column(last, error, error);
                    Mark(error);
                }
                reject();
            };

            void Column(SortedDictionary<Atom, Action<int>> table, int other, int guardFailure)
            {
                var targets = table.Reverse().ToDictionary(pair => pair.Key, _ => Label());
                owner.EmitMembershipSelect(0, other, table.Select(pair => ((Term)pair.Key, targets[pair.Key])));
                foreach (var (key, emit) in table.Reverse())
                {
                    branch = targets[key];
                    Mark(branch);
                    emit(guardFailure);
                }
            }
        }

        private Action<int>? ReadOptionRow(
            OptionFold fold,
            Clause row,
            Atom key,
            Func<int> entry,
            List<Action> cold
        )
        {
            if (row.Guard is not null)
            {
                return ReadOptionClosure(fold, row);
            }

            if (row.Body is Expr.If { Clauses: [_, .., { Guard: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }, Body: var invalid }] } choice
                && ReadOptionFailure(fold, invalid) is { } reject)
            {
                var branches = new List<Action<int>>();
                bool tuple = false;
                int miss = 0;
                foreach (var arm in choice.Clauses.SkipLast(1))
                {
                    bool previous = tuple;
                    if (ReadOptionGuard(
                        fold,
                        arm,
                        ref tuple,
                        () => miss
                    ) is not { } action || previous && !tuple)
                    {
                        return null;
                    }
                    branches.Add(action);
                }

                return _ =>
                {
                    // A type mismatch must skip every remaining arity test.
                    miss = Label();
                    for (int i = 0; i < branches.Count; i++)
                    {
                        int next = i + 1 == branches.Count ? miss : Label();
                        branches[i](next);
                        Mark(next);
                    }
                    reject();
                };
            }

            if (row.Body is not Expr.Case { Value: Expr.Variable selector } decision || selector.Name != fold.Value.Name)
            {
                return null;
            }

            return ReadOptionAlternatives(fold, decision)
                ?? ReadOptionInterval(
                    fold,
                    decision,
                    key,
                    cold
                )
                ?? ReadOptionCallback(
                    fold,
                    decision,
                    entry,
                    cold
                );
        }

        private static bool OptionEquality(Expr? guard, string name, out Term value)
        {
            value = Nil.Value;

            return guard is Expr.Binary { Operator: ErlangOperators.ExactEqual, Left: Expr.Variable variable, Right: var constant }
                && variable.Name == name && TryFoldSourceConstant(constant, out value);
        }

        private Action<int>? ReadOptionGuard(
            OptionFold fold,
            Clause row,
            ref bool tuple,
            Func<int> tupleMiss
        )
        {
            if (row.Guard is not { } guard || OptionUpdate(fold, row.Body) is not { } update)
            {
                return null;
            }

            var fields = update.Fields.OrderBy(field => field.Index).ToArray();
            if (fields.Length == 0)
            {
                return null;
            }

            var field = fields[^1];
            bool forwards = field.Value is Expr.Variable v && v.Name == fold.Value.Name;
            bool previousTuple = tuple;
            tuple = false;
            var alternatives = guard switch
            {
                Expr.GuardAlternatives all => all.Items,
                Expr.Binary { Operator: ErlangOperators.OrElse } pair => new[] { pair.Left, pair.Right },
                _ => null
            };
            if (fields.Length == 1 && alternatives is [var first, var second]
                && OptionEquality(first, fold.Value.Name, out var a) && OptionEquality(second, fold.Value.Name, out var b)
                && TryFoldSourceConstant(field.Value, out var constant))
            {
                return fail =>
                {
                    int hit = Label();
                    owner.Op(ExactNotEqualTest, LabelTag, hit);
                    owner.Operand(XRegisterTag, 4);
                    owner.LiteralOperand(a);
                    owner.Op(ExactEqualTest, LabelTag, fail);
                    owner.Operand(XRegisterTag, 4);
                    owner.LiteralOperand(b);
                    Mark(hit);
                    EmitOwnedRecordHeap(fold.Width + 1, 4);
                    EmitOptionUpdate(
                        fold,
                        field.Index,
                        0,
                        constant
                    );
                };
            }

            if (!forwards)
            {
                return null;
            }

            if (fields.Length == 1 && OptionEquality(guard, fold.Value.Name, out var equal))
            {
                return fail =>
                {
                    owner.Op(ExactEqualTest, LabelTag, fail);
                    owner.Operand(XRegisterTag, 4);
                    owner.LiteralOperand(equal);
                    EmitOwnedRecordHeap(fold.Width + 1, 4);
                    EmitOptionUpdate(
                        fold,
                        field.Index,
                        0,
                        equal
                    );
                };
            }

            if (fields.Length == 1 && guard is Expr.Binary
                {
                    Operator: ErlangOperators.ExactEqual, Left: Expr.Call size,
                    Right: Expr.Literal { Value: Integer arity }
                } && IsUnaryEntryTest(size, AutoImportNames.TupleSize, fold.Value)
                && arity.Value >= 0 && arity.Value <= int.MaxValue)
            {
                tuple = true;

                return fail =>
                {
                    if (previousTuple)
                    {
                        owner.Op(TestArity, LabelTag, fail);
                        owner.Operand(XRegisterTag, 4);
                        owner.Operand(BeamWire.UnsignedTag, (int)arity.Value);
                    }
                    else
                    {
                        owner.Op(IsTuple, LabelTag, tupleMiss());
                        owner.Operand(XRegisterTag, 4);
                        owner.Op(TestArity, LabelTag, fail);
                        owner.Operand(XRegisterTag, 4);
                        owner.Operand(BeamWire.UnsignedTag, (int)arity.Value);
                    }
                    EmitOwnedRecordHeap(fold.Width + 1, 5);
                    EmitOptionUpdate(
                        fold,
                        field.Index,
                        4,
                        type: TupleTypeBits
                    );
                };
            }

            bool list = IsUnaryEntryTest(guard, AutoImportNames.IsList, fold.Value);
            if (fields.Length == 1 && (list || IsUnaryEntryTest(guard, AutoImportNames.IsAtom, fold.Value)))
            {
                return fail =>
                {
                    owner.Op(list ? IsList : IsAtom, LabelTag, fail);
                    owner.Operand(XRegisterTag, 4);
                    EmitOwnedRecordHeap(fold.Width + 1, 5);
                    EmitOptionUpdate(
                        fold,
                        field.Index,
                        4,
                        type: list ? ProperListTypeBits : AtomTypeBits
                    );
                };
            }

            if (PredicateConjuncts(guard).ToArray() is not [var kind, Expr.Binary
                { Operator: ErlangOperators.Greater or ErlangOperators.GreaterOrEqual, Left: Expr.Variable n, Right: var min } bound]
                || !IsUnaryEntryTest(kind, AutoImportNames.IsInteger, fold.Value) || n.Name != fold.Value.Name
                || !ReadBound(min, out long lower) || lower == long.MaxValue || fields.Length > 2
                || fields.Length == 2 && (fields[0].Value is not Expr.RecordAccess original || !IsOptionField(fold, original)
                    || fields[0].Index != original.Index || original.Index == field.Index))
            {
                return null;
            }

            if (bound.Operator == ErlangOperators.Greater)
            {
                lower++;
            }

            return fail =>
            {
                EmitOptionInteger(4, lower, fail);
                EmitOwnedRecordHeap(fold.Width + 1, 5);
                if (fields.Length == 1)
                {
                    EmitOptionUpdate(
                        fold,
                        field.Index,
                        4,
                        type: IntegerTypeBits,
                        lower: lower
                    );

                    return;
                }

                owner.EmitTuplePart(1, fields[0].Index, 0);
                EmitOwnedRecordUpdate(
                    fold.Width,
                    XRegisterTag,
                    1,
                    1,
                    [
                    (fields[0].Index, XRegisterTag, 0, null), (field.Index, XRegisterTag, 4, null)],
                    fieldTypes: new Dictionary<int, (int, long?)> { [field.Index] = (IntegerTypeBits, lower) }
                );
                owner.MoveToX0(XRegisterTag, 3);
                EmitTailLocal(fold.Entry, 2, null);
            };
        }

        private void EmitOptionInteger(int register, long lower, int fail)
        {
            owner.Op(IsInteger, LabelTag, fail);
            owner.Operand(XRegisterTag, register);
            owner.Op(IsGreaterOrEqual, LabelTag, fail);
            owner.EmitTypedRegister(register, IntegerTypeBits);
            owner.LiteralOperand(new Integer(lower));
        }

        private Action<int>? ReadOptionAlternatives(OptionFold fold, Expr.Case decision)
        {
            if (decision.Clauses is not [_, _, .., { Guard: null, Patterns: [var ignored], Body: var otherwise }]
                || !IsEffectWildcard(ignored) || ReadOptionFailure(fold, otherwise) is not { } reject)
            {
                return null;
            }

            var cases = new SortedDictionary<Atom, Action>(Comparer<Atom>.Create(CompareAtoms));
            Action? list = null;
            foreach (var row in decision.Clauses.SkipLast(1))
            {
                if (list is not null)
                {
                    return null;
                }

                if (row is { Guard: null, Patterns: [Pattern.Literal { Value: Atom atom }] })
                {
                    if (ReadChoice(row.Body, atom) is not { } emit || !cases.TryAdd(atom, emit))
                    {
                        return null;
                    }
                }
                else if (row.Patterns is [var skip] && IsEffectWildcard(skip)
                    && IsUnaryEntryTest(row.Guard, AutoImportNames.IsList, fold.Value) && ReadChoice(row.Body, null) is { } fallback)
                {
                    list = fallback;
                }
                else
                {
                    return null;
                }
            }

            if (cases.Count < 2)
            {
                return null;
            }

            return _ =>
            {
                int miss = Label();
                var targets = cases.Reverse().ToDictionary(pair => pair.Key, _ => Label());
                owner.EmitMembershipSelect(4, miss, cases.Select(pair => ((Term)pair.Key, targets[pair.Key])));
                foreach (var (key, emit) in cases.Reverse())
                {
                    Mark(targets[key]);
                    emit();
                }
                Mark(miss);
                if (list is not null)
                {
                    int fail = Label();
                    owner.Op(IsList, LabelTag, fail);
                    owner.Operand(XRegisterTag, 4);
                    list();
                    Mark(fail);
                }
                reject();
            };

            Action? ReadChoice(Expr body, Atom? known)
            {
                if (OptionUpdate(fold, body) is { Fields: [{ Value: Expr.Variable direct } field] } && direct.Name == fold.Value.Name)
                {
                    return () =>
                    {
                        EmitOwnedRecordHeap(fold.Width + 1, known is null ? 5 : 4);
                        EmitOptionUpdate(
                            fold,
                            field.Index,
                            4,
                            known,
                            known is null ? ProperListTypeBits : 0
                        );
                    };
                }

                if (body is not Expr.Sequence
                    {
                        Items: [
                        Expr.Match
                        {
                            Pattern: Pattern.Variable temp,
                            Value: Expr.List { Items: [Expr.Variable element], Tail: Expr.RecordAccess read }
                        }, var step]
                    }
                    || !FreshOptionBindings(fold, temp) || element.Name != fold.Value.Name || !IsOptionField(fold, read)
                    || OptionUpdate(fold, step) is not { Fields: [{ Value: Expr.Variable saved } change] } || saved.Name != temp.Name)
                {
                    return null;
                }

                return () =>
                {
                    EmitOwnedRecordHeap(fold.Width + 1 + ConsHeapWords, known is null ? 5 : 4);
                    owner.EmitTuplePart(1, read.Index, 0);
                    EmitBranchCons(() =>
                    {
                        if (known is null)
                        {
                            owner.Operand(XRegisterTag, 4);
                        }
                        else
                        {
                            owner.LiteralOperand(known);
                        }
                    }, 0, 0);
                    EmitOptionUpdate(
                        fold,
                        change.Index,
                        0,
                        type: ConsTypeBits,
                        copy: true
                    );
                };
            }
        }

        private Action<int>? ReadOptionClosure(OptionFold fold, Clause row)
        {
            if (!IsUnaryEntryTest(row.Guard, AutoImportNames.IsList, fold.Value)
                || row.Body is not Expr.Sequence
                {
                    Items: [
                    Expr.Match { Pattern: Pattern.Variable symbol, Value: Expr.Fun lambda },
                    Expr.Match
                    {
                        Pattern: Pattern.Variable result, Value: Expr.Call
                        {
                            Arguments: [Expr.Variable callback, Expr.RecordAccess field, Expr.Variable list]
                        } apply
                    }, var step]
                }
                || !FreshOptionBindings(fold, symbol, result) || callback.Name != symbol.Name || list.Name != fold.Value.Name
                || !HasNoLiveCaptures(lambda, [fold.State, fold.Value, fold.Tail, fold.Key])
                || !IsOptionField(fold, field) || !BindActionCall(ref apply)
                || OptionUpdate(fold, step) is not { Fields: [{ Value: Expr.Variable value } change] } || value.Name != result.Name)
            {
                return null;
            }

            return fail =>
            {
                owner.Op(IsList, LabelTag, fail);
                owner.Operand(XRegisterTag, 4);
                owner.Op(AllocateHeap, BeamWire.UnsignedTag, 2);
                owner.EmitClosureHeap(0, 5, 1);
                SaveOutgoingX(3, 0);
                SaveOutgoingX(1, 1);
                EmitGeneralClosure(lambda, heapChecked: true);
                owner.EmitTuplePart(1, field.Index, 1);
                owner.MoveRegister(
                    XRegisterTag,
                    4,
                    XRegisterTag,
                    2
                );
                EmitBranchCall(apply, location);
                EmitOwnedRecordHeap(fold.Width + 1, 1);
                EmitOptionUpdate(
                    fold,
                    change.Index,
                    0,
                    framed: true
                );
            };
        }

        private Action<int>? ReadOptionListAction(OptionFold fold, Clause row)
        {
            if (row.Guard is not { } guard || PredicateConjuncts(guard).ToArray() is not [var a, var b]
                || !IsUnaryEntryTest(a, AutoImportNames.IsList, fold.Key) || !IsUnaryEntryTest(b, AutoImportNames.IsList, fold.Value)
                || row.Body is not Expr.Sequence
                {
                    Items: [
                    Expr.Match { Pattern: Pattern.Variable left, Value: Expr.Call first },
                    Expr.Match { Pattern: Pattern.Variable right, Value: Expr.Call second },
                    Expr.Match
                    {
                        Pattern: Pattern.Variable result, Value: Expr.Call
                        {
                            Arguments: [Expr.Variable key, Expr.Variable value, Expr.RecordAccess field]
                        } merge
                    }, var step]
                }
                || !FreshOptionBindings(
                    fold,
                    left,
                    right,
                    result
                ) || !MatchesVariables(first.Arguments, fold.Key)
                || !MatchesVariables(second.Arguments, fold.Value) || key.Name != left.Name || value.Name != right.Name
                || !IsOptionField(fold, field) || !BindActionCall(ref first) || !BindActionCall(ref second) || !BindActionCall(ref merge)
                || OptionUpdate(fold, step) is not { Fields: [{ Value: Expr.Variable output } change] } || output.Name != result.Name)
            {
                return null;
            }

            return fail =>
            {
                owner.Op(IsList, LabelTag, fail);
                owner.Operand(XRegisterTag, 0);
                owner.Op(IsList, LabelTag, fail);
                owner.Operand(XRegisterTag, 4);
                EmitFrameAllocation(5, 3);
                SaveOutgoingX(4, 0);
                SaveOutgoingX(3, 1);
                SaveOutgoingX(1, 2);
                var at = EmitBranchCall(first, location);
                owner.Op(Swap, YRegisterTag, 0);
                owner.Operand(XRegisterTag, 0);
                at = EmitBranchCall(second, at);
                owner.EmitTuplePart(
                    2,
                    field.Index,
                    2,
                    YRegisterTag
                );
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    1
                );
                ReloadOutgoingY(0, 0);
                owner.Op(TrimFrame, BeamWire.UnsignedTag, 1);
                owner.Operand(BeamWire.UnsignedTag, 2);
                EmitBranchCall(merge, at);
                EmitOwnedRecordHeap(fold.Width + 1, 1);
                EmitOptionUpdate(
                    fold,
                    change.Index,
                    0,
                    framed: true
                );
            };
        }

        private Action<int>? ReadOptionInterval(
            OptionFold fold,
            Expr.Case decision,
            Atom key,
            List<Action> cold
        )
        {
            if (decision.Clauses is not [
                { Guard: null, Patterns: [Pattern.Literal { Value: Atom alias }], Body: var one },
                { Guard: null, Patterns: [Pattern.Literal { Value: Integer sentinel }], Body: var two },
                { Patterns: [Pattern.Variable single], Guard: { } guard, Body: var three },
                {
                    Patterns: [Pattern.Tuple { Items: [Pattern.Literal { Value: Atom tag }, Pattern.Variable min, Pattern.Variable max] }],
                    Guard: { } valid, Body: var four
                },
                {
                    Guard: null, Patterns: [Pattern.Literal { Value: Atom invalid }], Body: Expr.Call
                    {
                        Function: AutoImportNames.Exit,
                        DynamicRemote: false, Arguments: [Expr.Tuple { Items: [var reason, Expr.Tuple pair] }]
                    } exit
                }]
                || alias.Name == invalid.Name || !FreshOptionBindings(fold, single) || !FreshOptionBindings(fold, min, max)
                || OptionUpdate(fold, one) is not { Fields: [{ Value: Expr.Variable v } first] } || v.Name != fold.Value.Name
                || OptionUpdate(fold, two) is not { Fields: [{ Value: Expr.Literal { Value: Atom same } } second] }
                || same.Name != alias.Name || first.Index != second.Index
                || PredicateConjuncts(guard).ToArray() is not [var check, var bound] || !Positive(check, bound, single)
                || OptionUpdate(fold, three) is not
                {
                    Fields: [
                    {
                        Value: Expr.Tuple
                        {
                            Items: [
                    Expr.Literal { Value: Atom label }, Expr.Variable low, Expr.Variable high]
                        }
                    } third]
                }
                || low.Name != single.Name || high.Name != single.Name
                || PredicateConjuncts(valid).ToArray() is not [Expr.Binary
                {
                    Operator: ErlangOperators.GreaterOrEqual,
                    Left: Expr.Variable upper, Right: Expr.Variable lower
                }, var a, var b, var c, var d]
                || upper.Name != max.Name || lower.Name != min.Name || !Positive(a, b, min) || !Positive(c, d, max)
                || OptionUpdate(fold, four) is not { Fields: [{ Value: Expr.Variable actual } fourth] } || actual.Name != fold.Value.Name
                || !MatchesVariables(pair.Items, fold.Key, fold.Value) || !TryFoldSourceConstant(reason, out var error)
                || !owner.ResolvesErlangBif(exit))
            {
                return null;
            }

            return _ =>
            {
                int numeric = Label();
                int shared = Label();
                int integer = Label();
                int tuple = Label();
                int other = Label();
                int failed = Label();
                owner.Op(IsAtom, LabelTag, numeric);
                owner.Operand(XRegisterTag, 4);
                owner.EmitAtomTest(
                    4,
                    alias.Name,
                    integer,
                    AtomTypeBits
                );
                JumpTo(shared);
                Mark(numeric);
                owner.Op(ExactEqualTest, LabelTag, integer);
                owner.Operand(XRegisterTag, 4);
                owner.LiteralOperand(sentinel);
                Mark(shared);
                EmitOwnedRecordHeap(fold.Width + 1, 4);
                EmitOptionUpdate(
                    fold,
                    first.Index,
                    0,
                    alias
                );

                Mark(integer);
                EmitOptionInteger(4, 1, tuple);
                EmitOwnedRecordHeap(fold.Width + 1 + 4, 5);
                owner.EmitTupleHeader(XRegisterTag, 3);
                owner.LiteralOperand(label);
                owner.Operand(XRegisterTag, 4);
                owner.Operand(XRegisterTag, 4);
                EmitOptionUpdate(
                    fold,
                    third.Index,
                    0,
                    type: TupleTypeBits,
                    copy: true
                );

                Mark(tuple);
                owner.Op(IsTuple, LabelTag, other);
                owner.Operand(XRegisterTag, 4);
                owner.Op(IsTaggedTuple, LabelTag, failed);
                owner.EmitTypedRegister(4, TupleTypeBits);
                owner.Operand(BeamWire.UnsignedTag, 3);
                owner.LiteralOperand(tag);
                owner.EmitTuplePart(4, 1, 0);
                owner.EmitTuplePart(4, 2, 2);
                owner.Op(IsGreaterOrEqual, LabelTag, failed);
                owner.Operand(XRegisterTag, 2);
                owner.Operand(XRegisterTag, 0);
                EmitOptionInteger(0, 1, failed);
                EmitOptionInteger(2, 1, failed);
                EmitOwnedRecordHeap(fold.Width + 1, 5);
                EmitOptionUpdate(
                    fold,
                    fourth.Index,
                    4,
                    type: TupleTypeBits
                );

                Mark(other);
                owner.EmitAtomTest(4, invalid.Name, failed);
                owner.EmitConstant(new TupleTerm([error, new TupleTerm([key, invalid])]), 0);
                EmitPreparedTail(exit with { Module = ErlangModuleNames.Module }, location);
                cold.Add(() =>
                {
                    Mark(failed);
                    owner.EmitLine(new(decision.PreprocessorFile ?? location.File, decision.SourceLine));
                    owner.Op(CaseEnd, XRegisterTag, 4);
                });
            };

            bool Positive(Expr test, Expr bound, Pattern.Variable item) =>
                IsUnaryEntryTest(test, AutoImportNames.IsInteger, item)
                && bound is Expr.Binary { Operator: ErlangOperators.Greater, Left: Expr.Variable checkedValue, Right: Expr.Literal { Value: Integer zero } }
                && zero.Value == 0 && checkedValue.Name == item.Name;
        }

        private void EmitOptionReplies(
            Atom accepted,
            Atom rejected,
            int success,
            int error,
            Expr.Call call,
            List<Action> cold
        )
        {
            int bad = Label();
            EmitTupleArityGuard(0, 2, bad);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitTuplePart(0, 1, 2);
            owner.EmitMembershipSelect(
                1,
                bad,
                new[] { ((Term)accepted, success), ((Term)rejected, error) }
                .OrderBy(item => (Atom)item.Item1, Comparer<Atom>.Create(CompareAtoms))
            );
            cold.Add(() =>
            {
                Mark(bad);
                owner.EmitLine(CallLocation(call, location));
                owner.Op(CaseEnd, XRegisterTag, 0);
            });
        }

        private Action<int>? ReadOptionCallback(
            OptionFold fold,
            Expr.Case decision,
            Func<int> entryLabel,
            List<Action> cold
        )
        {
            if (decision.Clauses is not [
                {
                    Patterns: [Pattern.Tuple { Items: [Pattern.Variable input, Pattern.Variable module, Pattern.Variable data] }],
                    Guard: { } guard, Body: Expr.Case
                    {
                        Value: Expr.Call check, Clauses: [
                        {
                            Guard: null, Patterns: [Pattern.Tuple { Items: [Pattern.Literal { Value: Atom ok }, Pattern.Variable parsed] }],
                            Body: Expr.Sequence
                            {
                                Items: [
                        Expr.Match { Pattern: Pattern.Variable entry, Value: var product },
                        Expr.Match
                                {
                                    Pattern: Pattern.Variable appended,
                                    Value: Expr.Binary
                                    {
                                        Operator: ErlangOperators.Append, Left: Expr.RecordAccess list,
                                        Right: Expr.List { Items: [Expr.Variable element], Tail: null }
                                    } append
                                }, var step]
                            }
                        },
                        {
                            Guard: null, Patterns: [Pattern.Tuple { Items: [Pattern.Literal { Value: Atom error }, Pattern.Variable why] }],
                            Body: Expr.Call
                            {
                                Function: AutoImportNames.Exit, DynamicRemote: false, Arguments: [
                        Expr.Tuple { Items: [var label, Expr.Tuple pair, Expr.Variable reason] }]
                            } exit
                        }]
                    }
                },
                { Guard: null, Patterns: [var ignored], Body: var otherwise }]
                || !IsEffectWildcard(ignored) || ReadOptionFailure(fold, otherwise) is not { } failure
                || !FreshOptionBindings(
                    fold,
                    input,
                    module,
                    data,
                    parsed,
                    entry,
                    appended
                )
                || !FreshOptionBindings(
                    fold,
                    input,
                    module,
                    data,
                    why
                ) || ok.Name == error.Name
                || PredicateConjuncts(guard).ToArray() is not [var a, var b]
                || !IsUnaryEntryTest(a, AutoImportNames.IsList, input) || !IsUnaryEntryTest(b, AutoImportNames.IsAtom, module)
                || !MatchesVariables(check.Arguments, input) || !BindActionCall(ref check) || !IsOptionField(fold, list)
                || element.Name != entry.Name || ReadFoldTuple(product) is not { } tuple
                || OptionUpdate(fold, step) is not { Fields: [{ Value: Expr.Variable value } field] } || value.Name != appended.Name
                || !MatchesVariables(pair.Items, fold.Key, fold.Value) || why.Name != reason.Name
                || !owner.ResolvesErlangBif(exit) || !TryFoldSourceConstant(label, out var message))
            {
                return null;
            }

            var fields = new List<Action>();
            var slots = new Dictionary<string, int> { [input.Name] = 0, [module.Name] = 1, [data.Name] = 2 };
            foreach (var item in tuple.Items)
            {
                if (item is Expr.Variable current && current.Name == parsed.Name)
                {
                    fields.Add(() => owner.Operand(XRegisterTag, 2));
                }
                else if (item is Expr.Variable saved && slots.TryGetValue(saved.Name, out int index))
                {
                    fields.Add(() => owner.Operand(YRegisterTag, index));
                }
                else if (TryFoldSourceConstant(item, out var constant))
                {
                    fields.Add(() => owner.LiteralOperand(constant));
                }
                else
                {
                    return null;
                }
            }

            return _ =>
            {
                int invalid = Label();
                int success = Label();
                int failed = Label();
                EmitTupleArityGuard(4, 3, invalid);
                owner.EmitTuplePart(4, 0, 0);
                // This field is part of the success frame's live prefix.
                // Keep it before the guard that frees the tuple register.
                owner.frameEntryTupleReads.Add((entryLabel(), 4, 2, 5));
                owner.EmitTuplePart(4, 2, 5);
                owner.Op(IsList, LabelTag, invalid);
                owner.Operand(XRegisterTag, 0);
                owner.EmitTuplePart(4, 1, 4);
                owner.Op(IsAtom, LabelTag, invalid);
                owner.Operand(XRegisterTag, 4);
                EmitFrameAllocation(6, 6);
                SaveOutgoingX(0, 0);
                SaveOutgoingX(4, 1);
                SaveOutgoingX(5, 2);
                SaveOutgoingX(2, 3);
                SaveOutgoingX(3, 4);
                SaveOutgoingX(1, 5);
                var at = EmitBranchCall(check, location);
                EmitOptionReplies(
                    ok,
                    error,
                    success,
                    failed,
                    check,
                    cold
                );

                Mark(success);
                EmitOwnedRecordHeap(tuple.Items.Count + 1 + ConsHeapWords, 3);
                owner.EmitTupleHeader(XRegisterTag, fields.Count);
                foreach (var emit in fields)
                {
                    emit();
                }
                EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 1);
                owner.EmitTuplePart(
                    5,
                    list.Index,
                    0,
                    YRegisterTag
                );
                owner.Op(TrimFrame, BeamWire.UnsignedTag, 4);
                owner.Operand(BeamWire.UnsignedTag, 2);
                var previous = at;
                owner.EmitArithmeticLine(append.SourceLine, ref previous);
                owner.Op(ExternalCall, BeamWire.UnsignedTag, 2);
                owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, ErlangOperators.Append, 2));
                EmitOwnedRecordHeap(fold.Width + 1, 1);
                EmitOptionUpdate(
                    fold,
                    field.Index,
                    0,
                    type: ProperListTypeBits,
                    copy: true,
                    framed: true
                );

                Mark(failed);
                EmitOwnedRecordHeap(4, 3);
                owner.EmitTupleHeader(XRegisterTag, 3);
                owner.LiteralOperand(message);
                owner.Operand(YRegisterTag, 3);
                owner.Operand(XRegisterTag, 2);
                EmitRetiredBranch(exit with { Module = ErlangModuleNames.Module }, 6, at);

                Mark(invalid);
                failure();
            };
        }

        private sealed record OptionReply(
            Expr.Call Call,
            Term Mode,
            Atom Ok,
            Atom Error,
            Expr.Call Exit,
            Term Outer,
            Term Inner
        );

        private OptionReply? ReadOptionReply(Expr body, string input, IEnumerable<string> visible)
        {
            if (body is not Expr.Case
                {
                    Value: Expr.Call { Arguments: [Expr.Variable key, var mode] } call,
                    Clauses: [
                    {
                        Guard: null, Patterns: [Pattern.Tuple { Items: [Pattern.Literal { Value: Atom ok }, Pattern.Variable result] }],
                        Body: Expr.Variable value
                    },
                    {
                        Guard: null, Patterns: [Pattern.Tuple { Items: [Pattern.Literal { Value: Atom error }, Pattern.Variable reason] }],
                        Body: Expr.Call
                        {
                            Function: AutoImportNames.Exit, DynamicRemote: false, Arguments: [
                            Expr.Tuple { Items: [var outer, Expr.Tuple { Items: [var inner, Expr.Variable message] }] }]
                        } exit
                    }]
                }
                || key.Name != input || !TryFoldSourceConstant(mode, out var selection) || !BindActionCall(ref call)
                || IsWildcard(result) || IsWildcard(reason) || result.Name != value.Name || message.Name != reason.Name
                || visible.Contains(result.Name) || visible.Contains(reason.Name) || ok.Name == error.Name
                || !TryFoldSourceConstant(outer, out var first) || !TryFoldSourceConstant(inner, out var second)
                || !owner.ResolvesErlangBif(exit))
            {
                return null;
            }

            return new(
                call,
                selection,
                ok,
                error,
                exit with { Module = ErlangModuleNames.Module },
                first,
                second
            );
        }

        private Action? ReadOptionFinish(
            OptionFold fold,
            Clause row,
            Pattern shape,
            List<Action> cold
        )
        {
            if (shape is Pattern.Variable same && !IsWildcard(same) && row.Guard is { } test
                && owner.ReadRecordTest(test) is (Expr.Variable check, var tag, int width) && check.Name == same.Name
                && tag.Name == fold.Tag.Name && width == fold.Width && row.Body is Expr.Variable returned && returned.Name == same.Name)
            {
                return () =>
                {
                    owner.MoveToX0(XRegisterTag, 1);
                    owner.instructions.WriteByte(Return);
                };
            }

            if (row.Guard is not null || shape is not AliasPattern alias || !TryReadPatternAlias(alias, out var state, out var pattern)
                || pattern is not Pattern.Tuple { Items: [Pattern.Literal { Value: Atom record }, ..] } tuple
                || tuple.Items.Count != fold.Width || record.Name != fold.Tag.Name || IsWildcard(state)
                || row.Body is not Expr.Sequence
                {
                    Items: [
                    Expr.Match
                    {
                        Pattern: Pattern.Variable a, Value: Expr.Call
                        {
                            Module: ListModuleNames.Module,
                            Function: ListModuleNames.Member, DynamicRemote: false, Arguments: [var first, Expr.Variable list]
                        } memberA
                    },
                    Expr.Match
                    {
                        Pattern: Pattern.Variable b, Value: Expr.Call
                        {
                            Module: ListModuleNames.Module,
                            Function: ListModuleNames.Member, DynamicRemote: false, Arguments: [var second, Expr.Variable other]
                        } memberB
                    },
                    Expr.Match
                    {
                        Pattern: Pattern.Variable chosen, Value: Expr.If
                        {
                            Clauses: [
                            { Guard: { } guardA, Body: Expr.Case { Value: Expr.Call { Arguments: [Expr.Variable host, _] } } left },
                            { Guard: { } guardB, Body: var right },
                            {
                                Guard: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } },
                                Body: Expr.Call { Function: AutoImportNames.Exit, DynamicRemote: false, Arguments: [var conflict] } reject
                            }]
                        }
                    },
                    Expr.Match { Pattern: Pattern.Variable x, Value: Expr.Call { Arguments: [Expr.Variable xs] } transformX },
                    Expr.Match { Pattern: Pattern.Variable y, Value: Expr.Call { Arguments: [Expr.Variable ys] } transformY },
                    Expr.Match { Pattern: Pattern.Variable z, Value: Expr.Call { Arguments: [Expr.Variable zs] } transformZ },
                    Expr.RecordUpdate { Value: Expr.Variable saved, Fields.Count: 4 } update]
                }
                || other.Name != list.Name || xs.Name != list.Name || saved.Name != state.Name
                || update.Arity != fold.Width || update.Name != fold.Tag.Name || !owner.ResolvesErlangBif(reject)
                || !TryFoldSourceConstant(first, out var one) || !TryFoldSourceConstant(second, out var two)
                || !TryFoldSourceConstant(conflict, out var error)
                || !BindActionCall(ref transformX) || !BindActionCall(ref transformY) || !BindActionCall(ref transformZ))
            {
                return null;
            }

            var inputs = new Dictionary<string, int>();
            for (int i = 1; i < tuple.Items.Count; i++)
            {
                if (!IsEffectWildcard(tuple.Items[i]) && (tuple.Items[i] is not Pattern.Variable field || !inputs.TryAdd(field.Name, i)))
                {
                    return null;
                }
            }

            var visible = inputs.Keys.Append(state.Name).Append(a.Name).Append(b.Name).ToArray();
            string[] names = [.. visible, chosen.Name, x.Name, y.Name, z.Name];
            if (names.Contains(VariableScopeNames.Wildcard) || names.Distinct().Count() != names.Length
                || !inputs.TryGetValue(list.Name, out int shared) || !inputs.TryGetValue(host.Name, out int source)
                || !inputs.TryGetValue(ys.Name, out int next) || !inputs.TryGetValue(zs.Name, out int last)
                || ReadOptionReply(left, host.Name, visible) is not { } standard
                || ReadOptionReply(right, host.Name, visible) is not { } alternate)
            {
                return null;
            }

            // Both membership results are booleans. Check the guard truth
            // table before sharing a continuation between their reply paths.
            foreach (bool p in new[] { false, true })
            {
                foreach (bool q in new[] { false, true })
                {
                    if (Evaluate(guardA, p, q) != !p || Evaluate(guardB, p, q) != (p && !q))
                    {
                        return null;
                    }
                }
            }

            var outputs = new Dictionary<string, (int Tag, int Slot, int Type)>
            {
                [chosen.Name] = (YRegisterTag, 1, 0),
                [x.Name] = (YRegisterTag, 2, ResultType(transformX)),
                [y.Name] = (YRegisterTag, 0, ResultType(transformY)),
                [z.Name] = (XRegisterTag, 0, ResultType(transformZ))
            };
            var changes = new List<(int, int, int, int)>();
            foreach (var field in update.Fields.OrderBy(f => f.Index))
            {
                if (field.Value is not Expr.Variable variable || !outputs.Remove(variable.Name, out var slot))
                {
                    return null;
                }

                changes.Add((field.Index, slot.Tag, slot.Slot, slot.Type));
            }

            return () =>
            {
                int branch = Label();
                int leftError = Label();
                int fallback = Label();
                int join = Label();
                int rightError = Label();
                EmitFrameAllocation(2, 4);
                EmitFrameInitialization(0, 2);
                SaveOutgoingX(1, 3);
                owner.EmitTuplePart(
                    1,
                    shared,
                    2,
                    XRegisterTag,
                    YRegisterTag
                );
                ReloadOutgoingY(2, 1);
                owner.EmitConstant(one, 0);
                var at = EmitBranchCall(memberA, location);
                SaveOutgoingX(0, 1);
                ReloadOutgoingY(2, 1);
                owner.EmitConstant(two, 0);
                at = EmitBranchCall(memberB, at);
                owner.EmitTuplePart(
                    3,
                    source,
                    1,
                    YRegisterTag
                );
                owner.Op(ExactEqualTest, LabelTag, fallback);
                owner.Operand(YRegisterTag, 1);
                owner.LiteralOperand(Term.A(ErlangBooleanAtoms.True));
                owner.EmitAtomTest(0, ErlangBooleanAtoms.True, branch);
                owner.EmitConstant(error, 0);
                EmitRetiredBranch(reject with { Module = ErlangModuleNames.Module }, 4, at);

                Mark(branch);
                Invoke(alternate, leftError);
                Mark(leftError);
                Reject(alternate);

                Mark(fallback);
                Invoke(standard, rightError);
                Mark(join);
                SaveOutgoingX(2, 1);
                ReloadOutgoingY(2, 0);
                EmitFrameInitialization(2, 3);
                var previous = EmitBranchCall(transformX, location);
                owner.EmitTuplePart(
                    3,
                    next,
                    1,
                    YRegisterTag
                );
                SaveOutgoingX(0, 2);
                owner.MoveToX0(XRegisterTag, 1);
                previous = EmitBranchCall(transformY, previous);
                owner.EmitTuplePart(
                    3,
                    last,
                    1,
                    YRegisterTag
                );
                SaveOutgoingX(0, 0);
                owner.MoveToX0(XRegisterTag, 1);
                EmitBranchCall(transformZ, previous);
                EmitOwnedRecordHeap(fold.Width + 1, 1);
                EmitStackRecordUpdate(
                    fold.Width,
                    3,
                    false,
                    changes.ToArray()
                );
                owner.EmitFrameReturn(4);

                Mark(rightError);
                Reject(standard);

                void Invoke(OptionReply plan, int failure)
                {
                    owner.MoveToX0(XRegisterTag, 1);
                    owner.EmitConstant(plan.Mode, 1);
                    EmitFrameInitialization(1, 2);
                    EmitBranchCall(plan.Call, at);
                    EmitOptionReplies(
                        plan.Ok,
                        plan.Error,
                        join,
                        failure,
                        plan.Call,
                        cold
                    );
                }

                void Reject(OptionReply plan)
                {
                    EmitOwnedRecordHeap(6, 3);
                    owner.EmitTupleHeader(XRegisterTag, 2);
                    owner.LiteralOperand(plan.Inner);
                    owner.Operand(XRegisterTag, 2);
                    owner.EmitTupleHeader(XRegisterTag, 2);
                    owner.LiteralOperand(plan.Outer);
                    owner.Operand(XRegisterTag, 0);
                    EmitRetiredBranch(plan.Exit, 4, CallLocation(plan.Call, at));
                }
            };

            bool? Evaluate(Expr expression, bool p, bool q)
            {
                if (expression is Expr.GuardAlternatives alternatives)
                {
                    bool any = false;
                    foreach (var alternative in alternatives.Items)
                    {
                        if (Evaluate(alternative, p, q) is not bool pass)
                        {
                            return null;
                        }
                        any |= pass;
                    }

                    return any;
                }

                return expression switch
                {
                    Expr.Variable v when v.Name == a.Name => p,
                    Expr.Variable v when v.Name == b.Name => q,
                    Expr.Unary { Operator: ErlangOperators.Not } negation => !Evaluate(negation.Operand, p, q),
                    Expr.Binary { Operator: ErlangOperators.AndAlso } both when Evaluate(both.Left, p, q) is bool l
                        && Evaluate(both.Right, p, q) is bool r => l && r,
                    Expr.Binary { Operator: ErlangOperators.OrElse } either when Evaluate(either.Left, p, q) is bool l
                        && Evaluate(either.Right, p, q) is bool r => l || r,
                    _ => null
                };
            }

            int ResultType(Expr.Call call) =>
                call is { Module: ListModuleNames.Module, Function: ListModuleNames.Reverse }
                    || DirectiveTarget(call) is
                    {
                        Clauses: [
                            {
                                Body: Expr.Sequence
                                {
                                    Items: [..,
                        Expr.Binary { Operator: ErlangOperators.Append, Right: Expr.List { Tail: null } }]
                                }
                            }]
                    }
                    ? ProperListTypeBits : 0;
        }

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
                2 => TryEmitOptionFold(function) || TryEmitValidatedCases(function) || TryEmitFieldFold(function) || TryEmitFoldProjection(function),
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
