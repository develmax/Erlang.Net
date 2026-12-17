using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // Prove an invariant over the list spine, including values reaching a
        // private parameter through tail calls and list-valued case alternatives.
        // The atom alternative is admitted only above an explicit is_list guard.
        private bool HasProperPairColumn(
            FunctionDefinition function,
            int column,
            Expr.Call? producer = null,
            Atom? alternate = null
        )
        {
            if (!CanUseEntryTypeFacts())
            {
                return false;
            }

            var sites = owner.atomCallSites ??= IndexAtomCallSites();
            var arguments = new HashSet<(string Name, int Arity, int Index)>();
            var results = new HashSet<(string Name, int Arity, bool Filtered)>();
            bool seeded = false;

            return (producer is null ? CheckIncoming(function, column)
                : CheckResult(
                    producer,
                    function,
                    function.Clauses[0],
                    true
                )) && seeded;

            bool CheckIncoming(FunctionDefinition target, int index)
            {
                var signature = (target.Name, target.Arity);
                if (owner.exportedFunctions.Contains(signature) || sites.Indirect.Contains(signature)
                    || owner.IsDeclaredNative(signature) || !sites.Direct.TryGetValue(signature, out var calls))
                {
                    return false;
                }

                if (!arguments.Add((target.Name, target.Arity, index)))
                {
                    return true;
                }

                foreach (var site in calls)
                {
                    if (site.InNestedScope)
                    {
                        return false;
                    }

                    var argument = site.Call.Arguments[index];
                    var terminal = site.Clause.Body is Expr.Sequence { Items: [.., var last] } ? last : site.Clause.Body;
                    if (argument is Expr.Variable binding && terminal is Expr.Case decision
                        && decision.Clauses.Any(row => row.Patterns is [Erlang.Pattern.Variable name]
                            && name.Name == binding.Name && !IsWildcard(name) && ReferenceEquals(row.Body, site.Call)
                            && IsUnaryBif(row.Guard, AutoImportNames.IsList, name)))
                    {
                        if (!CheckResult(
                            decision.Value,
                            site.Caller,
                            site.Clause,
                            true
                        ))
                        {
                            return false;
                        }
                    }
                    else if (!CheckResult(
                        argument,
                        site.Caller,
                        site.Clause,
                        false
                    ))
                    {
                        return false;
                    }
                }

                return true;
            }

            bool CheckResult(
                Expr value,
                FunctionDefinition caller,
                Clause row,
                bool filtered
            )
            {
                switch (value)
                {
                    case Expr.Literal { Value: Atom atom }:
                        return filtered && (alternate is null || alternate.Equals(atom));
                    case Expr.Literal { Value: Nil }:
                    case Expr.List { Items.Count: 0, Tail: null }:
                        seeded = true;

                        return true;
                    case Expr.List list:
                        if (list.Items.Any(item => item is not Expr.Tuple { Items.Count: 2 }
                            and not Expr.Literal { Value: TupleTerm { Items.Count: 2 } }))
                        {
                            return false;
                        }

                        if (list.Tail is null)
                        {
                            seeded = true;

                            return true;
                        }

                        return CheckResult(
                            list.Tail,
                            caller,
                            row,
                            false
                        );
                    case Expr.Sequence { Items: [.., var last] }:
                        return CheckResult(
                            last,
                            caller,
                            row,
                            filtered
                        );
                    case Expr.Case choice:
                        return choice.Clauses.All(arm => CheckResult(
                            arm.Body,
                            caller,
                            row,
                            filtered
                        ));
                    case Expr.If condition:
                        return condition.Clauses.All(arm => CheckResult(
                            arm.Body,
                            caller,
                            row,
                            filtered
                        ));
                    case Expr.Variable binding when binding.Name != VariableScopeNames.Wildcard:
                        for (int i = 0; i < row.Patterns.Count; i++)
                        {
                            var source = row.Patterns[i] is Erlang.Pattern.List pattern ? pattern.Tail : row.Patterns[i];
                            if (source is Erlang.Pattern.Variable variable && variable.Name == binding.Name)
                            {
                                return CheckIncoming(caller, i);
                            }
                        }

                        return false;
                    case Expr.Call
                    {
                        Module: ListModuleNames.Module, Function: ListModuleNames.Reverse,
                        DynamicRemote: false, Arguments: [var argument]
                    }:
                        return CheckResult(
                            argument,
                            caller,
                            row,
                            false
                        );
                    case Expr.Call { Module: null, DynamicRemote: false } call:
                        var key = (call.Function, call.Arguments.Count);
                        if (!localFunctions.TryGetValue(key, out var callee) || owner.IsDeclaredNative(key))
                        {
                            return false;
                        }

                        return !results.Add((callee.Name, callee.Arity, filtered))
                            || callee.Clauses.All(branch => CheckResult(
                                branch.Body,
                                callee,
                                branch,
                                filtered
                            ));
                    default:
                        return false;
                }
            }
        }

        private Action? ReadGroupedCursorEnd(FunctionDefinition function, Clause end)
        {
            if (end is not { Guard: null, Patterns: [var empty, ..] } || !IsEmptyListPattern(empty)
                || !IndependentVariables(end.Patterns.Skip(1)))
            {
                return null;
            }

            if (TryFoldSourceConstant(end.Body, out var done))
            {
                return () => owner.EmitLiteralReturn(done);
            }

            if (end.Patterns is not [_, Erlang.Pattern.Variable flag, .., Erlang.Pattern.Variable list]
                || IsWildcard(flag) || IsWildcard(list) || end.Body is not Expr.If
                {
                    Clauses: [
                    {
                        Guard: Expr.Unary { Operator: ErlangOperators.Not, Operand: Expr.Variable condition },
                        Body: Expr.Case
                        {
                            Value: Expr.Call { Arguments: [var lookup, var position, Expr.Variable items] } inspect,
                            Clauses: [
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Tuple
                                { Items: [Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable field] }],
                                Body: Expr.Tuple { Items: [var first, Expr.Variable source] }
                            },
                            {
                                Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom missing }],
                                Body: Expr.Tuple { Items: [var second, Expr.Variable fallback] }
                            }]
                        } decision
                    },
                    { Guard: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }, Body: Expr.Variable plain }]
                }
                || !IndependentVariables(end.Patterns.Skip(1), field)
                || flag.Name != condition.Name || items.Name != list.Name || source.Name != list.Name
                || fallback.Name != list.Name || plain.Name != list.Name
                || !TryFoldSourceConstant(first, out var yes) || !TryFoldSourceConstant(second, out var no)
                || !TryFoldSourceConstant(lookup, out var key) || !TryFoldSourceConstant(position, out var index)
                || !TryResolveOrdinaryCallTarget(inspect, out var target)
                || !HasRestrictedAtomColumn(
                    function,
                    1,
                    Term.A(ErlangBooleanAtoms.True),
                    Term.A(ErlangBooleanAtoms.False)
                ))
            {
                return null;
            }

            return () =>
            {
                int check = Label();
                int absent = Label();
                int fail = Label();
                int last = function.Arity - 1;
                owner.EmitAtomTest(1, ErlangBooleanAtoms.True, check);
                owner.MoveToX0(XRegisterTag, last);
                owner.instructions.WriteByte(Return);
                Mark(check);
                EmitFrameAllocation(function.Arity, 1);
                SaveOutgoingX(last, 0);
                owner.EmitConstant(index, 1);
                if (last != 2)
                {
                    owner.MoveRegister(
                        XRegisterTag,
                        last,
                        XRegisterTag,
                        2
                    );
                }

                owner.EmitConstant(key, 0);
                EmitBranchCall(inspect with
                {
                    Module = target
                }, location);
                EmitCheckedPairSelector(tag, absent, fail);
                EmitRetainedConstantPair(yes, 1);
                Mark(absent);
                owner.EmitAtomTest(0, missing.Name, fail);
                EmitRetainedConstantPair(no, 1);
                Mark(fail);
                EmitCaseEnd(CaseSourceLocation(decision));
            };
        }

        private bool TryEmitGroupedPairCursor(FunctionDefinition function, int failure)
        {
            int width = function.Arity;
            if (recursiveClosure is not null || width < 3 || width + 2 >= FirstReservedXRegister
                || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.List
                    {
                        Items: [
                            Erlang.Pattern.Tuple { Items: [var empty, Erlang.Pattern.Variable ignored] }],
                        Tail: Erlang.Pattern.Variable rest
                    }, ..] skipInputs,
                    Body: Expr.Call { Module: null, DynamicRemote: false } skip
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.List
                    {
                        Items: [
                            Erlang.Pattern.Tuple
                        {
                            Items: [Erlang.Pattern.List
                            {
                                Items: [Erlang.Pattern.Variable head],
                                Tail: Erlang.Pattern.Variable tail
                            }, Erlang.Pattern.Variable data]
                        }],
                        Tail: Erlang.Pattern.Variable outer
                    }, ..] inputs,
                    Body: Expr.Case
                    {
                        Value: Expr.Call { Arguments: [Expr.Call convert, ..] } inspect,
                        Clauses: [
                        { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom key }], Body: var whenEqual },
                        { Guard: null, Patterns: [Erlang.Pattern.Variable name], Body: Expr.Call advance }]
                    }
                }, var end]
                || !IsEmptyListPattern(empty) || !IndependentVariables(skipInputs.Skip(1), rest, ignored)
                || IsWildcard(rest) || skipInputs.Skip(1).Any(IsWildcard) || skip.Function != function.Name
                || !MatchesVariables(skip.Arguments, [rest, .. skipInputs.Skip(1).Cast<Erlang.Pattern.Variable>()])
                || !IndependentVariables(
                    inputs.Skip(1),
                    head,
                    tail,
                    data,
                    outer,
                    name
                )
                || !DistinctBindings(
                    head,
                    tail,
                    data,
                    outer
                ) || inputs.Skip(1).Any(IsWildcard)
                || !MatchesVariables(convert.Arguments, head) || !TryResolveOrdinaryCallTarget(convert, out var convertTarget)
                || !TryResolveOrdinaryCallTarget(inspect, out var inspectTarget)
                || !entries.ContainsKey((function.Name, width)) || ReadGroupedCursorEnd(function, end) is not { } finish)
            {
                return false;
            }

            bool collecting = whenEqual is Expr.Call;
            var parameters = inputs.Skip(1).Cast<Erlang.Pattern.Variable>().ToArray();
            var forwarded = collecting ? parameters[..^1] : parameters;
            if (!MatchesVariables(inspect.Arguments.Skip(1).ToArray(), [.. forwarded, data])
                || !IsAdvance(advance, false)
                || (whenEqual is Expr.Call retain ? !IsAdvance(retain, true)
                    : !TryFoldSourceConstant(whenEqual, out var result) || !result.Equals(key))
                || !HasProperPairColumn(function, 0))
            {
                return false;
            }

            int other = Label();
            int emptyGroup = Label();
            int exhausted = Label();
            int item = width;
            int groups = width + 1;
            int group = width + 2;
            int context = collecting ? 2 : 1;
            int frame = context + width + 1;
            owner.EmitNonemptyList(0, exhausted);
            owner.EmitListParts(
                0,
                XRegisterTag,
                item,
                XRegisterTag,
                groups
            );
            owner.EmitTuplePart(item, 0, group);
            owner.frameEntryTupleReads.Add((entries[(function.Name, width)], item, 1, item));
            owner.EmitTuplePart(item, 1, item);
            owner.EmitNonemptyList(group, emptyGroup);
            EmitFrameAllocation(group + 1, frame);
            SaveOutgoingX(item, context);
            SaveOutgoingX(groups, context + 1);
            for (int i = width - 1; i >= 1; --i)
            {
                SaveOutgoingX(i, frame - i);
            }

            owner.EmitListParts(
                group,
                collecting ? YRegisterTag : XRegisterTag,
                collecting ? 1 : 0,
                YRegisterTag,
                0
            );
            if (collecting)
            {
                ReloadOutgoingY(1, 0);
            }

            var at = EmitBranchCall(convert with
            {
                Module = convertTarget
            }, location);
            ReloadOutgoingY(context, forwarded.Length + 1);
            for (int i = forwarded.Length; i >= 1; --i)
            {
                ReloadOutgoingY(frame - i, i);
            }

            at = EmitBranchCall(inspect with
            {
                Module = inspectTarget
            }, at);
            owner.EmitAtomTest(0, key.Name, other);
            if (whenEqual is Expr.Call retry)
            {
                EmitAdvance(retry, false);
            }
            else
            {
                owner.EmitFrameReturn(frame);
            }

            Mark(other);
            EmitAdvance(advance, collecting);
            Mark(emptyGroup);
            owner.EmitNilTest(XRegisterTag, group, failure);
            owner.MoveToX0(XRegisterTag, groups);
            EmitPreparedTail(skip, location);
            Mark(exhausted);
            finish();

            return true;

            bool IsAdvance(Expr.Call recur, bool equal)
            {
                if (recur is not
                    {
                        Module: null, DynamicRemote: false, Arguments: [
                    Expr.List { Items: [Expr.Tuple { Items: var pair }], Tail: Expr.Variable remaining }, ..]
                    }
                    || recur.Function != function.Name || recur.Arguments.Count != width
                    || remaining.Name != outer.Name || !MatchesVariables(pair, tail, data)
                    || !MatchesVariables(recur.Arguments.Skip(1).Take(forwarded.Length).ToArray(), forwarded))
                {
                    return false;
                }

                return !collecting || recur.Arguments[^1] is Expr.List
                {
                    Items: [Expr.Tuple { Items: [Expr.Variable original, var value] }], Tail: Expr.Variable prior
                } && original.Name == head.Name && prior.Name == parameters[^1].Name
                    && (equal ? TryFoldSourceConstant(value, out var known) && known.Equals(key)
                        : !IsWildcard(name) && value is Expr.Variable used && used.Name == name.Name);
            }

            void EmitAdvance(Expr.Call recur, bool live)
            {
                int temporary = live ? 1 : 0;
                EmitOwnedRecordHeap(collecting ? 10 : 5, temporary);
                owner.EmitTupleHeader(XRegisterTag, 2, temporary);
                owner.Operand(YRegisterTag, 0);
                owner.Operand(YRegisterTag, context);
                EmitConsWithSavedTail(temporary, context + 1, temporary);
                if (collecting)
                {
                    int output = 1 - temporary;
                    owner.EmitTupleHeader(XRegisterTag, 2, output);
                    owner.Operand(YRegisterTag, 1);
                    if (live)
                    {
                        owner.Operand(XRegisterTag, 0);
                    }
                    else
                    {
                        owner.LiteralOperand(key);
                    }

                    EmitConsWithSavedTail(output, context + 2, width - 1);
                }

                for (int i = forwarded.Length; i >= 1; --i)
                {
                    if (i == 1 && live)
                    {
                        owner.MoveToX0(XRegisterTag, temporary);
                    }

                    ReloadOutgoingY(frame - i, i);
                }

                EmitRetiredBranch(recur, frame, at);
            }

            void EmitConsWithSavedTail(int source, int slot, int destination)
            {
                owner.Op(PutList, XRegisterTag, source);
                owner.Operand(YRegisterTag, slot);
                owner.Operand(XRegisterTag, destination);
            }
        }
    }
}
