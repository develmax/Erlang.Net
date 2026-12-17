using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record MatchedRecordInput(
            Expr.Match Source,
            int Width,
            int Item,
            int Context,
            string Name,
            Atom Tag,
            int Arity,
            Expr.Call Reject,
            Term Reason,
            HashSet<string> Visible
        )
        {
            internal bool Contains(Expr.RecordAccess field) => field.Name == Tag.Name && field.Arity == Arity
                && field.Index > 0 && field.Index < Arity && field.Value is Expr.Variable variable && variable.Name == Name;
        }

        private sealed record FieldConstruction(int[] Reads, int Width, Action<Dictionary<int, int>> Emit);

        private bool TryEmitMatchedRecordDecision(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Arity != 1 || function.IsInlineFailure
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Variable input],
                        Body: Expr.Sequence
                        {
                            Items: [
                        Expr.Match { Pattern: Erlang.Pattern.Tuple shape, Value: Expr.Variable original } read,
                        Expr.If
                            {
                                Clauses: [
                                { Guard: { } guard, Body: Expr.Sequence action },
                                {
                                    Guard: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } },
                                    Body: Expr.Call
                                    {
                                        Arguments: [Expr.Variable context,
                                    Expr.Tuple { Items: [var cause, Expr.Variable bad] }]
                                    } reject
                                }]
                            }]
                        }
                    }]
                || input.Name != original.Name || IsWildcard(input) || !IndependentVariables(shape.Items, input)
                || owner.ReadRecordTest(guard) is not { Value: Expr.Variable item } check
                || item.Name != bad.Name || item.Name == context.Name || !TryFoldSourceConstant(cause, out var reason)
                || !HasOrdinaryClosedTryTarget(reject))
            {
                return false;
            }

            var names = shape.Items.Cast<Erlang.Pattern.Variable>().ToArray();
            int valuePosition = Array.FindIndex(names, variable => !IsWildcard(variable) && variable.Name == item.Name);
            int contextPosition = Array.FindIndex(names, variable => !IsWildcard(variable) && variable.Name == context.Name);
            if (valuePosition < 0 || contextPosition < 0)
            {
                return false;
            }

            var visible = names.Select(name => name.Name).ToHashSet(StringComparer.Ordinal);
            visible.Add(input.Name);
            var plan = new MatchedRecordInput(
                read,
                names.Length,
                valuePosition,
                contextPosition,
                item.Name,
                check.Name,
                check.Arity,
                reject,
                reason,
                visible
            );

            return TryEmitExclusiveFields(plan, action) || TryEmitConvertedField(plan, action);
        }

        private static Dictionary<string, int>? ReadFreshRecordFields(Erlang.Pattern.Tuple tuple, HashSet<string> bound, out Atom tag)
        {
            tag = null!;
            if (tuple.Items is not [Erlang.Pattern.Literal { Value: Atom name }, ..]
                || tuple.Items.Count >= FirstReservedXRegister - 2)
            {
                return null;
            }

            tag = name;
            var fields = new Dictionary<string, int>(StringComparer.Ordinal);
            for (int i = 1; i < tuple.Items.Count; i++)
            {
                if (IsEffectWildcard(tuple.Items[i]))
                {
                    continue;
                }

                if (tuple.Items[i] is not Erlang.Pattern.Variable item || bound.Contains(item.Name) || !fields.TryAdd(item.Name, i))
                {
                    return null;
                }
            }

            return fields;
        }

        private FieldConstruction? ReadFieldConstruction(Expr result, Dictionary<string, int> fields)
        {
            if (result is Expr.RecordConstruction { Wildcard: null } record)
            {
                result = RecordExpressions.Create(record);
            }

            if (result is not Expr.Tuple tuple)
            {
                return null;
            }

            var reads = new SortedSet<int>();
            var operands = new List<Action<Dictionary<int, int>>>();
            foreach (var item in tuple.Items)
            {
                if (item is Expr.Variable variable && fields.TryGetValue(variable.Name, out int index))
                {
                    reads.Add(index);
                    operands.Add(map => owner.Operand(XRegisterTag, map[index]));
                }
                else if (TryFoldSourceConstant(item, out var literal))
                {
                    operands.Add(_ => owner.LiteralOperand(literal));
                }
                else
                {
                    return null;
                }
            }

            return reads.Count == 0 ? null : new(
                reads.ToArray(),
                operands.Count,
                map =>
            {
                owner.EmitTupleHeader(XRegisterTag, operands.Count);
                foreach (var emit in operands)
                {
                    emit(map);
                }
            }
            );
        }

        private void EmitMatchedPair(Term tag, int input, int target = 0)
        {
            owner.EmitTupleHeader(XRegisterTag, 2, target);
            owner.LiteralOperand(tag);
            owner.Operand(XRegisterTag, input);
        }

        private bool TryEmitExclusiveFields(MatchedRecordInput plan, Expr.Sequence body)
        {
            if (body.Items is not [
                Expr.Match { Pattern: Erlang.Pattern.Variable left, Value: Expr.RecordAccess first },
                Expr.Match { Pattern: Erlang.Pattern.Variable right, Value: Expr.RecordAccess second },
                Expr.If
                {
                    Clauses: [
                    {
                        Guard: { } positive, Body: Expr.Sequence
                        {
                            Items: [
                        Expr.Match { Pattern: Erlang.Pattern.Tuple tuple, Value: Expr.Variable checkedValue } nested,
                        Expr.Match { Pattern: Erlang.Pattern.Variable projected, Value: var product },
                        Expr.Tuple { Items: [var outerA, Expr.Tuple { Items: [var innerA, Expr.Variable built] }] }]
                        }
                    },
                    {
                        Guard: { } negative,
                        Body: Expr.Tuple { Items: [var outerB, Expr.Tuple { Items: [var innerB, Expr.Variable retained] }] }
                    },
                    {
                        Guard: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } },
                        Body: Expr.Call
                        {
                            Arguments: [Expr.Variable position,
                            Expr.Tuple { Items: [var reason, Expr.Variable failed] }]
                        } reject
                    }]
                }]
                || !plan.Contains(first) || !plan.Contains(second) || first.Index == second.Index
                || !DistinctBindings(left, right, projected) || plan.Visible.Contains(left.Name) || plan.Visible.Contains(right.Name)
                || plan.Visible.Contains(projected.Name) || checkedValue.Name != right.Name || built.Name != projected.Name
                || retained.Name != left.Name || reject.Function != plan.Reject.Function || !HasOrdinaryClosedTryTarget(reject)
                || failed.Name != plan.Name || ((Expr.Variable)plan.Reject.Arguments[0]).Name != position.Name
                || !TryFoldSourceConstant(reason, out var error) || !error.Equals(plan.Reason)
                || !TryFoldSourceConstant(outerA, out var tagA) || !TryFoldSourceConstant(innerA, out var valueA)
                || !TryFoldSourceConstant(outerB, out var tagB) || !TryFoldSourceConstant(innerB, out var valueB)
                || positive is not Expr.Binary
                {
                    Operator: ErlangOperators.AndAlso,
                    Left: Expr.Binary { Operator: ErlangOperators.ExactEqual, Left: Expr.Variable x, Right: var a },
                    Right: Expr.Binary { Operator: ErlangOperators.ExactNotEqual, Left: Expr.Variable y, Right: var b }
                }
                || negative is not Expr.Binary
                {
                    Operator: ErlangOperators.AndAlso,
                    Left: Expr.Binary { Operator: ErlangOperators.ExactNotEqual, Left: Expr.Variable u, Right: var c },
                    Right: Expr.Binary { Operator: ErlangOperators.ExactEqual, Left: Expr.Variable v, Right: var d }
                }
                || x.Name != left.Name || y.Name != right.Name || u.Name != left.Name || v.Name != right.Name
                || !TryFoldSourceConstant(a, out var zero) || !TryFoldSourceConstant(b, out var empty)
                || !TryFoldSourceConstant(c, out var alt) || !TryFoldSourceConstant(d, out var end)
                || !zero.Equals(alt) || !empty.Equals(end))
            {
                return false;
            }

            var bound = new HashSet<string>(plan.Visible, StringComparer.Ordinal) { left.Name, right.Name, projected.Name };
            if (ReadFreshRecordFields(tuple, bound, out var tag) is not { } fields
                || ReadFieldConstruction(product, fields) is not { } build)
            {
                return false;
            }

            int other = Label();
            int failure = Label();
            int wrongValue = Label();
            int wrongInput = Label();
            EmitTupleArityGuard(0, plan.Width, wrongInput);
            owner.EmitTuplePart(0, plan.Context, 1);
            owner.EmitTuplePart(0, plan.Item, 0);
            owner.EmitRecordTest(
                failure,
                XRegisterTag,
                0,
                plan.Tag,
                plan.Arity
            );
            owner.EmitTuplePart(0, first.Index, 2);
            owner.EmitTuplePart(0, second.Index, 3);
            EmitColumnComparison(2, zero, other);
            EmitColumnComparison(
                3,
                empty,
                failure,
                ExactNotEqualTest
            );
            owner.EmitRecordTest(
                wrongValue,
                XRegisterTag,
                3,
                tag,
                tuple.Items.Count
            );
            EmitOwnedRecordHeap(build.Width + 1 + 6, 4);

            // The final field can consume the input register. All preceding
            // projections must leave it intact for the remaining reads.
            var registers = new Dictionary<int, int>();
            for (int i = 0; i < build.Reads.Length; i++)
            {
                int target = i < 3 ? i : i + 1 == build.Reads.Length ? 3 : i + 1;
                owner.EmitTuplePart(3, build.Reads[i], target);
                registers.Add(build.Reads[i], target);
            }

            build.Emit(registers);
            EmitMatchedPair(valueA, 0);
            EmitMatchedPair(tagA, 0);
            owner.instructions.WriteByte(Return);

            Mark(other);
            EmitColumnComparison(3, empty, failure);
            EmitOwnedRecordHeap(6, 3);
            EmitMatchedPair(valueB, 2);
            EmitMatchedPair(tagB, 0);
            owner.instructions.WriteByte(Return);

            Mark(failure);
            EmitOwnedRecordHeap(3, 2);
            EmitMatchedPair(plan.Reason, 0);
            owner.Op(Swap, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            EmitPreparedTail(plan.Reject, location);
            EmitColumnMatchFailure(
                wrongValue,
                nested,
                XRegisterTag,
                3
            );
            EmitColumnMatchFailure(
                wrongInput,
                plan.Source,
                XRegisterTag,
                0
            );

            return true;
        }

        private bool TryEmitConvertedField(MatchedRecordInput plan, Expr.Sequence body)
        {
            if (body.Items is not [
                Expr.Match
                {
                    Pattern: Erlang.Pattern.Variable result, Value: Expr.Case
                    {
                        Value: Expr.RecordAccess access,
                        Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom kind }, _, ..] } exact],
                            Body: var folded
                        },
                        { Guard: null, Patterns: [var pattern], Body: var conversion },
                        { Guard: null, Patterns: [Erlang.Pattern.Variable retained], Body: Expr.Variable same }]
                    }
                },
                Expr.RecordUpdate
                {
                    Value: Expr.Variable receiver,
                    Fields: [{ Value: Expr.Variable changed } field]
                } update]
                || !plan.Contains(access) || access.Index != field.Index || receiver.Name != plan.Name
                || update.Name != plan.Tag.Name || update.Arity != plan.Arity || changed.Name != result.Name
                || IsWildcard(result) || plan.Visible.Contains(result.Name)
                || IsWildcard(retained) || retained.Name != same.Name || plan.Visible.Contains(retained.Name)
                || !TryFoldSourceConstant(folded, out var defaultValue))
            {
                return false;
            }

            var tests = new Dictionary<int, Term>();
            for (int i = 1; i < exact.Items.Count; i++)
            {
                if (ReadClosedListPattern(exact.Items[i]) is not { } literal)
                {
                    return false;
                }

                tests.Add(i, literal);
            }

            var bound = new HashSet<string>(plan.Visible, StringComparer.Ordinal) { result.Name };
            string? whole = null;
            if (pattern is AliasPattern alias)
            {
                if (!TryReadPatternAlias(alias, out var name, out var shape) || IsWildcard(name) || !bound.Add(name.Name))
                {
                    return false;
                }

                whole = name.Name;
                pattern = shape;
            }

            if (pattern is not Erlang.Pattern.Tuple tuple || tuple.Items.Count != exact.Items.Count
                || ReadFreshRecordFields(tuple, bound, out var nestedTag) is not { } fields || !kind.Equals(nestedTag))
            {
                return false;
            }

            FieldConstruction? build;
            bool preserve = conversion is Expr.RecordUpdate;
            if (conversion is Expr.RecordUpdate { Value: Expr.Variable old } patch)
            {
                if (old.Name != whole || patch.Name != kind.Name || patch.Arity != tuple.Items.Count
                    || patch.Fields.Count == 0)
                {
                    return false;
                }

                var replacements = new SortedDictionary<int, int>();
                foreach (var change in patch.Fields)
                {
                    if (change.Index <= 0 || change.Index >= patch.Arity || change.Value is not Expr.Variable value
                        || !fields.TryGetValue(value.Name, out int source) || !replacements.TryAdd(change.Index, source))
                    {
                        return false;
                    }
                }

                build = new(
                    replacements.Values.Distinct().Order().ToArray(),
                    patch.Arity,
                    map =>
                {
                    var operands = replacements.Select(pair => (pair.Key, XRegisterTag, map[pair.Value], (Term?)null)).ToArray();
                    EmitOwnedRecordUpdate(
                        patch.Arity,
                        XRegisterTag,
                        0,
                        0,
                        operands
                    );
                }
                );
            }
            else
            {
                build = ReadFieldConstruction(conversion, fields);
            }

            if (build is null)
            {
                return false;
            }

            // Both clauses require the nested record. Hoist the fields live
            // on the conversion path and sink tests used only on the exact
            // path. Reuse the first test register after its last comparison.
            var registers = new Dictionary<int, int>();
            foreach (int index in build.Reads.Append(1).Distinct().Order())
            {
                registers.Add(index, registers.Count + 2);
            }

            int scratch = build.Reads.Contains(1) ? registers.Count + 2 : registers[1];
            int finalRead = tests.Keys.Except(registers.Keys).DefaultIfEmpty(-1).Max();
            int convert = Label();
            int apply = Label();
            int failure = Label();
            int invalid = Label();
            EmitTupleArityGuard(0, plan.Width, invalid);
            owner.EmitTuplePart(0, plan.Item, 1);
            owner.EmitRecordTest(
                failure,
                XRegisterTag,
                1,
                plan.Tag,
                plan.Arity
            );
            owner.EmitTuplePart(1, access.Index, 0);
            owner.EmitRecordTest(
                apply,
                XRegisterTag,
                0,
                kind,
                tuple.Items.Count
            );
            foreach (var (index, target) in registers.OrderBy(pair => pair.Key))
            {
                owner.EmitTuplePart(0, index, target);
            }

            foreach (var (index, expected) in tests.OrderBy(pair => pair.Key))
            {
                if (!registers.TryGetValue(index, out int register))
                {
                    register = index == finalRead && !preserve ? 0 : scratch;
                    owner.EmitTuplePart(0, index, register);
                }

                if (expected is Nil)
                {
                    owner.EmitNilTest(XRegisterTag, register, convert);
                }
                else
                {
                    EmitColumnComparison(register, expected, convert);
                }
            }

            owner.EmitConstant(defaultValue, 0);
            JumpTo(apply);
            Mark(convert);
            EmitOwnedRecordHeap(build.Width + 1, build.Reads.Max(index => registers[index]) + 1);
            build.Emit(registers);
            Mark(apply);
            EmitOwnedRecordHeap(update.Arity + 1, 2);
            EmitOwnedRecordUpdate(
                update.Arity,
                XRegisterTag,
                1,
                0,
                [(field.Index, XRegisterTag, 0, null)]
            );
            owner.instructions.WriteByte(Return);

            Mark(failure);
            EmitOwnedRecordHeap(3, 2);
            EmitMatchedPair(plan.Reason, 1, 1);
            owner.EmitTuplePart(0, plan.Context, 0);
            EmitPreparedTail(plan.Reject, location);
            EmitColumnMatchFailure(
                invalid,
                plan.Source,
                XRegisterTag,
                0
            );

            return true;
        }
    }
}
