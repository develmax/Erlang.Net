using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // A local call with closed arguments may have a singleton normal
        // result. Respect first-match order, refusing unknown guards and
        // repeated bindings. This is never a proof that the call is pure.
        private Term? ReadClosedClauseResult(Expr.Call call)
        {
            if (!HasOrdinaryClosedTryTarget(call)
                || localFunctions[(call.Function, call.Arguments.Count)] is not { IsInlineFailure: false } target)
            {
                return null;
            }

            var values = new List<Term>();
            foreach (var argument in call.Arguments)
            {
                if (!TryFoldSourceConstant(argument, out var value) || value is not (Atom or Integer or Nil))
                {
                    return null;
                }
                values.Add(value);
            }

            foreach (var row in target.Clauses)
            {
                bool matches = true;
                var names = new HashSet<string>(StringComparer.Ordinal);
                for (int i = 0; i < values.Count; i++)
                {
                    switch (row.Patterns[i])
                    {
                        case Erlang.Pattern.Variable binding when IsWildcard(binding) || names.Add(binding.Name):
                            break;
                        case Erlang.Pattern.Literal literal:
                            matches &= values[i].Equals(literal.Value);
                            break;
                        default:
                            return null;
                    }
                }
                if (matches)
                {
                    return row.Guard is null && TryFoldSourceConstant(row.Body, out var literalResult)
                        ? literalResult
                        : null;
                }
            }

            return null;
        }

        // Reserve the closure before the call and keep it in Y0. If the only
        // call result is known, X0 is dead at the tuple heap check. The call
        // itself and its line remain, including any exception it may raise.
        private bool TryEmitKnownCallbackField(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || !CanUseEntryTypeFacts() || function.IsInlineFailure
                || function.Clauses is not [{ Guard: null, Patterns: [], Body: var expression }]
                || ReadProviderTuple(expression) is not { Items: var fields }
                || expression is Expr.RecordConstruction { Wildcard: not null })
            {
                return false;
            }

            Expr.FunctionReference? reference = null;
            int entry = 0;
            EntryCall? invoke = null;
            var values = new List<Term?>();
            foreach (var field in fields)
            {
                if (field is Expr.FunctionReference captured && reference is null && invoke is null
                    && entries.TryGetValue((captured.Name, captured.Arity), out entry))
                {
                    reference = captured;
                    values.Add(null);
                }
                else if (field is Expr.Call call && reference is not null && invoke is null
                    && ReadClosedClauseResult(call) is { } result && ReadEntryCall(call, []) is { } plan)
                {
                    invoke = plan;
                    values.Add(result);
                }
                else if (TryFoldSourceConstant(field, out var literal))
                {
                    values.Add(literal);
                }
                else
                {
                    return false;
                }
            }
            if (reference is null || invoke is null)
            {
                return false;
            }

            owner.Op(AllocateHeap, BeamWire.UnsignedTag, 1);
            owner.EmitClosureHeap(0, 0, 1);
            owner.EmitDeclaredFunctionReference(
                reference,
                entry,
                0,
                YRegisterTag
            );
            EmitEntryCall(invoke);
            EmitOwnedRecordHeap(values.Count + 1, 0);
            owner.EmitTupleHeader(XRegisterTag, values.Count);
            foreach (var operand in values)
            {
                if (operand is null)
                {
                    owner.Operand(YRegisterTag, 0);
                }
                else
                {
                    owner.LiteralOperand(operand);
                }
            }
            owner.EmitFrameReturn(1);

            return true;
        }
    }
}
