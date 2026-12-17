using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitPrefixListChoice(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || owner.IsDeclaredNative((function.Name, function.Arity)) || function.Clauses is not [
                {
                    Guard: null, Patterns: [var rewrite], Body: Expr.Call
                    {
                        Arguments: [
                        Expr.Binary { Operator: ErlangOperators.Append, Left: var prefix, Right: Expr.Variable rest } append]
                    } retry
                },
                {
                    Guard: null, Patterns: [var process], Body: Expr.Case
                    {
                        Value: Expr.Call { Arguments: [Expr.Variable input, var options] } read, Clauses: [
                        { Guard: null, Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Variable only], Tail: null }], Body: Expr.Call direct },
                        {
                            Guard: null, Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Variable head], Tail: Erlang.Pattern.Variable tail }],
                            Body: Expr.Tuple
                            {
                                Items: [Expr.Literal { Value: Atom tag }, Expr.Call
                                {
                                    Arguments: [Expr.FunctionReference reference,
                                Expr.List { Items: [Expr.Variable first], Tail: Expr.Variable others }]
                                } convert]
                            }
                        }]
                    } choice
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable original], Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Call { Arguments: [var message, Expr.List { Items: [Expr.Variable arg], Tail: null }] } report, var failure]
                    }
                }]
                || ReadPrefixKeys(rewrite, out var rewritten) is not { Length: > 0 } a || rewritten is null
                || ReadPrefixKeys(process, out var parsed) is not { Length: > 0 } b || parsed is null || a[0].Equals(b[0])
                || !DistinctBindings(rewritten) || !DistinctBindings(parsed, only) || !DistinctBindings(parsed, head, tail) || IsWildcard(original)
                || rewritten.Name != rest.Name || input.Name != parsed.Name || first.Name != head.Name || others.Name != tail.Name
                || !MatchesVariables(direct.Arguments, only) || original.Name != arg.Name || !entries.TryGetValue((reference.Name, reference.Arity), out int entry)
                || !new[] { retry, read, direct, convert, report }.All(call => TryResolveOrdinaryCallTarget(call, out _))
                || !TryFoldSourceConstant(prefix, out var value) || !TryFoldSourceConstant(options, out var optionsValue)
                || !TryFoldSourceConstant(message, out var format) || !TryFoldSourceConstant(failure, out var error))
                return false;

            int normal = Label();
            int many = Label();
            int replace = Label();
            int other = Label();
            int invalid = Label();
            owner.EmitNonemptyList(0, other);
            owner.EmitListParts(
                0,
                XRegisterTag,
                1,
                XRegisterTag,
                2
            );
            EmitLiteralBranches(
                1,
                other,
                (a[0], replace),
                (b[0], normal)
            );
            Mark(normal);
            Scan(b);
            owner.EmitConstant(optionsValue, 1);
            owner.MoveToX0(XRegisterTag, 2);
            var at = EmitBranchCall(read, location);
            owner.EmitNonemptyList(0, invalid);
            owner.EmitListParts(
                0,
                XRegisterTag,
                1,
                XRegisterTag,
                2
            );
            EmitProjectionTest(IsNil, 2, many);
            owner.MoveToX0(XRegisterTag, 1);
            EmitProtectedProjectionTail(direct, 0, at);
            Mark(many);
            owner.EmitClosureAllocation(0, 1, 1);
            owner.EmitDeclaredFunctionReference(reference, entry, 1);
            owner.Op(Swap, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            EmitBranchCall(convert, at);
            EmitOwnedRecordHeap(3, 1);
            owner.EmitTagMatchTuple(0, (AtomTag, owner.Intern(tag.Name)), (XRegisterTag, 0));
            owner.EmitFrameReturn(0);
            Mark(replace);
            Scan(a);
            owner.MoveRegister(
                XRegisterTag,
                2,
                XRegisterTag,
                1
            );
            owner.EmitConstant(value, 0);
            at = location;
            owner.EmitArithmeticLine(append.SourceLine, ref at);
            Call(ErlangModuleNames.Module, ErlangOperators.Append, 2);
            EmitProtectedProjectionTail(retry, 0, at);
            Mark(other);
            EmitFrameAllocation(1, 0, ConsHeapWords);
            EmitWindowSingleton(XRegisterTag, 0, 1);
            owner.EmitConstant(format, 0);
            EmitBranchCall(report, location);
            owner.EmitConstant(error, 0);
            owner.EmitFrameReturn(0);
            Mark(invalid);
            EmitCaseEnd(CaseSourceLocation(choice));

            return true;

            void Scan(Integer[] keys)
            {
                foreach (var key in keys.Skip(1))
                {
                    owner.EmitNonemptyList(2, other);
                    owner.EmitListParts(
                        2,
                        XRegisterTag,
                        1,
                        XRegisterTag,
                        2
                    );
                    owner.Op(ExactEqualTest, LabelTag, other);
                    owner.Operand(XRegisterTag, 1);
                    owner.LiteralOperand(key);
                }

                EmitFrameAllocation(3, 0);
            }
        }
    }
}
