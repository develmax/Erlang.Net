using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // A fresh seed which is consumed on both sides of a case belongs
        // at the use in each arm. Only reverse/1 of a provably nonempty
        // argument may be projected without a list test here.
        private bool TryEmitSplitFoldTransfer(FunctionDefinition function)
        {
            if (recursiveClosure is not null || !CanUseEntryTypeFacts() || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input], Body: Expr.Sequence
                    {
                        Items: [
                    Expr.Match { Pattern: Erlang.Pattern.Variable state, Value: Expr.RecordConstruction { Wildcard: null } seed },
                    Expr.Match { Pattern: Erlang.Pattern.Variable a, Value: var initA },
                    Expr.Match { Pattern: Erlang.Pattern.Variable b, Value: var initB },
                    Expr.Case
                        {
                            Value: Expr.Call reverse, Clauses: [
                            {
                                Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Variable head], Tail: Erlang.Pattern.Variable tail }],
                                Guard: Expr.Call
                                {
                                    Function: AutoImportNames.IsRecord, Arguments: [
                                Expr.Variable inspected, Expr.Literal { Value: Atom tag }, Expr.Literal { Value: Integer width }]
                                } test,
                                Body: Expr.Sequence
                                {
                                    Items: [
                                Expr.Match
                                    {
                                        Pattern: Erlang.Pattern.Variable result, Value: Expr.Call
                                        { Arguments: [Expr.Call restore, ..] } selected
                                    },
                                Expr.RecordUpdate { Value: Expr.Variable previous, Fields: [{ Value: Expr.Variable retained } field] } write]
                                }
                            },
                            { Patterns: [var wildcard], Guard: null, Body: Expr.Call plain }]
                        }]
                    }
                }]
                || !DistinctBindings(
                    input,
                    state,
                    a,
                    b,
                    head,
                    tail,
                    result
                ) || !IsWildcard(wildcard)
                || !IsNilExpression(initA) || !IsNilExpression(initB)
                || !IsListReverse(reverse) || !MatchesVariables(reverse.Arguments, input)
                || !IsListReverse(restore) || !MatchesVariables(restore.Arguments, tail)
                || !owner.ResolvesErlangBif(test) || inspected.Name != head.Name || width.Value < 1 || width.Value > int.MaxValue
                || previous.Name != result.Name || retained.Name != head.Name
                || !HasOrdinaryClosedTryTarget(selected) || !HasOrdinaryClosedTryTarget(plain)
                || selected.Function != plain.Function || !MatchesVariables(
                    selected.Arguments.Skip(1).ToArray(),
                    state,
                    a,
                    b
                )
                || !MatchesVariables(
                    plain.Arguments,
                    input,
                    state,
                    a,
                    b
                )
                || !HasOnlyLocalCalls(function, 1, (_, call) => call.Arguments[0] is Expr.List { Items.Count: > 0 })
                || !localFunctions.TryGetValue((selected.Function, 4), out var target)
                || ReadLinearFold(target) is null || !target.Clauses.Where(c => c.Body is not Expr.Case).All(c =>
                    c.Body is Expr.RecordConstruction product && product.Definition.Name == write.Name
                    && product.Definition.Fields.Count + 1 == write.Arity))
            {
                return false;
            }

            var fields = new List<Term>();
            foreach (var item in RecordExpressions.Create(seed).Items)
            {
                if (!TryFoldSourceConstant(item, out var constant))
                {
                    return false;
                }

                fields.Add(constant);
            }

            int other = Label();
            EmitFrameAllocation(1, 2);
            EmitFrameInitialization(0, 1);
            SaveOutgoingX(0, 1);
            var at = EmitBranchCall(reverse, location);
            owner.EmitListParts(
                0,
                YRegisterTag,
                0,
                XRegisterTag,
                0
            );
            owner.EmitRecordTest(
                other,
                YRegisterTag,
                0,
                tag,
                (int)width.Value
            );
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                1
            );
            EmitRangeTrim(1, 1);
            var next = EmitBranchCall(restore, at);
            Create(1);
            owner.EmitConstant(Nil.Value, 3);
            owner.EmitConstant(Nil.Value, 2);
            EmitBranchCall(selected, next);
            EmitOwnedRecordHeap(write.Arity + 1, 1);
            EmitFoldRecordSet(
                write.Arity,
                0,
                0,
                field.Index,
                () => owner.EmitTypedRegister(0, TupleTypeBits, registerTag: YRegisterTag),
                owned: false
            );
            owner.EmitFrameReturn(1);
            Mark(other);
            Create(0);
            owner.EmitConstant(Nil.Value, 2);
            owner.EmitConstant(Nil.Value, 3);
            ReloadOutgoingY(1, 0);
            EmitProtectedProjectionTail(plain, 2, at);

            return true;

            void Create(int live)
            {
                EmitOwnedRecordHeap(fields.Count + 1, live);
                owner.EmitTupleHeader(XRegisterTag, fields.Count, 1);
                foreach (var term in fields)
                {
                    owner.LiteralOperand(term);
                }
            }
        }

        // Induct over the accumulator's uniquely written fields. A list
        // column starts at the absent atom, then is always a cons cell.
        private bool TryEmitOptionalRecordListFold(FunctionDefinition function, int failure)
        {
            if (recursiveClosure is not null || function.Clauses is not [
                {
                    Guard: null,
                    Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Variable head], Tail: Erlang.Pattern.Variable tail },
                        Erlang.Pattern.Variable state],
                    Body: Expr.Case { Value: Expr.Variable item, Clauses: { Count: >= 4 } branches } decision
                },
                {
                    Guard: null, Patterns: [var nil, Erlang.Pattern.Variable original],
                    Body: Expr.Case
                    {
                        Value: Expr.RecordAccess field, Clauses: [
                        {
                            Patterns: [AliasPattern alias], Guard: null, Body: Expr.Sequence
                            {
                                Items: [
                            Expr.Match { Pattern: Erlang.Pattern.Variable reversed, Value: Expr.Call reverse },
                            Expr.RecordUpdate { Value: Expr.Variable done, Fields: [{ Value: Expr.Variable replaced } final] } write]
                            }
                        },
                        { Patterns: [var wildcard], Guard: null, Body: Expr.Variable kept }]
                    }
                }]
                || !DistinctBindings(head, tail, state) || item.Name != head.Name || !IsEmptyListPattern(nil)
                || !TryReadPatternAlias(alias, out var list, out var shape) || shape is not Erlang.Pattern.List
                { Items: [var anyHead], Tail: { } anyTail } || !IsWildcard(anyHead) || !IsWildcard(anyTail)
                || !DistinctBindings(original, list, reversed) || !IsWildcard(wildcard)
                || !IsListReverse(reverse) || !MatchesVariables(reverse.Arguments, list)
                || !IsFoldField(
                    field,
                    original.Name,
                    write.Name,
                    write.Arity
                ) || final.Index != field.Index
                || done.Name != original.Name || replaced.Name != reversed.Name || kept.Name != original.Name
                || ReadFoldGuard(branches[^2].Guard) is not { } empty || empty.Access.Index != field.Index
                || !IsFoldField(
                    empty.Access,
                    state.Name,
                    field.Name,
                    field.Arity
                )
                || branches[^1].Guard is not Expr.Call { Function: AutoImportNames.IsList, Arguments: [Expr.RecordAccess check] } test
                || !owner.ResolvesErlangBif(test) || !IsFoldField(
                    check,
                    state.Name,
                    field.Name,
                    field.Arity
                )
                || check.Index != field.Index)
            {
                return false;
            }

            int width = field.Arity;
            var atoms = new SortedDictionary<Atom, Action<int>>(AtomDispatchOrder);
            var edges = new HashSet<Expr.Call>(ReferenceEqualityComparer.Instance);
            var indexes = new HashSet<int> { field.Index };
            var cons = new List<Action>();
            Atom? key = null;
            for (int i = 0; i < branches.Count; i++)
            {
                var branch = branches[i];
                if (branch.Body is not Expr.Sequence
                    {
                        Items: [.., Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable next, Value: Expr.RecordUpdate
                            { Value: Expr.Variable source, Fields: [var change] } update
                        }, Expr.Call recur]
                    } body
                    || !HasOrdinaryClosedTryTarget(recur) || recur.Function != function.Name || !edges.Add(recur)
                    || !MatchesVariables(recur.Arguments, tail, next) || source.Name != state.Name
                    || update.Name != field.Name || update.Arity != width)
                {
                    return false;
                }

                if (i < branches.Count - 2)
                {
                    if (branch.Patterns is not [Erlang.Pattern.Literal { Value: Atom symbol }] || body.Items.Count != 2
                        || !DistinctBindings(
                            head,
                            tail,
                            state,
                            next
                        ) || ReadFoldGuard(branch.Guard) is not { } guard
                        || !IsFoldField(
                            guard.Access,
                            state.Name,
                            field.Name,
                            width
                        ) || guard.Access.Index != change.Index
                        || !indexes.Add(change.Index) || change.Value is not Expr.Literal { Value: Atom constant }
                        || !atoms.TryAdd(
                            symbol,
                            miss =>
                        {
                            owner.EmitTuplePart(1, change.Index, 3);
                            owner.EmitAtomTest(
                                3,
                                guard.Empty.Name,
                                miss,
                                AtomTypeBits
                            );
                            EmitOwnedRecordHeap(width + 1, 2);
                            EmitFoldRecordSet(
                                width,
                                1,
                                1,
                                change.Index,
                                () => owner.LiteralOperand(constant)
                            );
                            EmitPreparedTail(recur, location);
                        }
                        ))
                    {
                        return false;
                    }

                    continue;
                }

                bool initial = i == branches.Count - 2;
                if (branch.Patterns is not [Erlang.Pattern.Tuple
                    { Items: [Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable value] }]
                    || key is not null && !key.Equals(tag) || body.Items.Count != (initial ? 3 : 4)
                    || change.Value is not Expr.Variable assigned || change.Index != field.Index
                    || body.Items[^3] is not Expr.Match
                    {
                        Pattern: Erlang.Pattern.Variable constructed,
                        Value: Expr.List { Items: [Expr.RecordConstruction { Wildcard: null } child], Tail: var rest }
                    }
                    || !DistinctBindings(
                        head,
                        tail,
                        state,
                        value,
                        constructed,
                        next
                    ) || assigned.Name != constructed.Name
                    || RecordExpressions.Create(child).Items is not [Expr.Literal kind, Expr.Variable data]
                    || data.Name != value.Name)
                {
                    return false;
                }

                key = tag;
                if (initial ? rest is not null : rest is not Expr.Variable suffix || body.Items[0] is not Expr.Match
                    { Pattern: Erlang.Pattern.Variable previous, Value: Expr.RecordAccess access }
                    || !DistinctBindings(
                        head,
                        tail,
                        state,
                        value,
                        constructed,
                        next,
                        previous
                    ) || previous.Name != suffix.Name
                    || !IsFoldField(
                        access,
                        state.Name,
                        field.Name,
                        width
                    ) || access.Index != field.Index)
                {
                    return false;
                }

                cons.Add(() =>
                {
                    EmitOwnedRecordHeap(3 + ConsHeapWords + width + 1, initial ? 3 : 4);
                    owner.EmitTupleHeader(XRegisterTag, 2, 2);
                    owner.LiteralOperand(kind.Value);
                    owner.Operand(XRegisterTag, 2);
                    EmitBranchCons(() => owner.Operand(XRegisterTag, 2), initial ? null : 3, 2);
                    EmitFoldRecordSet(
                        width,
                        1,
                        1,
                        field.Index,
                        () => owner.EmitTypedRegister(2, ConsTypeBits)
                    );
                    EmitPreparedTail(recur, location);
                });
            }

            if (key is null || !HasFreshFoldEntries(
                function,
                1,
                field.Name,
                width,
                edges,
                seed =>
                indexes.All(i => TryFoldSourceConstant(RecordExpressions.Create(seed).Items[i], out var literal)
                    && literal is Atom && (i != field.Index || literal.Equals(empty.Empty)))
            ))
            {
                return false;
            }

            int extend = Label();
            int scalar = Label();
            int end = Label();
            int unchanged = Label();
            int failed = Label();
            owner.EmitNonemptyList(0, end);
            owner.EmitListParts(
                0,
                XRegisterTag,
                2,
                XRegisterTag,
                0
            );
            owner.Op(IsTuple, LabelTag, scalar);
            owner.Operand(XRegisterTag, 2);
            EmitDetailRecordTest(
                2,
                2,
                key,
                failed,
                TupleTypeBits
            );
            owner.EmitTuplePart(2, 1, 2);
            owner.EmitTuplePart(1, field.Index, 3);
            owner.EmitAtomTest(
                3,
                empty.Empty.Name,
                extend,
                AtomTypeBits | ConsTypeBits
            );
            cons[0]();
            Mark(extend);
            cons[1]();
            Mark(scalar);
            var labels = atoms.Keys.Reverse().ToDictionary(name => name, _ => Label());
            owner.EmitMembershipSelect(2, failed, atoms.Keys.Select(name => ((Term)name, labels[name])));
            foreach (var (name, emit) in atoms.Reverse())
            {
                Mark(labels[name]);
                emit(failed);
            }

            Mark(end);
            owner.EmitNilTest(XRegisterTag, 0, failure);
            owner.EmitTuplePart(1, field.Index, 0);
            owner.EmitNonemptyList(0, unchanged);
            EmitFrameAllocation(2, 1);
            SaveOutgoingX(1, 0);
            EmitBranchCall(reverse, location);
            EmitOwnedRecordHeap(width + 1, 1);
            EmitFoldRecordSet(
                width,
                0,
                0,
                field.Index,
                () => owner.EmitTypedRegister(0, ConsTypeBits),
                YRegisterTag
            );
            owner.EmitFrameReturn(1);
            Mark(unchanged);
            owner.MoveToX0(XRegisterTag, 1);
            owner.instructions.WriteByte(Return);
            EmitBinaryCaseFailure(decision, failed, 2);

            return true;
        }
    }
}
