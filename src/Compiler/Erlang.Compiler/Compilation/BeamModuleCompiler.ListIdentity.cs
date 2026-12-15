using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitSharedSingletonRows(FunctionDefinition function, int functionInfo)
        {
            if (function.Clauses is not [
                { Guard: null, Patterns: [Pattern.List { Items: [Pattern.Literal key], Tail: null }], Body: var hit },
                { Guard: null, Patterns: [AliasPattern alias], Body: Expr.Variable result }
            ] || !TryReadPatternAlias(alias, out var whole, out var shape) || result.Name != whole.Name
                || shape is not Pattern.List { Items: [Pattern.Variable { Name: VariableScopeNames.Wildcard }], Tail: null }
                || !AttributeLiteral.TryNormalizeConstant(hit, out Term value))
            {
                return false;
            }

            var facts = owner.ReadConsBranchFacts();
            var signature = (function.Name, function.Arity);
            if (facts?.Proves(signature, 0, nonempty: true) != true)
            {
                owner.EmitNonemptyList(0, functionInfo);
            }
            owner.EmitListParts(
                0,
                XRegisterTag,
                1,
                XRegisterTag,
                2
            );
            int retry = Label();
            owner.Op(ExactEqualTest, LabelTag, retry);
            owner.Operand(XRegisterTag, 1);
            owner.LiteralOperand(key.Value);
            TestEnd();
            owner.EmitConstant(value, 0);
            owner.instructions.WriteByte(Return);
            Mark(retry);
            TestEnd();
            owner.instructions.WriteByte(Return);

            return true;

            void TestEnd()
            {
                // Both rows require the very same tail to be empty.
                // A failed end test cannot succeed in the wildcard row.
                if (facts?.Proves(signature, 0, nonempty: false) == true)
                {
                    owner.Op(IsNil, LabelTag, functionInfo);
                    owner.EmitTypedRegister(2, ProperListTypeBits);
                }
                else
                {
                    owner.EmitNilTest(XRegisterTag, 2, functionInfo);
                }
            }
        }

        private bool TryEmitEmptyOrSingleton(FunctionDefinition function)
        {
            if (function.Clauses is not [
                { Guard: null, Body: Expr.List { Items: [], Tail: null } or Expr.Literal { Value: Nil } } empty,
                {
                    Patterns: [Pattern.Variable input], Guard: null,
                    Body: Expr.List { Items: [Expr.Variable element], Tail: null }
                }
            ] || !HasNilParameter(empty) || input.Name != element.Name)
            {
                return false;
            }

            int singleton = Label();
            owner.Op(IsNil, LabelTag, singleton);
            owner.Operand(XRegisterTag, 0);
            owner.instructions.WriteByte(Return);
            Mark(singleton);
            owner.Op(TestHeap, BeamWire.UnsignedTag, ConsHeapWords);
            owner.Operand(BeamWire.UnsignedTag, 1);
            owner.Op(PutList, XRegisterTag, 0);
            owner.LiteralOperand(Nil.Value);
            owner.Operand(XRegisterTag, 0);
            owner.instructions.WriteByte(Return);

            return true;
        }

        private bool TryEmitCheckedListIdentity(FunctionDefinition function)
        {
            if (function.Clauses is not [{ Guard: null, Body: Expr.Sequence sequence } clause]
                || sequence.Items is not [
                    Expr.Match
                {
                    Pattern: Pattern.List
                    {
                        Items: [Pattern.Variable { Name: VariableScopeNames.Wildcard }],
                        Tail: Pattern.Variable { Name: VariableScopeNames.Wildcard }
                    },
                    Value: Expr.Variable input
                } check,
                    Expr.Variable result
                ] || !HasUnconditionalParameters(clause) || result.Name != input.Name)
            {
                return false;
            }

            int register = ArgumentRegister(clause, input.Name);
            int failure = Label();
            owner.Op(IsNonemptyList, LabelTag, failure);
            owner.Operand(XRegisterTag, register);
            if (register != 0)
            {
                owner.MoveToX0(XRegisterTag, register);
            }
            owner.instructions.WriteByte(Return);
            Mark(failure);
            owner.EmitLine(check.SourceLine == 0 ? location : new(check.PreprocessorFile, check.SourceLine));
            owner.Op(BadMatch, XRegisterTag, register);

            return true;
        }
    }
}
