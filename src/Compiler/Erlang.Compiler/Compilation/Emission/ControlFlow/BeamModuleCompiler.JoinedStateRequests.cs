using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record JoinedRequest(Term? Command, Atom Column, Action<List<Action>> Emit);

        private static bool BindRequestNames(HashSet<string> names, params Erlang.Pattern.Variable[] variables) =>
            variables.All(v => IsWildcard(v) || names.Add(v.Name));

        private JoinedRequest? ReadJoinedRequest(Clause row, Atom kind)
        {
            if (row is not
                {
                    Guard: null, Patterns: [
                        Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal first, AliasPattern alias] }, var command, var state
                    ]
                }
                || !first.Value.Equals(kind) || !TryReadPatternAlias(alias, out var recipient, out var tuple)
                || tuple is not Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable ownerName, Erlang.Pattern.Variable unused] }
                || !DistinctBindings(ownerName, recipient))
            {
                return null;
            }

            var bound = new HashSet<string>([ownerName.Name, recipient.Name], StringComparer.Ordinal);
            if (!BindRequestNames(bound, unused))
            {
                return null;
            }

            Term? key = null;
            if (command is Erlang.Pattern.Variable input)
            {
                if (!BindOnce(bound, input))
                {
                    return null;
                }
            }
            else if ((key = ReadClosedListTree(command)) is null)
            {
                return null;
            }

            if (state is MapPattern map && ReadAtomMapFields(map) is [var single]
                && single.Variable.Name == ownerName.Name && ReadResponseEnvelope(row.Body, recipient.Name) is { } immediate
                && AttributeLiteral.TryNormalizeConstant(immediate.Data, out var constant))
            {
                return new(
                    key,
                    single.Key,
                    _ =>
                {
                    EmitOwnedRecordHeap(immediate.Words, 1);
                    EmitResponseEnvelope(
                        immediate,
                        null,
                        () => owner.LiteralOperand(constant),
                        null
                    );
                }
                );
            }

            if (ReadAliasedMapCell(state) is not { } column || column.Value.Name != ownerName.Name || !BindOnce(bound, column.Map))
            {
                return null;
            }

            var operation = ReadJoinedResponse(
                row.Body,
                recipient.Name,
                column.Map,
                command as Erlang.Pattern.Variable,
                bound
            );

            return operation is null ? null : new(key, column.Key, operation);
        }

        private void EmitJoinedRequestFrame()
        {
            EmitFrameAllocation(3, 2);
            SaveOutgoingX(0, 0);
            SaveOutgoingX(2, 1);
            owner.MoveToX0(XRegisterTag, 2);
        }

        private void EmitComputedResponse(ResponseEnvelope output, int recipient, int width)
        {
            EmitOwnedRecordHeap(output.Words, 1);
            EmitResponseEnvelope(
                output,
                recipient,
                () => owner.Operand(XRegisterTag, 0),
                width
            );
        }

        private Action<List<Action>>? ReadJoinedResponse(
            Expr body,
            string recipient,
            Erlang.Pattern.Variable map,
            Erlang.Pattern.Variable? request,
            HashSet<string> bound
        )
        {
            if (body is Expr.Case decision)
            {
                return ReadProjectedApplyResponse(
                    decision,
                    recipient,
                    map,
                    bound
                );
            }

            if (body is not Expr.Sequence { Items: [.., var finish] } sequence
                || ReadResponseEnvelope(finish, recipient) is not { Data: Expr.Variable returned } envelope)
            {
                return null;
            }

            if (sequence.Items is [
                Expr.Call effect, Expr.Match { Pattern: Erlang.Pattern.Variable result, Value: Expr.Call produce }, _
            ]
                && result.Name == returned.Name && MatchesVariables(effect.Arguments, map) && MatchesVariables(produce.Arguments, map)
                && TryResolveOrdinaryCallTarget(effect, out var pre) && TryResolveOrdinaryCallTarget(produce, out var next)
                && BindOnce(bound, result))
            {
                return _ =>
                {
                    EmitJoinedRequestFrame();
                    var at = EmitBranchCall(effect with { Module = pre }, location);
                    ReloadOutgoingY(1, 0);
                    owner.MoveRegister(
                        YRegisterTag,
                        0,
                        YRegisterTag,
                        1
                    );
                    EmitRangeTrim(1, 1);
                    EmitBranchCall(produce with { Module = next }, at);
                    EmitComputedResponse(envelope, 0, 1);
                };
            }

            if (request is null || sequence.Items is not [
                Expr.Match
                {
                    Pattern: Erlang.Pattern.Variable joined, Value: Expr.Case
                    {
                        Value: Expr.Call check,
                        Clauses: [
                        { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom success }], Body: Expr.Call forward },
                        { Guard: null, Patterns: [Erlang.Pattern.Variable other], Body: Expr.Variable saved }
                        ]
                    }
                }, _
            ]
                || joined.Name != returned.Name || !BindOnce(bound, joined, other) || saved.Name != other.Name
                || !MatchesVariables(check.Arguments, map) || !MatchesVariables(forward.Arguments, map, request)
                || !TryResolveOrdinaryCallTarget(check, out var testModule) || !TryResolveOrdinaryCallTarget(forward, out var target))
            {
                return null;
            }

            return _ =>
            {
                int unchanged = Label();
                int done = Label();
                EmitFrameAllocation(3, 4);
                EmitFrameInitialization(0, 1);
                SaveOutgoingX(0, 1);
                SaveOutgoingX(2, 2);
                SaveOutgoingX(1, 3);
                owner.MoveToX0(XRegisterTag, 2);
                var at = EmitBranchCall(check with { Module = testModule }, location);
                SaveOutgoingX(0, 0);
                owner.EmitAtomTest(0, success.Name, unchanged);
                ReloadOutgoingY(3, 1);
                ReloadOutgoingY(2, 0);
                owner.EmitSlotKills([0, 2, 3]);
                EmitBranchCall(forward with { Module = target }, at);
                owner.Op(Jump, LabelTag, done);
                Mark(unchanged);
                ReloadOutgoingY(0, 0);
                Mark(done);
                EmitComputedResponse(envelope, 1, 4);
            };
        }

        private Action<List<Action>>? ReadProjectedApplyResponse(
            Expr.Case choice,
            string recipient,
            Erlang.Pattern.Variable map,
            HashSet<string> bound
        )
        {
            if (choice is not
                {
                    Value: Expr.Call test, Clauses: [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom accepted }],
                        Body: Expr.Sequence
                        {
                            Items: [
                                    Expr.Match { Pattern: MapPattern pattern, Value: Expr.Variable input } match,
                                    Expr.Match { Pattern: Erlang.Pattern.Variable answer, Value: Expr.Call apply },
                                    var complete
                                ]
                        }
                    },
                    { Guard: null, Patterns: [Erlang.Pattern.Variable other], Body: var failure }
                    ]
                }
                || !MatchesVariables(test.Arguments, map) || !TryResolveOrdinaryCallTarget(test, out var module)
                || input.Name != map.Name || ReadAtomMapFields(pattern) is not [var cell]
                || !BindOnce(
                    bound,
                    cell.Variable,
                    answer,
                    other
                )
                || ReadRecordApplyTarget(apply, cell.Variable.Name) is not { Arguments.Length: 0 } target
                || ReadResponseEnvelope(complete, recipient) is not { Data: Expr.Variable data } output || answer.Name != data.Name
                || ReadResponseEnvelope(failure, recipient) is not { Data: Expr.Variable fallback } reject || other.Name != fallback.Name)
            {
                return null;
            }

            return errors =>
            {
                int skipped = Label();
                int missing = Label();
                int invalid = Label();
                EmitJoinedRequestFrame();
                var at = EmitBranchCall(test with { Module = module }, location);
                owner.EmitAtomTest(0, accepted.Name, skipped);
                EmitKnownMapFields(
                    YRegisterTag,
                    1,
                    missing,
                    (cell.Key, XRegisterTag, 0)
                );
                owner.EmitRecordTest(
                    invalid,
                    XRegisterTag,
                    0,
                    Term.A(target.Access.Name),
                    target.Access.Arity
                );
                owner.EmitTuplePart(0, target.Access.Index, 1);
                owner.EmitConstant(target.Method, 2);
                owner.MoveRegister(
                    YRegisterTag,
                    0,
                    YRegisterTag,
                    1
                );
                EmitRangeTrim(1, 1);
                owner.EmitCallLine(apply, at);
                owner.Op(DynamicApply, BeamWire.UnsignedTag, 1);
                EmitComputedResponse(output, 0, 1);
                Mark(skipped);
                EmitComputedResponse(reject, 0, 2);
                errors.Add(() => EmitColumnMatchFailure(
                    missing,
                    match,
                    YRegisterTag,
                    1
                ));
                errors.Add(() => EmitColumnRecordFailure(
                    invalid,
                    target.Access,
                    XRegisterTag,
                    0
                ));
            };
        }

        private bool TryEmitJoinedStateMatrix(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.Arity != 3 || function.Clauses.Count < 4
                || function.Clauses.Any(row => row.Guard is not null))
            {
                return false;
            }

            // First split the disjoint tuple and atom selectors. Leave source order within
            // each class intact until all alternatives and their failure edges are known.
            var requests = new List<Clause>();
            var signals = new Dictionary<Atom, List<Clause>>();
            foreach (var row in function.Clauses)
            {
                if (row.Patterns[0] is Erlang.Pattern.Tuple)
                {
                    requests.Add(row);
                }
                else if (row.Patterns[0] is Erlang.Pattern.Literal { Value: Atom atom })
                {
                    if (!signals.TryGetValue(atom, out var rows))
                    {
                        signals.Add(atom, rows = []);
                    }
                    rows.Add(row);
                }
                else
                {
                    return false;
                }
            }

            if (signals.Count < 2 || requests.Count < 3
                || requests[^1] is not
                {
                    Patterns: [
                        Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom kind }, Erlang.Pattern.Variable ignored] },
                        Erlang.Pattern.Variable msg, Erlang.Pattern.Variable data
                    ], Body: var unmatched
                }
                || !BindRequestNames(
                    new(StringComparer.Ordinal),
                    ignored,
                    msg,
                    data
                )
                || !AttributeLiteral.TryNormalizeConstant(unmatched, out var fallback))
            {
                return false;
            }

            var arms = new List<JoinedRequest>();
            foreach (var row in requests.SkipLast(1))
            {
                if (ReadJoinedRequest(row, kind) is not { } arm)
                {
                    return false;
                }
                arms.Add(arm);
            }

            if (arms[^1].Command is not null || arms.Take(arms.Count - 1).Any(arm => arm.Command is null)
                || arms.SkipLast(1).Select(arm => arm.Command!).Distinct().Count() != arms.Count - 1)
            {
                return false;
            }

            var exact = arms.SkipLast(1).Where(arm => arm.Command is not Atom).ToArray();
            var keys = arms.Where(arm => arm.Command is Atom).OrderByDescending(arm => (Atom)arm.Command!, AtomDispatchOrder).ToArray();
            if (keys.Length < 2 || exact.Length > 1)
            {
                return false;
            }

            var operations = new List<(Atom Key, Action Emit)>();
            foreach (var (key, rows) in signals.OrderByDescending(p => p.Key, AtomDispatchOrder))
            {
                if (ReadJoinedSignalRows(rows) is not { } emit)
                {
                    return false;
                }

                operations.Add((key, emit));
            }

            int atoms = Label();
            int ordinary = Label();
            int rejected = Label();
            var errors = new List<Action>();
            owner.Op(IsTuple, LabelTag, atoms);
            owner.Operand(XRegisterTag, 0);
            EmitProvenTupleTag(
                0,
                kind,
                2,
                failure
            );
            owner.EmitTuplePart(0, 1, 0);
            owner.EmitTupleCheck(0, 2, rejected);
            owner.EmitTuplePart(0, 0, 3);
            if (exact is [var literal])
            {
                int next = Label();
                owner.Op(ExactEqualTest, LabelTag, next);
                owner.Operand(XRegisterTag, 1);
                owner.LiteralOperand(literal.Command!);
                EmitRequest(literal, ordinary);
                Mark(next);
            }

            var dispatch = keys.Select(arm => (Key: (Atom)arm.Command!, Start: Label(), Arm: arm)).ToArray();
            EmitAtomMatrixSelection(1, ordinary, dispatch.Reverse().Select(p => (p.Key, p.Start)));
            foreach (var branch in dispatch)
            {
                Mark(branch.Start);
                EmitRequest(branch.Arm, ordinary);
            }

            Mark(ordinary);
            EmitRequest(arms[^1], rejected);
            Mark(rejected);
            owner.EmitLiteralReturn(fallback);
            Mark(atoms);
            var grouped = operations.Select(p => (p.Key, Start: Label(), p.Emit)).ToArray();
            EmitAtomMatrixSelection(0, failure, grouped.Reverse().Select(p => (p.Key, p.Start)));
            foreach (var group in grouped)
            {
                Mark(group.Start);
                group.Emit();
            }

            foreach (var error in errors.AsEnumerable().Reverse())
            {
                error();
            }

            return true;

            void EmitRequest(JoinedRequest request, int miss)
            {
                EmitMapTypeTest(2, rejected);
                EmitKnownMapFields(
                    XRegisterTag,
                    2,
                    miss,
                    (request.Column, XRegisterTag, 4)
                );
                owner.Op(ExactEqualTest, LabelTag, miss);
                owner.Operand(XRegisterTag, 4);
                owner.Operand(XRegisterTag, 3);
                request.Emit(errors);
            }
        }
    }
}
