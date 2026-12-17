using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record TaggedColumnList(Atom Tag, (Atom Tag, int Start, int Count)[] Groups);

        // Columns are consumed once, in order. That property allows a reverse
        // builder to overwrite the first input of each group with its cons cell.
        private static TaggedColumnList? ReadTaggedColumnList(Expr expression, Erlang.Pattern.Variable[] columns)
        {
            if (expression is not Expr.Tuple
                {
                    Items: [Expr.Literal { Value: Atom wrapper },
                Expr.List { Items.Count: > 0, Tail: null } rows]
                } || !DistinctBindings(columns))
            {
                return null;
            }

            int start = 0;
            var groups = new List<(Atom, int, int)>();
            foreach (var row in rows.Items)
            {
                if (row is not Expr.Tuple { Items: [Expr.Literal { Value: Atom tag }, _, ..] } tuple)
                {
                    return null;
                }

                int width = tuple.Items.Count - 1;
                if (start + width > columns.Length
                    || !MatchesVariables(tuple.Items.Skip(1).ToArray(), columns[start..(start + width)]))
                {
                    return null;
                }

                groups.Add((tag, start, width));
                start += width;
            }

            return start == columns.Length ? new(wrapper, groups.ToArray()) : null;
        }

        private void EmitTaggedColumnList(TaggedColumnList list, int[]? saved = null)
        {
            int count = list.Groups.Sum(group => group.Count);
            int words = 3 + list.Groups.Length * (2 + ConsHeapWords) + count;
            EmitOwnedRecordHeap(words, saved is null ? count : 1);
            int? tail = null;
            for (int i = list.Groups.Length - 1; i >= 0; i--)
            {
                var (tag, start, width) = list.Groups[i];
                int tuple = saved is null || start == 0 ? start : tail is null ? 1 : 2;
                owner.EmitTupleHeader(XRegisterTag, width + 1, tuple);
                owner.LiteralOperand(tag);
                for (int column = start; column < start + width; column++)
                {
                    if (saved is null || column == 0)
                    {
                        owner.Operand(XRegisterTag, column);
                    }
                    else
                    {
                        owner.Operand(YRegisterTag, saved[column - 1]);
                    }
                }

                int target = saved is null || start == 0 ? start : 1;
                EmitBranchCons(() => owner.Operand(XRegisterTag, tuple), tail, target);
                tail = target;
            }

            EmitWrappingPair(list.Tag, 0);
            if (saved is null)
            {
                owner.instructions.WriteByte(Return);
            }
            else
            {
                owner.EmitFrameReturn(saved.Length);
            }
        }

        private bool TryEmitCheckedColumnPrefix(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Arity + 2 >= FirstReservedXRegister
                || function.Clauses is not [
                { Guard: null, Patterns: [Erlang.Pattern.List { Items.Count: > 0, Tail: Erlang.Pattern.Variable suffix } prefix, ..] } selected,
                { Guard: null } fallback]
                || prefix.Items.Any(item => item is not Erlang.Pattern.Literal)
                || !HasUnconditionalParameters(selected with { Patterns = [suffix, .. selected.Patterns.Skip(1)] })
                || ReadNestedTagResult(selected.Body, suffix) is not { } pair
                || fallback.Patterns.Any(item => item is not Erlang.Pattern.Variable)
                || ReadTaggedColumnList(fallback.Body, fallback.Patterns.Cast<Erlang.Pattern.Variable>().ToArray()) is not { } list)
            {
                return false;
            }

            int failure = Label();
            int head = function.Arity;
            int tail = head + 1;
            int source = 0;
            foreach (var literal in prefix.Items.Cast<Erlang.Pattern.Literal>())
            {
                owner.EmitNonemptyList(source, failure);
                owner.EmitListParts(
                    source,
                    XRegisterTag,
                    head,
                    XRegisterTag,
                    tail
                );
                owner.Op(ExactEqualTest, LabelTag, failure);
                owner.Operand(XRegisterTag, head);
                owner.LiteralOperand(literal.Value);
                source = tail;
            }

            EmitNestedTagResult(pair, tail);
            Mark(failure);
            EmitTaggedColumnList(list);

            return true;
        }

        private bool TryEmitDelimitedColumnList(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Arity + 4 >= FirstReservedXRegister
                || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input, ..],
                    Body: Expr.Case
                    {
                        Value: Expr.Variable selector, Clauses: [
                        {
                            Patterns: [Erlang.Pattern.Tuple
                            {
                                Items: [Erlang.Pattern.Variable first, Erlang.Pattern.Variable second,
                            Erlang.Pattern.List
                                {
                                    Tail: null, Items: [Erlang.Pattern.Variable prefix,
                                Erlang.Pattern.List
                                    {
                                        Tail: null, Items: [Erlang.Pattern.Literal open, Erlang.Pattern.Variable field,
                                    Erlang.Pattern.Literal close]
                                    }]
                                }]
                            }], Guard: { } guard,
                            Body: Expr.Sequence
                            {
                                Items: [
                                Expr.Match { Pattern: Erlang.Pattern.Variable converted, Value: Expr.Call map },
                                Expr.Match
                                {
                                    Pattern: Erlang.Pattern.Variable combined, Value: Expr.Binary
                                    {
                                        Operator: ErlangOperators.Append, Left: Expr.Variable left, Right: Expr.Variable right
                                    } append
                                },
                                var success]
                            }
                        },
                        { Guard: null, Patterns: [var other], Body: var fallback }]
                    }
                } row]
                || input.Name != selector.Name || row.Patterns.Any(pattern => pattern is not Erlang.Pattern.Variable)
                || !IsEffectWildcard(other) || left.Name != prefix.Name || right.Name != converted.Name
                || !MatchesVariables(map.Arguments, field) || !TryResolveOrdinaryCallTarget(map, out var module)
                || PredicateConjuncts(guard).ToArray() is not [var a, var b, var c, var d]
                || !IsDirectStateBif(a, AutoImportNames.IsInteger, first.Name)
                || !IsDirectStateBif(b, AutoImportNames.IsAtom, second.Name)
                || !IsDirectStateBif(c, AutoImportNames.IsList, prefix.Name)
                || !IsDirectStateBif(d, AutoImportNames.IsList, field.Name))
            {
                return false;
            }

            var parameters = row.Patterns.Cast<Erlang.Pattern.Variable>().ToArray();
            if (!DistinctBindings([.. parameters, first, second, prefix, field, converted, combined])
                || ReadTaggedColumnList(fallback, parameters) is not { } ordinary
                || ReadTaggedColumnList(success, [combined, first, .. parameters.Skip(1), second]) is not { } selected)
            {
                return false;
            }

            int failure = Label();
            int outer = function.Arity;
            int savedPrefix = outer + 1;
            int inner = outer + 2;
            int payload = outer + 3;
            owner.EmitTupleCheck(0, 3, failure);
            owner.EmitTuplePart(0, 2, outer);
            Split(outer, savedPrefix);
            Split(outer, inner);
            Split(inner, payload);
            Test(payload, open.Value);
            Split(inner, payload);
            Test(inner, new Cons(close.Value, Nil.Value));
            owner.EmitNilTest(XRegisterTag, outer, failure);
            owner.EmitTuplePart(0, 0, outer);
            Check(IsInteger, outer);
            owner.EmitTuplePart(0, 1, inner);
            Check(IsAtom, inner);
            Check(IsList, savedPrefix);
            Check(IsList, payload);

            int frame = function.Arity + 2;
            EmitFrameAllocation(payload + 1, frame);
            SaveOutgoingX(savedPrefix, 0);
            SaveOutgoingX(outer, 1);
            SaveOutgoingX(inner, 2);
            for (int i = function.Arity - 1; i > 0; i--)
            {
                SaveOutgoingX(i, frame - i);
            }

            owner.MoveToX0(XRegisterTag, payload);
            var at = EmitBranchCall(map with { Module = module }, location);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            ReloadOutgoingY(0, 0);
            EmitRangeTrim(1, frame - 1);
            owner.EmitArithmeticLine(append.SourceLine, ref at);
            EmitAppend();
            int[] slots = [0, .. Enumerable.Range(2, function.Arity - 1).Reverse(), 1];
            EmitTaggedColumnList(selected, slots);
            Mark(failure);
            EmitTaggedColumnList(ordinary);

            return true;

            void Split(int register, int item)
            {
                owner.EmitNonemptyList(register, failure);
                owner.EmitListParts(
                    register,
                    XRegisterTag,
                    item,
                    XRegisterTag,
                    register
                );
            }

            void Test(int register, Term value)
            {
                owner.Op(ExactEqualTest, LabelTag, failure);
                owner.Operand(XRegisterTag, register);
                owner.LiteralOperand(value);
            }

            void Check(byte opcode, int register)
            {
                owner.Op(opcode, LabelTag, failure);
                owner.Operand(XRegisterTag, register);
            }
        }
    }
}
