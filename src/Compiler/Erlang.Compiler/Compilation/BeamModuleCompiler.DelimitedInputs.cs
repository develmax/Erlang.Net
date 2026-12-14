using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitDelimitedInputs(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || owner.IsDeclaredNative((function.Name, function.Arity)))
                return false;

            if (function.Clauses is [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input], Body: Expr.Case
                    {
                        Value: Expr.Call { Arguments: [Expr.Variable source, var options] } open, Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple
                            {
                                Items: [Erlang.Pattern.Literal { Value: Atom good },
                            Erlang.Pattern.Variable handle]
                            }], Body: Expr.Call { Arguments: [Expr.Variable supplied, var initial] } read
                        },
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple
                            {
                                Items: [Erlang.Pattern.Literal { Value: Atom bad },
                            Erlang.Pattern.Variable ignored]
                            }], Body: var report
                        }]
                    } choice
                }]
                && DistinctBindings(input, handle) && IndependentVariables([ignored], input) && !good.Equals(bad)
                && input.Name == source.Name && supplied.Name == handle.Name && TryFoldSourceConstant(options, out var settings)
                && TryFoldSourceConstant(initial, out var seed) && TryResolveOrdinaryCallTarget(open, out _) && TryResolveOrdinaryCallTarget(read, out _)
                && ReadPrefixedReturn(report) is
                {
                    Body: Expr.Binary
                    {
                        Operator: ErlangOperators.Append, Left: var prefix,
                        Right: Expr.Variable arg
                    } append
                } rejection && arg.Name == input.Name && TryFoldSourceConstant(prefix, out var message))
            {
                int success = Label();
                int failure = Label();
                int invalid = Label();
                EmitFrameAllocation(1, 1);
                SaveOutgoingX(0, 0);
                owner.EmitConstant(settings, 1);
                var at = EmitBranchCall(open, location);
                EmitTupleArityGuard(0, 2, invalid);
                owner.EmitTuplePart(0, 0, 1);
                EmitTagPair(
                    1,
                    good,
                    success,
                    bad,
                    failure,
                    invalid
                );
                Mark(success);
                owner.EmitTuplePart(0, 1, 0);
                owner.EmitConstant(seed, 1);
                EmitProtectedProjectionTail(read, 1, at);
                Mark(failure);
                ReloadOutgoingY(0, 1);
                EmitRangeTrim(1, 0);
                owner.EmitConstant(message, 0);
                owner.EmitArithmeticLine(append.SourceLine, ref at);
                EmitAppend();
                EmitPrefixedReturn(rejection, at);
                Mark(invalid);
                EmitCaseEnd(CaseSourceLocation(choice));

                return true;
            }

            if (function.Clauses is [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable stream, Erlang.Pattern.Variable acc],
                    Body: Expr.Sequence
                    {
                        Items: [
                    Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable line, Value: Expr.Case
                            {
                                Value: Expr.Call { Arguments: [Expr.Variable operand, var option] } fetch, Clauses: [
                                { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom end }], Body: var special },
                                { Guard: null, Patterns: [Erlang.Pattern.Variable raw], Body: Expr.Call clean }]
                            }
                        }, Expr.Call next]
                    }
                }]
                && DistinctBindings(
                    stream,
                    acc,
                    line,
                    raw
                ) && TryFoldSourceConstant(option, out var parameter)
                && TryFoldSourceConstant(special, out var last) && stream.Name == operand.Name
                && MatchesVariables(clean.Arguments, raw) && MatchesVariables(
                    next.Arguments,
                    stream,
                    acc,
                    line
                )
                && new[] { fetch, clean, next }.All(call => TryResolveOrdinaryCallTarget(call, out _)))
            {
                int convert = Label();
                int resume = Label();
                EmitFrameAllocation(2, 2);
                SaveOutgoingX(1, 0);
                SaveOutgoingX(0, 1);
                owner.EmitConstant(parameter, 1);
                var at = EmitBranchCall(fetch, location);
                owner.EmitAtomTest(0, end.Name, convert);
                owner.EmitConstant(last, 2);
                JumpTo(resume);
                Mark(convert);
                at = EmitBranchCall(clean, at);
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    2
                );
                Mark(resume);
                ReloadOutgoingY(0, 1);
                ReloadOutgoingY(1, 0);
                EmitProtectedProjectionTail(next, 2, at);

                return true;
            }

            return TryEmitDelimitedAccumulator(function);
        }

        private bool TryEmitDelimitedAccumulator(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable a, Erlang.Pattern.Variable b, Erlang.Pattern.Literal { Value: Atom end }],
                    Body: Expr.Sequence { Items: [Expr.Call close, Expr.Tuple { Items: [Expr.Literal { Value: Atom tag }, Expr.Variable last] }] }
                },
                { Guard: null, Patterns: [Erlang.Pattern.Variable c, Erlang.Pattern.Variable d, var nil], Body: Expr.Call skip },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable e, Erlang.Pattern.Variable f,
                        Erlang.Pattern.List { Items: [Erlang.Pattern.Literal marker], Tail: Erlang.Pattern.Variable ignored }], Body: Expr.Call again
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable stream, Erlang.Pattern.Variable acc, Erlang.Pattern.Variable line],
                    Body: Expr.Case
                    {
                        Value: Expr.Call { Arguments: [Expr.Variable arg, var key, var settings] } split, Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Variable left, Erlang.Pattern.Variable right], Tail: null }],
                            Body: var result
                        },
                        { Guard: null, Patterns: [Erlang.Pattern.Variable any], Body: var error }]
                    }
                }]
                || !DistinctBindings(a, b) || !DistinctBindings(c, d) || !DistinctBindings(e, f) || !IndependentVariables([ignored], e, f)
                || !DistinctBindings(
                    stream,
                    acc,
                    line,
                    left,
                    right
                ) || !IndependentVariables(
                    [any],
                    stream,
                    acc,
                    line
                )
                || !MatchesVariables(close.Arguments, a) || last.Name != b.Name || !IsEmptyListPattern(nil)
                || !MatchesVariables(skip.Arguments, c, d) || !MatchesVariables(again.Arguments, e, f)
                || skip.Module is not null || again.Module is not null || skip.Function != again.Function
                || !new[] { close, skip, again, split }.All(call => TryResolveOrdinaryCallTarget(call, out _))
                || arg.Name != line.Name || !TryFoldSourceConstant(key, out var separator) || !TryFoldSourceConstant(settings, out var options)
                || ReadPrefixedReturn(error) is not { Body: Expr.Variable raw } failure || raw.Name != line.Name)
                return false;

            Expr.Call? convert = null;
            Term[] constants = [];
            string second = right.Name;
            if (result is Expr.Sequence
                {
                    Items: [
                Expr.Match
                    {
                        Pattern: Erlang.Pattern.Variable binding, Value: Expr.Call
                        {
                            Arguments: [
                    Expr.Variable source, ..]
                        } trans
                    }, Expr.Call tail]
                })
            {
                if (source.Name != right.Name || !DistinctBindings(
                    stream,
                    acc,
                    line,
                    left,
                    right,
                    binding
                )
                    || !TryResolveOrdinaryCallTarget(trans, out _) || trans.Arguments.Count >= FirstReservedXRegister
                    || ReadConstantArguments(trans.Arguments.Skip(1).ToArray()) is not { } values)
                    return false;

                convert = trans;
                constants = values;
                second = binding.Name;
                result = tail;
            }

            if (result is not Expr.Call
                {
                    Arguments: [Expr.Variable current, Expr.List
                    {
                        Items: [
                    Expr.Tuple { Items: var cells and [Expr.Variable x, Expr.Variable y, ..] }], Tail: Expr.Variable old
                    }]
                } next
                || !TryResolveOrdinaryCallTarget(next, out _) || current.Name != stream.Name || old.Name != acc.Name
                || x.Name != left.Name || y.Name != second || ReadConstantArguments(cells.Skip(2).ToArray()) is not { } extra)
                return false;

            int scalar = Label();
            int empty = Label();
            int repeat = Label();
            int content = Label();
            int reject = Label();
            owner.EmitNonemptyList(2, scalar);
            owner.Op(GetHead, XRegisterTag, 2);
            owner.Operand(XRegisterTag, 3);
            owner.Op(ExactEqualTest, LabelTag, content);
            owner.Operand(XRegisterTag, 3);
            owner.LiteralOperand(marker.Value);
            JumpTo(repeat);
            Mark(scalar);
            EmitProjectionTest(IsAtom, 2, empty);
            owner.EmitAtomTest(
                2,
                end.Name,
                content,
                AtomTypeBits
            );
            EmitFrameAllocation(2, 1);
            SaveOutgoingX(1, 0);
            EmitBranchCall(close, location);
            EmitOwnedRecordHeap(3, 0);
            owner.EmitTagMatchTuple(0, (AtomTag, owner.Intern(tag.Name)), (YRegisterTag, 0));
            owner.EmitFrameReturn(1);
            Mark(empty);
            EmitProjectionTest(IsNil, 2, content);
            Mark(repeat);
            EmitPreparedTail(skip, location);
            Mark(content);
            int saved = convert is null ? 0 : 1;
            int frame = 3 + saved;
            EmitFrameAllocation(3, frame);
            EmitFrameInitialization(0, saved);
            for (int i = 2; i >= 0; i--)
                SaveOutgoingX(i, frame - 1 - i);

            owner.EmitOrderedTailMoves([(0, 2)], [(1, separator), (2, options)]);
            var at = EmitBranchCall(split, location);
            owner.EmitNonemptyList(0, reject);
            owner.EmitListParts(
                0,
                convert is null ? XRegisterTag : YRegisterTag,
                convert is null ? 1 : 0,
                XRegisterTag,
                0
            );
            owner.EmitNonemptyList(0, reject);
            owner.EmitListParts(
                0,
                XRegisterTag,
                convert is null ? 2 : 1,
                XRegisterTag,
                0
            );
            EmitProjectionTest(IsNil, 0, reject);
            if (convert is not null)
            {
                owner.EmitOrderedTailMoves([(0, 1)], constants.Select((term, i) => (i + 1, term)).ToList());
                owner.MoveRegister(
                    YRegisterTag,
                    0,
                    YRegisterTag,
                    1
                );
                EmitRangeTrim(1, 3);
                at = EmitBranchCall(convert, at);
            }

            EmitOwnedRecordHeap(3 + extra.Length + ConsHeapWords, convert is null ? 3 : 1);
            owner.EmitTupleHeader(XRegisterTag, 2 + extra.Length);
            owner.Operand(convert is null ? XRegisterTag : YRegisterTag, convert is null ? 1 : 0);
            owner.Operand(XRegisterTag, convert is null ? 2 : 0);
            foreach (var cell in extra)
                owner.LiteralOperand(cell);

            owner.Op(PutList, XRegisterTag, 0);
            owner.Operand(YRegisterTag, 1);
            owner.Operand(XRegisterTag, 1);
            ReloadOutgoingY(2, 0);
            EmitProtectedProjectionTail(next, 3, at);
            Mark(reject);
            EmitSavedPrefixedReturn(failure, saved, frame);

            return true;
        }

        private void EmitSavedPrefixedReturn(PrefixedReturn plan, int input, int frame)
        {
            EmitOwnedRecordHeap(plan.Between.Length * ConsHeapWords, 0);
            for (int i = plan.Between.Length - 1; i >= 0; i--)
            {
                owner.instructions.WriteByte(PutList);
                owner.LiteralOperand(plan.Between[i]);
                owner.Operand(i == plan.Between.Length - 1 ? YRegisterTag : XRegisterTag, i == plan.Between.Length - 1 ? input : 0);
                owner.Operand(XRegisterTag, i == 0 ? 1 : 0);
            }

            EmitRangeTrim(frame, 0);
            owner.EmitConstant(plan.Prefix, 0);
            owner.EmitCallLine(plan.Collect, location);
            EmitAppend();
            EmitBranchCall(plan.Collect, CallLocation(plan.Collect, location));
            EmitOwnedRecordHeap(3, 1);
            owner.EmitTagMatchTuple(0, (AtomTag, owner.Intern(plan.Tag.Name)), (XRegisterTag, 0));
            owner.EmitFrameReturn(0);
        }
    }
}
