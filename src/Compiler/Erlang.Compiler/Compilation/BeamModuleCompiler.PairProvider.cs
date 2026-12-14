using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record PairProvider(
            Erlang.Pattern.Variable Owner,
            Erlang.Pattern.Variable Provider,
            Expr.Call Fetch,
            Atom Method,
            Expr.Match Binding,
            Expr.Sequence Body,
            Erlang.Pattern.Variable Context,
            Erlang.Pattern.Variable[] Fields,
            Expr.Sequence Alternate
        );

        private PairProvider? ReadPairProvider(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null
                || function.IsInlineFailure || owner.IsDeclaredNative((function.Name, function.Arity))
                || function.Clauses is not [
                {
                    Patterns: [Erlang.Pattern.List { Tail: null, Items: [Erlang.Pattern.Variable parent, Erlang.Pattern.Variable provider] }],
                    Guard: var guard, Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match
                        {
                            Value: Expr.Call
                            {
                                DynamicRemote: true,
                                Arguments: [Expr.Variable source, Expr.Literal { Value: Atom method }, Expr.List { Tail: null, Items: [] }]
                            } fetch
                        } first,
                        ..]
                    } body
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.List
                    {
                        Tail: null,
                        Items: [Erlang.Pattern.Variable context, Erlang.Pattern.Tuple { Items.Count: 3 } fields]
                    }],
                    Body: Expr.Sequence alternative
                }]
                || !DistinctBindings(parent, provider) || source.Name != provider.Name
                || !IsUnaryEntryTest(guard, AutoImportNames.IsAtom, provider) || !IndependentVariables(fields.Items, context))
                return null;

            var parameters = fields.Items.Cast<Erlang.Pattern.Variable>().ToArray();

            return DistinctBindings([context, .. parameters])
                ? new(
                    parent,
                    provider,
                    fetch,
                    method,
                    first,
                    body,
                    context,
                    parameters,
                    alternative
                )
                : null;
        }

        private void EmitProviderHead(
            PairProvider plan,
            int failure,
            int alternative,
            int slots
        )
        {
            EmitProjectList(
                0,
                1,
                2,
                failure
            );
            EmitProjectList(
                2,
                3,
                2,
                failure
            );
            EmitProjectionTest(IsNil, 2, failure);
            EmitProjectionTest(IsAtom, 3, alternative);
            EmitFrameAllocation(4, slots);
            if (slots > 1)
            {
                EmitFrameInitialization(0, slots - 2);
                SaveOutgoingX(3, slots - 2);
            }

            SaveOutgoingX(1, slots - 1);
            owner.EmitConstant(plan.Method, 1);
            owner.MoveRegister(
                XRegisterTag,
                3,
                XRegisterTag,
                0
            );
            owner.EmitCallLine(plan.Fetch, location);
            owner.Op(DynamicApply, BeamWire.UnsignedTag, 0);
        }

        private void EmitProviderFailure(PairProvider plan, int bad)
        {
            Mark(bad);
            owner.EmitLine(plan.Binding.SourceLine == 0 ? CallLocation(plan.Fetch, location)
                : new(plan.Binding.PreprocessorFile, plan.Binding.SourceLine));
            owner.Op(BadMatch, XRegisterTag, 0);
        }

        private static Expr.Tuple? ReadProviderTuple(Expr value) => value switch
        {
            Expr.Tuple tuple => tuple,
            Expr.RecordConstruction record => RecordExpressions.Create(record),
            _ => null
        };

        private sealed record BuiltRow(Expr.Call Call, Atom Tag, Term? Default);

        private BuiltRow? ReadBuiltRow(
            Expr.Sequence body,
            Erlang.Pattern.Variable parent,
            Erlang.Pattern.Variable? provider,
            Erlang.Pattern.Variable[] args
        )
        {
            if (body.Items.Skip(provider is null ? 0 : 1).ToArray() is not [
                Expr.Match
                {
                    Pattern: Erlang.Pattern.Tuple
                    {
                        Items: [
                    Erlang.Pattern.Variable first, Erlang.Pattern.Variable second, Erlang.Pattern.Variable third]
                    },
                    Value: Expr.Call { Module: null, DynamicRemote: false } make
                },
                Expr.Tuple { Items: [Expr.Variable returned, var value] }]
                || !MatchesVariables(
                    make.Arguments,
                    parent,
                    args[0],
                    args[1]
                ) || returned.Name != first.Name
                || ReadProviderTuple(value) is not
                {
                    Items: [Expr.Literal { Value: Atom tag }, Expr.Variable a, Expr.Variable b,
                    Expr.Variable c, var selected, Expr.Variable extra]
                }
                || first.Name != a.Name || second.Name != b.Name || third.Name != c.Name || extra.Name != args[2].Name
                || !localFunctions.TryGetValue((make.Function, 3), out var target) || !entries.ContainsKey((make.Function, 3))
                || owner.IsDeclaredNative((make.Function, 3)) || target.IsInlineFailure
                || !target.Clauses.All(row => row.Body is Expr.Tuple or Expr.Sequence { Items: [.., Expr.Tuple] })
                || !ReturnsTuple(
                    make,
                    3,
                    [],
                    exact: true
                ))
                return null;

            Erlang.Pattern.Variable[] names = [parent, .. args, first, second, third];
            if (provider is null)
                return DistinctBindings(names) && TryFoldSourceConstant(selected, out var fallback) ? new(make, tag, fallback) : null;

            return DistinctBindings([.. names, provider]) && selected is Expr.Variable parameter && parameter.Name == provider.Name
                ? new(make, tag, null) : null;
        }

        private bool TryEmitBuiltProvider(FunctionDefinition function, int failure)
        {
            if (ReadPairProvider(function) is not { } plan || plan.Binding.Pattern is not Erlang.Pattern.Tuple { Items.Count: 3 } result
                || !IndependentVariables(result.Items, plan.Provider, plan.Owner)
                || ReadBuiltRow(
                    plan.Body,
                    plan.Owner,
                    plan.Provider,
                    result.Items.Cast<Erlang.Pattern.Variable>().ToArray()
                ) is not { } ready
                || ReadBuiltRow(
                    plan.Alternate,
                    plan.Context,
                    null,
                    plan.Fields
                ) is not { } supplied)
                return false;

            int alternative = Label();
            int bad = Label();
            EmitProviderHead(
                plan,
                failure,
                alternative,
                3
            );
            EmitTupleArityGuard(0, 3, bad);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitTuplePart(0, 1, 2);
            SaveRequestField(0, 2, 0);
            ReloadOutgoingY(2, 0);
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                2
            );
            EmitRangeTrim(1, 2);
            Finish(ready, CallLocation(plan.Fetch, location), 2);

            Mark(alternative);
            EmitTupleArityGuard(3, 3, failure);
            EmitFrameAllocation(4, 1);
            owner.EmitTuplePart(3, 0, 0);
            owner.EmitTuplePart(3, 1, 2);
            SaveRequestField(3, 2, 0);
            owner.Op(Swap, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            Finish(supplied, location, 1);
            EmitProviderFailure(plan, bad);

            return true;

            void Finish(BuiltRow row, BeamSourceLocation at, int slots)
            {
                EmitBranchCall(row.Call, at);
                owner.Op(TestHeap, BeamWire.UnsignedTag, 7 + 3);
                owner.Operand(BeamWire.UnsignedTag, 1);
                owner.EmitTuplePart(0, 0, 1);
                owner.EmitTuplePart(0, 1, 2);
                owner.EmitTuplePart(0, 2, 0);
                owner.EmitTupleHeader(XRegisterTag, 6);
                owner.LiteralOperand(row.Tag);
                owner.Operand(XRegisterTag, 1);
                owner.Operand(XRegisterTag, 2);
                owner.Operand(XRegisterTag, 0);
                if (row.Default is { } value)
                    owner.LiteralOperand(value);
                else
                    owner.Operand(YRegisterTag, 0);

                owner.Operand(YRegisterTag, slots - 1);
                owner.EmitTagMatchTuple(0, (XRegisterTag, 1), (XRegisterTag, 0));
                owner.EmitFrameReturn(slots);
            }
        }
    }
}
