using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record CoveredTaggedPairGuard(
            string Source,
            int Arity,
            int Field,
            Atom Marker,
            Atom Fallback
        );

        private CoveredTaggedPairGuard? ReadCoveredTaggedPairGuard(Expr? guard)
        {
            if (guard is not Expr.GuardAlternatives
                {
                    Items: [
                        Expr.Binary
                    {
                        Operator: ErlangOperators.AndAlso,
                        Left: Expr.Binary { Left: Expr.Call measure } size,
                        Right: Expr.Binary
                        {
                            Operator: ErlangOperators.ExactEqual,
                            Left: Expr.Call
                            {
                                Arguments: [Expr.Literal { Value: Integer field }, Expr.Variable source]
                            } read,
                            Right: Expr.Literal { Value: Atom marker }
                        }
                    },
                        Expr.Binary
                    {
                        Operator: ErlangOperators.ExactEqual,
                        Left: Expr.Variable fallbackSource,
                        Right: Expr.Literal { Value: Atom fallback }
                    }
                    ]
                }
                || ReadTupleArityGuard(size) is not { Value: Expr.Variable measured, Arity: var arity }
                || !owner.ResolvesErlangBif(measure) || !IsElementGuardCall(read) || !owner.ResolvesErlangBif(read)
                || measured.Name != source.Name || fallbackSource.Name != source.Name
                || field.Value < 1 || field.Value > arity)
            {
                return null;
            }

            return new(
                source.Name,
                arity,
                (int)field.Value,
                marker,
                fallback
            );
        }

        private bool TryEmitCoveredTaggedPairGuard(CoveredTaggedPairGuard guard, int failure)
        {
            if (!variables.TryGetValue(guard.Source, out int slot))
            {
                return false;
            }

            // A guarded call-pair arm reads its bindings from the frame. The
            // producer call and the saved payload give the guard its own scratch.
            Load(slot);
            EmitGuardedTupleCheck(
                guard.Arity,
                guard.Field,
                guard.Marker,
                guard.Fallback,
                failure,
                elementRegister: 2
            );

            return true;
        }

        private bool TryEmitCoveredTaggedPairPattern(
            Pattern pattern,
            CoveredTaggedPairGuard guard,
            int carrier,
            int failure
        )
        {
            Pattern.Variable? binding = null;
            if (pattern is AliasPattern alias)
            {
                if (!TryReadPatternAlias(alias, out var paired, out pattern)
                    || paired.Name == VariableScopeNames.Wildcard || variables.ContainsKey(paired.Name)
                    || deferredPairMembers.ContainsKey(paired.Name))
                {
                    return false;
                }

                binding = paired;
            }

            if (pattern is not Pattern.Tuple tuple || !HasTupleTag(tuple, out Atom tag))
            {
                return false;
            }

            var bound = new HashSet<string>(StringComparer.Ordinal);
            int guardedField = -1;
            int literalField = -1;
            for (int index = 1; index < tuple.Items.Count; index++)
            {
                switch (tuple.Items[index])
                {
                    case global::Erlang.Pattern.Any or Pattern.Variable { Name: VariableScopeNames.Wildcard }:
                        break;
                    case Pattern.Variable fresh when bound.Add(fresh.Name) && !variables.ContainsKey(fresh.Name)
                        && !deferredPairMembers.ContainsKey(fresh.Name) && fresh.Name != binding?.Name:
                        if (fresh.Name == guard.Source)
                        {
                            guardedField = index;
                        }

                        break;
                    case Pattern.Literal { Value: Atom or Integer } when literalField < 0:
                        literalField = index;
                        break;
                    default:
                        return false;
                }
            }

            if (guardedField < 0 || literalField <= guardedField)
            {
                return false;
            }

            // The tag and arity check make field reads total. Only the literal
            // column can now reject, so the guard's field need not be read yet.
            owner.EmitRecordTest(
                failure,
                YRegisterTag,
                carrier,
                tag,
                tuple.Items.Count
            );
            owner.Op(GetTupleElement, YRegisterTag, carrier);
            owner.Operand(BeamWire.UnsignedTag, literalField);
            owner.Operand(XRegisterTag, 0);
            Pattern(
                tuple.Items[literalField],
                0,
                failure,
                valueTag: XRegisterTag
            );
            Pattern(
                tuple,
                carrier,
                failure,
                checkedShape: tuple,
                checkedTupleLiterals: [literalField]
            );
            if (binding is not null)
            {
                Pattern(binding, carrier, failure);
            }

            return true;
        }

        // A local producer may prove both the width and the set of tags.
        // An uncovered tag still needs the original pair for case_end.
        private bool TryEmitTaggedTransfer(FunctionDefinition function)
        {
            if (function.IsInlineFailure || !CanEmitClosedTryTuple(function) || owner.receiveScratchRegisters is not null
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: [
                    Pattern.Variable carrier, Pattern.Variable mode, Pattern.Variable input],
                        Body: Expr.Case
                        {
                            Value: Expr.Call producer, Clauses: [
                            {
                                Guard: null, Patterns: [Pattern.Tuple { Items: [Pattern.Literal { Value: Atom success }, Pattern.Variable payload] }],
                                Body: Expr.Call { Arguments: [Expr.Variable saved, Expr.Literal option, Expr.Variable forwarded] } next
                            },
                            {
                                Guard: null, Patterns: [Pattern.Tuple { Items: [Pattern.Literal { Value: Atom alternate }, Pattern.Variable other] }],
                                Body: Expr.Tuple { Items: [Expr.Literal returned, Expr.Variable preserved] }
                            }]
                        }
                    }]
                || !DistinctBindings(
                    carrier,
                    mode,
                    input,
                    payload
                ) || !DistinctBindings(
                    carrier,
                    mode,
                    input,
                    other
                )
                || success.Equals(alternate) || !alternate.Equals(returned.Value) || other.Name != preserved.Name
                || saved.Name != carrier.Name || forwarded.Name != payload.Name
                || !MatchesVariables(
                    producer.Arguments,
                    carrier,
                    mode,
                    input
                )
                || !BindColumnCall(ref producer) || producer.Module is not null
                || !BindColumnCall(ref next) || next.Module is not null
                || !entries.TryGetValue((next.Function, next.Arguments.Count), out int target))
            {
                return false;
            }

            var tags = new HashSet<Atom>();
            if (!HasTupleResult(
                [producer],
                2,
                requireAtomTag: true,
                tags
            )
                || !tags.Contains(success) || !tags.Contains(alternate))
            {
                return false;
            }

            EmitFrameAllocation(function.Arity, 1);
            SaveOutgoingX(0, 0);
            EmitBranchCall(producer, location);
            owner.EmitTuplePart(0, 0, 1);
            int unchanged = Label();
            int bad = 0;
            if (tags.Count == 2)
            {
                EmitColumnComparison(1, success, unchanged);
            }
            else
            {
                int selected = Label();
                bad = Label();
                owner.instructions.WriteByte(SelectValue);
                owner.EmitTypedRegister(1, AtomTypeBits);
                owner.EmitMembershipSelectTable(
                    bad,
                    new (Term Key, int Label)[] { (success, selected), (alternate, unchanged) }
                    .OrderBy(pair => pair.Key, MapExpressionKeyOrder).ToArray()
                );
                Mark(selected);
            }

            owner.EmitTuplePart(0, 1, 2);
            owner.EmitConstant(option.Value, 1);
            ReloadOutgoingY(0, 0);
            EmitTailLocal(owner.LocalCallTarget(next.Function, next.Arguments.Count, target), next.Arguments.Count, 1);
            Mark(unchanged);
            owner.EmitFrameReturn(1);
            if (bad != 0)
            {
                EmitBooleanCaseFailure(bad, null);
            }

            return true;
        }

        private bool TryEmitLiteralRecordTransfers(FunctionDefinition function)
        {
            if (function.IsInlineFailure || !CanEmitClosedTryTuple(function) || owner.receiveScratchRegisters is not null
                || function.Arity != 3 || function.Clauses is not [_, _, .., { Guard: null } last]
                || !IndependentVariables(last.Patterns) || last.Patterns[0] is not Pattern.Variable state
                || ReadTransfer(last, state) is not { } fallback)
            {
                return false;
            }

            var rows = new SortedDictionary<Atom, Action<int>>(Comparer<Atom>.Create(CompareAtoms));
            StateHead? common = null;
            int field = 0;
            foreach (var row in function.Clauses.SkipLast(1))
            {
                if (row.Guard is not null || ReadStateHead(row.Patterns[0]) is not { } head
                    || ReadSelectedRecordAlias(row.Patterns[0], head.Tag.Name, head.Width) is not
                    { Item: Pattern.Literal { Value: Atom selector } } match
                    || common is not null && (!head.Tag.Equals(common.Tag) || head.Width != common.Width || field != match.Field)
                    || ReadTransfer(row, head.Alias) is not { } emit || !rows.TryAdd(selector, emit))
                {
                    return false;
                }

                common = head;
                field = match.Field;
            }

            if (common is null)
            {
                return false;
            }

            int miss = Label();
            owner.EmitRecordTest(
                miss,
                XRegisterTag,
                0,
                common.Tag,
                common.Width
            );
            owner.EmitTuplePart(0, field, 3);
            var labels = rows.Keys.ToDictionary(tag => tag, _ => Label());
            owner.EmitMembershipSelect(3, miss, rows.Keys.Select(key => ((Term)key, labels[key])));
            foreach (var (key, emit) in rows.Reverse())
            {
                Mark(labels[key]);
                emit(miss);
            }

            Mark(miss);
            fallback(miss);

            return true;

            Action<int>? ReadTransfer(Clause row, Pattern.Variable alias)
            {
                if (row is not
                    {
                        Patterns: [_, var option, Pattern.Variable item],
                        Body: Expr.Call { Arguments: [Expr.Variable original, Expr.Literal action, Expr.Variable data, var rest] } call
                    }
                    || !DistinctBindings(alias, item) || alias.Name != original.Name || item.Name != data.Name
                    || !BindColumnCall(ref call) || call.Module is not null)
                {
                    return null;
                }

                bool cons = rest is Expr.List { Items: [Expr.Variable variable], Tail: null }
                    && option is Pattern.Variable parameter && !IsWildcard(parameter) && variable.Name == parameter.Name;
                if (option is not Erlang.Pattern.Literal && !IndependentVariables([option], alias, item)
                    || !cons && !IsNilExpression(rest))
                {
                    return null;
                }

                return miss =>
                {
                    if (option is Pattern.Literal expected)
                    {
                        EmitColumnComparison(1, expected.Value, miss);
                    }

                    if (cons)
                    {
                        EmitOwnedRecordHeap(2, 3);
                        owner.Op(PutList, XRegisterTag, 1);
                        owner.LiteralOperand(Nil.Value);
                        owner.Operand(XRegisterTag, 3);
                    }
                    else
                    {
                        owner.EmitConstant(Nil.Value, 3);
                    }

                    owner.EmitConstant(action.Value, 1);
                    EmitPreparedTail(call, location);
                };
            }
        }

        private bool HasCoveredTaggedCallPair(Expr.Case decision)
        {
            if (!owner.SsaTypeInferenceEnabled || owner.ModuleOptimizationDisabled
                || decision.Value is not Expr.Call { Module: not null, DynamicRemote: false }
                || decision.Clauses.All(clause => clause.Guard is null))
            {
                return false;
            }

            var covered = new Dictionary<Atom, bool>();
            foreach (Clause clause in decision.Clauses)
            {
                if (clause.Patterns is not [Pattern.Tuple { Items: [Pattern.Literal { Value: Atom tag }, var payload] }])
                {
                    return false;
                }

                // A tag must have a final irrefutable payload arm. It must not
                // need the original pair again if an earlier guard rejects.
                covered[tag] = clause.Guard is null && (payload is Pattern.Any
                    || payload is Pattern.Variable variable && (variable.Name == VariableScopeNames.Wildcard
                        || !variables.ContainsKey(variable.Name) && !deferredPairMembers.ContainsKey(variable.Name)));
            }

            return covered.Count > 1 && covered.Values.All(complete => complete);
        }
    }
}
