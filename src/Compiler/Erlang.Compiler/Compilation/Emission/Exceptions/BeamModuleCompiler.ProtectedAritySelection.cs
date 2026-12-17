using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // Two selector results meet before the lookup. The short exit
        // needs no frame. A handler for the probe must be gone before
        // the selected callback installs its own catch.
        private bool TryEmitProtectedAritySelection(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                { Guard: null, Patterns: [var skipA, Erlang.Pattern.Literal { Value: Atom absent }, var skipB], Body: var early },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input, Erlang.Pattern.Variable reason, var container],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable key, Erlang.Pattern.Variable payload] },
                            Value: Expr.Case
                            {
                                Value: Expr.Variable tested,
                                Clauses: [
                                {
                                    Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom marker }, Erlang.Pattern.Variable detail] }],
                                    Body: Expr.Tuple { Items: [var yes, Expr.Variable extracted] }
                                },
                                { Guard: null, Patterns: [var other], Body: Expr.Tuple { Items: [var no, Expr.Variable original] } }]
                            }
                        },
                        Expr.Match { Pattern: Erlang.Pattern.Variable target, Value: Expr.Call lookup },
                        Expr.Try
                        {
                            After: null, Body: Expr.Call { Arguments: [Expr.Variable selected, var option] } probe,
                            Clauses: [_, _, .., { Guard: null, Patterns: [var ignore], Body: var fallback }] branches,
                            Catches: [{ Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [var cls, var error, var trace] }], Body: var recovery }]
                        }
                    ]
                    }
                }]
                || !IsWildcard(skipA) || !IsWildcard(skipB) || !IsWildcard(other)
                || !IsWildcard(ignore) || !IsWildcard(cls) || !IsWildcard(error) || !IsWildcard(trace)
                || tested.Name != reason.Name || original.Name != reason.Name || extracted.Name != detail.Name
                || selected.Name != target.Name || !BindColumnCall(ref lookup)
                || probe is not { Module: ErlangModuleNames.Module, Function: ErlangFunctionInfoNames.Info, DynamicRemote: false }
                    && !BindColumnCall(ref probe)
                || !TryFoldSourceConstant(early, out var immediate) || !TryFoldSourceConstant(yes, out var positive)
                || !TryFoldSourceConstant(no, out var negative) || !TryFoldSourceConstant(option, out var request)
                || !TryFoldSourceConstant(fallback, out var normal) || !TryFoldSourceConstant(recovery, out var failed)
                || !ReadSingletonRecordPattern(
                    container,
                    out var outer,
                    out int width,
                    out int column,
                    out var child
                )
                || child is not Erlang.Pattern.Tuple nested || !HasTupleTag(nested, out var tag))
            {
                return false;
            }

            var fields = nested.Items.Select((item, index) => (item, index)).Skip(1).Where(p => !IsWildcard(p.item)).ToArray();
            if (fields.Length != 2 || fields.FirstOrDefault(p => p.item is Erlang.Pattern.Variable).item is not Erlang.Pattern.Variable context
                || fields.FirstOrDefault(p => p.item is Erlang.Pattern.Tuple).item is not Erlang.Pattern.Tuple pair
                || pair.Items.Where(p => !IsWildcard(p)).ToArray() is not [Erlang.Pattern.Variable value]
                || !DistinctBindings(
                    input,
                    reason,
                    context,
                    value,
                    key,
                    payload,
                    target,
                    detail
                )
                || lookup.Arguments is not [var prefix, Expr.Variable selector, Expr.Variable record, ..]
                || selector.Name != key.Name || record.Name != context.Name || lookup.Arguments.Count >= FirstReservedXRegister
                || !TryFoldSourceConstant(prefix, out var first))
            {
                return false;
            }

            var constants = new List<(int Index, Term Value)> { (0, first) };
            for (int i = 3; i < lookup.Arguments.Count; i++)
            {
                if (!TryFoldSourceConstant(lookup.Arguments[i], out var constant))
                {
                    return false;
                }
                constants.Add((i, constant));
            }

            var calls = new List<(Integer Key, Expr.Apply Invoke, bool UsesField)>();
            Atom? resultTag = null;
            foreach (var branch in branches.SkipLast(1))
            {
                if (branch is not
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom kind }, Erlang.Pattern.Literal { Value: Integer arity }] }],
                        Body: Expr.Catch { Operand: Expr.Apply { Function: Expr.Variable fun } invoke }
                    }
                    || resultTag is not null && !resultTag.Equals(kind) || fun.Name != target.Name
                    || calls.Any(c => c.Key.Equals(arity)) || arity.Value != invoke.Arguments.Count
                    || !MatchesVariables(invoke.Arguments, input, payload) && !MatchesVariables(
                        invoke.Arguments,
                        input,
                        value,
                        payload
                    ))
                {
                    return false;
                }

                resultTag = kind;
                calls.Add((arity, invoke, invoke.Arguments.Count == 3));
            }

            const int resumeSlot = 4;
            int read = Label();
            int alternate = Label();
            int merge = Label();
            int resume = Label();
            int reject = Label();
            var paths = calls.AsEnumerable().Reverse().Select(c => (Call: c, Entry: Label(), End: Label())).ToArray();
            owner.EmitAtomTest(1, absent.Name, read);
            owner.EmitConstant(immediate, 0);
            owner.instructions.WriteByte(Return);
            Mark(read);
            if (!HasCheckedRecordEdge(
                function,
                2,
                outer.Name,
                width
            ))
            {
                owner.EmitRecordTest(
                    failure,
                    XRegisterTag,
                    2,
                    outer,
                    width
                );
            }

            owner.EmitTuplePart(2, column, 3);
            owner.EmitRecordTest(
                failure,
                XRegisterTag,
                3,
                tag,
                nested.Items.Count
            );
            owner.EmitTuplePart(3, Array.IndexOf(nested.Items.ToArray(), pair), 4);
            owner.EmitTupleCheck(4, pair.Items.Count, failure);
            EmitFrameAllocation(5, 5);
            owner.EmitSlotKills([0, 1, 4]);
            SaveOutgoingX(4, 2);
            SaveOutgoingX(0, 3);
            owner.EmitRecordTest(
                alternate,
                XRegisterTag,
                1,
                marker,
                2
            );
            owner.EmitTuplePart(1, 1, 0);
            SaveOutgoingX(0, 1);
            owner.EmitConstant(positive, 1);
            JumpTo(merge);
            Mark(alternate);
            SaveOutgoingX(1, 1);
            owner.EmitConstant(negative, 1);
            Mark(merge);
            owner.EmitTuplePart(3, Array.IndexOf(nested.Items.ToArray(), context), 2);
            var at = EmitSingleProjectionCall(new(lookup, 2, constants.ToArray()));
            SaveOutgoingX(0, 0);
            owner.Op(TryEnter, YRegisterTag, resumeSlot);
            owner.Operand(LabelTag, resume);
            owner.EmitConstant(request, 1);
            at = EmitBranchCall(probe, at);
            owner.Op(TryEnd, YRegisterTag, resumeSlot);
            owner.EmitRecordTest(
                reject,
                XRegisterTag,
                0,
                resultTag!,
                2
            );
            owner.EmitTuplePart(0, 1, 0);
            EmitLiteralBranches(0, reject, paths.Select(path => ((Term)path.Call.Key, path.Entry)).ToArray());
            foreach (var path in paths)
            {
                var invoke = path.Call.Invoke;
                Mark(path.Entry);
                if (path.Call.UsesField)
                {
                    owner.EmitTuplePart(
                        2,
                        Array.IndexOf(pair.Items.ToArray(), value),
                        1,
                        YRegisterTag
                    );
                }
                owner.Op(CatchEnter, YRegisterTag, resumeSlot);
                owner.Operand(LabelTag, path.End);
                ReloadOutgoingY(0, invoke.Arguments.Count);
                ReloadOutgoingY(1, invoke.Arguments.Count - 1);
                ReloadOutgoingY(3, 0);
                EmitFrameInitialization(0, resumeSlot);
                var source = at;
                owner.EmitArithmeticLine(invoke.SourceLine, ref source);
                owner.Op(CallFun, BeamWire.UnsignedTag, invoke.Arguments.Count);
                Mark(path.End);
                owner.Op(CatchEnd, YRegisterTag, resumeSlot);
                owner.EmitFrameReturn(5);
            }

            Mark(reject);
            owner.EmitConstant(normal, 0);
            owner.EmitFrameReturn(5);
            Mark(resume);
            owner.Op(TryCase, YRegisterTag, resumeSlot);
            owner.EmitConstant(failed, 0);
            owner.EmitFrameReturn(5);

            return true;
        }
    }
}
