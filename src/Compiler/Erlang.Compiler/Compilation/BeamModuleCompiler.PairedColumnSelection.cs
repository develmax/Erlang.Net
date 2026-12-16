using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitPairedColumnSelection(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || function.Clauses is not
                [
                {
                    Guard: null, Patterns: [var left, Erlang.Pattern.Tuple right],
                    Body: Expr.Case
                    {
                        Value: Expr.Call { Arguments: [Expr.Variable first, Expr.Variable second] } test,
                        Clauses: [
                        { Guard: null, Patterns: [Erlang.Pattern.Tuple key], Body: var accepted },
                        { Guard: null, Patterns: [Erlang.Pattern.Variable other], Body: var rejected }
                            ]
                    }
                },
                { Guard: null, Patterns: [var a, var b], Body: var fallback }
                ]
                || !IsWildcard(a) || !IsWildcard(b)
                || ReadMapColumn(left) is not { Leaf: Erlang.Pattern.Variable lhs } options
                || !ReadRecordColumns(right, out var record, out var columns)
                || columns is not [{ Index: var member, Value: var inner }]
                || ReadMapColumn(inner) is not { Leaf: Erlang.Pattern.Tuple tagged } data
                || !ReadRecordColumns(tagged, out var tag, out var fields)
                || fields is not [{ Index: var position, Value: Erlang.Pattern.Variable rhs }]
                || !DistinctBindings(lhs, rhs) || other.Name == lhs.Name || other.Name == rhs.Name
                || first.Name != rhs.Name || second.Name != lhs.Name || !TryResolveOrdinaryCallTarget(test, out var module)
                || ReadClosedTuplePatternLiteral(key) is not { } expected
                || !TryFoldSourceConstant(accepted, out var yes) || !TryFoldSourceConstant(rejected, out var no)
                || !TryFoldSourceConstant(fallback, out var miss)
                || !HasOnlyLocalCalls(
                    function,
                    2,
                    (caller, invocation) =>
                    invocation.Arguments[1] is Expr.Variable input && caller.Clauses.Any(row =>
                        HasUnshadowedInvocation(row, invocation)
                        && row.Patterns.Any(pattern => HasEntryAlias(
                            pattern,
                            input.Name,
                            value =>
                            value is Erlang.Pattern.Tuple proven && proven.Items.Count == right.Items.Count
                            && proven.Items[0] is Erlang.Pattern.Literal root && root.Value.Equals(record)
                        )))
                ))
            {
                return false;
            }

            // Delay frame placement until the last field test. The failure
            // paths before that point have no frame and bypass the call.
            int otherwise = Label();
            int missing = Label();
            EmitMapColumn(
                0,
                0,
                options.Path,
                missing
            );
            owner.EmitTuplePart(1, member, 1);
            EmitMapColumn(
                1,
                1,
                data.Path,
                missing
            );
            EmitDetailRecordTest(
                1,
                tagged.Items.Count,
                tag,
                missing
            );
            EmitFrameAllocation(2, 0);
            owner.EmitTuplePart(1, position, 1);
            owner.Op(Swap, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            EmitBranchCall(test with
            {
                Module = module
            }, location);
            owner.Op(ExactEqualTest, LabelTag, otherwise);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(expected);
            owner.EmitConstant(yes, 0);
            owner.EmitFrameReturn(0);
            Mark(otherwise);
            owner.EmitConstant(no, 0);
            owner.EmitFrameReturn(0);
            Mark(missing);
            owner.EmitLiteralReturn(miss);

            return true;
        }
    }
}
