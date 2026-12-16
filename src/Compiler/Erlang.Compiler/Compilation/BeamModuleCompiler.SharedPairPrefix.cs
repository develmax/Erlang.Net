using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitSharedPairPrefix(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || function.IsInlineFailure || owner.receiveScratchRegisters is not null
                || owner.IsDeclaredNative((function.Name, function.Arity))
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Variable input, Erlang.Pattern.Variable x,
                    Erlang.Pattern.Variable y, Erlang.Pattern.Variable a, Erlang.Pattern.Variable b],
                        Body: Expr.Sequence
                        {
                            Items: [
                        Expr.Match
                            {
                                Pattern: Erlang.Pattern.Variable prefix, Value: Expr.List
                                {
                                    Items: [
                            Expr.Tuple { Items: [Expr.Literal { Value: Atom first }, Expr.Variable left] },
                            Expr.Tuple { Items: [Expr.Literal { Value: Atom second }, Expr.Variable right] }, ..]
                                } items
                            },
                        Expr.Case
                            {
                                Value: Expr.Call
                                {
                                    Arguments: [
                            Expr.Binary { Operator: ErlangOperators.Append, Left: Expr.Variable p, Right: Expr.Variable s } append,
                            Expr.Binary { Operator: ErlangOperators.Append, Left: Expr.Variable q, Right: Expr.Variable t } next,
                            Expr.Tuple { Items: [Expr.Variable u, Expr.Variable v] }]
                                } invoke, Clauses: [
                                {
                                    Guard: null, Patterns: [Erlang.Pattern.Tuple
                                    {
                                        Items: [Erlang.Pattern.Literal { Value: Atom ok },
                                Erlang.Pattern.Variable carried]
                                    }], Body: Expr.Tuple { Items: [Expr.Literal pass, Expr.Variable keep] }
                                },
                                {
                                    Guard: null, Patterns: [Erlang.Pattern.Tuple
                                    {
                                        Items: [Erlang.Pattern.Literal { Value: Atom extra },
                                Erlang.Pattern.Variable value, ..]
                                    } large], Body: Expr.Tuple { Items: [Expr.Literal same, Expr.Variable result] }
                                },
                                {
                                    Guard: null, Patterns: [Erlang.Pattern.Tuple
                                    {
                                        Items: [Erlang.Pattern.Literal { Value: Atom failed },
                                Erlang.Pattern.Variable reason]
                                    }], Body: var reject
                                }]
                            } decision]
                        }
                    }]
                || input.Name != left.Name || input.Name != right.Name || p.Name != prefix.Name || q.Name != prefix.Name
                || s.Name != a.Name || t.Name != b.Name || u.Name != x.Name || v.Name != y.Name
                || !DistinctBindings(
                    input,
                    x,
                    y,
                    a,
                    b,
                    prefix,
                    carried
                ) || !DistinctBindings(
                    input,
                    x,
                    y,
                    a,
                    b,
                    prefix,
                    value
                )
                || !DistinctBindings(
                    input,
                    x,
                    y,
                    a,
                    b,
                    prefix,
                    reason
                )
                || !ok.Equals(pass.Value) || !ok.Equals(same.Value) || ok.Equals(failed) || large.Items.Count <= 2
                || carried.Name != keep.Name || value.Name != result.Name
                || !TryFoldSourceConstant(new Expr.List(items.Items.Skip(2).ToArray(), items.Tail), out var suffix)
                || !TryResolveOrdinaryCallTarget(invoke, out _)
                || ReadPrefixedReturn(reject) is not
                {
                    Body: Expr.Binary
                    {
                        Operator: ErlangOperators.Append, Left: var message,
                        Right: Expr.Binary
                        {
                            Operator: ErlangOperators.Append, Left: Expr.Variable filename,
                            Right: Expr.Call
                            {
                                Arguments: [Expr.Call
                                {
                                    Arguments: [var template, Expr.List
                                    {
                                        Items: [Expr.Variable error],
                                        Tail: null
                                    }]
                                } format]
                            } collect
                        } detail
                    } describe
                } report
                || filename.Name != input.Name || reason.Name != error.Name || !TryFoldSourceConstant(message, out var text)
                || !TryFoldSourceConstant(template, out var spec) || !TryResolveOrdinaryCallTarget(collect, out _)
                || !TryResolveOrdinaryCallTarget(format, out _))
                return false;

            var checks = new List<EventRecord>();
            foreach (var field in large.Items.Skip(2))
            {
                if (ReadEventRecord(field) is not { Alias: null, Fields.Count: 0 } check)
                    return false;

                checks.Add(check);
            }

            int extended = Label();
            int pair = Label();
            int success = Label();
            int failure = Label();
            int invalid = Label();
            int slots = function.Arity;
            int pairWords = 3;
            EmitFrameAllocation(function.Arity, slots, 2 * (pairWords + ConsHeapWords));
            SaveOutgoingX(4, 1);
            SaveOutgoingX(2, 2);
            SaveOutgoingX(1, 3);
            SaveOutgoingX(0, 4);
            owner.EmitTagMatchTuple(0, (AtomTag, owner.Intern(second.Name)), (XRegisterTag, 0));
            owner.Op(PutList, XRegisterTag, 0);
            owner.LiteralOperand(suffix);
            owner.Operand(XRegisterTag, 0);
            owner.EmitTagMatchTuple(1, (AtomTag, owner.Intern(first.Name)), (YRegisterTag, 4));
            owner.Op(PutList, XRegisterTag, 1);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(YRegisterTag, 0);
            owner.MoveRegister(
                XRegisterTag,
                3,
                XRegisterTag,
                1
            );
            ReloadOutgoingY(0, 0);
            var at = location;
            owner.EmitArithmeticLine(append.SourceLine, ref at);
            EmitAppend();
            ReloadOutgoingY(0, 2);
            ReloadOutgoingY(1, 1);
            SaveOutgoingX(0, 1);
            ClearDetailSlots(0);
            owner.MoveToX0(XRegisterTag, 2);
            owner.EmitArithmeticLine(next.SourceLine, ref at);
            EmitAppend();
            EmitOwnedRecordHeap(pairWords, 1);
            owner.EmitTagMatchTuple(2, (YRegisterTag, 3), (YRegisterTag, 2));
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            ReloadOutgoingY(1, 0);
            ClearDetailSlots(1, 2, 3);
            at = EmitBranchCall(invoke, at);
            EmitProjectionTest(IsTuple, 0, invalid);
            EmitTwoArities(
                2,
                pair,
                large.Items.Count,
                extended,
                invalid
            );
            Mark(extended);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitAtomTest(1, extra.Name, invalid);
            for (int i = 0; i < checks.Count; i++)
            {
                owner.EmitTuplePart(0, i + 2, 1);
                EmitDetailRecordTest(
                    1,
                    checks[i].Count,
                    checks[i].Tag,
                    invalid
                );
            }

            EmitOwnedRecordHeap(pairWords, 1);
            owner.EmitTuplePart(0, 1, 0);
            owner.EmitTagMatchTuple(0, (AtomTag, owner.Intern(ok.Name)), (XRegisterTag, 0));
            owner.EmitFrameReturn(slots);
            Mark(pair);
            owner.EmitTuplePart(0, 0, 1);
            EmitTagPair(
                1,
                ok,
                success,
                failed,
                failure,
                invalid
            );
            Mark(success);
            owner.EmitFrameReturn(slots);
            Mark(failure);
            EmitOwnedRecordHeap(ConsHeapWords, 1);
            owner.EmitTuplePart(0, 1, 0);
            EmitWindowSingleton(XRegisterTag, 0, 1);
            owner.EmitConstant(spec, 0);
            at = EmitBranchCall(format, at);
            at = EmitBranchCall(collect, at);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            ReloadOutgoingY(4, 0);
            EmitRangeTrim(slots, 0);
            owner.EmitArithmeticLine(detail.SourceLine, ref at);
            EmitAppend();
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            owner.EmitConstant(text, 0);
            owner.EmitArithmeticLine(describe.SourceLine, ref at);
            EmitAppend();
            EmitPrefixedReturn(report, at);
            Mark(invalid);
            EmitCaseEnd(CaseSourceLocation(decision));

            return true;
        }
    }
}
