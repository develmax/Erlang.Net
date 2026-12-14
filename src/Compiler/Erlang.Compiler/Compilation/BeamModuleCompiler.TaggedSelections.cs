using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record TaggedSelection(Term Tag, Term Inner, Expr Builder);

        private static TaggedSelection? ReadTaggedSelection(Clause arm, Erlang.Pattern.Variable port, params Erlang.Pattern.Variable[] inputs)
        {
            if (arm.Guard is not null || arm.Body is not Expr.Sequence
                {
                    Items: [
                    Expr.Match { Pattern: Erlang.Pattern.Variable value, Value: var build },
                    Expr.Tuple { Items: [Expr.Literal outer, var item] }
                ]
                }
                || !IndependentVariables(inputs, port, value) || IsWildcard(value) || IsWildcard(port)
                || (item is Expr.RecordConstruction { Wildcard: null } creation ? RecordExpressions.Create(creation) : item)
                    is not Expr.Tuple { Items: [Expr.Literal inner, Expr.Variable made, Expr.Variable argument] }
                || made.Name != value.Name || argument.Name != port.Name)
            {
                return null;
            }

            return new TaggedSelection(outer.Value, inner.Value, build);
        }

        private bool TryEmitTaggedSelections(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                { Patterns: [Erlang.Pattern.List { Items: [AliasPattern alias], Tail: null }, Erlang.Pattern.Variable first] } one,
                { Patterns: [var closed, Erlang.Pattern.Variable second] } two,
                { Patterns: [Erlang.Pattern.Variable input, Erlang.Pattern.Variable last] } rest
                ]
                || !TryReadPatternAlias(alias, out var bound, out var shape) || IsWildcard(bound)
                || shape is not Erlang.Pattern.Tuple tuple || !IndependentVariables(tuple.Items, bound, first)
                || ReadTaggedSelection(one, first, [bound, .. tuple.Items.Cast<Erlang.Pattern.Variable>()]) is not { Builder: Expr.Call single } projected
                || !MatchesVariables(single.Arguments, bound) || !HasOrdinaryClosedTryTarget(single)
                || ReadClosedListPattern(closed) is not Cons { Head: Atom key } sentinel
                || ReadTaggedSelection(two, second) is not { } literal || !TryFoldSourceConstant(literal.Builder, out var constant)
                || IsWildcard(input) || ReadTaggedSelection(rest, last, input) is not { Builder: Expr.Call fallback } other
                || !MatchesVariables(fallback.Arguments, input) || !HasOrdinaryClosedTryTarget(fallback))
            {
                return false;
            }

            int compare = Label();
            int otherwise = Label();
            EmitProjectList(
                0,
                2,
                3,
                otherwise
            );
            EmitProjectionTest(IsTuple, 2, compare);
            EmitProjectionTest(TestArity, 2, otherwise);
            owner.Operand(BeamWire.UnsignedTag, tuple.Items.Count);
            EmitProjectionTest(IsNil, 3, otherwise);
            Invoke(projected, single, 2);
            Mark(compare);
            EmitProjectionTest(ExactEqualTest, 2, otherwise);
            owner.LiteralOperand(key);
            EmitProjectionTest(ExactEqualTest, 3, otherwise);
            owner.LiteralOperand(sentinel.Tail);
            Pack(literal, constant);
            Mark(otherwise);
            Invoke(other, fallback, 0);

            return true;

            void Invoke(TaggedSelection row, Expr.Call call, int source)
            {
                EmitFrameAllocation(source == 0 ? 2 : source + 1, 1);
                SaveOutgoingX(1, 0);
                if (source != 0)
                {
                    owner.MoveToX0(XRegisterTag, source);
                }

                EmitBranchCall(call, location);
                Pack(row, null);
            }

            void Pack(TaggedSelection row, Term? value)
            {
                EmitOwnedRecordHeap(7, value is null ? 1 : 2);
                owner.EmitTupleHeader(XRegisterTag, 3);
                owner.LiteralOperand(row.Inner);
                if (value is null)
                {
                    owner.Operand(XRegisterTag, 0);
                    owner.Operand(YRegisterTag, 0);
                }
                else
                {
                    owner.LiteralOperand(value);
                    owner.Operand(XRegisterTag, 1);
                }

                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.LiteralOperand(row.Tag);
                owner.Operand(XRegisterTag, 0);
                if (value is null)
                {
                    owner.EmitFrameReturn(1);
                }
                else
                {
                    owner.instructions.WriteByte(Return);
                }
            }
        }
    }
}
