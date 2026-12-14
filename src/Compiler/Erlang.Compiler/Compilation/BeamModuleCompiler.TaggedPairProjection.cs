using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record TaggedPairProjection(
            Atom Tag,
            Atom Key,
            Atom[] Components,
            Expr.Call Call
        );

        private TaggedPairProjection? ReadTaggedPairProjection(
            Erlang.Pattern.Tuple shape,
            Expr.Call call,
            IReadOnlySet<string>? bound
        )
        {
            if (shape.Items is not [
                    Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Literal { Value: Atom key }, _, ..]
                || call.Arguments.Count != shape.Items.Count - 1 || call.Arguments.Count >= FirstReservedXRegister
                || call.Arguments[0] is not Expr.Literal { Value: Atom first } || !first.Equals(key)
                || !TryResolveOrdinaryCallTarget(call, out _))
            {
                return null;
            }

            var components = new List<Atom>();
            var names = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 2; i < shape.Items.Count; i++)
            {
                if (shape.Items[i] is not Erlang.Pattern.Tuple
                    {
                        Items: [Erlang.Pattern.Literal { Value: Atom part }, Erlang.Pattern.Variable field]
                    } || !BindOnce(names, field) || bound?.Contains(field.Name) == true
                    || call.Arguments[i - 1] is not Expr.Variable variable || variable.Name != field.Name)
                {
                    return null;
                }
                components.Add(part);
            }

            return new(
                tag,
                key,
                components.ToArray(),
                call
            );
        }

        private BeamSourceLocation EmitTaggedPairProjection(
            TaggedPairProjection plan,
            int failure,
            BeamSourceLocation previous,
            bool checkedWidth
        )
        {
            if (checkedWidth)
            {
                owner.EmitTuplePart(0, 0, 1);
                owner.EmitAtomTest(1, plan.Tag.Name, failure);
            }
            else
            {
                EmitDetailRecordTest(
                    0,
                    plan.Components.Length + 2,
                    plan.Tag,
                    failure
                );
            }
            owner.EmitTuplePart(0, 1, 1);
            owner.EmitAtomTest(1, plan.Key.Name, failure);
            // The default arm can reuse X0 for the last extracted pair
            // only when it does not report the original unmatched value.
            for (int i = 0; i < plan.Components.Length; i++)
            {
                int source = Register(i);
                owner.EmitTuplePart(0, i + 2, source);
                EmitDetailRecordTest(
                    source,
                    2,
                    plan.Components[i],
                    failure
                );
            }
            for (int i = plan.Components.Length - 1; i >= 0; i--)
            {
                owner.EmitTuplePart(Register(i), 1, i + 1);
            }
            owner.EmitConstant(plan.Key, 0);

            return EmitBranchCall(plan.Call, previous);

            int Register(int index) => !checkedWidth && index == plan.Components.Length - 1 ? 0 : index + 1;
        }

        private Action<int>? PlanTaggedPairProjection(Clause row, BeamSourceLocation previous, IReadOnlySet<string>? bound = null)
        {
            if (row is not { Guard: null, Patterns: [Erlang.Pattern.Tuple shape], Body: Expr.Call call }
                || ReadTaggedPairProjection(shape, call, bound) is not { } plan)
            {
                return null;
            }

            return failure => EmitTaggedPairProjection(
                plan,
                failure,
                previous,
                checkedWidth: false
            );
        }
    }
}
