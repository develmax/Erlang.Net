using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitNestedSingletonChoice(FunctionDefinition function)
        {
            if (function.IsInlineFailure || !CanEmitClosedTryTuple(function) || owner.receiveScratchRegisters is not null
                || function.Clauses is not [{ Guard: null, Patterns: [], Body: var body }])
            {
                return false;
            }

            Action<BeamSourceLocation>? continuation = null;
            string? assigned = null;
            string? wrapped = null;
            if (body is Expr.Sequence
                {
                    Items: [
                Expr.Match { Pattern: Erlang.Pattern.Variable input, Value: var source },
                Expr.Case
                    {
                        Value: Expr.Call check, Clauses: [
                        { Guard: null, Patterns: [Erlang.Pattern.Literal key], Body: var rejected },
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Variable value],
                            Body: Expr.Tuple { Items: [Expr.Literal { Value: Atom tag }, Expr.Variable result] }
                        }]
                    }]
                })
            {
                if (!DistinctBindings(input, value) || value.Name != result.Name
                    || !MatchesVariables(check.Arguments, input) || !BindActionCall(ref check)
                    || !TryFoldSourceConstant(rejected, out var failure))
                {
                    return false;
                }

                assigned = input.Name;
                wrapped = value.Name;
                body = source;
                continuation = previous =>
                {
                    int accept = Label();
                    EmitBranchCall(check, previous);
                    owner.Op(ExactEqualTest, LabelTag, accept);
                    owner.Operand(XRegisterTag, 0);
                    owner.LiteralOperand(key.Value);
                    owner.EmitConstant(failure, 0);
                    owner.EmitFrameReturn();
                    Mark(accept);
                    EmitOwnedRecordHeap(3, 1);
                    EmitWrappingPair(tag, 0);
                    owner.EmitFrameReturn();
                };
            }

            if (body is not Expr.Case
                {
                    Value: Expr.Call { Arguments: [var keyArgument] } fetch, Clauses: [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Tuple
                        {
                            Items: [
                    Erlang.Pattern.Literal { Value: Atom expected }, var inner]
                        }], Body: Expr.Variable returned
                    },
                    { Guard: null, Patterns: [var rest], Body: var alternative }]
                }
                || rest is not (Erlang.Pattern.Any or Erlang.Pattern.Variable)
                || !TryFoldSourceConstant(keyArgument, out var argument) || !BindActionCall(ref fetch)
                || !TryFoldSourceConstant(alternative, out var fallback))
            {
                return false;
            }

            int depth = 0;
            while (inner is Erlang.Pattern.List { Items: [var child], Tail: null })
            {
                inner = child;
                depth++;
            }
            if (depth == 0 || depth >= FirstReservedXRegister
                || inner is not Erlang.Pattern.Variable leaf || !DistinctBindings(leaf) || returned.Name != leaf.Name
                || leaf.Name == assigned || leaf.Name == wrapped
                || rest is Erlang.Pattern.Variable ignored && (ignored.Name == assigned || ignored.Name == wrapped))
            {
                return false;
            }

            int missed = Label();
            EmitFrameAllocation(0, 0);
            owner.EmitConstant(argument, 0);
            var at = EmitBranchCall(fetch, location);
            EmitDetailRecordTest(
                0,
                2,
                expected,
                missed
            );
            owner.EmitTuplePart(0, 1, 0);
            for (int level = 0; level < depth; level++)
            {
                EmitProjectList(
                    level,
                    level + 1,
                    level,
                    missed
                );
            }

            // Keep each outer tail live until the deeper head tests have succeeded.
            for (int level = depth - 1; level >= 0; level--)
            {
                owner.EmitNilTest(XRegisterTag, level, missed);
            }
            owner.MoveToX0(XRegisterTag, depth);

            if (continuation is null)
            {
                owner.EmitFrameReturn();
                Mark(missed);
                owner.EmitConstant(fallback, 0);
                owner.EmitFrameReturn();

                return true;
            }

            int join = Label();
            JumpTo(join);
            Mark(missed);
            owner.EmitConstant(fallback, 0);
            Mark(join);
            continuation(at);

            return true;
        }

        private bool TryEmitLiteralStoppedPrefix(FunctionDefinition function, int failure)
        {
            if (function.IsInlineFailure || !CanEmitClosedTryTuple(function) || owner.receiveScratchRegisters is not null
                || function.Clauses is not [
                { Guard: null, Patterns: [var nil], Body: var empty },
                {
                    Guard: null, Patterns: [Erlang.Pattern.List
                    {
                        Items: [Erlang.Pattern.Literal stop],
                        Tail: Erlang.Pattern.Any or Erlang.Pattern.Variable
                    }], Body: var finished
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.List
                    {
                        Items: [Erlang.Pattern.Variable head],
                        Tail: Erlang.Pattern.Variable tail
                    }], Body: Expr.List
                    {
                        Items: [Expr.Variable item],
                        Tail: Expr.Call { Module: null, DynamicRemote: false } recur
                    }
                }]
                || !IsEmptyListPattern(nil) || !IsNilExpression(empty) || !IsNilExpression(finished)
                || !DistinctBindings(head, tail) || head.Name != item.Name || recur.Function != function.Name
                || !MatchesVariables(recur.Arguments, tail) || !entries.TryGetValue((function.Name, 1), out int entry))
            {
                return false;
            }

            int copy = Label();
            int end = Label();
            EmitProjectList(
                0,
                1,
                0,
                end
            );
            owner.Op(ExactEqualTest, LabelTag, copy);
            owner.Operand(XRegisterTag, 1);
            owner.LiteralOperand(stop.Value);
            owner.EmitLiteralReturn(Nil.Value);
            Mark(copy);
            EmitFrameAllocation(2, 1);
            SaveOutgoingX(1, 0);
            owner.EmitCallLine(recur, location);
            owner.EmitRecursiveCons(owner.LocalCallTarget(function.Name, 1, entry), 1);
            Mark(end);
            owner.EmitNilTest(XRegisterTag, 0, failure);
            owner.instructions.WriteByte(Return);

            return true;
        }
    }
}
