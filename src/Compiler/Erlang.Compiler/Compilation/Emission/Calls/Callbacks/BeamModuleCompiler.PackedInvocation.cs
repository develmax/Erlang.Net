using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitPackedInvocation(FunctionDefinition function)
        {
            if (recursiveClosure is not null || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || function.Arity < 1 || function.Clauses is not [
                {
                    Guard: null, Body: Expr.Sequence
                    {
                        Items: [Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable saved, Value: Expr.List
                            {
                                Tail: null,
                                Items: [Expr.Call { Arguments.Count: 0, Function: AutoImportNames.Self or AutoImportNames.Node } current, ..]
                            } args
                        },
                    Expr.Call { Arguments: [Expr.Literal first, Expr.Literal second, Expr.Variable value] } invoke]
                    }
                } row]
                || saved.Name != value.Name || IsWildcard(saved) || !IndependentVariables(row.Patterns, saved) || row.Patterns.Any(IsWildcard)
                || !MatchesVariables(args.Items.Skip(1).ToArray(), row.Patterns.Cast<Erlang.Pattern.Variable>().ToArray())
                || !owner.ResolvesErlangBif(current) || !TryResolveOrdinaryCallTarget(invoke, out _))
            {
                return false;
            }

            int count = function.Arity;
            EmitOwnedRecordHeap((count + 1) * ConsHeapWords, count);
            owner.Op(BifZero, BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, current.Function, 0));
            owner.Operand(XRegisterTag, count);
            for (int i = count - 1; i >= 0; i--)
            {
                EmitBranchCons(() => owner.Operand(XRegisterTag, i), i + 1 == count ? null : i + 1, i);
            }

            EmitBranchCons(() => owner.Operand(XRegisterTag, count), 0, 2);
            owner.EmitConstant(second.Value, 1);
            owner.EmitConstant(first.Value, 0);
            EmitPreparedTail(invoke, location);

            return true;
        }

        private bool TryEmitCheckedThrowResult(FunctionDefinition function)
        {
            if (recursiveClosure is not null || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || function.Clauses is not [
                {
                    Guard: null, Body: Expr.Case
                    {
                        Value: Expr.Call attempt, Clauses: [
                        { Guard: null } normal,
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom failure }, Erlang.Pattern.Variable reason] }],
                            Body: Expr.Call
                            {
                                Arguments: [Expr.Tuple
                                {
                                    Items: [Expr.Literal outer,
                            Expr.Tuple { Items: [Expr.Literal inner, Expr.Variable error] }]
                                }]
                            } thrown
                        }]
                    } choice
                } row]
                || !IndependentVariables(row.Patterns, reason) || row.Patterns.Any(IsWildcard) || IsWildcard(reason)
                || !MatchesVariables(attempt.Arguments, row.Patterns.Cast<Erlang.Pattern.Variable>().ToArray()) || error.Name != reason.Name
                || !TryResolveOrdinaryCallTarget(attempt, out _) || ReadStackFreeThrow(thrown) is not { } raise)
            {
                return false;
            }

            if (normal is { Patterns: [Erlang.Pattern.Literal { Value: Atom ok }], Body: Expr.Literal returned } && ok.Equals(returned.Value))
            {
                int atom = Label();
                int invalid = Label();
                EmitFrameAllocation(function.Arity, 0);
                var at = EmitBranchCall(attempt, location);
                EmitCheckedPairSelector(failure, atom, invalid);
                EmitOwnedRecordHeap(6, 1);
                owner.EmitTuplePart(0, 1, 0);
                Throw(0, at);
                Mark(atom);
                owner.EmitAtomTest(0, ok.Name, invalid);
                owner.EmitFrameReturn();
                Mark(invalid);
                EmitCaseEnd(CaseSourceLocation(choice));

                return true;
            }

            if (normal is not
                {
                    Patterns: [Erlang.Pattern.Tuple
                    {
                        Items: [
                    Erlang.Pattern.Literal { Value: Atom success }, Erlang.Pattern.Variable member]
                    }], Body: Expr.Variable result
                }
                || failure.Equals(success) || !IndependentVariables(row.Patterns, member) || IsWildcard(member) || member.Name != result.Name)
            {
                return false;
            }

            int good = Label();
            int fail = Label();
            int bad = Label();
            EmitFrameAllocation(function.Arity, 0);
            var previous = EmitBranchCall(attempt, location);
            EmitTupleArityGuard(0, 2, bad);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitTuplePart(0, 1, 2);
            EmitAtomMatrixSelection(1, bad, new[] { (success, good), (failure, fail) }
                .OrderBy(x => x.Item1, Comparer<Atom>.Create(CompareAtoms)));
            Mark(good);
            owner.MoveToX0(XRegisterTag, 2);
            owner.EmitFrameReturn();
            Mark(fail);
            EmitOwnedRecordHeap(6, 3);
            Throw(2, previous);
            Mark(bad);
            EmitCaseEnd(CaseSourceLocation(choice));

            return true;

            void Throw(int source, BeamSourceLocation at)
            {
                owner.EmitTupleHeader(XRegisterTag, 2);
                owner.LiteralOperand(inner.Value);
                owner.Operand(XRegisterTag, source);
                owner.EmitTupleHeader(XRegisterTag, 2, 1);
                owner.LiteralOperand(outer.Value);
                owner.Operand(XRegisterTag, 0);
                owner.EmitConstant(Nil.Value, 2);
                owner.EmitConstant(Term.A(ErlangExceptionClasses.Throw), 0);
                EmitBranchTail(raise, 0, at);
            }
        }
    }
}
