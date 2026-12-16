using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private Atom? ReadTupleProducer(FunctionDefinition function)
        {
            Atom? value = null;
            if (!CanEmitClosedTryTuple(function) || !HasOnlyLocalCalls(function, 1, Prove))
            {
                return null;
            }

            return value;

            bool Prove(FunctionDefinition caller, Expr.Call invocation)
            {
                if (caller.Clauses is not [
                    {
                        Guard: null, Patterns: var args, Body: Expr.Sequence
                        {
                            Items: [
                        Expr.Match
                            {
                                Pattern: Erlang.Pattern.Variable binding, Value: Expr.Call
                                {
                                    Module: null, DynamicRemote: false,
                                    Arguments.Count: 3
                                } build
                            }, Expr.Call use]
                        }
                    }]
                    || !ReferenceEquals(use.Arguments, invocation.Arguments) || !IndependentVariables(args, binding)
                    || IsWildcard(binding) || !MatchesVariables(use.Arguments, binding)
                    || !localFunctions.TryGetValue((build.Function, 3), out var producer)
                    || ReadTupleTemplate(producer) is not { } template
                    || value is not null && !value.Equals(template.First))
                {
                    return false;
                }
                value = template.First;

                return true;
            }
        }

        private sealed record ProtectedChainStep(
            Expr.Call Query,
            Term First,
            Term? Second,
            bool PassInput,
            Expr.Call Check,
            Term Key
        );

        private sealed record ProtectedChain(ProtectedChainStep[] Steps, Atom Class, Atom Tag);

        private ProtectedChain? ReadProtectedChain(
            Expr expression,
            Erlang.Pattern.Variable bound,
            Term constant,
            Erlang.Pattern.Variable? input,
            params Erlang.Pattern.Variable[] prior
        )
        {
            if (expression is not Expr.Try
                {
                    After: null, Body: Expr.Sequence { Items: { Count: > 0 } calls },
                    Clauses.Count: 0, Catches: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple
                            {
                                Items: [
                        Erlang.Pattern.Literal { Value: Atom kind }, Erlang.Pattern.Tuple
                                {
                                    Items: [
                            Erlang.Pattern.Variable a, Erlang.Pattern.Variable b]
                                }, var stack]
                            }],
                            Body: Expr.Tuple { Items: [Expr.Literal { Value: Atom tag }, Expr.Tuple { Items: var fields }] }
                        }]
                }
                || !IsWildcard(stack) || !MatchesVariables(fields, a, b)
                || !DistinctBindings([bound, a, b, .. prior]))
            {
                return null;
            }

            var steps = new List<ProtectedChainStep>();
            var values = new Dictionary<string, Term>(StringComparer.Ordinal) { [bound.Name] = constant };
            foreach (var call in calls)
            {
                if (call is not Expr.Call { Arguments: [Expr.Literal key, Expr.Call { Arguments: [var first, ..] arguments } query] } check
                    || !TryResolveOrdinaryCallTarget(query, out _) || !TryResolveOrdinaryCallTarget(check, out _)
                    || arguments.Count > 2 || !AttributeLiteral.TryNormalizeConstant(first, out var argument, values))
                {
                    return null;
                }

                Term? other = null;
                bool pass = arguments is [_, Expr.Variable variable] && input?.Name == variable.Name;
                if (!pass && arguments.Count == 2 && !AttributeLiteral.TryNormalizeConstant(arguments[1], out other, values))
                {
                    return null;
                }
                steps.Add(new(
                    query,
                    argument,
                    other,
                    pass,
                    check,
                    key.Value
                ));
            }

            return new(steps.ToArray(), kind, tag);
        }

        private bool TryEmitProtectedChains(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Patterns: [Erlang.Pattern.Tuple
                    {
                        Items: [
                        Erlang.Pattern.Variable first, Erlang.Pattern.Variable second, Erlang.Pattern.Variable values]
                    }],
                    Guard: Expr.Binary { Operator: ErlangOperators.AndAlso, Left: var left, Right: var right },
                    Body: Expr.Sequence
                    {
                        Items: [Expr.Match { Pattern: Erlang.Pattern.Variable bound, Value: var build },
                        Expr.Case
                        {
                            Value: Expr.Variable lookup, Clauses: [
                            { Guard: null, Patterns: [Erlang.Pattern.List { Tail: null, Items.Count: 0 }], Body: var empty },
                            { Guard: var test, Patterns: [Erlang.Pattern.Variable list], Body: var nonempty }]
                        }]
                    }
                }]
                || !DistinctBindings(
                    first,
                    second,
                    values,
                    bound,
                    list
                ) || lookup.Name != values.Name
                || !IsUnaryBif(left, AutoImportNames.IsAtom, first) || !IsUnaryBif(right, AutoImportNames.IsAtom, second)
                || !IsUnaryBif(test, AutoImportNames.IsList, list) || ReadTupleProducer(function) is not { } fixedFirst
                || !AttributeLiteral.TryNormalizeConstant(build, out var constant,
                    new Dictionary<string, Term>(StringComparer.Ordinal) { [first.Name] = fixedFirst })
                || ReadProtectedChain(
                    empty,
                    bound,
                    constant,
                    null,
                    first,
                    second,
                    values
                ) is not { } a
                || ReadProtectedChain(
                    nonempty,
                    bound,
                    constant,
                    values,
                    first,
                    second,
                    values,
                    list
                ) is not { } b)
            {
                return false;
            }

            int handler = Label();
            int propagate = Label();
            int next = Label();
            owner.EmitTuplePart(0, 2, 0);
            owner.Op(IsNil, LabelTag, next);
            owner.EmitTypedRegister(0, ProperListTypeBits);
            Emit(a, handler, propagate);
            Mark(next);
            Emit(b, Label(), Label());

            return true;

            void Emit(ProtectedChain chain, int caught, int resume)
            {
                int last = Array.FindLastIndex(chain.Steps, step => step.PassInput);
                int slot = last < 0 ? 0 : 1;
                EmitFrameAllocation(slot, slot + 1);
                if (slot != 0)
                {
                    SaveOutgoingX(0, 0);
                }
                owner.Op(TryEnter, YRegisterTag, slot);
                owner.Operand(LabelTag, caught);
                var at = location;
                for (int i = 0; i < chain.Steps.Length; i++)
                {
                    var step = chain.Steps[i];
                    if (step.PassInput)
                    {
                        ReloadOutgoingY(0, 1);
                        if (i == last)
                        {
                            owner.EmitSlotKills([0]);
                        }
                    }
                    else if (step.Second is not null)
                    {
                        owner.EmitConstant(step.Second, 1);
                    }
                    owner.EmitConstant(step.First, 0);
                    at = EmitBranchCall(step.Query, at);
                    owner.MoveRegister(
                        XRegisterTag,
                        0,
                        XRegisterTag,
                        1
                    );
                    owner.EmitConstant(step.Key, 0);
                    at = EmitBranchCall(step.Check, at);
                }
                owner.Op(TryEnd, YRegisterTag, slot);
                owner.EmitFrameReturn(slot + 1);
                Mark(caught);
                owner.Op(TryCase, YRegisterTag, slot);
                owner.Op(ExactEqualTest, LabelTag, resume);
                owner.EmitTypedRegister(0, AtomTypeBits);
                owner.LiteralOperand(chain.Class);
                owner.EmitTupleCheck(1, 2, resume);
                EmitOwnedRecordHeap(3, 2);
                EmitLookupTag(chain.Tag, 1);
                owner.EmitFrameReturn(slot + 1);
                Mark(resume);
                owner.Op(Raise, XRegisterTag, 2);
                owner.Operand(XRegisterTag, 1);
            }
        }
    }
}
