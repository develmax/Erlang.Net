using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private void EmitTypedProductCheck(int reject, Atom tag, int width)
        {
            owner.Op(IsTaggedTuple, LabelTag, reject);
            owner.EmitTypedRegister(0, TupleTypeBits);
            owner.Operand(BeamWire.UnsignedTag, width);
            owner.LiteralOperand(tag);
        }

        private bool TryEmitProtectedPairLookup(FunctionDefinition function)
        {
            if (function.Arity != 5 || function.IsInlineFailure || !CanEmitClosedTryTuple(function)
                || function.Clauses is not [
                {
                    Patterns: [Erlang.Pattern.Tuple
                    {
                        Items: [var a, var b, MapPattern
                        {
                            Fields: [
                            {
                                Key: Expr.Literal { Value: Atom key }, Value: Erlang.Pattern.Tuple
                                {
                                    Items: [Erlang.Pattern.Variable id, Erlang.Pattern.Variable data]
                                }
                            }]
                        }]
                    },
                        var c, var d, Erlang.Pattern.Variable original, var e],
                    Guard: Expr.Binary { Operator: ErlangOperators.AndAlso } guard,
                    Body: Expr.Try
                    {
                        After: null, Clauses.Count: 0, Body: Expr.Sequence
                        {
                            Items: [
                            Expr.Match
                            {
                                Pattern: Erlang.Pattern.Variable decoded, Value: Expr.Call
                                {
                                    Arguments: [Expr.Variable payload, var paramsValue]
                                } convert
                            },
                            Expr.RecordUpdate { Value: Expr.Variable checkedValue, Fields: [var accept] } success]
                        },
                        Catches: [
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Tuple { Items.Count: 3 } caught],
                                Body: Expr.RecordUpdate reset
                            }]
                    }
                },
                {
                    Patterns: [Erlang.Pattern.Tuple
                    {
                        Items: [Erlang.Pattern.Variable host, Erlang.Pattern.Variable port,
                            MapPattern { Fields: [{ Key: Expr.Literal { Value: Atom repeated }, Value: Erlang.Pattern.Variable token }] }]
                    },
                        Erlang.Pattern.Variable handle, Erlang.Pattern.Variable module, Erlang.Pattern.Variable fresh, var f],
                    Guard: var binary, Body: Expr.Case
                    {
                        Value: Expr.Call invoke, Clauses: [
                        { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom missing }], Body: Expr.RecordUpdate empty },
                        { Guard: null, Patterns: [AliasPattern alias], Body: Expr.Variable returned }]
                    } choice
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable source, Erlang.Pattern.Variable cache,
                            Erlang.Pattern.Variable callback, Erlang.Pattern.Variable fallback, Erlang.Pattern.Variable extra],
                    Body: Expr.Case
                    {
                        Value: Expr.Call call, Clauses: [
                        { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom absent }], Body: Expr.RecordUpdate local },
                        { Guard: null, Patterns: [Erlang.Pattern.Variable retained], Body: Expr.Variable result }]
                    }
                }]
                || !IsEffectWildcard(a) || !IsEffectWildcard(b) || !IndependentVariables(
                    [c, d, e],
                    original,
                    id,
                    data,
                    decoded
                )
                || IsWildcard(id) || IsWildcard(data) || IsWildcard(original) || IsWildcard(decoded)
                || !IsUnaryBif(guard.Left, AutoImportNames.IsBinary, id) || !IsUnaryBif(guard.Right, AutoImportNames.IsBinary, data)
                || payload.Name != data.Name || checkedValue.Name != decoded.Name || !caught.Items.All(IsEffectWildcard)
                || !TryFoldSourceConstant(paramsValue, out var options) || !TryFoldSourceConstant(accept.Value, out var yes)
                || !DistinctBindings(
                    host,
                    port,
                    token,
                    handle,
                    module,
                    fresh
                )
                || !IndependentVariables(
                    [f],
                    host,
                    port,
                    token,
                    handle,
                    module,
                    fresh
                )
                || !key.Equals(repeated) || !IsUnaryBif(binary, AutoImportNames.IsBinary, token)
                || ReadFixedApply(invoke) is not
                {
                    Module: Expr.Variable target, Function: Expr.Literal { Value: Atom method },
                    Arguments: [Expr.Variable context, Expr.Tuple { Items: [Expr.Tuple prefix, Expr.Variable pairId] }]
                }
                || target.Name != module.Name || context.Name != handle.Name || token.Name != pairId.Name
                || !MatchesVariables(prefix.Items, host, port)
                || !TryReadPatternAlias(alias, out var item, out var shape) || shape is not Erlang.Pattern.Tuple tuple
                || tuple.Items is not [Erlang.Pattern.Literal { Value: Atom tag }, ..] || tuple.Items.Skip(1).Any(p => !IsEffectWildcard(p))
                || !IndependentVariables(
                    [f],
                    host,
                    port,
                    token,
                    handle,
                    module,
                    fresh,
                    item
                ) || IsWildcard(item) || item.Name != returned.Name
                || !DistinctBindings(
                    source,
                    cache,
                    callback,
                    fallback,
                    extra,
                    retained
                ) || result.Name != retained.Name
                || !MatchesVariables(
                    call.Arguments,
                    source,
                    cache,
                    callback,
                    extra
                ) || !BindActionCall(ref call)
                || !HasForwardedTupleAlias(function, 0, 3))
            {
                return false;
            }

            if (convert.Function == AutoImportNames.BinaryToTerm && !convert.DynamicRemote
                && (convert.Module == ErlangModuleNames.Module || convert.Module is null
                    && !entries.ContainsKey((convert.Function, 2)) && owner.ResolveExternalModule(convert.Function, 2) == ErlangModuleNames.Module))
            {
                convert = convert with
                {
                    Module = ErlangModuleNames.Module
                };
            }
            else if (!BindActionCall(ref convert))
            {
                return false;
            }

            var rejected = new Dictionary<Expr.RecordUpdate, (int Index, Term Value)>(ReferenceEqualityComparer.Instance);
            foreach (var (update, parameter) in new[] { (reset, original), (empty, fresh), (local, fallback) })
            {
                if (update.Value is not Expr.Variable subject || subject.Name != parameter.Name || update.Fields is not [var change]
                    || !TryFoldSourceConstant(change.Value, out var value) || !rejected.TryAdd(update, (change.Index, value)))
                {
                    return false;
                }
            }

            int caughtLabel = Label();
            int scalar = Label();
            int atom = Label();
            int general = Label();
            int unchanged = Label();
            int invalidDecoded = Label();
            int invalidOriginal = Label();
            int invalidFresh = Label();
            int unknown = Label();
            int invalidFallback = Label();
            owner.EmitTuplePart(0, 2, 5);
            owner.Op(IsMap, LabelTag, general);
            owner.Operand(XRegisterTag, 5);
            EmitKnownMapFields(
                XRegisterTag,
                5,
                general,
                (key, XRegisterTag, 5)
            );
            EmitTupleArityGuard(5, 2, scalar);
            for (int i = 0; i < 2; i++)
            {
                owner.EmitTuplePart(5, i, 6);
                owner.Op(IsBinary, LabelTag, scalar);
                owner.Operand(XRegisterTag, 6);
            }

            // A decoded value with the wrong tag also takes the catch edge.
            // End the protected region only after validating the record.
            EmitFrameAllocation(7, 2);
            SaveOutgoingX(3, 0);
            owner.Op(TryEnter, YRegisterTag, 1);
            owner.Operand(LabelTag, caughtLabel);
            owner.EmitConstant(options, 1);
            owner.MoveToX0(XRegisterTag, 6);
            EmitBranchCall(convert, location);
            owner.EmitRecordTest(
                invalidDecoded,
                XRegisterTag,
                0,
                Term.A(success.Name),
                success.Arity
            );
            owner.Op(TryEnd, YRegisterTag, 1);
            EmitOwnedRecordHeap(success.Arity + 1, 1);
            EmitOwnedRecordUpdate(
                success.Arity,
                XRegisterTag,
                0,
                0,
                [(accept.Index, 0, 0, yes)]
            );
            owner.EmitFrameReturn(2);
            Mark(caughtLabel);
            owner.Op(TryCase, YRegisterTag, 1);
            Reset(reset, invalidOriginal, 2);

            Mark(scalar);
            owner.Op(IsBinary, LabelTag, general);
            owner.Operand(XRegisterTag, 5);
            EmitFrameAllocation(6, 1, 6);
            SaveOutgoingX(3, 0);
            EmitPairedKeyLookup(invoke, method, 5);
            owner.Op(IsTuple, LabelTag, atom);
            owner.Operand(XRegisterTag, 0);
            EmitTypedProductCheck(unknown, tag, tuple.Items.Count);
            owner.EmitFrameReturn(1);
            Mark(atom);
            owner.EmitAtomTest(0, missing.Name, unknown);
            Reset(empty, invalidFresh, 1);

            Mark(general);
            EmitFrameAllocation(5, 1);
            SaveOutgoingX(3, 0);
            owner.MoveRegister(
                XRegisterTag,
                4,
                XRegisterTag,
                3
            );
            EmitBranchCall(call, location);
            owner.EmitAtomTest(0, absent.Name, unchanged);
            Reset(local, invalidFallback, 1);
            Mark(unchanged);
            owner.EmitFrameReturn(1);
            EmitUpdateFailureEdge(
                invalidDecoded,
                success,
                XRegisterTag,
                0
            );
            EmitUpdateFailureEdge(
                invalidOriginal,
                reset,
                YRegisterTag,
                0
            );
            EmitUpdateFailureEdge(
                invalidFresh,
                empty,
                YRegisterTag,
                0
            );
            EmitBinaryCaseFailure(choice, unknown, 0);
            EmitUpdateFailureEdge(
                invalidFallback,
                local,
                YRegisterTag,
                0
            );

            return true;

            void Reset(Expr.RecordUpdate update, int invalid, int slots)
            {
                var field = rejected[update];
                owner.EmitRecordTest(
                    invalid,
                    YRegisterTag,
                    0,
                    Term.A(update.Name),
                    update.Arity
                );
                EmitOwnedRecordHeap(update.Arity + 1, 0);
                EmitOwnedRecordUpdate(
                    update.Arity,
                    YRegisterTag,
                    0,
                    0,
                    [(field.Index, 0, 0, field.Value)]
                );
                owner.EmitFrameReturn(slots);
            }
        }
    }
}
