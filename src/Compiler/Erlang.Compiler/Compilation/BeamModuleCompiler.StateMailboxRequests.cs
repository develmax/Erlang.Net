using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private MessageAction? ReadStateRequest(
            StateReceiver loop,
            Erlang.Pattern.Variable from,
            Erlang.Pattern.Variable payload,
            Expr body
        )
        {
            Expr.Call? setup = null;
            string? setupBinding = null;
            string? conversion = null;
            if (body is Expr.Sequence
                {
                    Items: [
                Expr.Match { Pattern: Erlang.Pattern.Variable parameter, Value: Expr.Call { Arguments.Count: 0 } start },
                Expr.Case { Value: Expr.Catch { Operand: Expr.Call transform } } choice]
                }
                && loop.Fresh(from, payload, parameter) && TryResolveOrdinaryCallTarget(start, out var producer)
                && TryResolveOrdinaryCallTarget(transform, out conversion) && MatchesVariables(
                    transform.Arguments,
                    payload,
                    parameter,
                    parameter
                ))
            {
                setup = start with
                {
                    Module = producer
                };
                setupBinding = parameter.Name;
                body = choice;
            }

            if (body is not Expr.Case
                {
                    Clauses: [
                    {
                        Patterns: [var pattern], Guard: { } guard,
                        Body: Expr.Sequence { Items: [.., Expr.Binary { Operator: ErlangOperators.Send, Left: Expr.Variable accepted } ack, var advance] and var actions }
                    },
                    {
                        Guard: null, Patterns: [var ignored],
                        Body: Expr.Sequence { Items: [Expr.Binary { Operator: ErlangOperators.Send, Left: Expr.Variable rejected } error, var retry] }
                    }
                    ]
                } decision
                || !IsEffectWildcard(ignored) || accepted.Name != from.Name || rejected.Name != from.Name || !loop.Repeats(retry)
                || loop.Transition(advance) is not { Value: Expr.Variable bound } change
                || !TryFoldSourceConstant(ack.Right, out var ok))
            {
                return null;
            }

            var tags = new Stack<Term>();
            var reason = error.Right;
            while (reason is Expr.Tuple { Items: [Expr.Literal tag, var inner] })
            {
                tags.Push(tag.Value);
                reason = inner;
            }

            if (tags.Count == 0 || reason is not Expr.Variable culprit || culprit.Name != payload.Name)
            {
                return null;
            }

            if (setup is null && actions.Count == 2 && decision.Value is Expr.Variable test && test.Name == payload.Name
                && bound.Name == payload.Name && pattern is Erlang.Pattern.Tuple tuple
                && tuple.Items.Count > 0 && tuple.Items.All(item => item is Erlang.Pattern.Variable))
            {
                var members = tuple.Items.Cast<Erlang.Pattern.Variable>().ToArray();
                var checks = ReadConjuncts(guard).ToArray();
                if (!loop.Fresh([from, payload, .. members]) || checks.Length != members.Length
                    || !members.Select((member, i) => IsUnaryBif(checks[i], AutoImportNames.IsAtom, member)).All(valid => valid))
                {
                    return null;
                }

                loop.Refinements[change] = TupleTypeBits;

                return new(
                    1,
                    false,
                    () =>
                {
                    int bad = Label();
                    SaveOutgoingX(0, MailboxFrame.Catch);
                    owner.MoveToX0(XRegisterTag, 1);
                    owner.instructions.WriteByte(RemoveMessage);
                    EmitTupleShapeTest(
                        YRegisterTag,
                        MailboxFrame.Catch,
                        members.Length,
                        bad
                    );
                    for (int i = 0; i < members.Length; i++)
                    {
                        EmitSavedRecordField(MailboxFrame.Catch, i, 1);
                        EmitProjectionTest(IsAtom, 1, bad);
                    }

                    owner.EmitConstant(ok, 1);
                    EmitRangeTrim(MailboxFrame.State, 3);
                    EmitMailboxSend(ack, location);
                    EmitStateRecurrence(
                        loop,
                        3,
                        change,
                        TupleTypeBits
                    );
                    Mark(bad);
                    Reject(MailboxFrame.Catch, null);
                }
                );
            }

            if (pattern is not Erlang.Pattern.Variable result || !loop.Fresh(from, payload, result) || bound.Name != result.Name)
            {
                return null;
            }

            if (setup is null && actions.Count == 2 && decision.Value is Expr.Call validate
                && MatchesVariables(validate.Arguments, payload) && HasOrdinaryClosedTryTarget(validate)
                && IsUnaryBif(guard, AutoImportNames.IsList, result))
            {
                bool bounded = localFunctions[(validate.Function, 1)].Clauses is [
                    { Guard: null, Body: Expr.Call { Arguments: [_, var seed] } collect }]
                    && HasOrdinaryClosedTryTarget(collect) && IsNilExpression(seed)
                    && ReadLiteralSpineFold(localFunctions[(collect.Function, 2)]) is not null;
                loop.Refinements[change] = ProperListTypeBits;

                return new(
                    2,
                    false,
                    () =>
                {
                    int bad = Label();
                    SaveOutgoingX(1, MailboxFrame.Resource);
                    SaveOutgoingX(0, MailboxFrame.Catch);
                    owner.instructions.WriteByte(RemoveMessage);
                    var previous = EmitBranchCall(validate, location);
                    SaveOutgoingX(0, 1);
                    owner.Op(IsList, LabelTag, bad);
                    if (bounded)
                    {
                        owner.EmitTypedRegister(0, AtomTypeBits | ProperListTypeBits);
                    }
                    else
                    {
                        owner.Operand(XRegisterTag, 0);
                    }

                    owner.EmitConstant(ok, 1);
                    ReloadOutgoingY(MailboxFrame.Resource, 0);
                    owner.MoveRegister(
                        YRegisterTag,
                        1,
                        YRegisterTag,
                        MailboxFrame.Catch
                    );
                    EmitRangeTrim(MailboxFrame.State, 3);
                    EmitMailboxSend(ack, previous);
                    EmitStateRecurrence(
                        loop,
                        3,
                        change,
                        ProperListTypeBits
                    );
                    Mark(bad);
                    Reject(MailboxFrame.Catch, MailboxFrame.Resource);
                }
                );
            }

            if (setup is null || decision.Value is not Expr.Catch { Operand: Expr.Call convert }
                || setupBinding == result.Name
                || actions.Count != 4 || UnwrapWildcardMatch(actions[0]) is not Expr.Call
                { Arguments: [Expr.Variable channel, Expr.Variable converted] } send
                || channel.Name != loop.Resource || converted.Name != result.Name || !HasOrdinaryClosedTryTarget(send)
                || UnwrapWildcardMatch(actions[1]) is not Expr.Call { Arguments: [Expr.Variable handle] } confirm
                || handle.Name != loop.Resource || !HasOrdinaryClosedTryTarget(confirm)
                || ReadConjuncts(guard) is not [var binary, Expr.Binary
                {
                    Operator: ErlangOperators.Less, Left: Expr.Call measure, Right: Expr.Literal { Value: Integer limit }
                }]
                || !IsUnaryBif(binary, AutoImportNames.IsBinary, result)
                || !IsUnaryBif(measure, AutoImportNames.ByteSize, result) || limit.Value <= 0 || limit.Value > OtpSizeUpperBound)
            {
                return null;
            }

            loop.Refinements[change] = MatchableTypeBits;

            return new(
                2,
                true,
                () =>
            {
                int handler = Label();
                int bad = Label();
                SaveOutgoingX(1, 0);
                SaveOutgoingX(0, 1);
                owner.instructions.WriteByte(RemoveMessage);
                var previous = EmitBranchCall(setup, location);
                owner.Op(CatchEnter, YRegisterTag, MailboxFrame.Catch);
                owner.Operand(LabelTag, handler);
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    1
                );
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    2
                );
                ReloadOutgoingY(1, 0);
                previous = EmitBranchCall(convert with
                {
                    Module = conversion
                }, previous);
                Mark(handler);
                owner.Op(CatchEnd, YRegisterTag, MailboxFrame.Catch);
                SaveOutgoingX(0, MailboxFrame.Catch);
                owner.Op(IsBinary, LabelTag, bad);
                owner.Operand(YRegisterTag, MailboxFrame.Catch);
                owner.EmitCallLine(measure, previous);
                EmitSizeInstruction(measure.Function, 0, 0);
                owner.EmitTypedRegister(
                    MailboxFrame.Catch,
                    MatchableTypeBits,
                    unit: BitSyntaxDefaults.BinaryUnit,
                    registerTag: YRegisterTag
                );
                owner.Operand(XRegisterTag, 0);
                owner.Op(IsGreaterOrEqual, LabelTag, bad);
                owner.LiteralOperand(Term.I((long)limit.Value - 1));
                owner.EmitTypedRegister(
                    0,
                    IntegerTypeBits,
                    0,
                    OtpSizeUpperBound
                );
                ReloadOutgoingY(MailboxFrame.Catch, 1);
                owner.MoveRegister(
                    YRegisterTag,
                    0,
                    YRegisterTag,
                    1
                );
                EmitRangeTrim(1, MailboxFrame.Size - 1);
                ReloadOutgoingY(MailboxFrame.Resource - 1, 0);
                previous = EmitBranchCall(send, CallLocation(measure, previous));
                ReloadOutgoingY(MailboxFrame.Resource - 1, 0);
                owner.MoveRegister(
                    YRegisterTag,
                    0,
                    YRegisterTag,
                    1
                );
                EmitRangeTrim(1, MailboxFrame.Size - 2);
                previous = EmitBranchCall(confirm, previous);
                owner.EmitConstant(ok, 1);
                ReloadOutgoingY(0, 0);
                EmitRangeTrim(1, 3);
                EmitMailboxSend(ack, previous);
                EmitStateRecurrence(
                    loop,
                    3,
                    change,
                    MatchableTypeBits,
                    BitSyntaxDefaults.BinaryUnit
                );
                Mark(bad);
                Reject(1, 0);
            }
            );

            void Reject(int input, int? recipient)
            {
                int target = recipient.HasValue ? 0 : 1;
                EmitOwnedRecordHeap(tags.Count * 3, target);
                int tag = YRegisterTag;
                int remaining = tags.Count;
                foreach (var prefix in tags)
                {
                    int destination = --remaining == 0 ? 1 : target;
                    owner.EmitTupleHeader(XRegisterTag, 2, destination);
                    owner.LiteralOperand(prefix);
                    owner.Operand(tag, input);
                    tag = XRegisterTag;
                    input = destination;
                }

                if (recipient.HasValue)
                {
                    ReloadOutgoingY(recipient.Value, 0);
                }

                CompactMailboxState();
                EmitMailboxSend(error, location);
                EmitStateRecurrence(loop, 2);
            }
        }
    }
}
