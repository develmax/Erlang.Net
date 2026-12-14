using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record PairResource(
            Expr.Call Resolve,
            Term Identifier,
            Expr.Call Load,
            Atom Tag,
            Erlang.Pattern.Variable Value,
            Expr Success,
            Atom Error
        );

        private PairResource? ReadPairResource(
            Expr statement,
            Expr choice,
            Erlang.Pattern.Variable source,
            Erlang.Pattern.Variable root,
            HashSet<string> names
        )
        {
            if (statement is not Expr.Match
                {
                    Pattern: Erlang.Pattern.Variable name, Value: Expr.Call
                    {
                        Arguments: [var id, Expr.Variable x, Expr.Variable y]
                    } resolve
                }
                || choice is not Expr.Case
                {
                    Value: Expr.Call load, Clauses: [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Tuple
                        {
                            Items: [Erlang.Pattern.Literal { Value: Atom tag },
                            Erlang.Pattern.Variable payload]
                        }], Body: var success
                    },
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Variable failure], Body: Expr.Tuple
                        {
                            Items: [
                            Expr.Literal { Value: Atom error }, Expr.Variable message]
                        }
                    }]
                }
                || source.Name != x.Name || root.Name != y.Name || !TryFoldSourceConstant(id, out var identifier)
                || !MatchesVariables(load.Arguments, name) || !TryResolveOrdinaryCallTarget(resolve, out _)
                || !TryResolveOrdinaryCallTarget(load, out _) || !HasFixedTupleCallResult(load, 2)
                || !BindOnce(
                    names,
                    name,
                    payload,
                    failure
                ) || message.Name != failure.Name)
                return null;

            return new(
                resolve,
                identifier,
                load,
                tag,
                payload,
                success,
                error
            );
        }

        private sealed record PairResourceEdit(
            Expr.Call Store,
            Expr.Call Change,
            Term Field,
            Term Index,
            Atom Label,
            Erlang.Pattern.Variable Updated
        );

        private PairResourceEdit? ReadPairResourceEdit(
            Expr acquire,
            Expr replace,
            HashSet<string> names,
            Erlang.Pattern.Variable source,
            Erlang.Pattern.Variable a,
            Erlang.Pattern.Variable b,
            Erlang.Pattern.Variable payload
        )
        {
            if (acquire is not Expr.Match
                {
                    Pattern: Erlang.Pattern.Tuple
                    {
                        Items: [Erlang.Pattern.Literal { Value: Atom success },
                    Erlang.Pattern.Variable value]
                    }, Value: Expr.Call store
                }
                || replace is not Expr.Match
                {
                    Pattern: Erlang.Pattern.Variable changed, Value: Expr.Call
                    {
                        Arguments: [var field, var index, Expr.Variable original, Expr.Tuple
                        {
                            Items: [
                        Expr.Literal { Value: Atom label }, Expr.Variable arg]
                        }]
                    } edit
                }
                || !BindOnce(names, value, changed) || !MatchesVariables(
                    store.Arguments,
                    a,
                    b,
                    payload
                ) || original.Name != source.Name
                || value.Name != arg.Name || !TryResolveOrdinaryCallTarget(store, out _) || !HasClosedSettingResults(
                    store,
                    success,
                    success,
                    true
                )
                || !TryResolveOrdinaryCallTarget(edit, out _) || !TryFoldSourceConstant(field, out var key)
                || !TryFoldSourceConstant(index, out var position))
                return null;

            return new(
                store,
                edit,
                key,
                position,
                label,
                changed
            );
        }

        private bool TryEmitPairedResourceEdits(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || owner.IsDeclaredNative((function.Name, function.Arity)) || function.Clauses is not [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Variable unused, Erlang.Pattern.Variable source, Erlang.Pattern.Variable root],
                        Body: Expr.Sequence { Items: [var first, var second, var outer] }
                    }])
                return false;

            var names = new HashSet<string>(StringComparer.Ordinal) { unused.Name };
            if (!BindOnce(names, source, root) || ReadPairResource(
                first,
                outer,
                source,
                root,
                names
            ) is not { } left
                || ReadPairResource(
                    second,
                    left.Success,
                    source,
                    root,
                    names
                ) is not { } right
                || right.Success is not Expr.Sequence
                {
                    Items: [var one, var two, var save1, var save2, var write1, var write2,
                    Expr.Tuple { Items: [Expr.Literal { Value: Atom done }, Expr.Variable returned] }]
                }
                || ReadNamedGather([one, two], 1, arg => arg is Expr.Variable input && source.Name == input.Name) is not
                    [{ Default: null } a, { Default: null } b]
                || !BindOnce(names, a.Output, b.Output)
                || ReadPairResourceEdit(
                    save1,
                    write1,
                    names,
                    source,
                    a.Output,
                    b.Output,
                    left.Value
                ) is not { } primary
                || ReadPairResourceEdit(
                    save2,
                    write2,
                    names,
                    primary.Updated,
                    a.Output,
                    b.Output,
                    right.Value
                ) is not { } secondary
                || returned.Name != secondary.Updated.Name)
                return false;

            int secondFailed = Label();
            int firstFailed = Label();
            EmitFrameAllocation(3, 4);
            EmitFrameInitialization(0, 2);
            SaveOutgoingX(2, 2);
            SaveOutgoingX(1, 3);
            owner.EmitConstant(left.Identifier, 0);
            var at = EmitBranchCall(left.Resolve, location);
            ReloadOutgoingY(2, 2);
            ReloadOutgoingY(3, 1);
            SaveOutgoingX(0, 2);
            owner.EmitConstant(right.Identifier, 0);
            at = EmitBranchCall(right.Resolve, at);
            owner.Op(Swap, YRegisterTag, 2);
            owner.Operand(XRegisterTag, 0);
            at = EmitBranchCall(left.Load, at);
            SaveOutgoingX(0, 1);
            EmitDetailRecordTest(
                0,
                2,
                left.Tag,
                firstFailed,
                TupleTypeBits
            );
            ReloadOutgoingY(2, 0);
            ClearDetailSlots(2);
            at = EmitBranchCall(right.Load, at);
            SaveOutgoingX(0, 2);
            EmitDetailRecordTest(
                0,
                2,
                right.Tag,
                secondFailed,
                TupleTypeBits
            );
            ReloadOutgoingY(3, 1);
            owner.EmitConstant(a.Key, 0);
            at = EmitBranchCall(a.Call, at);
            SaveOutgoingX(0, 0);
            ReloadOutgoingY(3, 1);
            owner.EmitConstant(b.Key, 0);
            at = EmitBranchCall(b.Call, at);
            owner.EmitTuplePart(
                1,
                1,
                2,
                YRegisterTag
            );
            SaveOutgoingX(0, 1);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            ReloadOutgoingY(0, 0);
            at = EmitBranchCall(primary.Store, at);
            owner.EmitTuplePart(
                2,
                1,
                2,
                YRegisterTag
            );
            ReloadOutgoingY(0, 3);
            SaveOutgoingX(0, 2);
            ReloadOutgoingY(1, 1);
            EmitRangeTrim(2, 2);
            owner.MoveToX0(XRegisterTag, 3);
            at = EmitBranchCall(secondary.Store, at);
            Edit(primary, true);
            Edit(secondary, false);
            EmitOwnedRecordHeap(3, 1);
            owner.EmitTagMatchTuple(0, (AtomTag, owner.Intern(done.Name)), (XRegisterTag, 0));
            owner.EmitFrameReturn(0);
            Fail(secondFailed, right.Error, 2);
            Fail(firstFailed, left.Error, 1);

            return true;

            void Edit(PairResourceEdit edit, bool retain)
            {
                EmitOwnedRecordHeap(3, 1);
                owner.EmitTuplePart(
                    0,
                    1,
                    1,
                    YRegisterTag
                );
                owner.EmitTagMatchTuple(3, (AtomTag, owner.Intern(edit.Label.Name)), (XRegisterTag, 1));
                if (retain)
                {
                    ReloadOutgoingY(1, 2);
                    SaveOutgoingX(0, 1);
                }

                owner.EmitConstant(edit.Index, 1);
                if (!retain)
                    owner.MoveRegister(
                        XRegisterTag,
                        0,
                        XRegisterTag,
                        2
                    );

                EmitRangeTrim(1, retain ? 1 : 0);
                owner.EmitConstant(edit.Field, 0);
                at = EmitBranchCall(edit.Change, at);
            }

            void Fail(int label, Atom tag, int slot)
            {
                Mark(label);
                EmitOwnedRecordHeap(3, 0);
                owner.EmitTagMatchTuple(0, (AtomTag, owner.Intern(tag.Name)), (YRegisterTag, slot));
                owner.EmitFrameReturn(4);
            }
        }
    }
}
