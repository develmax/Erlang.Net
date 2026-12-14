using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // A tagged list is unpacked into a run of live slots. Its first
        // element is consumed before the first call and needs no stack slot.
        // Recycle the input slots as the result fields become live.
        private bool TryEmitTaggedListProducts(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable value, Erlang.Pattern.Variable context],
                    Body: Expr.Sequence
                    {
                        Items: [
                    Expr.Match { Pattern: Erlang.Pattern.Variable saved, Value: var initializer },
                    Expr.Match
                        {
                            Pattern: Erlang.Pattern.Tuple
                            {
                                Items: [Erlang.Pattern.Literal { Value: Atom tag },
                        Erlang.Pattern.List { Tail: null, Items: var fields }]
                            },
                            Value: Expr.Call { Arguments: [Expr.Variable input, Expr.Variable key, var options] } query
                        } match,
                    Expr.Match { Pattern: Erlang.Pattern.Variable first, Value: Expr.Call convert },
                    var expression]
                    }
                }]
                || !DistinctBindings(
                    value,
                    context,
                    saved,
                    first
                )
                || !IndependentVariables(
                    fields,
                    value,
                    context,
                    saved,
                    first
                ) || fields.Any(IsWildcard)
                || input.Name != value.Name || key.Name != saved.Name || !IsDirectExternal(query)
                || !TryFoldSourceConstant(initializer, out var seed) || !TryFoldSourceConstant(options, out var config)
                || (expression is Expr.RecordConstruction record ? RecordExpressions.Create(record) : expression)
                    is not Expr.Tuple
                    {
                        Items: [Expr.Literal product, Expr.Variable leading,
                        Expr.Call { Arguments: [var mode, Expr.Variable data, Expr.Variable a] } read,
                        Expr.Call lookup, .., Expr.Call { Arguments: [Expr.Variable final, var defaultArg] } finish] results
                    }
                || fields is not [Erlang.Pattern.Variable f0, Erlang.Pattern.Variable f1, Erlang.Pattern.Variable f2,
                    _, .., Erlang.Pattern.Variable last]
                || results.Count != fields.Count + 1 || fields.Count >= FirstReservedXRegister
                || leading.Name != first.Name || !MatchesVariables(convert.Arguments, f0)
                || data.Name != f1.Name || a.Name != context.Name || !TryFoldSourceConstant(mode, out var selected)
                || !MatchesVariables(
                    lookup.Arguments,
                    f2,
                    first,
                    context
                )
                || final.Name != last.Name || !TryFoldSourceConstant(defaultArg, out var fallback)
                || !HasOrdinaryClosedTryTarget(convert) || !HasOrdinaryClosedTryTarget(read)
                || !HasOrdinaryClosedTryTarget(lookup)
                || !HasOrdinaryClosedTryTarget(finish))
            {
                return false;
            }

            var middle = new List<Expr.Call>();
            for (int i = 3; i < fields.Count - 1; i++)
            {
                if (results[i + 1] is not Expr.Call step || !HasOrdinaryClosedTryTarget(step)
                    || !MatchesVariables(step.Arguments, (Erlang.Pattern.Variable)fields[i], context))
                {
                    return false;
                }

                middle.Add(step);
            }

            int invalid = Label();
            int environment = fields.Count - 1;
            int converted = environment - 1;
            int decoded = environment - 2;
            EmitGeneralFrame(2, 1, fields.Count);
            SaveOutgoingX(1, environment);
            owner.EmitConstant(config, 2);
            owner.EmitConstant(seed, 1);
            var at = EmitBranchCall(query, location);
            EmitDetailRecordTest(
                0,
                2,
                tag,
                invalid
            );
            owner.EmitTuplePart(0, 1, 1);
            for (int i = 0; i < fields.Count; i++)
            {
                EmitProjectionTest(IsNonemptyList, 1, invalid);
                owner.Op(GetList, XRegisterTag, 1);
                owner.Operand(i == 0 ? XRegisterTag : YRegisterTag, i == 0 ? 2 : fields.Count - i - 1);
                owner.Operand(XRegisterTag, 1);
            }

            EmitProjectionTest(IsNil, 1, invalid);
            owner.MoveToX0(XRegisterTag, 2);
            at = EmitBranchCall(convert, at);
            ReloadOutgoingY(converted, 1);
            SaveOutgoingX(0, converted);
            ReloadOutgoingY(environment, 2);
            owner.EmitConstant(selected, 0);
            at = EmitBranchCall(read, at);
            ReloadOutgoingY(decoded, 3);
            ReloadOutgoingY(converted, 1);
            SaveOutgoingX(0, decoded);
            ReloadOutgoingY(environment, 2);
            owner.MoveToX0(XRegisterTag, 3);
            at = EmitBranchCall(lookup, at);
            var outputs = new List<int> { converted, decoded };
            for (int i = 0; i < middle.Count; i++)
            {
                int slot = middle.Count - i;
                bool release = i == middle.Count - 1;
                int result = release ? environment : slot;
                ReloadOutgoingY(slot, 2);
                ReloadOutgoingY(environment, 1);
                SaveOutgoingX(0, result);
                outputs.Add(result);
                if (release)
                {
                    owner.EmitSlotKills([slot]);
                }

                owner.MoveToX0(XRegisterTag, 2);
                at = EmitBranchCall(middle[i], at);
            }

            SaveOutgoingX(0, 1);
            outputs.Add(1);
            ReloadOutgoingY(0, 0);
            owner.EmitConstant(fallback, 1);
            EmitRangeTrim(1, environment);
            EmitBranchCall(finish, at);
            EmitOwnedRecordHeap(fields.Count + 2, 1);
            owner.EmitTupleHeader(XRegisterTag, fields.Count + 1);
            owner.LiteralOperand(product.Value);
            foreach (int slot in outputs)
            {
                owner.Operand(YRegisterTag, slot - 1);
            }
            owner.Operand(XRegisterTag, 0);
            owner.EmitFrameReturn(environment);
            EmitBinaryDetailBadMatch(invalid, match, query);

            return true;
        }
    }
}
