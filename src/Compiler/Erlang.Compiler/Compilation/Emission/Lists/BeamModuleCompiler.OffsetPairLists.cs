using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private Action? ReadOffsetPairResult(
            Expr body,
            Erlang.Pattern.Variable? first,
            Erlang.Pattern.Variable second,
            bool append,
            Integer? fixedFirst = null
        )
        {
            Term? prefix = null;
            if (append)
            {
                if (body is not Expr.Binary { Operator: ErlangOperators.Append, Left: var text, Right: var items }
                    || !TryFoldSourceConstant(text, out prefix) || prefix is not Cons proper || !ReadProperStringTail(proper))
                {
                    return null;
                }

                body = items;
            }

            if (body is not Expr.List { Tail: null, Items: [var head, var tail] }
                || ReadKeyedPairArithmetic(tail, second) is not { } last)
            {
                return null;
            }

            // Keep the case selector until every shape failure has branched away.
            // At that point X0 may hold the first element. The second stays above the spine cursor.
            var parameters = new Dictionary<string, int>(StringComparer.Ordinal) { [second.Name] = first is null ? 0 : 3 };
            var operations = new List<Expr>();
            Term? constant = null;
            if (first is null)
            {
                if (!TryFoldSourceConstant(head, out constant))
                {
                    return null;
                }
            }
            else if (ReadKeyedPairArithmetic(head, first) is not { Right: Expr.Literal { Value: Integer amount } } operation)
            {
                return null;
            }
            else if (fixedFirst is not null)
            {
                constant = new Integer(operation.Operator == ErlangOperators.Plus
                    ? fixedFirst.Value + amount.Value : fixedFirst.Value - amount.Value);
            }
            else
            {
                parameters.Add(first.Name, append ? 1 : 0);
                operations.Add(operation);
            }

            operations.Add(last);
            if (PlanRegisterArithmetic(
                operations,
                parameters,
                4,
                true
            ) is not { } plan
                || plan.Outputs.Select((item, index) => item.Register == index).Any(ok => !ok))
            {
                return null;
            }

            return () =>
            {
                EmitRegisterArithmetic(plan, owner.lastEmittedLine);
                int suffix = plan.Outputs.Count - 1;
                int destination = append ? 1 : 0;
                EmitOwnedRecordHeap(4, suffix + 1);
                EmitFormatCons(
                    XRegisterTag,
                    suffix,
                    null,
                    0,
                    suffix
                );
                if (constant is null)
                {
                    EmitFormatCons(
                        XRegisterTag,
                        0,
                        XRegisterTag,
                        suffix,
                        destination
                    );
                }
                else
                {
                    owner.instructions.WriteByte(PutList);
                    owner.LiteralOperand(constant);
                    owner.Operand(XRegisterTag, suffix);
                    owner.Operand(XRegisterTag, destination);
                }

                if (prefix is null)
                {
                    owner.instructions.WriteByte(Return);
                }
                else
                {
                    owner.EmitConstant(prefix, 0);
                    owner.Op(TailExternalCall, BeamWire.UnsignedTag, 2);
                    owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, ErlangOperators.Append, 2));
                }
            };
        }

        private bool TryEmitOffsetListAppend(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || function.Arity != 1
                || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.List
                    {
                        Tail: null,
                        Items: [Erlang.Pattern.Variable first, Erlang.Pattern.Variable second]
                    }], Body: var body
                }]
                || !DistinctBindings(first, second))
            {
                return false;
            }

            Action? emit = ReadOffsetPairResult(
                body,
                first,
                second,
                true
            );
            if (emit is null)
            {
                if (body is not Expr.Case
                    {
                        Value: Expr.Variable input, Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Integer selected }],
                            Body: Expr.Case
                            {
                                Value: Expr.Variable extra, Clauses: [
                                { Guard: null, Patterns: [Erlang.Pattern.Literal marker], Body: var result },
                                { Guard: null, Patterns: [var nested], Body: var folded }]
                            }
                        },
                        { Guard: null, Patterns: [var any], Body: var fallback }]
                    }
                    || input.Name != first.Name || extra.Name != second.Name || !IsEffectWildcard(any) || !IsEffectWildcard(nested)
                    || !TryFoldSourceConstant(result, out var literal)
                    || ReadOffsetPairResult(
                        folded,
                        first,
                        second,
                        true,
                        selected
                    ) is not { } known
                    || ReadOffsetPairResult(
                        fallback,
                        first,
                        second,
                        true
                    ) is not { } other)
                {
                    return false;
                }

                emit = () =>
                {
                    int inside = Label();
                    int outside = Label();
                    EmitColumnComparison(1, selected, outside);
                    EmitColumnComparison(3, marker.Value, inside);
                    owner.EmitLiteralReturn(literal);
                    Mark(inside);
                    known();
                    Mark(outside);
                    other();
                };
            }

            owner.EmitNonemptyList(0, failure);
            owner.EmitListParts(
                0,
                XRegisterTag,
                1,
                XRegisterTag,
                2
            );
            owner.EmitNonemptyList(2, failure);
            owner.EmitListParts(
                2,
                XRegisterTag,
                3,
                XRegisterTag,
                2
            );
            owner.EmitNilTest(XRegisterTag, 2, failure);
            emit();

            return true;
        }

        private bool TryEmitPrefixOffsetPairs(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || function.Arity != 1
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Variable source],
                        Body: Expr.Case { Value: Expr.Variable input, Clauses: [.., var arm] } outer
                    }]
                || IsWildcard(source) || source.Name != input.Name
                || arm is not
                {
                    Guard: null, Patterns: [Erlang.Pattern.List { Items.Count: > 0, Tail: Erlang.Pattern.Variable rest } pattern],
                    Body: Expr.Case
                    {
                        Value: Expr.Variable suffix, Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.List
                            {
                                Tail: null, Items: [
                            Erlang.Pattern.Variable first, Erlang.Pattern.Variable second]
                            }], Body: var full
                        },
                        { Guard: null, Patterns: [Erlang.Pattern.List { Tail: null, Items: [Erlang.Pattern.Variable single] }], Body: var shortBody },
                        { Guard: null, Patterns: [var nil], Body: var empty }]
                    } choice
                }
                || rest.Name != suffix.Name || !IsEmptyListPattern(nil) || !TryFoldSourceConstant(empty, out var defaultValue)
                || !DistinctBindings(
                    source,
                    rest,
                    first,
                    second
                ) || !DistinctBindings(source, rest, single)
                || ReadOffsetPairResult(
                    full,
                    first,
                    second,
                    false
                ) is not { } both
                || ReadOffsetPairResult(
                    shortBody,
                    null,
                    single,
                    false
                ) is not { } one
                || pattern.Items.Any(field => field is not Erlang.Pattern.Literal { Value: Integer }))
            {
                return false;
            }

            var prefix = pattern.Items.Cast<Erlang.Pattern.Literal>().Select(field => (Integer)field.Value).ToArray();
            var branches = new SortedDictionary<Term, Action<int>>(Comparer<Term>.Create((a, b) => TermOrder.Compare(a, b, exact: true)));
            foreach (var row in outer.Clauses.SkipLast(1))
            {
                if (row is not { Guard: null, Patterns: [var closed] }
                    || ReadClosedListPattern(closed) is not Cons text || ReadStringKey(text) is not { } key
                    || !TryFoldSourceConstant(row.Body, out var result) || !branches.TryAdd(key.Head, failure =>
                    {
                        EmitColumnComparison(2, key.Tail, failure);
                        owner.EmitLiteralReturn(result);
                    }))
                {
                    return false;
                }
            }

            int wrongTail = 0;
            if (prefix.Length == 0 || !branches.TryAdd(prefix[0], EmitPrefix))
            {
                return false;
            }

            wrongTail = Label();
            int wrongInput = Label();
            owner.EmitNonemptyList(0, wrongInput);
            owner.EmitListParts(
                0,
                XRegisterTag,
                1,
                XRegisterTag,
                2
            );
            if (branches.Count > 1)
            {
                var labels = branches.Keys.Reverse().ToDictionary(key => key, _ => Label());
                owner.EmitMembershipSelect(1, wrongInput, branches.Keys.Select(key => (key, labels[key])));
                foreach (var (key, branch) in branches.Reverse())
                {
                    Mark(labels[key]);
                    branch(wrongInput);
                }
            }
            else
            {
                EmitColumnComparison(1, prefix[0], wrongInput);
                EmitPrefix(wrongInput);
            }

            EmitBinaryCaseFailure(choice, wrongTail, 2);
            EmitBinaryCaseFailure(outer, wrongInput, 0);

            return true;

            void EmitPrefix(int failure)
            {
                for (int i = 1; i < prefix.Length; i++)
                {
                    owner.EmitNonemptyList(2, failure);
                    owner.EmitListParts(
                        2,
                        XRegisterTag,
                        1,
                        XRegisterTag,
                        2
                    );
                    EmitColumnComparison(1, prefix[i], failure);
                }

                int shorter = Label();
                int none = Label();
                owner.EmitNonemptyList(2, none);
                owner.EmitListParts(
                    2,
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    1
                );
                owner.EmitNonemptyList(1, shorter);
                owner.EmitListParts(
                    1,
                    XRegisterTag,
                    3,
                    XRegisterTag,
                    1
                );
                owner.EmitNilTest(XRegisterTag, 1, wrongTail);
                both();
                Mark(shorter);
                owner.EmitNilTest(XRegisterTag, 1, wrongTail);
                one();
                Mark(none);
                owner.EmitNilTest(XRegisterTag, 2, wrongTail);
                owner.EmitLiteralReturn(defaultValue);
            }
        }
    }
}
