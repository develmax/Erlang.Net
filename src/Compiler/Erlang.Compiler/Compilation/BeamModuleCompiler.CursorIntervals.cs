using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed class CursorBlock(Action? action = null)
        {
            public Action? Emit { get; set; } = action;

            public int Label { get; set; }

            public bool Incoming { get; set; }

            public CursorBlock? Next { get; set; }
        }

        private sealed class CursorFlow
        {
            private readonly List<CursorBlock> blocks = [];
            private readonly List<(CursorExit Exit, CursorBlock Block)> exits = [];
            private readonly List<CursorBlock> failures = [];

            public CursorBlock? Share(CursorExit exit, GeneralEmitter emitter)
            {
                var found = exits.FirstOrDefault(item => item.Exit.Shares(exit)).Block;
                if (found is not null)
                {
                    return found;
                }
                if (emitter.PlanCursorExit(exit) is not { } emit)
                {
                    return null;
                }

                var block = new CursorBlock(emit);
                exits.Add((exit, block));

                return block;
            }

            public void Place(CursorBlock block)
            {
                if (blocks.Remove(block))
                {
                    block.Incoming = true;
                }
                blocks.Add(block);
            }

            public void Fail(CursorBlock block) => failures.Add(block);

            public bool Write(GeneralEmitter emitter)
            {
                blocks.AddRange(failures);
                if (blocks.Any(block => block.Emit is null))
                {
                    return false;
                }

                for (int i = 0; i < blocks.Count; ++i)
                {
                    var block = blocks[i];
                    if (block.Incoming)
                    {
                        block.Label = emitter.Label();
                    }
                    if (i + 1 < blocks.Count)
                    {
                        block.Next = blocks[i + 1];
                    }
                }
                foreach (var block in blocks)
                {
                    if (block.Incoming)
                    {
                        emitter.Mark(block.Label);
                    }
                    block.Emit!();
                }

                return true;
            }
        }

        private sealed record CursorCondition(
            CursorBlock Exit,
            long Low,
            long High,
            bool Exact
        )
        {
            public CursorBlock Entry { get; } = new();

            public long? Lower { get; private set; }

            public long? Upper { get; private set; }

            private bool reached;

            public void Arrive(long? lower, long? upper)
            {
                Lower = !reached ? lower : Lower is long a && lower is long b ? Math.Min(a, b) : null;
                Upper = !reached ? upper : Upper is long c && upper is long d ? Math.Max(c, d) : null;
                reached = true;
            }
        }

        private void EmitCursorOperand(int input, long? lower, long? upper)
        {
            if (upper.HasValue || lower.HasValue)
            {
                owner.EmitTypedRegister(
                    input,
                    upper.HasValue ? NumberTypeBits : AnyTypeBits,
                    lower,
                    upper
                );
            }
            else
            {
                owner.Operand(XRegisterTag, input);
            }
        }

        private CursorBlock CursorCaseFailure(CursorFlow flow, Expr.Case choice, int input)
        {
            var fail = new CursorBlock(() =>
            {
                if (CaseSourceLocation(choice) is { } line)
                {
                    owner.EmitLine(line);
                }
                owner.Op(CaseEnd, XRegisterTag, input);
            });
            flow.Fail(fail);

            return fail;
        }

        // Carry the incoming term-order interval along each edge. Numeric
        // comparisons can include floats, so never round an open bound.
        private bool PlanCursorTests(
            CursorFlow flow,
            CursorBlock entry,
            int input,
            List<CursorCondition> tests,
            CursorBlock otherwise,
            bool hasDefault
        )
        {
            if (tests.Count == 0)
            {
                return false;
            }
            int index = 0;
            while (index < tests.Count)
            {
                var test = tests[index];
                var block = index == 0 ? entry : test.Entry;
                flow.Place(block);
                var target = test.Exit;
                int next = index + 1;
                while (test.Exact && next < tests.Count && tests[next].Exact && tests[next].Exit != target && !tests[next].Entry.Incoming)
                {
                    ++next;
                }
                // Only incoming edges from earlier tests constrain this
                // dispatch. Do not let one arm change the other arm's target.
                bool shared = next < tests.Count && tests[next].Entry.Incoming;

                CursorBlock Follow(long? lower, long? upper, bool fallthrough = false)
                {
                    for (int i = next; i < tests.Count; ++i)
                    {
                        var candidate = tests[i];
                        if (!(fallthrough && i == next && shared && candidate.Exit == target) && (candidate.Low > upper || candidate.High < lower))
                        {
                            continue;
                        }

                        candidate.Arrive(lower, upper);
                        candidate.Entry.Incoming = true;

                        return candidate.Entry;
                    }

                    otherwise.Incoming = true;

                    return otherwise;
                }

                if (next > index + 1)
                {
                    var table = tests.GetRange(index, next - index).OrderBy(row => row.Low).ToArray();
                    if (table.Select(row => row.Low).Distinct().Count() != table.Length
                        || test.Lower.HasValue || test.Upper.HasValue)
                    {
                        return false;
                    }

                    var miss = Follow(null, null);
                    block.Emit = () => owner.EmitMembershipSelect(input, miss.Label,
                        table.Select(row => ((Term)new Integer(row.Low), row.Exit.Label)));
                    foreach (var row in table.Reverse())
                    {
                        row.Exit.Incoming = true;
                        flow.Place(row.Exit);
                    }
                }
                else if (test.Exact)
                {
                    var miss = Follow(test.Lower, test.Upper);
                    block.Emit = () =>
                    {
                        owner.Op(ExactEqualTest, LabelTag, miss.Label);
                        EmitCursorOperand(input, test.Lower, test.Upper);
                        owner.LiteralOperand(new Integer(test.Low));
                        if (block.Next != target)
                        {
                            JumpTo(target.Label);
                        }
                    };
                    flow.Place(target);
                }
                else
                {
                    if (test.Low < test.Lower || test.High > test.Upper)
                    {
                        return false;
                    }
                    var below = Follow(test.Lower, test.Low);
                    var above = Follow(test.High, test.Upper, true);
                    if (next < tests.Count && above == tests[next].Entry && below != above && target == tests[next].Exit && !shared)
                    {
                        above.Incoming = false;
                    }
                    block.Emit = () =>
                    {
                        owner.Op(IsGreaterOrEqual, LabelTag, below.Label);
                        EmitCursorOperand(input, test.Lower, test.Upper);
                        owner.LiteralOperand(new Integer(test.Low));
                        bool invert = block.Next == above;
                        owner.Op(invert ? IsLess : IsGreaterOrEqual, LabelTag, invert ? target.Label : above.Label);
                        owner.LiteralOperand(new Integer(test.High));
                        EmitCursorOperand(input, test.Low, test.Upper);
                        if (!invert && block.Next != target)
                        {
                            JumpTo(target.Label);
                        }
                    };
                    flow.Place(target);
                }

                index = next;
            }
            if (hasDefault)
            {
                flow.Place(otherwise);
            }

            return true;
        }

        private bool ReadCursorTests(
            CursorFlow flow,
            CursorBlock start,
            CursorBindings scope,
            Expr.Case choice
        )
        {
            if (choice.Value is not Expr.Variable selector
                || !scope.Names.TryGetValue(selector.Name, out var value) || value.Id is < 0 or int.MaxValue)
            {
                return false;
            }

            List<CursorCondition> tests = [];
            CursorBlock? fallback = null;
            foreach (var row in choice.Clauses)
            {
                if (fallback is not null || row.Patterns is not [var pattern])
                {
                    return false;
                }

                Integer? key = (pattern as Erlang.Pattern.Literal)?.Value as Integer;
                if (ReadCursorExit(
                    row.Body,
                    scope,
                    selector.Name,
                    key
                ) is not { } exit
                    || flow.Share(exit, this) is not { } block)
                {
                    return false;
                }

                if (key is not null && row.Guard is null && TermOrderLowerBound(key) is long number)
                {
                    tests.Add(new(
                        block,
                        number,
                        number,
                        true
                    ));
                    continue;
                }
                if (pattern is not Erlang.Pattern.Variable name || !IsWildcard(name) && name.Name != selector.Name)
                {
                    return false;
                }
                if (row.Guard is null)
                {
                    fallback = block;
                    continue;
                }

                IReadOnlyList<Expr> choices = row.Guard is Expr.GuardAlternatives alternatives ? alternatives.Items : [row.Guard];
                foreach (var guard in choices)
                {
                    if (guard is Expr.Binary { Operator: ErlangOperators.AndAlso, Left: var lower, Right: var upper }
                        && ReadInclusiveListIntegerBound(lower, selector.Name, true) is long low
                        && ReadInclusiveListIntegerBound(upper, selector.Name, false) is long high && low <= high)
                    {
                        tests.Add(new(
                            block,
                            low,
                            high,
                            false
                        ));
                    }
                    else if (guard is Expr.Binary
                    {
                        Operator: ErlangOperators.ExactEqual, Left: Expr.Variable operand,
                        Right: Expr.Literal { Value: Integer limit }
                    }
                        && operand.Name == selector.Name && TermOrderLowerBound(limit) is long exact)
                    {
                        tests.Add(new(
                            block,
                            exact,
                            exact,
                            true
                        ));
                    }
                    else
                    {
                        return false;
                    }
                }
            }

            return PlanCursorTests(
                flow,
                start,
                value.Id,
                tests,
                fallback ?? CursorCaseFailure(flow, choice, value.Id),
                fallback is not null
            );
        }
    }
}
