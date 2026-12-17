using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private Expr.Call? ReadTupleSizeSeed(FunctionDefinition function)
        {
            if (function.Clauses.Count != 1 || !CanEmitClosedTryTuple(function) || function.IsInlineFailure
                || function.Clauses[0] is not
                {
                    Patterns: [Erlang.Pattern.Variable tuple], Guard: var guard,
                    Body: Expr.Call { Arguments: [Expr.Call size, Expr.Variable source, var initial] } call
                }
                || IsWildcard(tuple) || source.Name != tuple.Name || !IsNilExpression(initial)
                || !IsUnaryBif(guard, AutoImportNames.IsTuple, tuple) || !IsUnaryBif(size, AutoImportNames.TupleSize, tuple)
                || !HasOrdinaryClosedTryTarget(call))
            {
                return null;
            }

            return call;
        }

        private bool TryEmitTupleSizeSeed(FunctionDefinition function, int failure)
        {
            if (owner.receiveScratchRegisters is not null || ReadTupleSizeSeed(function) is not { } seed)
            {
                return false;
            }

            EmitProjectionTest(IsTuple, 0, failure);
            EmitUnaryGuardInstruction(AutoImportNames.TupleSize, 0);
            owner.EmitTypedRegister(0, TupleTypeBits);
            owner.Operand(XRegisterTag, 1);
            owner.EmitConstant(Nil.Value, 2);
            owner.Op(Swap, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            EmitPreparedTail(seed, location);

            return true;
        }

        private sealed record DescendingTupleWalk(
            Integer Limit,
            Integer Delta,
            Expr.Binary Advance,
            Expr.Call Read,
            Expr.Call Step,
            Expr.Call Last,
            Expr.Call Convert,
            Expr.Call Join
        );

        private DescendingTupleWalk? ReadDescendingTupleWalk(FunctionDefinition function)
        {
            if (function.Arity != 3 || !CanEmitClosedTryTuple(function) || function.IsInlineFailure
                || function.Clauses is not [
                {
                    Patterns: [Erlang.Pattern.Variable index, Erlang.Pattern.Variable tuple, Erlang.Pattern.Variable acc],
                    Guard: Expr.Binary
                    {
                        Operator: ErlangOperators.Greater, Left: Expr.Variable active, Right: Expr.Literal { Value: Integer limit }
                    },
                    Body: Expr.Call
                    {
                        Arguments: [
                            Expr.Binary
                        {
                            Operator: ErlangOperators.Minus, Left: Expr.Variable current, Right: Expr.Literal { Value: Integer delta }
                        } advance,
                            Expr.Variable forwarded,
                            Expr.List { Items: [Expr.Call { Function: AutoImportNames.Element } read], Tail: Expr.Variable rest }]
                    } step
                },
                {
                    Guard: null, Patterns: [
                            Erlang.Pattern.Literal end, Erlang.Pattern.Variable source, Erlang.Pattern.Variable saved],
                    Body: Expr.Case
                    {
                        Value: Expr.Call
                        {
                            Function: AutoImportNames.Element,
                            Arguments: [Expr.Literal position, Expr.Variable input]
                        } last,
                        Clauses: [
                        {
                            Guard: var isTuple, Patterns: [Erlang.Pattern.Variable many],
                            Body: Expr.Call
                            {
                                Module: ListModuleNames.Module, Function: ListModuleNames.Append, DynamicRemote: false,
                                Arguments: [Expr.Call convert, Expr.Variable suffix]
                            } append
                        },
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Variable single],
                            Body: Expr.List { Items: [Expr.Variable member], Tail: Expr.Variable remaining }
                        }]
                    }
                }]
                || !DistinctBindings(index, tuple, acc) || !DistinctBindings(source, saved, many) || !DistinctBindings(source, saved, single)
                || index.Name != active.Name || index.Name != current.Name || tuple.Name != forwarded.Name || acc.Name != rest.Name
                || !limit.Equals(end.Value) || !limit.Equals(position.Value) || limit.Value <= 0 || limit.Value >= long.MaxValue
                || delta.Value <= 0 || !MatchesVariables(read.Arguments, index, tuple) || !owner.ResolvesErlangBif(read)
                || step.Function != function.Name || !HasOrdinaryClosedTryTarget(step)
                || source.Name != input.Name || !owner.ResolvesErlangBif(last)
                || !IsUnaryBif(isTuple, AutoImportNames.IsTuple, many) || !IsUnaryBif(convert, AutoImportNames.TupleToList, many)
                || suffix.Name != saved.Name || remaining.Name != saved.Name || member.Name != single.Name)
            {
                return null;
            }

            // All seeds have an integer index, a tuple and a nil accumulator.
            // The only back edge keeps the tuple, subtracts an integer and
            // prepends a single cell. Both return paths preserve a proper list.
            bool seeded = false;
            if (!HasOnlyLocalCalls(
                function,
                function.Arity,
                (caller, site) => ReferenceEquals(site, step)
                    || ReferenceEquals(site, ReadTupleSizeSeed(caller)) && (seeded = true)
            ) || !seeded)
            {
                return null;
            }

            return new(
                limit,
                delta,
                advance,
                read,
                step,
                last,
                convert,
                append
            );
        }

        private bool TryEmitDescendingTupleWalk(FunctionDefinition function, int failure)
        {
            if (owner.receiveScratchRegisters is not null || ReadDescendingTupleWalk(function) is not { } plan)
            {
                return false;
            }

            long end = (long)plan.Limit.Value;
            long first = end + 1;
            int done = Label();
            int single = Label();
            owner.Op(IsGreaterOrEqual, LabelTag, done);
            owner.EmitTypedRegister(0, IntegerTypeBits);
            owner.LiteralOperand(new Integer(first));
            var at = location;
            owner.EmitArithmeticLine(plan.Advance.SourceLine, ref at);
            EmitCheckedArithmetic(plan.Advance.Operator, 3);
            owner.EmitTypedRegister(0, IntegerTypeBits, lower: first);
            owner.LiteralOperand(plan.Delta);
            owner.Operand(XRegisterTag, 3);

            owner.EmitCallLine(plan.Read, at);
            EmitElementInstruction(0);
            owner.EmitTypedRegister(0, IntegerTypeBits, lower: first);
            owner.EmitTypedRegister(1, TupleTypeBits);
            owner.Operand(XRegisterTag, 0);
            EmitOwnedRecordHeap(ConsHeapWords, 4);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), 2, 2);
            owner.MoveToX0(XRegisterTag, 3);
            EmitPreparedTail(plan.Step, at);

            Mark(done);
            owner.Op(ExactEqualTest, LabelTag, failure);
            owner.EmitTypedRegister(0, IntegerTypeBits, upper: end);
            owner.LiteralOperand(plan.Limit);
            owner.EmitCallLine(plan.Last, location);
            EmitElementInstruction(0);
            owner.LiteralOperand(plan.Limit);
            owner.EmitTypedRegister(1, TupleTypeBits);
            owner.Operand(XRegisterTag, 0);
            EmitProjectionTest(IsTuple, 0, single);
            EmitFrameAllocation(3, 1);
            SaveOutgoingX(2, 0);
            at = EmitBranchCall(plan.Convert, CallLocation(plan.Last, location));
            Load(0, 1);
            EmitRetiredBranch(plan.Join, 1, at);

            Mark(single);
            EmitOwnedRecordHeap(ConsHeapWords, 3);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), 2, 0);
            owner.instructions.WriteByte(Return);

            return true;
        }
    }
}
