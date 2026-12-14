using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record KeyedVariant(
            Expr.Case Choice,
            Expr.Call Lookup,
            Term Index,
            Atom Present,
            Atom Missing,
            Expr.Call Hit,
            Expr.Call Miss,
            int Width = 0,
            int Key = -1,
            int Output = -1,
            int Default = -1
        );

        private KeyedVariant? ReadKeyedVariant(FunctionDefinition function, Clause row, bool projected)
        {
            if (row is not
                {
                    Guard: null, Patterns: [Erlang.Pattern.List { Items: [var item], Tail: Erlang.Pattern.Variable tail },
                    Erlang.Pattern.Variable settings, Erlang.Pattern.Variable acc],
                    Body: Expr.Case
                    {
                        Value: Expr.Call { Arguments: [Expr.Variable selector, var index, Expr.Variable data] } lookup, Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom yes }, var pattern] }],
                            Body: Expr.Call
                            {
                                Module: null, DynamicRemote: false, Arguments: [Expr.Variable more, Expr.Variable options,
                                Expr.List { Items: [var result], Tail: Expr.Variable prior }]
                            } hit
                        },
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom no }],
                            Body: Expr.Call { Module: null, DynamicRemote: false, Arguments: [Expr.Variable rest, Expr.Variable original, var fallback] } miss
                        }]
                    } choice
                }
                || !DistinctBindings(tail, settings, acc) || !TryFoldSourceConstant(index, out var position)
                || !TryResolveOrdinaryCallTarget(lookup, out _) || hit.Function != function.Name || miss.Function != function.Name
                || data.Name != settings.Name || more.Name != tail.Name || options.Name != settings.Name || prior.Name != acc.Name
                || rest.Name != tail.Name || original.Name != settings.Name)
                return null;

            if (!projected)
            {
                if (item is not Erlang.Pattern.Variable key || pattern is not Erlang.Pattern.Variable value
                    || !DistinctBindings(
                        key,
                        tail,
                        settings,
                        acc,
                        value
                    ) || key.Name != selector.Name
                    || result is not Expr.Variable returned || returned.Name != value.Name
                    || fallback is not Expr.Variable keep || keep.Name != acc.Name)
                    return null;

                return new(
                    choice,
                    lookup,
                    position,
                    yes,
                    no,
                    hit,
                    miss
                );
            }

            if (item is not Erlang.Pattern.Tuple tuple || pattern is not Erlang.Pattern.Tuple
                {
                    Items: [Erlang.Pattern.Variable same, Erlang.Pattern.Variable payload]
                }
                || IsWildcard(payload) || !IndependentVariables(
                    tuple.Items,
                    tail,
                    settings,
                    acc,
                    payload
                ) || same.Name != selector.Name
                || result is not Expr.Tuple { Items: [Expr.Variable label, Expr.Variable found] } || found.Name != payload.Name
                || fallback is not Expr.List
                {
                    Items: [Expr.Tuple { Items: [Expr.Variable tag, Expr.Variable defaultValue] }],
                    Tail: Expr.Variable output
                } || label.Name != tag.Name || output.Name != acc.Name)
                return null;

            int keyIndex = Field(selector);
            int labelIndex = Field(label);
            int defaultIndex = Field(defaultValue);
            if (keyIndex < 0 || labelIndex < 0 || defaultIndex < 0)
                return null;

            return new(
                choice,
                lookup,
                position,
                yes,
                no,
                hit,
                miss,
                tuple.Items.Count,
                keyIndex,
                labelIndex,
                defaultIndex
            );

            int Field(Expr.Variable name) => Array.FindIndex(tuple.Items.ToArray(), element =>
                element is Erlang.Pattern.Variable v && !IsWildcard(v) && name.Name == v.Name);
        }

        // All loop edges consume one cell. Only proper, closed seeds can discharge
        // the nil check, tuple width check and singleton non-tuple branch.
        private Atom? ReadClosedVariantInput(FunctionDefinition function, KeyedVariant tuple, KeyedVariant plain)
        {
            Atom? sole = null;
            bool projected = false;
            bool proven = HasOnlyLocalCalls(
                function,
                function.Arity,
                (caller, call) =>
            {
                if (ReferenceEquals(call, tuple.Hit) || ReferenceEquals(call, tuple.Miss)
                    || ReferenceEquals(call, plain.Hit) || ReferenceEquals(call, plain.Miss))
                    return true;

                if (TryFoldSourceConstant(call.Arguments[0], out var direct))
                    return Seed(direct);

                if (call.Arguments[0] is not Expr.Variable name)
                    return false;

                foreach (var row in caller.Clauses)
                {
                    if (row.Body is not Expr.Sequence sequence || !HasUnshadowedInvocation(row, call))
                        continue;

                    foreach (var item in sequence.Items)
                    {
                        if (LocalFunctionEntries.Walk(item).Any(node => ReferenceEquals(node, call)))
                            return false;

                        if (item is Expr.Match { Pattern: Erlang.Pattern.Variable variable } match
                            && variable.Name == name.Name && !IsWildcard(variable) && TryFoldSourceConstant(match.Value, out var seed))
                            return Seed(seed);
                    }
                }

                return false;
            }
            );

            return proven && projected ? sole : null;

            bool Seed(Term list)
            {
                while (list is Cons cell)
                {
                    if (cell.Head is Atom scalar)
                    {
                        sole ??= scalar;
                        if (!sole.Equals(scalar))
                            return false;
                    }
                    else if (cell.Head is TupleTerm fields && fields.Items.Count == tuple.Width && fields.Items[tuple.Key] is Atom)
                        projected = true;
                    else
                        return false;

                    list = cell.Tail;
                }

                return list is Nil;
            }
        }

        private bool TryEmitClosedVariantFold(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || function.IsInlineFailure || owner.receiveScratchRegisters is not null
                || owner.IsDeclaredNative((function.Name, function.Arity)) || function.Clauses is not [
                {
                    Guard: null, Patterns: [var empty, Erlang.Pattern.Variable ignored, Erlang.Pattern.Variable seed],
                    Body: Expr.Variable end
                }, var first, var second]
                || !IsEmptyListPattern(empty) || !IndependentVariables([ignored], seed) || IsWildcard(seed) || end.Name != seed.Name
                || ReadKeyedVariant(function, first, true) is not { } tuple
                || ReadKeyedVariant(function, second, false) is not { } plain
                || ReadClosedVariantInput(function, tuple, plain) is not { } constant
                || !entries.TryGetValue((function.Name, function.Arity), out int entry))
                return false;

            int absent = Label();
            int scalar = Label();
            int unchanged = Label();
            int done = Label();
            int failedTuple = Label();
            int failedScalar = Label();
            owner.EmitNonemptyList(0, done);
            owner.EmitListParts(
                0,
                XRegisterTag,
                3,
                XRegisterTag,
                0
            );
            owner.Op(IsTuple, LabelTag, scalar);
            owner.EmitTypedRegister(3, AtomTypeBits | TupleTypeBits);
            EmitVariant(tuple, absent, failedTuple);
            Mark(scalar);
            EmitVariant(plain, unchanged, failedScalar);
            Mark(done);
            owner.MoveToX0(XRegisterTag, 2);
            owner.instructions.WriteByte(Return);
            EmitBooleanCaseFailure(failedTuple, CaseSourceLocation(tuple.Choice));
            EmitBooleanCaseFailure(failedScalar, CaseSourceLocation(plain.Choice));

            return true;

            void EmitVariant(KeyedVariant branch, int missing, int failure)
            {
                bool projected = branch.Width > 0;
                int baseSlot = projected ? 2 : 0;
                int frame = baseSlot + 3;
                EmitFrameAllocation(projected ? 4 : 3, frame);
                if (projected)
                    SaveOutgoingX(3, 1);

                SaveOutgoingX(0, baseSlot);
                SaveOutgoingX(2, baseSlot + 1);
                SaveOutgoingX(1, baseSlot + 2);
                if (projected)
                    SaveRequestField(3, branch.Key, 0);

                owner.MoveRegister(
                    XRegisterTag,
                    1,
                    XRegisterTag,
                    2
                );
                owner.EmitConstant(branch.Index, 1);
                if (projected)
                    ReloadOutgoingY(0, 0);
                else
                    owner.EmitConstant(constant, 0);

                EmitBranchCall(branch.Lookup, location);
                if (projected)
                    EmitSavedRecordField(1, branch.Output, 1);

                EmitProjectionTest(IsTuple, 0, missing);
                EmitDetailRecordTest(
                    0,
                    2,
                    branch.Present,
                    failure,
                    TupleTypeBits
                );
                if (projected)
                {
                    owner.EmitTuplePart(0, 1, 2);
                    EmitTupleArityGuard(2, 2, failure);
                    owner.EmitTuplePart(2, 0, 3);
                    owner.Op(ExactEqualTest, LabelTag, failure);
                    owner.Operand(XRegisterTag, 3);
                    owner.EmitTypedRegister(0, AtomTypeBits, registerTag: YRegisterTag);
                    EmitOwnedRecordHeap(3 + ConsHeapWords, 3);
                    owner.EmitTuplePart(2, 1, 0);
                }
                else
                {
                    EmitOwnedRecordHeap(ConsHeapWords, 1);
                    owner.EmitTuplePart(0, 1, 0);
                }

                Recur(true);
                Mark(missing);
                owner.Op(ExactEqualTest, LabelTag, failure);
                owner.Operand(XRegisterTag, 0);
                owner.LiteralOperand(branch.Missing);
                if (projected)
                {
                    EmitOwnedRecordHeap(3 + ConsHeapWords, 2);
                    EmitSavedRecordField(1, branch.Default, 0);
                }

                Recur(projected);

                void Recur(bool prepend)
                {
                    if (projected)
                        owner.EmitTagMatchTuple(0, (XRegisterTag, 1), (XRegisterTag, 0));

                    if (prepend)
                    {
                        owner.Op(PutList, XRegisterTag, 0);
                        owner.Operand(YRegisterTag, baseSlot + 1);
                        owner.Operand(XRegisterTag, 2);
                    }
                    else
                        ReloadOutgoingY(baseSlot + 1, 2);

                    ReloadOutgoingY(baseSlot + 2, 1);
                    ReloadOutgoingY(baseSlot, 0);
                    EmitTailLocal(owner.LocalCallTarget(function.Name, function.Arity, entry), function.Arity, frame);
                }
            }
        }
    }
}
