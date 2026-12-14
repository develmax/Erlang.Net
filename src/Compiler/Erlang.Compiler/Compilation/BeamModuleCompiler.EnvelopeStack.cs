using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitEnvelopeStack(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || function.Arity != 3
                || function.Clauses.Count < 3 || ReadEventEnvelope(function.Clauses[0]) is not
                {
                    Result: null, Argument: Erlang.Pattern.List { Tail: null } fields,
                    Row:
                    {
                        Guard: null, Patterns: [_, _, Erlang.Pattern.Variable stack], Body: Expr.Tuple
                        {
                            Items: [
                        Expr.Literal initial, Expr.List
                            {
                                Items: [Expr.Tuple { Items: [Expr.Literal prefix, Expr.Variable selected] }],
                                Tail: Expr.Variable previous
                            }]
                        }
                    }
                } call
                || !IndependentVariables(fields.Items, stack) || IsWildcard(stack) || previous.Name != stack.Name
                || ReadEventEnvelope(function.Clauses[1]) is not
                {
                    Result: not null,
                    Argument: Erlang.Pattern.Literal arity
                } returned)
            {
                return false;
            }

            int column = fields.Items.Cast<Erlang.Pattern.Variable>().Select(field => field.Name).ToList().IndexOf(selected.Name);
            if (column < 0)
            {
                return false;
            }

            var outputs = new List<Action<int>>();
            foreach (var arm in function.Clauses.Skip(1))
            {
                if (ReadEventEnvelope(arm) is not { Result: not null, Argument: Erlang.Pattern.Literal count } row
                    || !row.Key.Equals(call.Key) || !returned.Tag.Equals(row.Tag) || !returned.Owner.Equals(row.Owner)
                    || !returned.Selector.Equals(row.Selector) || !count.Value.Equals(arity.Value)
                    || ReadStackEnvelopeOutput(row, failure, outputs.Count == function.Clauses.Count - 2) is not { } output)
                {
                    return false;
                }

                outputs.Add(output);
            }

            EmitColumnComparison(0, call.Key, failure);
            int triple = Label();
            int pair = Label();
            owner.EmitTupleArityDispatch(failure, [(2, pair), (3, triple)], 1);
            Mark(triple);
            EmitEnvelopeProjection(
                returned,
                3,
                3,
                failure
            );
            EmitColumnComparison(3, arity.Value, failure);
            owner.EmitTuplePart(1, 2, 3);
            for (int i = 0; i < outputs.Count; i++)
            {
                int miss = i + 1 == outputs.Count ? failure : Label();
                outputs[i](miss);
                if (miss != failure)
                {
                    Mark(miss);
                }
            }

            Mark(pair);
            EmitEnvelopeProjection(
                call,
                3,
                3,
                failure
            );
            for (int index = 0; index < fields.Items.Count; index++)
            {
                owner.EmitNonemptyList(3, failure);
                if (index == column)
                {
                    owner.EmitListParts(
                        3,
                        XRegisterTag,
                        4,
                        XRegisterTag,
                        3
                    );
                }
                else
                {
                    owner.Op(GetTail, XRegisterTag, 3);
                    owner.Operand(XRegisterTag, 3);
                }
            }

            owner.EmitNilTest(XRegisterTag, 3, failure);
            EmitOwnedRecordHeap(8, 5);
            EmitMatchedPair(prefix.Value, 4);
            EmitFormatCons(
                XRegisterTag,
                0,
                XRegisterTag,
                2,
                0
            );
            EmitMatchedPair(initial.Value, 0);
            owner.instructions.WriteByte(Return);

            return true;
        }

        private Action<int>? ReadStackEnvelopeOutput(EventEnvelope row, int failure, bool final)
        {
            if (row.Row is not
                {
                    Guard: null, Patterns: [_, _, Erlang.Pattern.List
                    {
                        Items: [
                    Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable head] }],
                        Tail: Erlang.Pattern.Variable tail
                    }],
                    Body: Expr.Tuple
                    {
                        Items: [Expr.List
                        {
                            Tail: null, Items: [var title, Expr.Call
                            {
                                Arguments: [var format,
                    Expr.List { Tail: null, Items: [Expr.Variable first, Expr.Variable second] }]
                            } call]
                        }, Expr.Variable rest]
                    }
                }
                || !TryFoldSourceConstant(title, out var prefix) || !TryFoldSourceConstant(format, out var text)
                || !BindActionCall(ref call) || first.Name != head.Name || rest.Name != tail.Name)
            {
                return null;
            }

            Atom? selector = null;
            if (!final && row.Result is Erlang.Pattern.Tuple
                {
                    Items: [Erlang.Pattern.Literal { Value: Atom key },
                Erlang.Pattern.Variable field]
                } && DistinctBindings(head, tail, field) && second.Name == field.Name)
            {
                selector = key;
            }
            else if (!final || row.Result is not Erlang.Pattern.Variable result || second.Name != result.Name
                || !DistinctBindings(head, tail, result))
            {
                return null;
            }

            return miss =>
            {
                if (selector is not null)
                {
                    owner.EmitRecordTest(
                        miss,
                        XRegisterTag,
                        3,
                        selector,
                        2
                    );
                }

                owner.EmitNonemptyList(2, failure);
                owner.EmitListParts(
                    2,
                    XRegisterTag,
                    4,
                    XRegisterTag,
                    5
                );
                owner.EmitRecordTest(
                    miss,
                    XRegisterTag,
                    4,
                    tag,
                    2
                );
                EmitFrameAllocation(6, 1, 4);
                SaveOutgoingX(5, 0);
                owner.EmitTuplePart(4, 1, 0);
                if (selector is not null)
                {
                    owner.EmitTuplePart(3, 1, 1);
                }

                EmitFormatCons(
                    XRegisterTag,
                    selector is null ? 3 : 1,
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
                owner.EmitConstant(text, 0);
                EmitBranchCall(call, owner.lastEmittedLine);
                EmitPrefixedResultList(prefix, true);
            };
        }
    }
}
