using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record ProjectedRequest(Expr.Call Send, Atom Tag, Term Last);

        private ProjectedRequest? ReadProjectedRequest(
            Expr.Call send,
            Expr receiver,
            params Erlang.Pattern.Variable[] fields
        )
        {
            if (send.Arguments is not [var input, Expr.Tuple { Items: [Expr.Literal { Value: Atom tag }, ..] } tuple, var option]
                || !TryResolveOrdinaryCallTarget(send, out _) || !TryFoldSourceConstant(option, out var last)
                || !MatchesVariables(tuple.Items.Skip(1).ToArray(), fields)
                || !ReferenceEquals(input, receiver) && !(receiver is Expr.Variable expected && input is Expr.Variable actual && expected.Name == actual.Name))
                return null;

            return new(send, tag, last);
        }

        private bool TryEmitProjectedRequest(FunctionDefinition function, int failure)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || function.IsInlineFailure || owner.receiveScratchRegisters is not null
                || function.Arity == 0 || function.Arity >= FirstReservedXRegister || owner.IsDeclaredNative((function.Name, function.Arity))
                || function.Clauses is not [{ Guard: null } row])
                return false;

            if (row.Body is Expr.Call { Arguments: [Expr.RecordAccess direct, ..] } send
                && IndependentVariables(row.Patterns) && row.Patterns.Cast<Erlang.Pattern.Variable>().ToArray() is var fields
                && DistinctBindings(fields) && Valid(direct)
                && ReadProjectedRequest(send, direct, fields) is { } simple)
            {
                int bad = Label();
                var at = Begin(direct, bad, false);
                BuildRequest(simple, direct, function.Arity);
                EmitBranchTail(send, function.Arity, at);
                EmitCheckedResultRecordFailure(bad, FailureLocation(direct) == at ? default : FailureLocation(direct));

                return true;
            }

            if (row.Body is not Expr.Sequence
                {
                    Items: [
                Expr.Match { Pattern: Erlang.Pattern.Variable receiver, Value: Expr.RecordAccess target }, ..]
                } body
                || !Valid(target) || row.Patterns is not [Erlang.Pattern.Variable subject, var other])
                return false;

            var server = new Expr.Variable(receiver.Name);
            if (other is Erlang.Pattern.Variable data
                && body.Items is [_, Expr.Match
                {
                    Pattern: Erlang.Pattern.Tuple
                    {
                        Items: [
                    Erlang.Pattern.Literal { Value: Atom accepted }, Erlang.Pattern.Variable payload]
                    }, Value: Expr.Call invoke
                } check, Expr.Call tail]
                && DistinctBindings(
                    subject,
                    data,
                    receiver,
                    payload
                )
                && ReadProjectedRequest(
                    invoke,
                    server,
                    subject,
                    data
                ) is { } request
                && TryResolveOrdinaryCallTarget(tail, out _) && MatchesVariables(tail.Arguments, subject, payload))
            {
                int bad = Label();
                int rejected = Label();
                var at = Begin(target, bad, false);
                BuildRequest(request, target, function.Arity);
                EmitRangeTrim(1, 1);
                at = EmitBranchCall(invoke, at);
                EmitDetailRecordTest(
                    0,
                    2,
                    accepted,
                    rejected
                );
                owner.EmitTuplePart(0, 1, 1);
                ReloadOutgoingY(0, 0);
                EmitProtectedProjectionTail(tail, 1, at);
                EmitBinaryDetailBadMatch(rejected, check, invoke);
                EmitCheckedResultRecordFailure(bad, FailureLocation(target));

                return true;
            }

            if (ReadEventRecord(other) is not { Alias: { } bound } record
                || body.Items is not [_, Expr.Case
                {
                    Value: Expr.Variable selector, Clauses: [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Literal sentinel], Body: Expr.Case
                        {
                            Value: Expr.Call prepare, Clauses: [
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Tuple
                                {
                                    Items: [
                            Erlang.Pattern.Literal { Value: Atom ok }, Erlang.Pattern.Variable value]
                                }],
                                Body: Expr.Sequence
                                {
                                    Items: [
                                Expr.Match { Pattern: Erlang.Pattern.Variable next, Value: Expr.RecordUpdate { Value: Expr.Variable original } edit },
                                Expr.Call changed]
                                }
                            },
                            { Guard: null, Patterns: [Erlang.Pattern.Variable unexpected], Body: Expr.Variable back }]
                        }
                    },
                    { Guard: null, Patterns: [var alternate], Body: Expr.Call unchanged }]
                }]
                || !IsWildcard(alternate) || !record.Fields.TryGetValue(selector.Name, out int index)
                || !TryResolveOrdinaryCallTarget(prepare, out _) || !MatchesVariables(prepare.Arguments, subject, bound)
                || original.Name != bound.Name || edit.Arity != record.Count || edit.Name != record.Tag.Name
                || edit.Fields.Count < 2 || edit.Arity >= RecordUpdateArityLimit || unexpected.Name != back.Name
                || ReadProjectedRequest(
                    changed,
                    server,
                    subject,
                    next
                ) is not { } revised
                || ReadProjectedRequest(
                    unchanged,
                    server,
                    subject,
                    bound
                ) is not { } regular)
                return false;

            Erlang.Pattern.Variable[] scope = [subject, bound, receiver, .. record.Fields.Keys.Select(key => new Erlang.Pattern.Variable(key))];
            if (!DistinctBindings([.. scope, value, next]) || !DistinctBindings([.. scope, unexpected]))
                return false;

            var updates = new List<(int Index, int Tag, int Source, Term? Literal)>();
            foreach (var write in edit.Fields.OrderBy(write => write.Index))
            {
                if (write.Index <= 0 || write.Index >= record.Count || updates.Any(previous => previous.Index == write.Index))
                    return false;

                if (write.Value is Expr.Variable variable && variable.Name == value.Name)
                    updates.Add((write.Index, XRegisterTag, 0, null));
                else if (TryFoldSourceConstant(write.Value, out var literal))
                    updates.Add((write.Index, 0, 0, literal));
                else
                    return false;
            }

            int malformed = Label();
            int ordinary = Label();
            int passthrough = Label();
            int frame = function.Arity + 1;
            EmitDetailRecordTest(
                1,
                record.Count,
                record.Tag,
                failure
            );
            var current = Begin(target, malformed, true);
            owner.Op(GetTupleElement, XRegisterTag, 0);
            owner.Operand(BeamWire.UnsignedTag, target.Index);
            owner.Operand(YRegisterTag, 0);
            owner.EmitTuplePart(
                1,
                index,
                0,
                YRegisterTag
            );
            owner.Op(ExactEqualTest, LabelTag, ordinary);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(sentinel.Value);
            ReloadOutgoingY(1, 1);
            ReloadOutgoingY(2, 0);
            var prepared = EmitBranchCall(prepare, current);
            EmitDetailRecordTest(
                0,
                2,
                ok,
                passthrough
            );
            EmitOwnedRecordHeap(record.Count + 1 + function.Arity + 2, 1);
            owner.EmitTuplePart(0, 1, 0);
            EmitOwnedRecordUpdate(
                record.Count,
                YRegisterTag,
                1,
                0,
                updates.ToArray()
            );
            Dispatch(
                revised,
                XRegisterTag,
                0,
                prepared
            );
            Mark(passthrough);
            owner.EmitFrameReturn(frame);
            Mark(ordinary);
            EmitOwnedRecordHeap(function.Arity + 2, 0);
            Dispatch(
                regular,
                YRegisterTag,
                1,
                current
            );
            EmitCheckedResultRecordFailure(malformed, FailureLocation(target));

            return true;

            bool Valid(Expr.RecordAccess access) => access.Value is Expr.Call { Arguments.Count: 0 } load
                && TryResolveOrdinaryCallTarget(load, out _) && access.Index > 0 && access.Index < access.Arity;

            BeamSourceLocation FailureLocation(Expr.RecordAccess access) => access.SourceLine > 0
                ? new(access.PreprocessorFile ?? location.File, access.SourceLine) : CallLocation((Expr.Call)access.Value, location);

            BeamSourceLocation Begin(Expr.RecordAccess access, int miss, bool keepReceiver)
            {
                int slots = function.Arity + (keepReceiver ? 1 : 0);
                EmitFrameAllocation(function.Arity, slots);
                if (keepReceiver)
                    EmitFrameInitialization(0, 1);

                for (int i = function.Arity - 1; i >= 0; i--)
                    SaveOutgoingX(i, slots - i - 1);

                var at = EmitBranchCall((Expr.Call)access.Value, location);
                EmitDetailRecordTest(
                    0,
                    access.Arity,
                    Term.A(access.Name),
                    miss
                );

                return at;
            }

            void BuildRequest(ProjectedRequest message, Expr.RecordAccess access, int count)
            {
                EmitOwnedRecordHeap(count + 2, 1);
                owner.EmitTupleHeader(XRegisterTag, count + 1, 1);
                owner.LiteralOperand(message.Tag);
                for (int i = count - 1; i >= 0; i--)
                    owner.Operand(YRegisterTag, i);

                owner.EmitTuplePart(0, access.Index, 0);
                owner.EmitConstant(message.Last, 2);
            }

            void Dispatch(
                ProjectedRequest message,
                int tag,
                int offset,
                BeamSourceLocation at
            )
            {
                owner.EmitTagMatchTuple(
                    1,
                    (AtomTag, owner.Intern(message.Tag.Name)),
                    (YRegisterTag, 2),
                    (tag, offset)
                );
                owner.EmitConstant(message.Last, 2);
                ReloadOutgoingY(0, 0);
                EmitBranchTail(message.Send, frame, at);
            }
        }
    }
}
