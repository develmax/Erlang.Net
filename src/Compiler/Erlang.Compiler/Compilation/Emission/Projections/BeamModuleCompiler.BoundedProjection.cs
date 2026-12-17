using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record BoundedProjection(
            Erlang.Pattern.Variable Index,
            Expr.Fun Lambda,
            Expr.Call Fold,
            Term Seed,
            Expr.Call Convert,
            Integer Minimum,
            Integer Increment,
            Integer Threshold,
            Integer Limit,
            Integer Fallback,
            (Atom Tag, Integer Index, Expr.Call Tail)[] Aliases,
            long Lower,
            long Upper
        );

        private bool IsProjectionMaximum(Expr.Fun lambda, Erlang.Pattern.Variable index)
        {
            if (lambda is not
                {
                    SelfName: null, Clauses: [
                    {
                        Patterns: [Erlang.Pattern.Variable input, Erlang.Pattern.Variable acc],
                        Guard: Expr.Binary { Operator: ErlangOperators.Greater, Left: Expr.Call first, Right: Expr.Variable test },
                        Body: Expr.Call repeat
                    },
                    { Guard: null, Patterns: [Erlang.Pattern.Variable ignored, Erlang.Pattern.Variable other], Body: Expr.Variable keep }]
                }
                || !DistinctBindings(index, input, acc) || !IndependentVariables([ignored], other) || IsWildcard(other)
                || test.Name != acc.Name || keep.Name != other.Name)
            {
                return false;
            }

            return new[] { first, repeat }.All(call => call.Function == AutoImportNames.Element
                && !call.DynamicRemote && owner.ResolvesErlangBif(call) && MatchesVariables(call.Arguments, index, input));
        }

        private BoundedProjection? ReadBoundedProjection(FunctionDefinition function)
        {
            if (function.Arity != 3 || function.Clauses.Count < 3 || function.Clauses[^1] is not
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable index, Erlang.Pattern.Variable data, Erlang.Pattern.Variable budget],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable max, Value: Expr.Call
                            {
                                Arguments: [
                            Expr.Fun lambda, var seed, Expr.Variable input]
                            } fold
                        },
                        Expr.Match
                        {
                            Pattern: Erlang.Pattern.Variable size, Value: Expr.If
                            {
                                Clauses: [
                                {
                                    Guard: Expr.Binary { Operator: ErlangOperators.Greater, Left: Expr.Variable value, Right: Expr.Literal { Value: Integer minimum } },
                                    Body: Expr.Binary
                                    {
                                        Operator: ErlangOperators.Plus, Left: Expr.Call
                                        {
                                            Function: AutoImportNames.Round,
                                            Arguments: [Expr.Call convert]
                                        } round, Right: Expr.Literal { Value: Integer increment }
                                    }
                                },
                                { Guard: var otherwise, Body: Expr.Literal { Value: Integer small } }]
                            }
                        },
                        Expr.If
                        {
                            Clauses: [
                            {
                                Guard: Expr.Binary
                                {
                                    Operator: ErlangOperators.AndAlso,
                                    Left: Expr.Binary { Operator: ErlangOperators.Greater, Left: Expr.Variable width, Right: Expr.Literal { Value: Integer threshold } },
                                    Right: Expr.Binary
                                    {
                                        Operator: ErlangOperators.Greater,
                                        Left: Expr.Binary { Operator: ErlangOperators.Minus, Left: Expr.Variable source, Right: Expr.Variable used },
                                        Right: Expr.Literal { Value: Integer limit }
                                    }
                                }, Body: Expr.Variable final
                            },
                            { Guard: var defaultGuard, Body: Expr.Literal { Value: Integer fallback } }]
                        }]
                    }
                }
                || !DistinctBindings(
                    index,
                    data,
                    budget,
                    max,
                    size
                ) || data.Name != input.Name || max.Name != value.Name
                || !MatchesVariables(convert.Arguments, max) || width.Name != size.Name || used.Name != size.Name
                || source.Name != budget.Name || final.Name != size.Name || !IsDefaultGuard(otherwise) || !IsDefaultGuard(defaultGuard)
                || !TryFoldSourceConstant(seed, out var initial) || !TryResolveOrdinaryCallTarget(fold, out _) || !owner.ResolvesErlangBif(round)
                || !TryResolveOrdinaryCallTarget(convert, out var module) || module != MathNativeNames.Module || !ReturnsMathFloat(convert.Function, 1)
                || small.Value > threshold.Value || TermOrderLowerBound(threshold) is not long bound || bound >= long.MaxValue
                || !IsProjectionMaximum(lambda, index) || owner.IsDeclaredNative((function.Name, function.Arity)))
            {
                return null;
            }

            var aliases = new List<(Atom Tag, Integer Index, Expr.Call Tail)>();
            var keys = new HashSet<Atom>();
            foreach (var clause in function.Clauses.SkipLast(1))
            {
                if (clause is not
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable list,
                            Erlang.Pattern.Variable remaining], Body: Expr.Call
                            {
                                Module: null, DynamicRemote: false,
                                Arguments: [Expr.Literal { Value: Integer field }, Expr.Variable forwarded, Expr.Variable last]
                            } tail
                    }
                    || !keys.Add(tag) || !DistinctBindings(list, remaining) || tail.Function != function.Name
                    || forwarded.Name != list.Name || last.Name != remaining.Name || TermOrderLowerBound(field) is null)
                {
                    return null;
                }
                aliases.Add((tag, field, tail));
            }
            bool seeded = false;
            if (!HasOnlyLocalCalls(
                function,
                3,
                (caller, site) =>
            {
                if (aliases.Any(alias => ReferenceEquals(alias.Tail, site)))
                {
                    return true;
                }
                if (site.Arguments is not [Expr.Literal { Value: Atom key }, _, Expr.Variable variable] || !keys.Contains(key)
                    || caller.Clauses.FirstOrDefault(clause => HasUnshadowedInvocation(clause, site)) is not { Body: Expr.Sequence series })
                {
                    return false;
                }

                // Require a dominating numeric definition for every nonrecursive input.
                int current = Array.FindIndex(series.Items.ToArray(), item => item is Expr.Match match && ReferenceEquals(match.Value, site));
                seeded = true;

                return current > 0 && series.Items.Take(current).Any(item => item is Expr.Match
                {
                    Pattern: Erlang.Pattern.Variable target, Value: Expr.Binary { Operator: ErlangOperators.Minus or ErlangOperators.Plus }
                }
                    && target.Name == variable.Name);
            }
            ) || !seeded)
            {
                return null;
            }

            return new(
                index,
                lambda,
                fold,
                initial,
                convert,
                minimum,
                increment,
                threshold,
                limit,
                fallback,
                aliases.OrderByDescending(row => row.Tag, Comparer<Atom>.Create(CompareAtoms)).ToArray(),
                aliases.Min(row => (long)row.Index.Value),
                aliases.Max(row => (long)row.Index.Value)
            );
        }

        private void EmitRoundInteger(int live, int register)
        {
            owner.Op(GcBifOne, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, live);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, AutoImportNames.Round, 1));
            owner.EmitTypedRegister(register, FloatTypeBits);
            owner.Operand(XRegisterTag, register);
        }

        private bool TryEmitBoundedProjection(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || owner.receiveScratchRegisters is not null)
            {
                return false;
            }
            if (recursiveClosure is { SelfName: null, CaptureCount: 1, LexicalOwner: { } parent }
                && ReadBoundedProjection(parent) is { } captured && function.Clauses.Count == 2
                && function.Clauses.Select((row, index) => ReferenceEquals(row.Body, captured.Lambda.Clauses[index].Body)
                    && ReferenceEquals(row.Guard, captured.Lambda.Clauses[index].Guard)).All(match => match))
            {
                int same = Label();
                owner.Op(BifTwo, LabelTag, same);
                owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, AutoImportNames.Element, 2));
                owner.EmitTypedRegister(
                    2,
                    IntegerTypeBits,
                    captured.Lower,
                    captured.Upper
                );
                owner.Operand(XRegisterTag, 0);
                owner.Operand(XRegisterTag, 0);
                owner.Op(IsLess, LabelTag, same);
                owner.Operand(XRegisterTag, 1);
                owner.Operand(XRegisterTag, 0);
                owner.instructions.WriteByte(Return);
                Mark(same);
                owner.MoveToX0(XRegisterTag, 1);
                owner.instructions.WriteByte(Return);

                return true;
            }
            if (recursiveClosure is not null || ReadBoundedProjection(function) is not { } plan)
            {
                return false;
            }

            var targets = plan.Aliases.Select(alias => (alias.Tag, alias.Index, alias.Tail, Target: Label())).ToArray();
            int numeric = Label();
            int done = Label();
            owner.EmitMembershipSelect(
                0,
                numeric,
                targets.Reverse().Select(row => ((Term)row.Tag, row.Target)),
                AtomTypeBits | IntegerTypeBits,
                (plan.Lower, plan.Upper)
            );
            foreach (var row in targets)
            {
                Mark(row.Target);
                owner.EmitConstant(row.Index, 0);
                EmitPreparedTail(row.Tail, location);
            }
            Mark(numeric);
            owner.Op(AllocateHeap, BeamWire.UnsignedTag, 1);
            owner.EmitClosureHeap(1, 3, 1);
            SaveOutgoingX(2, 0);
            EmitGeneralClosure(plan.Lambda, heapChecked: true, captureRegisters: new Dictionary<string, int> { [plan.Index.Name] = 0 });
            owner.MoveRegister(
                XRegisterTag,
                1,
                XRegisterTag,
                2
            );
            owner.EmitConstant(plan.Seed, 1);
            var at = EmitBranchCall(plan.Fold, location);
            owner.Op(IsLess, LabelTag, done);
            owner.LiteralOperand(plan.Minimum);
            owner.Operand(XRegisterTag, 0);
            EmitBranchCall(plan.Convert, at);
            EmitRoundInteger(1, 0);
            EmitCheckedArithmetic(ErlangOperators.Plus, 1);
            owner.EmitTypedRegister(0, IntegerTypeBits);
            owner.LiteralOperand(plan.Increment);
            owner.Operand(XRegisterTag, 0);
            long lower = (long)plan.Threshold.Value + 1;
            owner.Op(IsGreaterOrEqual, LabelTag, done);
            owner.EmitTypedRegister(0, IntegerTypeBits);
            owner.LiteralOperand(Term.I(lower));
            EmitCheckedArithmetic(ErlangOperators.Minus, 1, done);
            owner.EmitTypedRegister(0, NumberTypeBits, registerTag: YRegisterTag);
            owner.EmitTypedRegister(0, IntegerTypeBits, lower: lower);
            owner.Operand(XRegisterTag, 1);
            owner.Op(IsLess, LabelTag, done);
            owner.LiteralOperand(plan.Limit);
            owner.EmitTypedRegister(1, NumberTypeBits);
            owner.EmitFrameReturn(1);
            Mark(done);
            owner.EmitConstant(plan.Fallback, 0);
            owner.EmitFrameReturn(1);

            return true;
        }
    }
}
