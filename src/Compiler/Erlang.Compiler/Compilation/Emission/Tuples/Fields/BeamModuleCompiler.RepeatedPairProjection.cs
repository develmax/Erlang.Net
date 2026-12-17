using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // Every normal exit below returns the same tagged pair. This
        // follows from the explicit result constructors, the identity
        // pattern and the non-returning rejection. It says nothing about
        // the producer, whose complete case dispatch remains necessary.
        private bool TryEmitRepeatedPairProjection(FunctionDefinition function, int failure)
        {
            if (function.Arity != 1 || !CanEmitCursorOwner(function) || function.Clauses is not [
                {
                    Guard: null, Patterns: [var accepted],
                    Body: Expr.Case
                    {
                        Value: Expr.Call { Arguments: [Expr.Variable operand, ..] } read,
                        Clauses: [var same,
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple
                            {
                                Items: [Erlang.Pattern.Literal { Value: Atom end }, Erlang.Pattern.Variable value]
                            }],
                            Body: Expr.Tuple { Items: [Expr.Literal { Value: Atom endTag }, Expr.Variable returned] }
                        },
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple
                            {
                                Items: [Erlang.Pattern.Literal { Value: Atom next }, Erlang.Pattern.Variable prefix]
                            }],
                            Body: Expr.Sequence
                            {
                                Items: [
                                        Expr.Match
                                {
                                    Pattern: Erlang.Pattern.Tuple
                                    {
                                        Items: [Erlang.Pattern.Literal { Value: Atom checkedTag }, Erlang.Pattern.Variable suffix]
                                    },
                                    Value: Expr.Call recur
                                },
                                        Expr.Tuple
                                {
                                    Items: [Expr.Literal { Value: Atom moreTag }, Expr.Call
                                    {
                                        Arguments: [Expr.List { Tail: null, Items: var parts }]
                                    } combine]
                                }]
                            }
                        }]
                    } choice
                },
                {
                    Guard: null, Patterns: [var rejected],
                    Body: Expr.Call
                    {
                        Function: AutoImportNames.Error or AutoImportNames.Exit or AutoImportNames.Throw,
                        Arguments: [var reason]
                    } raise
                }]
                || ReadEventRecord(accepted) is not { Alias: { } state, Count: 2 } active
                || ReadEventRecord(rejected) is not { Alias: { } bad, Count: 2, Fields.Count: 0 } inactive
                || active.Tag.Equals(inactive.Tag) || !active.Fields.ContainsKey(operand.Name)
                || !owner.ResolvesErlangBif(raise) || !IsOpaqueLocalEdge(recur) || recur.Function != function.Name
                || !MatchesVariables(recur.Arguments, state) || !MatchesVariables(parts, prefix, suffix)
                || !BindColumnCall(ref combine) || !IsOpaqueLocalEdge(read)
                || ReadEntryCall(read, [operand.Name]) is not { } query || query.Moves.Count != 0)
            {
                return false;
            }

            var bound = active.Fields.Keys.Append(state.Name).ToHashSet(StringComparer.Ordinal);
            if (ReadUnchangedPair(same, bound) is not { } identity
                || !identity.Equals(endTag) || !identity.Equals(moreTag) || !identity.Equals(checkedTag)
                || identity.Equals(end) || identity.Equals(next) || end.Equals(next)
                || !DistinctBindings(value) || value.Name != returned.Name || !DistinctBindings(prefix, suffix)
                || bound.Contains(value.Name) || bound.Contains(prefix.Name) || bound.Contains(suffix.Name))
            {
                return false;
            }

            var tags = new List<Atom>();
            while (reason is Expr.Tuple { Items: [Expr.Literal { Value: Atom tag }, var payload] })
            {
                tags.Add(tag);
                reason = payload;
            }

            if (tags.Count == 0 || reason is not Expr.Variable original || original.Name != bad.Name)
            {
                return false;
            }

            int run = Label();
            int reject = Label();
            int repeat = Label();
            int wrap = Label();
            int pass = Label();
            int invalid = Label();
            owner.EmitTupleCheck(0, 2, failure);
            owner.EmitTuplePart(0, 0, 1);
            var branches = new[] { (Tag: active.Tag, Entry: run), (Tag: inactive.Tag, Entry: reject) }
                .OrderBy(item => item.Tag, AtomDispatchOrder).ToArray();
            EmitAtomMatrixSelection(1, failure, branches);
            foreach (var branch in branches.Reverse())
            {
                Mark(branch.Entry);
                if (branch.Entry == reject)
                {
                    EmitOwnedRecordHeap(3 * tags.Count, 1);
                    foreach (var wrapper in tags.AsEnumerable().Reverse())
                    {
                        EmitResultWrapper(wrapper, XRegisterTag, 0);
                    }

                    EmitPreparedTail(raise with
                    {
                        Module = ErlangModuleNames.Module
                    }, location);
                    continue;
                }

                EmitBranchFrame(1, 1);
                owner.EmitTuplePart(0, 1, 0);
                EmitEntryCall(query);
                owner.EmitTupleCheck(0, 2, invalid);
                owner.EmitTuplePart(0, 0, 1);
                EmitSavedTupleField(
                    XRegisterTag,
                    0,
                    1,
                    0
                );
                var alternatives = new[] { (Tag: identity, Entry: pass), (Tag: end, Entry: wrap), (Tag: next, Entry: repeat) }
                    .OrderBy(item => item.Tag, AtomDispatchOrder).ToArray();
                EmitAtomMatrixSelection(1, invalid, alternatives);
                foreach (var alternative in alternatives.Reverse())
                {
                    Mark(alternative.Entry);
                    if (alternative.Entry == repeat)
                    {
                        ReloadOutgoingY(1, 0);
                        EmitRetainedCursorPayload(2);
                        var at = EmitBranchCall(recur, CallLocation(read, location));
                        EmitOwnedRecordHeap(2 * ConsHeapWords, 1);
                        owner.EmitTuplePart(0, 1, 0);
                        EmitFormatCons(
                            XRegisterTag,
                            0,
                            null,
                            0,
                            0
                        );
                        EmitFormatCons(
                            YRegisterTag,
                            0,
                            XRegisterTag,
                            0,
                            0
                        );
                        EmitRangeTrim(1, 0);
                        EmitBranchCall(combine, at);
                        EmitOwnedRecordHeap(3, 1);
                        EmitResultWrapper(moreTag, XRegisterTag, 0);
                        owner.EmitFrameReturn(0);
                        continue;
                    }

                    if (alternative.Entry == wrap)
                    {
                        EmitOwnedRecordHeap(3, 0);
                        EmitResultWrapper(endTag, YRegisterTag, 0);
                    }

                    owner.EmitFrameReturn(2);
                }
            }

            EmitBinaryCaseFailure(choice, invalid, 0);

            return true;
        }

        private void EmitRetainedCursorPayload(int frame)
        {
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                frame - 1
            );
            EmitRangeTrim(frame - 1, 1);
        }
    }
}
