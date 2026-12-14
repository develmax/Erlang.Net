using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitBoundCaptureProduct(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || parentFunction is null
                || function.Arity is not (2 or 3)
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: [var root, .., Erlang.Pattern.Variable context] inputs,
                        Body: Expr.Sequence sequence
                    }]
                || RangeExpressions(sequence) is not [Expr.Match
                {
                    Pattern: Erlang.Pattern.Variable closure,
                    Value: Expr.Fun { SelfName: null } lambda
                }, .., var last] steps
                || !DistinctBindings(context, closure))
            {
                return false;
            }

            var parameters = new List<Pattern>();
            if (root is Erlang.Pattern.Tuple tuple)
            {
                parameters.AddRange(tuple.Items.Skip(1));
            }
            else
            {
                parameters.Add(root);
            }
            parameters.AddRange(inputs.Skip(1).SkipLast(1));
            parameters.RemoveAll(binding => binding is Erlang.Pattern.Any);
            if (!IndependentVariables(parameters, context, closure))
            {
                return false;
            }
            var names = parameters.OfType<Erlang.Pattern.Variable>().Append(context)
                .Where(item => !IsWildcard(item)).ToDictionary(item => item.Name, _ => (Term)Nil.Value, StringComparer.Ordinal);
            var captures = ClosureCaptures.Capture(lambda, names);
            if (captures.Count != 1 || !captures.ContainsKey(context.Name))
            {
                return false;
            }

            var registers = new Dictionary<string, int>(StringComparer.Ordinal) { [context.Name] = function.Arity - 1 };
            if (root is Erlang.Pattern.Variable input && !IsWildcard(input) && function.Arity == 2 && steps.Length == 2
                && last is Expr.Call { Arguments: [var token, var value, Expr.Variable state, Expr.Variable callback] } tail
                && context.Name == state.Name && closure.Name == callback.Name && TryFoldSourceConstant(token, out var selector)
                && HasOrdinaryClosedTryTarget(tail))
            {
                Term? pair = null;
                if (value is Expr.Tuple { Items: [var label, Expr.Variable item] } && item.Name == input.Name
                    && TryFoldSourceConstant(label, out var tag))
                {
                    pair = tag;
                }
                else if (value is not Expr.Variable same || same.Name != input.Name)
                {
                    return false;
                }

                owner.EmitClosureAllocation(1 + (pair is null ? 0 : 3), 2, 1);
                EmitGeneralClosure(
                    lambda,
                    heapChecked: true,
                    destination: pair is null ? 3 : 2,
                    captureRegisters: registers
                );
                if (pair is not null)
                {
                    Wrap(pair, 0);
                    owner.MoveRegister(
                        XRegisterTag,
                        2,
                        XRegisterTag,
                        3
                    );
                }
                owner.MoveRegister(
                    XRegisterTag,
                    1,
                    XRegisterTag,
                    2
                );
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    1
                );
                owner.EmitConstant(selector, 0);
                EmitPreparedTail(tail, location);

                return true;
            }

            if (root is not Erlang.Pattern.Tuple source || !ReadRecordColumns(source, out var sourceTag, out var fields)
                || ReadProviderTuple(last) is not { Items: [Expr.Literal { Value: Atom resultTag }, ..] output }
                || fields.Length == 0 || output.Count < 2 || steps.Length is not (2 or 3 or 4))
            {
                return false;
            }

            var byName = fields.ToDictionary(field => ((Erlang.Pattern.Variable)field.Value).Name, field => field.Index);
            if (steps.Length == 4)
            {
                if (function.Arity != 2 || steps[1] is not Expr.Match
                    {
                        Pattern: Erlang.Pattern.Variable resolved, Value: Expr.Call
                        {
                            Arguments: [var tokenValue, Expr.Variable initial, Expr.Variable sharedName, Expr.Variable capturedName]
                        } resolve
                    }
                    || steps[2] is not Expr.Match
                    {
                        Pattern: Erlang.Pattern.Variable transformed,
                        Value: Expr.Case { Value: Expr.Variable conditionalSource } choice
                    }
                    || !DistinctBindings(
                        resolved,
                        transformed,
                        closure,
                        context
                    )
                    || names.ContainsKey(resolved.Name) || names.ContainsKey(transformed.Name)
                    || sharedName.Name != context.Name || capturedName.Name != closure.Name
                    || !HasOrdinaryClosedTryTarget(resolve) || !TryFoldSourceConstant(tokenValue, out var atom)
                    || !byName.TryGetValue(initial.Name, out int earlyField)
                    || !byName.TryGetValue(conditionalSource.Name, out int lateField)
                    || ReadConditionalCall(choice, conditionalSource.Name, context.Name) is not { Call.Arguments.Count: 2 } late
                    || output is not [_, Expr.Variable firstValue, Expr.Variable]
                    || !MatchesVariables(output.Skip(1).ToArray(), resolved, transformed)
                        && !MatchesVariables(output.Skip(1).ToArray(), transformed, resolved))
                {
                    return false;
                }

                owner.EmitRecordTest(
                    failure,
                    XRegisterTag,
                    0,
                    sourceTag,
                    source.Items.Count
                );
                owner.Op(AllocateHeap, BeamWire.UnsignedTag, 3);
                owner.EmitClosureHeap(1, 2, 1);
                EmitFrameInitialization(0, 1);
                SaveOutgoingX(1, 2);
                EmitRangeProjection(0, lateField, 1);
                EmitGeneralClosure(
                    lambda,
                    heapChecked: true,
                    destination: 3,
                    captureRegisters: registers
                );
                owner.EmitTuplePart(0, earlyField, 1);
                ReloadOutgoingY(2, 2);
                owner.EmitConstant(atom, 0);
                EmitBranchCall(resolve, location);
                SaveOutgoingX(0, 0);
                EmitSmallConditionalContinuation(
                    resultTag,
                    firstValue.Name == transformed.Name,
                    late.Marker,
                    late.Call
                );

                return true;
            }
            Expr.Call? primary = null;
            string? assigned = null;
            if (steps.Length == 3)
            {
                if (steps[1] is not Expr.Match { Pattern: Erlang.Pattern.Variable saved, Value: Expr.Call call }
                    || IsWildcard(saved) || names.ContainsKey(saved.Name) || saved.Name == closure.Name)
                {
                    return false;
                }
                primary = call;
                assigned = saved.Name;
            }

            var calls = new List<(Expr.Call Call, int Index, List<Term> Extra)>();
            var operands = new List<(int Order, Term? Value)> { (-1, resultTag) };
            bool consumed = false;
            foreach (var field in output.Skip(1))
            {
                if (field is Expr.Variable variable && variable.Name == assigned && !consumed)
                {
                    consumed = true;
                    operands.Add((0, null));
                }
                else if (TryFoldSourceConstant(field, out var literal))
                {
                    operands.Add((-1, literal));
                }
                else if (primary is null && field is Expr.Call direct)
                {
                    primary = direct;
                    consumed = true;
                    operands.Add((0, null));
                }
                else if (field is Expr.Call { Arguments: [Expr.Variable column, Expr.Variable captured, ..] } argument
                    && HasOrdinaryClosedTryTarget(argument) && captured.Name == context.Name
                    && byName.TryGetValue(column.Name, out int index))
                {
                    var extra = new List<Term>();
                    foreach (var expression in argument.Arguments.Skip(2))
                    {
                        if (!TryFoldSourceConstant(expression, out var constant))
                        {
                            return false;
                        }
                        extra.Add(constant);
                    }
                    calls.Add((argument, index, extra));
                    operands.Add((calls.Count, null));
                }
                else
                {
                    return false;
                }
            }

            if (!consumed || primary is not
                {
                    Arguments: [var key, Expr.Variable original, Expr.Variable environment,
                    Expr.Variable fun]
                } || !HasOrdinaryClosedTryTarget(primary)
                || !byName.TryGetValue(original.Name, out int first) || environment.Name != context.Name || fun.Name != closure.Name
                || calls.Count > 2 || calls.Count == 2 && calls.Any(c => c.Extra.Count != 0)
                || calls.Any(c => c.Extra.Count + 2 >= FirstReservedXRegister))
            {
                return false;
            }

            bool wrap = function.Arity == 3;
            Term discriminator;
            if (wrap)
            {
                if (calls.Count != 2 || inputs[1] is not Erlang.Pattern.Variable parameter || IsWildcard(parameter)
                    || key is not Expr.Tuple { Items: [var prefix, Expr.Variable named] } || named.Name != parameter.Name
                    || !TryFoldSourceConstant(prefix, out discriminator))
                {
                    return false;
                }
            }
            else if (!TryFoldSourceConstant(key, out discriminator))
            {
                return false;
            }

            // Keep the source tuple only when two independent projections survive the first call.
            int frame = calls.Count == 0 ? 0 : calls.Count + 1;
            owner.EmitRecordTest(
                failure,
                XRegisterTag,
                0,
                sourceTag,
                source.Items.Count
            );
            owner.Op(AllocateHeap, BeamWire.UnsignedTag, frame);
            owner.EmitClosureHeap(1 + (wrap ? 3 : 0), function.Arity, 1);
            if (frame > 0)
            {
                EmitFrameInitialization(0, frame - 2);
                SaveOutgoingX(function.Arity - 1, 1);
                if (calls.Count == 1)
                {
                    EmitRangeProjection(0, calls[0].Index, 0);
                }
                else
                {
                    SaveOutgoingX(0, 2);
                }
            }

            EmitGeneralClosure(
                lambda,
                heapChecked: true,
                destination: wrap ? 0 : 3,
                captureRegisters: registers
            );
            if (wrap)
            {
                Wrap(discriminator, 1);
                EmitSavedRecordField(2, first, 2);
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    3
                );
                owner.MoveToX0(XRegisterTag, 1);
                owner.MoveRegister(
                    XRegisterTag,
                    2,
                    XRegisterTag,
                    1
                );
                ReloadOutgoingY(1, 2);
            }
            else
            {
                owner.EmitTuplePart(0, first, frame == 0 ? 0 : 1);
                if (frame == 0)
                {
                    owner.MoveRegister(
                        XRegisterTag,
                        1,
                        XRegisterTag,
                        2
                    );
                    owner.MoveRegister(
                        XRegisterTag,
                        0,
                        XRegisterTag,
                        1
                    );
                }
                else
                {
                    ReloadOutgoingY(1, 2);
                }
                owner.EmitConstant(discriminator, 0);
            }
            var at = EmitBranchCall(primary, location);
            for (int i = 0; i < calls.Count; i++)
            {
                var (next, column, extra) = calls[i];
                if (calls.Count == 1)
                {
                    ReloadOutgoingY(0, 2);
                    ReloadOutgoingY(1, 1);
                    SaveOutgoingX(0, 1);
                    for (int j = extra.Count - 1; j > 0; j--)
                    {
                        owner.EmitConstant(extra[j], j + 2);
                    }
                    if (extra.Count > 0)
                    {
                        owner.MoveToX0(XRegisterTag, 2);
                        owner.EmitConstant(extra[0], 2);
                    }
                    EmitRangeTrim(1, 1);
                    if (extra.Count == 0)
                    {
                        owner.MoveToX0(XRegisterTag, 2);
                    }
                }
                else
                {
                    EmitSavedRecordField(2, column, 1);
                    SaveOutgoingX(0, i == 0 ? 0 : 2);
                    ReloadOutgoingY(1, 2);
                    owner.MoveToX0(XRegisterTag, 1);
                    owner.MoveRegister(
                        XRegisterTag,
                        2,
                        XRegisterTag,
                        1
                    );
                    if (i == calls.Count - 1)
                    {
                        owner.MoveRegister(
                            YRegisterTag,
                            0,
                            YRegisterTag,
                            1
                        );
                        EmitRangeTrim(1, calls.Count);
                    }
                }
                at = EmitBranchCall(next, at);
            }

            EmitOwnedRecordHeap(output.Count + 1, 1);
            owner.EmitTupleHeader(XRegisterTag, output.Count);
            foreach (var (order, constant) in operands)
            {
                if (constant is not null)
                {
                    owner.LiteralOperand(constant);
                }
                else
                {
                    owner.Operand(order == calls.Count ? XRegisterTag : YRegisterTag, order == calls.Count ? 0 : order);
                }
            }
            owner.EmitFrameReturn(calls.Count);

            return true;

            void Wrap(Term tag, int register)
            {
                owner.EmitTupleHeader(XRegisterTag, 2, register);
                owner.LiteralOperand(tag);
                owner.Operand(XRegisterTag, register);
            }
        }
    }
}
