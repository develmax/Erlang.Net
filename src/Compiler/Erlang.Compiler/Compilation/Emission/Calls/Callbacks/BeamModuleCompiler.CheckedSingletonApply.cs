using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitCheckedSingletonApply(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || owner.IsDeclaredNative((function.Name, function.Arity)) || function.Arity >= FirstReservedXRegister
                || function.Clauses is not [
                {
                    Guard: null, Patterns: [_, .., Erlang.Pattern.Variable key,
                    Erlang.Pattern.Variable operation, Erlang.Pattern.Variable args, Erlang.Pattern.Variable input, Erlang.Pattern.Variable state],
                    Body: Expr.Case
                    {
                        Value: Expr.Call check, Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom accepted }], Body: Expr.Sequence
                            {
                                Items: [
                            Expr.Match { Pattern: Erlang.Pattern.Variable target, Value: Expr.Call { Arguments: [var seed, ..] } resolve },
                            Expr.Case
                                {
                                    Value: Expr.Call
                                    {
                                        Arguments: [Expr.Variable name, Expr.Tuple
                                        {
                                            Items: [
                                Expr.Literal { Value: Atom kind }, Expr.Tuple { Items: [Expr.Variable index, var placeholder] }]
                                        }]
                                    } lookup,
                                    Clauses: [
                                    {
                                        Guard: null, Patterns: [Erlang.Pattern.List
                                        {
                                            Tail: null, Items: [Erlang.Pattern.Tuple
                                            {
                                                Items: [
                                        Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Tuple
                                                {
                                                    Items: [
                                            Erlang.Pattern.Variable repeated, Erlang.Pattern.Variable body]
                                                }]
                                            }]
                                        }],
                                        Body: Expr.Sequence
                                        {
                                            Items: [
                                            Expr.Match { Pattern: Erlang.Pattern.Variable module, Value: Expr.Call choose },
                                            Expr.Match
                                            {
                                                Pattern: Erlang.Pattern.Variable data, Value: Expr.List
                                                {
                                                    Items: [
                                                Expr.Tuple { Items: [Expr.Literal { Value: Atom label }, Expr.Variable path] }], Tail: Expr.Variable tail
                                                }
                                            },
                                            Expr.Catch
                                            {
                                                Operand: Expr.Call
                                                {
                                                    Arguments: [Expr.Variable receiver, Expr.Variable functionName,
                                                Expr.List { Items: [Expr.Variable prepend], Tail: Expr.Variable rest }]
                                                } invoke
                                            }]
                                        }
                                    },
                                    { Guard: null, Patterns: [var any], Body: var missing }]
                                }]
                            }
                        },
                        { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom rejected }], Body: var denied }]
                    }
                } row]
                || !IndependentVariables(
                    row.Patterns,
                    target,
                    body,
                    module,
                    data
                ) || row.Patterns.Any(IsWildcard)
                || !DistinctBindings(
                    target,
                    body,
                    module,
                    data
                ) || !IsWildcard(any) || accepted.Equals(rejected)
                || !MatchesVariables(
                    check.Arguments,
                    input,
                    state,
                    key
                ) || !HasClosedSettingResults(
                    check,
                    accepted,
                    rejected,
                    false
                )
                || !MatchesVariables(resolve.Arguments.Skip(1).ToArray(), row.Patterns.SkipLast(5).Cast<Erlang.Pattern.Variable>().ToArray())
                || !TryFoldSourceConstant(seed, out var prefix) || !TryFoldSourceConstant(placeholder, out var value)
                || target.Name != name.Name || key.Name != index.Name || key.Name != repeated.Name || path.Name != key.Name
                || !MatchesVariables(choose.Arguments, body) || tail.Name != body.Name || module.Name != receiver.Name
                || functionName.Name != operation.Name || prepend.Name != data.Name || args.Name != rest.Name
                || !new[] { check, resolve, lookup, choose }.All(call => TryResolveOrdinaryCallTarget(call, out _))
                || !IsExpandedApply(invoke) || !TryFoldSourceConstant(missing, out var empty) || !TryFoldSourceConstant(denied, out var refuse))
                return false;

            // Both local return atoms have been accounted for. The
            // equality now represents an exhaustive two-way selection.
            owner.exhaustedAtomSelections.Add((owner.nextLabel - 1, check.Function, check.Arguments.Count));
            int frame = function.Arity - 2;
            int handler = frame - 1;
            int done = Label();
            int bad = Label();
            int refused = Label();
            EmitFrameAllocation(function.Arity, frame);
            for (int i = frame - 1; i >= 0; i--)
                SaveOutgoingX(i, frame - 1 - i);

            owner.EmitOrderedTailMoves([(0, frame), (1, frame + 1), (2, frame - 3)], []);
            var at = EmitBranchCall(check, location);
            owner.EmitAtomTest(0, accepted.Name, refused);
            var origins = Enumerable.Range(3, frame - 3).ToArray();
            foreach (int slot in origins)
                ReloadOutgoingY(slot, frame - slot);

            owner.EmitSlotKills(origins);
            owner.EmitConstant(prefix, 0);
            at = EmitBranchCall(resolve, at);
            EmitOwnedRecordHeap(6, 1);
            owner.EmitTupleHeader(XRegisterTag, 2, 1);
            owner.Operand(YRegisterTag, 2);
            owner.LiteralOperand(value);
            owner.EmitTagMatchTuple(1, (AtomTag, owner.Intern(kind.Name)), (XRegisterTag, 1));
            at = EmitBranchCall(lookup, at);
            owner.EmitNonemptyList(0, bad);
            owner.EmitListParts(
                0,
                XRegisterTag,
                1,
                XRegisterTag,
                0
            );
            EmitDetailRecordTest(
                1,
                2,
                tag,
                bad
            );
            owner.EmitTuplePart(1, 1, 1);
            EmitTupleArityGuard(1, 2, bad);
            EmitProjectionTest(IsNil, 0, bad);
            owner.EmitTuplePart(1, 0, 0);
            owner.Op(ExactEqualTest, LabelTag, bad);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(YRegisterTag, 2);
            SaveRequestField(1, 1, handler);
            ReloadOutgoingY(handler, 0);
            at = EmitBranchCall(choose, at);
            EmitOwnedRecordHeap(3 + ConsHeapWords, 1);
            owner.EmitTagMatchTuple(1, (AtomTag, owner.Intern(label.Name)), (YRegisterTag, 2));
            owner.Op(PutList, XRegisterTag, 1);
            owner.Operand(YRegisterTag, handler);
            owner.Operand(XRegisterTag, 1);
            owner.Op(CatchEnter, YRegisterTag, handler);
            owner.Operand(LabelTag, done);
            EmitOwnedRecordHeap(ConsHeapWords, 2);
            owner.Op(PutList, XRegisterTag, 1);
            owner.Operand(YRegisterTag, 0);
            owner.Operand(XRegisterTag, 2);
            ReloadOutgoingY(1, 1);
            ClearDetailSlots(0, 1, 2);
            owner.EmitCallLine(invoke, at);
            Call(ErlangModuleNames.Module, AutoImportNames.Apply, 3);
            Mark(done);
            owner.Op(CatchEnd, YRegisterTag, handler);
            owner.EmitFrameReturn(frame);
            Mark(bad);
            owner.EmitConstant(empty, 0);
            owner.EmitFrameReturn(frame);
            Mark(refused);
            owner.EmitConstant(refuse, 0);
            owner.EmitFrameReturn(frame);

            return true;
        }
    }
}
