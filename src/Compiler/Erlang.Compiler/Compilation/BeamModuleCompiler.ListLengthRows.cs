using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record ListBound(int Register, bool Strict, Integer Limit);

        private static ListBound[]? ReadListBounds(Expr? guard, Erlang.Pattern.Variable[] fields)
        {
            var result = new List<ListBound>();

            return guard is not null && Append(guard) ? result.ToArray() : null;

            bool Append(Expr condition)
            {
                if (condition is Expr.Binary { Operator: ErlangOperators.AndAlso } both)
                {
                    return Append(both.Left) && Append(both.Right);
                }

                if (condition is not Expr.Binary
                    {
                        Operator: ErlangOperators.Greater or ErlangOperators.GreaterOrEqual,
                        Left: Expr.Variable value, Right: Expr.Literal { Value: Integer limit }
                    } test)
                {
                    return false;
                }

                int index = Array.FindIndex(fields, item => item.Name == value.Name);
                if (index < 0)
                {
                    return false;
                }

                result.Add(new(index == 0 ? 1 : index + 2, test.Operator == ErlangOperators.Greater, limit));

                return true;
            }
        }

        private void EmitListBounds(IEnumerable<ListBound> bounds, int failure)
        {
            foreach (var test in bounds)
            {
                if (test.Strict)
                {
                    owner.Op(IsLess, LabelTag, failure);
                    owner.LiteralOperand(test.Limit);
                    owner.Operand(XRegisterTag, test.Register);
                }
                else
                {
                    owner.Op(IsGreaterOrEqual, LabelTag, failure);
                    owner.Operand(XRegisterTag, test.Register);
                    owner.LiteralOperand(test.Limit);
                }
            }
        }

        private bool TryEmitListLengthRows(FunctionDefinition function, int failure)
        {
            if (function.Clauses is not [_, ..,
                {
                    Patterns: [AliasPattern
                    {
                        Left: Erlang.Pattern.List
                        {
                            Items.Count: >= 2,
                            Tail: AliasPattern
                            {
                                Left: Erlang.Pattern.List { Items: [var head], Tail: { } tail },
                                Right: Erlang.Pattern.Variable suffix
                            }
                        } prefix, Right: Erlang.Pattern.Variable original
                    }],
                    Body: Expr.Sequence { Items: [Expr.Call check, Expr.Variable returned] }
                } last]
                || !IsWildcard(head) || !IsWildcard(tail) || returned.Name != original.Name
                || prefix.Items.Count + 2 >= FirstReservedXRegister || !MatchesVariables(check.Arguments, suffix)
                || !TryResolveOrdinaryCallTarget(check, out _) || !HasProvenListSeed(function))
            {
                return false;
            }

            var fields = prefix.Items.OfType<Erlang.Pattern.Variable>().ToArray();
            if (fields.Length != prefix.Items.Count || !DistinctBindings([.. fields, suffix, original])
                || ReadListBounds(last.Guard, fields) is not { } more)
            {
                return false;
            }

            // Each closed row handles one length. A failed guard cannot
            // enter another row. The final row requires one further cons.
            var rows = new Dictionary<int, ListBound[]>();
            foreach (var clause in function.Clauses.SkipLast(1))
            {
                if (clause is not
                    {
                        Patterns: [AliasPattern
                        {
                            Left: Erlang.Pattern.List { Tail: null } list,
                            Right: Erlang.Pattern.Variable whole
                        }], Body: Expr.Variable value
                    }
                    || value.Name != whole.Name || list.Items.Count < 2 || list.Items.Count > fields.Length)
                {
                    return false;
                }

                var items = list.Items.OfType<Erlang.Pattern.Variable>().ToArray();
                if (items.Length != list.Items.Count || !DistinctBindings([.. items, whole])
                    || ReadListBounds(clause.Guard, items) is not { } bounds || !rows.TryAdd(items.Length, bounds))
                {
                    return false;
                }
            }

            var stops = rows.Keys.Order().ToDictionary(length => length, _ => Label());
            owner.EmitNonemptyList(0, failure);
            owner.EmitListParts(
                0,
                XRegisterTag,
                1,
                XRegisterTag,
                2
            );
            for (int length = 1; length <= fields.Length; length++)
            {
                owner.EmitNonemptyList(2, stops.GetValueOrDefault(length, failure));
                if (length < fields.Length)
                {
                    owner.EmitListParts(
                        2,
                        XRegisterTag,
                        length + 2,
                        XRegisterTag,
                        2
                    );
                }
            }

            EmitListBounds(more, failure);
            EmitFrameAllocation(3, 1);
            SaveOutgoingX(0, 0);
            owner.MoveToX0(XRegisterTag, 2);
            EmitBranchCall(check, location);
            ReloadOutgoingY(0, 0);
            owner.EmitFrameReturn(1);

            foreach (int length in stops.Keys.OrderDescending())
            {
                Mark(stops[length]);
                EmitListBounds(rows[length], failure);
                owner.instructions.WriteByte(Return);
            }

            return true;
        }

        private bool HasProvenListSeed(FunctionDefinition function) =>
            !owner.IsDeclaredNative((function.Name, function.Arity))
            && (owner.HasListEntryFactWithCallResults((function.Name, function.Arity), 0) || HasProperListEntry(function, 0));

        private bool HasOnlyProperSuffixInputs(FunctionDefinition function, Expr.Call recur)
        {
            if (HasProvenListSeed(function))
            {
                return true;
            }

            // A list alias may bind the tail *after* the prefix was matched.
            // Every external seed must dominate that exact call and every
            // recursive call must forward the already validated suffix.
            bool seed = false;
            bool proper = HasOnlyLocalCalls(
                function,
                1,
                (caller, call) =>
            {
                if (ReferenceEquals(call, recur))
                {
                    return true;
                }

                if (caller.Arity != 1 || caller.Name == function.Name || call.Arguments is not [Expr.Variable suffix]
                    || !caller.Clauses.Any(row => row is
                    {
                        Patterns: [AliasPattern { Left: Erlang.Pattern.List { Tail: AliasPattern { Right: Erlang.Pattern.Variable bound } } }],
                        Body: Expr.Sequence { Items: [var action, ..] }
                    } && bound.Name != VariableScopeNames.Wildcard && bound.Name == suffix.Name && ReferenceEquals(action, call)))
                {
                    return false;
                }

                seed = true;

                return HasProvenListSeed(caller);
            }
            );

            return proper && seed;
        }

        private bool TryEmitTerminalListGuard(FunctionDefinition function, int failure)
        {
            if (function.Clauses is not [
                { Patterns: [var empty], Guard: null, Body: Expr.Literal done },
                {
                    Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Literal end], Tail: null }], Guard: null,
                    Body: Expr.Call { Arguments: [Expr.Literal argument] } stop
                },
                {
                    Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Variable field], Tail: Erlang.Pattern.Variable rest }],
                    Guard: var guard, Body: Expr.Call { Module: null, DynamicRemote: false } recur
                }]
                || !IsEmptyListPattern(empty) || !DistinctBindings(field, rest)
                || !TryResolveOrdinaryCallTarget(stop, out _, allowControlTransfer: true)
                || recur.Function != function.Name || !MatchesVariables(recur.Arguments, rest)
                || ReadListBounds(guard, [field]) is not { } bounds || !HasOnlyProperSuffixInputs(function, recur))
            {
                return false;
            }

            int more = Label();
            int nil = Label();
            owner.EmitNonemptyList(0, nil);
            owner.EmitListParts(
                0,
                XRegisterTag,
                1,
                XRegisterTag,
                2
            );
            owner.Op(ExactEqualTest, LabelTag, more);
            owner.Operand(XRegisterTag, 1);
            owner.LiteralOperand(end.Value);
            owner.Op(IsNil, LabelTag, more);
            owner.EmitTypedRegister(2, ProperListTypeBits);
            owner.EmitConstant(argument.Value, 0);
            EmitPreparedTail(stop, location);
            Mark(more);
            EmitListBounds(bounds, failure);
            owner.MoveToX0(XRegisterTag, 2);
            EmitPreparedTail(recur, location);
            Mark(nil);
            owner.EmitLiteralReturn(done.Value);

            return true;
        }
    }
}
