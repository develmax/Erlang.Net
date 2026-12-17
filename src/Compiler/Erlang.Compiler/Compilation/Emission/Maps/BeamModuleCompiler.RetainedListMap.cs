using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitRetainedListMap(FunctionDefinition function, int failure)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || function.IsInlineFailure
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.List
                        {
                            Tail: null, Items: [
                    Erlang.Pattern.Variable a, Erlang.Pattern.Variable b, Erlang.Pattern.Variable c]
                        }],
                        Body: Expr.Sequence
                        {
                            Items: [
                        Expr.Call activate,
                        Expr.Match { Pattern: Erlang.Pattern.Tuple result, Value: Expr.Call select } check,
                        Expr.Call { Arguments: [Expr.Variable first, Expr.Variable second] } apply,
                        Expr.Match { Pattern: Erlang.Pattern.Variable meta, Value: var initial },
                        Expr.Match
                            {
                                Pattern: Erlang.Pattern.Variable payload, Value: Expr.List
                                {
                                    Tail: null,
                                    Items: [Expr.Map { Base: null, Fields: var fields }]
                                }
                            },
                        Expr.Tuple { Items: [Expr.Literal tag, Expr.Tuple { Items: var returned }] }]
                        }
                    }]
                || !DistinctBindings(
                    a,
                    b,
                    c,
                    meta,
                    payload
                ) || !IndependentVariables(
                    result.Items,
                    a,
                    b,
                    c,
                    meta,
                    payload
                )
                || !MatchesVariables(returned, meta, payload) || !AttributeLiteral.TryNormalizeConstant(initial, out var constant)
                || !TryResolveOrdinaryCallTarget(activate, out _) || !TryResolveOrdinaryCallTarget(select, out _)
                || !TryResolveOrdinaryCallTarget(apply, out _) || activate.Arguments.Any(arg => arg is not Expr.Literal)
                || select.Arguments is not [Expr.Literal, ..] || select.Arguments.Count >= FirstReservedXRegister
                || first.Name == VariableScopeNames.Wildcard || second.Name == VariableScopeNames.Wildcard || first.Name == second.Name)
            {
                return false;
            }

            int left = FindAtomParameter(result.Items, first.Name);
            int right = FindAtomParameter(result.Items, second.Name);
            if (left < 0 || right <= left)
            {
                return false;
            }

            int saved = -1;
            int create = -1;
            Expr.Fun? closure = null;
            var literals = new List<(int Destination, Term Value)>();
            for (int i = 0; i < select.Arguments.Count; i++)
            {
                switch (select.Arguments[i])
                {
                    case Expr.Variable variable when variable.Name == c.Name && saved < 0:
                        saved = i;
                        break;
                    case Expr.Fun { SelfName: null } callback when closure is null && HasNoLiveCaptures(callback, [a, b, c]):
                        closure = callback;
                        create = i;
                        break;
                    case Expr.Literal literal:
                        literals.Add((i, literal.Value));
                        break;
                    default:
                        return false;
                }
            }

            if (saved < 0 || closure is null)
            {
                return false;
            }

            // Preserve the complete parameter list whenever a rebuilt argument
            // consists of its bindings in the same order, with a proper nil tail.
            var constructed = new List<(Term[] Prefix, int Slot)>();
            var entriesByKey = new SortedDictionary<Atom, (int Register, Term? Constant)>(Comparer<Atom>.Create(CompareAtoms));
            foreach (var field in fields)
            {
                if (field is not { Exact: false, Key: Expr.Literal { Value: Atom key } } || entriesByKey.ContainsKey(key))
                {
                    return false;
                }

                if (AttributeLiteral.TryNormalizeConstant(field.Value, out var literal))
                {
                    entriesByKey.Add(key, (-1, literal));
                }
                else if (field.Value is Expr.Tuple { Items: [_, .., var final] and var items }
                    && items.SkipLast(1).All(value => value is Expr.Literal))
                {
                    int slot = final switch
                    {
                        Expr.Variable variable when variable.Name == b.Name => 0,
                        Expr.List { Tail: null } copy when MatchesVariables(
                            copy.Items,
                            a,
                            b,
                            c
                        ) => 1,
                        _ => -1
                    };
                    if (slot < 0)
                    {
                        return false;
                    }

                    entriesByKey.Add(key, (constructed.Count, null));
                    constructed.Add((items.SkipLast(1).Cast<Expr.Literal>().Select(item => item.Value).ToArray(), slot));
                }
                else
                {
                    return false;
                }
            }

            if (constructed.Count >= FirstReservedXRegister || !constructed.Any(item => item.Slot == 0)
                || !constructed.Any(item => item.Slot == 1))
            {
                return false;
            }

            int invalid = Label();
            owner.EmitNonemptyList(0, failure);
            owner.Op(GetTail, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            owner.EmitNonemptyList(1, failure);
            owner.EmitListParts(
                1,
                XRegisterTag,
                2,
                XRegisterTag,
                1
            );
            owner.EmitNonemptyList(1, failure);
            owner.EmitListParts(
                1,
                XRegisterTag,
                3,
                XRegisterTag,
                1
            );
            owner.EmitNilTest(XRegisterTag, 1, failure);
            EmitFrameAllocation(4, 3);
            SaveOutgoingX(3, 0);
            SaveOutgoingX(2, 1);
            SaveOutgoingX(0, 2);
            owner.EmitIndependentCallMoves(activate.Arguments.Cast<Expr.Literal>().Select((literal, i) => (i, literal.Value)).ToList());
            var at = EmitBranchCall(activate, location);
            owner.EmitClosureAllocation(0, 0, 1);
            var previous = variables;
            variables = new Dictionary<string, int>(StringComparer.Ordinal);
            EmitGeneralClosure(closure, heapChecked: true, destination: create);
            variables = previous;
            ReloadOutgoingY(0, saved);
            foreach (int index in IndependentCallMoveOrder(literals.Count))
            {
                var (destination, literal) = literals[index];
                if (destination == 0)
                {
                    EmitRangeTrim(1, 2);
                }
                owner.EmitConstant(literal, destination);
            }
            at = EmitBranchCall(select, at);
            owner.EmitTupleCheck(0, result.Items.Count, invalid);
            owner.EmitTuplePart(0, left, 1);
            owner.EmitTuplePart(0, right, 0);
            owner.Op(Swap, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            EmitBranchCall(apply, at);
            EmitOwnedRecordHeap(constructed.Sum(item => item.Prefix.Length + 2), 0);
            for (int i = 0; i < constructed.Count; i++)
            {
                var (prefix, slot) = constructed[i];
                owner.EmitTupleHeader(XRegisterTag, prefix.Length + 1, i);
                foreach (var literal in prefix)
                {
                    owner.LiteralOperand(literal);
                }
                owner.Operand(YRegisterTag, slot);
            }
            owner.Op(PutMapAssoc, LabelTag, 0);
            owner.LiteralOperand(new MapTerm([]));
            owner.Operand(XRegisterTag, 0);
            owner.Operand(BeamWire.UnsignedTag, constructed.Count);
            owner.instructions.WriteByte(ExtendedListOperand);
            owner.Operand(BeamWire.UnsignedTag, entriesByKey.Count * 2);
            foreach (var (key, item) in entriesByKey)
            {
                owner.LiteralOperand(key);
                if (item.Constant is { } value)
                {
                    owner.LiteralOperand(value);
                }
                else
                {
                    owner.Operand(XRegisterTag, item.Register);
                }
            }

            EmitOwnedRecordHeap(ConsHeapWords + 6, 1);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 0);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(constant);
            owner.Operand(XRegisterTag, 0);
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(tag.Value);
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(2);
            EmitRowFailure(
                invalid,
                check,
                XRegisterTag,
                0
            );

            return true;
        }
    }
}
