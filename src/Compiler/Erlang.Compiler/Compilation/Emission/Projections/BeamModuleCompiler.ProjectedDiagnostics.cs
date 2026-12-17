using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record ProjectedDiagnostic(
            Expr.Call Raise,
            Term Tag,
            Term Lookup,
            Term Context,
            Term Format,
            Expr.Call Convert,
            bool HasPrefix
        );

        private Term? ReadDictionaryConstantKey(Expr value) =>
            value is Expr.Call { Function: AutoImportNames.Get, DynamicRemote: false, Arguments: [Expr.Literal key] } get
            && owner.ResolvesErlangBif(get) ? key.Value : null;

        private void EmitDictionaryConstantKey(Term key, int destinationTag, int destination)
        {
            owner.Op(BifOne, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, AutoImportNames.Get, 1));
            owner.LiteralOperand(key);
            owner.Operand(destinationTag, destination);
        }

        // Keep the lookup before the conversion. A prefix singleton has no
        // side effects, so defer its allocation to the payload construction.
        private ProjectedDiagnostic? ReadProjectedDiagnostic(Expr body, Erlang.Pattern.Variable source, Erlang.Pattern.Variable? prefix = null)
        {
            if (body is not Expr.Call
                {
                    DynamicRemote: false, Arguments: [Expr.Tuple
                    {
                        Items: [
                        Expr.Literal tag,
                        Expr.Tuple
                        {
                            Items: [
                            var lookup, Expr.Literal context,
                            Expr.Tuple { Items: [var format, Expr.List { Tail: null } arguments] }
                        ]
                        }
                    ]
                    }]
                } thrown
                || ReadDictionaryConstantKey(lookup) is not { } key
                || !AttributeLiteral.TryNormalizeConstant(format, out var text)
                || arguments.Items.Count != (prefix is null ? 1 : 2)
                || arguments.Items[^1] is not Expr.Call { Arguments: [var input] } convert
                || !TryResolveOrdinaryCallTarget(convert, out var module)
                || ReadStackFreeThrow(thrown) is not { } raised)
            {
                return null;
            }

            if (prefix is null)
            {
                if (!IsSingleton(input, source))
                {
                    return null;
                }
            }
            else if (!IsSingleton(arguments.Items[0], prefix) || input is not Expr.Variable value || value.Name != source.Name)
            {
                return null;
            }

            return new(
                raised,
                tag.Value,
                key,
                context.Value,
                text,
                convert with { Module = module },
                prefix is not null
            );

            static bool IsSingleton(Expr expression, Erlang.Pattern.Variable variable) =>
                expression is Expr.List { Tail: null, Items: [Expr.Variable item] } && item.Name == variable.Name;
        }

        private void EmitProjectedDiagnostic(ProjectedDiagnostic plan, BeamSourceLocation previous)
        {
            if (plan.HasPrefix)
            {
                EmitFrameAllocation(3, 2);
                SaveOutgoingX(0, 1);
                EmitDictionaryConstantKey(plan.Lookup, YRegisterTag, 0);
                owner.MoveToX0(XRegisterTag, 2);
            }
            else
            {
                EmitOwnedRecordHeap(2, 0);
                EmitDictionaryConstantKey(plan.Lookup, YRegisterTag, 1);
                EmitBranchCons(() => owner.Operand(YRegisterTag, 0), null, 0);
                EmitRangeTrim(1, 1);
            }

            var at = EmitBranchCall(plan.Convert, previous);
            EmitOwnedRecordHeap(plan.HasPrefix ? 16 : 12, 1);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 0);
            if (plan.HasPrefix)
            {
                EmitBranchCons(() => owner.Operand(YRegisterTag, 1), null, 1);
                EmitBranchCons(() => owner.Operand(XRegisterTag, 1), 0, 0);
            }

            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(plan.Format);
            owner.Operand(XRegisterTag, 0);
            owner.EmitTupleHeader(XRegisterTag, 3);
            owner.Operand(YRegisterTag, 0);
            owner.LiteralOperand(plan.Context);
            owner.Operand(XRegisterTag, 0);
            owner.EmitTupleHeader(XRegisterTag, 2, 1);
            owner.LiteralOperand(plan.Tag);
            owner.Operand(XRegisterTag, 0);
            owner.EmitConstant(Nil.Value, 2);
            owner.EmitConstant(Term.A(ErlangExceptionClasses.Throw), 0);
            EmitPreparedFrameTail(new EntryCall(
                plan.Raise,
                plan.Raise.Module,
                [],
                []
            ), at, plan.HasPrefix ? 2 : 1);
        }
    }
}
