using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record SearchRow(
            Expr.Case Choice,
            Expr.Call Read,
            Atom Tag,
            Atom Key,
            Erlang.Pattern.Variable Value,
            Expr Hit,
            Atom Missing
        );

        private sealed record ProtectedSearch(
            Expr.Call Prepare,
            Expr.Call Convert,
            Atom Failure,
            Term Outer,
            Term Inner,
            Term Success
        );

        private sealed record SearchNumber(
            Expr.Call Convert,
            Integer Floor,
            Term Success,
            Term Outer,
            Term Inner
        );

        private static (Term Outer, Term Inner)? ReadSearchError(Expr body, Erlang.Pattern.Variable input) =>
            body is Expr.Tuple { Items: [Expr.Literal outer, Expr.Tuple { Items: [Expr.Literal inner, Expr.Variable same] }] }
                && same.Name == input.Name ? (outer.Value, inner.Value) : null;

        private ProtectedSearch? ReadProtectedSearch(SearchRow row, Erlang.Pattern.Variable input)
        {
            if (row.Hit is not Expr.Sequence
                {
                    Items: [Expr.Match { Pattern: Erlang.Pattern.Variable value, Value: Expr.Call prepare },
                    Expr.Case
                    {
                        Value: Expr.Catch { Operand: Expr.Call { Arguments: [Expr.Literal, Expr.Variable arg] } convert },
                        Clauses: [
                        { Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom tag }, var any] }], Body: var failed },
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Variable result], Body: Expr.Tuple
                            {
                                Items: [
                                Expr.Literal success, Expr.Variable returned]
                            }
                        }]
                    }]
                }
                || !DistinctBindings(
                    input,
                    row.Value,
                    value,
                    result
                ) || !IsWildcard(any)
                || arg.Name != value.Name || result.Name != returned.Name || !MatchesVariables(prepare.Arguments, row.Value)
                || ReadSearchError(failed, value) is not { } error || !TryResolveOrdinaryCallTarget(prepare, out _)
                || !TryResolveOrdinaryCallTarget(convert, out _))
            {
                return null;
            }

            return new(
                prepare,
                convert,
                tag,
                error.Outer,
                error.Inner,
                success.Value
            );
        }

        private (Integer Floor, Term Result)? ReadSearchNumberTest(Clause row, params Erlang.Pattern.Variable[] visible)
        {
            if (row is not
                {
                    Patterns: [Erlang.Pattern.Variable bound], Guard: Expr.Binary
                    {
                        Operator: ErlangOperators.AndAlso,
                        Left: Expr.Call { Function: AutoImportNames.IsInteger } isInteger,
                        Right: Expr.Binary
                        {
                            Operator: ErlangOperators.Greater, Left: Expr.Variable tested,
                            Right: Expr.Literal { Value: Integer limit }
                        }
                    },
                    Body: Expr.Tuple { Items: [Expr.Literal tag, Expr.Variable same] }
                }
                || !DistinctBindings([.. visible, bound]) || !owner.ResolvesErlangBif(isInteger)
                || !MatchesVariables(isInteger.Arguments, bound) || tested.Name != bound.Name || same.Name != bound.Name)
            {
                return null;
            }

            return (limit, tag.Value);
        }

        private SearchNumber? ReadSearchNumber(SearchRow row, Erlang.Pattern.Variable input)
        {
            if (row.Hit is not Expr.Case
                {
                    Value: Expr.Variable selector, Clauses: [
                    var integer,
                    {
                        Guard: null, Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Variable text], Tail: null }],
                        Body: Expr.Case
                        {
                            Value: Expr.Catch { Operand: Expr.Call convert }, Clauses: [
                            var parsed, { Guard: null, Patterns: [var any], Body: var invalid }]
                        }
                    },
                    { Guard: null, Patterns: [var skip], Body: var failed }]
                }
                || !DistinctBindings(input, row.Value, text) || selector.Name != row.Value.Name
                || !IsWildcard(any) || !IsWildcard(skip) || !MatchesVariables(convert.Arguments, text)
                || !TryResolveOrdinaryCallTarget(convert, out _)
                || ReadSearchNumberTest(integer, input, row.Value) is not { } first
                || ReadSearchNumberTest(
                    parsed,
                    input,
                    row.Value,
                    text
                ) is not { } second || !first.Equals(second)
                || ReadSearchError(invalid, text) is not { } pair || ReadSearchError(failed, row.Value) is not { } backup || !pair.Equals(backup))
            {
                return null;
            }

            return new(
                convert,
                first.Floor,
                first.Result,
                pair.Outer,
                pair.Inner
            );
        }

        private void EmitSearchError(Term outer, Term inner, int tag)
        {
            EmitOwnedRecordHeap(6, tag == YRegisterTag ? 0 : 1);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(inner);
            owner.Operand(tag, 0);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(outer);
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(2);
        }

        private void EmitSearchResult(Term key)
        {
            EmitOwnedRecordHeap(3, 1);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(key);
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(2);
        }

        private void EmitSearchNumber(SearchNumber plan, BeamSourceLocation at)
        {
            int list = Label();
            int done = Label();
            int success = Label();
            int invalid = Label();
            int failed = Label();
            owner.Op(IsInteger, LabelTag, list);
            owner.Operand(XRegisterTag, 0);
            owner.Op(IsGreaterOrEqual, LabelTag, success);
            owner.LiteralOperand(plan.Floor);
            owner.EmitTypedRegister(0, IntegerTypeBits);
            Mark(list);
            owner.EmitNonemptyList(0, failed);
            owner.EmitListParts(
                0,
                YRegisterTag,
                0,
                XRegisterTag,
                1
            );
            owner.EmitNilTest(XRegisterTag, 1, failed);
            owner.Op(CatchEnter, YRegisterTag, 1);
            owner.Operand(LabelTag, done);
            ReloadOutgoingY(0, 0);
            EmitBranchCall(plan.Convert, at);
            Mark(done);
            owner.Op(CatchEnd, YRegisterTag, 1);
            owner.Op(IsInteger, LabelTag, invalid);
            owner.Operand(XRegisterTag, 0);
            owner.Op(IsGreaterOrEqual, LabelTag, invalid);
            owner.EmitTypedRegister(0, IntegerTypeBits);
            owner.LiteralOperand(new Integer(plan.Floor.Value + 1));
            Mark(success);
            EmitSearchResult(plan.Success);
            Mark(invalid);
            EmitSearchError(plan.Outer, plan.Inner, YRegisterTag);
            Mark(failed);
            EmitSearchError(plan.Outer, plan.Inner, XRegisterTag);
        }

        private bool HasGuardedListArgument(FunctionDefinition function) =>
            !owner.IsDeclaredNative((function.Name, 1)) && HasOnlyLocalCalls(
                function,
                1,
                (caller, site) =>
                site.Arguments[0] is Expr.Variable input && caller.Clauses.Any(row =>
                    HasUnshadowedInvocation(row, site) && row.Guard is Expr.Call { Function: AutoImportNames.IsList } guard
                    && owner.ResolvesErlangBif(guard) && guard.Arguments is [Expr.Variable tested] && input.Name == tested.Name)
            );

        private sealed record SearchContract(
            List<SearchRow> Searches,
            List<ProtectedSearch> Plans,
            SearchNumber Number,
            Expr.Literal Empty
        );

        private SearchContract? ReadSearchContract(FunctionDefinition function)
        {
            if (recursiveClosure is not null || !CanUseEntryTypeFacts() || function.Clauses is not [
                {
                    Patterns: [Erlang.Pattern.Variable input], Guard: Expr.Call { Function: AutoImportNames.IsList } guard,
                    Body: Expr.Case body
                }]
                || !owner.ResolvesErlangBif(guard) || IsWildcard(input) || !MatchesVariables(guard.Arguments, input)
                || !HasGuardedListArgument(function))
            {
                return null;
            }

            var searches = new List<SearchRow>();
            Expr next = body;
            while (next is Expr.Case
                {
                    Value: Expr.Call { Arguments: [Expr.Literal, Expr.Literal, Expr.Variable source] } read, Clauses: [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Tuple
                        {
                            Items: [Erlang.Pattern.Literal { Value: Atom tag },
                    Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom key }, Erlang.Pattern.Variable value] }]
                        }], Body: var found
                    },
                    { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom absent }], Body: var otherwise }]
                } choice)
            {
                if (source.Name != input.Name || !DistinctBindings(value, input) || !TryResolveOrdinaryCallTarget(read, out _))
                {
                    return null;
                }
                searches.Add(new(
                    choice,
                    read,
                    tag,
                    key,
                    value,
                    found,
                    absent
                ));
                next = otherwise;
            }

            if (searches.Count < 2 || next is not Expr.Literal empty || ReadSearchNumber(searches[^1], input) is not { } number)
            {
                return null;
            }

            var plans = new List<ProtectedSearch>();
            foreach (var search in searches.SkipLast(1))
            {
                if (ReadProtectedSearch(search, input) is not { } plan || plans.Count > 0 && !plan.Success.Equals(plans[0].Success))
                {
                    return null;
                }
                plans.Add(plan);
            }

            return new(
                searches,
                plans,
                number,
                empty
            );
        }

        private bool TryEmitProtectedSearches(FunctionDefinition function)
        {
            if (ReadSearchContract(function) is not { } contract)
            {
                return false;
            }
            var (searches, plans, number, empty) = contract;
            EmitFrameAllocation(1, 2);
            EmitFrameInitialization(0, 1);
            SaveOutgoingX(0, 1);
            int shared = owner.nextLabel + plans.Count * 2 - 1;
            int errors = shared + 2 + 5 + 1;
            var at = location;
            for (int i = 0; i < searches.Count; ++i)
            {
                var row = searches[i];
                bool last = i == plans.Count;
                int failure = errors + searches.Count - i - 1;
                int scalar = last ? owner.nextLabel + 5 : owner.nextLabel + 1 + (i + 1 == plans.Count ? 1 : 0);
                owner.EmitConstant(((Expr.Literal)row.Read.Arguments[1]).Value, 1);
                owner.MoveRegister(
                    i == 0 ? XRegisterTag : YRegisterTag,
                    i == 0 ? 0 : 1,
                    XRegisterTag,
                    2
                );
                if (last)
                {
                    owner.EmitSlotKills([1]);
                }
                owner.EmitConstant(((Expr.Literal)row.Read.Arguments[0]).Value, 0);
                at = EmitBranchCall(row.Read, at);
                owner.Op(IsTuple, LabelTag, scalar);
                owner.Operand(XRegisterTag, 0);
                owner.Op(IsTaggedTuple, LabelTag, failure);
                owner.EmitTypedRegister(0, TupleTypeBits);
                owner.Operand(BeamWire.UnsignedTag, 2);
                owner.LiteralOperand(row.Tag);
                owner.EmitTuplePart(0, 1, 1);
                owner.EmitRecordTest(
                    failure,
                    XRegisterTag,
                    1,
                    row.Key,
                    2
                );
                owner.EmitTuplePart(1, 1, 0);
                if (last)
                {
                    EmitSearchNumber(number, at);
                }
                else
                {
                    var plan = plans[i];
                    int done = Label();
                    owner.EmitSlotKills([1]);
                    var prepared = EmitBranchCall(plan.Prepare, at);
                    SaveOutgoingX(0, 0);
                    owner.Op(CatchEnter, YRegisterTag, 1);
                    owner.Operand(LabelTag, done);
                    owner.MoveRegister(
                        XRegisterTag,
                        0,
                        XRegisterTag,
                        1
                    );
                    owner.EmitConstant(((Expr.Literal)plan.Convert.Arguments[0]).Value, 0);
                    EmitBranchCall(plan.Convert, prepared);
                    Mark(done);
                    owner.Op(CatchEnd, YRegisterTag, 1);
                    owner.EmitRecordTest(
                        shared,
                        XRegisterTag,
                        0,
                        plan.Failure,
                        2
                    );
                    EmitSearchError(plan.Outer, plan.Inner, YRegisterTag);
                    if (i + 1 == plans.Count)
                    {
                        Mark(Label());
                        EmitSearchResult(plan.Success);
                    }
                }
                Mark(Label());
                owner.EmitAtomTest(0, row.Missing.Name, failure);
            }
            owner.EmitConstant(empty.Value, 0);
            owner.EmitFrameReturn(2);
            foreach (var row in searches.AsEnumerable().Reverse())
            {
                Mark(Label());
                EmitCaseEnd(CaseSourceLocation(row.Choice));
            }

            return true;
        }
    }
}
