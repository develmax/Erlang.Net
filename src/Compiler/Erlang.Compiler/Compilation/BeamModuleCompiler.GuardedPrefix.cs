using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record CheckedPiece(
            Expr.Match Assertion,
            Integer Lower,
            Term Separator,
            Expr.Call Encode,
            Expr.Call? Recur
        );

        private CheckedPiece? ReadCheckedPiece(Clause clause, string name, string? flag)
        {
            if (clause is not
                {
                    Guard: null, Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Variable head] } list, var mode],
                    Body: Expr.Sequence
                    {
                        Items: [Expr.Match assertion,
                        Expr.List { Items: [Expr.Literal separator, Expr.Call encode] } output]
                    }
                } || !ReadIntegerAssertion(assertion, head, out var lower)
                || !IsUnaryBif(encode, AutoImportNames.IntegerToBinary, head))
            {
                return null;
            }

            if (flag is not null)
            {
                return list.Tail is null && output.Tail is null && mode is Erlang.Pattern.Literal { Value: Atom atom } && atom.Name == flag
                    ? new(
                        assertion,
                        lower,
                        separator.Value,
                        encode,
                        null
                    ) : null;
            }

            return list.Tail is Erlang.Pattern.Variable rest && mode is Erlang.Pattern.Variable input
                && DistinctBindings(head, rest, input)
                && output.Tail is Expr.Call { Module: null, DynamicRemote: false } recur
                && recur.Function == name && MatchesVariables(recur.Arguments, rest, input)
                ? new(
                    assertion,
                    lower,
                    separator.Value,
                    encode,
                    recur
                ) : null;
        }

        private bool TryEmitCheckedPieces(FunctionDefinition function, int failure)
        {
            if (function.Clauses is not [
                { Guard: null, Patterns: [var empty, Erlang.Pattern.Variable], Body: Expr.List { Items: [], Tail: null } },
                    var disabled, var enabled, var more]
                || !IsEmptyListPattern(empty)
                || ReadCheckedPiece(disabled, function.Name, ErlangBooleanAtoms.False) is not { } no
                || ReadCheckedPiece(enabled, function.Name, ErlangBooleanAtoms.True) is not { } yes
                || ReadCheckedPiece(more, function.Name, null) is not { } loop
                || ReadForwardedAtomDomain(function, 1) is not { } flags
                || !flags.All(atom => atom.Name is ErlangBooleanAtoms.True or ErlangBooleanAtoms.False))
            {
                return false;
            }

            int nil = Label();
            int recurse = Label();
            int other = Label();
            int badYes = Label();
            int badNo = Label();
            int badLoop = Label();
            owner.EmitNonemptyList(0, nil);
            owner.EmitListParts(
                0,
                XRegisterTag,
                2,
                XRegisterTag,
                0
            );
            owner.EmitNilTest(XRegisterTag, 0, recurse);
            owner.EmitAtomTest(1, ErlangBooleanAtoms.True, other);
            EmitPiece(yes, badYes);
            Mark(other);
            EmitPiece(no, badNo);
            Mark(recurse);
            EmitPiece(loop, badLoop);
            Mark(nil);
            owner.EmitNilTest(XRegisterTag, 0, failure);
            owner.instructions.WriteByte(Return);
            EmitFalseMatch(badYes, yes.Assertion);
            EmitFalseMatch(badNo, no.Assertion);
            EmitFalseMatch(badLoop, loop.Assertion);

            return true;
        }

        private void EmitPiece(CheckedPiece piece, int rejected)
        {
            EmitAssertedInteger(2, piece.Lower, rejected);
            EmitFrameAllocation(3, piece.Recur is null ? 0 : 2);
            if (piece.Recur is not null)
            {
                SaveOutgoingX(0, 0);
                SaveOutgoingX(1, 1);
            }

            owner.MoveToX0(XRegisterTag, 2);
            var at = EmitBranchCall(piece.Encode, location);
            if (piece.Recur is { } recur)
            {
                EmitMappedSuffix(recur, at, 1);
            }

            EmitOwnedRecordHeap(2 * ConsHeapWords, 1);
            EmitBranchCons(() => owner.Operand(piece.Recur is null ? XRegisterTag : YRegisterTag, 0), piece.Recur is null ? null : 0, 0);
            EmitBranchCons(() => owner.LiteralOperand(piece.Separator), 0, 0);
            owner.EmitFrameReturn(piece.Recur is null ? 0 : 1);
        }

        private bool OnlyReturnsTrue(FunctionDefinition function)
        {
            if (owner.IsDeclaredNative((function.Name, function.Arity)))
            {
                return false;
            }

            // This is a property of normal exits. A self back edge contributes
            // no new result. A failed match never reaches its successor.
            foreach (var clause in function.Clauses)
            {
                Expr exit = clause.Body is Expr.Sequence sequence ? sequence.Items[^1] : clause.Body;
                if (!MatchesTruth(exit)
                    && exit is not Expr.Match { Pattern: Erlang.Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } } }
                    && !(exit is Expr.Call { Module: null, DynamicRemote: false } call
                        && call.Function == function.Name && call.Arguments.Count == function.Arity))
                {
                    return false;
                }
            }

            return true;
        }

        private bool TryEmitGuardedPrefix(FunctionDefinition function, int failure)
        {
            if (function.Clauses is not [
                {
                    Patterns: [var pattern, ..] parameters, Guard: Expr.Binary
                    {
                        Operator: ErlangOperators.AndAlso,
                        Left: Expr.Binary { Operator: ErlangOperators.AndAlso, Left: var firstGuard } tests
                    } guard, Body: var body
                }]
                || (pattern is AliasPattern alias ? alias.Left : pattern) is not Erlang.Pattern.List
                {
                    Items: [Erlang.Pattern.Variable first, Erlang.Pattern.Variable second], Tail: Erlang.Pattern.Variable rest
                } || !DistinctBindings(first, second, rest)
                || ReadAssertedInteger(firstGuard, first) is not { } a
                || ReadAssertedInteger(guard with { Left = tests.Right }, second) is not { } b)
            {
                return false;
            }

            void Prefix(int head, int tail)
            {
                owner.EmitNonemptyList(0, failure);
                owner.EmitListParts(
                    0,
                    XRegisterTag,
                    head,
                    XRegisterTag,
                    tail
                );
                owner.EmitNonemptyList(tail, failure);
                owner.EmitListParts(
                    tail,
                    XRegisterTag,
                    tail + 1,
                    XRegisterTag,
                    tail
                );
                EmitAssertedInteger(head, a, failure);
                EmitAssertedInteger(tail + 1, b, failure);
            }

            if (parameters is [AliasPattern { Right: Erlang.Pattern.Variable whole }]
                && DistinctBindings(
                    first,
                    second,
                    rest,
                    whole
                )
                && body is Expr.Sequence
                {
                    Items: [
                    Expr.Match
                    {
                        Pattern: Erlang.Pattern.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } },
                        Value: Expr.Call { Module: null, DynamicRemote: false } verify
                    },
                    Expr.Variable returned]
                }
                && whole.Name == returned.Name && MatchesVariables(verify.Arguments, rest)
                && localFunctions.TryGetValue((verify.Function, 1), out var validator) && OnlyReturnsTrue(validator))
            {
                Prefix(1, 2);
                EmitFrameAllocation(3, 1);
                SaveOutgoingX(0, 0);
                owner.MoveToX0(XRegisterTag, 2);
                EmitBranchCall(verify, location);
                ReloadOutgoingY(0, 0);
                owner.EmitFrameReturn(1);

                return true;
            }

            if (parameters is not [Erlang.Pattern.List, Erlang.Pattern.Variable extra]
                || !DistinctBindings(
                    first,
                    second,
                    rest,
                    extra
                )
                || body is not Expr.Call
                {
                    Arguments: [Expr.List
                    {
                        Items: [Expr.Call left, Expr.Literal separator, Expr.Call right],
                        Tail: Expr.Call tail
                    }]
                } finish
                || !TryResolveOrdinaryCallTarget(finish, out _)
                || !IsUnaryBif(left, AutoImportNames.IntegerToBinary, first)
                || !IsUnaryBif(right, AutoImportNames.IntegerToBinary, second)
                || !MatchesVariables(tail.Arguments, rest, extra) || !TryResolveOrdinaryCallTarget(tail, out _))
            {
                return false;
            }

            Prefix(2, 3);
            EmitFrameAllocation(5, 3);
            SaveOutgoingX(4, 0);
            SaveOutgoingX(3, 1);
            SaveOutgoingX(1, 2);
            owner.MoveToX0(XRegisterTag, 2);
            var at = EmitBranchCall(left, location);
            owner.Op(Swap, YRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            at = EmitBranchCall(right, at);
            at = EmitMappedSuffix(tail, at, 2);
            EmitOwnedRecordHeap(3 * ConsHeapWords, 1);
            EmitBranchCons(() => owner.Operand(YRegisterTag, 1), 0, 0);
            EmitBranchCons(() => owner.LiteralOperand(separator.Value), 0, 0);
            EmitBranchCons(() => owner.Operand(YRegisterTag, 0), 0, 0);
            EmitBranchTail(finish, 2, at);

            return true;
        }

        private BeamSourceLocation EmitMappedSuffix(Expr.Call call, BeamSourceLocation at, int retained)
        {
            // Copy out the two suffix arguments before reusing their slots.
            ReloadOutgoingY(retained - 1, 2);
            ReloadOutgoingY(retained, 1);
            SaveOutgoingX(0, retained);
            if (retained == 2)
            {
                owner.MoveRegister(
                    YRegisterTag,
                    0,
                    YRegisterTag,
                    1
                );
            }

            EmitRangeTrim(1, retained);
            owner.MoveToX0(XRegisterTag, 2);

            return EmitBranchCall(call, at);
        }
    }
}
