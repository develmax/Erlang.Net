using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // BuildRecursiveMapping has two kinds of terminal blocks for a nil-terminated
        // result. A filter, a different base value, a continuation or an extra row
        // must keep the ordinary generator's dispatch instead.
        private static bool HasBoxedMapExit(FunctionDefinition function)
        {
            return function.Clauses switch
            {
                [_,
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable bound], Body: Expr.Variable identity
                }] => DistinctBindings(bound) && identity.Name == bound.Name,
                [_,
                {
                    Guard: null, Patterns: [var nil], Body: Expr.Literal { Value: Nil }
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input],
                    Body: Expr.Call
                    {
                        Module: ErlangModuleNames.Module, Function: AutoImportNames.Error, DynamicRemote: false,
                        Arguments: [Expr.Tuple
                        {
                            Items: [
                            Expr.Literal { Value: Atom { Name: ErlangErrorReasons.BadGenerator } }, Expr.Variable bad]
                        }]
                    }
                }] => IsEmptyListPattern(nil) && DistinctBindings(input) && input.Name == bad.Name,
                _ => false
            };
        }

        private bool TryEmitGuardedProjectionScan(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not
                [
                { Patterns: [Erlang.Pattern.Variable source], Guard: { } guard, Body: var prepare },
                {
                    Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Variable head], Tail: Erlang.Pattern.Variable tail }],
                    Guard: { } condition, Body: Expr.Call { Arguments: [Expr.Variable rest] } step
                },
                { Patterns: [Erlang.Pattern.Variable input], Guard: null, Body: var fallback }
                ]
                || !DistinctBindings(source) || !DistinctBindings(head, tail) || !DistinctBindings(input)
                || !IsDirectStateBif(guard, AutoImportNames.IsBinary, source.Name)
                || ReadProjectionChain(prepare, source.Name) is not { Length: >= 2 } initial
                || !HasOrdinaryClosedTryTarget(step) || step.Function != function.Name || rest.Name != tail.Name
                || ReadHeadEqualityGuards(condition, head.Name) is not { Count: > 1 } comparisons
                || ReadProjectionChain(fallback, input.Name) is not { Length: >= 2 } terminal)
            {
                return false;
            }

            int retry = Label();
            int pass = Label();
            int finish = Label();
            owner.Op(IsBinary, LabelTag, retry);
            owner.Operand(XRegisterTag, 0);
            EmitProjectionExit(initial, 1, 0);
            Mark(retry);
            // The final clause consumes the entire incoming value. Keep the
            // source in X0 up to the last failing head comparison.
            owner.EmitNonemptyList(0, finish);
            owner.EmitListParts(
                0,
                XRegisterTag,
                1,
                XRegisterTag,
                2
            );
            for (int i = 0; i < comparisons.Count; i++)
            {
                var (value, exact) = comparisons[i];
                bool last = i + 1 == comparisons.Count;
                byte test = (last, exact) switch
                {
                    (true, true) => ExactEqualTest,
                    (true, false) => NumericEqualTest,
                    (false, true) => ExactNotEqualTest,
                    _ => NumericNotEqualTest
                };
                EmitListHeadTest(test, value, last ? finish : pass);
            }

            Mark(pass);
            owner.MoveToX0(XRegisterTag, 2);
            EmitRegisterTailTarget(step, 1);
            Mark(finish);
            EmitProjectionExit(terminal, 1, 0);

            return true;
        }

        private void EmitProjectionExit(EntryCall[] calls, int live, int source)
        {
            EmitFrameAllocation(live, 0);
            if (source != 0)
            {
                owner.MoveToX0(XRegisterTag, source);
            }

            var at = EmitProjectionChain(calls[..^1]);
            EmitPreparedFrameTail(calls[^1], at, 0);
        }

        private bool TryEmitPairedCellAccumulator(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not
                [
                { Guard: null, Patterns: [var empty, Erlang.Pattern.Variable initial], Body: var result },
                {
                    Guard: null,
                    Patterns: [
                            Erlang.Pattern.List { Items: [Erlang.Pattern.Variable a, Erlang.Pattern.Variable b], Tail: Erlang.Pattern.Variable tail },
                            Erlang.Pattern.Variable saved],
                    Body: Expr.Call
                    {
                        Module: null, DynamicRemote: false, Arguments: [
                                Expr.Variable rest, Expr.List
                        {
                            Items: [Expr.Call { Arguments: [Expr.List { Tail: null } pair, var parameter] } convert],
                            Tail: Expr.Variable accumulator
                        }]
                    } recur
                }
                ]
                || !IsEmptyListPattern(empty) || !DistinctBindings(initial) || !DistinctBindings(
                    a,
                    b,
                    tail,
                    saved
                )
                || ReadProjectionChain(result, initial.Name) is not { Length: >= 2 } finish
                || tail.Name != rest.Name || saved.Name != accumulator.Name || recur.Function != function.Name
                || !MatchesVariables(pair.Items, a, b) || !AttributeLiteral.TryNormalizeConstant(parameter, out var literal)
                || !TryResolveOrdinaryCallTarget(convert, out var module)
                || !entries.TryGetValue((function.Name, function.Arity), out int entry))
            {
                return false;
            }

            int failed = owner.nextLabel - 2;
            int done = Label();
            owner.EmitNonemptyList(0, done);
            owner.EmitListParts(
                0,
                XRegisterTag,
                2,
                XRegisterTag,
                3
            );
            // The second cell test must retain the original arguments on
            // failure. Only a complete pair can allocate its call frame.
            owner.EmitNonemptyList(3, failed);
            EmitFrameAllocation(4, 2, 2 * ConsHeapWords);
            SaveOutgoingX(1, 1);
            owner.EmitListParts(
                3,
                XRegisterTag,
                0,
                YRegisterTag,
                0
            );
            EmitBranchCons(() => owner.Operand(XRegisterTag, 0), null, 0);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 2), 0, 0);
            owner.EmitConstant(literal, 1);
            EmitBranchCall(convert with { Module = module }, location);
            EmitOwnedRecordHeap(ConsHeapWords, 1);
            owner.Op(PutList, XRegisterTag, 0);
            owner.Operand(YRegisterTag, 1);
            owner.Operand(XRegisterTag, 1);
            ReloadOutgoingY(0, 0);
            EmitTailLocal(entry, function.Arity, 2);
            Mark(done);
            owner.EmitNilTest(XRegisterTag, 0, failed);
            EmitProjectionExit(finish, function.Arity, 1);

            return true;
        }

        private bool TryEmitBoxedMapCall(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || !function.IsRecursiveListMapper || function.IsStrictRecursiveListMapper
                || !function.HasNilTerminatedMapperResult || !HasBoxedMapExit(function) || function.Arity != 1 || function.RecursiveGenerator is not
                {
                    Qualifiers: [ComprehensionQualifier.Generator { Strict: false, Source: var source }]
                }
                || function.Clauses[0] is not
                {
                    Guard: null, Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Variable item], Tail: Erlang.Pattern.Variable tail }],
                    Body: Expr.List
                    {
                        Items: [Expr.List { Tail: null, Items: [Expr.Call convert] }],
                        Tail: Expr.Call { Module: null, DynamicRemote: false } recur
                    }
                }
                || !DistinctBindings(item, tail) || !MatchesVariables(convert.Arguments, item)
                || !TryResolveOrdinaryCallTarget(convert, out var module)
                || recur.Function != function.Name || !MatchesVariables(recur.Arguments, tail)
                || !entries.TryGetValue((function.Name, 1), out int entry))
            {
                return false;
            }

            int done = Label();
            owner.EmitNonemptyList(0, done);
            EmitFrameAllocation(1, 1);
            owner.EmitListParts(
                0,
                XRegisterTag,
                0,
                YRegisterTag,
                0
            );
            var at = EmitBranchCall(convert with { Module = module }, location);
            owner.Op(Swap, YRegisterTag, 0);
            owner.Operand(XRegisterTag, 0);
            if (at != location)
            {
                owner.EmitLine(location);
            }

            owner.EmitFieldCall(1, entry);
            EmitOwnedRecordHeap(2 * ConsHeapWords, 1);
            EmitBranchCons(() => owner.Operand(YRegisterTag, 0), null, 1);
            EmitBranchCons(() => owner.Operand(XRegisterTag, 1), 0, 0);
            owner.EmitFrameReturn(1);
            if (source is Expr.Call
                {
                    Function: AutoImportNames.BinaryToList, Arguments.Count: 1, DynamicRemote: false
                } producer && owner.ResolvesErlangBif(producer))
            {
                Mark(done);
                owner.instructions.WriteByte(Return);
            }
            else
            {
                EmitRecursiveListMappingEnd(function, done);
            }

            return true;
        }

        private bool TryEmitMixedBinarySelector(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Arity != 1 || function.Clauses.Count < 4)
            {
                return false;
            }

            var atoms = new SortedDictionary<Atom, Term>(AtomDispatchOrder);
            Term? tuple = null;
            Term? alternative = null;
            foreach (var row in function.Clauses)
            {
                if (row.Guard is not null || !AttributeLiteral.TryNormalizeConstant(row.Body, out var value)
                    || value is not BitString)
                {
                    return false;
                }

                if (row.Patterns[0] is Erlang.Pattern.Literal { Value: Atom atom })
                {
                    if (!atoms.TryAdd(atom, value))
                    {
                        return false;
                    }
                }
                else if (tuple is null && row.Patterns[0] is Erlang.Pattern.Tuple fields
                    && ReadClosedTuplePatternLiteral(fields) is { } literal)
                {
                    tuple = literal;
                    alternative = value;
                }
                else
                {
                    return false;
                }
            }

            if (tuple is null || alternative is null)
            {
                return false;
            }

            int failure = owner.nextLabel - 2;
            int ordinary = Label();
            var branches = new Dictionary<Term, int>();
            foreach (var value in atoms.Values.Reverse().Distinct())
            {
                branches.Add(value, Label());
            }

            // The tuple domain is disjoint from atoms. An exact comparison
            // against a ground tuple preserves the incoming X0 on failure.
            owner.Op(ExactEqualTest, LabelTag, ordinary);
            owner.Operand(XRegisterTag, 0);
            owner.LiteralOperand(tuple);
            owner.EmitLiteralReturn(alternative);
            Mark(ordinary);
            EmitAtomMatrixSelection(0, failure, atoms.Select(pair => (pair.Key, branches[pair.Value])));
            foreach (var branch in branches)
            {
                Mark(branch.Value);
                owner.EmitLiteralReturn(branch.Key);
            }

            return true;
        }
    }
}
