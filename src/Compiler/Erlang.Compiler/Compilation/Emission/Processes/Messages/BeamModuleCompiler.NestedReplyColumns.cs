using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // Partition replies on the inner tag only after validating both
        // tuple widths. Until the last test of each family X0 must retain
        // the raw selector for case_clause.
        private bool TryEmitNestedReplyColumns(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Variable input, Erlang.Pattern.Variable saved],
                        Body: Expr.Case
                        {
                            Value: Expr.Call { Arguments: [Expr.Variable source, ..] } request,
                            Clauses: [var direct, var equal, var fallback,
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Tuple
                                {
                                    Items: [Erlang.Pattern.Tuple
                                    {
                                        Items: [Erlang.Pattern.Literal { Value: Atom other },
                                            Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable reason, var ignored] }]
                                    }, var unused, var rest]
                                }],
                                Body: Expr.Call abort
                            },
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom missing }],
                                Body: Expr.Call absent
                            }]
                        } decision
                    }]
                || !DistinctBindings(input, saved, reason) || source.Name != input.Name
                || !IndependentVariables(
                    [ignored, unused, rest],
                    input,
                    saved,
                    reason
                )
                || request.Arguments.Count >= FirstReservedXRegister || absent.Arguments.Count >= FirstReservedXRegister
                || ReadEntryCall(request, [input.Name]) is not { } receive
                || !MatchesVariables(abort.Arguments, reason)
                || ReadEntryCall(abort, [reason.Name], allowControlTransfer: true) is not { } stop
                || ReadEntryCall(absent, [], allowControlTransfer: true) is not { } empty
                || ReadReplyRow(direct, out var tag, out var hit) is not { } first
                || ReadReplyRow(equal, out var repeat, out var check) is not { } second
                || ReadReplyRow(fallback, out var last, out var error) is not { } third
                || !tag.Equals(repeat) || !tag.Equals(last) || tag.Equals(other)
                || hit is not Erlang.Pattern.Literal { Value: Atom simple }
                || check is not Erlang.Pattern.Tuple
                {
                    Items: [Erlang.Pattern.Literal { Value: Atom wrapper }, Erlang.Pattern.Tuple
                    {
                        Items: [Erlang.Pattern.Literal { Value: Atom nested }, Erlang.Pattern.Variable bound]
                    }]
                }
                || bound.Name != second.Key.Name
                || error is not Erlang.Pattern.Tuple
                {
                    Items: [Erlang.Pattern.Literal { Value: Atom failure }, Erlang.Pattern.Variable value]
                }
                || !failure.Equals(wrapper) || !DistinctBindings(
                    input,
                    saved,
                    third.Key,
                    third.Next,
                    value
                )
                || Prepare(direct.Body, first, 2) is not { } add
                || Prepare(equal.Body, second, 1) is not { } unchanged
                || Prepare(
                    fallback.Body,
                    third,
                    2,
                    value.Name
                ) is not { } rejected)
            {
                return false;
            }

            int atom = Label();
            int failed = Label();
            EmitFrameAllocation(2, 1);
            SaveOutgoingX(1, 0);
            EmitEntryCallArguments(receive);
            var at = EmitBranchCall(request with
            {
                Module = receive.Module
            }, location);
            EmitProjectionTest(IsTuple, 0, atom);
            owner.Op(TestArity, LabelTag, failed);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 3);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitTupleCheck(1, 2, failed);
            owner.EmitTuplePart(1, 0, 2);
            owner.EmitTuplePart(1, 1, 1);
            EmitAtomContinuations(
                2,
                failed,
                new Dictionary<Atom, Action>
                {
                    [tag] = () =>
                    {
                        int literal = Label();
                        int mismatch = Label();
                        owner.EmitTuplePart(0, 1, 2);
                        owner.EmitTuplePart(0, 2, 3);
                        EmitProjectionTest(IsTuple, 1, literal);
                        EmitDetailRecordTest(
                            1,
                            2,
                            wrapper,
                            failed,
                            TupleTypeBits
                        );
                        owner.EmitTuplePart(1, 1, 0);
                        EmitDetailRecordTest(
                            0,
                            2,
                            nested,
                            mismatch
                        );
                        owner.EmitTuplePart(0, 1, 1);
                        owner.Op(ExactEqualTest, LabelTag, mismatch);
                        owner.Operand(XRegisterTag, 2);
                        owner.Operand(XRegisterTag, 1);
                        EmitResult(unchanged);
                        Mark(mismatch);
                        EmitResult(rejected);
                        Mark(literal);
                        owner.EmitAtomTest(1, simple.Name, failed);
                        EmitResult(add);
                    },
                    [other] = () =>
                    {
                        owner.EmitTupleCheck(1, 2, failed);
                        owner.EmitTuplePart(1, 0, 0);
                        EmitPreparedFrameTail(stop, at, 1);
                    }
                }
            );
            Mark(atom);
            owner.EmitAtomTest(0, missing.Name, failed);
            EmitEntryCallArguments(empty);
            EmitPreparedFrameTail(empty, at, 1);
            EmitBinaryCaseFailure(decision, failed, 0);

            return true;

            (Erlang.Pattern.Variable Key, Erlang.Pattern.Variable Next)? ReadReplyRow(
                Clause row,
                out Atom key,
                out Erlang.Pattern payload
            )
            {
                if (row is
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Tuple
                        {
                            Items: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom head }, var contents] },
                                Erlang.Pattern.Variable member, Erlang.Pattern.Variable next]
                        }]
                    } && DistinctBindings(
                        input,
                        saved,
                        member,
                        next
                    ))
                {
                    key = head;
                    payload = contents;

                    return (member, next);
                }

                key = null!;
                payload = null!;

                return null;
            }

            CallArgumentConstructions? Prepare(
                Expr result,
                (Erlang.Pattern.Variable Key, Erlang.Pattern.Variable Next) row,
                int member,
                string? payload = null
            )
            {
                var registers = new Dictionary<string, int> { [row.Key.Name] = member, [row.Next.Name] = 3 };
                if (payload is not null)
                {
                    registers.Add(payload, 0);
                }

                var plan = ReadCallArgumentConstructions(
                    [result],
                    -1,
                    new Dictionary<string, int> { [saved.Name] = 0 },
                    inputs: registers
                );

                return plan is { Live: 4, Moves.Count: 0 } ? plan : null;
            }

            void EmitResult(CallArgumentConstructions plan)
            {
                EmitCallArgumentConstructions(plan, -1);
                owner.EmitFrameReturn(1);
            }
        }
    }
}
