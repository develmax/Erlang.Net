using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool IsDiscardedReductionCall(Expr.Call call)
        {
            return HasOrdinaryClosedTryTarget(call)
                && localFunctions.TryGetValue((call.Function, call.Arguments.Count), out var target)
                && target.Clauses.Count > 0
                && target.Clauses.All(row => owner.IsKnownNonreturningLocalResult(row.Body));
        }

        // Only a proven non-returning arm can drop the continuation and
        // all its roots. A literal case arm must not become a catch-all.
        private Action<int>? PlanCheckedStackAction(StackReduction plan, bool values)
        {
            if (plan.Result is not (Expr.Case or Expr.Sequence) || plan.Key is not null || plan.Pop is null || plan.Values.Length < 2
                || parentFunction is not { } function
                || function.Clauses.FirstOrDefault(row => row.Body is Expr.Sequence
                {
                    Items: [.., Expr.Match { Value: Expr.Sequence { Items: [var read, _] } }, _]
                } && ReferenceEquals(read, plan.Read)) is not { } arm
                || arm.Body is not Expr.Sequence { Items: [.., Expr.Match { Pattern: Erlang.Pattern.Variable output }, _] })
            {
                return null;
            }

            var scope = arm.Patterns.SelectMany(Semantics.Variables).ToHashSet(StringComparer.Ordinal);
            scope.UnionWith(Semantics.Variables(plan.Pop.Pattern));
            scope.UnionWith(Semantics.Variables(plan.Read.Pattern));
            scope.Add(output.Name);
            Expr accepted;
            Expr.Call rejected;
            string input;
            Atom? alternative = null;
            var fields = new List<string>();
            var keys = new SortedDictionary<System.Numerics.BigInteger, Integer>();
            Expr.Call? measure = null;
            if (plan.Result is Expr.Case
                {
                    Value: Expr.Variable source, Clauses: [
                    { Guard: null, Patterns: [Erlang.Pattern.List { Items.Count: > 0, Tail: null } pattern], Body: var ok },
                    { Guard: null, Patterns: [Erlang.Pattern.Literal { Value: Atom key }], Body: Expr.Call other }]
                })
            {
                foreach (var item in pattern.Items)
                {
                    if (item is not Erlang.Pattern.Variable field || IsWildcard(field) || !scope.Add(field.Name))
                    {
                        return null;
                    }

                    fields.Add(field.Name);
                }

                accepted = ok;
                rejected = other;
                input = source.Name;
                alternative = key;
            }
            else if (plan.Result is Expr.Sequence
            {
                Items: [
                        Expr.Match
                {
                    Pattern: Erlang.Pattern.Variable length,
                    Value: Expr.Call { Function: AutoImportNames.Length, Arguments: [Expr.Variable sequence] } size
                },
                        Expr.If
                {
                    Clauses: [
                    { Guard: Expr.GuardAlternatives { Items.Count: >= 2 } guards, Body: var result },
                    { Guard: Expr.Literal { Value: Atom { Name: ErlangBooleanAtoms.True } }, Body: Expr.Call error }]
                }]
            }
                && !IsWildcard(length) && scope.Add(length.Name) && owner.ResolvesErlangBif(size))
            {
                foreach (var guard in guards.Items)
                {
                    if (guard is not Expr.Binary
                        {
                            Operator: ErlangOperators.ExactEqual or ErlangOperators.NumericEqual,
                            Left: Expr.Variable value, Right: Expr.Literal { Value: Integer count }
                        } || value.Name != length.Name || count.Value < 0 || count.Value > ListLengthTypeMaximum
                        || !keys.TryAdd(count.Value, count))
                    {
                        return null;
                    }
                }

                accepted = result;
                rejected = error;
                measure = size;
                input = sequence.Name;
            }
            else
            {
                return null;
            }

            if (rejected.Arguments is not [Expr.Call { Arguments: [Expr.Variable context] } report, var detail]
                || !HasOrdinaryClosedTryTarget(report) || !IsDiscardedReductionCall(rejected)
                || !TryFoldSourceConstant(detail, out var reason)
                || ExpandStackRecords(accepted) is not Expr.Tuple tuple)
            {
                return null;
            }

            var needed = new HashSet<string>(StringComparer.Ordinal) { context.Name, input };
            foreach (var item in tuple.Items)
            {
                if (item is Expr.Variable name)
                {
                    if (!fields.Contains(name.Name))
                    {
                        needed.Add(name.Name);
                    }
                }
                else if (!TryFoldSourceConstant(item, out _))
                {
                    return null;
                }
            }

            var names = plan.Values.Select(v => v.Name).ToArray();
            if (needed.Except(names).Any() || fields.Any(name => !tuple.Items.OfType<Expr.Variable>().Any(v => v.Name == name)))
            {
                return null;
            }

            // Keep the old list through its final failure edge. A case
            // selector also survives pattern failure for case_end.
            int width = plan.Target.Arguments.Count;
            var sources = new Dictionary<string, int>(StringComparer.Ordinal);
            var reads = new List<(int Source, int Head, int Next)>();
            int next = width;
            int cursor = 3;
            for (int i = 0; i < names.Length; i++)
            {
                bool last = i + 1 == names.Length;
                bool used = needed.Contains(names[i]);
                int head = !used ? -1 : i == 0 ? 2 : last ? 3 : next++;
                if (used)
                {
                    sources.Add(names[i], head);
                }

                int rest = i == 0 ? used ? next++ : 2 : last && !used && cursor == width ? 3 : cursor;
                reads.Add((cursor, head, rest));
                cursor = rest;
            }

            int selector = sources[input];
            int failureInput = sources[context.Name];
            int destination = cursor == 2 ? 3 : 2;
            int spare = width;
            while (sources.Values.Contains(spare) || spare == cursor)
            {
                spare++;
            }

            var parts = new List<(int Head, int Tail)>();
            if (alternative is not null)
            {
                if (selector == destination || cursor == destination || next + fields.Count >= FirstReservedXRegister
                    || !sources.TryGetValue(context.Name, out int expired) || expired != destination
                    || tuple.Items.OfType<Expr.Variable>().Any(v => v.Name == context.Name))
                {
                    return null;
                }

                for (int i = 0; i < fields.Count; i++)
                {
                    int head = i == 0 ? destination : next++;
                    sources.Add(fields[i], head);
                    parts.Add((head, i == 0 ? next++ : parts[0].Tail));
                }
            }

            if (next >= FirstReservedXRegister || spare >= FirstReservedXRegister)
            {
                return null;
            }

            return failure =>
            {
                foreach (var read in reads)
                {
                    if (read.Source != 3 || !values)
                    {
                        owner.EmitNonemptyList(read.Source, failure);
                    }

                    if (read.Head < 0)
                    {
                        owner.Op(GetTail, XRegisterTag, read.Source);
                        owner.Operand(XRegisterTag, read.Next);
                    }
                    else
                    {
                        owner.EmitListParts(
                            read.Source,
                            XRegisterTag,
                            read.Head,
                            XRegisterTag,
                            read.Next
                        );
                    }
                }

                int branch = Label();
                int miss = Label();
                if (measure is not null)
                {
                    owner.EmitCallLine(measure, location);
                    EmitReductionLength(
                        0,
                        next,
                        selector,
                        spare
                    );
                    owner.EmitMembershipSelect(
                        spare,
                        miss,
                        keys.Values.Select(item => ((Term)item, branch)),
                        IntegerTypeBits,
                        (0, ListLengthTypeMaximum)
                    );
                    Mark(branch);
                }
                else
                {
                    int from = selector;
                    foreach (var part in parts)
                    {
                        owner.EmitNonemptyList(from, from == selector ? branch : miss);
                        owner.EmitListParts(
                            from,
                            XRegisterTag,
                            part.Head,
                            XRegisterTag,
                            part.Tail
                        );
                        from = part.Tail;
                    }

                    owner.EmitNilTest(XRegisterTag, from, miss);
                }

                EmitOwnedRecordHeap(tuple.Items.Count + 1 + ConsHeapWords, next);
                owner.EmitTupleHeader(XRegisterTag, tuple.Items.Count, destination);
                foreach (var item in tuple.Items)
                {
                    if (item is Expr.Variable member)
                    {
                        owner.Operand(XRegisterTag, sources[member.Name]);
                    }
                    else
                    {
                        TryFoldSourceConstant(item, out var constant);
                        owner.LiteralOperand(constant);
                    }
                }

                owner.Op(PutList, XRegisterTag, destination);
                owner.Operand(XRegisterTag, cursor);
                owner.Operand(XRegisterTag, 3);
                var head = (Expr.Call)plan.Target.Arguments[0];
                owner.EmitCallLine(head, location);
                owner.MoveRegister(
                    XRegisterTag,
                    0,
                    XRegisterTag,
                    2
                );
                EmitStackHead(
                    head,
                    0,
                    false,
                    false
                );
                EmitPreparedTail(plan.Target, location);
                Mark(alternative is null ? miss : branch);
                if (alternative is not null)
                {
                    owner.EmitAtomTest(selector, alternative.Name, miss);
                }

                EmitFrameAllocation(failureInput + 1, 0);
                owner.MoveToX0(XRegisterTag, failureInput);
                var at = EmitBranchCall(report, location);
                owner.EmitConstant(reason, 1);
                EmitProtectedProjectionTail(rejected, 0, at);
                if (plan.Result is Expr.Case decision)
                {
                    EmitBinaryCaseFailure(decision, miss, selector);
                }
            };
        }

        private void EmitReductionLength(
            int failure,
            int live,
            int input,
            int output
        )
        {
            owner.Op(GcBifOne, LabelTag, failure);
            owner.Operand(BeamWire.UnsignedTag, live);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, AutoImportNames.Length, 1));
            owner.Operand(XRegisterTag, input);
            owner.Operand(XRegisterTag, output);
        }
    }
}
