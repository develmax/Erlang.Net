using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitGuardedFieldTable(FunctionDefinition function, int failure)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable ignored, AliasPattern alias],
                    Body: Expr.Case { Value: Expr.RecordAccess { Value: Expr.Variable receiver } access } decision
                }]
                || !TryReadPatternAlias(alias, out var record, out var pattern) || pattern is not Erlang.Pattern.Tuple tuple
                || ReadSingleTupleField(tuple) is not { Field: Erlang.Pattern.Variable value } field
                || !DistinctBindings(record, value) || !IsWildcard(ignored) && !DistinctBindings(ignored, record, value)
                || record.Name != receiver.Name || field.Tag.Name != access.Name || tuple.Items.Count != access.Arity
                || access.Index == field.Index || decision.Clauses.Count < 2 || CaseSourceLocation(decision) is not { } source)
            {
                return false;
            }

            var groups = new SortedDictionary<Atom, List<(byte Guard, Action Emit)>>(Comparer<Atom>.Create(CompareAtoms));
            foreach (var row in decision.Clauses)
            {
                if (row.Patterns is not [Erlang.Pattern.Literal { Value: Atom key }])
                {
                    return false;
                }

                if (!groups.TryGetValue(key, out var group))
                {
                    group = [];
                    groups.Add(key, group);
                }

                byte test = 0;
                if (row.Guard is Expr.Call { Arguments: [Expr.Variable tested] } predicate && tested.Name == value.Name
                    && owner.ResolvesErlangBif(predicate) && TypeGuardOpcode(predicate) is > 0 and var opcode)
                {
                    test = opcode;
                }
                else if (row.Guard is not null)
                {
                    return false;
                }

                if (group.Any(step => step.Guard == 0) || ReadFieldEffect(row.Body) is not { } emit)
                {
                    return false;
                }

                group.Add((test, emit));
            }

            if (groups.Count < 2 || groups.Values.Any(group => group[^1].Guard != 0))
            {
                return false;
            }

            // X0 is the extracted field. Test the discriminator in X2 so an unmatched
            // key and each failed guard still see the original selector and record.
            owner.EmitRecordTest(
                failure,
                XRegisterTag,
                1,
                field.Tag,
                access.Arity
            );
            owner.EmitTuplePart(1, field.Index, 0);
            owner.EmitTuplePart(1, access.Index, 2);
            var labels = groups.Keys.Reverse().ToDictionary(key => key, _ => Label());
            int invalid = Label();
            EmitAtomMatrixSelection(2, invalid, groups.Keys.Select(key => (key, labels[key])));
            foreach (var key in groups.Keys.Reverse())
            {
                Mark(labels[key]);
                foreach (var step in groups[key])
                {
                    if (step.Guard == 0)
                    {
                        step.Emit();
                        break;
                    }

                    int next = Label();
                    EmitProjectionTest(step.Guard, 0, next);
                    step.Emit();
                    Mark(next);
                }
            }

            Mark(invalid);
            owner.EmitLine(source);
            owner.Op(CaseEnd, XRegisterTag, 2);

            return true;

            bool BelongsToRecord(Expr.RecordAccess read) =>
                read.Name == access.Name && read.Arity == access.Arity && read.Value is Expr.Variable state && state.Name == record.Name;

            Action? ReadFieldEffect(Expr body)
            {
                if (body is Expr.Literal literal)
                {
                    return () => owner.EmitLiteralReturn(literal.Value);
                }

                if (body is not Expr.Sequence sequence)
                {
                    return null;
                }

                var effects = sequence.Items.ToList();
                Expr.Binary? message = null;
                Term? payload = null;
                Expr.Call? finish = null;
                if (effects[0] is Expr.Binary
                    {
                        Operator: ErlangOperators.Send, Left: Expr.Variable target,
                        Right: Expr.Tuple { Items: [Expr.Call { Function: AutoImportNames.Self, Arguments.Count: 0 } self, var data] }
                    } send && target.Name == value.Name && owner.ResolvesErlangBif(self)
                    && AttributeLiteral.TryNormalizeConstant(data, out payload))
                {
                    message = send;
                    effects.RemoveAt(0);
                    int last = effects.Count == 1 ? 0 : 1;
                    if (effects.Count <= last || effects[last] is not Expr.Call { Arguments: [Expr.Variable arg] } end
                        || arg.Name != value.Name || !TryResolveOrdinaryCallTarget(end, out _)
                            && !(end.Function == AutoImportNames.PortClose && owner.ResolvesErlangBif(end)))
                    {
                        return null;
                    }

                    finish = end;
                    effects.RemoveAt(last);
                }

                if (message is not null && effects.Count == 0)
                {
                    return () =>
                    {
                        var previous = EmitFieldSend(message, payload!, false);
                        Load(0);
                        EmitBranchTail(finish!, 1, previous);
                    };
                }

                if (effects is not [
                    Expr.Match
                    {
                        Pattern: Erlang.Pattern.Variable bound, Value: Expr.Call
                        {
                            Arguments: [
                        Expr.RecordAccess left, Expr.RecordAccess right]
                        } compute
                    },
                    Expr.If
                    {
                        Clauses: [
                        {
                            Guard: Expr.Binary
                            {
                                Operator: ErlangOperators.NumericNotEqual or ErlangOperators.ExactNotEqual,
                                Left: Expr.Variable tested, Right: Expr.Literal expected
                            } comparison,
                            Body: Expr.Call { Arguments: [Expr.Tuple { Items: [Expr.Literal { Value: Atom tag }, Expr.Variable forwarded] }] } reject
                        },
                        { Guard: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }, Body: Expr.Literal accepted }]
                    }]
                    || !BelongsToRecord(left) || !BelongsToRecord(right) || !DistinctBindings(bound, record, value)
                    || !IsWildcard(ignored) && bound.Name == ignored.Name || tested.Name != bound.Name || forwarded.Name != bound.Name
                    || !TryResolveOrdinaryCallTarget(compute, out _) || !TryResolveOrdinaryCallTarget(reject, out _, allowControlTransfer: true))
                {
                    return null;
                }

                int type = ReadCallResultUnion(compute);

                return () =>
                {
                    int mismatch = Label();
                    var previous = location;
                    if (message is null)
                    {
                        EmitFrameAllocation(2, 0);
                        owner.EmitTuplePart(1, left.Index, 0);
                        owner.EmitTuplePart(1, right.Index, 1);
                    }
                    else
                    {
                        previous = EmitFieldSend(message, payload!, true);
                        EmitSavedRecordField(1, left.Index, 0);
                        EmitSavedRecordField(1, right.Index, 1);
                        EmitFrameInitialization(1, 2);
                    }

                    previous = EmitBranchCall(compute, previous);
                    int slots = 0;
                    int register = 0;
                    int bank = XRegisterTag;
                    if (finish is not null)
                    {
                        slots = 2;
                        register = 1;
                        bank = YRegisterTag;
                        SaveOutgoingX(0, 1);
                        Load(0);
                        EmitFrameInitialization(0, 1);
                        previous = EmitBranchCall(finish, previous);
                    }

                    owner.Op(comparison.Operator == ErlangOperators.NumericNotEqual ? NumericEqualTest : ExactEqualTest, LabelTag, mismatch);
                    if (type != 0)
                    {
                        owner.EmitTypedRegister(register, type, registerTag: bank);
                    }
                    else
                    {
                        owner.Operand(bank, register);
                    }

                    owner.LiteralOperand(expected.Value);
                    owner.EmitConstant(accepted.Value, 0);
                    owner.EmitFrameReturn(slots);
                    Mark(mismatch);
                    EmitOwnedRecordHeap(3, slots == 0 ? 1 : 0);
                    EmitResultWrapper(tag, bank, register);
                    EmitBranchTail(reject, slots, previous);
                };
            }
        }

        private BeamSourceLocation EmitFieldSend(Expr.Binary send, Term payload, bool keepRecord)
        {
            int live = keepRecord ? 2 : 1;
            EmitFrameAllocation(live, live, 3);
            SaveOutgoingX(0, 0);
            if (keepRecord)
            {
                SaveOutgoingX(1, 1);
            }

            EmitZeroGuardBif(AutoImportNames.Self, 0);
            owner.EmitTupleHeader(XRegisterTag, 2, 1);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(payload);
            Load(0);
            var at = location;
            owner.EmitArithmeticLine(send.SourceLine, ref at);
            owner.instructions.WriteByte(Send);

            return at;
        }
    }
}
