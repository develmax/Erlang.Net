using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed class NumericPrefixNode
        {
            internal SortedDictionary<Integer, NumericPrefixNode> Children { get; } =
                new(Comparer<Integer>.Create((a, b) => a.Value.CompareTo(b.Value)));
            internal Atom? Default { get; set; }
            internal int Label { get; set; }
            internal int Failure { get; set; }
        }

        private bool TryEmitNumericPrefixMatrix(FunctionDefinition function, int failure)
        {
            var signature = (function.Name, function.Arity);
            if (!CanUseEntryTypeFacts() || function.Arity < 3 || function.Clauses.Count < 3
                || owner.exportedFunctions.Contains(signature) || owner.IsDeclaredNative(signature))
            {
                return false;
            }

            // beam_core_to_ssa:match_varcon selects by column. Only prefixes
            // with an unguarded wildcard suffix may provide a local default.
            var root = new NumericPrefixNode();
            var results = new HashSet<Atom>();
            foreach (Clause clause in function.Clauses)
            {
                if (clause is not { Guard: null, Body: Expr.Literal { Value: Atom result } }
                    || !results.Add(result))
                {
                    return false;
                }

                var node = root;
                bool suffix = false;
                foreach (Pattern pattern in clause.Patterns)
                {
                    if (pattern is Pattern.Variable { Name: VariableScopeNames.Wildcard })
                    {
                        suffix = true;
                        continue;
                    }

                    if (suffix || node.Default is not null || pattern is not Pattern.Literal { Value: Integer key })
                    {
                        return false;
                    }

                    if (!node.Children.TryGetValue(key, out var next))
                    {
                        node.Children.Add(key, next = new NumericPrefixNode());
                    }

                    node = next;
                }

                if (node.Default is not null)
                {
                    return false;
                }

                node.Default = result;
            }

            if (root.Children.Count < 2 || !HasClosedNumericPrefixInputs(function))
            {
                return false;
            }

            Reserve(root, false);
            Emit(root, 0, failure);

            return true;

            void Reserve(NumericPrefixNode node, bool label)
            {
                if (label)
                {
                    node.Label = Label();
                }

                foreach (var branch in node.Children.Values.Reverse())
                {
                    Reserve(branch, node.Children.Count > 1);
                }

                if (node.Children.Count != 0 && node.Default is not null)
                {
                    node.Failure = Label();
                }
            }

            void Emit(NumericPrefixNode node, int column, int inherited)
            {
                if (node.Label != 0)
                {
                    Mark(node.Label);
                }

                int reject = node.Failure == 0 ? inherited : node.Failure;
                if (node.Children.Count == 1)
                {
                    owner.Op(ExactEqualTest, LabelTag, reject);
                    owner.EmitTypedRegister(column, NumberTypeBits);
                    owner.LiteralOperand(node.Children.First().Key);
                }
                else if (node.Children.Count > 1)
                {
                    owner.EmitMembershipSelect(
                        column,
                        reject,
                        node.Children.Select(pair => ((Term)pair.Key, pair.Value.Label)),
                        NumberTypeBits
                    );
                }

                foreach (var branch in node.Children.Values.Reverse())
                {
                    Emit(branch, column + 1, reject);
                }

                if (node.Failure != 0)
                {
                    Mark(node.Failure);
                }

                if (node.Default is { } literal)
                {
                    owner.EmitLiteralReturn(literal);
                }
            }
        }

        private bool HasClosedNumericPrefixInputs(FunctionDefinition function)
        {
            // The arithmetic producer proves a number only on success.
            // Reject an escaped fun, native entry or any unproven call site.
            var signature = (function.Name, function.Arity);
            bool observed = false;
            foreach (FunctionDefinition caller in localFunctions.Values)
            {
                foreach (Expr expression in LocalFunctionEntries.ClauseExpressions(caller.Clauses)
                    .SelectMany(LocalFunctionEntries.Walk))
                {
                    if (expression is Expr.FunctionReference reference && (reference.Name, reference.Arity) == signature)
                    {
                        return false;
                    }

                    if (expression is not Expr.Call { Module: null, DynamicRemote: false } call
                        || (call.Function, call.Arguments.Count) != signature)
                    {
                        continue;
                    }

                    if (ReadNumericListPrefix(caller) is not { } producer || !ReferenceEquals(producer.Invoke.Call, call)
                        || producer.Arithmetic.Outputs.SkipLast(1).Any(output => output.Type != NumberTypeBits))
                    {
                        return false;
                    }

                    observed = true;
                }
            }

            return observed;
        }

        private sealed record IntegerMatrixRow(Integer? Key, Atom Value);

        private bool TryEmitClosedIntegerPatternMatrix(FunctionDefinition function, int failure)
        {
            if (owner.ModuleOptimizationDisabled || !owner.SsaTypeInferenceEnabled || function.Arity != 2
                || function.Clauses.Count < 4 || owner.IsDeclaredNative((function.Name, function.Arity)))
            {
                return false;
            }

            var groups = new Dictionary<Integer, List<IntegerMatrixRow>>();
            foreach (Clause clause in function.Clauses)
            {
                if (clause is not
                    {
                        Guard: null,
                        Patterns: [Pattern.Literal { Value: Integer first }, var second],
                        Body: Expr.Literal { Value: Atom result }
                    })
                {
                    return false;
                }

                if (!groups.TryGetValue(first, out var group))
                {
                    groups.Add(first, group = []);
                }

                if (second is Pattern.Literal { Value: Integer key }
                    && group.All(row => row.Key is not null && !row.Key.Equals(key)))
                {
                    group.Add(new IntegerMatrixRow(key, result));
                }
                else if (second is Pattern.Variable && group.Count == 0)
                {
                    group.Add(new IntegerMatrixRow(null, result));
                }
                else
                {
                    return false;
                }
            }

            if (groups.Count < 3 || !groups.Values.Any(rows => rows.Count >= 3)
                || groups.Values.Any(rows => rows[0].Key is not null && rows.Count < 3))
            {
                return false;
            }

            var targets = new Dictionary<Integer, int>();
            var blocks = new List<(IntegerMatrixRow[] Rows, int Label)>();
            var outputs = new HashSet<Atom>();
            foreach (var (key, group) in groups.OrderByDescending(entry => entry.Key.Value))
            {
                var rows = group.OrderBy(row => row.Key?.Value).ToArray();
                int same = blocks.FindIndex(block => block.Rows.SequenceEqual(rows));
                if (same >= 0)
                {
                    targets.Add(key, blocks[same].Label);
                    continue;
                }

                if (rows.Any(row => !outputs.Add(row.Value)))
                {
                    return false;
                }

                // Assign labels only after the whole source matrix has been checked.
                targets.Add(key, blocks.Count);
                blocks.Add((rows, blocks.Count));
            }

            int[] labels = blocks.Select(_ => Label()).ToArray();
            owner.EmitMembershipSelect(
                0,
                failure,
                targets.OrderBy(entry => entry.Key.Value).Select(entry => ((Term)entry.Key, labels[entry.Value]))
            );
            foreach (var (rows, block) in blocks)
            {
                Mark(labels[block]);
                if (rows is [{ Key: null, Value: var result }])
                {
                    EmitResult(result);
                    continue;
                }

                // OTP emits the switch table in ascending value order and the
                // physical labels in reverse postorder.
                var branches = rows.Reverse().Select(row => (Row: row, Label: Label())).ToArray();
                owner.EmitMembershipSelect(
                    1,
                    failure,
                    branches.Reverse().Select(branch => ((Term)branch.Row.Key!, branch.Label))
                );
                foreach (var (row, label) in branches)
                {
                    Mark(label);
                    EmitResult(row.Value);
                }
            }

            return true;

            void EmitResult(Atom value)
            {
                owner.EmitConstant(value, 0);
                owner.instructions.WriteByte(Return);
            }
        }
    }
}
