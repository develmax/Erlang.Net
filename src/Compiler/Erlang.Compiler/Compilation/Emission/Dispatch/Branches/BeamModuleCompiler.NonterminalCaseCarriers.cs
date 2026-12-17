using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private static FunctionDefinition ReuseNonterminalCaseCarriers(FunctionDefinition function)
    {
        Clause[]? updated = null;
        int generatedAlias = 0;
        for (int index = 0; index < function.Clauses.Count; index++)
        {
            Clause clause = function.Clauses[index];
            if (clause.Body is not Expr.Sequence sequence)
            {
                continue;
            }

            Expr[]? body = null;
            for (int item = 0; item + 1 < sequence.Items.Count; item++)
            {
                if (sequence.Items[item] is not Expr.Match
                    {
                        Pattern: Pattern.Variable { Name: not VariableScopeNames.Wildcard },
                        Value: Expr.Case { Value: Expr.Call { Module: not null, DynamicRemote: false } } decision
                    } binding)
                {
                    continue;
                }

                Expr.Case replacement = AliasReconstructedCaseArms(decision, ref generatedAlias);
                if (!ReferenceEquals(decision, replacement))
                {
                    body ??= sequence.Items.ToArray();
                    body[item] = binding with { Value = replacement };
                }
            }

            if (body is not null)
            {
                updated ??= function.Clauses.ToArray();
                updated[index] = clause with { Body = sequence with { Items = body } };
            }
        }

        return updated is null ? function : function with { Clauses = updated };
    }

    private static Expr.Case AliasReconstructedCaseArms(Expr.Case decision, ref int generatedAlias)
    {
        Clause[]? updated = null;
        for (int index = 0; index < decision.Clauses.Count; index++)
        {
            Clause arm = decision.Clauses[index];
            if (arm is not { Guard: null, Patterns: [var shape] })
            {
                continue;
            }

            Expr result = arm.Body;
            Pattern pattern = AliasMatchedConstructors(
                shape,
                ref result,
                ref generatedAlias,
                depth: 0
            );
            if (!ReferenceEquals(shape, pattern))
            {
                updated ??= decision.Clauses.ToArray();
                updated[index] = arm with { Patterns = [pattern], Body = result };
            }
        }

        return updated is null ? decision : decision with { Clauses = updated };
    }

    private static Pattern AliasMatchedConstructors(
        Pattern pattern,
        ref Expr result,
        ref int generatedAlias,
        int depth
    )
    {
        if (depth >= CoreAliasDepthLimit)
        {
            return pattern;
        }

        bool CanBind(Pattern field) => field is Pattern.Variable { Name: not VariableScopeNames.Wildcard };

        bool candidate = pattern switch
        {
            Pattern.Tuple tuple => tuple.Items.Count >= 2 && tuple.Items[0] is Pattern.Literal { Value: Atom }
                && tuple.Items.Skip(1).All(CanBind),
            Pattern.List list => list.Items.Any(CanBind) || list.Tail is not null && CanBind(list.Tail),
            _ => false
        };
        if (candidate)
        {
            string name = FormattableString.Invariant($"$case_carrier_{generatedAlias}");
            Expr replacement = ReuseReconstructedCaseResult(result, pattern, new Expr.Variable(name));
            if (!ReferenceEquals(result, replacement))
            {
                generatedAlias++;
                result = replacement;

                return new AliasPattern(new Pattern.Variable(name), pattern);
            }
        }

        switch (pattern)
        {
            case Pattern.Tuple tuple:
                Pattern[]? tupleItems = AliasMatchedChildren(
                    tuple.Items,
                    ref result,
                    ref generatedAlias,
                    depth
                );

                return tupleItems is null ? tuple : tuple with { Items = tupleItems };
            case Pattern.List list:
                Pattern[]? listItems = AliasMatchedChildren(
                    list.Items,
                    ref result,
                    ref generatedAlias,
                    depth
                );
                Pattern? tail = list.Tail is null ? null : AliasMatchedConstructors(
                    list.Tail,
                    ref result,
                    ref generatedAlias,
                    depth + 1
                );

                return listItems is null && ReferenceEquals(tail, list.Tail)
                    ? list
                    : list with { Items = listItems ?? list.Items, Tail = tail };
            default:
                return pattern;
        }
    }

    private static Pattern[]? AliasMatchedChildren(
        IReadOnlyList<Pattern> patterns,
        ref Expr result,
        ref int generatedAlias,
        int depth
    )
    {
        Pattern[]? updated = null;
        for (int index = 0; index < patterns.Count; index++)
        {
            Pattern child = patterns[index];
            Pattern replacement = AliasMatchedConstructors(
                child,
                ref result,
                ref generatedAlias,
                depth + 1
            );
            if (!ReferenceEquals(child, replacement))
            {
                updated ??= patterns.ToArray();
                updated[index] = replacement;
            }
        }

        return updated;
    }

    private static Expr ReuseReconstructedCaseResult(Expr expression, Pattern shape, Expr.Variable alias)
    {
        if (expression is Expr.Tuple or Expr.List && ReconstructsMatchedValue(shape, expression))
        {
            return alias;
        }

        if (expression is Expr.Sequence { Items.Count: > 0 } sequence)
        {
            Expr terminal = ReuseReconstructedCaseResult(sequence.Items[^1], shape, alias);
            if (!ReferenceEquals(terminal, sequence.Items[^1]))
            {
                Expr[] items = sequence.Items.ToArray();
                items[^1] = terminal;

                return sequence with { Items = items };
            }
        }

        if (expression is Expr.Case decision)
        {
            Clause[]? updated = null;
            for (int index = 0; index < decision.Clauses.Count; index++)
            {
                Clause arm = decision.Clauses[index];
                Expr replacement = ReuseReconstructedCaseResult(arm.Body, shape, alias);
                if (!ReferenceEquals(replacement, arm.Body))
                {
                    updated ??= decision.Clauses.ToArray();
                    updated[index] = arm with { Body = replacement };
                }
            }

            if (updated is not null)
            {
                return decision with { Clauses = updated };
            }
        }

        return expression;
    }

    private sealed partial class GeneralEmitter
    {
        private bool TryEmitMatchedSingletonCase(Expr.Case decision)
        {
            if (owner.ModuleOptimizationDisabled || !owner.SsaTypeInferenceEnabled
                || decision.Clauses is not
                [
                {
                    Guard: null, Patterns: [Pattern.Tuple { Items: [Pattern.Literal { Value: Atom tag }, var field] }],
                    Body: Expr.Variable result
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Any or Erlang.Pattern.Variable { Name: VariableScopeNames.Wildcard }],
                    Body: Expr.Literal { Value: Nil } or Expr.List { Items.Count: 0, Tail: null }
                }
                ]
                || variables.ContainsKey(result.Name))
            {
                return false;
            }

            int depth = 0;
            while (field is Pattern.List { Items: [var inner], Tail: null })
            {
                field = inner;
                depth++;
            }

            if (depth + 1 >= FirstReservedXRegister || field is not AliasPattern
                {
                    Left: Pattern.Variable alias,
                    Right: Pattern.List { Items: [Pattern.Variable head], Tail: null }
                } || alias.Name != result.Name || head.Name == alias.Name || variables.ContainsKey(head.Name))
            {
                return false;
            }

            int rejected = Label();
            int joined = Label();
            owner.EmitRecordTest(
                rejected,
                XRegisterTag,
                0,
                tag,
                2
            );
            owner.EmitTuplePart(0, 1, 0);

            for (int level = 0; level < depth; level++)
            {
                owner.EmitNonemptyList(level, rejected);
                owner.Op(GetList, XRegisterTag, level);
                owner.Operand(XRegisterTag, level + 1);
                owner.Operand(XRegisterTag, level);
            }

            owner.EmitNonemptyList(depth, rejected);
            owner.Op(GetTail, XRegisterTag, depth);
            owner.Operand(XRegisterTag, depth + 1);
            owner.EmitNilTest(XRegisterTag, depth + 1, rejected);

            for (int level = depth - 1; level >= 0; level--)
            {
                owner.EmitNilTest(XRegisterTag, level, rejected);
            }

            owner.MoveToX0(XRegisterTag, depth);
            JumpTo(joined);
            Mark(rejected);
            owner.EmitConstant(Nil.Value, 0);
            Mark(joined);

            return true;
        }
    }
}
