using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // Separate disjoint atom and tuple rows, then share one extraction per
        // pair column. Keep X0 intact on every edge to the original fallback.
        private bool TryEmitTaggedListCalls(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                _, .., { Guard: null, Patterns: [Erlang.Pattern.Variable any], Body: Expr.Call fallback }
            ] || IsWildcard(any) || !MatchesVariables(fallback.Arguments, any)
                || !TryResolveOrdinaryCallTarget(fallback, out var onOther))
            {
                return false;
            }

            var atoms = new SortedDictionary<Atom, Term>(AtomDispatchOrder);
            var pairs = new SortedDictionary<Atom, (Term Parameter, Expr.Call Call)>(AtomDispatchOrder);
            var products = new SortedDictionary<int, (Atom Tag, int[] Fields, Expr.Call Call, Expr.Binary Append, Term Prefix)>();
            foreach (var row in function.Clauses.SkipLast(1))
            {
                if (row is not { Guard: null, Patterns: [var pattern] })
                {
                    return false;
                }
                if (pattern is Erlang.Pattern.Literal { Value: Atom name } && TryFoldSourceConstant(row.Body, out var result)
                    && atoms.TryAdd(name, result))
                {
                    continue;
                }
                if (ReadEventRecord(pattern) is not { Alias: null } record)
                {
                    return false;
                }
                if (record.Count == 2)
                {
                    if (row.Body is not Expr.Call
                        {
                            Arguments: [
                        var parameter, Expr.List { Items: [Expr.Variable value], Tail: null }
                    ]
                        } use || !record.Fields.ContainsKey(value.Name) || !TryFoldSourceConstant(parameter, out var first)
                        || !TryResolveOrdinaryCallTarget(use, out var module)
                        || !pairs.TryAdd(record.Tag, (first, use with { Module = module })))
                    {
                        return false;
                    }
                    continue;
                }
                if (record.Count < 3 || row.Body is not Expr.List
                    {
                        Items: [Expr.Binary { Operator: ErlangOperators.Append, Left: var prefix, Right: Expr.Call convert } append],
                        Tail: null
                    }
                    || convert.Arguments.Count is 0 or >= FirstReservedXRegister
                    || !TryResolveOrdinaryCallTarget(convert, out var target) || !TryFoldSourceConstant(prefix, out var literal))
                {
                    return false;
                }

                var fields = new List<int>();
                foreach (var argument in convert.Arguments)
                {
                    if (argument is not Expr.Variable field || !record.Fields.TryGetValue(field.Name, out int column))
                    {
                        return false;
                    }
                    fields.Add(column);
                }
                if (!products.TryAdd(record.Count, (record.Tag, fields.ToArray(), convert with { Module = target }, append, literal)))
                {
                    return false;
                }
            }

            if (atoms.Count < 2 || pairs.Count < 2 || products.Count == 0)
            {
                return false;
            }

            int nonTuple = Label();
            int missing = Label();
            int pair = Label();
            var widths = products.Reverse().Select(p => (Width: p.Key, p.Value, Entry: Label())).ToArray();
            owner.EmitTupleArityDispatch(missing, widths.Select(p => (p.Width, p.Entry)).Reverse().Prepend((2, pair)).ToArray(),
                typeFailure: nonTuple);
            foreach (var (_, product, entry) in widths)
            {
                Mark(entry);
                owner.EmitTuplePart(0, 0, 1);
                owner.EmitAtomTest(1, product.Tag.Name, missing);
                EmitFrameAllocation(1, 0);
                for (int i = product.Fields.Length - 1; i >= 0; i--)
                {
                    owner.EmitTuplePart(0, product.Fields[i], i);
                }
                var at = EmitBranchCall(product.Call, location);
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    1
                );
                owner.EmitConstant(product.Prefix, 0);
                owner.EmitArithmeticLine(product.Append.SourceLine, ref at);
                EmitAppend();
                EmitOwnedRecordHeap(ConsHeapWords, 1);
                EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 0);
                owner.EmitFrameReturn(0);
            }

            Mark(pair);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitTuplePart(0, 1, 2);
            var tagged = pairs.Reverse().Select(p => (p.Key, p.Value, Entry: Label())).ToArray();
            EmitAtomMatrixSelection(1, missing, tagged.Reverse().Select(p => (p.Key, p.Entry)));
            foreach (var (_, action, entry) in tagged)
            {
                Mark(entry);
                EmitOwnedRecordHeap(ConsHeapWords, 3);
                EmitBranchCons(() => owner.Operand(XRegisterTag, 2), null, 1);
                owner.EmitConstant(action.Parameter, 0);
                EmitRegisterTailTarget(action.Call, 2);
            }

            Mark(nonTuple);
            var simple = atoms.Reverse().Select(p => (p.Key, p.Value, Entry: Label())).ToArray();
            EmitAtomMatrixSelection(0, missing, simple.Reverse().Select(p => (p.Key, p.Entry)));
            foreach (var (_, value, entry) in simple)
            {
                Mark(entry);
                owner.EmitLiteralReturn(value);
            }
            Mark(missing);
            EmitRegisterTailTarget(fallback with { Module = onOther }, 1);

            return true;
        }
    }
}
