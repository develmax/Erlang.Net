using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // A private reducer can return the same accumulator to its owner.
        // It stays exclusive when each path transfers it once, either directly
        // or through this reducer, and the original seed is an atom.
        private bool HasExclusiveReducerEntries(FunctionDefinition reducer, Atom empty, HashSet<Expr.Call> internalCalls)
        {
            bool seeded = false;
            bool valid = HasOnlyLocalCalls(
                reducer,
                2,
                (caller, site) =>
            {
                if (internalCalls.Contains(site))
                {
                    return true;
                }
                if (!CanEmitClosedTryTuple(caller) || site.Arguments[0] is not Expr.Variable original
                    || caller.Clauses.FirstOrDefault(row => HasUnshadowedInvocation(row, site)) is not { } source)
                {
                    return false;
                }

                int column = source.Patterns.ToList().FindIndex(pattern =>
                    pattern is Erlang.Pattern.Variable input && input.Name == original.Name);
                if (column < 0)
                {
                    return false;
                }

                var transfers = new HashSet<Expr.Call>(ReferenceEqualityComparer.Instance);
                bool found = false;
                foreach (var row in caller.Clauses)
                {
                    if (row.Patterns[column] is not Erlang.Pattern.Variable state || IsWildcard(state)
                        || row.Patterns.SelectMany(Semantics.Variables).Count(name => name == state.Name) != 1)
                    {
                        return false;
                    }

                    if (row.Body is not Expr.Case decision)
                    {
                        continue;
                    }
                    if (decision.Value is not Expr.Variable selector || selector.Name == state.Name)
                    {
                        return false;
                    }

                    foreach (var arm in decision.Clauses)
                    {
                        var expressions = LocalFunctionEntries.Walk(arm.Body).ToArray();
                        if (expressions.OfType<Expr.Variable>().Count(item => item.Name == state.Name) != 1
                            || expressions.Any(item => item is Expr.Fun or Expr.Try or Expr.Receive or Expr.ListComprehension
                                or Expr.BinaryComprehension or Expr.MapComprehension))
                        {
                            return false;
                        }

                        var next = arm.Body is Expr.Sequence sequence ? sequence.Items[^1] : arm.Body;
                        if (next is not Expr.Call { Module: null, DynamicRemote: false } call || call.Function != caller.Name
                            || call.Arguments.Count != caller.Arity || call.Arguments[column] is not Expr.Variable successor)
                        {
                            return false;
                        }

                        if (successor.Name != state.Name)
                        {
                            if (arm.Body is not Expr.Sequence
                                {
                                    Items: [Expr.Match
                                    {
                                        Pattern: Erlang.Pattern.Variable result,
                                        Value: Expr.Call { Module: null, DynamicRemote: false, Arguments: [Expr.Variable input, _] } fold
                                    }, _]
                                }
                                || result.Name != successor.Name || input.Name != state.Name || fold.Function != reducer.Name
                                || row.Patterns.Concat(arm.Patterns).SelectMany(Semantics.Variables).Contains(result.Name)
                                || expressions.OfType<Expr.Variable>().Count(item => item.Name == result.Name) != 1)
                            {
                                return false;
                            }

                            found |= ReferenceEquals(site, fold);
                        }

                        transfers.Add(call);
                    }
                }

                return found && HasOnlyLocalCalls(
                    caller,
                    caller.Arity,
                    (outer, call) =>
                {
                    if (transfers.Contains(call))
                    {
                        return true;
                    }

                    seeded = true;

                    return ReadTransferredFoldInput(outer, call, column) is Expr.Literal { Value: Atom atom } && empty.Equals(atom);
                }
                );
            }
            );

            return valid && seeded;
        }

        private bool TryEmitExclusiveFlagReducer(FunctionDefinition function, int failure)
        {
            if (!CanEmitClosedTryTuple(function) || function.IsInlineFailure || function.Arity != 2 || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom missing }, Erlang.Pattern.Variable values],
                    Body: Expr.Call
                    {
                        Module: null, DynamicRemote: false,
                        Arguments: [Expr.RecordConstruction { Wildcard: null } initial, Expr.Variable sequence]
                    } seed
                },
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable state, Erlang.Pattern.List
                    {
                        Items: [Erlang.Pattern.Variable head], Tail: Erlang.Pattern.Variable tail
                    }],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match { Pattern: Erlang.Pattern.Variable updated, Value: Expr.Case { Value: Expr.Variable selector } choice },
                        Expr.Call { Module: null, DynamicRemote: false } recurse]
                    }
                },
                { Guard: null, Patterns: [Erlang.Pattern.Variable done, var nil], Body: Expr.Variable answer }]
                || IsWildcard(values) || sequence.Name != values.Name || seed.Function != function.Name
                || !DistinctBindings(
                    state,
                    head,
                    tail,
                    updated
                ) || selector.Name != head.Name
                || recurse.Function != function.Name || !MatchesVariables(recurse.Arguments, updated, tail)
                || IsWildcard(done) || answer.Name != done.Name || !IsEmptyListPattern(nil)
                || choice.Clauses.Count < 4 || choice.Clauses.Count % 2 != 0)
            {
                return false;
            }

            var columns = RecordExpressions.Create(initial).Items;
            string record = initial.Definition.Name;
            int width = columns.Count;
            var literals = new List<Term>();
            foreach (var column in columns)
            {
                if (!TryFoldSourceConstant(column, out var literal))
                {
                    return false;
                }

                literals.Add(literal);
            }

            var flags = new SortedDictionary<Atom, (int Field, Atom Empty, Atom Full, Term Error, Expr.Call Exit)>(AtomDispatchOrder);
            var written = new HashSet<int>();
            for (int i = 0; i < choice.Clauses.Count; i += 2)
            {
                if (choice.Clauses[i] is not
                    {
                        Patterns: [Erlang.Pattern.Literal { Value: Atom key }],
                        Body: Expr.RecordUpdate { Value: Expr.Variable source, Fields: [{ Value: Expr.Literal { Value: Atom full } } field] } update
                    }
                    || ReadFoldGuard(choice.Clauses[i].Guard) is not { } test || !IsFoldField(
                        test.Access,
                        state.Name,
                        record,
                        width
                    )
                    || source.Name != state.Name || update.Name != record || update.Arity != width || field.Index != test.Access.Index
                    || !written.Add(field.Index) || !test.Empty.Equals(literals[field.Index]) || test.Empty.Equals(full)
                    || choice.Clauses[i + 1] is not
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom duplicate }],
                        Body: Expr.Sequence
                        {
                            Items: [Expr.Match { Pattern: Erlang.Pattern.Variable previous, Value: Expr.RecordAccess access },
                            Expr.Call
                            {
                                Function: AutoImportNames.Exit, Arguments: [
                                Expr.Tuple { Items: [var reason, var token, Expr.Variable held] }]
                            } exit]
                        }
                    }
                    || !key.Equals(duplicate) || !DistinctBindings(
                        state,
                        head,
                        tail,
                        updated,
                        previous
                    ) || held.Name != previous.Name
                    || !IsFoldField(
                        access,
                        state.Name,
                        record,
                        width
                    ) || access.Index != field.Index
                    || !owner.ResolvesErlangBif(exit) || !TryFoldSourceConstant(reason, out var why) || !TryFoldSourceConstant(token, out var label)
                    || !flags.TryAdd(key, (field.Index, test.Empty, full, Term.Tuple(why, label, full), exit)))
                {
                    return false;
                }
            }

            if (!HasExclusiveReducerEntries(function, missing, new HashSet<Expr.Call>(ReferenceEqualityComparer.Instance) { seed, recurse }))
            {
                return false;
            }

            int initialized = Label();
            int empty = Label();
            int invalid = Label();
            int join = Label();
            var labels = flags.Keys.Reverse().ToDictionary(key => key, _ => Label());
            owner.EmitAtomTest(
                0,
                missing.Name,
                initialized,
                AtomTypeBits | TupleTypeBits
            );
            EmitOwnedRecordHeap(width + 1, 2);
            owner.EmitTupleHeader(XRegisterTag, width);
            foreach (var literal in literals)
            {
                owner.LiteralOperand(literal);
            }

            EmitPreparedTail(seed, location);
            Mark(initialized);
            owner.EmitNonemptyList(1, empty);
            owner.EmitListParts(
                1,
                XRegisterTag,
                2,
                XRegisterTag,
                1
            );
            owner.EmitMembershipSelect(2, invalid, flags.Keys.Select(key => ((Term)key, labels[key])));
            foreach (var (key, flag) in flags.Reverse())
            {
                Mark(labels[key]);
                int reject = Label();
                owner.EmitTuplePart(0, flag.Field, 2);
                owner.EmitAtomTest(
                    2,
                    flag.Empty.Name,
                    reject,
                    AtomTypeBits
                );
                EmitOwnedRecordHeap(width + 1, 2);
                EmitFoldRecordSet(
                    width,
                    0,
                    0,
                    flag.Field,
                    () => owner.LiteralOperand(flag.Full)
                );
                if (key.Equals(flags.Keys.First()))
                {
                    Mark(join);
                    EmitPreparedTail(recurse, location);
                }
                else
                {
                    JumpTo(join);
                }

                Mark(reject);
                owner.EmitConstant(flag.Error, 0);
                EmitPreparedTail(flag.Exit with
                {
                    Module = ErlangModuleNames.Module
                }, location);
            }

            Mark(empty);
            owner.EmitNilTest(XRegisterTag, 1, failure);
            owner.instructions.WriteByte(Return);
            EmitBinaryCaseFailure(choice, invalid, 2);

            return true;
        }
    }
}
