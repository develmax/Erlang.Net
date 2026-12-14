using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed class ClassifierCons(Expr.Call call, Term? replacement)
        {
            public Expr.Call Call { get; } = call;
            public Term? Replacement { get; } = replacement;
            public int Entry { get; set; }
        }

        // Compose a pure classification case with the consumer of its atom.
        // Keep each arm's own call location, even for identical cons operations.
        private bool TryEmitClassifiedCons(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.List { Items: [Erlang.Pattern.Variable head], Tail: Erlang.Pattern.Variable tail }],
                    Body: Expr.Case { Clauses.Count: >= 2 } output
                },
                { Guard: null, Patterns: [var nil], Body: var done }]
                || !DistinctBindings(head, tail) || !IsEmptyListPattern(nil) || !IsNilExpression(done)
                || (output.Value is Expr.Block block ? block.Body : output.Value) is not Expr.Case
                {
                    Value: Expr.Variable selector, Clauses.Count: >= 2
                } classifier
                || selector.Name != head.Name || output.Clauses[^1].Patterns is not [var otherwise]
                || !IsFresh(otherwise) || Read(output.Clauses[^1]) is not { } fallback
                || classifier.Clauses[^1] is not { Patterns: [var last], Guard: null, Body: Expr.Literal { Value: Atom missing } }
                || !IsFresh(last))
            {
                return false;
            }

            var branches = new Dictionary<Atom, ClassifierCons>();
            foreach (var row in output.Clauses.SkipLast(1))
            {
                if (row.Patterns is not [Erlang.Pattern.Literal { Value: Atom key }]
                    || Read(row) is not { } arm || !branches.TryAdd(key, arm))
                {
                    return false;
                }
            }

            if (branches.ContainsKey(missing))
            {
                return false;
            }

            var keys = new SortedDictionary<System.Numerics.BigInteger, (Integer Key, ClassifierCons Arm)>();
            var ranges = new List<(long Low, long High, ClassifierCons Arm)>();
            foreach (var row in classifier.Clauses.SkipLast(1))
            {
                if (row is not { Body: Expr.Literal { Value: Atom key }, Patterns: [var pattern] })
                {
                    return false;
                }

                var arm = branches.GetValueOrDefault(key, fallback);
                if (pattern is Erlang.Pattern.Literal { Value: Integer integer } && row.Guard is null && ranges.Count == 0)
                {
                    if (!keys.TryAdd(integer.Value, (integer, arm)))
                    {
                        return false;
                    }
                }
                else if (IsFresh(pattern) && row.Guard is Expr.Binary { Operator: ErlangOperators.AndAlso } guard
                    && ReadInclusiveListIntegerBound(guard.Left, head.Name, true) is long low
                    && ReadInclusiveListIntegerBound(guard.Right, head.Name, false) is long high
                    && low <= high && low >= int.MinValue && high <= int.MaxValue
                    && ranges.All(old => high < old.Low || old.High < low))
                {
                    ranges.Add((low, high, arm));
                }
                else
                {
                    return false;
                }
            }

            // The strict comparison on the upper bound is important for
            // non-integral values. A gap must not fall into the next range.
            var intervals = ranges.Where(span => span.Arm != fallback).OrderBy(span => span.Low).ToArray();
            if (keys.Count < 2 || intervals.Length == 0
                || intervals.Any(span => span.Arm != intervals[0].Arm))
            {
                return false;
            }

            var accepted = intervals[0].Arm;
            var direct = keys.Values.Reverse().Select(item => item.Arm).Distinct()
                .Where(arm => arm != accepted && arm != fallback).ToArray();
            int failure = owner.nextLabel - 2;
            foreach (var arm in direct)
            {
                arm.Entry = Label();
            }

            int cascade = Label();
            accepted.Entry = Label();
            fallback.Entry = Label();
            int end = Label();
            owner.EmitNonemptyList(0, end);
            owner.EmitListParts(
                0,
                XRegisterTag,
                1,
                XRegisterTag,
                0
            );
            owner.EmitMembershipSelect(1, cascade, keys.Values.Select(item => ((Term)item.Key, item.Arm.Entry)));
            foreach (var arm in direct)
            {
                Emit(arm);
            }

            Mark(cascade);
            for (int i = 0; i < intervals.Length; i++)
            {
                var (low, high, _) = intervals[i];
                bool final = i == intervals.Length - 1;
                owner.Op(IsGreaterOrEqual, LabelTag, fallback.Entry);
                if (i == 0)
                {
                    owner.Operand(XRegisterTag, 1);
                }
                else
                {
                    owner.EmitTypedRegister(1, AnyTypeBits, lower: intervals[i - 1].High);
                }

                owner.LiteralOperand(Term.I(low));
                owner.Op(final ? IsGreaterOrEqual : IsLess, LabelTag, final ? fallback.Entry : accepted.Entry);
                owner.LiteralOperand(Term.I(high));
                owner.EmitTypedRegister(1, AnyTypeBits, lower: low);
            }

            Emit(accepted);
            Emit(fallback);
            Mark(end);
            owner.EmitNilTest(XRegisterTag, 0, failure);
            owner.instructions.WriteByte(Return);

            return true;

            bool IsFresh(Pattern pattern) => IsEffectWildcard(pattern)
                || pattern is Erlang.Pattern.Variable variable && variable.Name != head.Name && variable.Name != tail.Name;

            ClassifierCons? Read(Clause row)
            {
                if (row is not { Guard: null, Body: Expr.List { Items: [var item], Tail: Expr.Call call } }
                    || !MatchesVariables(call.Arguments, tail) || !TryResolveOrdinaryCallTarget(call, out var target))
                {
                    return null;
                }

                if (item is Expr.Variable variable && variable.Name == head.Name)
                {
                    return new(call with { Module = target }, null);
                }

                return TryFoldSourceConstant(item, out var constant) ? new(call with { Module = target }, constant) : null;
            }

            void Emit(ClassifierCons arm)
            {
                Mark(arm.Entry);
                int width = arm.Replacement is null ? 1 : 0;
                EmitFrameAllocation(1 + width, width);
                if (width != 0)
                {
                    SaveOutgoingX(1, 0);
                }

                EmitBranchCall(arm.Call, location);
                EmitOwnedRecordHeap(ConsHeapWords, 1);
                if (arm.Replacement is { } literal)
                {
                    EmitBranchCons(() => owner.LiteralOperand(literal), 0, 0);
                }
                else
                {
                    EmitBranchCons(() => owner.Operand(YRegisterTag, 0), 0, 0);
                }

                owner.EmitFrameReturn(width);
            }
        }
    }
}
