using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitProjectionSelections(FunctionDefinition function, int failure)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null
                || function.IsInlineFailure || owner.IsDeclaredNative((function.Name, function.Arity)))
                return false;

            return TryEmitCallPrefixDispatch(function) || TryEmitTaggedStringAlternatives(function, failure);
        }

        private bool TryEmitCallPrefixDispatch(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable parent, Erlang.Pattern.Variable input],
                    Body: Expr.Case { Value: Expr.Call project, Clauses: [_, _, .., { Guard: null, Patterns: [var other], Body: var defaultBody }] } choice
                }] || !DistinctBindings(parent, input) || !MatchesVariables(project.Arguments, input)
                || !TryResolveOrdinaryCallTarget(project, out _) || !IsWildcard(other) || !TryFoldSourceConstant(defaultBody, out var fallback))
                return false;

            var leaves = new Dictionary<Term, PrefixDispatch>();
            foreach (var clause in choice.Clauses.SkipLast(1))
            {
                if (clause is not { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Cons name }] } || leaves.ContainsKey(name))
                    return false;

                if (TryFoldSourceConstant(clause.Body, out var literal))
                    leaves.Add(name, new(0, _ => Return(literal)));
                else if (clause.Body is Expr.Sequence
                {
                    Items: [
                    Expr.Match { Pattern: Erlang.Pattern.Variable bound, Value: Expr.Call combine },
                    Expr.Case
                    {
                        Value: Expr.Call check, Clauses: [
                        { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom expected }], Body: var yes },
                        { Guard: null, Patterns: [var ignored], Body: var no }]
                    }]
                }
                    && DistinctBindings(parent, input, bound) && IsWildcard(ignored)
                    && MatchesVariables(combine.Arguments, parent, input) && MatchesVariables(check.Arguments, bound)
                    && TryResolveOrdinaryCallTarget(combine, out _) && TryResolveOrdinaryCallTarget(check, out _)
                    && TryFoldSourceConstant(yes, out var matched) && TryFoldSourceConstant(no, out var missed))
                {
                    leaves.Add(
                        name,
                        new(
                            1,
                            _ =>
                    {
                        int reject = Label();
                        ReloadOutgoingY(0, 1);
                        ReloadOutgoingY(1, 0);
                        EmitFrameInitialization(0, 2);
                        var at = EmitBranchCall(combine, location);
                        EmitBranchCall(check, at);
                        owner.EmitAtomTest(0, expected.Name, reject);
                        Return(matched);
                        Mark(reject);
                        Return(missed);
                    }
                        )
                    );
                }
                else
                    return false;
            }

            int miss = 0;
            if (leaves.Values.All(value => value.Labels == 0) || PlanPrefixDispatch(
                leaves,
                1,
                () => miss,
                true,
                0
            ) is not { } split)
                return false;

            EmitFrameAllocation(2, 2);
            SaveOutgoingX(1, 0);
            SaveOutgoingX(0, 1);
            owner.MoveRegister(
                XRegisterTag,
                1,
                XRegisterTag,
                0
            );
            EmitBranchCall(project, location);
            miss = owner.nextLabel + split.Labels;
            owner.EmitNonemptyList(0, miss);
            split.Emit(0);
            Mark(Label());
            Return(fallback);

            return true;

            void Return(Term value)
            {
                owner.EmitConstant(value, 0);
                owner.EmitFrameReturn(2);
            }
        }

        private bool TryEmitTaggedStringAlternatives(FunctionDefinition function, int failure)
        {
            if (function.Clauses is not [_, _, ..,
                {
                    Guard: null, Patterns: [Erlang.Pattern.Tuple
                    {
                        Items: [Erlang.Pattern.Literal { Value: Atom tag },
                    Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom nested }, Erlang.Pattern.Variable key] }]
                    }],
                    Body: Expr.Binary
                    {
                        Operator: ErlangOperators.Append, Left: var start, Right: Expr.Binary
                        {
                            Operator: ErlangOperators.Append, Left: Expr.Call convert, Right: var end
                        } inner
                    } outer
                }]
                || IsWildcard(key) || !MatchesVariables(convert.Arguments, key)
                || !TryResolveOrdinaryCallTarget(convert, out _) && !(convert.Function == AutoImportNames.AtomToList && owner.ResolvesErlangBif(convert))
                || !TryFoldSourceConstant(start, out var prefix) || !TryFoldSourceConstant(end, out var suffix))
                return false;

            var alternatives = new Dictionary<Atom, Term>();
            foreach (var row in function.Clauses.SkipLast(1))
            {
                if (row is not
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Tuple
                        {
                            Items: [
                    Erlang.Pattern.Literal { Value: Atom common }, Erlang.Pattern.Literal { Value: Atom name }]
                        }]
                    }
                    || !common.Equals(tag) || !TryFoldSourceConstant(row.Body, out var result) || !alternatives.TryAdd(name, result))
                    return false;
            }

            int scalar = Label();
            EmitDetailRecordTest(
                0,
                2,
                tag,
                failure
            );
            owner.EmitTuplePart(0, 1, 1);
            EmitProjectionTest(IsTuple, 1, scalar);
            EmitDetailRecordTest(
                1,
                2,
                nested,
                failure,
                TupleTypeBits
            );
            EmitFrameAllocation(2, 0);
            owner.EmitTuplePart(1, 1, 0);
            var at = EmitBranchCall(convert, location);
            owner.EmitConstant(suffix, 1);
            owner.EmitArithmeticLine(inner.SourceLine, ref at);
            EmitAppend();
            owner.MoveRegister(
                XRegisterTag,
                0,
                XRegisterTag,
                1
            );
            owner.EmitConstant(prefix, 0);
            owner.EmitArithmeticLine(outer.SourceLine, ref at);
            EmitAppendTail(0);
            Mark(scalar);
            var arms = alternatives.OrderByDescending(pair => pair.Key, MapKeyOrder)
                .Select(pair => (pair.Key, pair.Value, Target: Label())).ToArray();
            EmitAtomMatrixSelection(1, failure, arms.Reverse().Select(arm => (arm.Key, arm.Target)));
            foreach (var arm in arms)
            {
                Mark(arm.Target);
                owner.EmitLiteralReturn(arm.Value);
            }

            return true;
        }
    }
}
