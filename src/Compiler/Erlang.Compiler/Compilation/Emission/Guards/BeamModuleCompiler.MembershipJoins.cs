using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record ConstantMembership(Expr.Call Operation, Term[] Constants);

        private ConstantMembership? ReadConstantMembership(Expr expression, string input)
        {
            if (expression is not Expr.Call { Module: ListModuleNames.Module, DynamicRemote: false } call
                || !owner.HasBooleanCallResult(call, false)
                || (call.Function, call.Arguments.Count) is not ((ListModuleNames.Member, 2) or (ListModuleNames.KeyMember, 3))
                || call.Arguments[^1] is not Expr.Variable read || read.Name != input
                || ReadProductConstants(call.Arguments.SkipLast(1)) is not { } constants)
            {
                return null;
            }

            return new(call, constants);
        }

        private BeamSourceLocation EmitConstantMembership(
            ConstantMembership item,
            BeamSourceLocation previous,
            int inputTag,
            int source,
            bool retire = false
        )
        {
            int register = item.Constants.Length;
            for (int index = register - 1; index > 0; index--)
            {
                owner.EmitConstant(item.Constants[index], index);
            }
            owner.MoveRegister(
                inputTag,
                source,
                XRegisterTag,
                register
            );
            if (retire)
            {
                owner.EmitSlotKills([source]);
            }
            owner.EmitConstant(item.Constants[0], 0);

            return EmitBranchCall(item.Operation, previous);
        }

        private bool TryEmitSharedMembershipResult(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || owner.receiveScratchRegisters is not null
                || function.Clauses is not [
                    { Guard: null, Patterns: [Erlang.Pattern.Variable input], Body: Expr.Case decision }]
                || IsWildcard(input) || !ReadBooleanBranches(decision, out var accepted, out var rejected))
            {
                return false;
            }

            var checks = new List<ConstantMembership>();
            bool sharedMiss = false;
            if (decision.Value is Expr.Binary { Operator: ErlangOperators.OrElse })
            {
                if (!Collect(decision.Value))
                {
                    return false;
                }
            }
            else if (ReadConstantMembership(decision.Value, input.Name) is { } first
                && rejected is Expr.Case alternative
                && ReadConstantMembership(alternative.Value, input.Name) is { } second
                && ReadBooleanBranches(alternative, out var selected, out var otherwise)
                && SameExit(accepted, otherwise))
            {
                checks.Add(first);
                checks.Add(second);
                accepted = selected;
                rejected = otherwise;
                sharedMiss = true;
            }
            else
            {
                return false;
            }

            if (PlanExit(accepted) is not { } success || PlanExit(rejected) is not { } failure)
            {
                return false;
            }

            EmitBranchFrame(1, 0);
            int join = Label();
            var at = location;
            for (int i = 0; i < checks.Count; i++)
            {
                at = EmitConstantMembership(
                    checks[i],
                    at,
                    i == 0 ? XRegisterTag : YRegisterTag,
                    0
                );
                if (i < checks.Count - 1)
                {
                    owner.Op(ExactNotEqualTest, LabelTag, join);
                    owner.Operand(XRegisterTag, 0);
                    owner.LiteralOperand(Term.A(ErlangBooleanAtoms.True));
                }
            }
            int fallthrough = sharedMiss ? join : Label();
            owner.EmitAtomTest(0, ErlangBooleanAtoms.True, fallthrough);
            if (!sharedMiss)
            {
                Mark(join);
            }
            success(at);
            Mark(fallthrough);
            failure(at);

            return true;

            bool Collect(Expr node)
            {
                if (node is Expr.Binary { Operator: ErlangOperators.OrElse } tree)
                {
                    return Collect(tree.Left) && Collect(tree.Right);
                }
                if (ReadConstantMembership(node, input.Name) is not { } test)
                {
                    return false;
                }
                checks.Add(test);

                return true;
            }

            bool SameExit(Expr left, Expr right) => left is Expr.Variable a && right is Expr.Variable b && a.Name == b.Name
                || left is Expr.Call { Module: null, DynamicRemote: false } x && right is Expr.Call { Module: null, DynamicRemote: false } y
                && x.Function == y.Function && x.Arguments.SequenceEqual(y.Arguments);

            Action<BeamSourceLocation>? PlanExit(Expr result)
            {
                if (result is Expr.Variable keep && keep.Name == input.Name)
                {
                    return _ =>
                    {
                        ReloadOutgoingY(0, 0);
                        owner.EmitFrameReturn(1);
                    };
                }
                if (result is not Expr.Call { Arguments: [.., Expr.Variable forwarded] } tail
                    || !HasOrdinaryClosedTryTarget(tail) || forwarded.Name != input.Name
                    || ReadProductConstants(tail.Arguments.SkipLast(1)) is not { } prefix)
                {
                    return null;
                }

                return previous =>
                {
                    ReloadOutgoingY(0, prefix.Length);
                    for (int i = prefix.Length - 1; i >= 0; i--)
                    {
                        owner.EmitConstant(prefix[i], i);
                    }
                    EmitRetiredBranch(tail, 1, previous);
                };
            }
        }

        private bool HasProjectedFoldAtom(FunctionDefinition target, int parameter)
        {
            if (!CanUseEntryTypeFacts())
            {
                return false;
            }

            return HasOnlyLocalCalls(target, target.Arity, Proves);

            bool Proves(FunctionDefinition caller, Expr.Call call)
            {
                if (call.Arguments[parameter] is Expr.Literal { Value: Atom })
                {
                    return true;
                }
                if (call.Arguments[parameter] is not Expr.Variable variable || variable.Name == VariableScopeNames.Wildcard)
                {
                    return false;
                }

                foreach (var expression in caller.Clauses.SelectMany(row => LocalFunctionEntries.Walk(row.Body)).OfType<Expr.Case>())
                {
                    if (expression.Value is not Expr.Call { Module: null, DynamicRemote: false, Arguments.Count: 3 } source
                        || !localFunctions.TryGetValue((source.Function, 3), out var producer))
                    {
                        continue;
                    }
                    foreach (var row in expression.Clauses)
                    {
                        if (row.Patterns is [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom success }, var payload] }]
                            && ReadEventRecord(payload) is { } output && output.Fields.TryGetValue(variable.Name, out int field)
                            && HasUnshadowedInvocation(row, call)
                            && ReadSubtractedRecordFold(producer) is { } flow && flow.Success.Equals(success)
                            && flow.Record == output.Tag.Name && flow.Width == output.Count && flow.Seed.Items[field] is Atom
                            && flow.Branches.Where(branch => branch.Field == field).All(branch => branch.Type == AtomTypeBits))
                        {
                            return true;
                        }
                    }
                }

                return false;
            }
        }

        private bool TryEmitConditionalProjectionIdentity(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || owner.receiveScratchRegisters is not null
                || function.Clauses is not [
                {
                    Guard: null, Patterns: [var pattern, Erlang.Pattern.Variable input],
                    Body: Expr.Case
                    {
                        Value: Expr.Call { Arguments.Count: 0 } probe,
                        Clauses: [
                        { Guard: null, Patterns: [var matched], Body: Expr.Call tail },
                        { Guard: null, Patterns: [var ignored], Body: Expr.Variable identity }]
                    }
                },
                { Guard: null, Patterns: [var first, Erlang.Pattern.Variable second], Body: Expr.Variable defaultValue }]
                || UnwrapTerminalPattern(pattern) is not (Erlang.Pattern.Literal { Value: Atom key }, var alias)
                || alias == input.Name || IsWildcard(input) || !IsEffectWildcard(ignored)
                || identity.Name != input.Name || defaultValue.Name != second.Name || IsWildcard(second)
                || !IndependentVariables([first], second) || !IsProductOperation(probe)
                || !MatchesVariables(tail.Arguments, input) || !HasOrdinaryClosedTryTarget(tail)
                || ReadClosedPattern(matched) is not { } literal
                || !HasProjectedFoldAtom(function, 0))
            {
                return false;
            }

            int fallback = Label();
            int pass = Label();
            owner.EmitAtomTest(
                0,
                key.Name,
                fallback,
                AtomTypeBits
            );
            EmitFrameAllocation(2, 1);
            SaveOutgoingX(1, 0);
            var at = EmitBranchCall(probe, location);
            owner.Op(ExactEqualTest, LabelTag, pass);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(literal);
            ReloadOutgoingY(0, 0);
            EmitRetiredBranch(tail, 1, at);
            Mark(pass);
            ReloadOutgoingY(0, 0);
            owner.EmitFrameReturn(1);
            Mark(fallback);
            owner.MoveToX0(XRegisterTag, 1);
            owner.instructions.WriteByte(Return);

            return true;
        }
    }
}
