using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record PrefixedReturn(
            Atom Tag,
            Expr.Call Collect,
            Term Prefix,
            Term[] Between,
            Expr Body
        );

        private PrefixedReturn? ReadPrefixedReturn(Expr expression)
        {
            if (expression is not Expr.Tuple
                {
                    Items: [Expr.Literal { Value: Atom tag }, Expr.Call
                    {
                        Arguments: [
                    Expr.Binary { Operator: ErlangOperators.Append, Left: var before, Right: var after }]
                    } collect]
                }
                || !TryResolveOrdinaryCallTarget(collect, out _))
                return null;

            Term prefix;
            if (before is Expr.Call
                {
                    Function: AutoImportNames.AtomToList, DynamicRemote: false,
                    Arguments: [Expr.Literal { Value: Atom name }]
                } stringify && owner.ResolvesErlangBif(stringify))
                prefix = Term.String(name.Name);
            else if (!TryFoldSourceConstant(before, out prefix))
                return null;

            if (after is Expr.Binary { Operator: ErlangOperators.Append, Left: var middle, Right: var body }
                && TryFoldSourceConstant(middle, out var text) && ReadTerminalAppendPrefix(text) is { Length: > 0 } items)
                return new(
                    tag,
                    collect,
                    prefix,
                    items.Cast<Expr.Literal>().Select(item => item.Value).ToArray(),
                    body
                );

            if (after is Expr.List { Items.Count: > 0, Tail: { } more } list)
            {
                var separators = new List<Term>();
                foreach (var term in list.Items)
                {
                    if (!TryFoldSourceConstant(term, out var cell))
                        return null;

                    separators.Add(cell);
                }

                return new(
                    tag,
                    collect,
                    prefix,
                    separators.ToArray(),
                    more
                );
            }

            return null;
        }

        private void EmitPrefixedReturn(PrefixedReturn plan, BeamSourceLocation previous)
        {
            EmitOwnedRecordHeap(ConsHeapWords * plan.Between.Length, 1);
            for (int i = plan.Between.Length - 1; i >= 0; i--)
                EmitBranchCons(() => owner.LiteralOperand(plan.Between[i]), 0, i == 0 ? 1 : 0);

            owner.EmitConstant(plan.Prefix, 0);
            EmitAppend();
            EmitBranchCall(plan.Collect, previous);
            EmitOwnedRecordHeap(3, 1);
            owner.EmitTagMatchTuple(0, (AtomTag, owner.Intern(plan.Tag.Name)), (XRegisterTag, 0));
            owner.EmitFrameReturn(0);
        }

        private bool TryEmitClassifiedPairCall(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || function.IsInlineFailure || owner.receiveScratchRegisters is not null
                || owner.IsDeclaredNative((function.Name, function.Arity))
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Variable input, Erlang.Pattern.Variable key,
                    Erlang.Pattern.Variable context], Body: Expr.Sequence
                    {
                        Items: [
                    Expr.Match { Pattern: Erlang.Pattern.Variable computed, Value: Expr.Call normalize },
                    Expr.Match
                        {
                            Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable left, Erlang.Pattern.Variable right] },
                            Value: Expr.Call pair
                        } match,
                    Expr.Case { Value: Expr.Call classify } decision]
                    }
                    }]
                || !DistinctBindings(
                    input,
                    key,
                    context,
                    computed,
                    left,
                    right
                )
                || !MatchesVariables(normalize.Arguments, input) || !MatchesVariables(pair.Arguments, context, key)
                || !MatchesVariables(classify.Arguments, computed)
                || !TryResolveOrdinaryCallTarget(normalize, out _) || !TryResolveOrdinaryCallTarget(pair, out _)
                || !TryResolveOrdinaryCallTarget(classify, out _))
                return false;

            var keys = new SortedSet<Atom>(MapKeyOrder);
            Expr.Call? direct = null;
            Atom? special = null;
            Expr.Case? branch = null;
            foreach (var arm in decision.Clauses)
            {
                if (arm is not { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom tag }] } || !keys.Add(tag))
                    return false;

                if (arm.Body is Expr.Call { Module: null, DynamicRemote: false } target
                    && MatchesVariables(
                        target.Arguments,
                        computed,
                        left,
                        right,
                        context
                    ) && TryResolveOrdinaryCallTarget(target, out _)
                    && (direct is null || direct.Function == target.Function))
                    direct = target;
                else if (arm.Body is Expr.Case choice && branch is null)
                {
                    special = tag;
                    branch = choice;
                }
                else
                    return false;
            }

            if (direct is null || branch is not
                {
                    Value: Expr.Call { Arguments: [var option, Expr.Variable state] } lookup,
                    Clauses: [
                    { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom sentinel }], Body: var failure },
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Variable baseValue], Body: Expr.Sequence
                        {
                            Items: [
                            Expr.Match { Pattern: Erlang.Pattern.Variable resolved, Value: Expr.Call resolve },
                            Expr.Call final]
                        }
                    }]
                }
                || !TryFoldSourceConstant(option, out var name) || context.Name != state.Name
                || !DistinctBindings(
                    input,
                    key,
                    context,
                    computed,
                    left,
                    right,
                    baseValue,
                    resolved
                )
                || !MatchesVariables(resolve.Arguments, baseValue, computed) || !MatchesVariables(
                    final.Arguments,
                    resolved,
                    left,
                    right,
                    context
                )
                || !TryResolveOrdinaryCallTarget(lookup, out _) || !TryResolveOrdinaryCallTarget(resolve, out _)
                || !TryResolveOrdinaryCallTarget(final, out _) || ReadPrefixedReturn(failure) is not
                {
                    Body: Expr.Binary
                    {
                        Operator: ErlangOperators.Append, Left: Expr.Variable parameter, Right: var suffix
                    } append
                } report
                || parameter.Name != computed.Name || !TryFoldSourceConstant(suffix, out var message))
                return false;

            int convert = Label();
            int found = Label();
            int pass = Label();
            int invalid = Label();
            int failed = Label();
            EmitFrameAllocation(3, 4);
            EmitFrameInitialization(0, 2);
            SaveOutgoingX(2, 2);
            SaveOutgoingX(1, 3);
            var at = EmitBranchCall(normalize, location);
            ReloadOutgoingY(2, 2);
            ReloadOutgoingY(3, 1);
            SaveOutgoingX(0, 3);
            owner.MoveToX0(XRegisterTag, 2);
            at = EmitBranchCall(pair, at);
            SaveOutgoingX(0, 1);
            EmitTupleShapeTest(
                XRegisterTag,
                0,
                2,
                failed
            );
            ReloadOutgoingY(3, 0);
            at = EmitBranchCall(classify, at);
            for (int i = 0; i < 2; i++)
            {
                owner.Op(GetTupleElement, YRegisterTag, 1);
                owner.Operand(BeamWire.UnsignedTag, i);
                owner.Operand(YRegisterTag, i);
            }

            EmitAtomMatrixSelection(0, invalid, keys.Select(tag => (tag, tag.Equals(special) ? convert : pass)));
            Mark(convert);
            ReloadOutgoingY(2, 1);
            owner.EmitConstant(name, 0);
            var selected = EmitBranchCall(lookup, at);
            owner.EmitAtomTest(0, sentinel.Name, found);
            owner.EmitConstant(message, 1);
            ReloadOutgoingY(3, 0);
            EmitRangeTrim(4, 0);
            var prior = selected;
            owner.EmitArithmeticLine(append.SourceLine, ref prior);
            EmitAppend();
            EmitPrefixedReturn(report, prior);
            Mark(found);
            ReloadOutgoingY(3, 1);
            owner.MoveRegister(
                YRegisterTag,
                0,
                YRegisterTag,
                3
            );
            EmitRangeTrim(1, 3);
            var updated = EmitBranchCall(resolve, selected);
            ReloadOutgoingY(2, 1);
            ReloadOutgoingY(0, 2);
            ReloadOutgoingY(1, 3);
            EmitProtectedProjectionTail(final, 3, updated);
            Mark(pass);
            for (int i = 0; i < 3; i++)
                ReloadOutgoingY(i, i + 1);

            ReloadOutgoingY(3, 0);
            EmitProtectedProjectionTail(direct, 4, at);
            Mark(invalid);
            EmitCaseEnd(CaseSourceLocation(decision));
            EmitBinaryDetailBadMatch(failed, match, pair);

            return true;
        }
    }
}
