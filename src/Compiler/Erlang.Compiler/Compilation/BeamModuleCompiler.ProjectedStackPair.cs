using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private Action<int>? PlanProjectedStackPair(StackReduction plan, bool states, bool values)
        {
            if (plan.Pop is not null || plan.Values is not [var entry]
                || plan.Result is not Expr.Sequence
                {
                    Items: [
                    Expr.Match
                    {
                        Pattern: Erlang.Pattern.Tuple { Items: [var left, var right] },
                        Value: Expr.Variable source
                    } match,
                    Expr.Tuple result]
                }
                || source.Name != entry.Name || parentFunction is not { } function
                || function.Arity != ReductionArgumentCount)
            {
                return null;
            }

            int field = IsEffectWildcard(left) ? 1 : 0;
            if ((field == 0 ? left : right) is not Erlang.Pattern.Variable selected || IsWildcard(selected)
                || !IsEffectWildcard(field == 0 ? right : left)
                || function.Clauses.FirstOrDefault(row => row.Body is Expr.Sequence
                {
                    Items: [
                    Expr.Match { Value: Expr.Sequence { Items: [var read, _] } }, _]
                } && ReferenceEquals(read, plan.Read)) is not { } arm
                || arm.Body is not Expr.Sequence { Items: [Expr.Match { Pattern: Erlang.Pattern.Variable output }, _] }
                || selected.Name == output.Name || arm.Patterns.SelectMany(Semantics.Variables).Contains(selected.Name)
                || Semantics.Variables(plan.Read.Pattern).Contains(selected.Name))
            {
                return null;
            }

            var fields = new List<Term?>();
            foreach (var part in result.Items)
            {
                if (part is Expr.Variable projected && projected.Name == selected.Name)
                {
                    fields.Add(null);
                }
                else if (TryFoldSourceConstant(part, out var literal))
                {
                    fields.Add(literal);
                }
                else
                {
                    return null;
                }
            }

            if (fields.All(item => item is not null))
            {
                return null;
            }

            // The proof is about all elements on all incoming edges. A proper
            // outer spine alone says nothing about the type of the first item.
            int type = owner.ReadProjectedArgumentType((function.Name, function.Arity), 3, element: true);

            return failure =>
            {
                if (!values)
                {
                    owner.EmitNonemptyList(3, failure);
                }

                int invalid = Label();
                owner.EmitListParts(
                    3,
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    3
                );
                owner.Op(IsTuple, LabelTag, invalid);
                if (type == 0)
                {
                    owner.Operand(XRegisterTag, 0);
                }
                else
                {
                    owner.EmitTypedRegister(0, type);
                }

                owner.Op(TestArity, LabelTag, invalid);
                owner.Operand(XRegisterTag, 0);
                owner.Operand(BeamWire.UnsignedTag, 2);
                EmitOwnedRecordHeap(fields.Count + 1 + ConsHeapWords, function.Arity);
                owner.EmitTuplePart(0, field, 0);
                owner.EmitTupleHeader(XRegisterTag, fields.Count);
                foreach (var item in fields)
                {
                    if (item is null)
                    {
                        owner.Operand(XRegisterTag, 0);
                    }
                    else
                    {
                        owner.LiteralOperand(item);
                    }
                }

                owner.Op(PutList, XRegisterTag, 0);
                owner.Operand(XRegisterTag, 3);
                owner.Operand(XRegisterTag, 3);
                EmitStackHead(
                    (Expr.Call)plan.Target.Arguments[0],
                    2,
                    states,
                    true
                );
                if (plan.Key is not null)
                {
                    owner.EmitConstant(plan.Key, 1);
                }

                EmitPreparedTail(plan.Target, location);
                EmitColumnMatchFailure(
                    invalid,
                    match,
                    XRegisterTag,
                    0
                );
            };
        }
    }
}
