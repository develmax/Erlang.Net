using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // A distinguished list element updates the first counter and
        // resets any second counter. The default edge keeps the first.
        private bool TryEmitDelimitedCounters(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.Arity is not (2 or 3)
                || function.Clauses is not [
                { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Nil }, ..] } done,
                {
                    Guard: null, Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Literal key], Tail: Erlang.Pattern.Variable rest }, ..],
                    Body: Expr.Call first
                } hit,
                {
                    Guard: null, Patterns: [Erlang.Pattern.List { Items: [var ignored], Tail: Erlang.Pattern.Variable tail }, ..],
                    Body: Expr.Call next
                } miss]
                || !IsWildcard(ignored) || IsWildcard(rest) || IsWildcard(tail)
                || !IndependentVariables(done.Patterns.Skip(1)) || !IndependentVariables([rest, .. hit.Patterns.Skip(1)])
                || !IndependentVariables([tail, .. miss.Patterns.Skip(1)])
                || !Recursive(first, rest) || !Recursive(next, tail)
                || !Step(
                    first.Arguments[1],
                    hit.Patterns[1],
                    out var increment,
                    out var delta
                )
                || miss.Patterns[1] is not Erlang.Pattern.Variable saved || IsWildcard(saved)
                || next.Arguments[1] is not Expr.Variable carry || carry.Name != saved.Name)
            {
                return false;
            }

            Expr.Binary? other = null;
            Integer? amount = null;
            Term? reset = null;
            var counters = done.Patterns.Skip(1).Cast<Erlang.Pattern.Variable>().ToArray();
            if (counters.Any(IsWildcard))
            {
                return false;
            }

            if (function.Arity == 3)
            {
                if (done.Body is not Expr.Tuple tuple || !MatchesVariables(tuple.Items, counters)
                    || !TryFoldSourceConstant(first.Arguments[2], out reset)
                    || !Step(
                        next.Arguments[2],
                        miss.Patterns[2],
                        out other,
                        out amount
                    ))
                {
                    return false;
                }
            }
            else if (done.Body is not Expr.Variable final || final.Name != counters[0].Name)
            {
                return false;
            }

            int width = function.Arity;
            int ordinary = Label();
            int empty = Label();
            owner.EmitNonemptyList(0, empty);
            owner.EmitListParts(
                0,
                XRegisterTag,
                width,
                XRegisterTag,
                0
            );
            owner.Op(ExactEqualTest, LabelTag, ordinary);
            owner.Operand(XRegisterTag, width);
            owner.LiteralOperand(key.Value);
            Add(increment, delta, 1);
            if (reset is not null)
            {
                owner.EmitConstant(reset, 2);
            }

            EmitPreparedTail(first, location);
            Mark(ordinary);
            if (other is not null)
            {
                Add(other, amount!, 2);
            }

            EmitPreparedTail(next, location);
            Mark(empty);
            owner.EmitNilTest(XRegisterTag, 0, failure);
            if (width == 3)
            {
                EmitOwnedRecordHeap(3, width);
                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.Operand(XRegisterTag, 1);
                owner.Operand(XRegisterTag, 2);
            }
            else
            {
                owner.MoveToX0(XRegisterTag, 1);
            }

            owner.instructions.WriteByte(Return);

            return true;

            bool Recursive(Expr.Call call, Erlang.Pattern.Variable source) =>
                call is { Module: null, DynamicRemote: false, Arguments: [Expr.Variable input, ..] }
                && input.Name == source.Name && call.Function == function.Name && call.Arguments.Count == function.Arity;

            static bool Step(
                Expr expression,
                Erlang.Pattern pattern,
                out Expr.Binary op,
                out Integer step
            )
            {
                op = null!;
                step = null!;
                if (pattern is not Erlang.Pattern.Variable input || IsWildcard(input)
                    || expression is not Expr.Binary
                    {
                        Operator: ErlangOperators.Plus,
                        Left: Expr.Variable read, Right: Expr.Literal { Value: Integer value }
                    } add || read.Name != input.Name)
                {
                    return false;
                }

                op = add;
                step = value;

                return true;
            }

            void Add(Expr.Binary addition, Integer value, int register)
            {
                var at = location;
                owner.EmitArithmeticLine(addition.SourceLine, ref at);
                EmitCheckedArithmetic(addition.Operator, register + 1);
                owner.Operand(XRegisterTag, register);
                owner.LiteralOperand(value);
                owner.Operand(XRegisterTag, register);
            }
        }
    }
}
