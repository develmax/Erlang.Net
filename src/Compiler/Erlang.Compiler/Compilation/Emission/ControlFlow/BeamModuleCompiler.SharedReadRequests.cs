using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // Propagate an invariant argument through a request tuple. The
        // fallback of the outer receive returns the original value, whereas
        // a failed match after the projection raises case_clause.
        private bool TryEmitSharedReadRequest(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null
                || function.IsInlineFailure || owner.IsDeclaredNative((function.Name, function.Arity))
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Variable source, Erlang.Pattern.Variable option, Erlang.Pattern.Variable position],
                        Body: Expr.Sequence
                        {
                            Items: [
                            Expr.Match { Pattern: Erlang.Pattern.Variable bound, Value: var setting },
                            Expr.Case
                            {
                                Value: Expr.Call
                                {
                                    Arguments: [Expr.Variable input, Expr.Tuple
                                    {
                                        Items: [.., Expr.List { Items: [Expr.Variable offset], Tail: null }]
                                    } request]
                                } read,
                                Clauses: [
                                {
                                    Guard: null,
                                    Patterns: [Erlang.Pattern.Tuple
                                    {
                                        Items: [Erlang.Pattern.Literal { Value: Atom ok },
                                            Erlang.Pattern.Variable data, Erlang.Pattern.Variable end]
                                    }],
                                    Body: Expr.Case
                                    {
                                        Value: Expr.Call parse,
                                        Clauses: [
                                        {
                                            Guard: null,
                                            Patterns: [Erlang.Pattern.Tuple
                                            {
                                                Items: [Erlang.Pattern.Literal { Value: Atom valid },
                                                        Erlang.Pattern.Variable decoded]
                                            }],
                                            Body: Expr.Tuple
                                            {
                                                Items: [Expr.Literal { Value: Atom success },
                                                        Expr.Variable returned, Expr.Variable next]
                                            }
                                        },
                                        {
                                            Guard: null,
                                            Patterns: [Erlang.Pattern.Tuple
                                            {
                                                Items: [Erlang.Pattern.Literal { Value: Atom bad },
                                                        Erlang.Pattern.Tuple
                                                {
                                                    Items: [Erlang.Pattern.Variable line,
                                                            Erlang.Pattern.Literal { Value: Atom kind }, Erlang.Pattern.Variable detail]
                                                }]
                                            }],
                                            Body: Expr.Tuple
                                            {
                                                Items: [Expr.Literal { Value: Atom failure }, Expr.Variable where,
                                                            Expr.Tuple { Items: [Expr.Literal { Value: Atom category }, Expr.Variable why] }]
                                            }
                                        }]
                                    }
                                },
                                {
                                    Guard: null,
                                    Patterns: [Erlang.Pattern.Tuple
                                    {
                                        Items: [Erlang.Pattern.Literal { Value: Atom error },
                                            Erlang.Pattern.Variable reason, Erlang.Pattern.Variable stop]
                                    }],
                                    Body: Expr.Tuple { Items: [Expr.Literal { Value: Atom rejected }, Expr.Variable final, Expr.Variable problem] }
                                },
                                {
                                    Guard: null,
                                    Patterns: [Erlang.Pattern.Tuple
                                    {
                                        Items: [Erlang.Pattern.Literal { Value: Atom finished },
                                            Erlang.Pattern.Variable ignored]
                                    }], Body: var terminal
                                },
                                { Guard: null, Patterns: [Erlang.Pattern.Variable any], Body: Expr.Variable pass }]
                            }]
                        }
                    }]
                || !DistinctBindings(
                    source,
                    option,
                    position,
                    bound,
                    data,
                    end,
                    decoded
                )
                || !DistinctBindings(
                    source,
                    option,
                    position,
                    bound,
                    data,
                    end,
                    line,
                    detail
                )
                || !DistinctBindings(
                    source,
                    option,
                    position,
                    bound,
                    reason,
                    stop
                )
                || !DistinctBindings(
                    source,
                    option,
                    position,
                    bound,
                    any
                )
                || !IndependentVariables(
                    [ignored],
                    source,
                    option,
                    position,
                    bound
                )
                || ok.Equals(error) || valid.Equals(bad)
                || option.Name == bound.Name || input.Name != source.Name || offset.Name != position.Name
                || !TryFoldSourceConstant(setting, out var constant) || !TryResolveOrdinaryCallTarget(read, out _)
                || !MatchesVariables(parse.Arguments, data) || !TryResolveOrdinaryCallTarget(parse, out _)
                || decoded.Name != returned.Name || next.Name != end.Name || line.Name != where.Name || detail.Name != why.Name
                || final.Name != stop.Name || problem.Name != reason.Name || !TryFoldSourceConstant(terminal, out var done)
                || pass.Name != any.Name || !HasOnlyLocalCalls(function, 3, (_, site) =>
                    TryFoldSourceConstant(site.Arguments[1], out var initial) && initial is Nil))
                return false;

            var fields = new List<Term>();
            foreach (var item in request.Items.SkipLast(1))
            {
                if (item is Expr.Variable v && v.Name == bound.Name)
                    fields.Add(constant);
                else if (item is Expr.Variable parameter && parameter.Name == option.Name)
                    fields.Add(Nil.Value);
                else if (TryFoldSourceConstant(item, out var literal))
                    fields.Add(literal);
                else
                    return false;
            }

            int triple = Label();
            int accepted = Label();
            int successRow = Label();
            int failureRow = Label();
            int errorRow = Label();
            int pair = Label();
            int exit = Label();
            int unmatched = Label();
            EmitFrameAllocation(3, 1, request.Items.Count + 1 + ConsHeapWords);
            EmitFrameInitialization(0, 1);
            EmitFormatCons(
                XRegisterTag,
                2,
                null,
                0,
                1
            );
            owner.EmitTupleHeader(XRegisterTag, request.Items.Count, 1);
            foreach (var field in fields)
                owner.LiteralOperand(field);

            owner.Operand(XRegisterTag, 1);
            var at = EmitBranchCall(read, location);
            owner.EmitTupleArityDispatch(exit, [(2, pair), (3, triple)]);
            Mark(triple);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitTuplePart(0, 1, 2);
            SaveRequestField(0, 2, 0);
            EmitLiteralBranches(
                1,
                exit,
                (ok, accepted),
                (error, errorRow)
            );
            Mark(accepted);
            owner.MoveRegister(
                XRegisterTag,
                2,
                XRegisterTag,
                0
            );
            EmitBranchCall(parse, at);
            EmitTupleArityGuard(0, 2, unmatched);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitTuplePart(0, 1, 2);
            EmitLiteralBranches(
                1,
                unmatched,
                (valid, successRow),
                (bad, failureRow)
            );
            Mark(successRow);
            EmitOwnedRecordHeap(4, 3);
            owner.EmitTagMatchTuple(
                0,
                (AtomTag, owner.Intern(success.Name)),
                (XRegisterTag, 2),
                (YRegisterTag, 0)
            );
            owner.EmitFrameReturn(1);
            Mark(failureRow);
            EmitTupleArityGuard(2, 3, unmatched);
            owner.EmitTuplePart(2, 1, 1);
            owner.EmitAtomTest(1, kind.Name, unmatched);
            EmitOwnedRecordHeap(7, 3);
            owner.EmitTuplePart(2, 0, 0);
            owner.EmitTuplePart(2, 2, 1);
            owner.EmitTagMatchTuple(1, (AtomTag, owner.Intern(category.Name)), (XRegisterTag, 1));
            owner.EmitTagMatchTuple(
                0,
                (AtomTag, owner.Intern(failure.Name)),
                (XRegisterTag, 0),
                (XRegisterTag, 1)
            );
            owner.EmitFrameReturn(1);
            Mark(errorRow);
            EmitOwnedRecordHeap(4, 3);
            owner.EmitTagMatchTuple(
                0,
                (AtomTag, owner.Intern(rejected.Name)),
                (YRegisterTag, 0),
                (XRegisterTag, 2)
            );
            owner.EmitFrameReturn(1);
            Mark(pair);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitAtomTest(1, finished.Name, exit);
            owner.EmitConstant(done, 0);
            owner.EmitFrameReturn(1);
            Mark(exit);
            owner.EmitFrameReturn(1);
            Mark(unmatched);
            owner.Op(CaseEnd, XRegisterTag, 0);

            return true;
        }
    }
}
