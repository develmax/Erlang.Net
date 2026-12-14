using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record EffectAlternative(
            Atom Key,
            Term Result,
            Expr.Match? Check,
            Expr.Call? Call,
            Atom? Expected
        );

        private EffectAlternative[]? ReadEffectAlternatives(Expr.Case choice)
        {
            var branches = new Dictionary<Atom, EffectAlternative>();
            foreach (var row in choice.Clauses)
            {
                if (row is not { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom key }] } || branches.ContainsKey(key))
                {
                    return null;
                }
                if (AttributeLiteral.TryNormalizeConstant(row.Body, out var result))
                {
                    branches.Add(key, new(
                        key,
                        result,
                        null,
                        null,
                        null
                    ));
                }
                else if (row.Body is Expr.Sequence
                {
                    Items: [Expr.Match
                    {
                        Pattern: Erlang.Pattern.Literal { Value: Atom expected },
                        Value: Expr.Call call
                    } match, var returned]
                }
                    && call.Arguments.All(argument => argument is Expr.Literal) && TryResolveOrdinaryCallTarget(call, out _)
                    && AttributeLiteral.TryNormalizeConstant(returned, out var literal))
                {
                    branches.Add(key, new(
                        key,
                        literal,
                        match,
                        call,
                        expected
                    ));
                }
                else
                {
                    return null;
                }
            }

            return branches.Count >= 2
                ? branches.Values.OrderByDescending(row => row.Key, Comparer<Atom>.Create(CompareAtoms)).ToArray() : null;
        }

        private sealed record EffectGate(
            Expr.Call Test,
            Atom Key,
            Term Constant,
            Expr.Call Start,
            Expr.Match Check,
            Atom Tag
        );

        private EffectGate? ReadEffectGate(Expr source, Erlang.Pattern.Variable input)
        {
            if (source is not Expr.Case
                {
                    Value: Expr.Call { Arguments: [Expr.Literal] } test, Clauses: [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom key }], Body: Expr.Sequence
                        {
                            Items: [
                        Expr.Match { Pattern: Erlang.Pattern.Variable binding, Value: var descriptor },
                        Expr.Match
                            {
                                Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom tag }, var unused] },
                                Value: Expr.Call { Arguments: [Expr.Literal, Expr.Variable saved] } start
                            } check, Expr.Literal]
                        }
                    },
                    { Guard: null, Patterns: [var skip], Body: Expr.Literal }]
                }
                || !IsWildcard(unused) || !DistinctBindings(input, binding) || !IndependentVariables([skip], input)
                || saved.Name != binding.Name || !AttributeLiteral.TryNormalizeConstant(descriptor, out var constant)
                || !TryResolveOrdinaryCallTarget(test, out _) || !TryResolveOrdinaryCallTarget(start, out _))
            {
                return null;
            }

            return new(
                test,
                key,
                constant,
                start,
                check,
                tag
            );
        }

        private BeamSourceLocation EmitEffectGate(EffectGate gate, int badmatch)
        {
            int done = Label();
            owner.EmitConstant(((Expr.Literal)gate.Test.Arguments[0]).Value, 0);
            var at = EmitBranchCall(gate.Test, location);
            owner.EmitAtomTest(0, gate.Key.Name, done);
            owner.EmitConstant(gate.Constant, 1);
            owner.EmitConstant(((Expr.Literal)gate.Start.Arguments[0]).Value, 0);
            EmitBranchCall(gate.Start, at);
            owner.EmitRecordTest(
                badmatch,
                XRegisterTag,
                0,
                gate.Tag,
                2
            );
            Mark(done);

            return at;
        }

        private bool TryEmitCheckedMapSelection(FunctionDefinition function)
        {
            if (recursiveClosure is not null || !CanUseEntryTypeFacts() || !owner.CoreMapCallsEnabled
                || function.Clauses is not [
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Variable input],
                        Body: Expr.Sequence
                        {
                            Items: [
                        var gate,
                        Expr.Match
                            {
                                Pattern: Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Variable first, Erlang.Pattern.Variable second] },
                                Value: Expr.Case
                                {
                                    Value: Expr.Call { Arguments: [Expr.Literal key] } fetch, Clauses: [
                                    {
                                        Guard: null, Patterns: [Erlang.Pattern.Tuple
                                        {
                                            Items: [Erlang.Pattern.Literal { Value: Atom tag },
                                    Erlang.Pattern.Variable value]
                                        }], Body: Expr.Tuple { Items: [Expr.Call left, Expr.Call right] }
                                    },
                                    { Guard: null, Patterns: [var unused], Body: Expr.Tuple { Items: [var a, var b] } }]
                                }
                            },
                        Expr.Match { Pattern: Erlang.Pattern.Variable config, Value: Expr.Map { Base: null } map },
                        Expr.Match
                            {
                                Pattern: Erlang.Pattern.Variable name,
                                Value: Expr.Case { Value: Expr.Call { Arguments: [Expr.Literal option, Expr.Variable options, Expr.Literal seed] } read } choice
                            },
                        Expr.Match
                            {
                                Pattern: Erlang.Pattern.Literal { Value: Atom expected },
                                Value: Expr.Call { Arguments: [Expr.Variable selected, Expr.Literal argument, Expr.Variable payload] } finish
                            } final]
                        }
                    }]
                || ReadEffectGate(gate, input) is not { } initial || !DistinctBindings(
                    input,
                    first,
                    second,
                    config,
                    name,
                    value
                )
                || !IndependentVariables([unused], input) || !IsBoundMapRead(left, value.Name) || !IsBoundMapRead(right, value.Name)
                || !AttributeLiteral.TryNormalizeConstant(a, out var defaultLeft) || !AttributeLiteral.TryNormalizeConstant(b, out var defaultRight)
                || map.Fields.Any(field => field.Exact) || ReadDirectMapFields(map) is not { Count: > 0 } fields
                || fields.Count != map.Fields.Count || fields.Values.Any(field => field is not Expr.Variable item
                    || item.Name != first.Name && item.Name != second.Name)
                || options.Name != input.Name || selected.Name != name.Name || payload.Name != config.Name
                || !TryResolveOrdinaryCallTarget(fetch, out _) || !TryResolveOrdinaryCallTarget(read, out _)
                || !TryResolveOrdinaryCallTarget(finish, out _) || ReadEffectAlternatives(choice) is not { } branches)
            {
                return false;
            }

            EmitFrameAllocation(1, 2);
            EmitFrameInitialization(0, 1);
            SaveOutgoingX(0, 1);
            int invalid = owner.nextLabel + 3 + branches.Length + 1;
            var at = EmitEffectGate(initial, invalid);
            int fallback = Label();
            int construct = Label();
            owner.EmitConstant(key.Value, 0);
            at = EmitBranchCall(fetch, at);
            owner.EmitRecordTest(
                fallback,
                XRegisterTag,
                0,
                tag,
                2
            );
            owner.EmitTuplePart(0, 1, 0);
            owner.EmitCallLine(left, at);
            owner.Op(BifTwo, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, ErlangModuleNames.MapGet, 2));
            owner.LiteralOperand(((Expr.Literal)left.Arguments[0]).Value);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            EmitBoundMapRead(
                right,
                XRegisterTag,
                0,
                0,
                CallLocation(left, at)
            );
            owner.Op(Swap, XRegisterTag, 0);
            owner.Operand(XRegisterTag, 1);
            JumpTo(construct);
            Mark(fallback);
            owner.EmitConstant(defaultRight, 1);
            owner.EmitConstant(defaultLeft, 0);
            Mark(construct);
            EmitMapInstruction(
                false,
                0,
                null,
                2,
                fields.Count,
                0,
                YRegisterTag
            );
            foreach (var field in fields)
            {
                owner.LiteralOperand(field.Key);
                owner.Operand(XRegisterTag, ((Expr.Variable)field.Value).Name == first.Name ? 0 : 1);
            }
            ReloadOutgoingY(1, 1);
            owner.EmitConstant(seed.Value, 2);
            owner.EmitSlotKills([1]);
            owner.EmitConstant(option.Value, 0);
            var previous = EmitBranchCall(read, at);
            int[] labels = branches.Select(_ => Label()).ToArray();
            int joined = Label();
            var failures = new List<Expr.Match> { initial.Check };
            int unmatched = invalid + branches.Count(branch => branch.Check is not null) + 2;
            owner.EmitMembershipSelect(0, unmatched, branches.Select((branch, i) => ((Term)branch.Key, labels[i])).Reverse());
            for (int i = 0; i < branches.Length; ++i)
            {
                var branch = branches[i];
                Mark(labels[i]);
                if (branch.Call is { } effect)
                {
                    for (int j = effect.Arguments.Count - 1; j >= 0; --j)
                    {
                        owner.EmitConstant(((Expr.Literal)effect.Arguments[j]).Value, j);
                    }
                    EmitBranchCall(effect, previous);
                    owner.EmitAtomTest(0, branch.Expected!.Name, invalid + failures.Count);
                    failures.Add(branch.Check!);
                }
                owner.EmitConstant(branch.Result, 0);
                if (i != branches.Length - 1)
                {
                    JumpTo(joined);
                }
            }

            Mark(joined);
            ReloadOutgoingY(0, 2);
            owner.EmitConstant(argument.Value, 1);
            EmitRangeTrim(2, 0);
            EmitBranchCall(finish, previous);
            owner.EmitAtomTest(0, expected.Name, invalid + failures.Count);
            owner.EmitFrameReturn(0);
            failures.Add(final);
            foreach (var failure in failures)
            {
                EmitRowFailure(
                    Label(),
                    failure,
                    XRegisterTag,
                    0
                );
            }
            Mark(Label());
            EmitCaseEnd(CaseSourceLocation(choice));

            return true;
        }
    }
}
