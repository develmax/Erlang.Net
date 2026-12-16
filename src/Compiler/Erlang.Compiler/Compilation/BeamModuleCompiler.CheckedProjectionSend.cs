using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool ReturnsCheckedAtom(Expr.Call call, Atom expected)
        {
            if (ReturnsExpectedAtom(call, expected))
            {
                return true;
            }

            if (!HasOrdinaryClosedTryTarget(call))
            {
                return false;
            }

            // A direct tail recurrence forwards its result without
            // alteration. At least one ordinary leaf must remain.
            var target = localFunctions[(call.Function, call.Arguments.Count)];
            var leaves = target.Clauses.Where(row =>
            {
                var body = row.Body is Expr.Sequence { Items.Count: > 0 } steps ? steps.Items[^1] : row.Body;

                return body is not Expr.Call { Module: null, DynamicRemote: false } tail
                    || tail.Function != target.Name || tail.Arguments.Count != target.Arity;
            }).ToArray();

            return leaves.Length > 0 && leaves.Length < target.Clauses.Count
                && expected.Equals(ReadSingletonResult(target with
                {
                    Clauses = leaves
                }));
        }

        // A single retained product is sufficient across any number of
        // unary checks when each argument is projected for its first use.
        private bool TryEmitCheckedProjectionSend(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: [var record],
                        Body: Expr.Sequence
                        {
                            Items: [.., Expr.Binary
                            {
                                Operator: ErlangOperators.Send, Left: Expr.Variable recipient
                            } send] and var steps
                        }
                    }
                ]
                || steps.Count < 2 || ReadEventRecord(record) is not { Alias: null } input
                || !input.Fields.TryGetValue(recipient.Name, out int target)
                || ReadCallArgumentConstructions(
                    [send.Left, send.Right],
                    result: 0,
                    saved: new Dictionary<string, int>(),
                    inputs: new Dictionary<string, int>(),
                    isSelf: IsReceiverSelf
                ) is not { Live: 0 } message)
            {
                return false;
            }

            var checks = new List<(int Index, Expr.Call Call, Atom? Expected)>();
            foreach (var step in steps.SkipLast(1))
            {
                if (step is not Expr.Match
                    {
                        Pattern: Erlang.Pattern.Literal { Value: Atom expected },
                        Value: Expr.Call { Arguments: [Expr.Variable source] } call
                    }
                    || !input.Fields.TryGetValue(source.Name, out int index) || !HasOrdinaryClosedTryTarget(call))
                {
                    return false;
                }

                checks.Add((index, call, ReturnsCheckedAtom(call, expected) ? null : expected));
            }

            if (!HasProvenRecordInput(
                function,
                0,
                input.Tag.Name,
                input.Count
            ))
            {
                EmitDetailRecordTest(
                    0,
                    input.Count,
                    input.Tag,
                    failure
                );
            }

            var errors = new Stack<(int Label, BeamSourceLocation At)>();
            var previous = location;
            EmitFrameAllocation(1, 1);
            SaveOutgoingX(0, 0);
            for (int i = 0; i < checks.Count; i++)
            {
                var (index, call, expected) = checks[i];
                owner.EmitTuplePart(
                    0,
                    index,
                    0,
                    i == 0 ? XRegisterTag : YRegisterTag
                );
                previous = EmitBranchCall(call, previous);
                if (expected is not null)
                {
                    int bad = Label();
                    errors.Push((bad, previous));
                    owner.EmitAtomTest(0, expected.Name, bad);
                }
            }

            EmitCallArgumentConstructions(message, 0);
            owner.EmitTuplePart(
                0,
                target,
                0,
                YRegisterTag
            );
            owner.EmitArithmeticLine(send.SourceLine, ref previous);
            owner.instructions.WriteByte(Send);
            owner.EmitFrameReturn(1);
            foreach (var (bad, at) in errors)
            {
                Mark(bad);
                owner.EmitLine(at);
                owner.Op(BadMatch, XRegisterTag, 0);
            }

            return true;
        }
    }
}
