using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record NestedRelay(
            Atom? Tag,
            Atom Outer,
            Atom Key,
            Atom? Extra,
            Erlang.Pattern.Variable Payload,
            Erlang.Pattern.Variable Context,
            Expr.Match? Match,
            Expr.Call Tail,
            HashSet<string> Bound
        );

        // A leading pair discriminator permits sharing the outer tuple
        // tests. Only a miss on the additional map key may enter the
        // shorter same-tag row. The generic pair remains a separate row.
        private NestedRelay? ReadNestedRelay(Clause row, int width, bool plain)
        {
            if (row.Patterns is not [
                    Erlang.Pattern.Variable source,
                    Erlang.Pattern.Tuple { Items: [var head, Erlang.Pattern.Variable payload] },
                    AliasPattern alias
                ]
                || !TryReadPatternAlias(alias, out var context, out var shape)
                || shape is not MapPattern
                {
                    Fields: [
                    { Key: Expr.Literal { Value: Atom outer }, Value: MapPattern nested }
                ]
                }
                || ReadProjectedMapColumns(nested, width) is not { } columns
                || !DistinctBindings(source, payload, context))
            {
                return null;
            }

            var bound = new HashSet<string>(StringComparer.Ordinal) { source.Name, payload.Name, context.Name };
            if (columns.Keys.Any(name => name == VariableScopeNames.Wildcard || !bound.Add(name)))
            {
                return null;
            }

            Expr body = row.Body;
            Expr.Match? match = null;
            Atom? tag = null;
            if (plain)
            {
                if (head is not Erlang.Pattern.Variable left || IsWildcard(left) || !bound.Add(left.Name)
                    || row.Guard is not Expr.Binary { Operator: ErlangOperators.AndAlso, Left: var a, Right: var b }
                    || !IsPairOfListTests(
                        a,
                        b,
                        left,
                        payload
                    ))
                {
                    return null;
                }
            }
            else if (head is Erlang.Pattern.Literal { Value: Atom literal } && row.Guard is null
                && body is Expr.Sequence { Items: [Expr.Match assigned, var tail] })
            {
                tag = literal;
                match = assigned;
                body = tail;
            }
            else
            {
                return null;
            }

            if (body is not Expr.Call
                {
                    Arguments: [
                    Expr.Variable from, Expr.Variable key, Expr.Variable first, Expr.Variable second, Expr.Variable input
                ]
                } transfer
                || !HasOrdinaryClosedTryTarget(transfer) || source.Name != from.Name || input.Name != context.Name
                || !columns.TryGetValue(key.Name, out var required))
            {
                return null;
            }

            Atom? extra = null;
            if (plain)
            {
                if (head is not Erlang.Pattern.Variable left || first.Name != left.Name || second.Name != payload.Name)
                {
                    return null;
                }
            }
            else if (width == 2)
            {
                if (match?.Pattern is not Erlang.Pattern.Variable result || IsWildcard(result) || bound.Contains(result.Name)
                    || second.Name != result.Name || !columns.TryGetValue(first.Name, out extra) || required.Equals(extra))
                {
                    return null;
                }
            }
            else if (match?.Pattern is not Erlang.Pattern.Tuple
            {
                Items: [Erlang.Pattern.Variable x, Erlang.Pattern.Variable y]
            }
                || !DistinctBindings(x, y) || bound.Contains(x.Name) || bound.Contains(y.Name)
                || x.Name != first.Name || y.Name != second.Name)
            {
                return null;
            }

            return new(
                tag,
                outer,
                required,
                extra,
                payload,
                context,
                match,
                transfer,
                bound
            );
        }

        private static (Atom Probe, Atom First, Atom? Second, Expr Other)? ReadRelayColumns(NestedRelay row, int count)
        {
            if (row.Match?.Value is not Expr.Case
                {
                    Value: Expr.Variable input, Clauses: [
                    { Guard: null, Patterns: [MapPattern map], Body: var selected },
                    { Guard: null, Patterns: [var fallback], Body: var other }
                    ]
                }
                || input.Name != row.Payload.Name || !IsEffectWildcard(fallback)
                || ReadProjectedMapColumns(map, count + 1) is not { } columns
                || columns.Keys.Any(row.Bound.Contains)
                || !columns.TryGetValue(VariableScopeNames.Wildcard, out var probe))
            {
                return null;
            }

            if (count == 1 && selected is Expr.Variable projected && projected.Name != VariableScopeNames.Wildcard
                && columns.TryGetValue(projected.Name, out var single)
                && other is Expr.Variable original && original.Name == input.Name)
            {
                return (probe, single, null, other);
            }

            return count == 2 && selected is Expr.Tuple { Items: [Expr.Variable first, Expr.Variable second] }
                && first.Name != second.Name && first.Name != VariableScopeNames.Wildcard && second.Name != VariableScopeNames.Wildcard
                && columns.TryGetValue(first.Name, out var a) && columns.TryGetValue(second.Name, out var b)
                ? (probe, a, b, other) : null;
        }

        private bool TryEmitNestedMapRelays(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || function.Clauses is not
                [
                    var first, var second, var third,
                { Guard: null, Patterns.Count: 3, Body: var fallback } last
                ]
                || !HasUnconditionalParameters(last) || !AttributeLiteral.TryNormalizeConstant(fallback, out Term result)
                || ReadNestedRelay(first, 2, false) is not { Tag: { } tag, Extra: { } extra } full
                || ReadNestedRelay(second, 1, false) is not { } shortRow
                || ReadNestedRelay(third, 1, true) is not { } plain
                || !tag.Equals(shortRow.Tag) || !full.Outer.Equals(shortRow.Outer) || !full.Key.Equals(shortRow.Key)
                || ReadRelayColumns(full, 1) is not { } single
                || ReadRelayColumns(shortRow, 2) is not { Second: { } lastKey, Other: Expr.Case decision } pair
                || ReadProtectedArityPlan(
                    decision,
                    shortRow.Payload,
                    shortRow.Context,
                    shortRow.Bound
                ) is not { } plan)
            {
                return false;
            }

            int pass = Label();
            int shorter = Label();
            int recover = Label();
            int join = Label();
            int generic = Label();
            int miss = Label();
            int invalid = Label();
            EmitTupleShapeTest(
                XRegisterTag,
                1,
                2,
                miss
            );
            owner.EmitTuplePart(1, 0, 3);
            owner.EmitTuplePart(1, 1, 1);
            owner.EmitAtomTest(3, tag.Name, generic);
            EmitMapTypeTest(2, miss);
            EmitKnownMapFields(
                XRegisterTag,
                2,
                generic,
                (full.Outer, XRegisterTag, 4)
            );
            EmitMapTypeTest(4, generic);
            EmitKnownMapFields(
                XRegisterTag,
                4,
                generic,
                (full.Key, XRegisterTag, 5)
            );
            EmitKnownMapFields(
                XRegisterTag,
                4,
                shorter,
                (extra, XRegisterTag, 3)
            );
            EmitMapTypeTest(1, pass);
            RequireKey(
                XRegisterTag,
                1,
                single.Probe,
                pass
            );
            EmitKnownMapFields(
                XRegisterTag,
                1,
                pass,
                (single.First, XRegisterTag, 4)
            );
            owner.MoveRegister(
                XRegisterTag,
                4,
                XRegisterTag,
                1
            );
            Mark(pass);
            owner.EmitOrderedTailMoves([(1, 5), (2, 3), (3, 1), (4, 2)], []);
            EmitRegisterTailTarget(full.Tail, 5);

            // Only the protected alternative needs a frame. The other
            // paths retain their arguments in X registers throughout.
            Mark(shorter);
            EmitFrameAllocation(6, 6);
            EmitFrameInitialization(5, 6, 0);
            SaveOutgoingX(5, 1);
            SaveOutgoingX(1, 2);
            SaveOutgoingX(2, 3);
            SaveOutgoingX(0, 4);
            EmitMapTypeTest(1, recover);
            EmitKnownMapFields(
                XRegisterTag,
                1,
                recover,
                (pair.First, XRegisterTag, 1),
                (lastKey, XRegisterTag, 0)
            );
            RequireKey(
                YRegisterTag,
                2,
                pair.Probe,
                recover
            );
            EmitOwnedRecordHeap(3, 2);
            owner.EmitTagMatchTuple(0, (XRegisterTag, 1), (XRegisterTag, 0));
            JumpTo(join);
            Mark(recover);
            EmitProtectedArityPlan(
                plan,
                2,
                2,
                0,
                5,
                join,
                invalid
            );
            Mark(join);
            owner.EmitTuplePart(0, 0, 2);
            owner.EmitTuplePart(0, 1, 3);
            ReloadOutgoingY(1, 1);
            ReloadOutgoingY(3, 4);
            owner.MoveToX0(YRegisterTag, 4);
            EmitProtectedProjectionTail(shortRow.Tail, 6, location);

            Mark(generic);
            EmitMapTypeTest(2, miss);
            EmitKnownMapFields(
                XRegisterTag,
                2,
                miss,
                (plain.Outer, XRegisterTag, 4)
            );
            EmitMapTypeTest(4, miss);
            EmitKnownMapFields(
                XRegisterTag,
                4,
                miss,
                (plain.Key, XRegisterTag, 4)
            );
            EmitProjectionTest(IsList, 3, miss);
            EmitProjectionTest(IsList, 1, miss);
            owner.EmitOrderedTailMoves([(1, 4), (2, 3), (3, 1), (4, 2)], []);
            EmitRegisterTailTarget(plain.Tail, 5);
            Mark(miss);
            owner.EmitLiteralReturn(result);
            Mark(invalid);
            EmitCaseEnd(CaseSourceLocation(plan.Decision));

            return true;

            void RequireKey(
                int registerTag,
                int register,
                Atom key,
                int failure
            )
            {
                owner.Op(HasMapFields, LabelTag, failure);
                owner.Operand(registerTag, register);
                owner.instructions.WriteByte(ExtendedListOperand);
                owner.Operand(BeamWire.UnsignedTag, 1);
                owner.LiteralOperand(key);
            }
        }
    }
}
