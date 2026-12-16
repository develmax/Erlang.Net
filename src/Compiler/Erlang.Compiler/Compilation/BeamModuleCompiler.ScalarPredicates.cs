using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitScalarPredicateFlow(FunctionDefinition function, int failure)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure?.SelfName is not null || recursiveClosure?.GuardFailure is not null
                || function.IsInlineFailure || owner.receiveScratchRegisters is not null
                || owner.IsDeclaredNative((function.Name, function.Arity)) || function.Arity != 1
                || function.Clauses is not [{ Guard: null, Patterns: [var pattern], Body: var body }])
                return false;

            if (pattern is Erlang.Pattern.List { Items: [Erlang.Pattern.Variable head], Tail: Erlang.Pattern.Variable tail }
                && DistinctBindings(head, tail) && body is Expr.Binary
                {
                    Operator: ErlangOperators.AndAlso,
                    Left: Expr.Call test,
                    Right: Expr.Call { Arguments: [Expr.FunctionReference reference, Expr.Variable rest] } finish
                }
                && MatchesVariables(test.Arguments, head) && tail.Name == rest.Name && IsPredicateCall(test)
                && TryResolveOrdinaryCallTarget(finish, out _) && entries.TryGetValue((reference.Name, reference.Arity), out int target))
            {
                int no = Label();
                EmitProjectionTest(IsNonemptyList, 0, failure);
                EmitFrameAllocation(1, 1);
                owner.EmitListParts(
                    0,
                    XRegisterTag,
                    0,
                    YRegisterTag,
                    0
                );
                var site = EmitBranchCall(test, location);
                owner.EmitAtomTest(0, ErlangBooleanAtoms.True, no);
                owner.EmitClosureAllocation(0, 0, 1);
                owner.EmitDeclaredFunctionReference(reference, target, 0);
                ReloadOutgoingY(0, 1);
                EmitProtectedProjectionTail(finish, 1, site);
                Mark(no);
                owner.EmitConstant(Term.A(ErlangBooleanAtoms.False), 0);
                owner.EmitFrameReturn(1);

                return true;
            }

            if (pattern is not Erlang.Pattern.Variable input || IsWildcard(input))
                return false;

            if (body is Expr.Unary { Operator: ErlangOperators.Not, Operand: Expr.Call { Arguments: [Expr.Variable first, ..] } check }
                && first.Name == input.Name && IsPredicateCall(check) && check.Arguments.Skip(1).All(a => TryFoldSourceConstant(a, out _)))
            {
                EmitFrameAllocation(1, 0);
                for (int i = check.Arguments.Count - 1; i > 0; i--)
                {
                    TryFoldSourceConstant(check.Arguments[i], out var value);
                    owner.EmitConstant(value, i);
                }

                EmitBranchCall(check, location);
                owner.Op(BifTwo, LabelTag, 0);
                owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, ErlangOperators.ExactEqual, 2));
                owner.EmitTypedRegister(0, AtomTypeBits);
                owner.LiteralOperand(Term.A(ErlangBooleanAtoms.False));
                owner.Operand(XRegisterTag, 0);
                owner.EmitFrameReturn(0);

                return true;
            }

            if (body is Expr.Binary
                {
                    Operator: ErlangOperators.AndAlso,
                    Left: Expr.Binary { Operator: ErlangOperators.LessOrEqual, Left: Expr.Literal { Value: Integer lo }, Right: Expr.Variable lower },
                    Right: Expr.Binary { Operator: ErlangOperators.LessOrEqual, Left: Expr.Variable upper, Right: Expr.Literal { Value: Integer hi } }
                }
                && lower.Name == input.Name && upper.Name == input.Name && lo.Value <= hi.Value)
            {
                int reject = Label();
                owner.Op(IsGreaterOrEqual, LabelTag, reject);
                owner.Operand(XRegisterTag, 0);
                owner.LiteralOperand(lo);
                owner.Op(BifTwo, LabelTag, 0);
                owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, ErlangOperators.GreaterOrEqual, 2));
                owner.LiteralOperand(hi);
                owner.EmitTypedRegister(0, AnyTypeBits, lower: TermOrderLowerBound(lo));
                owner.Operand(XRegisterTag, 0);
                owner.instructions.WriteByte(BeamEmissionFormat.Return);
                Mark(reject);
                owner.EmitConstant(Term.A(ErlangBooleanAtoms.False), 0);
                owner.instructions.WriteByte(BeamEmissionFormat.Return);

                return true;
            }

            if (body is not Expr.Binary { Operator: ErlangOperators.OrElse })
                return false;

            var probes = new List<Expr.Call>();
            var members = new List<Integer>();
            foreach (var expression in Disjoin(body))
            {
                if (expression is Expr.Call predicate && members.Count == 0
                    && MatchesVariables(predicate.Arguments, input) && IsPredicateCall(predicate))
                    probes.Add(predicate);
                else if (expression is Expr.Binary
                {
                    Operator: ErlangOperators.NumericEqual, Left: Expr.Variable operand, Right: Expr.Literal { Value: Integer value }
                } && operand.Name == input.Name)
                    members.Add(value);
                else
                    return false;
            }

            if (probes.Count == 0 && members.Count != 2 || probes.Count != 0 && members.Count is not (0 or 2))
                return false;

            int frame = probes.Count == 0 ? 0 : 1;
            if (frame != 0)
            {
                EmitFrameAllocation(1, 1);
                SaveOutgoingX(0, 0);
                int count = members.Count == 0 ? probes.Count - 1 : probes.Count;
                int matched = count > 1 ? Label() : 0;
                int continuation = Label();
                var at = location;
                for (int index = 0; index < count; index++)
                {
                    if (index != 0)
                        ReloadOutgoingY(0, 0);

                    at = EmitBranchCall(probes[index], at);
                    bool last = index + 1 == count;
                    owner.Op(last ? ExactEqualTest : ExactNotEqualTest, LabelTag, last ? continuation : matched);
                    owner.Operand(XRegisterTag, 0);
                    owner.LiteralOperand(Term.A(ErlangBooleanAtoms.True));
                }

                if (count > 1)
                    Mark(matched);
                owner.EmitFrameReturn(1);
                Mark(continuation);
                if (members.Count == 0)
                {
                    ReloadOutgoingY(0, 0);
                    EmitProtectedProjectionTail(probes[^1], 1, at);

                    return true;
                }
            }

            int second = Label();
            int tag = frame == 0 ? XRegisterTag : YRegisterTag;
            owner.Op(NumericEqualTest, LabelTag, second);
            owner.Operand(tag, 0);
            owner.LiteralOperand(members[0]);
            owner.EmitConstant(Term.A(ErlangBooleanAtoms.True), 0);
            ReturnValue();
            Mark(second);
            owner.Op(BifTwo, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, ErlangOperators.NumericEqual, 2));
            owner.Operand(tag, 0);
            owner.LiteralOperand(members[1]);
            owner.Operand(XRegisterTag, 0);
            ReturnValue();

            return true;

            void ReturnValue()
            {
                if (frame == 0)
                    owner.instructions.WriteByte(BeamEmissionFormat.Return);
                else
                    owner.EmitFrameReturn(1);
            }

            static IEnumerable<Expr> Disjoin(Expr expression)
            {
                if (expression is Expr.Binary { Operator: ErlangOperators.OrElse } branch)
                    return Disjoin(branch.Left).Concat(Disjoin(branch.Right));

                return [expression];
            }
        }

        // The final argument of andalso/orelse is returned directly. Its
        // successful values must be boolean before treating the call as a test.
        private bool IsPredicateCall(Expr.Call call)
        {
            var pending = new HashSet<(string, int)>();

            return TryResolveOrdinaryCallTarget(call, out _) && Boolean(call);

            bool Boolean(Expr expression)
            {
                if (HasProvenBooleanResult(expression))
                    return true;

                if (expression is Expr.Binary { Operator: ErlangOperators.AndAlso or ErlangOperators.OrElse } logical)
                    return Boolean(logical.Right);

                if (expression is not Expr.Call { Module: null, DynamicRemote: false } local)
                    return false;

                var key = (local.Function, local.Arguments.Count);
                if (!localFunctions.TryGetValue(key, out var target) || target.IsInlineFailure
                    || owner.IsDeclaredNative(key) || !pending.Add(key))
                    return false;

                bool boolean = target.Clauses.All(c => Boolean(c.Body));
                pending.Remove(key);

                return boolean;
            }
        }
    }
}
