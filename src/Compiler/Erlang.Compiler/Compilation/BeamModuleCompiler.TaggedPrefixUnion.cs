using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // A fold returns rows if its seed is valid, each extension constructs
        // a valid row, and all other exits preserve the incoming accumulator.
        private bool ReturnsTaggedConsRows(Expr.Call source)
        {
            var seen = new HashSet<(string Name, int Arity)>();

            if (source is not { Module: null, DynamicRemote: false }
                || !localFunctions.TryGetValue((source.Function, source.Arguments.Count), out var entry)
                || owner.IsDeclaredNative((entry.Name, entry.Arity)))
                return false;

            return entry.Clauses.Count > 0 && entry.Clauses.All(row => Valid(
                row.Body,
                null,
                [],
                RowShape.List
            ));

            bool Valid(
                Expr value,
                string? input,
                IReadOnlyList<Expr> prefix,
                RowShape expected
            )
            {
                switch (value)
                {
                    case Expr.Sequence { Items.Count: > 0 } block:
                        return Valid(
                            block.Items[^1],
                            input,
                            [.. prefix, .. block.Items.SkipLast(1)],
                            expected
                        );
                    case Expr.Case choice:
                        return choice.Clauses.Count > 0 && choice.Clauses.All(row => Valid(
                            row.Body,
                            input,
                            prefix,
                            expected
                        ));
                    case Expr.Variable variable:
                        if (variable.Name == input)
                            return expected == RowShape.List;

                        for (int i = prefix.Count - 1; i >= 0; i--)
                        {
                            if (prefix[i] is Expr.Match { Pattern: Erlang.Pattern.Variable assigned } match
                                && assigned.Name == variable.Name && !IsWildcard(assigned))
                                return Valid(
                                    match.Value,
                                    input,
                                    prefix.Take(i).ToArray(),
                                    expected
                                );
                        }

                        return false;
                    case Expr.Tuple { Items: [Expr.Literal { Value: Atom }, var payload] }:
                        return expected == RowShape.Pair && Valid(
                            payload,
                            input,
                            prefix,
                            RowShape.Cons
                        );
                    case Expr.List { Items.Count: > 0 } list:
                        return expected == RowShape.Cons || expected == RowShape.List
                            && list.Items.All(item => Valid(
                                item,
                                input,
                                prefix,
                                RowShape.Pair
                            ))
                            && (list.Tail is null || Valid(
                                list.Tail,
                                input,
                                prefix,
                                RowShape.List
                            ));
                    case Expr.Call { Module: null, DynamicRemote: false, Arguments.Count: > 0 } call:
                        var key = (call.Function, call.Arguments.Count);
                        if (expected != RowShape.List || !localFunctions.TryGetValue(key, out var target)
                            || owner.IsDeclaredNative(key) || !Valid(
                                call.Arguments[^1],
                                input,
                                prefix,
                                RowShape.List
                            ))
                            return false;

                        return !seen.Add(key) || target.Clauses.Count > 0 && target.Clauses.All(row =>
                            row.Patterns[^1] is Erlang.Pattern.Variable acc && !IsWildcard(acc)
                            && Valid(
                                row.Body,
                                acc.Name,
                                [],
                                RowShape.List
                            ));
                    default:
                        return expected == RowShape.List && IsNilExpression(value);
                }
            }
        }

        private enum RowShape
        {
            List,
            Pair,
            Cons
        }

        private bool HasTaggedMapperColumn(FunctionDefinition function, int column)
        {
            return HasOnlyLocalCalls(
                function,
                function.Arity,
                (mapper, invocation) =>
            {
                if (!mapper.IsRecursiveListMapper || mapper.IsStrictRecursiveListMapper || owner.IsDeclaredNative((mapper.Name, mapper.Arity))
                    || mapper.Clauses[0] is not
                    {
                        Patterns: [Erlang.Pattern.List
                        {
                            Items: [Erlang.Pattern.Variable item],
                            Tail: Erlang.Pattern.Variable rest
                        }, ..], Body: Expr.List { Items: [Expr.Call project], Tail: Expr.Call recursive }
                    }
                    || !ReferenceEquals(invocation, project) || invocation.Arguments[column] is not Expr.Variable argument
                    || argument.Name != item.Name || IsWildcard(item) || IsWildcard(rest) || rest.Name == item.Name
                    || recursive.Arguments is not [Expr.Variable next, ..] || next.Name != rest.Name)
                    return false;

                bool seeded = false;

                return HasOnlyLocalCalls(
                    mapper,
                    mapper.Arity,
                    (parent, site) =>
                {
                    if (ReferenceEquals(site, recursive))
                        return true;

                    if (site.Arguments[0] is not Expr.Variable list)
                        return false;

                    foreach (var arm in parent.Clauses)
                    {
                        if (!HasUnshadowedInvocation(arm, site))
                            continue;

                        foreach (var block in LocalFunctionEntries.Walk(arm.Body).OfType<Expr.Sequence>())
                        {
                            int index = Array.FindIndex(block.Items.ToArray(), element =>
                                LocalFunctionEntries.Walk(element).Any(nested => ReferenceEquals(nested, site)));
                            if (index > 0 && block.Items.Take(index).Any(element =>
                                element is Expr.Match { Pattern: Erlang.Pattern.Variable output, Value: Expr.Call produce }
                                && output.Name == list.Name && !IsWildcard(output) && ReturnsTaggedConsRows(produce)))
                            {
                                seeded = true;

                                return true;
                            }
                        }
                    }

                    return false;
                }
                ) && seeded;
            }
            );
        }

        private sealed record TaggedPrefix(
            Erlang.Pattern.Variable Root,
            Erlang.Pattern.Variable Tag,
            Erlang.Pattern.Variable State,
            Erlang.Pattern.Variable? Whole,
            Erlang.Pattern.Variable[] Heads,
            Erlang.Pattern.Variable Tail,
            Atom[] Keys,
            Expr Body
        );

        private static TaggedPrefix? ReadTaggedPrefix(Clause clause)
        {
            if (clause.Patterns is not [Erlang.Pattern.Variable root, var pair, Erlang.Pattern.Variable state])
                return null;

            Erlang.Pattern.Variable? whole = null;
            if (pair is AliasPattern alias && !TryReadPatternAlias(alias, out whole, out pair))
                return null;

            if (pair is not Erlang.Pattern.Tuple
                {
                    Items: [Erlang.Pattern.Variable tag,
                    Erlang.Pattern.List { Items.Count: > 0, Tail: Erlang.Pattern.Variable tail } fields]
                }
                || IsWildcard(root)
                || !IndependentVariables(fields.Items, whole is null ? [root, tag, tail, state] : [root, tag, tail, state, whole]))
                return null;

            var keys = new List<Atom>();
            if (clause.Guard is { } test && (IsWildcard(tag) || !ReadAtomGuardKeys(test, tag.Name, keys)
                || keys.Count == 0 || keys.Distinct().Count() != keys.Count))
                return null;

            keys.Sort(CompareAtoms);

            return new(
                root,
                tag,
                state,
                whole,
                fields.Items.Cast<Erlang.Pattern.Variable>().ToArray(),
                tail,
                keys.ToArray(),
                clause.Body
            );
        }

        private static bool FreshTaggedPrefix(TaggedPrefix arm, params Erlang.Pattern.Variable[] values) =>
            DistinctBindings(values) && IndependentVariables([.. arm.Heads, arm.Root, arm.Tag, arm.State, arm.Tail],
                arm.Whole is { } whole ? [.. values, whole] : values);

        private bool TryEmitTaggedPrefixUnion(FunctionDefinition function, int failure)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || owner.IsDeclaredNative((function.Name, function.Arity)) || function.Clauses is not [var first, var second, var last]
                || ReadTaggedPrefix(first) is not
                {
                    Keys.Length: 2, Whole: { } original, Heads: [var key], Body: Expr.Sequence
                    {
                        Items: [
                    Expr.Match
                        {
                            Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable same, Erlang.Pattern.Variable position] },
                            Value: Expr.Call
                            {
                                Module: ListModuleNames.Module, Function: ListModuleNames.KeyFind, DynamicRemote: false,
                                Arguments: [Expr.Variable lookupKey, var index, Expr.RecordAccess { Value: Expr.Variable table } collection]
                            } search
                        } found,
                    Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable category, Value: Expr.Case
                            {
                                Value: Expr.Variable selector, Clauses: [
                                { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom a }], Body: var yes },
                                { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom b }], Body: var no }]
                            }
                        },
                    Expr.Tuple
                        {
                            Items: [Expr.Variable classification, Expr.Tuple
                            {
                                Items: [Expr.RecordAccess { Value: Expr.Variable source } field,
                        Expr.Variable whereFound, Expr.Variable parent]
                            }, Expr.Variable returned]
                        }]
                    }
                } one
                || !FreshTaggedPrefix(one, position, category) || IsWildcard(original) || IsWildcard(key) || IsWildcard(one.State)
                || key.Name != same.Name || lookupKey.Name != key.Name || table.Name != one.State.Name || source.Name != one.State.Name
                || !SameRecord(collection, field) || selector.Name != one.Tag.Name || a.Equals(b) || !one.Keys.Contains(a) || !one.Keys.Contains(b)
                || !TryFoldSourceConstant(yes, out var choiceA) || !TryFoldSourceConstant(no, out var choiceB)
                || !TryFoldSourceConstant(index, out var offset) || offset is not Integer || category.Name != classification.Name
                || whereFound.Name != position.Name || parent.Name != one.Root.Name || returned.Name != original.Name
                || ReadTaggedPrefix(second) is not
                {
                    Keys.Length: > 1, Heads: [var x, var y], Body: Expr.Tuple
                    {
                        Items: [
                    var simple, Expr.Tuple coordinates, Expr.Tuple rest]
                    }
                } two
                || !MatchesVariables(
                    coordinates.Items,
                    x,
                    y,
                    two.Root
                ) || !MatchesVariables(rest.Items, two.Tag, two.Tail)
                || IsWildcard(x) || IsWildcard(y) || IsWildcard(two.Tail) || !TryFoldSourceConstant(simple, out var simpleTag)
                || ReadTaggedPrefix(last) is not
                {
                    Keys.Length: 0, Whole: { } saved, Heads: [_, var u, var v],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable unused, Erlang.Pattern.Variable value] },
                            Value: Expr.Call { Arguments: [Expr.Tuple packet, Expr.RecordAccess { Value: Expr.Variable state } service] } fetch
                        } resolved,
                        Expr.Match { Pattern: Erlang.Pattern.Variable details, Value: Expr.Call inspect },
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable file, Value: Expr.Call
                            {
                                Arguments: [Expr.RecordAccess again,
                            Expr.Variable ownerName, Expr.Variable input]
                            } translate
                        },
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable result, Value: Expr.Tuple
                            {
                                Items: [Expr.Variable filename,
                            Expr.Call project, Expr.Tuple duplicate]
                            }
                        },
                        Expr.Tuple { Items: [var final, Expr.Variable output, Expr.Variable intact] }]
                    }
                } three
                || !FreshTaggedPrefix(
                    three,
                    value,
                    details,
                    file,
                    result
                ) || !IsWildcard(unused) && !FreshTaggedPrefix(
                    three,
                    value,
                    details,
                    file,
                    result,
                    unused
                )
                || IsWildcard(u) || IsWildcard(v) || IsWildcard(saved) || IsWildcard(three.State)
                || !MatchesVariables(
                    packet.Items,
                    three.Root,
                    u,
                    v
                ) || !MatchesVariables(
                    duplicate.Items,
                    three.Root,
                    u,
                    v
                )
                || !MatchesVariables(inspect.Arguments, value) || !MatchesVariables(project.Arguments, value)
                || state.Name != three.State.Name || !SameField(service, again) || collection.Name != service.Name || collection.Arity != service.Arity
                || ownerName.Name != three.Root.Name || input.Name != details.Name || filename.Name != file.Name
                || output.Name != result.Name || intact.Name != saved.Name || !TryFoldSourceConstant(final, out var finalTag)
                || !new[] { fetch, inspect, translate, project }.All(call => TryResolveOrdinaryCallTarget(call, out _))
                || !HasProvenRecordInput(
                    function,
                    2,
                    service.Name,
                    service.Arity
                ) || !HasTaggedMapperColumn(function, 1))
                return false;

            int lookup = Label();
            int otherwise = Label();
            int join = Label();
            int deeper = Label();
            int direct = Label();
            int compute = Label();
            int badSearch = Label();
            int badLookup = Label();

            owner.EmitTuplePart(1, 0, 3);
            owner.EmitTuplePart(1, 1, 4);
            owner.EmitListParts(
                4,
                XRegisterTag,
                5,
                XRegisterTag,
                4
            );
            EmitAtomMatrixSelection(
                3,
                deeper,
                one.Keys.Select(atom => (atom, lookup)),
                AtomTypeBits
            );
            Mark(lookup);
            EmitFrameAllocation(6, 5);
            SaveOutgoingX(5, 0);
            SaveOutgoingX(3, 1);
            SaveOutgoingX(2, 2);
            SaveOutgoingX(1, 3);
            SaveOutgoingX(0, 4);
            owner.EmitTuplePart(2, collection.Index, 2);
            owner.EmitConstant(offset, 1);
            owner.MoveToX0(XRegisterTag, 5);
            EmitBranchCall(search, location);
            owner.Op(IsTuple, LabelTag, badSearch);
            owner.EmitTypedRegister(0, AtomTypeBits | TupleTypeBits);
            owner.Op(TestArity, LabelTag, badSearch);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.EmitTuplePart(0, 0, 1);
            owner.Op(ExactEqualTest, LabelTag, badSearch);
            owner.Operand(XRegisterTag, 1);
            owner.Operand(YRegisterTag, 0);
            owner.Op(ExactEqualTest, LabelTag, otherwise);
            owner.Operand(YRegisterTag, 1);
            owner.LiteralOperand(a);
            owner.EmitConstant(choiceA, 1);
            owner.Op(Jump, LabelTag, join);
            Mark(otherwise);
            owner.EmitConstant(choiceB, 1);
            Mark(join);
            EmitOwnedRecordHeap(8, 2);
            EmitSavedRecordField(2, field.Index, 2);
            owner.EmitTuplePart(0, 1, 0);
            owner.EmitTagMatchTuple(
                0,
                (XRegisterTag, 2),
                (XRegisterTag, 0),
                (YRegisterTag, 4)
            );
            owner.EmitTagMatchTuple(
                0,
                (XRegisterTag, 1),
                (XRegisterTag, 0),
                (YRegisterTag, 3)
            );
            owner.EmitFrameReturn(5);

            Mark(deeper);
            owner.EmitNonemptyList(4, failure);
            owner.EmitListParts(
                4,
                XRegisterTag,
                6,
                XRegisterTag,
                4
            );
            EmitAtomMatrixSelection(
                3,
                compute,
                two.Keys.Select(atom => (atom, direct)),
                AtomTypeBits
            );
            Mark(direct);
            EmitOwnedRecordHeap(11, 7);
            owner.EmitTagMatchTuple(
                0,
                (XRegisterTag, 5),
                (XRegisterTag, 6),
                (XRegisterTag, 0)
            );
            owner.EmitTagMatchTuple(1, (XRegisterTag, 3), (XRegisterTag, 4));
            Finish(simpleTag, XRegisterTag, 1);
            owner.instructions.WriteByte(Return);

            Mark(compute);
            owner.EmitNonemptyList(4, failure);
            EmitFrameAllocation(7, 6, 4);
            EmitFrameInitialization(0, 1);
            SaveOutgoingX(6, 2);
            SaveOutgoingX(2, 3);
            SaveOutgoingX(1, 4);
            SaveOutgoingX(0, 5);
            owner.Op(GetHead, XRegisterTag, 4);
            owner.Operand(YRegisterTag, 1);
            owner.EmitTagMatchTuple(
                0,
                (XRegisterTag, 0),
                (XRegisterTag, 6),
                (YRegisterTag, 1)
            );
            owner.EmitTuplePart(2, service.Index, 1);
            var at = EmitBranchCall(fetch, location);
            EmitTupleArityGuard(0, 2, badLookup);
            SaveRequestField(0, 1, 0);
            ReloadOutgoingY(0, 0);
            at = EmitBranchCall(inspect, at);
            EmitSavedRecordField(3, service.Index, 1);
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                2
            );
            owner.MoveToX0(XRegisterTag, 1);
            ReloadOutgoingY(5, 1);
            ClearDetailSlots(3);
            at = EmitBranchCall(translate, at);
            SaveOutgoingX(0, 3);
            ReloadOutgoingY(0, 0);
            EmitRangeTrim(1, 5);
            EmitBranchCall(project, at);
            EmitOwnedRecordHeap(12, 1);
            owner.EmitTagMatchTuple(
                1,
                (YRegisterTag, 4),
                (YRegisterTag, 1),
                (YRegisterTag, 0)
            );
            owner.EmitTagMatchTuple(
                0,
                (YRegisterTag, 2),
                (XRegisterTag, 0),
                (XRegisterTag, 1)
            );
            Finish(finalTag, YRegisterTag, 3);
            owner.EmitFrameReturn(5);
            EmitBinaryDetailBadMatch(badSearch, found, search);
            EmitBinaryDetailBadMatch(badLookup, resolved, fetch);

            return true;

            void Finish(Term tag, int sourceTag, int register)
            {
                owner.EmitTupleHeader(XRegisterTag, 3);
                owner.LiteralOperand(tag);
                owner.Operand(XRegisterTag, 0);
                owner.Operand(sourceTag, register);
            }
        }
    }
}
