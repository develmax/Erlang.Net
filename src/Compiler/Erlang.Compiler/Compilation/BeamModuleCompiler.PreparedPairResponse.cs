using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitPreparedPairResponse(FunctionDefinition function, int failure)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || function.IsInlineFailure || owner.receiveScratchRegisters is not null
                || owner.IsDeclaredNative((function.Name, function.Arity))
                || function.Clauses is not [
                {
                    Guard: null, Patterns: [var incoming, .., Erlang.Pattern.Variable last],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match { Pattern: Erlang.Pattern.Variable saved, Value: Expr.Call { Arguments: [Expr.Variable field] } prepare }, ..,
                        Expr.Case
                        {
                            Value: Expr.Call { Arguments: [_, .., Expr.Variable one, Expr.Variable two, Expr.Variable three] } produce,
                            Clauses: [
                            { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom sentinel }], Body: var result },
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Tuple
                                {
                                    Items: [
                                    Erlang.Pattern.Variable left, Erlang.Pattern.Variable right]
                                }], Body: Expr.Call tail
                            }]
                        } decision]
                    } block
                } row]
                || !TryFoldSourceConstant(result, out var fallback) || !TryResolveOrdinaryCallTarget(prepare, out _)
                || !TryResolveOrdinaryCallTarget(produce, out _) || !TryResolveOrdinaryCallTarget(tail, out _)
                || !MatchesVariables(
                    tail.Arguments,
                    left,
                    right,
                    saved
                ) || produce.Arguments.Count >= FirstReservedXRegister)
                return false;

            var record = ReadEventRecord(incoming);
            var primary = record?.Alias ?? incoming as Erlang.Pattern.Variable;
            if (primary is null || primary.Name != one.Name || last.Name != three.Name)
                return false;

            int projection = 0;
            if (record is not null ? !record.Fields.TryGetValue(field.Name, out projection) : primary.Name != field.Name)
                return false;

            Expr.Call? extra = null;
            Erlang.Pattern.Variable middle;
            if (block.Items is [_, Expr.Match { Pattern: Erlang.Pattern.Variable calculated, Value: Expr.Call { Arguments.Count: 0 } compute }, _]
                && row.Patterns.Count == 2 && TryResolveOrdinaryCallTarget(compute, out _))
            {
                extra = compute;
                middle = calculated;
            }
            else if (block.Items.Count == 2 && row.Patterns is [_, Erlang.Pattern.Variable supplied, _])
                middle = supplied;
            else
                return false;

            var locals = record?.Fields.Keys.Select(name => new Erlang.Pattern.Variable(name)) ?? [];
            if (two.Name != middle.Name || !DistinctBindings([primary, last, middle, saved, left, right, .. locals]))
                return false;

            var constants = new List<Term>();
            foreach (var arg in produce.Arguments.SkipLast(3))
            {
                if (!TryFoldSourceConstant(arg, out var value))
                    return false;

                constants.Add(value);
            }

            int absent = Label();
            int invalid = Label();
            int frame = function.Arity + (extra is null ? 0 : 1);
            if (record is not null)
                EmitDetailRecordTest(
                    0,
                    record.Count,
                    record.Tag,
                    failure
                );

            EmitFrameAllocation(function.Arity, frame);
            if (extra is not null)
                EmitFrameInitialization(0, 1);

            for (int i = function.Arity - 1; i >= 0; i--)
                SaveOutgoingX(i, frame - 1 - i);

            if (record is not null)
                owner.EmitTuplePart(0, projection, 0);

            var at = EmitBranchCall(prepare, location);
            int start = constants.Count;
            int retained = extra is null ? frame - 1 : 0;
            if (extra is not null)
            {
                SaveOutgoingX(0, retained);
                at = EmitBranchCall(extra, at);
                ReloadOutgoingY(frame - 1, start);
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    start + 1
                );
                WriteOptions();
                ReloadOutgoingY(1, start + 2);
                ClearDetailSlots(1, 2);
            }
            else
            {
                // The first input dies when loaded into its outbound register.
                // Its slot now holds the preparation result across the call.
                ReloadOutgoingY(1, start + 1);
                ReloadOutgoingY(frame - 1, start);
                SaveOutgoingX(0, retained);
                ReloadOutgoingY(0, start + 2);
                WriteOptions();
                ClearDetailSlots(0, 1);
            }

            owner.EmitConstant(constants[0], 0);
            at = EmitBranchCall(produce, at);
            EmitProjectionTest(IsTuple, 0, absent);
            owner.Op(TestArity, LabelTag, invalid);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitTuplePart(0, 1, 0);
            ReloadOutgoingY(retained, 2);
            owner.Op(Swap, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            EmitProtectedProjectionTail(tail, frame, at);
            Mark(absent);
            owner.EmitAtomTest(0, sentinel.Name, invalid);
            owner.EmitConstant(fallback, 0);
            owner.EmitFrameReturn(frame);
            Mark(invalid);
            var source = CaseSourceLocation(decision);
            EmitCaseEnd(source == at ? null : source);

            return true;

            void WriteOptions()
            {
                for (int i = constants.Count - 1; i > 0; i--)
                    owner.EmitConstant(constants[i], i);
            }
        }
    }
}
