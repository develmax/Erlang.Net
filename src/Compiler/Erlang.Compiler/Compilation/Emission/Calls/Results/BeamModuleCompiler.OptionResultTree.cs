using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // A failure while matching the option path still needs the original
        // list. X1, X3 and X4 can hold the current pair, tail and selector.
        private sealed class OptionDecision(Atom? tag = null, Term? required = null)
        {
            public Atom? Tag { get; } = tag;
            public Term? Required { get; } = required;
            public SortedDictionary<Atom, OptionDecision> Children { get; } = new(AtomDispatchOrder);
            public OptionResultRow? Leaf { get; set; }
            public int Entry { get; set; }
        }

        private sealed record ResultVariant(Integer Key, Term Argument, Expr.Call Target)
        {
            public int Entry { get; set; }
        }

        private sealed class OptionResultRow(Expr.Case choice, Expr.Call producer)
        {
            public Expr.Case Choice { get; } = choice;
            public Expr.Call Producer { get; } = producer;
            public List<ResultVariant> Variants { get; } = [];
            public Atom Accepted { get; set; } = null!;
            public (Atom Outer, Atom Inner) Rejected { get; set; }
            public (Atom Tag, Expr.Call Call)? Additional { get; set; }
            public (Atom Tag, Expr.Call Call) Short { get; set; }
            public int Empty { get; set; }
            public int Wide { get; set; }
            public int Narrow { get; set; }
            public int Selection { get; set; }
            public int Unknown { get; set; }
            public int Alternate { get; set; }
            public int Resume { get; set; }
            public int Invalid { get; set; }
            public OptionResultRow WideOwner { get; set; } = null!;
            public OptionResultRow NarrowOwner { get; set; } = null!;

            public bool SameWide(OptionResultRow other) =>
                Accepted.Name == other.Accepted.Name && Additional?.Tag.Name == other.Additional?.Tag.Name
                && Additional?.Call.Function == other.Additional?.Call.Function
                && Rejected.Outer.Name == other.Rejected.Outer.Name && Rejected.Inner.Name == other.Rejected.Inner.Name
                && Variants.Count == other.Variants.Count && Variants.Zip(other.Variants).All(pair =>
                    pair.First.Key.Value == pair.Second.Key.Value
                    && pair.First.Target.Function == pair.Second.Target.Function
                    && TermOrder.Compare(pair.First.Argument, pair.Second.Argument, exact: true) == 0);
        }

        private bool TryEmitOptionResultTree(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || function.Clauses.Count < 4 || function.Arity != 3
                || function.Clauses[^2] is not
                {
                    Patterns: [Erlang.Pattern.Variable original, _, Erlang.Pattern.Variable input],
                    Guard: { } test
                } otherwise
                || !HasUnconditionalParameters(otherwise with { Guard = null })
                || !IsDirectStateBif(test, AutoImportNames.IsBinary, input.Name)
                || ReadNestedTagResult(otherwise.Body, original) is not { } rejected
                || function.Clauses[^1] is not { Guard: null } invalid
                || !HasUnconditionalParameters(invalid) || !TryFoldSourceConstant(invalid.Body, out var bad))
            {
                return false;
            }

            var root = new OptionDecision();
            foreach (var clause in function.Clauses.SkipLast(2))
            {
                if (!ReadOptionResultRow(root, clause))
                {
                    return false;
                }
            }

            var rows = new List<OptionResultRow>();

            bool Collect(OptionDecision node)
            {
                foreach (var branch in node.Children.Values.Reverse())
                {
                    if (!Collect(branch))
                    {
                        return false;
                    }
                }

                if (node.Leaf is { } leaf)
                {
                    rows.Add(leaf);
                }

                return node.Children.Count > 0 || node.Leaf is not null;
            }

            if (!Collect(root) || root.Children.Count < 2 || root.Leaf is null)
            {
                return false;
            }

            // Equivalent local tails have no source-line instruction. Keep
            // separate case_end blocks because the exception locations differ.
            foreach (var row in rows)
            {
                row.WideOwner = rows.Last(row.SameWide);
                row.NarrowOwner = rows.Last(other => other.Short.Call.Function == row.Short.Call.Function);
            }

            void Reserve(OptionDecision node)
            {
                foreach (var branch in node.Children.Values.Reverse())
                {
                    if (node.Children.Count > 1)
                    {
                        branch.Entry = Label();
                    }

                    Reserve(branch);
                }

                if (node.Leaf is not { } leaf)
                {
                    return;
                }

                if (node.Children.Count > 0)
                {
                    leaf.Empty = Label();
                }

                leaf.Wide = Label();
                if (leaf.WideOwner == leaf)
                {
                    leaf.Selection = Label();
                    foreach (var variant in leaf.Variants)
                    {
                        variant.Entry = Label();
                    }

                    leaf.Unknown = Label();
                    if (leaf.Additional is not null)
                    {
                        leaf.Alternate = Label();
                    }
                }

                leaf.Narrow = Label();
                if (leaf.NarrowOwner == leaf)
                {
                    leaf.Resume = Label();
                }
            }

            Reserve(root);
            int fallback = Label();
            int nonBinary = Label();
            foreach (var row in rows)
            {
                row.Invalid = Label();
            }

            EmitOptionSwitch(
                root,
                0,
                false,
                fallback,
                nonBinary
            );
            Mark(fallback);
            owner.Op(IsBinary, LabelTag, nonBinary);
            owner.Operand(XRegisterTag, 2);
            EmitNestedTagResult(rejected, 0);
            Mark(nonBinary);
            owner.EmitLiteralReturn(bad);
            foreach (var row in rows)
            {
                EmitBooleanCaseFailure(row.Invalid, CaseSourceLocation(row.Choice));
            }

            return true;
        }

        private bool ReadOptionResultRow(OptionDecision node, Clause clause)
        {
            if (clause is not
                {
                    Patterns: [var path, var ignored, Erlang.Pattern.Variable input],
                    Guard: { } guard, Body: Expr.Case { Value: Expr.Call producer } choice
                }
                || !IsDirectStateBif(guard, AutoImportNames.IsBinary, input.Name)
                || !TryResolveOrdinaryCallTarget(producer, out var target))
            {
                return false;
            }

            var scope = new HashSet<string>(StringComparer.Ordinal);
            if (!BindOnce(scope, input) || !Free(ignored, scope))
            {
                return false;
            }

            Erlang.Pattern.Variable? argument = null;
            if (!IsEmptyListPattern(path))
            {
                if (path is not Erlang.Pattern.List { Tail: null } options)
                {
                    return false;
                }

                foreach (var item in options.Items)
                {
                    if (argument is not null || item is not Erlang.Pattern.Tuple
                        {
                            Items: [Erlang.Pattern.Literal { Value: Atom tag }, var payload]
                        })
                    {
                        return false;
                    }

                    Term? key = null;
                    if (payload is Erlang.Pattern.Variable name && BindOnce(scope, name))
                    {
                        argument = name;
                    }
                    else if (payload is Erlang.Pattern.Literal literal)
                    {
                        key = literal.Value;
                    }
                    else
                    {
                        return false;
                    }

                    if (!node.Children.TryGetValue(tag, out var child))
                    {
                        child = new(tag, key);
                        node.Children.Add(tag, child);
                    }
                    else if (child.Required is null ? key is not null
                        : key is null || TermOrder.Compare(child.Required, key, exact: true) != 0)
                    {
                        return false;
                    }

                    node = child;
                }
            }

            if (node.Leaf is not null || !(argument is null
                ? MatchesVariables(producer.Arguments, input) : MatchesVariables(producer.Arguments, input, argument)))
            {
                return false;
            }

            var plan = new OptionResultRow(choice, producer with { Module = target });
            bool fallback = false;
            bool narrow = false;
            var keys = new HashSet<System.Numerics.BigInteger>();
            foreach (var arm in choice.Clauses)
            {
                var names = new HashSet<string>(scope, StringComparer.Ordinal);
                if (arm is not
                    {
                        Guard: null, Patterns: [Erlang.Pattern.Tuple
                        {
                            Items: [Erlang.Pattern.Literal { Value: Atom kind },
                    var one, var two, ..]
                        } tuple]
                    } || !Free(one, names) || !Free(two, names) && two is not Erlang.Pattern.Literal)
                {
                    return false;
                }

                if (tuple.Items.Count == 3)
                {
                    if (narrow || one is not Erlang.Pattern.Variable x || two is not Erlang.Pattern.Variable y
                        || arm.Body is not Expr.Call shortCall || !HasOrdinaryClosedTryTarget(shortCall)
                        || !MatchesVariables(
                            shortCall.Arguments,
                            x,
                            y,
                            input
                        ))
                    {
                        return false;
                    }

                    narrow = true;
                    plan.Short = (kind, shortCall);
                    continue;
                }

                if (tuple.Items.Count != 4 || !Free(tuple.Items[3], names))
                {
                    return false;
                }

                if (two is Erlang.Pattern.Literal { Value: Integer key })
                {
                    if (fallback || !keys.Add(key.Value) || one is not Erlang.Pattern.Variable payload
                        || arm.Body is not Expr.Call { Arguments: [Expr.Literal parameter, Expr.Variable data, Expr.Variable source] } call
                        || data.Name != payload.Name || source.Name != input.Name || !HasOrdinaryClosedTryTarget(call)
                        || plan.Variants.Count > 0 && plan.Accepted.Name != kind.Name)
                    {
                        return false;
                    }

                    plan.Accepted = kind;
                    plan.Variants.Add(new(key, parameter.Value, call));
                }
                else if (two is Erlang.Pattern.Variable variable && ReadNestedTagResult(arm.Body, variable) is { } pair)
                {
                    if (fallback || plan.Variants.Count == 0 || plan.Accepted.Name != kind.Name)
                    {
                        return false;
                    }

                    plan.Rejected = pair;
                    fallback = true;
                }
                else if (plan.Additional is null && one is Erlang.Pattern.Variable first && two is Erlang.Pattern.Variable second
                    && tuple.Items[3] is Erlang.Pattern.Variable third && arm.Body is Expr.Call extra
                    && MatchesVariables(
                        extra.Arguments,
                        first,
                        third,
                        second,
                        input
                    ) && HasOrdinaryClosedTryTarget(extra))
                {
                    plan.Additional = (kind, extra);
                }
                else
                {
                    return false;
                }
            }

            if (!narrow || !fallback || plan.Variants.Count < 2 || plan.Additional?.Tag.Name == plan.Accepted.Name)
            {
                return false;
            }

            plan.Variants.Sort((left, right) => right.Key.Value.CompareTo(left.Key.Value));
            node.Leaf = plan;

            return true;

            static bool Free(Pattern pattern, HashSet<string> bound) =>
                IsEffectWildcard(pattern) || pattern is Erlang.Pattern.Variable variable && BindOnce(bound, variable);
        }

        private void EmitOptionSwitch(
            OptionDecision node,
            int source,
            bool project,
            int fallback,
            int invalid
        )
        {
            if (node.Children.Count > 0)
            {
                owner.EmitNonemptyList(source, node.Leaf?.Empty ?? fallback);
                owner.EmitListParts(
                    source,
                    XRegisterTag,
                    1,
                    XRegisterTag,
                    3
                );
                if (node.Children.Count == 1)
                {
                    var branch = node.Children.Values.Single();
                    owner.EmitRecordTest(
                        fallback,
                        XRegisterTag,
                        1,
                        branch.Tag!,
                        2
                    );
                    if (branch.Required is not null)
                    {
                        owner.EmitTuplePart(1, 1, 1);
                        Match(branch.Required);
                    }

                    EmitOptionSwitch(
                        branch,
                        3,
                        branch.Required is null,
                        fallback,
                        invalid
                    );
                }
                else
                {
                    owner.EmitTupleCheck(1, 2, fallback);
                    owner.EmitTuplePart(1, 0, 4);
                    owner.EmitTuplePart(1, 1, 1);
                    EmitAtomMatrixSelection(4, fallback, node.Children.Select(pair => (pair.Key, pair.Value.Entry)));
                    foreach (var branch in node.Children.Values.Reverse())
                    {
                        Mark(branch.Entry);
                        if (branch.Required is not null)
                        {
                            Match(branch.Required);
                        }

                        EmitOptionSwitch(
                            branch,
                            3,
                            false,
                            fallback,
                            invalid
                        );
                    }
                }
            }

            if (node.Leaf is { } leaf)
            {
                if (leaf.Empty != 0)
                {
                    Mark(leaf.Empty);
                }

                owner.EmitNilTest(XRegisterTag, source, fallback);
                owner.Op(IsBinary, LabelTag, invalid);
                owner.Operand(XRegisterTag, 2);
                EmitFrameAllocation(3, 1);
                SaveOutgoingX(2, 0);
                if (project)
                {
                    owner.EmitTuplePart(1, 1, 1);
                }

                owner.MoveToX0(XRegisterTag, 2);
                var at = EmitBranchCall(leaf.Producer, location);
                EmitOptionResult(leaf, at);
            }

            void Match(Term value)
            {
                owner.Op(ExactEqualTest, LabelTag, fallback);
                owner.Operand(XRegisterTag, 1);
                owner.LiteralOperand(value);
            }
        }

        private void EmitOptionResult(OptionResultRow row, BeamSourceLocation at)
        {
            owner.EmitTupleArityDispatch(row.Invalid, [(3, row.Narrow), (4, row.Wide)]);
            Mark(row.Wide);
            owner.EmitTuplePart(0, 0, 1);
            if (row.Additional is { } alternate)
            {
                // These fields are common to both tags, so extract them once
                // before the tag selector. Keep X0 until the final failure.
                owner.EmitTuplePart(0, 1, 2);
                owner.EmitTuplePart(0, 2, 3);
                var labels = new[] { (row.Accepted, row.WideOwner.Selection), (alternate.Tag, row.WideOwner.Alternate) };
                EmitAtomMatrixSelection(1, row.Invalid, labels.OrderBy(pair => pair.Item1, AtomDispatchOrder));
            }
            else
            {
                owner.EmitAtomTest(1, row.Accepted.Name, row.Invalid);
                if (row.WideOwner != row)
                {
                    JumpTo(row.WideOwner.Selection);
                }
            }

            if (row.WideOwner == row)
            {
                Mark(row.Selection);
                if (row.Additional is null)
                {
                    owner.EmitTuplePart(0, 1, 1);
                    owner.EmitTuplePart(0, 2, 0);
                }

                int selector = row.Additional is null ? 0 : 3;
                owner.EmitMembershipSelect(selector, row.Unknown, row.Variants.AsEnumerable().Reverse()
                    .Select(item => ((Term)item.Key, item.Entry)));
                foreach (var variant in row.Variants)
                {
                    Mark(variant.Entry);
                    if (row.Additional is not null)
                    {
                        owner.MoveRegister(
                            XRegisterTag,
                            2,
                            XRegisterTag,
                            1
                        );
                    }

                    ReloadOutgoingY(0, 2);
                    owner.EmitConstant(variant.Argument, 0);
                    EmitPreparedFrameTail(new EntryCall(
                        variant.Target,
                        null,
                        [],
                        []
                    ), at, 1);
                }

                Mark(row.Unknown);
                EmitNestedTagResult(row.Rejected, selector, 1);
                if (row.Additional is { } extra)
                {
                    Mark(row.Alternate);
                    owner.EmitTuplePart(0, 3, 1);
                    owner.MoveToX0(XRegisterTag, 2);
                    owner.MoveRegister(
                        XRegisterTag,
                        3,
                        XRegisterTag,
                        2
                    );
                    ReloadOutgoingY(0, 3);
                    EmitPreparedFrameTail(new EntryCall(
                        extra.Call,
                        null,
                        [],
                        []
                    ), at, 1);
                }
            }

            Mark(row.Narrow);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitAtomTest(1, row.Short.Tag.Name, row.Invalid);
            if (row.NarrowOwner != row)
            {
                JumpTo(row.NarrowOwner.Resume);
            }
            else
            {
                Mark(row.Resume);
                owner.EmitTuplePart(0, 1, 1);
                owner.EmitTuplePart(0, 2, 0);
                ReloadOutgoingY(0, 2);
                owner.Op(Swap, XRegisterTag, 0);
                owner.Operand(XRegisterTag, 1);
                EmitPreparedFrameTail(new EntryCall(
                    row.Short.Call,
                    null,
                    [],
                    []
                ), at, 1);
            }
        }
    }
}
