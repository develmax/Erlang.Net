using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private (int Position, Atom[] Excluded)? ReadTupleFieldExclusions(Expr guard, string item)
    {
        if (guard is not Expr.Binary { Operator: ErlangOperators.AndAlso } both
            || ReadComparison(both.Left) is not { } left || ReadComparison(both.Right) is not { } right
            || left.Position != right.Position || left.Key.Equals(right.Key))
        {
            return null;
        }

        var order = Comparer<Atom>.Create((first, second) => TermOrder.Compare(first, second, exact: true));

        return (left.Position, new[] { left.Key, right.Key }.Order(order).ToArray());

        (int Position, Atom Key)? ReadComparison(Expr expression)
        {
            if (expression is not Expr.Binary { Operator: ErlangOperators.ExactNotEqual } comparison)
            {
                return null;
            }

            var (source, literal) = comparison.Left is Expr.Call
                ? (comparison.Left, comparison.Right) : (comparison.Right, comparison.Left);
            if (literal is not Expr.Literal { Value: Atom key } || source is not Expr.Call
                {
                    Module: null or ErlangModuleNames.Module,
                    DynamicRemote: false,
                    Function: AutoImportNames.Element,
                    Arguments: [Expr.Literal { Value: Integer position }, Expr.Variable tuple]
                } element || tuple.Name != item || position.Value <= 0 || position.Value > int.MaxValue
                || !ResolvesErlangBif(element))
            {
                return null;
            }

            return ((int)position.Value, key);
        }
    }

    private bool HasMinimumTupleListInput(
        Expr source,
        Clause parent,
        Expr.ListComprehension comprehension,
        IReadOnlyDictionary<(string Name, int Arity), FunctionDefinition> localFunctions,
        int minimumArity
    )
    {
        return source is Expr.Variable binding
            ? HasDominatingListBinding(
                parent,
                comprehension,
                binding.Name,
                ReadBoundValue
            )
            : IsLocalTupleListCall(source);

        bool ReadBoundValue(Expr expression, HashSet<string> proven) => expression is Expr.Variable alias
            ? proven.Contains(alias.Name) : IsLocalTupleListCall(expression);

        bool IsLocalTupleListCall(Expr expression)
        {
            if (OnLoadFunction is not null || expression is not Expr.Call { Module: null, DynamicRemote: false } call
                || ResolvesErlangBif(call))
            {
                return false;
            }

            var signature = (call.Function, call.Arguments.Count);
            if (IsDeclaredNative(signature) || !localFunctions.TryGetValue(signature, out var producer))
            {
                return false;
            }

            bool provesTupleHead = false;

            return producer.Clauses.All(clause => IsTupleListResult(clause.Body, null)) && provesTupleHead;

            // A successful self call has a finite return derivation. Every terminal
            // path in that derivation must return nil or add a proven tuple head.
            bool IsTupleListResult(Expr result, (string Name, int Arity)? tupleAlias) => result switch
            {
                Expr.Block block => IsTupleListResult(block.Body, tupleAlias),
                Expr.Sequence { Items: [.., var final] } => IsTupleListResult(final, tupleAlias),
                Expr.Case choice => choice.Clauses.All(arm =>
                    IsTupleListResult(arm.Body, ReadMatchedTupleAlias(arm) ?? tupleAlias)),
                Expr.If choice => choice.Clauses.All(arm => IsTupleListResult(arm.Body, tupleAlias)),
                Expr.List list => list.Items.All(head => IsTupleHead(head, tupleAlias))
                    && (list.Tail is null || IsTupleListResult(list.Tail, tupleAlias)),
                Expr.Literal { Value: Nil } => true,
                Expr.Call { Module: null, DynamicRemote: false } recurse =>
                    recurse.Function == signature.Function && recurse.Arguments.Count == signature.Count,
                _ => false
            };

            bool IsTupleHead(Expr head, (string Name, int Arity)? tupleAlias)
            {
                bool tuple = head is Expr.Tuple construction && construction.Items.Count >= minimumArity
                    || head is Expr.Literal { Value: TupleTerm literal } && literal.Items.Count >= minimumArity
                    || head is Expr.Variable variable && tupleAlias is { } alias
                        && variable.Name == alias.Name && alias.Arity >= minimumArity;
                provesTupleHead |= tuple;

                return tuple;
            }

            // Core carrier reuse can replace a tuple constructor with the checked
            // alias on this arm. The same fact holds for a source-written alias.
            static (string Name, int Arity)? ReadMatchedTupleAlias(Clause arm) => arm.Patterns switch
            {
                [AliasPattern
                {
                    Left: Pattern.Variable { Name: not VariableScopeNames.Wildcard } alias,
                    Right: Pattern.Tuple tuple
                }] => (alias.Name, tuple.Items.Count),
                [AliasPattern
                {
                    Left: Pattern.Tuple tuple,
                    Right: Pattern.Variable { Name: not VariableScopeNames.Wildcard } alias
                }] =>
                    (alias.Name, tuple.Items.Count),
                _ => null
            };
        }
    }

    private sealed partial class GeneralEmitter
    {
        private bool TryEmitTupleMembershipFilter(FunctionDefinition function)
        {
            if (!owner.SsaTypeInferenceEnabled || owner.ModuleOptimizationDisabled || !function.IsRecursiveListMapper
                || function.IsStrictRecursiveListMapper || function.Arity != 1 || function.Clauses[0] is not
                {
                    Guard: null,
                    Patterns: [Pattern.List { Items: [Pattern.Tuple tuple] }],
                    Body: Expr.Case
                    {
                        Value: Expr.Call
                        {
                            Module: ListModuleNames.Module, Function: ListModuleNames.Member, DynamicRemote: false,
                            Arguments: [var needle, Expr.Variable list]
                        } test,
                        Clauses: [{ Body: Expr.List { Items: [Expr.Variable result], Tail: Expr.Call next } }, _, _]
                    }
                }
                || next.Function != function.Name || result.Name == list.Name || !TryFoldSourceConstant(needle, out var constant)
                || tuple.Items.Any(item => item is not Erlang.Pattern.Variable and not Erlang.Pattern.Any)
                || !entries.TryGetValue((function.Name, 1), out int entry))
            {
                return false;
            }

            var fields = new Dictionary<string, int>(StringComparer.Ordinal);
            for (int index = 0; index < tuple.Items.Count; index++)
            {
                if (tuple.Items[index] is Pattern.Variable variable && !IsWildcard(variable)
                    && !fields.TryAdd(variable.Name, index))
                {
                    return false;
                }
            }
            if (!fields.TryGetValue(result.Name, out int projected) || !fields.TryGetValue(list.Name, out int argument))
            {
                return false;
            }

            int empty = Label();
            int skip = Label();
            int rejected = Label();
            owner.EmitNonemptyList(0, empty);
            owner.EmitListParts(
                0,
                XRegisterTag,
                1,
                XRegisterTag,
                0
            );
            owner.EmitTupleCheck(1, tuple.Items.Count, skip);
            EmitFrameAllocation(2, 2);
            SaveOutgoingX(0, 1);
            EmitSavedTupleField(
                XRegisterTag,
                1,
                projected,
                0
            );
            owner.EmitTuplePart(1, argument, 1);
            owner.EmitConstant(constant, 0);
            var at = EmitBranchCall(test, location);

            // lists:member/2 can fail, but every normal return is boolean.
            // A malformed generator row skips the call and the frame.
            EmitColumnComparison(0, Term.A(ErlangBooleanAtoms.True), rejected);
            ReloadOutgoingY(1, 0);
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                1
            );
            EmitRangeTrim(1, 1);
            if (at != location)
            {
                owner.EmitLine(location);
            }
            owner.EmitRecursiveCons(entry, 1);

            Mark(rejected);
            ReloadOutgoingY(1, 0);
            EmitTailLocal(entry, 1, 2);
            Mark(skip);
            EmitRecursiveListMappingRejection(function, entry, rejectedRegister: 1);
            EmitRecursiveListMappingEnd(function, empty);

            return true;
        }

        private bool TryEmitProvenTupleListFilter(FunctionDefinition function)
        {
            if (TryEmitTupleMembershipFilter(function))
            {
                return true;
            }

            if (!function.HasProvenRecursiveTupleFilterInput || !function.IsRecursiveListMapper || function.Arity != 1
                || function.Clauses[0] is not
                {
                    Guard: { } guard,
                    Patterns: [Pattern.List { Items: [Pattern.Variable item] }],
                    Body: Expr.List { Items: [Expr.Variable kept] }
                } || kept.Name != item.Name || owner.ReadTupleFieldExclusions(guard, item.Name) is not { } plan
                || !entries.TryGetValue((function.Name, 1), out int entry))
            {
                return false;
            }

            int skip = Label();
            int keep = Label();
            int empty = Label();
            owner.EmitNonemptyList(0, empty);
            owner.EmitListParts(
                0,
                XRegisterTag,
                1,
                XRegisterTag,
                0
            );
            owner.EmitTuplePart(1, plan.Position - 1, 2);
            owner.EmitMembershipSelect(2, keep, plan.Excluded.Select(atom => ((Term)atom, skip)));

            Mark(skip);
            EmitRecursiveListMappingRejection(function, entry, rejectedRegister: 1);

            Mark(keep);
            EmitFrameAllocation(2, 1);
            owner.MoveRegister(
                XRegisterTag,
                1,
                YRegisterTag,
                0
            );
            owner.EmitRecursiveCons(entry, 1);
            EmitRecursiveListMappingEnd(function, empty);

            return true;
        }
    }
}
