using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitJoinedMapFold(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || function.IsInlineFailure || owner.receiveScratchRegisters is not null
                || recursiveClosure is not { GuardFailure: null, SelfName: null, CaptureCount: 1, LexicalOwner: { } parent }
                || ReadCallbackPipeline(parent) is not { } flow || flow.Fold.Clauses is not [var source]
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Variable row, Erlang.Pattern.Variable acc, Erlang.Pattern.Variable config],
                        Body: Expr.Case
                        {
                            Value: Expr.Call
                            {
                                DynamicRemote: false, Module: null, Arguments: [
                            Expr.Variable argument, Expr.RecordAccess { Value: Expr.Variable x } left,
                            Expr.RecordAccess { Value: Expr.Variable y } right]
                            } predicate
                        } decision
                    }] || !ReferenceEquals(source.Body, decision) || config.Name != flow.Capture.Name || argument.Name != row.Name
                || x.Name != config.Name || y.Name != config.Name || left.Name != right.Name || left.Arity != right.Arity
                || left.Index >= right.Index || !HasOnlyLocalCalls(
                    parent,
                    2,
                    (_, call) =>
                    ReadFoldTuple(call.Arguments[1]) is { Items: [Expr.Literal { Value: Atom tag }, ..] } tuple
                    && tuple.Items.Count == left.Arity && tag.Name == left.Name
                )
                || !localFunctions.TryGetValue((predicate.Function, 3), out var test) || owner.IsDeclaredNative((test.Name, 3))
                || ReadIndexedRecordPredicate(test) is not { } result
                || result.Value.Name is not (ErlangBooleanAtoms.True or ErlangBooleanAtoms.False)
                || result.Call.Function != ListModuleNames.Member || !TryResolveOrdinaryCallTarget(result.Call, out var module)
                || module != ListModuleNames.Module || !ReadBooleanBranches(decision, out var yes, out var no)
                || no is not Expr.Tuple unchanged || !MatchesVariables(unchanged.Items, row, acc)
                || yes is not Expr.Sequence
                {
                    Items: [
                    Expr.Match
                    {
                        Pattern: Erlang.Pattern.Tuple { Items: [var ignored, Erlang.Pattern.Variable child] },
                        Value: Expr.RecordAccess { Value: Expr.Variable first } pair
                    } match,
                    Expr.Match { Pattern: Erlang.Pattern.Variable state, Value: var constructed },
                    Expr.Tuple
                    {
                        Items: [Expr.RecordUpdate
                        {
                            Value: Expr.Variable original, Fields: [{ Index: var changed, Value: var replacement }]
                        } update, Expr.List { Items: [Expr.Variable pushed], Tail: Expr.Variable tail }]
                    }]
                }
                || !IsWildcard(ignored) || !DistinctBindings(
                    row,
                    acc,
                    config,
                    child,
                    state
                )
                || row.Name != first.Name || row.Name != original.Name || acc.Name != tail.Name || state.Name != pushed.Name
                || update.Name != pair.Name || update.Arity != pair.Arity || !TryFoldSourceConstant(replacement, out var flag)
                || ReadFoldTuple(constructed) is not
                {
                    Items: [Expr.Literal { Value: Atom key },
                    Expr.RecordAccess a, Expr.RecordAccess b, Expr.RecordAccess c, Expr.RecordAccess d, Expr.RecordAccess e]
                }
                || !SameSource(pair, a, row) || !SameSource(pair, b, row) || !SameSource(pair, e, row)
                || !SameSource(c, c, child) || !SameSource(c, d, child) || c.Index >= d.Index
                || a.Index >= b.Index || b.Index >= pair.Index || pair.Index >= e.Index)
                return false;

            int pass = Label();
            int invalid = Label();
            int mismatch = Label();
            int bad = Label();
            EmitFrameAllocation(3, 2);
            SaveOutgoingX(0, 0);
            SaveOutgoingX(1, 1);
            owner.EmitTuplePart(2, left.Index, 1);
            owner.EmitTuplePart(2, right.Index, 2);
            EmitBranchCall(predicate, location);
            owner.EmitAtomTest(0, ErlangBooleanAtoms.True, pass);
            owner.EmitRecordTest(
                bad,
                YRegisterTag,
                0,
                Term.A(pair.Name),
                pair.Arity
            );
            owner.EmitTuplePart(
                0,
                pair.Index,
                0,
                YRegisterTag
            );
            EmitTupleArityGuard(0, 2, mismatch);
            owner.EmitTuplePart(0, 1, 0);
            EmitDetailRecordTest(
                0,
                c.Arity,
                Term.A(c.Name),
                invalid
            );
            EmitOwnedRecordHeap(7 + update.Arity + 1 + ConsHeapWords + 3, 1);
            owner.EmitTuplePart(
                0,
                e.Index,
                1,
                YRegisterTag
            );
            owner.EmitTuplePart(0, c.Index, 2);
            owner.EmitTuplePart(0, d.Index, 0);
            owner.EmitTuplePart(
                0,
                a.Index,
                3,
                YRegisterTag
            );
            owner.EmitTuplePart(
                0,
                b.Index,
                4,
                YRegisterTag
            );
            owner.EmitTagMatchTuple(
                0,
                (AtomTag, owner.Intern(key.Name)),
                (XRegisterTag, 3),
                (XRegisterTag, 4),
                (XRegisterTag, 2),
                (XRegisterTag, 0),
                (XRegisterTag, 1)
            );
            EmitOwnedRecordUpdate(
                update.Arity,
                YRegisterTag,
                0,
                1,
                [(changed, 0, 0, flag)]
            );
            EmitFormatCons(
                XRegisterTag,
                0,
                YRegisterTag,
                1,
                0
            );
            owner.EmitTagMatchTuple(0, (XRegisterTag, 1), (XRegisterTag, 0));
            owner.EmitFrameReturn(2);
            Mark(pass);
            EmitOwnedRecordHeap(3, 0);
            owner.EmitTagMatchTuple(0, (YRegisterTag, 0), (YRegisterTag, 1));
            owner.EmitFrameReturn(2);
            Mark(invalid);
            if (c.SourceLine > 0)
                owner.EmitLine(new BeamSourceLocation(c.PreprocessorFile ?? location.File, c.SourceLine));

            owner.Op(BadRecord, XRegisterTag, 0);
            Mark(mismatch);
            if (match.SourceLine > 0)
                owner.EmitLine(new BeamSourceLocation(match.PreprocessorFile ?? location.File, match.SourceLine));

            owner.Op(BadMatch, XRegisterTag, 0);
            Mark(bad);
            owner.Op(BadRecord, YRegisterTag, 0);

            return true;

            static bool SameSource(Expr.RecordAccess basis, Expr.RecordAccess read, Erlang.Pattern.Variable input) =>
                read.Name == basis.Name && read.Arity == basis.Arity && read.Value is Expr.Variable v && v.Name == input.Name;
        }
    }
}
