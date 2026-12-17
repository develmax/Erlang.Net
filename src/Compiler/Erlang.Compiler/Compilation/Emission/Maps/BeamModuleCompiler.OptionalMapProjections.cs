using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitOptionalMapProjection(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Guard: null, Patterns: [], Body: Expr.Case
                    {
                        Value: Expr.Call select, Clauses: [
                        {
                            Guard: null, Patterns: [var pattern], Body: Expr.Sequence
                            {
                                Items: [
                        Expr.Match { Pattern: Erlang.Pattern.Variable field, Value: Expr.Call source },
                        Expr.List { Items: [Expr.Map { Base: null } map], Tail: null }]
                            }
                        },
                        { Guard: null, Patterns: [var wildcard], Body: var fallback }]
                    }
                }]
                || IsWildcard(field) || !IsEffectWildcard(wildcard) || ReadClosedTuplePatternLiteral(pattern) is not { } key
                || ReadEntryCall(select, []) is not { } test || ReadEntryCall(source, []) is not { } load
                || !TryFoldSourceConstant(fallback, out var rejected))
            {
                return false;
            }

            var fields = new Dictionary<Atom, Term?>();
            Term[]? prefix = null;
            foreach (var binding in map.Fields)
            {
                if (binding is not { Exact: false, Key: Expr.Literal { Value: Atom name } } || fields.ContainsKey(name))
                {
                    return false;
                }

                if (TryFoldSourceConstant(binding.Value, out var constant))
                {
                    fields.Add(name, constant);
                }
                else if (prefix is null && binding.Value is Expr.Tuple
                {
                    Items: [..,
                        Expr.List { Items: [Expr.Variable item], Tail: null }]
                } tuple && item.Name == field.Name
                    && ReadConstantArguments(tuple.Items.SkipLast(1)) is { } initial)
                {
                    fields.Add(name, null);
                    prefix = initial;
                }
                else
                {
                    return false;
                }
            }

            if (prefix is null)
            {
                return false;
            }

            int reject = Label();
            EmitFrameAllocation(0, 0);
            EmitEntryCall(test);
            owner.Op(ExactEqualTest, LabelTag, reject);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(key);
            EmitEntryCall(load, CallLocation(select, location));
            EmitOwnedRecordHeap(ConsHeapWords + prefix.Length + 2, 1);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 0);
            owner.EmitTupleHeader(XRegisterTag, prefix.Length + 1);
            foreach (var constant in prefix)
            {
                owner.LiteralOperand(constant);
            }

            owner.Operand(XRegisterTag, 0);
            owner.EmitComputedMapFields(fields);
            EmitOwnedRecordHeap(ConsHeapWords, 1);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 0);
            owner.EmitFrameReturn(0);
            Mark(reject);
            owner.EmitConstant(rejected, 0);
            owner.EmitFrameReturn(0);

            return true;
        }

        private bool TryEmitNestedOptionLookup(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [{ Guard: null, Patterns: [], Body: var body }])
            {
                return false;
            }

            var constants = new Dictionary<string, Term>(StringComparer.Ordinal);
            if (body is Expr.Sequence { Items: [.., var last] } sequence)
            {
                if (!AddLiteralBindings(sequence.Items.SkipLast(1), constants, new(StringComparer.Ordinal)))
                {
                    return false;
                }

                body = last;
            }

            if (body is not Expr.Case
                {
                    Value: Expr.Call query, Clauses: [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Tuple
                        {
                            Items: [
                        Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Literal { Value: Atom first }]
                        }], Body: var left
                    },
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Tuple
                        {
                            Items: [
                        Erlang.Pattern.Literal { Value: Atom again }, Erlang.Pattern.Literal { Value: Atom second }]
                        }], Body: var right
                    },
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom atom }],
                        Body: Expr.Case
                        {
                            Value: Expr.Call nested, Clauses: [
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom inner }, var field] }],
                                Body: var found
                            },
                            { Guard: null, Patterns: [var skip], Body: var absent }]
                        }
                    }]
                } choice
                || !IsEffectWildcard(field) || !IsEffectWildcard(skip) || tag.Name != again.Name || first.Name == second.Name
                || ReadEntryCall(query, []) is not { } test || ReadEntryCall(nested, []) is not { } probe
                || ReadSequenceConstant(left, constants) is not { } value || ReadSequenceConstant(right, constants) is not { } other
                || ReadSequenceConstant(found, constants) is not { } selected || ReadSequenceConstant(absent, constants) is not { } fallback
                || TermOrder.Compare(other, fallback, exact: true) != 0)
            {
                return false;
            }

            int primary = Label();
            int check = Label();
            int reject = Label();
            int bad = Label();
            EmitFrameAllocation(0, 0);
            EmitEntryCall(test);
            EmitCheckedPairSelector(tag, check, bad);
            owner.EmitTuplePart(0, 1, 1);
            var table = new[] { (first, primary), (second, reject) };
            EmitAtomMatrixSelection(1, bad, table.OrderBy(pair => pair.Item1, AtomDispatchOrder));
            Mark(primary);
            owner.EmitConstant(value, 0);
            owner.EmitFrameReturn(0);
            Mark(check);
            owner.EmitAtomTest(0, atom.Name, bad);
            EmitEntryCall(probe, CallLocation(query, location));
            owner.EmitRecordTest(
                reject,
                XRegisterTag,
                0,
                inner,
                2
            );
            owner.EmitConstant(selected, 0);
            owner.EmitFrameReturn(0);
            Mark(reject);
            owner.EmitConstant(other, 0);
            owner.EmitFrameReturn(0);
            EmitBooleanCaseFailure(bad, CaseSourceLocation(choice));

            return true;
        }
    }
}
