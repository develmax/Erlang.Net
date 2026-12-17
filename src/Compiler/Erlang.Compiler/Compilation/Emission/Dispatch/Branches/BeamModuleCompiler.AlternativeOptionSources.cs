using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitAlternativeOptionSources(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Variable state, Erlang.Pattern.Variable options],
                        Body: Expr.Case choice
                    }]
                || ReadNestedTagProbe(choice, options) is not
                {
                    Value: Erlang.Pattern.Variable selected,
                    Found: Expr.Case
                    {
                        Value: Expr.Call { Arguments: [Expr.Variable input, var settings] } acquire,
                        Clauses: [
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Tuple
                            {
                                Items: [Erlang.Pattern.Literal { Value: Atom tag },
                                Erlang.Pattern.Variable handle]
                            }], Body: Expr.Call primary
                        },
                        {
                            Guard: null, Patterns: [Erlang.Pattern.Variable failure], Body: Expr.Sequence
                            {
                                Items: [
                                Expr.Match
                                {
                                    Pattern: Erlang.Pattern.Variable transformed, Value: Expr.Call
                                    {
                                        Arguments: [
                                    Expr.Tuple { Items: [var template, Expr.List { Items: [Expr.Variable name, Expr.Variable detail], Tail: null }] }]
                                    } explain
                                },
                                Expr.Tuple { Items: [Expr.Literal reject, Expr.Variable returned] }]
                            }
                        }]
                    },
                    Fallback: Expr.Sequence
                    {
                        Items: [
                        Expr.Match { Pattern: Erlang.Pattern.Variable bound, Value: Expr.Case alternate }, Expr.Call secondary]
                    }
                } probe
                || !DistinctBindings(
                    state,
                    options,
                    selected,
                    handle
                ) || !DistinctBindings(
                    state,
                    options,
                    selected,
                    failure,
                    transformed
                )
                || !DistinctBindings(state, options, bound) || selected.Name != input.Name || name.Name != selected.Name
                || failure.Name != detail.Name || returned.Name != transformed.Name
                || !TryFoldSourceConstant(template, out var format) || !TryFoldSourceConstant(settings, out var flags)
                || !new[] { primary, secondary, acquire, explain }.All(call => TryResolveOrdinaryCallTarget(call, out _))
                || ReadNestedTagProbe(alternate, options) is not { } backup || !TryFoldSourceConstant(backup.Fallback, out var fallback)
                || ReassembledArity(backup, state, options) is not int count
                || ReadTarget(primary, state, options) is not (var firstPrefix, Expr.Tuple
                {
                    Items: [.., Expr.List { Items: [Expr.Variable resource, ..] } args]
                } spec, var firstSuffix)
                || handle.Name != resource.Name || !TryFoldSourceConstant(args with { Items = args.Items.Skip(1).ToArray() }, out var rest)
                || ReadTarget(secondary, state, options) is not (var secondPrefix, Expr.Variable argument, var secondSuffix)
                || argument.Name != bound.Name)
                return false;

            var constants = new List<Term>();
            foreach (var item in spec.Items.SkipLast(1))
            {
                if (!TryFoldSourceConstant(item, out var value))
                    return false;

                constants.Add(value);
            }

            int absent = Label();
            int next = Label();
            int chooseDefault = Label();
            int selectedSource = Label();
            int badNext = Label();
            int bad = Label();
            EmitFrameAllocation(2, 3);
            EmitFrameInitialization(0, 1);
            SaveOutgoingX(1, 1);
            SaveOutgoingX(0, 2);
            owner.MoveRegister(
                XRegisterTag,
                1,
                XRegisterTag,
                2
            );
            owner.EmitConstant(probe.Position, 1);
            var at = EmitNestedTagProbe(
                probe,
                location,
                next,
                bad
            );
            SaveRequestField(1, 1, 0);
            owner.EmitConstant(flags, 1);
            ReloadOutgoingY(0, 0);
            var opened = EmitBranchCall(acquire, at);
            EmitDetailRecordTest(
                0,
                2,
                tag,
                absent
            );
            const int packedWords = 4;
            EmitOwnedRecordHeap(packedWords + spec.Items.Count + 1 + ConsHeapWords, 1);
            owner.EmitTuplePart(0, 1, 0);
            owner.Op(PutList, XRegisterTag, 0);
            owner.LiteralOperand(rest);
            owner.Operand(XRegisterTag, 0);
            owner.EmitTupleHeader(XRegisterTag, spec.Items.Count);
            foreach (var value in constants)
                owner.LiteralOperand(value);

            owner.Operand(XRegisterTag, 0);
            Send(
                primary,
                firstPrefix,
                firstSuffix,
                opened
            );
            Mark(absent);
            EmitOwnedRecordHeap(2 * ConsHeapWords + 3, 1);
            EmitWindowSingleton(XRegisterTag, 0, 0);
            EmitDigitCons(YRegisterTag, 0);
            EmitMatchPair(format);
            EmitRangeTrim(3, 0);
            EmitBranchCall(explain, opened);
            EmitOwnedRecordHeap(3, 1);
            EmitMatchPair(reject.Value);
            owner.EmitFrameReturn(0);
            EmitMissingProbe(next, probe, bad);
            owner.EmitConstant(backup.Position, 1);
            ReloadOutgoingY(1, 2);
            var second = EmitNestedTagProbe(
                backup,
                at,
                chooseDefault,
                badNext
            );
            owner.EmitTuplePart(1, 1, 1);
            EmitTupleArityGuard(1, count, badNext);
            owner.MoveToX0(XRegisterTag, 1);
            owner.Op(Jump, LabelTag, selectedSource);
            EmitMissingProbe(chooseDefault, backup, badNext);
            owner.EmitConstant(fallback, 0);
            Mark(selectedSource);
            EmitOwnedRecordHeap(packedWords, 1);
            Send(
                secondary,
                secondPrefix,
                secondSuffix,
                second
            );
            EmitBooleanCaseFailure(badNext, CaseSourceLocation(alternate));
            EmitBooleanCaseFailure(bad, CaseSourceLocation(choice));

            return true;

            void Send(
                Expr.Call call,
                Term prefix,
                Term suffix,
                BeamSourceLocation from
            )
            {
                owner.EmitTagMatchTuple(
                    1,
                    (YRegisterTag, 2),
                    (YRegisterTag, 1),
                    (XRegisterTag, 0)
                );
                owner.EmitConstant(suffix, 2);
                owner.EmitConstant(prefix, 0);
                EmitProtectedProjectionTail(call, 3, from);
            }

            static (Term Prefix, Expr Item, Term Suffix)? ReadTarget(Expr.Call call, Erlang.Pattern.Variable first, Erlang.Pattern.Variable second)
            {
                if (call.Arguments is not [var prefix, Expr.Tuple { Items: [Expr.Variable x, Expr.Variable y, var item] }, var suffix]
                    || x.Name != first.Name || y.Name != second.Name || !TryFoldSourceConstant(prefix, out var left)
                    || !TryFoldSourceConstant(suffix, out var right))
                    return null;

                return (left, item, right);
            }

            static int? ReassembledArity(NestedTagProbe branch, params Erlang.Pattern.Variable[] parameters)
            {
                var pattern = branch.Value;
                if (pattern is AliasPattern alias)
                {
                    if (!TryReadPatternAlias(alias, out var binding, out pattern) || IsWildcard(binding)
                        || branch.Found is not Expr.Variable same || same.Name != binding.Name)
                        return null;

                    parameters = [.. parameters, binding];
                }
                else if (pattern is not Erlang.Pattern.Tuple direct || branch.Found is not Expr.Tuple result
                    || !IndependentVariables(direct.Items, parameters) || !MatchesVariables(result.Items, direct.Items.Cast<Erlang.Pattern.Variable>().ToArray()))
                    return null;

                return pattern is Erlang.Pattern.Tuple shape && IndependentVariables(shape.Items, parameters)
                    && DistinctBindings(shape.Items.Cast<Erlang.Pattern.Variable>().ToArray()) ? shape.Items.Count : null;
            }
        }
    }
}
