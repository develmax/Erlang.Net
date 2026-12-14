using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitProjectedListAppends(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Guard: null, Patterns: [var nil, Erlang.Pattern.Variable final],
                    Body: Expr.Binary { Operator: ErlangOperators.Append, Left: Expr.Variable left } finish
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Tuple tuple], Tail: Erlang.Pattern.Variable tail },
                        Erlang.Pattern.Variable accumulator],
                    Body: Expr.Call { Arguments: [Expr.Variable rest, var expression] } recur
                }]
                || !IsEmptyListPattern(nil) || !DistinctBindings(final) || final.Name != left.Name
                || !TryFoldSourceConstant(finish.Right, out var suffix)
                || !HasOrdinaryClosedTryTarget(recur) || recur.Function != function.Name || tail.Name != rest.Name
                || tuple.Items.Count < 2 || tuple.Items.Any(field => field is not Erlang.Pattern.Variable)
                || !DistinctBindings([tail, accumulator, .. tuple.Items.Cast<Erlang.Pattern.Variable>()]))
            {
                return false;
            }

            var fields = new List<(int Index, Expr.Binary Append, Term[] Separator)>();
            var names = tuple.Items.Cast<Erlang.Pattern.Variable>().Select(item => item.Name).ToArray();
            while (expression is Expr.Binary
                {
                    Operator: ErlangOperators.Append, Left: Expr.Variable source,
                    Right: Expr.Binary { Operator: ErlangOperators.Append, Left: var separator, Right: var next }
                } append)
            {
                int index = Array.IndexOf(names, source.Name);
                if (index < 0 || AppendPrefix(separator) is not { Count: > 0 } prefix
                    || ReadConstantArguments(prefix) is not { } literals)
                {
                    return false;
                }

                fields.Add((index, append, literals));
                expression = next;
            }

            if (fields.Count < 2 || expression is not Expr.Variable original || original.Name != accumulator.Name)
            {
                return false;
            }

            int failure = owner.nextLabel - 2;
            int empty = Label();
            owner.EmitNonemptyList(0, empty);
            owner.EmitListParts(
                0,
                XRegisterTag,
                2,
                XRegisterTag,
                3
            );
            owner.EmitTupleCheck(2, names.Length, failure);
            EmitFrameAllocation(4, 2, fields[^1].Separator.Length * ConsHeapWords);
            SaveOutgoingX(2, 0);
            SaveOutgoingX(3, 1);
            var at = location;
            for (int i = fields.Count - 1; i >= 0; i--)
            {
                var (index, append, separator) = fields[i];
                bool first = i + 1 == fields.Count;
                if (!first)
                {
                    EmitOwnedRecordHeap(separator.Length * ConsHeapWords, 1);
                }

                int input = first ? 1 : 0;
                for (int j = separator.Length - 1; j >= 0; j--)
                {
                    EmitBranchCons(() => owner.LiteralOperand(separator[j]), input, j == 0 ? 1 : 0);
                    input = 0;
                }

                if (first)
                {
                    owner.EmitTuplePart(2, index, 0);
                }
                else
                {
                    EmitSavedRecordField(0, index, 0);
                }

                if (i == 0)
                {
                    EmitRangeTrim(1, 1);
                }

                owner.EmitArithmeticLine(append.SourceLine, ref at);
                EmitAppend();
            }

            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            ReloadOutgoingY(0, 0);
            EmitPreparedFrameTail(new EntryCall(
                recur,
                null,
                [],
                []
            ), at, 1);
            Mark(empty);
            owner.EmitNilTest(XRegisterTag, 0, failure);
            owner.MoveToX0(XRegisterTag, 1);
            owner.EmitConstant(suffix, 1);
            at = location;
            owner.EmitArithmeticLine(finish.SourceLine, ref at);
            owner.Op(TailExternalCall, BeamWire.UnsignedTag, 2);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, finish.Operator, 2));

            return true;
        }

        private bool TryEmitClosedTagEnvelopes(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Patterns: [Erlang.Pattern.Variable selector, Erlang.Pattern.Variable payload],
                    Guard: Expr.GuardAlternatives { Items.Count: > 1 } choices,
                    Body: Expr.Call
                    {
                        Arguments: [Expr.Tuple
                        {
                            Items: [
                        Expr.Literal first, Expr.Tuple
                            {
                                Items: [
                            Expr.Variable key, Expr.Tuple { Items: [Expr.Literal nested, Expr.Variable amount] }]
                            }]
                        }]
                    } call
                },
                {
                    Patterns: [Erlang.Pattern.Variable other, Erlang.Pattern.Variable data], Guard: { } guard,
                    Body: Expr.Call
                    {
                        Arguments: [Expr.Tuple
                        {
                            Items: [
                        Expr.Literal second, Expr.Tuple { Items: [Expr.Literal label, Expr.Variable supplied] }]
                        }]
                    } fallback
                }]
                || !DistinctBindings(selector, payload) || selector.Name != key.Name || payload.Name != amount.Name
                || !DistinctBindings(other, data) || data.Name != supplied.Name || ReadSelectorAtom(guard, other) is not { } remaining
                || !TryResolveOrdinaryCallTarget(call, out var target, allowControlTransfer: true)
                || !TryResolveOrdinaryCallTarget(fallback, out var direct, allowControlTransfer: true))
            {
                return false;
            }

            var values = new SortedSet<Atom>(AtomDispatchOrder);
            foreach (var condition in choices.Items)
            {
                if (ReadSelectorAtom(condition, selector) is not { } atom || !values.Add(atom))
                {
                    return false;
                }
            }

            if (values.Contains(remaining)
                || !HasOnlyLocalCalls(
                    function,
                    2,
                    (_, edge) =>
                    edge.Arguments[0] is Expr.Literal { Value: Atom atom }
                    && (values.Contains(atom) || atom.Name == remaining.Name)
                ))
            {
                return false;
            }

            int shared = Label();
            int alternate = Label();
            EmitAtomMatrixSelection(
                0,
                alternate,
                values.Select(value => (value, shared)),
                AtomTypeBits
            );
            Mark(shared);
            EmitOwnedRecordHeap(3 * 3, 2);
            owner.EmitTupleHeader(XRegisterTag, 2, 1);
            owner.LiteralOperand(nested.Value);
            owner.Operand(XRegisterTag, 1);
            owner.EmitTagMatchTuple(0, (XRegisterTag, 0), (XRegisterTag, 1));
            EmitTagged(first.Value);
            EmitRegisterTailTarget(call with { Module = target }, 1);
            Mark(alternate);
            EmitOwnedRecordHeap(2 * 3, 2);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(label.Value);
            owner.Operand(XRegisterTag, 1);
            EmitTagged(second.Value);
            EmitRegisterTailTarget(fallback with { Module = direct }, 1);

            return true;

            void EmitTagged(Term tag)
            {
                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.LiteralOperand(tag);
                owner.Operand(XRegisterTag, 0);
            }
        }
    }
}
