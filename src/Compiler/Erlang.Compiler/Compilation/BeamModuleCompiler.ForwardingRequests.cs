using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitForwardingRequests(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || function.Clauses is not [_, _, ..,
                {
                    Guard: null,
                    Patterns: [Erlang.Pattern.Variable ignored, Erlang.Pattern.Variable state],
                    Body: Expr.Tuple { Items: [_, .., Expr.Variable original] } fallback
                }]
                || IsWildcard(state) || state.Name != original.Name || !IndependentVariables([ignored], state))
                return false;

            var constants = new List<Term>();
            foreach (var item in fallback.Items.SkipLast(1))
            {
                if (!TryFoldSourceConstant(item, out var value))
                    return false;

                constants.Add(value);
            }

            var branches = new Dictionary<int, (Atom Tag, Action Emit)>();
            foreach (var row in function.Clauses.SkipLast(1))
            {
                if (row is not
                    {
                        Guard: null, Patterns: [
                        Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom tag }, _, ..] } shape, Erlang.Pattern.Variable input]
                    }
                    || !IndependentVariables(shape.Items.Skip(1), input) || shape.Items.Count >= FirstReservedXRegister)
                    return false;

                var fields = shape.Items.Skip(1).Cast<Erlang.Pattern.Variable>().ToArray();
                if (!DistinctBindings([input, .. fields]) || ReadForwardingRequest(row.Body, fields, input) is not { } emit
                    || !branches.TryAdd(shape.Items.Count, (tag, emit)))
                    return false;
            }

            int miss = Label();
            var labels = branches.Keys.Order().Select(width => (Width: width, Target: Label())).ToArray();
            owner.EmitTupleArityDispatch(miss, labels);
            foreach (var (width, label) in labels.Reverse())
            {
                var arm = branches[width];
                Mark(label);
                owner.EmitTuplePart(0, 0, 2);
                owner.EmitAtomTest(2, arm.Tag.Name, miss);
                arm.Emit();
            }

            Mark(miss);
            EmitOwnedRecordHeap(fallback.Items.Count + 1, 2);
            owner.EmitTupleHeader(XRegisterTag, fallback.Items.Count);
            foreach (var value in constants)
                owner.LiteralOperand(value);

            owner.Operand(XRegisterTag, 1);
            owner.instructions.WriteByte(Return);

            return true;
        }

        private Action? ReadForwardingRequest(Expr body, Erlang.Pattern.Variable[] fields, Erlang.Pattern.Variable state)
        {
            if (body is Expr.Call { Arguments: [Expr.Variable field, Expr.Tuple { Items: [Expr.Literal marker, Expr.Variable previous] }] } batch
                && previous.Name == state.Name && Array.FindIndex(fields, f => f.Name == field.Name) is >= 0 and var index
                && TryResolveOrdinaryCallTarget(batch, out _))
            {
                return () =>
                {
                    EmitOwnedRecordHeap(3, 2);
                    owner.EmitTupleHeader(XRegisterTag, 2, 1);
                    owner.LiteralOperand(marker.Value);
                    owner.Operand(XRegisterTag, 1);
                    owner.EmitTuplePart(0, index + 1, 0);
                    EmitPreparedTail(batch, location);
                };
            }

            if (body is Expr.Call { Arguments: [Expr.Call { Arguments.Count: > 0 } convert, Expr.Variable retained] } pass
                && retained.Name == state.Name && TryResolveOrdinaryCallTarget(convert, out _)
                && TryResolveOrdinaryCallTarget(pass, out _))
            {
                var sources = convert.Arguments.Select(value =>
                    value is Expr.Variable name ? Array.FindIndex(fields, f => name.Name == f.Name) + 1 : 0).ToArray();
                if (sources.Contains(0))
                    return null;

                return () =>
                {
                    EmitFrameAllocation(2, 1);
                    SaveOutgoingX(1, 0);
                    for (int i = 1; i < sources.Length; i++)
                        owner.EmitTuplePart(0, sources[i], i);

                    owner.EmitTuplePart(0, sources[0], 0);
                    var at = EmitBranchCall(convert, location);
                    ReloadOutgoingY(0, 1);
                    EmitProtectedProjectionTail(pass, 1, at);
                };
            }

            if (body is not Expr.Try
                {
                    After: null, Clauses.Count: 0, Body: var expression,
                    Catches: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple { Items.Count: 3 } caught],
                            Body: Expr.Tuple { Items: [Expr.Tuple { Items: [Expr.Literal reason, Expr.Variable recovery] }, Expr.Variable original] }
                        }]
                }
                || !caught.Items.All(item => IsWildcard(item) || item is Erlang.Pattern.Any) || original.Name != state.Name)
                return null;

            while (expression is Expr.Block block)
                expression = block.Body;

            if (expression is not Expr.Call
                {
                    Arguments: [Expr.Tuple
                    {
                        Items: [Expr.Literal tag, Expr.Variable context,
                        Expr.Call { Arguments: [Expr.Variable module, Expr.Variable method, Expr.Variable args] } run]
                    },
                        Expr.Variable source]
                } tail || source.Name != state.Name || !TryResolveOrdinaryCallTarget(tail, out _)
                || !TryResolveOrdinaryCallTarget(run, out _) && !(run.Function == AutoImportNames.Apply && owner.ResolvesErlangBif(run)))
                return null;

            int[] positions = new[] { module, method, args, context }.Select(item => Array.FindIndex(fields, f => item.Name == f.Name) + 1).ToArray();
            if (positions.Contains(0) || recovery.Name != method.Name)
                return null;

            return () =>
            {
                int failed = Label();
                EmitFrameAllocation(2, 4);
                SaveOutgoingX(1, 1);
                SaveOutgoingX(0, 2);
                SaveRequestField(0, positions[1], 0);
                owner.Op(TryEnter, YRegisterTag, 3);
                owner.Operand(LabelTag, failed);
                owner.EmitTuplePart(0, positions[0], 0);
                EmitSavedRecordField(2, positions[2], 2);
                ReloadOutgoingY(0, 1);
                var at = EmitBranchCall(run, location);
                EmitOwnedRecordHeap(4, 1);
                EmitSavedRecordField(2, positions[3], 1);
                owner.EmitTupleHeader(XRegisterTag, 3);
                owner.LiteralOperand(tag.Value);
                owner.Operand(XRegisterTag, 1);
                owner.Operand(XRegisterTag, 0);
                ReloadOutgoingY(1, 1);
                ClearDetailSlots(2);
                EmitBranchCall(tail, at);
                owner.Op(TryEnd, YRegisterTag, 3);
                owner.EmitFrameReturn(4);
                Mark(failed);
                owner.Op(TryCase, YRegisterTag, 3);
                EmitOwnedRecordHeap(6, 0);
                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.LiteralOperand(reason.Value);
                owner.Operand(YRegisterTag, 0);
                owner.EmitTagMatchTuple(0, (XRegisterTag, 0), (YRegisterTag, 1));
                owner.EmitFrameReturn(4);
            };
        }
    }
}
