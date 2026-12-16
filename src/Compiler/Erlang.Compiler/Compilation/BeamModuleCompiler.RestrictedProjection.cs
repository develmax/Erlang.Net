using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // A forwarded argument is admissible if every incoming edge supplies one of
        // the allowed atoms. Earlier exhaustive literal rows exclude their key on
        // this edge. Intersect requirements at joins, including recursive edges.
        private bool HasRestrictedAtomColumn(
            FunctionDefinition function,
            int column,
            Atom first,
            Atom second
        )
        {
            if (!CanUseEntryTypeFacts() || first.Equals(second))
            {
                return false;
            }

            var sites = owner.atomCallSites ??= IndexAtomCallSites();
            var seen = new Dictionary<(string Name, int Arity, int Column), HashSet<Atom>>();
            var work = new Stack<(FunctionDefinition Caller, int Column, HashSet<Atom> Allowed)>();
            work.Push((function, column, [first, second]));
            bool initialized = false;
            while (work.TryPop(out var item))
            {
                var key = (item.Caller.Name, item.Caller.Arity, item.Column);
                if (seen.TryGetValue(key, out var required))
                {
                    if (required.IsSubsetOf(item.Allowed))
                    {
                        continue;
                    }

                    item.Allowed.IntersectWith(required);
                }

                seen[key] = item.Allowed;
                var signature = (item.Caller.Name, item.Caller.Arity);
                if (owner.exportedFunctions.Contains(signature) || owner.IsDeclaredNative(signature)
                    || sites.Indirect.Contains(signature) || !sites.Direct.TryGetValue(signature, out var calls))
                {
                    return false;
                }

                foreach (var site in calls)
                {
                    var source = site.Call.Arguments[item.Column];
                    var possible = new HashSet<Atom>();
                    if (HasBooleanOperatorResult(source) || source is Expr.Call invoke
                        && owner.HasBooleanCallResult(invoke, localFunctions.ContainsKey((invoke.Function, invoke.Arguments.Count))))
                    {
                        possible.Add(Term.A(ErlangBooleanAtoms.True));
                        possible.Add(Term.A(ErlangBooleanAtoms.False));
                    }
                    else if (!CollectReturnedAtoms(source, possible))
                    {
                        if (site.InNestedScope || source is not Expr.Variable name || name.Name == VariableScopeNames.Wildcard)
                        {
                            return false;
                        }

                        int input = FindAtomParameter(site.Clause.Patterns, name.Name);
                        if (input < 0)
                        {
                            return false;
                        }

                        var accepted = new HashSet<Atom>(item.Allowed);
                        foreach (var earlier in site.Caller.Clauses.TakeWhile(row => !ReferenceEquals(row, site.Clause)))
                        {
                            if (earlier.Guard is null && earlier.Patterns[input] is Erlang.Pattern.Literal { Value: Atom keyValue }
                                && IndependentVariables(earlier.Patterns.Where((_, index) => index != input)))
                            {
                                accepted.Add(keyValue);
                            }
                        }

                        work.Push((site.Caller, input, accepted));
                        continue;
                    }

                    if (!possible.IsSubsetOf(item.Allowed))
                    {
                        return false;
                    }

                    initialized |= possible.Count > 0;
                }
            }

            return initialized;
        }

        private bool TryEmitGuardedResultProjection(FunctionDefinition function)
        {
            if (recursiveClosure is not null || function.Clauses is not [
                { Guard: null, Patterns: [Erlang.Pattern.Variable given, Erlang.Pattern.Literal { Value: Atom early }, ..] shortcut, Body: var direct },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input, Erlang.Pattern.Literal { Value: Atom late }, ..,
                        Erlang.Pattern.Variable options] inputs,
                    Body: Expr.Sequence
                    {
                        Items: [var prefix, Expr.Case
                        {
                            Value: Expr.Call { Arguments: [Expr.Variable file, Expr.List { Items: { Count: > 0 } flags, Tail: Expr.Variable rest }] } build,
                            Clauses: [
                            {
                                Patterns: [Erlang.Pattern.Variable tuple],
                                Guard: Expr.Binary
                                {
                                    Operator: ErlangOperators.AndAlso, Left: var check, Right: Expr.Binary
                                    {
                                        Operator: ErlangOperators.NumericEqual or ErlangOperators.ExactEqual,
                                        Left: Expr.Call test, Right: Expr.Literal { Value: Atom key }
                                    }
                                },
                                Body: Expr.Call { Arguments: [Expr.Call project, ..] } next
                            },
                            { Guard: null, Patterns: [Erlang.Pattern.Variable ignored], Body: var reject }]
                        }]
                    }
                }]
                || !IndependentVariables(shortcut.Where((_, i) => i != 1))
                || !IndependentVariables(inputs.Where((_, i) => i != 1), tuple)
                || !IndependentVariables(inputs.Where((_, i) => i != 1), ignored)
                || IsWildcard(tuple) || IsWildcard(input) || inputs.Skip(2).Any(IsWildcard) || input.Name != file.Name || options.Name != rest.Name
                || !IsUnaryBif(check, AutoImportNames.IsTuple, tuple)
                || !ReadElement(test, tuple, out var index) || !ReadElement(project, tuple, out var field)
                || !TryFoldSourceConstant(reject, out var failure)
                || !TryResolveOrdinaryCallTarget(build, out var module)
                || !TryResolveOrdinaryCallTarget(next, out var destination)
                || !MatchesVariables(next.Arguments.Skip(1).ToArray(), inputs.Skip(2).Cast<Erlang.Pattern.Variable>().ToArray())
                || ReadColumnList(prefix, 1, 1) is not { } start || !MatchesVariables(start.Values, input)
                || !HasRestrictedAtomColumn(
                    function,
                    1,
                    early,
                    late
                ))
            {
                return false;
            }

            var values = new Term[flags.Count];
            for (int i = 0; i < flags.Count; ++i)
            {
                if (!TryFoldSourceConstant(flags[i], out var value))
                {
                    return false;
                }

                values[i] = value;
            }

            var shortcutCall = ReadColumnList(direct, 1, 1);
            if (shortcutCall is null ? !TryFoldSourceConstant(direct, out _)
                : IsWildcard(given) || !MatchesVariables(shortcutCall.Values, given))
            {
                return false;
            }

            int enter = Label();
            int bad = Label();
            owner.EmitAtomTest(1, early.Name, enter);
            if (shortcutCall is not null)
            {
                EmitOwnedRecordHeap(2, 1);
                EmitColumnList(shortcutCall, (XRegisterTag, 0));
                EmitPreparedTail(shortcutCall.Call, location);
            }
            else if (TryFoldSourceConstant(direct, out var result))
            {
                owner.EmitLiteralReturn(result);
            }

            Mark(enter);
            int size = inputs.Count - 1;
            EmitFrameAllocation(inputs.Count, size, 2);
            for (int i = inputs.Count - 1; i >= 2; --i)
            {
                SaveOutgoingX(i, inputs.Count - 1 - i);
            }

            SaveOutgoingX(0, size - 1);
            EmitColumnList(start, (XRegisterTag, 0));
            var at = EmitBranchCall(start.Call, location);
            EmitOwnedRecordHeap(values.Length * 2, 0);
            for (int i = values.Length - 1; i >= 0; --i)
            {
                owner.instructions.WriteByte(PutList);
                owner.LiteralOperand(values[i]);
                owner.Operand(i == values.Length - 1 ? YRegisterTag : XRegisterTag, 0);
                owner.Operand(XRegisterTag, i == 0 ? 1 : 0);
            }

            ReloadOutgoingY(size - 1, 0);
            owner.EmitSlotKills([size - 1]);
            at = EmitBranchCall(build with
            {
                Module = module
            }, at);
            owner.Op(IsTuple, LabelTag, bad);
            owner.Operand(XRegisterTag, 0);
            EmitProjection(index, bad, 1);
            owner.EmitAtomTest(1, key.Name, bad);
            owner.EmitCallLine(project, at);
            EmitProjection(field, 0, 0);
            for (int i = 0; i < size - 1; ++i)
            {
                ReloadOutgoingY(i, size - 1 - i);
            }

            EmitRetiredBranch(next with
            {
                Module = destination
            }, size, CallLocation(project, at));
            Mark(bad);
            owner.EmitConstant(failure, 0);
            owner.EmitFrameReturn(size);

            return true;

            bool ReadElement(Expr.Call call, Erlang.Pattern.Variable source, out Term position)
            {
                if (call is { Function: AutoImportNames.Element, Arguments: [Expr.Literal { Value: Integer element }, Expr.Variable arg] }
                    && element.Value > 0 && arg.Name == source.Name && owner.ResolvesErlangBif(call))
                {
                    position = element;

                    return true;
                }

                position = null!;

                return false;
            }

            void EmitProjection(Term position, int error, int register)
            {
                EmitElementInstruction(error);
                owner.LiteralOperand(position);
                owner.EmitTypedRegister(0, TupleTypeBits);
                owner.Operand(XRegisterTag, register);
            }
        }
    }
}
