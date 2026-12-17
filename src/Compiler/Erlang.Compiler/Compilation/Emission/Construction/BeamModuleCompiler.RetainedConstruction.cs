using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // The constructor result is used as a receiver in the continuation
        // and then returned. Its auxiliary objects do not overlap: each can
        // reuse the previous auxiliary's slot after its last unconditional use.
        private sealed record RetainedEffect(
            Expr.Call Call,
            List<(int Destination, Term Value)> Constants,
            List<(int Destination, int Source)> Saved,
            int? Computed,
            Expr.Match? Check = null,
            bool Bind = false,
            Term? Threshold = null,
            bool Join = false
        );

        private bool TryEmitRetainedConstruction(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Variable seed, Erlang.Pattern.Variable target,
                    Erlang.Pattern.Variable sibling], Body: Expr.Sequence { Items: [_, _, .., Expr.Variable returned] } body
                    }]
                || !DistinctBindings(seed, target, sibling))
                return false;

            var names = new HashSet<string>(StringComparer.Ordinal) { seed.Name, target.Name, sibling.Name };
            var literals = new Dictionary<string, Term>(StringComparer.Ordinal);
            int start = 0;
            while (body.Items[start] is Expr.Match { Pattern: Erlang.Pattern.Variable binding } constant
                && AttributeLiteral.TryNormalizeConstant(constant.Value, out var literal, literals))
            {
                if (!BindOnce(names, binding))
                    return false;

                literals.Add(binding.Name, literal);
                start++;
            }

            if (body.Items[start] is not Expr.Match
                {
                    Pattern: Erlang.Pattern.Variable root,
                    Value: Expr.Call { Arguments: [Expr.Variable initial, ..] } build
                }
                || initial.Name != seed.Name || !BindOnce(names, root) || returned.Name != root.Name
                || !TryResolveOrdinaryCallTarget(build, out _))
                return false;

            var arguments = new List<(int Destination, Term Value)>();
            for (int i = 1; i < build.Arguments.Count; i++)
            {
                if (!AttributeLiteral.TryNormalizeConstant(build.Arguments[i], out var term, literals))
                    return false;

                arguments.Add((i, term));
            }

            var effects = new List<RetainedEffect>();
            var retire = new HashSet<int>();
            string? temporary = null;
            int last = -1;
            int dispatch = -1;
            for (int i = start + 1; i < body.Items.Count - 1; i++)
            {
                if (body.Items[i] is Expr.Call add && MatchesVariables(
                    add.Arguments,
                    target,
                    root,
                    sibling
                )
                    && TryResolveOrdinaryCallTarget(add, out _))
                {
                    if (dispatch >= 0 || !CloseTemporary())
                        return false;

                    dispatch = effects.Count;
                    effects.Add(new(
                        add,
                        [],
                        [],
                        null
                    ));
                }
                else if (body.Items[i] is Expr.Match { Pattern: Erlang.Pattern.Variable next, Value: Expr.Call make })
                {
                    if (dispatch >= 0 || !CloseTemporary() || !BindOnce(names, next) || !Append(make, bind: true))
                        return false;

                    temporary = next.Name;
                }
                else if (body.Items[i] is Expr.Case
                {
                    Value: Expr.Binary
                    {
                        Operator: ErlangOperators.Greater,
                        Left: Expr.Call query, Right: var limit
                    }
                } decision)
                {
                    if (dispatch >= 0 || !ReadBooleanBranches(decision, out var on, out var off)
                        || !AttributeLiteral.TryNormalizeConstant(off, out _, literals)
                        || !AttributeLiteral.TryNormalizeConstant(limit, out var threshold, literals)
                        || !Append(query, threshold: threshold))
                        return false;

                    int first = effects.Count;
                    foreach (var expression in on is Expr.Sequence sequence ? sequence.Items : new Expr[] { on })
                    {
                        if (expression is not Expr.Call step || !Append(step))
                            return false;
                    }

                    if (first == effects.Count)
                        return false;

                    effects[^1] = effects[^1] with { Join = true };
                    if (last >= first)
                        last = -1;
                }
                else if (body.Items[i] is Expr.Match { Pattern: Erlang.Pattern.Literal, Value: Expr.Call check } match)
                {
                    if (!Append(check, check: match))
                        return false;
                }
                else if (body.Items[i] is not Expr.Call call || !Append(call))
                    return false;
            }

            if (dispatch < 0 || dispatch > 0 && (retire.Count == 0 || retire.Max() != dispatch - 1))
                return false;

            bool direct = dispatch == 0;
            int frame = direct ? 2 : 4;
            EmitFrameAllocation(3, frame);
            if (!direct)
                EmitFrameInitialization(0, 2);

            SaveOutgoingX(2, frame - 2);
            SaveOutgoingX(1, frame - 1);
            owner.EmitOrderedTailMoves([], arguments);
            var at = EmitBranchCall(build, location);
            if (!direct)
                SaveOutgoingX(0, 1);

            int skip = 0;
            var failures = new List<(int Label, Expr.Match Match, Expr.Call Call)>();
            for (int i = 0; i < effects.Count; i++)
            {
                var stage = effects[i];
                if (i == dispatch)
                {
                    if (direct)
                    {
                        // Preserve X0 in the slot just released by loading
                        // the first argument. The swap also forwards X0.
                        ReloadOutgoingY(1, 1);
                        SaveOutgoingX(0, 1);
                        ReloadOutgoingY(0, 2);
                        owner.Op(Swap, XRegisterTag, 0);
                        owner.Operand(XRegisterTag, 1);
                    }
                    else
                    {
                        ReloadOutgoingY(0, 1);
                        ReloadOutgoingY(1, 2);
                        ReloadOutgoingY(2, 0);
                        owner.MoveRegister(
                            YRegisterTag,
                            0,
                            YRegisterTag,
                            2
                        );
                    }

                    EmitRangeTrim(frame - 1, 1);
                    frame = 1;
                }
                else
                {
                    bool trim = i + 1 == dispatch;
                    var saved = stage.Saved.Select(pair =>
                        (pair.Destination, Source: pair.Source == 0 || frame == 4 ? pair.Source : 0)).ToList();
                    bool defer = trim && saved.Contains((0, 1));
                    owner.EmitOrderedTailMoves(
                        stage.Computed is int register && register != 0 ? [(register, 0)] : [],
                        stage.Constants,
                        saved,
                        !trim && retire.Contains(i) ? [0] : [],
                        deferX0StackLoad: defer
                    );
                    if (trim)
                    {
                        EmitRangeTrim(1, --frame);
                        if (defer)
                            ReloadOutgoingY(0, 0);
                    }
                }

                at = EmitBranchCall(stage.Call, at);
                if (stage.Bind)
                    SaveOutgoingX(0, 0);
                if (stage.Threshold is { } bound)
                {
                    skip = Label();
                    owner.Op(IsLess, LabelTag, skip);
                    owner.LiteralOperand(bound);
                    owner.Operand(XRegisterTag, 0);
                }
                if (stage.Join)
                    Mark(skip);
                if (stage.Check is { Pattern: Erlang.Pattern.Literal expected } checkedMatch)
                {
                    int bad = Label();
                    owner.Op(ExactEqualTest, LabelTag, bad);
                    owner.Operand(XRegisterTag, 0);
                    owner.LiteralOperand(expected.Value);
                    failures.Add((bad, checkedMatch, stage.Call));
                }
            }

            ReloadOutgoingY(0, 0);
            owner.EmitFrameReturn(1);
            foreach (var failure in failures)
                EmitBinaryDetailBadMatch(failure.Label, failure.Match, failure.Call);

            return true;

            bool CloseTemporary()
            {
                if (temporary is null)
                    return true;
                if (last < 0)
                    return false;

                retire.Add(last);
                last = -1;
                temporary = null;

                return true;
            }

            bool Append(
                Expr.Call call,
                bool bind = false,
                Term? threshold = null,
                Expr.Match? check = null
            )
            {
                if (!TryResolveOrdinaryCallTarget(call, out _))
                    return false;

                var constants = new List<(int, Term)>();
                var saved = new List<(int, int)>();
                int? computed = null;
                for (int index = 0; index < call.Arguments.Count; index++)
                {
                    var arg = call.Arguments[index];
                    if (arg is Expr.Variable variable && (variable.Name == root.Name || variable.Name == temporary))
                        saved.Add((index, variable.Name == temporary ? 0 : 1));
                    else if (arg is Expr.Call inner && computed is null && inner.Arguments.All(value =>
                        AttributeLiteral.TryNormalizeConstant(value, out _, literals)) && Append(inner))
                        computed = index;
                    else if (AttributeLiteral.TryNormalizeConstant(arg, out var value, literals))
                        constants.Add((index, value));
                    else
                        return false;
                }

                if (saved.Any(pair => pair.Item2 == 0))
                    last = effects.Count;

                effects.Add(new(
                    call,
                    constants,
                    saved,
                    computed,
                    check,
                    bind,
                    threshold
                ));

                return true;
            }
        }
    }
}
