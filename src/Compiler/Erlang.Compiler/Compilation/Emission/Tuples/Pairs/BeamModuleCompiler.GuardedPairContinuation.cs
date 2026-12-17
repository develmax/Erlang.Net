using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitGuardedPairContinuation(FunctionDefinition function, int failure)
        {
            if (recursiveClosure is not null || !CanUseEntryTypeFacts() || function.Clauses is not [
                {
                    Guard: { } initialGuard, Patterns: [Erlang.Pattern.Variable first, Erlang.Pattern.Variable original,
                        Erlang.Pattern.Tuple { Items: [var a, var b] }, var c],
                    Body: Expr.Tuple
                    {
                        Items: [Expr.RecordUpdate
                        {
                            Value: Expr.Variable input, Fields: [
                                { Value: var literal }]
                        } update, var firstTail]
                    }
                },
                {
                    Guard: { } mainGuard, Patterns: [Erlang.Pattern.Variable second, Erlang.Pattern.Variable state,
                        Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable left, Erlang.Pattern.Variable right] },
                        Erlang.Pattern.Variable extra],
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match { Pattern: Erlang.Pattern.Variable saved, Value: Expr.Call project },
                            Expr.Match { Pattern: Erlang.Pattern.Variable result, Value: Expr.Call combine },
                            Expr.Tuple { Items: [Expr.Variable x, Expr.Variable y] }]
                    }
                },
                {
                    Guard: null, Patterns: [var p, Erlang.Pattern.Variable current, var q, var nil],
                    Body: Expr.Tuple { Items: [Expr.Variable kept, var thirdTail] }
                },
                {
                    Guard: null, Patterns: [var r, var s, var t, AliasPattern alias],
                    Body: Expr.Tuple { Items: [Expr.Variable nonempty, var fourthTail] }
                }]
                || !DistinctBindings(first, original) || !IsEmptyListPattern(a) || !IsEmptyListPattern(b) || !IsEmptyListPattern(c)
                || update.FailureSourceLine <= 0 || update.Arity >= RecordUpdateArityLimit || original.Name != input.Name
                || !TryFoldSourceConstant(literal, out var value) || !TryFoldSourceConstant(firstTail, out var firstEnd)
                || !DistinctBindings(
                    second,
                    state,
                    left,
                    right,
                    extra,
                    saved,
                    result
                ) || x.Name != result.Name || y.Name != saved.Name
                || !MatchesVariables(project.Arguments, state, right) || !MatchesVariables(
                    combine.Arguments,
                    state,
                    left,
                    right,
                    extra
                )
                || !TryResolveOrdinaryCallTarget(project, out _) || !TryResolveOrdinaryCallTarget(combine, out _)
                || !IndependentVariables([p, q], current) || IsWildcard(current) || current.Name != kept.Name || !IsEmptyListPattern(nil)
                || !TryReadPatternAlias(alias, out var bound, out var shape) || bound.Name != nonempty.Name || IsWildcard(bound)
                || shape is not Erlang.Pattern.List { Items: [var head], Tail: { } rest } || !IndependentVariables([r, s, t, head, rest], bound)
                || !TryFoldSourceConstant(thirdTail, out var thirdEnd) || !TryFoldSourceConstant(fourthTail, out var fourthEnd))
            {
                return false;
            }

            var prior = new List<Atom>();
            var next = new List<Atom>();
            if (!ReadAtomGuardKeys(initialGuard, first.Name, prior) || !ReadAtomGuardKeys(mainGuard, second.Name, next)
                || prior.Count == 0 || next.Distinct().Count() < 2 || !next.Except(prior).Any())
            {
                return false;
            }
            int replace = Label();
            int general = Label();
            int process = Label();
            int fallback = Label();
            int empty = Label();
            int bad = Label();
            owner.EmitTupleCheck(2, 2, fallback);
            owner.EmitTuplePart(2, 0, 4);
            owner.EmitTuplePart(2, 1, 5);
            owner.EmitNilTest(XRegisterTag, 4, general);
            owner.EmitNilTest(XRegisterTag, 5, general);
            owner.EmitNilTest(XRegisterTag, 3, general);
            var comparer = Comparer<Atom>.Create(CompareAtoms);
            owner.EmitMembershipSelect(0, fallback, prior.Union(next).OrderBy(key => key, comparer)
                .Select(key => ((Term)key, prior.Contains(key) ? replace : process)));
            Mark(replace);
            owner.EmitRecordTest(
                bad,
                XRegisterTag,
                1,
                Term.A(update.Name),
                update.Arity
            );
            EmitOwnedRecordHeap(update.Arity + 4, 2);
            EmitOwnedRecordUpdate(
                update.Arity,
                XRegisterTag,
                1,
                0,
                [(update.Fields[0].Index, XRegisterTag, 0, value)]
            );
            Pair(0, firstEnd);
            Mark(general);
            owner.EmitMembershipSelect(0, fallback, next.Distinct().OrderBy(key => key, comparer).Select(key => ((Term)key, process)));
            Mark(process);
            EmitFrameAllocation(6, 4);
            SaveOutgoingX(4, 0);
            SaveOutgoingX(5, 1);
            SaveOutgoingX(3, 2);
            SaveOutgoingX(1, 3);
            owner.MoveToX0(XRegisterTag, 1);
            owner.MoveRegister(
                XRegisterTag,
                5,
                XRegisterTag,
                1
            );
            var at = EmitBranchCall(project, location);
            ReloadOutgoingY(0, 1);
            ReloadOutgoingY(1, 2);
            ReloadOutgoingY(3, 4);
            SaveOutgoingX(0, 3);
            ReloadOutgoingY(2, 3);
            EmitRangeTrim(3, 1);
            owner.MoveToX0(XRegisterTag, 4);
            EmitBranchCall(combine, at);
            EmitOwnedRecordHeap(3, 1);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(YRegisterTag, 0);
            owner.EmitFrameReturn(1);
            Mark(fallback);
            owner.EmitNonemptyList(3, empty);
            EmitOwnedRecordHeap(3, 4);
            Pair(3, fourthEnd);
            Mark(empty);
            owner.EmitNilTest(XRegisterTag, 3, failure);
            EmitOwnedRecordHeap(3, 2);
            Pair(1, thirdEnd);
            Mark(bad);
            owner.EmitLine(new(update.FailureSourceFile ?? location.File, update.FailureSourceLine));
            owner.Op(BadRecord, XRegisterTag, 1);

            return true;

            void Pair(int register, Term end)
            {
                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.Operand(XRegisterTag, register);
                owner.LiteralOperand(end);
                owner.instructions.WriteByte(Return);
            }
        }

        private bool TryEmitGuardedRecordRelay(FunctionDefinition function, int failure)
        {
            if (recursiveClosure is not null || !CanUseEntryTypeFacts() || function.Clauses is not [
                {
                    Guard: Expr.Call { Function: AutoImportNames.IsList, Arguments: [Expr.Variable field] } check,
                    Patterns: [Erlang.Pattern.Variable address, var outer, var nested], Body: Expr.Case
                    {
                        Value: Expr.Call { Arguments: [Expr.Variable second, Expr.Variable first, Expr.Variable argument] } prepare,
                        Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom accepted }],
                            Body: Expr.Call
                            {
                                Arguments: [Expr.Variable target, Expr.Variable x, Expr.Variable y,
                                        Expr.RecordUpdate { Value: Expr.Variable changed, Fields: [{ Value: var reset }] } update]
                            } step
                        },
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple
                            {
                                Items: [
                                    Erlang.Pattern.Literal { Value: Atom error }, Erlang.Pattern.Variable reason]
                            }],
                            Body: Expr.Tuple
                            {
                                Items: [Expr.Literal prefix, Expr.Tuple
                                {
                                    Items: [Expr.Literal code, Expr.Variable detail]
                                }]
                            }
                        }]
                    } decision
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable fallback, var original, Erlang.Pattern.Variable value],
                    Body: Expr.Call { Arguments: [Expr.Variable to, Expr.Variable a, Expr.Variable b, Expr.Variable pass] } next
                }]
                || !owner.ResolvesErlangBif(check) || argument.Name != field.Name
                || ReadEventRecord(outer) is not { Alias: null } session || ReadEventRecord(original) is not { Alias: null } again
                || !session.Tag.Equals(again.Tag) || session.Count != again.Count
                || !session.Fields.TryGetValue(first.Name, out int left) || !session.Fields.TryGetValue(second.Name, out int right)
                || left >= right || !again.Fields.TryGetValue(a.Name, out int leftAgain) || !again.Fields.TryGetValue(b.Name, out int rightAgain)
                || left != leftAgain || right != rightAgain || ReadEventRecord(nested) is not { Alias: { } bound } record
                || !record.Fields.TryGetValue(field.Name, out int index) || !DistinctBindings(address, bound, reason)
                || !DistinctBindings(fallback, value) || again.Fields.ContainsKey(fallback.Name) || again.Fields.ContainsKey(value.Name)
                || new[] { address, bound, reason }.Any(variable => session.Fields.ContainsKey(variable.Name) || record.Fields.ContainsKey(variable.Name))
                || session.Fields.Keys.Any(record.Fields.ContainsKey) || changed.Name != bound.Name || update.Name != record.Tag.Name
                || update.Arity != record.Count || update.Arity >= RecordUpdateArityLimit || !TryFoldSourceConstant(reset, out var literal)
                || detail.Name != reason.Name || target.Name != address.Name || x.Name != first.Name || y.Name != second.Name
                || to.Name != fallback.Name || pass.Name != value.Name || !TryResolveOrdinaryCallTarget(next, out _)
                || !TryResolveOrdinaryCallTarget(prepare, out _) || !TryResolveOrdinaryCallTarget(step, out _))
            {
                return false;
            }
            int scalar = Label();
            int direct = Label();
            int bad = Label();
            owner.EmitRecordTest(
                failure,
                XRegisterTag,
                1,
                session.Tag,
                session.Count
            );
            owner.EmitTuplePart(1, left, 3);
            owner.EmitTuplePart(1, right, 1);
            owner.EmitRecordTest(
                direct,
                XRegisterTag,
                2,
                record.Tag,
                record.Count
            );
            owner.EmitTuplePart(2, index, 4);
            owner.Op(IsList, LabelTag, direct);
            owner.Operand(XRegisterTag, 4);
            EmitFrameAllocation(5, 4);
            SaveOutgoingX(3, 0);
            SaveOutgoingX(1, 1);
            SaveOutgoingX(2, 2);
            SaveOutgoingX(0, 3);
            owner.MoveRegister(
                XRegisterTag,
                4,
                XRegisterTag,
                2
            );
            owner.MoveToX0(XRegisterTag, 1);
            owner.MoveRegister(
                XRegisterTag,
                3,
                XRegisterTag,
                1
            );
            var at = EmitBranchCall(prepare, location);
            owner.Op(IsTuple, LabelTag, scalar);
            owner.Operand(XRegisterTag, 0);
            owner.Op(IsTaggedTuple, LabelTag, bad);
            owner.EmitTypedRegister(0, TupleTypeBits);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.LiteralOperand(error);
            EmitOwnedRecordHeap(6, 1);
            owner.EmitTuplePart(0, 1, 0);
            Wrap(code.Value);
            Wrap(prefix.Value);
            owner.EmitFrameReturn(4);
            Mark(scalar);
            owner.EmitAtomTest(0, accepted.Name, bad);
            EmitOwnedRecordHeap(record.Count + 1, 0);
            EmitOwnedRecordUpdate(
                record.Count,
                YRegisterTag,
                2,
                3,
                [(update.Fields[0].Index, XRegisterTag, 0, literal)]
            );
            ReloadOutgoingY(0, 1);
            ReloadOutgoingY(1, 2);
            ReloadOutgoingY(3, 0);
            EmitRetiredBranch(step, 4, at);
            Mark(direct);
            owner.Op(Swap, XRegisterTag, 2);
            owner.Operand(XRegisterTag, 3);
            owner.Op(Swap, XRegisterTag, 1);
            owner.Operand(XRegisterTag, 2);
            EmitPreparedTail(next, location);
            Mark(bad);
            EmitCaseEnd(at.Line == decision.SourceLine ? null : CaseSourceLocation(decision));

            return true;

            void Wrap(Term tag)
            {
                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.LiteralOperand(tag);
                owner.Operand(XRegisterTag, 0);
            }
        }
    }
}
