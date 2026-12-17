using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record NestedTailCheck(
            Atom? Tag,
            int Width,
            int Field,
            NestedTailCheck? Child,
            Term? Literal
        );

        private sealed record NestedTailRow(
            Clause Source,
            Atom Key,
            Erlang.Pattern.Variable[] Inputs,
            HashSet<string> Names,
            NestedTailCheck?[] Checks,
            ProjectedTailContext? Projections = null,
            bool Deferred = false
        );

        // Match a chain of tests without destroying its root. Descendants can share
        // one register only when no sibling or result needs the previous projection.
        private static NestedTailCheck? ReadNestedTailCheck(Pattern pattern, HashSet<string> names, bool root)
        {
            if (!root && ReadClosedTuplePatternLiteral(pattern) is { } literal)
            {
                return new(
                    null,
                    0,
                    0,
                    null,
                    literal
                );
            }

            if (!root && pattern is BitPattern bits && bits.Segments.All(segment =>
                    segment.Specification is { Signed: false, Endian: BitByteOrders.Big, IsStringLiteral: false })
                && ReadBinaryLiteral(pattern) is { } bytes)
            {
                return new(
                    null,
                    0,
                    0,
                    null,
                    new BitString(bytes)
                );
            }

            if (pattern is not Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom tag }, ..] } tuple)
            {
                return null;
            }

            int field = 0;
            NestedTailCheck? child = null;
            for (int i = 1; i < tuple.Items.Count; ++i)
            {
                if (tuple.Items[i] is Erlang.Pattern.Variable binding)
                {
                    if (!IsWildcard(binding) && !names.Add(binding.Name))
                    {
                        return null;
                    }
                }
                else if (child is not null || ReadNestedTailCheck(tuple.Items[i], names, false) is not { } next)
                {
                    return null;
                }
                else
                {
                    child = next;
                    field = i;
                }
            }

            return new(
                tag,
                tuple.Items.Count,
                field,
                child,
                null
            );
        }

        private static NestedTailRow? ReadNestedTailRow(Clause clause)
        {
            var inputs = new Erlang.Pattern.Variable[clause.Patterns.Count];
            var checks = new NestedTailCheck?[inputs.Length];
            var names = new HashSet<string>(StringComparer.Ordinal);
            Atom? key = null;
            for (int i = 0; i < inputs.Length; i++)
            {
                var shape = clause.Patterns[i];
                if (shape is AliasPattern alias)
                {
                    if (!TryReadPatternAlias(alias, out var name, out shape) || !BindOnce(names, name))
                    {
                        return null;
                    }

                    inputs[i] = name;
                }
                else if (i > 0 && shape is Erlang.Pattern.Variable plain)
                {
                    if (!IsWildcard(plain) && !names.Add(plain.Name))
                    {
                        return null;
                    }

                    inputs[i] = plain;
                    continue;
                }
                else
                {
                    inputs[i] = new Erlang.Pattern.Variable(VariableScopeNames.Wildcard);
                }

                if (i == 0 && shape is Erlang.Pattern.Literal { Value: Atom atom })
                {
                    key = atom;
                }
                else if (i == 0 || ReadNestedTailCheck(shape, names, true) is not { } probe)
                {
                    return null;
                }
                else
                {
                    checks[i] = probe;
                }
            }

            return key is null ? null : new(
                clause,
                key,
                inputs,
                names,
                checks
            );
        }

        private Action? ReadNestedTailTransfer(
            Expr body,
            Erlang.Pattern.Variable[] inputs,
            HashSet<string> names,
            Atom? key
        )
        {
            if (body is Expr.Sequence { Items: [_, .., Expr.Call target] } sequence
                && ReadConstantBindings(sequence, names) is { } constants)
            {
                body = target with
                {
                    Arguments = target.Arguments.Select(arg =>
                        AttributeLiteral.TryNormalizeConstant(arg, out var literal, constants)
                            ? (Expr)new Expr.Literal(literal) : arg).ToArray()
                };
            }

            if (body is not Expr.Call call)
            {
                return null;
            }

            if (call.Arguments.Any(arg => arg is Expr.Match))
            {
                call = call with
                {
                    Arguments = call.Arguments.Select(arg => arg is Expr.Match && ReadCheckedEventConstant(arg) is { } proven
                        ? (Expr)new Expr.Literal(proven) : arg).ToArray()
                };
            }

            if (ReadEntryCall(call, inputs.Select(input => input.Name).ToArray(), allowControlTransfer: true) is not
                { ConstructedArgument: null, FunctionArgument: null, SavedInputs: null, RegisterConstructions: null } plan
                || plan.Module is { } module && IsTrappingTailBif(module, call.Function, call.Arguments.Count))
            {
                return null;
            }

            if (key is not null)
            {
                plan.Constants.RemoveAll(pair => pair.Destination == 0 && pair.Value.Equals(key));
            }

            return () =>
            {
                EmitEntryCallArguments(plan);
                EmitPreparedTail(plan.Call with
                {
                    Module = plan.Module
                }, owner.lastEmittedLine);
            };
        }

        private void EmitNestedTailCheck(
            NestedTailCheck check,
            int source,
            int scratch,
            int failure
        )
        {
            if (check.Literal is { } exact)
            {
                owner.Op(ExactEqualTest, LabelTag, failure);
                owner.Operand(XRegisterTag, source);
                owner.LiteralOperand(exact);

                return;
            }

            EmitDetailRecordTest(
                source,
                check.Width,
                check.Tag!,
                failure
            );
            if (check.Child is { } child)
            {
                owner.EmitTuplePart(source, check.Field, scratch);
                EmitNestedTailCheck(
                    child,
                    scratch,
                    scratch,
                    failure
                );
            }
        }

        private bool TryEmitNestedTailColumns(FunctionDefinition function)
        {
            if (!CanEmitClosedTryTuple(function) || owner.receiveScratchRegisters is not null || function.IsInlineFailure
                || function.Arity < 2 || function.Arity + 1 >= FirstReservedXRegister
                || function.Clauses is not [_, _, .., { Guard: null, Body: Expr.Call } last]
                || !HasUnconditionalParameters(last)
                || ReadNestedTailTransfer(
                    last.Body,
                    last.Patterns.Cast<Erlang.Pattern.Variable>().ToArray(),
                    [],
                    null
                ) is not { } fallback)
            {
                return false;
            }

            var groups = new SortedDictionary<Atom, List<NestedTailRow>>(AtomDispatchOrder);
            foreach (var clause in function.Clauses.SkipLast(1))
            {
                if (clause.Guard is not null || (ReadNestedTailRow(clause) ?? ReadProjectedTailRow(clause) ?? ReadDeferredColumn(clause)) is not { } row)
                {
                    return false;
                }

                if (!groups.TryGetValue(row.Key, out var group))
                {
                    groups.Add(row.Key, group = []);
                }

                group.Add(row);
            }

            if (groups.Count < 2 || !groups.Values.SelectMany(group => group)
                .Any(row => row.Checks.Any(check => check?.Child is not null)))
            {
                return false;
            }

            int scratch = function.Arity;
            var flow = new CursorFlow();
            var propagate = new CursorBlock(() =>
            {
                owner.Op(Raise, XRegisterTag, 2);
                owner.Operand(XRegisterTag, 1);
            })
            {
                Incoming = true
            };
            var miss = new CursorBlock(fallback) { Incoming = true };
            var roots = groups.Reverse().Select(pair =>
                (pair.Key, Rows: pair.Value, Start: new CursorBlock { Incoming = true })).ToArray();
            flow.Place(new CursorBlock(() => EmitAtomMatrixSelection(
                0, miss.Label, roots.Reverse().Select(group => (group.Key, group.Start.Label)))));
            foreach (var (_, group, start) in roots)
            {
                flow.Place(start);
                if (group.Count == 1)
                {
                    if (!PlanLeaf(
                        start,
                        group[0],
                        false,
                        false
                    ))
                    {
                        return false;
                    }

                    continue;
                }

                if (group.Any(row => row.Checks[1] is null))
                {
                    return false;
                }

                var widths = group.GroupBy(row => row.Checks[1]!.Width).OrderByDescending(set => set.Key)
                    .Select(set => (Width: set.Key, Rows: set.ToArray(), Entry: new CursorBlock { Incoming = true })).ToArray();
                if (widths.Length > 1)
                {
                    start.Emit = () => owner.EmitTupleArityDispatch(miss.Label,
                        widths.Reverse().Select(set => (set.Width, set.Entry.Label)).ToArray(), register: 1);
                }

                foreach (var (width, variants, entry) in widths)
                {
                    var current = start;
                    if (widths.Length > 1)
                    {
                        current = entry;
                        flow.Place(current);
                    }

                    if (widths.Length > 1 && variants.Any(row => row.Deferred)
                        && variants.All(row => row.Checks[1]!.Tag!.Equals(variants[0].Checks[1]!.Tag)))
                    {
                        if (!PlanDeferredColumn(
                            flow,
                            current,
                            variants.Select(row => row.Source).ToArray(),
                            miss
                        ))
                        {
                            return false;
                        }

                        continue;
                    }

                    var branches = variants.OrderByDescending(row => row.Checks[1]!.Tag!, AtomDispatchOrder)
                        .Select(row => (Key: row.Checks[1]!.Tag!, Row: row, Entry: new CursorBlock { Incoming = true })).ToArray();
                    if (branches.Select(branch => branch.Key).Distinct().Count() != branches.Length)
                    {
                        return false;
                    }

                    if (branches is [var only])
                    {
                        var leaf = new CursorBlock();
                        current.Emit = () =>
                        {
                            owner.EmitTuplePart(1, 0, scratch);
                            owner.EmitAtomTest(scratch, only.Key.Name, miss.Label);
                        };
                        flow.Place(leaf);
                        if (!PlanLeaf(
                            leaf,
                            only.Row,
                            true,
                            false
                        ))
                        {
                            return false;
                        }

                        continue;
                    }

                    var uses = variants.Select(row => row.Checks[1]!.Field).Where(field => field > 0).ToArray();
                    int common = uses.Length > 1 && uses.Distinct().Count() == 1 ? uses[0] : 0;
                    current.Emit = () =>
                    {
                        if (widths.Length == 1)
                        {
                            EmitTupleArityGuard(1, width, miss.Label);
                        }

                        owner.EmitTuplePart(1, 0, scratch);
                        if (common > 0)
                        {
                            owner.EmitTuplePart(1, common, scratch + 1);
                        }

                        EmitAtomMatrixSelection(scratch, miss.Label,
                            branches.Reverse().Select(branch => (branch.Key, branch.Entry.Label)));
                    };
                    foreach (var branch in branches)
                    {
                        flow.Place(branch.Entry);
                        if (!PlanLeaf(
                            branch.Entry,
                            branch.Row,
                            true,
                            common != 0
                        ))
                        {
                            return false;
                        }
                    }
                }
            }

            flow.Place(miss);

            return flow.Write(this);

            bool PlanLeaf(
                CursorBlock entry,
                NestedTailRow row,
                bool selected,
                bool shared
            )
            {
                if (row.Deferred)
                {
                    return selected && shared && PlanNestedEnvelope(entry, row.Source, miss);
                }

                var body = row.Projections is not null ? ReadProjectedTailBranch(flow, row, miss)
                    : ReadNestedTailTransfer(
                        row.Source.Body,
                        row.Inputs,
                        row.Names,
                        row.Key
                    )
                    ?? ReadNestedTailProduct(flow, row)
                    ?? ReadNestedTailUpdate(flow, row, propagate)
                    ?? ReadNestedPreparedThrow(flow, row, propagate)
                    ?? (row.Source.Body is Expr.Tuple ? ReadSimpleEventAction(row.Source) : null);
                if (body is null)
                {
                    return false;
                }

                entry.Emit = () =>
                {
                    if (selected && row.Checks[1] is { Child: { } child } outer)
                    {
                        if (!shared)
                        {
                            owner.EmitTuplePart(1, outer.Field, scratch);
                        }

                        EmitNestedTailCheck(
                            child,
                            shared ? scratch + 1 : scratch,
                            scratch,
                            miss.Label
                        );
                    }

                    for (int i = selected ? 2 : 1; i < row.Checks.Length; i++)
                    {
                        if (row.Checks[i] is { } probe)
                        {
                            EmitNestedTailCheck(
                                probe,
                                i,
                                scratch,
                                miss.Label
                            );
                        }
                    }

                    body();
                };

                return true;
            }
        }
    }
}
