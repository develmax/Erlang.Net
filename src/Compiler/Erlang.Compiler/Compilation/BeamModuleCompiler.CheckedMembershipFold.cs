using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record MembershipConsArm(Expr.Call Test, Term Key, Atom Tag);

        private MembershipConsArm? ReadMembershipConsArm(
            Expr body,
            Erlang.Pattern.Variable collection,
            Erlang.Pattern.Variable acc,
            params Erlang.Pattern.Variable[] fields
        )
        {
            if (body is not Expr.Case
                {
                    Value: Expr.Call
                    {
                        Module: ListModuleNames.Module, DynamicRemote: false,
                        Function: ListModuleNames.Member, Arguments: [var key, Expr.Variable list]
                    } test
                } decision
                || list.Name != collection.Name || !TryFoldSourceConstant(key, out var literal) || !ReadBooleanBranches(decision, out var yes, out var no)
                || yes is not Expr.Variable keep || keep.Name != acc.Name || no is not Expr.List
                {
                    Items: [
                    Expr.Tuple { Items: [Expr.Literal { Value: Atom tag }, Expr.List { Tail: null } payload] }], Tail: Expr.Variable tail
                }
                || tail.Name != acc.Name || !MatchesVariables(payload.Items, fields))
                return null;

            return new(test, literal, tag);
        }

        private bool TryEmitCheckedMembershipFold(FunctionDefinition function, int failure)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || owner.IsDeclaredNative((function.Name, function.Arity)) || function.Clauses is not [
                { Guard: null, Patterns: [var unusedA, var unusedB, var nil, var unusedC, Erlang.Pattern.Variable final], Body: Expr.Variable returned },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable first, Erlang.Pattern.Variable second, Erlang.Pattern.List
                    {
                        Items: [Erlang.Pattern.Variable head], Tail: Erlang.Pattern.Variable tail
                    }, var pattern, Erlang.Pattern.Variable acc],
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match
                        {
                            Pattern: Erlang.Pattern.Tuple
                            {
                                Items: [
                                Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable same, Erlang.Pattern.Variable x, Erlang.Pattern.Variable y] },
                                Erlang.Pattern.Tuple
                                {
                                    Items: [Erlang.Pattern.Tuple { Items: [var dropA, var dropB] },
                                    Erlang.Pattern.Variable content, Erlang.Pattern.Variable flags]
                                }]
                            }, Value: Expr.Variable original
                        } match,
                            Expr.Match { Pattern: Erlang.Pattern.Variable key, Value: Expr.Tuple identifier },
                            Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable next, Value: Expr.Case
                            {
                                Value: Expr.Call
                                {
                                    Arguments: [Expr.Variable resourceA, Expr.Variable query]
                                } lookup, Clauses: [
                                { Guard: null, Patterns: [Erlang.Pattern.Literal none], Body: var absent },
                                {
                                    Guard: null, Patterns: [Erlang.Pattern.Tuple
                                    {
                                        Items: [Erlang.Pattern.Literal { Value: Atom tag },
                                        Erlang.Pattern.Variable result]
                                    }], Body: Expr.Case
                                    {
                                        Value: Expr.Call
                                        {
                                            Arguments: [Expr.Variable probe, Expr.Variable resourceB]
                                        } test
                                    } check
                                }]
                            } select
                        }, Expr.Call recur]
                    }
                }]
                || IsWildcard(final) || !IsEmptyListPattern(nil) || !IndependentVariables([unusedA, unusedB, unusedC], final) || returned.Name != final.Name
                || ReadEventRecord(pattern) is not { Alias: { } state } record || !record.Fields.TryGetValue(resourceA.Name, out int left)
                || !record.Fields.TryGetValue(resourceB.Name, out int right) || second.Name != same.Name || original.Name != head.Name
                || !MatchesVariables(
                    identifier.Items,
                    first,
                    x,
                    y
                ) || key.Name != query.Name || key.Name != probe.Name || none.Value is TupleTerm
                || !ReadBooleanBranches(check, out var yes, out var no) || yes is not Expr.Call accept
                || !MatchesVariables(
                    accept.Arguments,
                    result,
                    key,
                    second,
                    content,
                    state,
                    acc
                )
                || !MatchesVariables(
                    recur.Arguments,
                    first,
                    second,
                    tail,
                    state,
                    next
                )
                || !new[] { lookup, test, accept, recur }.All(call => TryResolveOrdinaryCallTarget(call, out _))
                || ReadMembershipConsArm(
                    absent,
                    flags,
                    acc,
                    second,
                    x,
                    y
                ) is not { } missing
                || ReadMembershipConsArm(
                    no,
                    flags,
                    acc,
                    second,
                    x,
                    y
                ) is not { } refused
                || !HasProvenRecordInput(
                    function,
                    3,
                    record.Tag.Name,
                    record.Count
                ))
                return false;

            var names = new HashSet<string>(record.Fields.Keys, StringComparer.Ordinal);
            if (!BindOnce(
                names,
                state,
                first,
                second,
                head,
                tail,
                acc,
                x,
                y,
                content,
                flags,
                key,
                next,
                result
            )
                || dropA is not Erlang.Pattern.Variable ignoredA || dropB is not Erlang.Pattern.Variable ignoredB
                || !IsWildcard(ignoredA) && !names.Add(ignoredA.Name) || !IsWildcard(ignoredB) && !names.Add(ignoredB.Name))
                return false;

            int use = Label();
            int denied = Label();
            int scalar = Label();
            int keep = Label();
            int append = Label();
            int join = Label();
            int empty = Label();
            int invalid = Label();
            int unknown = Label();
            int mismatch = Label();
            owner.EmitNonemptyList(2, empty);
            owner.EmitListParts(
                2,
                XRegisterTag,
                5,
                XRegisterTag,
                2
            );
            EmitTupleArityGuard(5, 2, mismatch);
            owner.EmitTuplePart(5, 0, 6);
            EmitTupleArityGuard(6, 3, mismatch);
            owner.EmitTuplePart(5, 1, 7);
            EmitTupleArityGuard(7, 3, mismatch);
            owner.EmitTuplePart(7, 0, 8);
            EmitTupleArityGuard(8, 2, mismatch);
            owner.EmitTuplePart(6, 0, 8);
            owner.Op(ExactEqualTest, LabelTag, mismatch);
            owner.Operand(XRegisterTag, 8);
            owner.Operand(XRegisterTag, 1);
            EmitFrameAllocation(8, 11, 4);
            EmitFrameInitialization(0, 2);
            SaveOutgoingX(7, 5);
            SaveOutgoingX(2, 6);
            SaveOutgoingX(4, 7);
            SaveOutgoingX(3, 8);
            SaveOutgoingX(1, 9);
            SaveOutgoingX(0, 10);
            SaveRequestField(6, 1, 4);
            SaveRequestField(6, 2, 3);
            owner.EmitTupleHeader(YRegisterTag, 3, 2);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(YRegisterTag, 4);
            owner.Operand(YRegisterTag, 3);
            owner.EmitTuplePart(3, left, 0);
            ReloadOutgoingY(2, 1);
            var at = EmitBranchCall(lookup, location);
            owner.Op(GetTupleElement, YRegisterTag, 5);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.Operand(YRegisterTag, 1);
            SaveOutgoingX(0, 0);
            EmitProjectionTest(IsTuple, 0, scalar);
            EmitDetailRecordTest(
                0,
                2,
                tag,
                unknown,
                TupleTypeBits
            );
            owner.EmitTuplePart(
                8,
                right,
                1,
                YRegisterTag
            );
            ReloadOutgoingY(2, 0);
            var previous = EmitBranchCall(test, at);
            EmitTagPair(
                0,
                Term.A(ErlangBooleanAtoms.True),
                use,
                Term.A(ErlangBooleanAtoms.False),
                denied,
                invalid
            );
            Mark(use);
            owner.EmitTuplePart(
                0,
                1,
                0,
                YRegisterTag
            );
            owner.EmitTuplePart(
                5,
                1,
                3,
                YRegisterTag
            );
            ReloadOutgoingY(2, 1);
            ReloadOutgoingY(7, 5);
            ReloadOutgoingY(8, 4);
            ReloadOutgoingY(9, 2);
            ClearDetailSlots(
                0,
                1,
                2,
                3,
                4,
                5,
                7
            );
            EmitBranchCall(accept, previous);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                4
            );
            owner.Op(Jump, LabelTag, join);
            Mark(denied);
            Membership(
                refused,
                previous,
                ExactNotEqualTest,
                keep
            );
            Cons(refused.Tag);
            owner.Op(Jump, LabelTag, join);
            Mark(scalar);
            owner.Op(ExactEqualTest, LabelTag, unknown);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(none.Value);
            Membership(
                missing,
                at,
                ExactEqualTest,
                append
            );
            Mark(keep);
            ReloadOutgoingY(7, 4);
            owner.Op(Jump, LabelTag, join);
            Mark(append);
            Cons(missing.Tag);
            Mark(join);
            ReloadOutgoingY(6, 2);
            ReloadOutgoingY(8, 3);
            ReloadOutgoingY(9, 1);
            ReloadOutgoingY(10, 0);
            EmitProtectedProjectionTail(recur, 11, at);
            Mark(empty);
            EmitProjectionTest(IsNil, 2, failure);
            owner.MoveToX0(XRegisterTag, 4);
            owner.instructions.WriteByte(Return);
            EmitBooleanCaseFailure(invalid, CaseSourceLocation(check));
            EmitBooleanCaseFailure(unknown, CaseSourceLocation(select));
            Mark(mismatch);
            if (match.SourceLine > 0)
                owner.EmitLine(new BeamSourceLocation(match.PreprocessorFile ?? location.File, match.SourceLine));

            owner.Op(BadMatch, XRegisterTag, 5);

            return true;

            void Membership(
                MembershipConsArm arm,
                BeamSourceLocation last,
                byte op,
                int branch
            )
            {
                ReloadOutgoingY(1, 1);
                ClearDetailSlots(
                    0,
                    1,
                    2,
                    5
                );
                owner.EmitConstant(arm.Key, 0);
                EmitBranchCall(arm.Test, last);
                owner.Op(op, LabelTag, branch);
                owner.Operand(XRegisterTag, 0);
                owner.LiteralOperand(Term.A(ErlangBooleanAtoms.True));
            }

            void Cons(Atom name)
            {
                EmitOwnedRecordHeap(3 + 4 * ConsHeapWords, 0);
                EmitWindowSingleton(YRegisterTag, 3, 0);
                EmitDigitCons(YRegisterTag, 4);
                EmitDigitCons(YRegisterTag, 9);
                owner.EmitTagMatchTuple(0, (AtomTag, owner.Intern(name.Name)), (XRegisterTag, 0));
                owner.Op(PutList, XRegisterTag, 0);
                owner.Operand(YRegisterTag, 7);
                owner.Operand(XRegisterTag, 4);
            }
        }
    }
}
