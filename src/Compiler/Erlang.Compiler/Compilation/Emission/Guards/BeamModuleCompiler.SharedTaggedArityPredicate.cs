using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitMixedMembership(FunctionDefinition function)
        {
            if (function.Arity != 1 || function.Clauses.Count < 3
                || function.Clauses[^1] is not
                {
                    Guard: null, Patterns: [Pattern.Variable { }],
                    Body: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.False } }
                })
            {
                return false;
            }

            var atoms = new List<Atom>();
            Atom? tag = null;
            int width = 0;
            foreach (var clause in function.Clauses.SkipLast(1))
            {
                if (clause is not { Guard: null, Body: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } } })
                {
                    return false;
                }

                if (clause.Patterns is [Pattern.Literal { Value: Atom atom }] && !atoms.Contains(atom))
                {
                    atoms.Add(atom);
                }
                else if (tag is null && clause.Patterns is [Pattern.Tuple { Items: [Pattern.Literal { Value: Atom key }, ..] } tuple]
                    && tuple.Items.Count > 1 && HasUnconditionalParameters(clause with { Patterns = tuple.Items.Skip(1).ToArray() }))
                {
                    tag = key;
                    width = tuple.Items.Count;
                }
                else
                {
                    return false;
                }
            }

            if (tag is null || atoms.Count == 0)
            {
                return false;
            }

            int fallback = Label();
            int accepted = atoms.Count == 1 ? 0 : Label();
            int last = Label();
            bool single = atoms.Count == 1;
            owner.Op(IsTuple, LabelTag, single ? last : fallback);
            owner.Operand(XRegisterTag, 0);
            owner.Op(IsTaggedTuple, LabelTag, single ? fallback : last);
            owner.EmitTypedRegister(0, TupleTypeBits);
            owner.Operand(BeamWire.UnsignedTag, width);
            owner.LiteralOperand(tag);
            owner.EmitLiteralReturn(Term.A(ErlangBooleanAtoms.True));
            Mark(fallback);
            if (single)
            {
                owner.EmitLiteralReturn(Term.A(ErlangBooleanAtoms.False));
                Mark(last);
                owner.Op(BifTwo, LabelTag, 0);
                owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, ErlangOperators.ExactEqual, 2));
                owner.Operand(XRegisterTag, 0);
                owner.LiteralOperand(atoms[0]);
                owner.Operand(XRegisterTag, 0);
                owner.instructions.WriteByte(Return);
            }
            else
            {
                EmitAtomMatrixSelection(0, last, atoms.OrderBy(a => a, Comparer<Atom>.Create(CompareAtoms)).Select(a => (a, accepted)));
                Mark(accepted);
                owner.EmitLiteralReturn(Term.A(ErlangBooleanAtoms.True));
                Mark(last);
                owner.EmitLiteralReturn(Term.A(ErlangBooleanAtoms.False));
            }

            return true;
        }

        private bool TryEmitSharedTaggedArityPredicate(FunctionDefinition function)
        {
            IReadOnlyList<Clause> clauses = function.Clauses;
            if (!owner.SsaTypeInferenceEnabled || owner.ModuleOptimizationDisabled || function.Arity != 1 || clauses.Count < 3
                || clauses[^1] is not
                {
                    Guard: null,
                    Patterns: [Erlang.Pattern.Variable],
                    Body: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.False } }
                })
            {
                return false;
            }

            var arities = new SortedDictionary<int, Atom>();
            foreach (Clause candidate in clauses.SkipLast(1))
            {
                if (candidate is not
                    {
                        Guard: null,
                        Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom tag }, ..] } tuple],
                        Body: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }
                    }
                    || tuple.Items.Count < 2 || !arities.TryAdd(tuple.Items.Count, tag)
                    || tuple.Items.Skip(1).Any(item => item is not Erlang.Pattern.Variable)
                    || !HasUnconditionalParameters(candidate with { Patterns = tuple.Items.Skip(1).ToArray() }))
                {
                    return false;
                }
            }

            // Arity dispatch already proved the tag fetch safe. Each
            // distinct tag owns one terminal equality result in X0.
            var exits = arities.Reverse().Select(p => p.Value).Distinct()
                .Select(tag => (Tag: tag, Target: Label())).ToArray();
            var targets = exits.ToDictionary(item => item.Tag, item => item.Target);
            int rejected = Label();
            owner.EmitTupleArityDispatch(rejected, arities.Select(a => (a.Key, targets[a.Value])).ToArray());
            foreach (var (key, target) in exits)
            {
                Mark(target);
                owner.EmitTuplePart(0, 0, 0);
                owner.Op(BifTwo, LabelTag, 0);
                owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, ErlangOperators.ExactEqual, 2));
                owner.Operand(XRegisterTag, 0);
                owner.LiteralOperand(key);
                owner.Operand(XRegisterTag, 0);
                owner.instructions.WriteByte(Return);
            }

            Mark(rejected);
            owner.EmitLiteralReturn(Term.A(ErlangBooleanAtoms.False));

            return true;
        }
    }
}
