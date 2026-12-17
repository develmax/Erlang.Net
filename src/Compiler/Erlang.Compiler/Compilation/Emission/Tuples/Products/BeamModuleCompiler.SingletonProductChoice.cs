using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitSingletonProductChoice(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || function.Arity != 3
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Variable input, Erlang.Pattern.Variable mode,
                    Erlang.Pattern.Variable options], Body: Expr.Case
                    {
                        Value: Expr.Variable selector,
                        Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.List
                            {
                                Tail: null, Items: [
                                Erlang.Pattern.Literal { Value: Atom identity }]
                            }], Body: Expr.Variable retained
                        },
                        {
                            Guard: null, Patterns: [Erlang.Pattern.List
                            {
                                Tail: null, Items: [
                                Erlang.Pattern.Literal { Value: Atom special }]
                            }], Body: var fixedBody
                        },
                        { Guard: null, Patterns: [var nil], Body: var defaultBody },
                        {
                            Guard: { } guard, Patterns: [Erlang.Pattern.List
                            {
                                Tail: null, Items: [
                                Erlang.Pattern.Tuple
                                {
                                    Items: [
                                    Erlang.Pattern.Literal { Value: Atom key },
                                    Erlang.Pattern.Tuple
                                    {
                                        Items: [Erlang.Pattern.Variable module,
                                        Erlang.Pattern.Variable settings]
                                    }]
                                }]
                            }], Body: var customBody
                        }]
                    } decision
                    }]
                || !DistinctBindings(
                    input,
                    mode,
                    options,
                    module,
                    settings
                ) || selector.Name != options.Name || retained.Name != input.Name
                || !IsEmptyListPattern(nil) || identity.Equals(special) || !IsUnaryBif(guard, AutoImportNames.IsAtom, module))
            {
                return false;
            }

            if (Read(fixedBody) is not { } fixedPlan || Read(defaultBody) is not { } standard
                || Read(customBody, module, settings) is not { } custom)
            {
                return false;
            }

            int choices = Label();
            int selected = Label();
            int unchanged = Label();
            int empty = Label();
            int rejected = Label();
            owner.EmitNonemptyList(2, empty);
            owner.EmitListParts(
                2,
                XRegisterTag,
                3,
                XRegisterTag,
                4
            );
            owner.Op(IsTuple, LabelTag, choices);
            owner.Operand(XRegisterTag, 3);
            owner.Op(IsTaggedTuple, LabelTag, rejected);
            owner.EmitTypedRegister(3, TupleTypeBits);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.LiteralOperand(key);
            owner.EmitTuplePart(3, 1, 3);
            owner.Op(IsTuple, LabelTag, rejected);
            owner.Operand(XRegisterTag, 3);
            owner.Op(TestArity, LabelTag, rejected);
            owner.Operand(XRegisterTag, 3);
            owner.Operand(BeamWire.UnsignedTag, 2);
            owner.EmitNilTest(XRegisterTag, 4, rejected);
            owner.EmitTuplePart(3, 0, 4);
            owner.Op(IsAtom, LabelTag, rejected);
            owner.Operand(XRegisterTag, 4);
            custom();
            Mark(choices);
            owner.EmitMembershipSelect(3, rejected, new[] { ((Term)identity, unchanged), ((Term)special, selected) }
                .OrderBy(entry => (Atom)entry.Item1, MapKeyOrder));
            Mark(selected);
            owner.EmitNilTest(XRegisterTag, 4, rejected);
            fixedPlan();
            Mark(unchanged);
            owner.EmitNilTest(XRegisterTag, 4, rejected);
            owner.instructions.WriteByte(Return);
            Mark(empty);
            owner.EmitNilTest(XRegisterTag, 2, rejected);
            standard();
            EmitBinaryCaseFailure(decision, rejected, 2);

            return true;

            Action? Read(Expr body, params Erlang.Pattern.Variable[] arguments)
            {
                if (body is not Expr.Sequence
                    {
                        Items: [
                    Expr.Match { Pattern: Erlang.Pattern.Variable assigned, Value: var expression }, Expr.Call target]
                    }
                    || IsWildcard(assigned) || !IndependentVariables(
                        arguments,
                        input,
                        mode,
                        options,
                        assigned
                    )
                    || !MatchesVariables(target.Arguments, input, assigned) || !HasOrdinaryClosedTryTarget(target)
                    || ReadProviderTuple(expression) is not { } product)
                {
                    return null;
                }

                if (TryFoldSourceConstant(product, out var constant))
                {
                    return () =>
                    {
                        owner.EmitConstant(constant, 1);
                        EmitPreparedTail(target, location);
                    };
                }

                var fields = new List<(Term? Value, int Register)>();
                foreach (var field in product.Items)
                {
                    if (field is Expr.Variable variable)
                    {
                        int slot = variable.Name == mode.Name ? 1
                            : arguments.Length == 2 && variable.Name == arguments[0].Name ? 4
                            : arguments.Length == 2 && variable.Name == arguments[1].Name ? 2 : -1;
                        if (slot < 0)
                        {
                            return null;
                        }
                        fields.Add((null, slot));
                    }
                    else if (TryFoldSourceConstant(field, out var value))
                    {
                        fields.Add((value, -1));
                    }
                    else
                    {
                        return null;
                    }
                }

                return () =>
                {
                    EmitOwnedRecordHeap(fields.Count + 1, arguments.Length == 2 ? 5 : 2);
                    if (fields.Any(field => field.Register == 2))
                    {
                        owner.EmitTuplePart(3, 1, 2);
                    }
                    owner.EmitTupleHeader(XRegisterTag, fields.Count, 1);
                    foreach (var (value, register) in fields)
                    {
                        if (value is null)
                        {
                            owner.Operand(XRegisterTag, register);
                        }
                        else
                        {
                            owner.LiteralOperand(value);
                        }
                    }
                    EmitPreparedTail(target, location);
                };
            }
        }
    }
}
