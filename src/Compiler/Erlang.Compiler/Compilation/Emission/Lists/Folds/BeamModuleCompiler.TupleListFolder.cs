using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record TupleListDefault(FunctionDefinition Function, int Width, Term Replacement);

        private sealed record TupleListFolder(
            TupleListDefault Default,
            Atom FullTag,
            Expr.Call Convert,
            Expr.Call Collect,
            Expr.Call Recur,
            SortedDictionary<Atom, Action> Short,
            Expr.Call Skip,
            Expr.Call Retry,
            Term RetryValue,
            Term EmptyResult,
            Expr.Call Normalize,
            Expr.Call Finish
        );

        private bool TryEmitTupleListFolder(FunctionDefinition function, int failure)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null
                || function.IsInlineFailure || owner.IsDeclaredNative((function.Name, function.Arity)))
                return false;

            if (function.Arity == 3 && ReadTupleListFolder(function) is { } plan)
            {
                EmitTupleListFolder(plan, failure);

                return true;
            }

            if (function.Arity != 1 || ReadTupleListDefault(function) is not { } change
                || !localFunctions.Values.Any(candidate => candidate.Arity == 3
                    && ReadTupleListFolder(candidate)?.Default.Function.Name == function.Name))
                return false;

            int pass = Label();
            EmitProjectList(
                0,
                1,
                2,
                pass
            );
            owner.EmitTuplePart(1, 0, 3);
            EmitFoldNil(3, pass);
            EmitOwnedRecordHeap(change.Width + 3, 3);
            EmitReplacedTuple(
                change.Width,
                1,
                0,
                () => owner.LiteralOperand(change.Replacement)
            );
            EmitFormatCons(
                XRegisterTag,
                0,
                XRegisterTag,
                2,
                0
            );
            owner.instructions.WriteByte(BeamEmissionFormat.Return);
            Mark(pass);
            owner.instructions.WriteByte(BeamEmissionFormat.Return);

            return true;
        }

        private static bool ReadTupleListChange(
            Erlang.Pattern pattern,
            Expr result,
            out int width,
            out Expr replacement
        )
        {
            width = 0;
            replacement = null!;
            if (pattern is not Erlang.Pattern.Tuple { Items: [var first, ..] } before || !IsEmptyListPattern(first)
                || result is not Expr.Tuple after || before.Items.Count != after.Items.Count
                || before.Items.Count < 3 || before.Items.Count >= FirstReservedXRegister
                || before.Items.Skip(1).Any(p => p is not Erlang.Pattern.Variable))
                return false;

            var fields = before.Items.Skip(1).Cast<Erlang.Pattern.Variable>().ToArray();
            if (!DistinctBindings(fields) || !MatchesVariables(after.Items.Skip(1).ToArray(), fields))
                return false;

            width = before.Items.Count;
            replacement = after.Items[0];

            return true;
        }

        private static TupleListDefault? ReadTupleListDefault(FunctionDefinition function)
        {
            if (function.Clauses is not
                [
                {
                    Guard: null,
                    Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Tuple pattern], Tail: Erlang.Pattern.Variable tail }],
                    Body: Expr.List { Items: [var changed], Tail: Expr.Variable rest }
                },
                { Guard: null, Patterns: [Erlang.Pattern.Variable identity], Body: Expr.Variable returned }
                ]
                || IsWildcard(identity) || identity.Name != returned.Name || IsWildcard(tail) || tail.Name != rest.Name
                || !ReadTupleListChange(
                    pattern,
                    changed,
                    out int width,
                    out var replacement
                )
                || !IndependentVariables(pattern.Items.Skip(1), tail)
                || !TryFoldSourceConstant(replacement, out var value) || value is not (Nil or Cons))
                return null;

            return new(function, width, value);
        }

        private TupleListFolder? ReadTupleListFolder(FunctionDefinition function)
        {
            if (function.Arity != 3 || function.Clauses.Count < 8 || function.IsInlineFailure
                || owner.IsDeclaredNative((function.Name, function.Arity)) || function.Clauses.Any(row => row.Guard is not null)
                || function.Clauses[^1] is not
                {
                    Patterns: [var end, var clear, Erlang.Pattern.Variable collected],
                    Body: Expr.Call { Arguments: [Expr.Call { Module: null, DynamicRemote: false, Arguments.Count: 1 } normalize] } finish
                }
                || !IsEmptyListPattern(end) || !IsEmptyListPattern(clear) || IsWildcard(collected)
                || !MatchesVariables(normalize.Arguments, collected) || !TryResolveOrdinaryCallTarget(finish, out _)
                || !localFunctions.TryGetValue((normalize.Function, 1), out var transform)
                || owner.IsDeclaredNative((transform.Name, 1)) || transform.IsInlineFailure
                || ReadTupleListDefault(transform) is not { } change)
                return null;

            if (function.Clauses[^2] is not
                {
                    Patterns: [var exhausted, AliasPattern nonempty, Erlang.Pattern.Variable accumulated],
                    Body: Expr.Call { Arguments: [var fresh, Expr.Variable again, Expr.Variable kept] } retry
                }
                || !IsEmptyListPattern(exhausted)
                || !TryReadPatternAlias(nonempty, out var saved, out var shape)
                || shape is not Erlang.Pattern.List { Items: [var any], Tail: Erlang.Pattern.Variable more }
                || !IsWildcard(any) || !IsWildcard(more) || !DistinctBindings(saved, accumulated)
                || !Recursive(retry) || again.Name != saved.Name || kept.Name != accumulated.Name
                || !TryFoldSourceConstant(fresh, out var retryValue))
                return null;

            if (function.Clauses[^3] is not
                {
                    Patterns: [var last, AliasPattern one, Erlang.Pattern.List { Items: [Erlang.Pattern.Tuple origin], Tail: null }],
                    Body: Expr.List { Items: [var result], Tail: null }
                }
                || !IsEmptyListPattern(last) || !TryReadPatternAlias(one, out var singleton, out var single)
                || single is not Erlang.Pattern.List { Items: [var ignored], Tail: null } || !IsWildcard(ignored)
                || !ReadTupleListChange(
                    origin,
                    result,
                    out var width,
                    out var replacement
                ) || width != change.Width
                || !IndependentVariables(origin.Items.Skip(1), singleton) || IsWildcard(singleton)
                || replacement is not Expr.Variable injected || injected.Name != singleton.Name
                || !function.Clauses[^4].Patterns.All(IsEmptyListPattern)
                || !TryFoldSourceConstant(function.Clauses[^4].Body, out var emptyResult))
                return null;

            if (function.Clauses[^5] is not
                {
                    Patterns: [Erlang.Pattern.List { Items: [var discard], Tail: Erlang.Pattern.Variable next },
                        Erlang.Pattern.Variable pending, Erlang.Pattern.Variable output],
                    Body: Expr.Call skip
                }
                || !IsWildcard(discard) || !DistinctBindings(next, pending, output) || !Recursive(skip)
                || !MatchesVariables(
                    skip.Arguments,
                    next,
                    pending,
                    output
                ))
                return null;

            var small = new SortedDictionary<Atom, Action>(Comparer<Atom>.Create(CompareAtoms));
            var calls = new List<Expr.Call> { skip, retry };
            (Atom Tag, Expr.Call Convert, Expr.Call Collect, Expr.Call Loop)? full = null;
            foreach (var row in function.Clauses.SkipLast(5))
            {
                if (row is not
                    {
                        Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Tuple { Items: [var first, ..] } tuple], Tail: Erlang.Pattern.Variable tail },
                            Erlang.Pattern.Variable inputs, Erlang.Pattern.Variable outputs],
                        Body: Expr.Call { Arguments: [var cursor, var items, var records] } recur
                    }
                    || !Recursive(recur) || !DistinctBindings(tail, inputs, outputs)
                    || !IndependentVariables(
                        tuple.Items.Skip(1),
                        tail,
                        inputs,
                        outputs
                    ))
                    return null;

                var fields = tuple.Items.Skip(1).Cast<Erlang.Pattern.Variable>().ToArray();
                if (fields.Any(IsWildcard))
                    return null;

                calls.Add(recur);
                if (tuple.Items.Count == width)
                {
                    if (full is not null || first is not Erlang.Pattern.Literal { Value: Atom label }
                        || cursor is not Expr.Variable remaining || remaining.Name != tail.Name
                        || !Empty(items) || records is not Expr.Call
                        {
                            Module: null, DynamicRemote: false,
                            Arguments: [Expr.Tuple { Items: [Expr.Call { Module: ListModuleNames.Module, Function: ListModuleNames.Reverse, DynamicRemote: false } reverse, ..] } head,
                                Expr.Variable baseList]
                        } collect
                        || !MatchesVariables(reverse.Arguments, inputs) || baseList.Name != outputs.Name
                        || !MatchesVariables(head.Items.Skip(1).ToArray(), fields))
                        return null;

                    full = (label, reverse, collect, recur);
                    continue;
                }

                if (fields.Length != 1 || records is not Expr.Variable stable || stable.Name != outputs.Name)
                    return null;

                if (first is Erlang.Pattern.Literal { Value: Atom push }
                    && cursor is Expr.Variable rest && rest.Name == tail.Name
                    && items is Expr.List { Items: [Expr.Variable addition], Tail: Expr.Variable prior }
                    && addition.Name == fields[0].Name && prior.Name == inputs.Name)
                {
                    if (!small.TryAdd(push, () =>
                    {
                        EmitOwnedRecordHeap(2, 4);
                        EmitFormatCons(
                            XRegisterTag,
                            3,
                            XRegisterTag,
                            1,
                            1
                        );
                        EmitPreparedTail(recur, location);
                    }))
                        return null;
                }
                else if (first is AliasPattern alias && TryReadPatternAlias(alias, out var name, out var literal)
                    && literal is Erlang.Pattern.Literal { Value: Atom key }
                    && DistinctBindings(
                        name,
                        fields[0],
                        tail,
                        inputs,
                        outputs
                    )
                    && items is Expr.Variable unchanged && unchanged.Name == inputs.Name
                    && cursor is Expr.List
                    {
                        Items: [Expr.Tuple { Items: [Expr.Variable bound, Expr.Variable original, ..] } expanded],
                        Tail: Expr.Variable restList
                    }
                    && expanded.Items.Count == width && bound.Name == name.Name
                    && original.Name == fields[0].Name && restList.Name == tail.Name)
                {
                    var suffix = new List<Term>();
                    foreach (var suffixItem in expanded.Items.Skip(2))
                    {
                        if (!TryFoldSourceConstant(suffixItem, out var constant))
                            return null;

                        suffix.Add(constant);
                    }

                    if (!small.TryAdd(
                        key,
                        () =>
                    {
                        EmitOwnedRecordHeap(width + 3, 4);
                        owner.EmitTupleHeader(XRegisterTag, width, 3);
                        owner.LiteralOperand(key);
                        owner.Operand(XRegisterTag, 3);
                        foreach (var term in suffix)
                            owner.LiteralOperand(term);

                        EmitFormatCons(
                            XRegisterTag,
                            3,
                            XRegisterTag,
                            0,
                            0
                        );
                        EmitPreparedTail(recur, location);
                    }
                    ))
                        return null;
                }
                else
                    return null;
            }

            // Validate every edge before dropping the element shape checks.
            // The private fold is seeded by empty lists and can only extend
            // the second accumulator through a verified cons helper.
            if (small.Count < 2 || full is not { } plan
                || !localFunctions.TryGetValue((plan.Collect.Function, 2), out var extend)
                || owner.IsDeclaredNative((extend.Name, 2)) || extend.IsInlineFailure
                || extend.Clauses is not
                [
                    {
                        Guard: null,
                        Patterns: [Erlang.Pattern.Variable item, Erlang.Pattern.Variable acc],
                        Body: Expr.List { Items: [Expr.Variable headValue], Tail: Expr.Call { Module: null, DynamicRemote: false } adjust }
                    }
                ]
                || !DistinctBindings(item, acc) || headValue.Name != item.Name || adjust.Function != transform.Name
                || !MatchesVariables(adjust.Arguments, acc)
                || !HasOnlyLocalCalls(extend, 2, (_, site) => ReferenceEquals(site, plan.Collect))
                || !HasOnlyLocalCalls(transform, 1, (_, site) => ReferenceEquals(site, normalize) || ReferenceEquals(site, adjust)))
                return null;

            bool seeded = false;
            if (!HasOnlyLocalCalls(
                function,
                3,
                (caller, site) =>
            {
                if (caller.Name == function.Name && caller.Arity == 3)
                    return calls.Any(c => ReferenceEquals(site, c));

                if (!Empty(site.Arguments[1]) || !Empty(site.Arguments[2]))
                    return false;

                seeded = true;

                return true;
            }
            ) || !seeded)
                return null;

            return new(
                change,
                plan.Tag,
                plan.Convert,
                plan.Collect,
                plan.Loop,
                small,
                skip,
                retry,
                retryValue,
                emptyResult,
                normalize,
                finish
            );

            bool Recursive(Expr.Call site) =>
                site is { Module: null, DynamicRemote: false, Arguments.Count: 3 } && site.Function == function.Name;

            static bool Empty(Expr expression) =>
                expression is Expr.Literal { Value: Nil } or Expr.List { Items.Count: 0, Tail: null };
        }

        private void EmitTupleListFolder(TupleListFolder plan, int failure)
        {
            int width = plan.Default.Width;
            int full = Label();
            int compact = Label();
            var starts = plan.Short.Keys.Reverse().ToDictionary(tag => tag, _ => Label());
            int skip = Label();
            int end = Label();
            int retry = Label();
            int final = Label();
            int normalize = Label();

            EmitProjectList(
                0,
                3,
                0,
                end
            );
            owner.EmitTupleArityDispatch(skip, [(2, compact), (width, full)], 3);
            Mark(full);
            owner.EmitTuplePart(3, 0, 4);
            owner.EmitAtomTest(4, plan.FullTag.Name, skip);
            EmitFrameAllocation(4, 3);
            SaveOutgoingX(3, 0);
            SaveOutgoingX(0, 1);
            SaveOutgoingX(2, 2);
            owner.MoveRegister(
                XRegisterTag,
                1,
                XRegisterTag,
                0
            );
            var at = EmitBranchCall(plan.Convert, location);

            // The tuple fields are needed after the conversion, so preserve
            // the tuple itself in a single slot until its last projection.
            EmitOwnedRecordHeap(width + 1, 1);
            for (int field = 1; field < width; field++)
                owner.EmitTuplePart(
                    0,
                    field,
                    field,
                    YRegisterTag
                );

            owner.EmitTupleHeader(XRegisterTag, width);
            for (int field = 0; field < width; field++)
                owner.Operand(XRegisterTag, field);

            owner.MoveRegister(
                YRegisterTag,
                2,
                XRegisterTag,
                1
            );
            owner.MoveRegister(
                YRegisterTag,
                1,
                YRegisterTag,
                2
            );
            EmitRangeTrim(2, 1);
            at = EmitBranchCall(plan.Collect, at);
            owner.EmitConstant(Nil.Value, 1);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                2
            );
            owner.MoveRegister(
                YRegisterTag,
                0,
                XRegisterTag,
                0
            );
            EmitBranchTail(plan.Recur, 1, at);

            Mark(compact);
            owner.EmitTuplePart(3, 0, 4);
            owner.EmitTuplePart(3, 1, 3);
            EmitAtomMatrixSelection(4, skip, plan.Short.Keys.Select(key => (key, starts[key])));
            foreach (var (tag, branch) in plan.Short.Reverse())
            {
                Mark(starts[tag]);
                branch();
            }

            Mark(skip);
            EmitPreparedTail(plan.Skip, location);
            Mark(end);
            EmitProjectionTest(IsNil, 0, failure);
            EmitProjectionTest(IsNonemptyList, 1, final);
            owner.Op(GetTail, XRegisterTag, 1);
            owner.Operand(XRegisterTag, 0);
            EmitFoldNil(0, retry);
            EmitProjectList(
                2,
                0,
                3,
                retry
            );
            owner.EmitTuplePart(0, 0, 4);
            EmitFoldNil(4, retry);
            EmitFoldNil(3, retry);
            EmitOwnedRecordHeap(width + 3, 2);
            EmitReplacedTuple(
                width,
                0,
                2,
                () => owner.Operand(XRegisterTag, 1)
            );
            EmitFormatCons(
                XRegisterTag,
                0,
                null,
                0,
                0
            );
            owner.instructions.WriteByte(BeamEmissionFormat.Return);
            Mark(retry);
            owner.EmitConstant(plan.RetryValue, 0);
            EmitPreparedTail(plan.Retry, location);
            Mark(final);
            EmitFoldNil(2, normalize);
            owner.EmitConstant(plan.EmptyResult, 0);
            owner.instructions.WriteByte(BeamEmissionFormat.Return);
            Mark(normalize);
            EmitFrameAllocation(3, 0);
            owner.MoveRegister(
                XRegisterTag,
                2,
                XRegisterTag,
                0
            );
            var site = EmitBranchCall(plan.Normalize, location);
            EmitBranchTail(plan.Finish, 0, site);
        }

        private void EmitFoldNil(int input, int failure)
        {
            owner.Op(IsNil, LabelTag, failure);
            owner.EmitTypedRegister(input, ProperListTypeBits);
        }

        private void EmitReplacedTuple(
            int width,
            int tuple,
            int firstFree,
            Action replacement
        )
        {
            int Register(int field)
            {
                if (field == width - 1)
                    return tuple;

                int candidate = field + firstFree - 1;

                return firstFree == 0 && candidate > 0 ? candidate + 2 : candidate;
            }

            for (int i = 1; i < width; i++)
                owner.EmitTuplePart(tuple, i, Register(i));

            owner.EmitTupleHeader(XRegisterTag, width);
            replacement();
            for (int i = 1; i < width; i++)
                owner.Operand(XRegisterTag, Register(i));
        }
    }
}
