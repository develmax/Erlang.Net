using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // A straight-line region between a record decision and a constructed result.
        // Values carry identity (including aliases). Only pure products and cons cells
        // may be scheduled from right to left or shared.
        private sealed class ProductValue
        {
            internal Term? Literal;
            internal bool ConsCell;
            internal Expr.Binary? Arithmetic;
            internal EntryCall? Call;
            internal int Projection = -1;
            internal ProductValue[] Uses = [];
            internal bool Numeric;
            internal int X = -1;
            internal int Y = -1;
            internal int Last = -1;
            internal int Start = -1;
            internal int Live;
            internal int Heap;
            internal int TrimInto = -1;
            internal int Words => ConsCell ? ConsHeapWords : Call is null && Arithmetic is null && Projection < 0 ? Uses.Length + 1 : 0;
            internal bool Boundary => Arithmetic is not null || Call is not null;
        }

        private bool TryEmitRecordProducts(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Tuple first, Erlang.Pattern.Variable a],
                    Body: Expr.Sequence left
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Tuple second, Erlang.Pattern.Variable b],
                    Body: Expr.Sequence right
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable x, Erlang.Pattern.Variable y],
                    Body: Expr.Tuple { Items: [Expr.Variable outX, Expr.Variable outY] }
                }
            ] || !DistinctBindings(x, y) || outX.Name != x.Name || outY.Name != y.Name
                || !HasTupleTag(first, out var tag) || !HasTupleTag(second, out var next) || !tag.Equals(next)
                || first.Items.Count != second.Items.Count || IsWildcard(a) || IsWildcard(b))
            {
                return false;
            }

            var projected = new List<int>();
            int empty = -1;
            for (int index = 1; index < first.Items.Count; index++)
            {
                if (IsEffectWildcard(first.Items[index]) && IsEffectWildcard(second.Items[index]))
                {
                    continue;
                }

                if (second.Items[index] is not Erlang.Pattern.Variable field || IsWildcard(field))
                {
                    return false;
                }

                if (IsEmptyListPattern(first.Items[index]) && empty < 0)
                {
                    empty = projected.Count;
                }
                else if (first.Items[index] is not Erlang.Pattern.Variable variable || IsWildcard(variable))
                {
                    return false;
                }

                projected.Add(index);
            }

            int Register(int i) => i == projected.Count - 1 ? 0 : i + 2;

            if (empty < 0 || projected.Count + 1 > BeamWire.MaximumArity
                || PlanProductRegion(
                    first,
                    a,
                    projected,
                    Register,
                    left
                ) is not { } onEmpty
                || PlanProductRegion(
                    second,
                    b,
                    projected,
                    Register,
                    right
                ) is not { } onOther)
            {
                return false;
            }

            int other = Label();
            int identity = Label();
            owner.EmitRecordTest(
                identity,
                XRegisterTag,
                0,
                tag,
                first.Items.Count
            );
            for (int index = 0; index < projected.Count; index++)
            {
                owner.EmitTuplePart(0, projected[index], Register(index));
            }

            owner.EmitNilTest(XRegisterTag, Register(empty), other);
            onEmpty();
            Mark(other);
            onOther();
            Mark(identity);
            EmitOwnedRecordHeap(3, 2);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            owner.instructions.WriteByte(Return);

            return true;
        }

        private bool TryEmitListProducts(FunctionDefinition function)
        {
            if (function.Arity < 3 || function.Clauses is not [
                { Guard: null, Patterns: var parameters, Body: Expr.Case { Value: Expr.Variable tested, Clauses: var arms } }]
                || parameters.Any(item => item is not Erlang.Pattern.Variable)
                || parameters[^1] is not Pattern.Variable values
                || parameters[^2] is not Pattern.Variable selector || selector.Name != tested.Name
                || arms is not [_, _, ..,
                {
                    Guard: null, Patterns: [var other], Body: Expr.Sequence
                    {
                        Items: [
                    Expr.Call { Arguments: [var prefix, Expr.List { Tail: null, Items: [_, .., Expr.Variable report] } list] } effect,
                    var result
                ]
                    }
                }]
                || !IsWildcard(other) || !TryResolveOrdinaryCallTarget(effect, out var module)
                || !AttributeLiteral.TryNormalizeConstant(prefix, out var argument)
                || !AttributeLiteral.TryNormalizeConstant(result, out var answer)
                || ReadProductConstants(list.Items.SkipLast(1)) is not { } constants
                || !HasOnlyLocalCalls(function, function.Arity, (_, call) =>
                    call.Arguments[^1] is Expr.List { Tail: null, Items.Count: > 0 }))
            {
                return false;
            }

            var inputs = parameters.Cast<Pattern.Variable>().ToArray();
            int reported = Array.FindIndex(inputs, item => item.Name == report.Name);
            if (reported < 0 || !DistinctBindings(inputs))
            {
                return false;
            }

            int source = function.Arity - 1;
            var branches = new SortedDictionary<Atom, (Action<int> Body, Expr Failure)>(
                Comparer<Atom>.Create((a, b) => TermOrder.Compare(a, b, exact: true)));
            foreach (var row in arms.SkipLast(1))
            {
                if (row is not { Guard: null, Patterns: [Pattern.Literal { Value: Atom key }] })
                {
                    return false;
                }

                var bind = new Expr.Match(selector, new Expr.Literal(key));
                if (row.Body is Expr.Case nested && nested.Value is Expr.Variable v && v.Name == values.Name
                    && PlanGuardedProducts(inputs, bind, nested) is { } nestedBody)
                {
                    if (!branches.TryAdd(key, (nestedBody, nested)))
                    {
                        return false;
                    }

                    continue;
                }

                if (row.Body is not Expr.Sequence
                    {
                        Items: [Expr.Match constant,
                    Expr.Match
                        {
                            Pattern: Pattern.List { Tail: null, Items: { Count: 1 or 2 } fields },
                            Value: Expr.Variable read
                        } match, var product]
                    }
                    || read.Name != values.Name || constant.Pattern is not Pattern.Variable name
                    || !AttributeLiteral.TryNormalizeConstant(constant.Value, out _)
                    || fields.Any(item => item is not Erlang.Pattern.Variable)
                    || !DistinctBindings([.. inputs, name, .. fields.Cast<Pattern.Variable>()]))
                {
                    return false;
                }

                var body = new Expr.Sequence([bind, constant, product]);
                var args = LiveProductInputs(inputs, body);
                if (args is null)
                {
                    return false;
                }

                int head = FreeProductRegister(args, source);
                args.Add((fields[0], head));
                int tail = FreeProductRegister(args, source);
                int second = FreeProductRegister(args, source, tail);
                if (second >= FirstReservedXRegister)
                {
                    return false;
                }
                if (fields.Count == 2)
                {
                    args.Add((fields[1], second));
                }

                if (PlanBoundProducts(args, body, values.Name) is not { } construct || !branches.TryAdd(key, (Emit, match)))
                {
                    return false;
                }

                void Emit(int failure)
                {
                    EmitProductCellRead(source, head, tail);
                    if (fields.Count == 2)
                    {
                        EmitProjectionTest(IsNonemptyList, tail, failure);
                        EmitProductCellRead(tail, second, tail);
                    }

                    owner.Op(IsNil, LabelTag, failure);
                    owner.EmitTypedRegister(tail, ProperListTypeBits);
                    construct();
                }
            }

            int fallback = Label();
            var labels = branches.Reverse().ToDictionary(pair => pair.Key, _ => Label());
            var errors = new List<(int Label, Expr Failure)>();
            owner.EmitMembershipSelect(source - 1, fallback, branches.Select(pair => ((Term)pair.Key, labels[pair.Key])));
            foreach (var (key, branch) in branches.Reverse())
            {
                Mark(labels[key]);
                int failure = Label();
                branch.Body(failure);
                errors.Add((failure, branch.Failure));
            }

            Mark(fallback);
            EmitFrameAllocation(reported + 1, 0, list.Items.Count * ConsHeapWords);
            EmitProductFallback(
                constants,
                argument,
                answer,
                effect,
                module,
                location,
                false,
                reported
            );
            foreach (var (label, failure) in errors)
            {
                Mark(label);
                owner.EmitLine(failure switch
                {
                    Expr.Match { SourceLine: > 0 } failed => new BeamSourceLocation(failed.PreprocessorFile, failed.SourceLine),
                    Expr.Case { SourceLine: > 0 } decision => new BeamSourceLocation(decision.PreprocessorFile, decision.SourceLine),
                    _ => location
                });
                owner.Op(failure is Expr.Case ? CaseEnd : BadMatch, XRegisterTag, source);
            }

            return true;
        }

        private static List<(Pattern, int)>? LiveProductInputs(Pattern.Variable[] inputs, params Expr[] expressions)
        {
            var reads = expressions.SelectMany(LocalFunctionEntries.Walk).OfType<Expr.Variable>().Select(v => v.Name).ToHashSet();
            if (reads.Contains(inputs[^1].Name))
            {
                return null;
            }

            return inputs.SkipLast(2).Select((name, i) => ((Pattern)name, i)).Where(pair => reads.Contains(inputs[pair.i].Name)).ToList();
        }

        private static int FreeProductRegister(List<(Pattern, int)> live, int original, int reserved = -1)
        {
            int x = 0;
            while (x == original || x == reserved || live.Any(pair => pair.Item2 == x))
            {
                x++;
            }

            return x;
        }

        private void EmitProductCellRead(int input, int head, int tail)
        {
            owner.Op(GetList, XRegisterTag, input);
            owner.Operand(XRegisterTag, head);
            owner.Operand(XRegisterTag, tail);
        }

        private static bool SameProductShape(Expr a, Expr b)
        {
            if (a is Expr.RecordConstruction { Wildcard: null } left)
            {
                a = RecordExpressions.Create(left);
            }
            if (b is Expr.RecordConstruction { Wildcard: null } right)
            {
                b = RecordExpressions.Create(right);
            }

            return (a, b) switch
            {
                (Expr.Variable x, Expr.Variable y) => x.Name == y.Name,
                (Expr.Literal x, Expr.Literal y) => TermOrder.Compare(x.Value, y.Value, exact: true) == 0,
                (Expr.Tuple x, Expr.Tuple y) => x.Items.Count == y.Items.Count
                    && x.Items.Zip(y.Items, SameProductShape).All(equal => equal),
                _ => false
            };
        }

        private Action<int>? PlanGuardedProducts(Pattern.Variable[] inputs, Expr.Match bind, Expr.Case decision)
        {
            if (decision.Clauses is not [_, _, ..,
                { Guard: null, Patterns: [Pattern.List { Tail: null, Items: [Pattern.Variable first] }], Body: Expr.Sequence one },
                { Guard: null, Patterns: [Pattern.List { Tail: null, Items: [Pattern.Variable head, Pattern.Variable last] }], Body: Expr.Sequence two }]
                || one.Items is not [Expr.Match { Pattern: Pattern.Variable a }, _]
                || two.Items is not [Expr.Match { Pattern: Pattern.Variable b }, _]
                || !DistinctBindings([.. inputs, a, first]) || !DistinctBindings([.. inputs, b, head, last]))
            {
                return null;
            }

            var tags = new SortedSet<Atom>(Comparer<Atom>.Create((a, b) => TermOrder.Compare(a, b, exact: true)));
            Pattern.Variable[]? captures = null;
            int compared = -1;
            Atom? excluded = null;
            Expr? result = null;
            foreach (var row in decision.Clauses.SkipLast(2))
            {
                if (row is not
                    {
                        Patterns: [Pattern.List
                        {
                            Tail: null, Items: [Pattern.Tuple
                            {
                                Items: [
                        Pattern.Variable member, Pattern.Literal { Value: Atom alternative },
                        Pattern.List { Tail: null, Items: { Count: > 0 } fields }
                    ]
                            }]
                        }],
                        Guard: Expr.Binary
                        {
                            Operator: ErlangOperators.AndAlso,
                            Left: Expr.Binary { Operator: ErlangOperators.NumericEqual, Left: Expr.Variable left, Right: Expr.Variable right },
                            Right: Expr.Binary
                            {
                                Operator: ErlangOperators.NumericNotEqual, Left: Expr.Variable value,
                                Right: Expr.Literal { Value: Atom sentinel }
                            }
                        }
                    } || !tags.Add(alternative) || left.Name != member.Name || right.Name != value.Name
                    || fields.Any(field => field is not Erlang.Pattern.Variable)
                    || !DistinctBindings([.. inputs, member, .. fields.Cast<Pattern.Variable>()]))
                {
                    return null;
                }

                int operand = Array.FindIndex(inputs, v => v.Name == value.Name);
                if (operand < 0 || operand >= inputs.Length - 2
                    || result is not null && (operand != compared || !sentinel.Equals(excluded)
                        || !SameProductShape(row.Body, result)
                        || !fields.Cast<Pattern.Variable>().Select(field => field.Name).SequenceEqual(captures!.Select(field => field.Name))))
                {
                    return null;
                }

                captures = fields.Cast<Pattern.Variable>().ToArray();
                compared = operand;
                excluded = sentinel;
                result = row.Body;
            }

            if (result is null || captures is null || excluded is null
                || LiveProductInputs(
                    inputs,
                    result,
                    one,
                    two
                ) is not { } live)
            {
                return null;
            }

            int source = inputs.Length - 1;
            var occupied = live.Append(((Pattern)inputs[compared], compared)).ToList();
            int item = FreeProductRegister(occupied, source);
            int tail = FreeProductRegister(occupied, source, item);
            int temp = Math.Max(source, Math.Max(item, tail)) + 1;
            if (temp + captures.Length >= FirstReservedXRegister)
            {
                return null;
            }

            var inner = live.Concat(captures.Select((v, i) => ((Pattern)v, temp + 1 + i))).ToList();
            int extra = FreeProductRegister(live, source, item);
            if (extra == tail)
            {
                extra = FreeProductRegister([.. live, (head, item)], source, tail);
            }

            if (PlanBoundProducts(inner, new Expr.Sequence([bind, result]), inputs[^1].Name) is not { } found
                || PlanBoundProducts([.. live, (first, item)], new Expr.Sequence([bind, .. one.Items]), inputs[^1].Name) is not { } single
                || PlanBoundProducts([.. live, (head, item), (last, extra)], new Expr.Sequence([bind, .. two.Items]), inputs[^1].Name) is not { } pair)
            {
                return null;
            }

            return failure =>
            {
                int test = Label();
                int fallback = Label();
                int singleton = Label();
                EmitProductCellRead(source, item, tail);
                EmitTupleArityGuard(item, 3, fallback);
                owner.EmitTuplePart(item, 1, temp);
                owner.EmitMembershipSelect(temp, fallback, tags.Select(tag => ((Term)tag, test)));
                Mark(test);
                owner.EmitTuplePart(item, 2, temp);
                for (int i = 0; i < captures.Length; i++)
                {
                    EmitProjectionTest(IsNonemptyList, temp, fallback);
                    EmitProductCellRead(temp, temp + i + 1, temp);
                }

                owner.EmitNilTest(XRegisterTag, temp, fallback);
                owner.Op(IsNil, LabelTag, fallback);
                owner.EmitTypedRegister(tail, ProperListTypeBits);
                owner.EmitTuplePart(item, 0, temp);
                owner.Op(NumericEqualTest, LabelTag, fallback);
                owner.Operand(XRegisterTag, temp);
                owner.Operand(XRegisterTag, compared);
                owner.Op(ExactNotEqualTest, LabelTag, fallback);
                owner.Operand(XRegisterTag, compared);
                owner.LiteralOperand(excluded);
                found();

                Mark(fallback);
                EmitProjectionTest(IsNonemptyList, tail, singleton);
                EmitProductCellRead(tail, extra, tail);
                owner.Op(IsNil, LabelTag, failure);
                owner.EmitTypedRegister(tail, ProperListTypeBits);
                pair();
                Mark(singleton);
                single();
            };
        }

        private sealed record ReusedPair(Atom Tag, string Field, string Context);

        // Group disjoint tags by arity before choosing where projections belong.
        // The producer precedes every test of the case, including bad inputs.
        private bool TryEmitSavedProductDispatch(FunctionDefinition function)
        {
            if (function.Clauses is not [
                { Patterns: [Pattern.Variable skip, Pattern.Variable seen], Guard: { } guard, Body: Expr.Literal early },
                {
                    Guard: null, Patterns: [Pattern.Variable context, Pattern.Variable input],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match { Pattern: Pattern.Variable output, Value: Expr.Call { Arguments.Count: 0 } producer },
                        Expr.Case { Value: Expr.Variable tested, Clauses: var arms }
                    ]
                    }
                }]
                || !DistinctBindings(skip, seen) || owner.ReadRecordTest(guard) is not { } record || record.Value is not Expr.Variable checkedValue
                || checkedValue.Name != seen.Name || !DistinctBindings(context, input, output) || tested.Name != input.Name
                || producer is not { Module: not null, DynamicRemote: false } || IsImmediateBif(producer)
                || arms is not [_, _, ..,
                {
                    Guard: null, Patterns: [var other], Body: Expr.Sequence
                    {
                        Items: [
                    Expr.Call { Arguments: [var prefix, Expr.List { Tail: null, Items: [_, .., Expr.Variable subject] } list] } effect,
                    var result
                ]
                    }
                }]
                || !IsWildcard(other) || subject.Name != input.Name || !TryResolveOrdinaryCallTarget(effect, out var module)
                || !AttributeLiteral.TryNormalizeConstant(prefix, out var argument)
                || !AttributeLiteral.TryNormalizeConstant(result, out var answer)
                || ReadProductConstants(list.Items.SkipLast(1)) is not { } constants)
            {
                return false;
            }

            var groups = new SortedDictionary<int, SortedDictionary<Atom, (Pattern.Tuple Tuple, Expr Body)>>();
            foreach (var arm in arms.SkipLast(1))
            {
                if (arm is not { Guard: null, Patterns: [Pattern.Tuple tuple] }
                    || !HasTupleTag(tuple, out var tag) || tuple.Items.Count >= BeamWire.MaximumArity
                    || tuple.Items.Skip(1).Any(field => field is not Erlang.Pattern.Variable)
                    || !DistinctBindings([context, input, output, .. tuple.Items.Skip(1).Cast<Pattern.Variable>()]))
                {
                    return false;
                }

                int width = tuple.Items.Count;
                if (!groups.TryGetValue(width, out var rows))
                {
                    rows = new(Comparer<Atom>.Create((a, b) => TermOrder.Compare(a, b, exact: true)));
                    groups.Add(width, rows);
                }
                if (!rows.TryAdd(tag, (tuple, arm.Body)))
                {
                    return false;
                }
            }

            if (groups.Count < 3)
            {
                return false;
            }

            var branches = new List<(int Width, List<(Atom Key, Action Body)> Rows)>();
            foreach (var (width, rows) in groups.Reverse())
            {
                var run = new List<(Atom, Action)>();
                foreach (var (key, row) in rows.Reverse())
                {
                    var fields = row.Tuple.Items.Skip(1).Cast<Pattern.Variable>().ToArray();
                    if (row.Body is Expr.Call call && PlanProjectedTail(
                        call,
                        fields,
                        context,
                        input,
                        output,
                        rows.Count > 1,
                        producer
                    ) is { } tail)
                    {
                        run.Add((key, tail));
                    }
                    else if (row.Body is Expr.Sequence body && rows.Count == 1 && fields.Length == 1
                        && PlanBoundProducts(
                            [(output, 0)],
                            body,
                            input.Name,
                            new ReusedPair(key, fields[0].Name, context.Name)
                        ) is { } build)
                    {
                        run.Add((key, build));
                    }
                    else
                    {
                        return false;
                    }
                }

                branches.Add((width, run));
            }

            int start = Label();
            var targets = branches.Select(branch =>
                (branch.Width, Label: Label(), Rows: branch.Rows.Select(row =>
                    (row.Key, Label: branch.Rows.Count > 1 ? Label() : 0, row.Body)).ToArray())).ToArray();
            int fallback = Label();
            owner.EmitRecordTest(
                start,
                XRegisterTag,
                1,
                record.Name,
                record.Arity
            );
            owner.EmitConstant(early.Value, 0);
            owner.instructions.WriteByte(Return);

            Mark(start);
            EmitFrameAllocation(2, 2);
            SaveOutgoingX(1, 0);
            SaveOutgoingX(0, 1);
            var at = EmitBranchCall(producer, location);
            owner.EmitTupleArityDispatch(
                fallback,
                targets.Reverse().Select(item => (item.Width, item.Label)).ToArray(),
                0,
                YRegisterTag
            );
            foreach (var (width, label, rows) in targets)
            {
                Mark(label);
                owner.EmitTuplePart(
                    0,
                    0,
                    1,
                    YRegisterTag
                );
                if (rows.Length == 1)
                {
                    owner.EmitAtomTest(1, rows[0].Key.Name, fallback);
                    rows[0].Body();

                    continue;
                }

                for (int i = 1; i < width; i++)
                {
                    owner.EmitTuplePart(
                        0,
                        i,
                        i + 1,
                        YRegisterTag
                    );
                }

                owner.EmitMembershipSelect(1, fallback, rows.Reverse().Select(row => ((Term)row.Key, row.Label)));
                foreach (var row in rows)
                {
                    Mark(row.Label);
                    row.Body();
                }
            }

            Mark(fallback);
            EmitOwnedRecordHeap(list.Items.Count * ConsHeapWords, 0);
            EmitProductFallback(
                constants,
                argument,
                answer,
                effect,
                module,
                at,
                true
            );

            return true;
        }

        // With one tag, sink fields to their consuming instruction. A shared
        // successor instead gets the dense projection vector for its arity.
        private Action? PlanProjectedTail(
            Expr.Call call,
            Pattern.Variable[] fields,
            Pattern.Variable context,
            Pattern.Variable input,
            Pattern.Variable output,
            bool shared,
            Expr.Call producer
        )
        {
            if (!HasOrdinaryClosedTryTarget(call) || call.Arguments.Count == 0 || call.Arguments.Count >= FirstReservedXRegister)
            {
                return null;
            }

            int last = call.Arguments.Count - 1;
            var list = call.Arguments[last] as Expr.List;
            if (list is not null && list is not { Tail: null, Items.Count: 1 or 2 })
            {
                return null;
            }

            int Field(Expr e) => e is Expr.Variable v ? Array.FindIndex(fields, field => field.Name == v.Name) + 1 : 0;

            var packed = list?.Items.Select(Field).ToArray() ?? [];
            var x = new List<(int Destination, int Source)>();
            var y = new List<(int Destination, int Source)>();
            var projections = new List<(int Field, int Destination)>();
            for (int i = 0; i < call.Arguments.Count - (list is null ? 0 : 1); i++)
            {
                if (call.Arguments[i] is not Expr.Variable operand)
                {
                    return null;
                }
                if (operand.Name == context.Name || operand.Name == input.Name)
                {
                    y.Add((i, operand.Name == input.Name ? 0 : 1));
                }
                else if (operand.Name == output.Name)
                {
                    x.Add((i, 0));
                }
                else if (Field(operand) > 0)
                {
                    int field = Field(operand);
                    if (!shared)
                    {
                        projections.Add((field, i));
                    }
                    else if (i != field + 1)
                    {
                        x.Add((i, field + 1));
                    }
                }
                else
                {
                    return null;
                }
            }

            // X0 still holds the result. A shared projection must survive
            // construction of the last argument until parallel copies run.
            if (x.Any(move => move.Destination == move.Source) || packed.Contains(0) || !x.Any(move => move.Source == 0)
                || projections.Any(item => item.Destination == 0)
                || list is not null && (last == 0 || x.Any(move => move.Source == last))
                || fields.Length + 2 >= FirstReservedXRegister)
            {
                return null;
            }

            return () =>
            {
                if (packed.Length > 0)
                {
                    EmitOwnedRecordHeap(packed.Length * ConsHeapWords, shared ? fields.Length + 2 : 1);
                    if (!shared)
                    {
                        for (int i = 0; i < packed.Length; i++)
                        {
                            owner.EmitTuplePart(
                                0,
                                packed[i],
                                i + 1,
                                YRegisterTag
                            );
                        }
                    }

                    int tail = shared ? 1 : packed.Length;
                    for (int i = packed.Length - 1; i >= 0; i--)
                    {
                        owner.instructions.WriteByte(PutList);
                        owner.Operand(XRegisterTag, shared ? packed[i] + 1 : i + 1);
                        if (i == packed.Length - 1)
                        {
                            owner.LiteralOperand(Nil.Value);
                        }
                        else
                        {
                            owner.Operand(XRegisterTag, tail);
                        }
                        owner.Operand(XRegisterTag, i == 0 ? last : tail);
                    }
                }

                foreach (var item in projections.OrderBy(item => item.Field))
                {
                    owner.EmitTuplePart(
                        0,
                        item.Field,
                        item.Destination,
                        YRegisterTag
                    );
                }

                owner.EmitOrderedTailMoves(x, [], y);
                EmitBranchTail(call, 2, CallLocation(producer, location));
            };
        }

        // The failure edge must not depend on the destructured argument.
        // Keep the original tuple intact through the common arity check.
        private sealed record SavedProductInputs(Erlang.Pattern.Variable Saved, Expr.Call? Conversion);

        private bool TryEmitSavedCallProducts(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: var parameters, Body: Expr.Sequence
                    {
                        Items: [
                    Expr.Match { Pattern: Erlang.Pattern.Variable saved, Value: Expr.Call produce },
                    Expr.Case
                        {
                            Value: Expr.Call { Arguments: [Expr.Variable input] } select, Clauses: [
                            { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom key }], Body: Expr.Tuple first },
                            { Guard: null, Patterns: [Erlang.Pattern.Variable bound], Body: Expr.Tuple second }
                    ]
                        }
                ]
                    }
                }
                ] || parameters.Any(item => item is not Erlang.Pattern.Variable)
                || parameters[0] is not Erlang.Pattern.Variable original || original.Name != input.Name
                || !DistinctBindings([.. parameters.Cast<Erlang.Pattern.Variable>(), saved, bound])
                || !MatchesVariables(produce.Arguments, parameters.Cast<Erlang.Pattern.Variable>().ToArray())
                || !TryResolveOrdinaryCallTarget(produce, out var producer)
                || !TryResolveOrdinaryCallTarget(select, out var selector)
                || LocalFunctionEntries.Walk(second).OfType<Expr.Call>().ToArray() is not
                    [Expr.Call { Arguments: [Expr.Variable value] } convert]
                || value.Name != bound.Name || !TryResolveOrdinaryCallTarget(convert, out var conversion))
            {
                return false;
            }

            // Each branch is a pure constructor graph after extracting at most
            // one effect. The input is dead when select consumes it. Retain
            // the first result in that same slot through the second call.
            var left = PlanBoundProducts(
                [],
                new Expr.Sequence([first]),
                bound.Name,
                resident: new SavedProductInputs(saved, null)
            );
            var right = PlanBoundProducts(
                [],
                new Expr.Sequence([second]),
                bound.Name,
                resident: new SavedProductInputs(saved, convert)
            );
            if (left is null || right is null)
            {
                return false;
            }

            int otherwise = Label();
            EmitFrameAllocation(function.Arity, 1);
            SaveOutgoingX(0, 0);
            var at = EmitBranchCall(produce with { Module = producer }, location);
            owner.Op(Swap, YRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            at = EmitBranchCall(select with { Module = selector }, at);
            owner.EmitAtomTest(0, key.Name, otherwise);
            left();
            Mark(otherwise);
            EmitBranchCall(convert with { Module = conversion }, at);
            right();

            return true;
        }

        private bool TryEmitTaggedProducts(FunctionDefinition function)
        {
            if (function.Arity < 2 || !CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null
                || owner.IsDeclaredNative((function.Name, function.Arity)) || function.IsInlineFailure)
            {
                return false;
            }

            if (TryEmitSavedCallProducts(function) || TryEmitListProducts(function) || function.Arity == 2 && TryEmitSavedProductDispatch(function))
            {
                return true;
            }

            if (function.Clauses is not [
                { Guard: null, Patterns: var parameters, Body: Expr.Case { Value: Expr.Variable subject, Clauses: var arms } }]
                || parameters.Any(item => item is not Erlang.Pattern.Variable)
                || !DistinctBindings(parameters.Cast<Erlang.Pattern.Variable>().ToArray())
                || parameters[^1] is not Erlang.Pattern.Variable source || source.Name != subject.Name
                || arms is not [{ Patterns: [Pattern.Tuple first] }, _, ..,
                {
                    Guard: null, Patterns: [var other],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Call { Arguments: [var prefix, Expr.List { Tail: null, Items: [_, .., Expr.Variable input] } list] } effect,
                        var result
                    ]
                    }
                }]
                || !IsWildcard(other) || first.Items.Count < 2
                || parameters[0] is not Erlang.Pattern.Variable initial || input.Name != initial.Name
                || !TryResolveOrdinaryCallTarget(effect, out var module)
                || !AttributeLiteral.TryNormalizeConstant(prefix, out var argument)
                || !AttributeLiteral.TryNormalizeConstant(result, out var answer)
                || ReadProductConstants(list.Items.SkipLast(1)) is not { } constants)
            {
                return false;
            }

            int width = first.Items.Count;
            int last = function.Arity - 1;
            if (width + last > BeamWire.MaximumArity)
            {
                return false;
            }

            int Field(int i) => i == width - 1 ? last : i + function.Arity;

            var branches = new SortedDictionary<Atom, Action>(Comparer<Atom>.Create((a, b) => TermOrder.Compare(a, b, exact: true)));
            foreach (var arm in arms.SkipLast(1))
            {
                if (arm is not { Guard: null, Patterns: [Pattern.Tuple tuple] }
                    || !HasTupleTag(tuple, out var tag) || tuple.Items.Count != width
                    || tuple.Items.Skip(1).Any(item => item is not Erlang.Pattern.Variable))
                {
                    return false;
                }

                var projected = parameters.SkipLast(1).Select((item, index) => (item, index)).ToList();
                for (int i = 1; i < width; i++)
                {
                    if (!IsWildcard(tuple.Items[i]))
                    {
                        projected.Add((tuple.Items[i], Field(i)));
                    }
                }

                var body = arm.Body as Expr.Sequence ?? new Expr.Sequence([arm.Body]);
                if (projected.Any(pair => ((Erlang.Pattern.Variable)pair.item).Name == subject.Name)
                    || PlanBoundProducts(projected, body, subject.Name) is not { } construct
                    || !branches.TryAdd(tag, construct))
                {
                    return false;
                }
            }

            var labels = branches.Reverse().ToDictionary(pair => pair.Key, _ => Label());
            int fallback = Label();
            owner.Op(IsTuple, LabelTag, fallback);
            owner.Operand(XRegisterTag, last);
            owner.Op(TestArity, LabelTag, fallback);
            owner.Operand(XRegisterTag, last);
            owner.Operand(BeamWire.UnsignedTag, width);
            for (int i = 0; i < width; i++)
            {
                owner.EmitTuplePart(last, i, Field(i));
            }

            owner.EmitMembershipSelect(Field(0), fallback, branches.Select(pair => ((Term)pair.Key, labels[pair.Key])));
            foreach (var pair in branches.Reverse())
            {
                Mark(labels[pair.Key]);
                pair.Value();
            }

            Mark(fallback);
            EmitFrameAllocation(1, 0, list.Items.Count * ConsHeapWords);
            EmitProductFallback(
                constants,
                argument,
                answer,
                effect,
                module,
                location,
                false
            );

            return true;
        }

        private void EmitProductFallback(
            Term[] constants,
            Term argument,
            Term answer,
            Expr.Call effect,
            string? module,
            BeamSourceLocation at,
            bool saved,
            int register = 0
        )
        {
            owner.instructions.WriteByte(PutList);
            owner.Operand(saved ? YRegisterTag : XRegisterTag, register);
            owner.LiteralOperand(Nil.Value);
            owner.Operand(XRegisterTag, 0);
            for (int i = constants.Length - 1; i >= 0; i--)
            {
                owner.instructions.WriteByte(PutList);
                owner.LiteralOperand(constants[i]);
                owner.Operand(XRegisterTag, 0);
                owner.Operand(XRegisterTag, i == 0 ? 1 : 0);
            }

            if (saved)
            {
                EmitRangeTrim(2, 0);
            }

            owner.EmitConstant(argument, 0);
            EmitEntryCall(new EntryCall(
                effect,
                module,
                [],
                []
            ), at);
            owner.EmitConstant(answer, 0);
            owner.EmitFrameReturn(0);
        }

        private Action? PlanProductRegion(
            Erlang.Pattern.Tuple pattern,
            Erlang.Pattern.Variable state,
            List<int> fields,
            Func<int, int> register,
            Expr.Sequence body
        )
        {
            var projected = new List<(Pattern, int)> { (state, 1) };
            for (int index = fields.Count - 1; index >= 0; index--)
            {
                var field = pattern.Items[fields[index]];
                if (!IsEmptyListPattern(field))
                {
                    projected.Add((field, register(index)));
                }
            }

            return PlanBoundProducts(projected, body, null);
        }

        private Action? PlanBoundProducts(
            List<(Pattern, int)> projected,
            Expr.Sequence body,
            string? consumed,
            ReusedPair? reuse = null,
            SavedProductInputs? resident = null
        )
        {
            var originalPair = reuse is null ? null : new ProductValue { Y = 0 };
            var atoms = new Dictionary<Atom, ProductValue>();
            var bindings = new Dictionary<string, ProductValue>(StringComparer.Ordinal);
            var inputs = new List<ProductValue>();
            var nodes = new List<ProductValue>();
            var nil = new ProductValue { Literal = Nil.Value };

            bool Bind(Pattern target, ProductValue? value) =>
                value is not null && target is Erlang.Pattern.Variable name && !IsWildcard(name)
                && name.Name != consumed && name.Name != reuse?.Field && name.Name != reuse?.Context && bindings.TryAdd(name.Name, value);

            bool Input(Pattern name, int x)
            {
                var input = new ProductValue { X = x };
                inputs.Add(input);

                return Bind(name, input);
            }

            ProductValue? conversion = null;
            if (resident is not null)
            {
                bindings.Add(resident.Saved.Name, new ProductValue { Y = 0 });
                if (resident.Conversion is not null)
                {
                    conversion = new ProductValue { X = 0 };
                    inputs.Add(conversion);
                }
            }

            foreach (var (name, register) in projected)
            {
                if (!Input(name, register))
                {
                    return null;
                }
            }

            ProductValue Append(ProductValue step)
            {
                step.Start = nodes.Count;
                foreach (var value in step.Uses)
                {
                    value.Last = step.Start;
                }

                nodes.Add(step);

                return step;
            }

            ProductValue Product(bool cons, params ProductValue[] args)
            {
                var reused = nodes.FirstOrDefault(step => step.Words > 0 && step.ConsCell == cons && step.Uses.SequenceEqual(args));

                return reused ?? Append(new ProductValue { Uses = args, ConsCell = cons });
            }

            ProductValue? Pure(Expr expression)
            {
                if (ReferenceEquals(expression, resident?.Conversion))
                {
                    return conversion;
                }

                if (reuse is not null && expression is Expr.Tuple
                    {
                        Items: [
                    Expr.Literal { Value: Atom tag }, Expr.Variable field]
                    }
                    && tag.Equals(reuse.Tag) && field.Name == reuse.Field)
                {
                    return originalPair;
                }
                if (expression is Expr.Variable variable)
                {
                    return bindings.GetValueOrDefault(variable.Name);
                }
                if (AttributeLiteral.TryNormalizeConstant(
                    expression,
                    out var literal,
                    bindings.Where(item => item.Value.Literal is not null)
                    .ToDictionary(item => item.Key, item => item.Value.Literal!, StringComparer.Ordinal)
                ))
                {
                    // Intern atom operands for exact product value numbering.
                    if (consumed is not null && literal is Atom atom)
                    {
                        if (!atoms.TryGetValue(atom, out var shared))
                        {
                            shared = new ProductValue { Literal = atom };
                            atoms.Add(atom, shared);
                        }

                        return shared;
                    }

                    return literal is Nil ? nil : new ProductValue { Literal = literal };
                }
                if (expression is Expr.RecordConstruction { Wildcard: null } record)
                {
                    expression = RecordExpressions.Create(record);
                }
                if (expression is Expr.Tuple tuple)
                {
                    var args = new ProductValue[tuple.Items.Count];
                    for (int i = 0; i < args.Length; i++)
                    {
                        int index = consumed is null ? args.Length - 1 - i : i;
                        if (Pure(tuple.Items[index]) is not { } value)
                        {
                            return null;
                        }
                        args[index] = value;
                    }

                    return Product(false, args);
                }
                if (expression is Expr.List list)
                {
                    var result = list.Tail is null ? nil : Pure(list.Tail);
                    if (result is null)
                    {
                        return null;
                    }
                    for (int index = list.Items.Count - 1; index >= 0; index--)
                    {
                        if (Pure(list.Items[index]) is not { } head)
                        {
                            return null;
                        }
                        result = Product(true, head, result);
                    }

                    return result;
                }

                return null;
            }

            ProductValue? Lower(Expr expression)
            {
                if (expression is Expr.Call { Arguments: [var operand] } call)
                {
                    if (!TryResolveOrdinaryCallTarget(call, out var module) || Pure(operand) is not { } argument)
                    {
                        return null;
                    }

                    return Append(new ProductValue
                    {
                        Uses = [argument],
                        Call = new EntryCall(
                            call,
                            module,
                            [],
                            []
                        )
                    });
                }

                if (expression is Expr.Binary operation)
                {
                    if (Pure(operation.Left) is not { } left || Pure(operation.Right) is not { } right)
                    {
                        return null;
                    }
                    if (operation.Operator == ErlangOperators.Append)
                    {
                        var append = new Expr.Call(ErlangModuleNames.Module, operation.Operator, [operation.Left, operation.Right])
                        {
                            SourceLine = operation.SourceLine
                        };

                        return Append(new ProductValue
                        {
                            Uses = [left, right],
                            Call = new EntryCall(
                                append,
                                ErlangModuleNames.Module,
                                [],
                                []
                            )
                        });
                    }
                    if (operation.Operator is ErlangOperators.Plus or ErlangOperators.Minus)
                    {
                        return Append(new ProductValue { Uses = [left, right], Arithmetic = operation, Numeric = true });
                    }

                    return null;
                }

                return Pure(expression);
            }

            bool NumericElement(Expr.Call call, int index)
            {
                if (call.Module is not null || !localFunctions.TryGetValue((call.Function, call.Arguments.Count), out var local))
                {
                    return false;
                }

                return local.Clauses.All(clause =>
                {
                    var result = clause.Body is Expr.Sequence { Items.Count: > 0 } sequence ? sequence.Items[^1] : clause.Body;

                    return result is Expr.Tuple tuple && index < tuple.Items.Count && tuple.Items[index] is
                        (Expr.Binary { Operator: ErlangOperators.Plus or ErlangOperators.Minus } or Expr.Literal { Value: Integer });
                });
            }

            foreach (var expression in body.Items.SkipLast(1))
            {
                if (expression is not Expr.Match match)
                {
                    return null;
                }
                if (consumed is not null)
                {
                    if (!Bind(match.Pattern, Pure(match.Value)))
                    {
                        return null;
                    }

                    continue;
                }
                if (match.Pattern is Erlang.Pattern.Tuple { Items: [var left, var right] })
                {
                    if (match.Value is Expr.Tuple { Items: [var first, var second] })
                    {
                        // Only the right operand may raise. Build the left product after
                        // its checked computation (there are no intervening effects).
                        var rhs = Lower(second);
                        if (!Bind(left, Pure(first)) || !Bind(right, rhs))
                        {
                            return null;
                        }
                    }
                    else if (match.Value is Expr.Call { Module: null, DynamicRemote: false } pair
                        && HasFixedTupleCallResult(pair, 2) && Lower(pair) is { } result)
                    {
                        if (!Bind(left, Append(new ProductValue { Projection = 0, Uses = [result], Numeric = NumericElement(pair, 0) }))
                            || !Bind(right, Append(new ProductValue { Projection = 1, Uses = [result], Numeric = NumericElement(pair, 1) })))
                        {
                            return null;
                        }
                    }
                    else
                    {
                        return null;
                    }
                }
                else if (!Bind(match.Pattern, Lower(match.Value)))
                {
                    return null;
                }
            }

            if (body.Items.Count == 0 || Pure(body.Items[^1]) is not { } output || nodes.LastOrDefault() != output || output.Words <= 0)
            {
                return null;
            }
            output.Last = nodes.Count;

            if (consumed is null && nodes.All(item => item.Words > 0)
                || resident is not null && (nodes.Any(item => item.Words == 0) || conversion is { Last: < 0 }))
            {
                return null;
            }

            int? frame = resident is not null ? 1 : reuse is not null ? 2 : null;

            return ScheduleProductRegion(inputs, nodes, frame);
        }

        private Action? ScheduleProductRegion(List<ProductValue> inputs, List<ProductValue> nodes, int? frame)
        {
            int firstCall = nodes.FindIndex(item => item.Call is not null);
            int allocate = nodes.FindIndex(item => item.Arithmetic is null);
            bool pure = nodes.All(item => item.Words > 0);
            if ((!pure && (firstCall < 0 || allocate <= 0 || firstCall <= allocate)) || nodes.Any(item => item.Last < 0))
            {
                return null;
            }

            var all = inputs.Concat(nodes).ToArray();
            var saved = all.Where(item => nodes.Any(call => call.Call is not null
                && call.Start > item.Start && call.Start < item.Last)).ToArray();
            if (!pure && saved.Length == 0 || saved.Length > BeamWire.MaximumArity
                || saved.Any(item => item.Boundary || item.Start >= 0 && item.Start < allocate))
            {
                return null;
            }

            for (int index = 0; index < saved.Length; index++)
            {
                saved[index].Y = saved.Length - 1 - index;
            }

            int initialized = saved.Count(item => item.Start < firstCall);
            int slots = saved.Length;
            int dense = inputs.Select(item => item.X + 1).DefaultIfEmpty().Max();

            foreach (var node in nodes)
            {
                int index = node.Start;

                bool InX(ProductValue item) => item.Start < index && item.Last >= index
                    && (item.Y < 0 || index <= allocate && item.Start < 0);

                var before = all.Where(InX).ToArray();
                node.Live = before.Select(value => value.X + 1).DefaultIfEmpty().Max();
                if (node.Live > dense || node.Live > BeamWire.MaximumArity)
                {
                    return null;
                }
                if (index == allocate || index > allocate && nodes[index - 1].Boundary && !node.Boundary)
                {
                    node.Heap = nodes.Skip(index).TakeWhile(value => !value.Boundary).Sum(value => value.Words);
                }

                if (node.Call is not null)
                {
                    if (node.Uses.Length == 1)
                    {
                        var argument = node.Uses[0];
                        if (argument.Literal is not null)
                        {
                            return null;
                        }
                        if (argument.Y > 0 && argument.Last == index && slots == saved.Length
                            && saved.All(slot => slot.Start < index) && saved[^1].Last > index)
                        {
                            node.TrimInto = argument.Y;
                            slots--;
                        }
                    }
                    else if (node.Uses.Where((arg, position) => arg.Y >= 0 || arg.X != position).Any())
                    {
                        return null;
                    }
                    node.X = 0;
                    dense = 1;

                    continue;
                }

                if (node.Arithmetic is not null)
                {
                    dense = node.Live;
                }
                if (node.Y < 0)
                {
                    int target = 0;
                    while (before.Any(item => item.Last > index && item.X == target
                        && (item.Y < 0 || index < allocate)))
                    {
                        target++;
                    }
                    if (target >= BeamWire.MaximumArity || target > dense)
                    {
                        return null;
                    }

                    node.X = target;
                    dense = Math.Max(dense, target + 1);
                }
            }

            if (nodes[^1].X != 0)
            {
                return null;
            }

            return () =>
            {
                int remaining = saved.Length;
                var previous = owner.lastEmittedLine;
                foreach (var step in nodes)
                {
                    if (!pure && step.Start == allocate)
                    {
                        EmitFrameAllocation(step.Live, remaining, step.Heap);
                        if (remaining > initialized)
                        {
                            EmitFrameInitialization(0, remaining - initialized);
                        }
                        foreach (var value in inputs.Where(item => item.Y >= 0).OrderBy(item => item.Y))
                        {
                            owner.MoveRegister(
                                XRegisterTag,
                                value.X,
                                YRegisterTag,
                                value.Y
                            );
                        }
                    }
                    else if (step.Heap > 0)
                    {
                        EmitOwnedRecordHeap(step.Heap, step.Live);
                    }

                    int Tag(ProductValue item) => item.Y >= 0 && step.Start >= allocate ? YRegisterTag : XRegisterTag;

                    int Register(ProductValue item) => Tag(item) == YRegisterTag ? item.Y : item.X;

                    void Operand(ProductValue item, bool typed = false)
                    {
                        if (item.Literal is { } literal)
                        {
                            owner.LiteralOperand(literal);
                        }
                        else if (typed && item.Numeric)
                        {
                            owner.EmitTypedRegister(Register(item), NumberTypeBits, registerTag: Tag(item));
                        }
                        else
                        {
                            owner.Operand(Tag(item), Register(item));
                        }
                    }

                    if (step.Call is { } call)
                    {
                        if (step.Uses.Length == 1)
                        {
                            var value = step.Uses[0];
                            if (value.Y >= 0 || value.X != 0)
                            {
                                owner.MoveToX0(Tag(value), Register(value));
                            }
                            if (step.TrimInto >= 0)
                            {
                                // The argument register now holds the last use of this
                                // stack slot. Move the lowest surviving slot into its hole.
                                owner.MoveRegister(
                                    YRegisterTag,
                                    0,
                                    YRegisterTag,
                                    step.TrimInto
                                );
                                saved[^1].Y = step.TrimInto;
                                foreach (var slot in saved)
                                {
                                    slot.Y--;
                                }

                                remaining--;
                                EmitRangeTrim(1, remaining);
                            }
                        }

                        EmitEntryCall(call, previous);
                        previous = CallLocation(call.Call, previous);
                    }
                    else if (step.Arithmetic is { } operation)
                    {
                        owner.EmitArithmeticLine(operation.SourceLine, ref previous);
                        EmitCheckedArithmetic(operation.Operator, step.Live);
                        Operand(step.Uses[0], true);
                        Operand(step.Uses[1], true);
                        Operand(step);
                    }
                    else if (step.Projection >= 0)
                    {
                        owner.Op(GetTupleElement, Tag(step.Uses[0]), Register(step.Uses[0]));
                        owner.Operand(BeamWire.UnsignedTag, step.Projection);
                        Operand(step);
                    }
                    else if (step.ConsCell)
                    {
                        owner.instructions.WriteByte(PutList);
                        Operand(step.Uses[0]);
                        Operand(step.Uses[1]);
                        Operand(step);
                    }
                    else
                    {
                        owner.EmitTupleHeader(Tag(step), step.Uses.Length, Register(step));
                        foreach (var value in step.Uses)
                        {
                            Operand(value);
                        }
                    }
                }

                if (frame is int retained)
                {
                    owner.EmitFrameReturn(retained);
                }
                else if (pure)
                {
                    owner.instructions.WriteByte(Return);
                }
                else
                {
                    owner.EmitFrameReturn(remaining);
                }
            };
        }
    }
}
