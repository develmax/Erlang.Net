using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // A local function reference requires a heap allocation, but does not
        // retain the previous map result across a call. Split allocation at
        // put_map_assoc and carry only the completed value as an X root.
        private bool TryEmitNestedFunctionMap(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure
                || function.Clauses is not [{ Guard: null, Patterns: [], Body: Expr.Map { Base: null } map }])
            {
                return false;
            }

            var fields = new Dictionary<Atom, (Term? Constant, int Register)>();
            var prefix = new List<Term>();
            SavedFunctionMap? child = null;
            Expr.FunctionReference? sibling = null;
            int target = 0;
            foreach (var field in map.Fields)
            {
                if (field is not { Exact: false, Key: Expr.Literal { Value: Atom key } } || fields.ContainsKey(key))
                {
                    return false;
                }

                if (TryFoldSourceConstant(field.Value, out var constant))
                {
                    fields.Add(key, (constant, 0));
                }
                else if (child is null && field.Value is Expr.List { Items: [.., var last], Tail: null } items
                    && ReadSavedFunctionMap(last) is { } nested)
                {
                    foreach (var expression in items.Items.SkipLast(1))
                    {
                        if (!TryFoldSourceConstant(expression, out var value))
                        {
                            return false;
                        }

                        prefix.Add(value);
                    }

                    fields.Add(key, (null, 0));
                    child = nested;
                }
                else if (child is not null && sibling is null && field.Value is Expr.FunctionReference reference
                    && entries.TryGetValue((reference.Name, reference.Arity), out target))
                {
                    fields.Add(key, (null, 1));
                    sibling = reference;
                }
                else
                {
                    return false;
                }
            }

            if (child is null || sibling is null)
            {
                return false;
            }

            owner.EmitClosureAllocation(child.Words, 0, 1);
            owner.EmitDeclaredFunctionReference(child.Reference, child.Entry, 0);
            owner.EmitFunctionContainer(child.Steps, 0);
            EmitNewColumnMap(
                XRegisterTag,
                0,
                1,
                child.Fields.Select(field => (field.Key, field.Value, 0))
            );

            // An unobserved pure cons chain may sink past construction of
            // a sibling closure. Both results are live at the outer map.
            owner.EmitClosureAllocation((prefix.Count + 1) * ConsHeapWords, 1, 1);
            owner.EmitDeclaredFunctionReference(sibling, target, 1);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 0);
            for (int i = prefix.Count - 1; i >= 0; i--)
            {
                EmitBranchCons(() => owner.LiteralOperand(prefix[i]), 0, 0);
            }

            EmitNewColumnMap(
                XRegisterTag,
                0,
                2,
                fields.Select(field => (field.Key, field.Value.Constant, field.Value.Register))
            );
            owner.instructions.WriteByte(Return);

            return true;
        }

        // Retain the selector input on both edges. Sink the single projected
        // payload past the heap test so the collector sees only the pair.
        private bool TryEmitRetainedTaggedConstruction(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Variable input],
                        Body: Expr.Case
                        {
                            Value: Expr.Call read,
                            Clauses: [
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Tuple
                                {
                                    Items: [Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable payload]
                                }],
                                Body: Expr.Call tail
                            },
                            { Guard: null, Patterns: [var any], Body: Expr.Variable returned }
                            ]
                        }
                    }
                ]
                || !DistinctBindings(input, payload) || returned.Name != input.Name || !IsWildcard(any)
                || tail.Arguments.Count >= FirstReservedXRegister || read.Arguments.Count >= FirstReservedXRegister
                || ReadEntryCall(read, [input.Name]) is not { } query
                || !TryResolveOrdinaryCallTarget(tail, out var module)
                || tail.Arguments.SelectMany(LocalFunctionEntries.Walk).OfType<Expr.Variable>()
                    .Count(variable => variable.Name == payload.Name) != 1
                || ReadCallArgumentConstructions(
                    tail.Arguments,
                    -1,
                    new Dictionary<string, int> { [input.Name] = 0 },
                    inputs: new Dictionary<string, int> { [payload.Name] = 0 }
                ) is not { Live: 1 } plan)
            {
                return false;
            }

            int fallback = Label();
            EmitFrameAllocation(1, 1);
            SaveOutgoingX(0, 0);
            EmitEntryCallArguments(query);
            var at = EmitBranchCall(read with
            {
                Module = query.Module
            }, location);
            EmitDetailRecordTest(
                0,
                2,
                tag,
                fallback
            );
            EmitOwnedRecordHeap(plan.Constructions.Sum(item => item.HeapWords), 1);
            owner.EmitTuplePart(0, 1, 0);
            EmitCallArgumentConstructions(plan, -1, heapChecked: true);
            EmitPreparedFrameTail(new EntryCall(
                tail,
                module,
                [],
                []
            ), at, 1);
            Mark(fallback);
            ReloadOutgoingY(0, 0);
            owner.EmitFrameReturn(1);

            return true;
        }
    }
}
