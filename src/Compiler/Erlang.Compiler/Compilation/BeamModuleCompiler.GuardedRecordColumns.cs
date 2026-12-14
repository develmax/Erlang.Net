using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // A guard proves the record only along its body edge. No proof is
        // carried through closures, a guard alternative or a different input.
        private bool HasGuardedRecordCaller(FunctionDefinition function, Expr.RecordAccess access) =>
            HasOnlyLocalCalls(
                function,
                1,
                (caller, site) =>
                !owner.IsDeclaredNative((caller.Name, caller.Arity))
                && site.Arguments is [Expr.Variable source]
                && caller.Clauses.Any(row => row.Guard is { } guard
                    && owner.ReadRecordTest(guard) is { Value: Expr.Variable checkedInput } test
                    && checkedInput.Name == source.Name && test.Name.Name == access.Name && test.Arity == access.Arity
                    && row.Patterns.Any(p => p is Erlang.Pattern.Variable v && source.Name == v.Name && !IsWildcard(v))
                    && HasUnshadowedInvocation(row, site)
                    && LocalFunctionEntries.Walk(row.Body).Any(e => ReferenceEquals(e, site)))
            );

        private static bool ReplacesRecordField(Expr.RecordUpdate update, Expr.RecordAccess source, out int index)
        {
            index = -1;
            if (update is not { Value: Expr.Variable value, Fields: [var change] }
                || source.Value is not Expr.Variable original || value.Name != original.Name
                || update.Name != source.Name || update.Arity != source.Arity
                || update.Arity >= RecordUpdateArityLimit || change.Index <= 0 || change.Index >= update.Arity)
            {
                return false;
            }
            index = change.Index;

            return true;
        }

        private bool TryEmitGuardedRecordCall(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                { Guard: { } guard, Patterns: [Erlang.Pattern.Variable state], Body: Expr.Case choice }
            ]
                || owner.ReadRecordTest(guard) is not { Value: Expr.Variable tested } check || tested.Name != state.Name
                || ReadPairInspection(choice, new(StringComparer.Ordinal) { state.Name }, allowGuardedAlternative: true) is not
                {
                    Read.Arguments: [Expr.RecordAccess key, Expr.Call compute],
                    Body: Expr.Tuple
                    {
                        Items: [
                            Expr.Literal result, Expr.RecordAccess saved,
                            Expr.RecordUpdate { Fields: [{ Value: Expr.Variable field }] } update
                        ]
                    },
                    Otherwise:
                    {
                        Guard: { } type,
                        Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom alternative }, Erlang.Pattern.Variable reason] }],
                        Body: Expr.Tuple { Items: [Expr.Literal { Value: Atom tag }, Expr.Call format] }
                    }
                } plan
                || !DistinctBindings(state, reason) || !ReadsField(key, state) || !ReadsField(saved, state) || !SameRecord(key, saved)
                || key.Name != check.Name.Name || key.Arity != check.Arity || !MatchesVariables(compute.Arguments, state)
                || !TryResolveOrdinaryCallTarget(compute, out var module) || field.Name != plan.Value.Name
                || !ReplacesRecordField(update, key, out int index) || alternative.Equals(plan.Tag)
                || !IsDirectStateBif(type, AutoImportNames.IsAtom, reason.Name)
                || !MatchesVariables(format.Arguments, reason) || !TryResolveOrdinaryCallTarget(format, out var formatter)
                || !HasGuardedRecordCaller(function, key))
            {
                return false;
            }

            int accepted = Label();
            int denied = Label();
            int invalid = Label();
            EmitFrameAllocation(1, 1);
            SaveOutgoingX(0, 0);
            var at = EmitBranchCall(compute with { Module = module }, location);
            EmitSavedRecordField(0, key.Index, 1);
            owner.Op(Swap, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            at = EmitBranchCall(plan.Read, at);
            EmitTupleArityGuard(0, 2, invalid);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitTuplePart(0, 1, 2);
            EmitAtomMatrixSelection(1, invalid, new[] { (plan.Tag, accepted), (alternative, denied) }.OrderBy(p => p.Item1, AtomDispatchOrder));
            Mark(accepted);
            EmitOwnedRecordHeap(key.Arity + 5, 3);
            EmitOwnedRecordUpdate(
                key.Arity,
                YRegisterTag,
                0,
                0,
                [(index, XRegisterTag, 2, null)]
            );
            EmitSavedRecordField(0, saved.Index, 1);
            owner.EmitTupleHeader(XRegisterTag, 3);
            owner.LiteralOperand(result.Value);
            owner.Operand(XRegisterTag, 1);
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(1);

            Mark(denied);
            owner.Op(IsAtom, LabelTag, invalid);
            owner.Operand(XRegisterTag, 2);
            EmitRangeTrim(1, 0);
            owner.MoveToX0(XRegisterTag, 2);
            EmitBranchCall(format with { Module = formatter }, at);
            EmitOwnedRecordHeap(3, 1);
            EmitWrappingPair(tag, 0);
            owner.EmitFrameReturn(0);

            Mark(invalid);
            EmitCaseEnd(CaseSourceLocation(choice));

            return true;
        }

        private bool TryEmitProjectedLiteralCase(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable state],
                    Body: Expr.Case { Value: Expr.RecordAccess field, Clauses.Count: >= 2 } choice
                }
            ]
                || IsWildcard(state) || !ReadsField(field, state) || !HasGuardedRecordCaller(function, field))
            {
                return false;
            }

            var arms = new SortedDictionary<Atom, Term>(AtomDispatchOrder);
            foreach (var row in choice.Clauses)
            {
                if (row is not { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom key }] }
                    || !AttributeLiteral.TryNormalizeConstant(row.Body, out var value) || !arms.TryAdd(key, value))
                {
                    return false;
                }
            }

            int invalid = Label();
            var targets = arms.Reverse().Select(p => (p.Key, p.Value, Entry: Label())).ToArray();
            owner.EmitTuplePart(0, field.Index, 0);
            EmitAtomMatrixSelection(0, invalid, targets.Reverse().Select(p => (p.Key, p.Entry)));
            foreach (var (_, value, entry) in targets)
            {
                Mark(entry);
                owner.EmitLiteralReturn(value);
            }
            Mark(invalid);
            EmitCaseEnd(CaseSourceLocation(choice));

            return true;
        }

        private bool TryEmitRecordFieldAction(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.Arity >= FirstReservedXRegister || function.Clauses is not [
                {
                    Guard: null, Patterns: [.., var shape], Body: Expr.Sequence
                    {
                        Items: [
                        var start,
                        Expr.Case
                        {
                            Value: Expr.Variable selector, Clauses: [
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom run }],
                                Body: Expr.Match
                                {
                                    Pattern: Erlang.Pattern.Literal expected, Value: Expr.Call { Arguments: [Expr.RecordAccess access] } check
                                }
                            },
                            { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom skip }], Body: var identity }
                            ]
                        } choice
                    ]
                    }
                } row
            ]
                || ReadEventRecord(shape) is not { Alias: { } alias } record || skip.Equals(run)
                || !IndependentVariables(row.Patterns.SkipLast(1), alias)
                || row.Patterns.SkipLast(1).OfType<Erlang.Pattern.Variable>().Any(p => record.Fields.ContainsKey(p.Name))
                || DiscardedCall(start) is not { Arguments: [Expr.Variable source] } first
                || !TryResolveOrdinaryCallTarget(first, out var module) || !TryResolveOrdinaryCallTarget(check, out var target)
                || !record.Fields.TryGetValue(source.Name, out int argument) || !record.Fields.TryGetValue(selector.Name, out int field)
                || !ReadsField(access, alias) || access.Name != record.Tag.Name || access.Arity != record.Count
                || !AttributeLiteral.TryNormalizeConstant(identity, out var value))
            {
                return false;
            }

            int input = function.Arity - 1;
            int effect = Label();
            int direct = Label();
            int failed = Label();
            int invalid = Label();
            owner.EmitRecordTest(
                failure,
                XRegisterTag,
                input,
                record.Tag,
                record.Count
            );
            EmitFrameAllocation(function.Arity, 1);
            SaveOutgoingX(input, 0);
            owner.EmitTuplePart(input, argument, 0);
            var at = EmitBranchCall(first with { Module = module }, location);
            EmitSavedRecordField(0, field, 0);
            EmitAtomMatrixSelection(0, invalid, new[] { (run, effect), (skip, direct) }.OrderBy(p => p.Item1, AtomDispatchOrder));

            Mark(effect);
            EmitSavedRecordField(0, access.Index, 0);
            EmitRangeTrim(1, 0);
            EmitBranchCall(check with { Module = target }, at);
            owner.Op(ExactEqualTest, LabelTag, failed);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(expected.Value);
            owner.EmitFrameReturn(0);

            Mark(direct);
            owner.EmitConstant(value, 0);
            owner.EmitFrameReturn(1);
            Mark(failed);
            owner.Op(BadMatch, XRegisterTag, 0);
            Mark(invalid);
            EmitCaseEnd(CaseSourceLocation(choice));

            return true;
        }
    }
}
