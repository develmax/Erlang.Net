using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitEscapedFold(FunctionDefinition function, int failure)
        {
            if (recursiveClosure is not null || !CanUseEntryTypeFacts() || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable a, Erlang.Pattern.List
                    {
                        Items: [
                        Erlang.Pattern.Literal marker, Erlang.Pattern.Literal escaped], Tail: Erlang.Pattern.Variable rest
                    },
                        Erlang.Pattern.Variable b], Body: Expr.Call
                        {
                            Arguments: [Expr.Variable x, Expr.Variable y,
                            Expr.List { Items: [Expr.Literal literal], Tail: Expr.Variable z }]
                        } push
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable context, Erlang.Pattern.List
                    {
                        Items: [
                        Erlang.Pattern.Literal same], Tail: Erlang.Pattern.Variable suffix
                    }, Erlang.Pattern.Variable accumulator],
                    Body: Expr.Case
                    {
                        Value: Expr.Call { Module: null, DynamicRemote: false } parse, Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple
                            {
                                Items: [Erlang.Pattern.Variable token,
                                Erlang.Pattern.Variable remaining]
                            }], Body: Expr.Sequence
                            {
                                Items: [
                                    Expr.Call { Arguments: [Expr.Literal prefix, Expr.Variable value] } observe,
                                    Expr.Match { Pattern: Erlang.Pattern.Literal expected, Value: Expr.Call consume } check, Expr.Call next]
                            }
                        },
                        { Guard: null, Patterns: [Erlang.Pattern.Literal miss], Body: Expr.Variable current }]
                    }
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable target, Erlang.Pattern.List
                    {
                        Items: [
                        Erlang.Pattern.Variable item], Tail: Erlang.Pattern.Variable tail
                    }, Erlang.Pattern.Variable acc],
                    Body: Expr.Call
                    {
                        Arguments: [Expr.Variable first, Expr.Variable second,
                            Expr.List { Items: [Expr.Variable head], Tail: Expr.Variable end }]
                    } collect
                },
                {
                    Guard: null, Patterns: [var unused, Erlang.Pattern.List { Items: [], Tail: null }, Erlang.Pattern.Variable last],
                    Body: Expr.Variable final
                }]
                || !DistinctBindings(a, rest, b) || !DistinctBindings(
                    context,
                    suffix,
                    accumulator,
                    token,
                    remaining
                )
                || !DistinctBindings(
                    target,
                    item,
                    tail,
                    acc
                ) || !IndependentVariables([unused], last) || IsWildcard(last)
                || x.Name != a.Name || y.Name != rest.Name || z.Name != b.Name || !marker.Value.Equals(same.Value)
                || !MatchesVariables(parse.Arguments, suffix) || !localFunctions.TryGetValue((parse.Function, 1), out var producer)
                || owner.IsDeclaredNative((parse.Function, 1)) || ReadBoundedPrefix(producer) is not { } grammar || !grammar.Error.Equals(miss.Value)
                || grammar.Delegate is not { Module: null, DynamicRemote: false } delegated
                || !localFunctions.TryGetValue((delegated.Function, 2), out var nested) || ReadDelimitedReverse(nested) is null
                || token.Name != value.Name || !MatchesVariables(consume.Arguments, token, context) || current.Name != accumulator.Name
                || !MatchesVariables(
                    next.Arguments,
                    context,
                    remaining,
                    accumulator
                )
                || first.Name != target.Name || second.Name != tail.Name || head.Name != item.Name || end.Name != acc.Name || final.Name != last.Name
                || !TryResolveOrdinaryCallTarget(push, out _) || !TryResolveOrdinaryCallTarget(collect, out _)
                || !TryResolveOrdinaryCallTarget(observe, out _) || !TryResolveOrdinaryCallTarget(consume, out _)
                || next is not { Module: null, DynamicRemote: false } || !entries.TryGetValue((next.Function, 3), out int entry))
            {
                return false;
            }

            int decoded = Label();
            int stop = Label();
            int ordinary = Label();
            int empty = Label();
            int failed = Label();
            owner.EmitNonemptyList(1, empty);
            owner.EmitListParts(
                1,
                XRegisterTag,
                3,
                XRegisterTag,
                1
            );
            Test(marker.Value, ordinary);
            owner.EmitNonemptyList(1, decoded);
            owner.EmitListParts(
                1,
                XRegisterTag,
                3,
                XRegisterTag,
                4
            );
            Test(escaped.Value, decoded);
            EmitOwnedRecordHeap(ConsHeapWords, 5);
            EmitBranchCons(() => owner.LiteralOperand(literal.Value), 2, 2);
            owner.MoveRegister(
                XRegisterTag,
                4,
                XRegisterTag,
                1
            );
            EmitPreparedTail(push, location);
            Mark(decoded);
            EmitFrameAllocation(3, 4);
            EmitFrameInitialization(0, 2);
            SaveOutgoingX(2, 2);
            SaveOutgoingX(0, 3);
            owner.MoveToX0(XRegisterTag, 1);
            var at = EmitBranchCall(parse, location);
            owner.Op(IsTuple, LabelTag, stop);
            owner.EmitTypedRegister(0, TupleTypeBits | AtomTypeBits);
            EmitSavedTupleField(
                XRegisterTag,
                0,
                0,
                1
            );
            EmitSavedTupleField(
                XRegisterTag,
                0,
                1,
                0
            );
            ReloadOutgoingY(1, 1);
            owner.EmitConstant(prefix.Value, 0);
            at = EmitBranchCall(observe, at);
            ReloadOutgoingY(3, 1);
            ReloadOutgoingY(1, 0);
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                1
            );
            EmitRangeTrim(1, 3);
            at = EmitBranchCall(consume, at);
            owner.Op(ExactEqualTest, LabelTag, failed);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(expected.Value);
            ReloadOutgoingY(0, 1);
            ReloadOutgoingY(1, 2);
            ReloadOutgoingY(2, 0);
            EmitTailLocal(owner.LocalCallTarget(next.Function, 3, entry), 3, 3);
            Mark(stop);
            ReloadOutgoingY(2, 0);
            owner.EmitFrameReturn(4);
            Mark(ordinary);
            EmitOwnedRecordHeap(ConsHeapWords, 4);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 3), 2, 2);
            EmitPreparedTail(collect, location);
            Mark(empty);
            owner.EmitNilTest(XRegisterTag, 1, failure);
            owner.MoveToX0(XRegisterTag, 2);
            owner.instructions.WriteByte(Return);
            Mark(failed);
            if (check.SourceLine != at.Line && check.SourceLine > 0)
            {
                owner.EmitLine(new(check.PreprocessorFile ?? location.File, check.SourceLine));
            }
            owner.Op(BadMatch, XRegisterTag, 0);

            return true;

            void Test(Term constant, int rejected)
            {
                owner.Op(ExactEqualTest, LabelTag, rejected);
                owner.Operand(XRegisterTag, 3);
                owner.LiteralOperand(constant);
            }
        }
    }
}
