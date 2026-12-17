using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitStrictOptionFold(FunctionDefinition function, int failure)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || function.Clauses is not [
                { Body: Expr.Call { Arguments: [_, Expr.RecordUpdate basis] } }, _, ..,
                {
                    Guard: null, Patterns: [Erlang.Pattern.List { Items: [], Tail: null } or Erlang.Pattern.Literal { Value: Nil },
                        Erlang.Pattern.Variable state], Body: Expr.Variable same
                }]
                || IsWildcard(state) || same.Name != state.Name || basis.Arity >= RecordUpdateArityLimit)
            {
                return false;
            }

            var rows = new SortedDictionary<Atom, (int Slot, Expr.Call Call, Expr.RecordUpdate Update)>(Comparer<Atom>.Create(CompareAtoms));
            foreach (var clause in function.Clauses.SkipLast(1))
            {
                if (clause is not { Guard: null, Body: Expr.Call { Arguments: [_, Expr.RecordUpdate update] } call }
                    || ReadStateOptionArm(clause, function, basis) is not { Type: 0 } arm || update.FailureSourceLine <= 0
                    || !rows.TryAdd(arm.Key, (arm.Slot, call, update)))
                {
                    return false;
                }
            }

            int last = owner.nextLabel + rows.Count;
            owner.EmitNonemptyList(0, last);
            owner.EmitListParts(
                0,
                XRegisterTag,
                2,
                XRegisterTag,
                3
            );
            owner.EmitTupleCheck(2, 2, failure);
            owner.EmitTuplePart(2, 0, 4);
            owner.EmitTuplePart(2, 1, 2);
            owner.EmitMembershipSelect(4, failure, rows.Keys.Select((key, i) => ((Term)key, last - i - 1)));
            int invalid = last + 1;
            foreach (var row in rows.Values.Reverse())
            {
                Mark(Label());
                owner.EmitRecordTest(
                    invalid++,
                    XRegisterTag,
                    1,
                    Term.A(row.Update.Name),
                    row.Update.Arity
                );
                EmitOwnedRecordHeap(row.Update.Arity + 1, 4);
                owner.Op(UpdateRecord, AtomTag, owner.Intern(ReuseRecordUpdateHint));
                owner.Operand(BeamWire.UnsignedTag, row.Update.Arity);
                owner.EmitTypedRegister(1, TupleTypeBits);
                owner.Operand(XRegisterTag, 1);
                owner.instructions.WriteByte(ExtendedListOperand);
                owner.Operand(BeamWire.UnsignedTag, 2);
                owner.Operand(BeamWire.UnsignedTag, row.Slot + 1);
                owner.Operand(XRegisterTag, 2);
                owner.MoveToX0(XRegisterTag, 3);
                EmitPreparedTail(row.Call, location);
            }
            Mark(Label());
            owner.EmitNilTest(XRegisterTag, 0, failure);
            owner.MoveToX0(XRegisterTag, 1);
            owner.instructions.WriteByte(Return);
            foreach (var row in rows.Values.Reverse())
            {
                Mark(Label());
                owner.EmitLine(new(row.Update.FailureSourceFile ?? location.File, row.Update.FailureSourceLine));
                owner.Op(BadRecord, XRegisterTag, 1);
            }

            return true;
        }

        private sealed record NestedComparison(
            Atom Record,
            int Width,
            int Column,
            int Size,
            int Index,
            bool Exchange
        );

        private bool TryEmitNestedComparisons(FunctionDefinition function, int failure)
        {
            if (recursiveClosure is not null || !CanUseEntryTypeFacts() || function.Arity != 3 || function.Clauses.Count < 3
                || owner.IsDeclaredNative((function.Name, 3)))
            {
                return false;
            }

            var rows = new SortedDictionary<Atom, NestedComparison>(Comparer<Atom>.Create(CompareAtoms));
            foreach (var clause in function.Clauses)
            {
                if (clause is not
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Variable input, Erlang.Pattern.Literal { Value: Atom key },
                        Erlang.Pattern.Tuple record], Body: Expr.Binary
                        {
                            Operator: ErlangOperators.LessOrEqual or ErlangOperators.GreaterOrEqual,
                            Left: Expr.Variable first, Right: Expr.Variable second
                        } compare
                    }
                    || ReadSingleTupleField(record) is not { Field: Erlang.Pattern.Tuple fields } outer
                    || !IndependentVariables(fields.Items, input) || IsWildcard(input)
                    || fields.Items.Where(item => !IsWildcard(item)).ToArray() is not [Erlang.Pattern.Variable field]
                    || !DistinctBindings(input, field) || input.Name != first.Name || field.Name != second.Name
                    || !rows.TryAdd(
                        key,
                        new(
                            outer.Tag,
                            record.Items.Count,
                            outer.Index,
                            fields.Items.Count,
                            FindAtomParameter(fields.Items, field.Name),
                            compare.Operator == ErlangOperators.LessOrEqual
                        )
                    ))
                {
                    return false;
                }
            }

            var keys = new HashSet<Atom>();
            if (!HasOnlyLocalCalls(
                function,
                3,
                (caller, call) =>
                {
                    if (call.Arguments is not [Expr.Variable value, Expr.Literal { Value: Atom tag }, _] || !rows.ContainsKey(tag)
                        || !caller.Clauses.Any(row => HasUnshadowedInvocation(row, call)
                            && row.Guard is Expr.Call { Function: AutoImportNames.IsInteger, Arguments: [Expr.Variable tested] } guard
                            && owner.ResolvesErlangBif(guard) && tested.Name == value.Name))
                    {
                        return false;
                    }
                    keys.Add(tag);

                    return true;
                }
            ) || !keys.SetEquals(rows.Keys))
            {
                return false;
            }

            int fallback = owner.nextLabel + rows.Count - 1;
            owner.EmitMembershipSelect(
                1,
                fallback,
                rows.Keys.Skip(1).Select((key, i) => ((Term)key, fallback - i - 1)),
                AtomTypeBits
            );
            foreach (var row in rows.Values.Reverse())
            {
                Mark(Label());
                owner.EmitRecordTest(
                    failure,
                    XRegisterTag,
                    2,
                    row.Record,
                    row.Width
                );
                owner.EmitTuplePart(2, row.Column, 3);
                owner.EmitTupleCheck(3, row.Size, failure);
                owner.EmitTuplePart(3, row.Index, 1);
                owner.Op(BifTwo, LabelTag, 0);
                owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, ErlangOperators.GreaterOrEqual, 2));
                if (row.Exchange)
                {
                    owner.Operand(XRegisterTag, 1);
                }
                owner.EmitTypedRegister(0, IntegerTypeBits);
                if (!row.Exchange)
                {
                    owner.Operand(XRegisterTag, 1);
                }
                owner.Operand(XRegisterTag, 0);
                owner.instructions.WriteByte(Return);
            }

            return true;
        }

        private bool TryEmitFlagProjection(FunctionDefinition function, int failure)
        {
            if (recursiveClosure is not null || !CanUseEntryTypeFacts() || function.Clauses is not [
                { Guard: null, Patterns: [Erlang.Pattern.Variable input, Erlang.Pattern.Tuple first], Body: Expr.Call call },
                { Guard: null, Patterns: [Erlang.Pattern.Variable, Erlang.Pattern.Tuple second], Body: Expr.Literal fallback }]
                || first.Items.Count != second.Items.Count || IsWildcard(input)
                || ReadSingleTupleField(second) is not { Field: Erlang.Pattern.Literal { Value: Atom b } } flag
                || first.Items[0] is not Erlang.Pattern.Literal tag || !tag.Value.Equals(flag.Tag)
                || first.Items[flag.Index] is not Erlang.Pattern.Literal { Value: Atom a } || CompareAtoms(a, b) <= 0
                || first.Items.Skip(1).Where((item, i) => !IsWildcard(item) && i + 1 != flag.Index).ToArray() is not [Erlang.Pattern.Variable data]
                || !DistinctBindings(input, data) || !MatchesVariables(call.Arguments, input, data) || !TryResolveOrdinaryCallTarget(call, out _))
            {
                return false;
            }

            int found = Label();
            int missing = Label();
            owner.EmitRecordTest(
                failure,
                XRegisterTag,
                1,
                flag.Tag,
                first.Items.Count
            );
            owner.EmitTuplePart(1, flag.Index, 2);
            owner.EmitMembershipSelect(2, failure, [(b, missing), (a, found)]);
            Mark(found);
            owner.EmitTuplePart(1, FindAtomParameter(first.Items, data.Name), 1);
            EmitPreparedTail(call, location);
            Mark(missing);
            owner.EmitLiteralReturn(fallback.Value);

            return true;
        }
    }
}
