using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record MarkerRewrite(EventRecord Row, int Field, Expr.Call Call);

        private MarkerRewrite? ReadMarkerRewrite(Clause arm)
        {
            if (arm is not
                {
                    Guard: null, Patterns: [var pattern],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable fresh,
                            Value: Expr.Call { DynamicRemote: false, Module: null, Arguments: [Expr.Variable old] } call
                        },
                        Expr.RecordUpdate { Value: Expr.Variable source, Fields: [{ Index: var field, Value: Expr.Variable value }] } update]
                    }
                }
                || ReadEventRecord(pattern) is not { Alias: { } whole, Fields.Count: 1 } row
                || !row.Fields.TryGetValue(old.Name, out int index) || index != field || source.Name != whole.Name
                || update.Name != row.Tag.Name || update.Arity != row.Count || value.Name != fresh.Name
                || !DistinctBindings(whole, fresh, new Erlang.Pattern.Variable(old.Name))
                || !localFunctions.TryGetValue((call.Function, 1), out var transform) || owner.IsDeclaredNative((transform.Name, 1)))
                return null;

            bool hasNil = false;
            foreach (var clause in transform.Clauses)
            {
                Expr? tail = clause.Body;
                while (tail is Expr.List { Items.Count: > 0 } cons)
                    tail = cons.Tail;

                if (tail is null || TryFoldSourceConstant(tail, out var result) && result is Nil)
                    hasNil = true;
                else if (tail is not Expr.Call { Module: null, DynamicRemote: false, Arguments.Count: 1 } recur
                    || recur.Function != transform.Name)
                    return null;
            }

            return hasNil ? new(row, field, call) : null;
        }

        private bool TryEmitMarkerWalk(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not { SelfName: null, GuardFailure: null, CaptureCount: 0 }
                || !owner.UsesAutomaticCoreInlining || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || function.Clauses is not [_, _, ..,
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input],
                    Body: Expr.Sequence
                    {
                        Items: [
                            Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable bound, Value: Expr.Sequence
                            {
                                Items: [
                                    Expr.Match { Pattern: Erlang.Pattern.Variable temporary, Value: Expr.Call read },
                                    Expr.Case
                                {
                                    Value: Expr.Tuple { Items: [Expr.Variable tested] }, Clauses: [
                                    {
                                        Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [AliasPattern alias] }],
                                        Body: Expr.Variable same
                                    },
                                    {
                                        Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable list] }],
                                        Body: Expr.List
                                        {
                                            Items: [Expr.Literal { Value: Atom key }], Tail: Expr.Binary
                                            { Operator: ErlangOperators.SubtractList, Left: Expr.Variable source, Right: var removed } subtract
                                        }
                                    }]
                                }]
                            }
                        },
                            Expr.Call finish]
                    }
                }]
                || !TryReadPatternAlias(alias, out var whole, out var shape)
                || shape is not Erlang.Pattern.List { Items: [Erlang.Pattern.Literal { Value: Atom head }], Tail: Erlang.Pattern.Variable tail }
                || !IsWildcard(tail) || !key.Equals(head) || !DistinctBindings(
                    input,
                    bound,
                    temporary,
                    whole,
                    list
                )
                || same.Name != whole.Name || tested.Name != temporary.Name || source.Name != list.Name
                || !TryFoldSourceConstant(removed, out var removal) || !removal.Equals(Term.List(key))
                || !MatchesVariables(read.Arguments, input) || !TryResolveOrdinaryCallTarget(read, out _)
                || !MatchesVariables(finish.Arguments, input, bound) || !TryResolveOrdinaryCallTarget(finish, out _))
                return false;

            var rows = new SortedDictionary<int, MarkerRewrite>();
            foreach (var clause in function.Clauses.SkipLast(1))
            {
                if (ReadMarkerRewrite(clause) is not { } arm || !rows.TryAdd(arm.Row.Count, arm))
                    return false;
            }

            var ordered = rows.Reverse().Select(kv => (Width: kv.Key, Arm: kv.Value, Target: Label())).ToArray();
            int other = Label();
            int rewrite = Label();
            int join = Label();
            owner.EmitTupleArityDispatch(other, ordered.Reverse().Select(entry => (entry.Width, entry.Target)).ToArray());
            foreach (var (width, arm, label) in ordered)
            {
                Mark(label);
                owner.EmitTuplePart(0, 0, 1);
                owner.EmitAtomTest(1, arm.Row.Tag.Name, other);
                EmitFrameAllocation(1, 1);
                SaveOutgoingX(0, 0);
                owner.EmitTuplePart(0, arm.Field, 0);
                EmitBranchCall(arm.Call, location);
                EmitOwnedRecordHeap(width + 1, 1);
                EmitStackRecordUpdate(
                    width,
                    0,
                    true,
                    (arm.Field, XRegisterTag, 0, ProperListTypeBits)
                );
                owner.EmitFrameReturn(1);
            }

            Mark(other);
            EmitFrameAllocation(1, 2);
            EmitFrameInitialization(0, 1);
            SaveOutgoingX(0, 1);
            var at = EmitBranchCall(read, location);
            SaveOutgoingX(0, 0);
            owner.EmitNonemptyList(0, rewrite);
            owner.Op(GetHead, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            owner.EmitAtomTest(0, key.Name, rewrite);
            ReloadOutgoingY(0, 1);
            JumpTo(join);
            Mark(rewrite);
            owner.EmitConstant(removal, 1);
            ReloadOutgoingY(0, 0);
            EmitFrameInitialization(0, 1);
            owner.EmitArithmeticLine(subtract.SourceLine, ref at);
            Call(ErlangModuleNames.Module, subtract.Operator, 2);
            EmitOwnedRecordHeap(ConsHeapWords, 1);
            EmitFormatCons(
                AtomTag,
                owner.Intern(key.Name),
                XRegisterTag,
                0,
                1
            );
            Mark(join);
            ReloadOutgoingY(1, 0);
            EmitProtectedProjectionTail(finish, 2, at);

            return true;
        }
    }
}
