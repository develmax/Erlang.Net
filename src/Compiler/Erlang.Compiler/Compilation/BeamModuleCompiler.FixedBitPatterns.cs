using System.Numerics;
using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private sealed record ByteMatrixRow(
            BitPatternSegment[] Bytes,
            string? Tail,
            Dictionary<string, int> Inputs,
            Atom? State,
            int StateWidth,
            int[] Checks,
            Expr Body,
            bool LastState
        );

        private sealed class ByteMatrixEdge
        {
            internal int Target { get; set; }
            internal ByteMatrixEdge? NonTuple { get; init; }
            internal ByteMatrixRow? Exact { get; init; }
            internal ByteMatrixEdge? Following { get; init; }
            internal ByteMatrixEdge? Shared { get; set; }
            internal bool HasBypass { get; set; }
        }

        private const int ByteMatrixContext = 3;
        private const int ByteMatrixWidth = BitSyntaxDefaults.BinaryUnit;

        private bool TryEmitOrderedByteMatrix(FunctionDefinition function)
        {
            if (recursiveClosure is not null || !CanUseEntryTypeFacts() || owner.IsDeclaredNative((function.Name, function.Arity))
                || function.Arity != ByteMatrixContext || function.Clauses.Count < 4
                || !entries.TryGetValue((function.Name, function.Arity), out int entry)
                || function.Clauses[0] is not
                {
                    Patterns: [Pattern.Variable data, Pattern.Variable accumulator, Pattern.Literal { Value: Atom initial }],
                    Guard: Expr.Binary
                    {
                        Operator: ErlangOperators.AndAlso,
                        Left: Expr.Call
                        {
                            DynamicRemote: false, Function: AutoImportNames.IsBinary,
                            Arguments: [Expr.Variable tested]
                        } test,
                        Right: Expr.Binary
                        {
                            Operator: ErlangOperators.Less,
                            Left: Expr.Call
                            {
                                Function: AutoImportNames.ByteSize, DynamicRemote: false, Arguments: [Expr.Variable measured]
                            } measure,
                            Right: Expr.Literal { Value: Integer bound }
                        }
                    },
                    Body: Expr.Tuple shortResult
                }
                || !DistinctBindings(data, accumulator) || measured.Name != data.Name || tested.Name != data.Name
                || !owner.ResolvesErlangBif(test) || !owner.ResolvesErlangBif(measure)
                || bound.Value <= 0 || bound.Value > OtpSizeUpperBound)
            {
                return false;
            }

            var empty = new Dictionary<string, int>(StringComparer.Ordinal);
            var prefixInputs = new Dictionary<string, int>(StringComparer.Ordinal) { [data.Name] = 0, [accumulator.Name] = 1 };
            if (ReadCallArgumentConstructions(
                [shortResult],
                -1,
                empty,
                inputs: prefixInputs
            ) is not { } shortPlan)
            {
                return false;
            }

            var rows = new List<ByteMatrixRow>();
            Atom? finalState = null;
            bool terminal = true;
            foreach (Clause clause in function.Clauses.Skip(1).Reverse())
            {
                if (ReadByteMatrixRow(clause) is not { } row)
                {
                    return false;
                }

                finalState ??= row.State;
                terminal &= row.State is not null && row.State.Equals(finalState);
                rows.Add(row with { LastState = terminal });
            }

            rows.Reverse();
            if (rows.All(row => row.State is not null))
            {
                return false;
            }

            // Plan the complete tree before assigning a label or emitting code.
            // A rejected alternative must leave the general emitter untouched.
            var blocks = new List<ByteMatrixEdge>();
            var commands = new List<Action>();
            var failed = new ByteMatrixEdge { Target = owner.nextLabel - 2 };
            if (!Match(
                rows.ToArray(),
                [],
                ByteMatrixContext + 1,
                failed
            )
                || blocks.Any(edge => edge.Shared is not null))
            {
                return false;
            }

            int binary = Label();
            foreach (ByteMatrixEdge block in blocks)
            {
                block.Target = Label();
            }

            owner.EmitAtomTest(2, initial.Name, binary);
            owner.Op(IsBinary, LabelTag, binary);
            owner.Operand(XRegisterTag, 0);
            owner.Op(GcBifOne, LabelTag, 0);
            owner.Operand(BeamWire.UnsignedTag, function.Arity);
            owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, measure.Function, 1));
            // is_binary on this edge proves byte alignment before byte_size.
            owner.EmitTypedRegister(0, MatchableTypeBits, unit: BitSyntaxDefaults.BinaryUnit);
            owner.Operand(XRegisterTag, ByteMatrixContext);
            owner.Op(IsGreaterOrEqual, LabelTag, binary);
            owner.LiteralOperand(Term.I((long)bound.Value - 1));
            owner.EmitTypedRegister(
                ByteMatrixContext,
                IntegerTypeBits,
                0,
                OtpSizeUpperBound
            );
            EmitCallArgumentConstructions(shortPlan, -1);
            owner.instructions.WriteByte(Return);

            Mark(binary);
            owner.Op(StartBinaryMatch, LabelTag, failed.Target);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(BeamWire.UnsignedTag, function.Arity);
            owner.Operand(XRegisterTag, ByteMatrixContext);
            foreach (var command in commands)
            {
                command();
            }

            return true;

            void Place(ByteMatrixEdge edge)
            {
                blocks.Add(edge);
                commands.Add(() => Mark(edge.Target));
            }

            void SavePosition(int register)
            {
                commands.Add(() =>
                {
                    owner.Op(GetBinaryPosition, XRegisterTag, ByteMatrixContext);
                    owner.Operand(XRegisterTag, register);
                    owner.Operand(BeamWire.UnsignedTag, register);
                });
            }

            void Restore(int register)
            {
                commands.Add(() =>
                {
                    owner.Op(SetBinaryPosition, XRegisterTag, ByteMatrixContext);
                    owner.Operand(XRegisterTag, register);
                });
            }

            // Preserve group_keeping_order for overlapping byte, exact-end and
            // open-tail patterns. Only disjoint literal groups can be sorted.
            bool Match(
                ByteMatrixRow[] candidates,
                int[] columns,
                int height,
                ByteMatrixEdge reject,
                int? restoredPosition = null
            )
            {
                if (height + 2 >= FirstReservedXRegister)
                {
                    return false;
                }

                int depth = columns.Length;
                var runs = Runs(candidates, row => depth < row.Bytes.Length ? 0 : row.Tail is null ? 1 : 2);
                bool save = runs.SkipLast(1).Any(group => group[0].Bytes.Length > depth || group[0].Tail is not null);
                // A set-position immediately dominating this group already
                // gives us the SSA value for the current cursor. Keep its
                // register live through every consuming alternative.
                int position = restoredPosition ?? height;
                if (save && restoredPosition is null)
                {
                    SavePosition(position);
                }

                var edges = Alternatives(runs, reject, depth);
                for (int index = 0; index < runs.Count; index++)
                {
                    var run = runs[index];
                    var fallback = edges[index + 1];
                    if (index > 0)
                    {
                        Place(edges[index]);
                        // Testing an exact end without consuming a byte leaves
                        // the cursor unchanged. A jump over that test, however,
                        // may arrive from a different cursor position.
                        if (save && (edges[index - 1].Exact is null || edges[index].HasBypass))
                        {
                            Restore(position);
                        }
                    }

                    int free = save && index + 1 < runs.Count ? Math.Max(height, position + 1) : height;
                    if (run[0].Bytes.Length > depth)
                    {
                        if (!ReadBytes(
                            run,
                            columns,
                            free,
                            fallback
                        ))
                        {
                            return false;
                        }
                    }
                    else
                    {
                        if (run.Length != 1)
                        {
                            return false;
                        }

                        ByteMatrixRow row = run[0];
                        int tail = -1;
                        if (row.Tail is null)
                        {
                            commands.Add(() => EmitBitMatchHeader(
                                ByteMatrixContext,
                                fallback.Target,
                                2,
                                0,
                                null
                            ));
                        }
                        else
                        {
                            tail = row.LastState && row.State is not null ? ByteMatrixContext : free;
                            var mismatch = RejectShorterEnd(fallback, depth);
                            int rootCount = tail == ByteMatrixContext
                                ? Math.Max(ByteMatrixContext, columns.DefaultIfEmpty(-1).Max()) + 1 : free;
                            commands.Add(() => EmitByteMatrixTail(mismatch.Target, rootCount, tail));
                        }

                        if (!Leaf(
                            row,
                            columns,
                            tail,
                            free,
                            edges[index],
                            fallback
                        ))
                        {
                            return false;
                        }
                    }
                }

                return true;
            }

            bool ReadBytes(
                ByteMatrixRow[] run,
                int[] columns,
                int height,
                ByteMatrixEdge reject
            )
            {
                int depth = columns.Length;
                if (run.Length == 1 && run[0].LastState && run[0].Tail is not null
                    && run[0].Bytes.Length == depth + 1 && run[0].Bytes[depth].Value is Erlang.Pattern.Variable)
                {
                    var segment = run[0].Bytes[depth].Specification;
                    commands.Add(() =>
                    {
                        EmitBitMatchHeader(
                            ByteMatrixContext,
                            reject.Target,
                            13,
                            ByteMatrixWidth,
                            ByteMatrixWidth
                        );
                        EmitBitSegment(
                            segment,
                            ByteMatrixWidth,
                            height,
                            XRegisterTag,
                            height
                        );
                        EmitByteTailOperands(height + 1, ByteMatrixContext);
                    });

                    return Leaf(
                        run[0],
                        [.. columns, height],
                        ByteMatrixContext,
                        height + 1,
                        null,
                        reject
                    );
                }

                // A common literal needs no materialized byte register.
                if (run.Length > 1 && run[0].Bytes[depth].Value is Pattern.Literal { Value: Integer common }
                    && run.All(row => row.Bytes[depth].Value is Pattern.Literal { Value: Integer other } && common.Equals(other)))
                {
                    var mismatch = RejectShorterEnd(reject, depth);
                    commands.Add(() =>
                    {
                        EmitBitMatchHeader(
                            ByteMatrixContext,
                            mismatch.Target,
                            7,
                            ByteMatrixWidth,
                            BitSyntaxDefaults.BitStringUnit
                        );
                        EmitFixedBitEquality(ByteMatrixWidth, common.Value);
                    });

                    return Match(
                        run,
                        [.. columns, -1],
                        height,
                        reject
                    );
                }

                // Fold consecutive reads sharing the same failure target.
                int end = depth;
                while (run.All(row => row.Bytes[end].Value is Pattern.Variable && row.Bytes.Length > end + 1))
                {
                    end++;
                }

                int count = end - depth + 1;
                int register = height + count - 1;
                if (register + 2 >= FirstReservedXRegister)
                {
                    return false;
                }

                commands.Add(() =>
                {
                    EmitBitMatchHeader(
                        ByteMatrixContext,
                        reject.Target,
                        3 + count * 6,
                        count * ByteMatrixWidth,
                        BitSyntaxDefaults.BitStringUnit
                    );
                    for (int offset = 0; offset < count; offset++)
                    {
                        EmitBitSegment(
                            run[0].Bytes[depth + offset].Specification,
                            ByteMatrixWidth,
                            height + offset,
                            XRegisterTag,
                            height + offset
                        );
                    }
                });
                int[] prior = [.. columns, .. Enumerable.Range(height, count - 1)];
                var runs = Runs(run, row => row.Bytes[end].Value is Pattern.Variable ? 0 : 1);
                if (runs.Count > 1)
                {
                    SavePosition(register + 1);
                }

                var edges = Alternatives(runs, reject, end);
                for (int index = 0; index < runs.Count; index++)
                {
                    if (index > 0)
                    {
                        Place(edges[index]);
                    }

                    var group = runs[index];
                    var fallback = edges[index + 1];
                    bool saved = index + 1 < runs.Count;
                    if (group[0].Bytes[end].Value is Erlang.Pattern.Variable)
                    {
                        if (index > 0)
                        {
                            Restore(register + 1);
                        }

                        if (!Match(
                            group,
                            [.. prior, register],
                            register + (saved ? 2 : 1),
                            fallback,
                            restoredPosition: index > 0 ? register + 1 : null
                        ))
                        {
                            return false;
                        }

                        continue;
                    }

                    var targets = group.GroupBy(row => (Integer)((Pattern.Literal)row.Bytes[end].Value).Value)
                        .OrderByDescending(bucket => bucket.Key.Value)
                        .Select(bucket => (Key: bucket.Key, Rows: bucket.ToArray(), Edge: new ByteMatrixEdge())).ToArray();
                    commands.Add(() =>
                    {
                        if (targets.Length == 1)
                        {
                            owner.Op(ExactEqualTest, LabelTag, fallback.Target);
                            owner.EmitTypedRegister(
                                register,
                                IntegerTypeBits,
                                byte.MinValue,
                                byte.MaxValue
                            );
                            owner.LiteralOperand(targets[0].Key);
                        }
                        else
                        {
                            owner.EmitMembershipSelect(
                                register,
                                fallback.Target,
                                targets.Reverse().Select(target => ((Term)target.Key, target.Edge.Target)),
                                IntegerTypeBits,
                                (byte.MinValue, byte.MaxValue)
                            );
                        }
                    });
                    foreach (var target in targets)
                    {
                        if (targets.Length > 1)
                        {
                            Place(target.Edge);
                        }

                        if (index > 0)
                        {
                            Restore(register + 1);
                        }

                        if (!Match(
                            target.Rows,
                            [.. prior, -1],
                            register + (saved ? 2 : 0),
                            fallback,
                            restoredPosition: index > 0 ? register + 1 : null
                        ))
                        {
                            return false;
                        }
                    }
                }

                return true;
            }

            static List<ByteMatrixRow[]> Runs(ByteMatrixRow[] candidates, Func<ByteMatrixRow, int> key)
            {
                var groups = new List<ByteMatrixRow[]>();
                int start = 0;
                while (start < candidates.Length)
                {
                    int end = start + 1;
                    while (end < candidates.Length && key(candidates[start]) == key(candidates[end]))
                    {
                        end++;
                    }

                    groups.Add(candidates[start..end]);
                    start = end;
                }

                return groups;
            }

            // The preceding byte was read successfully. A failed test at
            // this offset cannot accept an exact end one byte earlier.
            static ByteMatrixEdge RejectShorterEnd(ByteMatrixEdge edge, int depth)
            {
                if (edge.Exact is { } end && end.Bytes.Length + 1 == depth && edge.Following is { } next)
                {
                    next.HasBypass = true;

                    return next;
                }

                return edge;
            }

            static ByteMatrixEdge[] Alternatives(List<ByteMatrixRow[]> groups, ByteMatrixEdge reject, int depth)
            {
                var edges = new ByteMatrixEdge[groups.Count + 1];
                edges[^1] = reject;
                for (int index = groups.Count - 1; index >= 0; index--)
                {
                    var group = groups[index];
                    var next = edges[index + 1];
                    edges[index] = new ByteMatrixEdge
                    {
                        Following = next,
                        NonTuple = group.All(row => row.State is null) ? next.NonTuple ?? next : null,
                        Exact = group is [{ Tail: null } row] && row.Bytes.Length == depth ? row : null
                    };
                }

                return edges;
            }

            bool Leaf(
                ByteMatrixRow row,
                int[] columns,
                int tail,
                int free,
                ByteMatrixEdge? incoming,
                ByteMatrixEdge reject
            )
            {
                var inputs = new Dictionary<string, int>(row.Inputs, StringComparer.Ordinal);
                for (int index = 0; index < row.Bytes.Length; index++)
                {
                    if (row.Bytes[index].Value is Pattern.Variable variable
                        && (columns[index] < 0 || !inputs.TryAdd(variable.Name, columns[index])))
                    {
                        return false;
                    }
                }

                if (row.Tail is not null && !inputs.TryAdd(row.Tail, tail))
                {
                    return false;
                }

                bool reenter = row.Body is Expr.Call;
                if (row.Body is Expr.Call call && (call.Module is not null || call.DynamicRemote
                    || call.Function != function.Name || call.Arguments.Count != function.Arity))
                {
                    return false;
                }

                IReadOnlyList<Expr> result = row.Body is Expr.Call retry ? retry.Arguments : [row.Body];
                var plan = ReadCallArgumentConstructions(
                    result,
                    -1,
                    empty,
                    inputs: inputs
                );
                Action? finish = plan is null ? ReadByteMatrixCallResult(row.Body, inputs) : null;
                if (plan is null && finish is null || reenter && (plan is null
                    || plan.Moves is not [(0, var source)] || source != tail))
                {
                    return false;
                }

                ByteMatrixEdge? join = null;
                if (incoming?.Shared is null && plan is not null && reject.Exact is { } next && reject.Shared is null
                    && CanShareByteMatrixReturn(row, next))
                {
                    join = new ByteMatrixEdge();
                    reject.Shared = join;
                }

                // Record non-local failure edges while planning, before their
                // destinations are scheduled. All alternatives are forward.
                if (row.State is null && reject.NonTuple is { } nonTuple)
                {
                    nonTuple.HasBypass = true;
                }

                int scratch = Math.Max(free, tail + 1);
                commands.Add(() =>
                {
                    if (row.State is { } state)
                    {
                        owner.EmitAtomTest(2, state.Name, row.LastState ? failed.Target : reject.Target);
                        if (join is not null)
                        {
                            owner.Op(Jump, LabelTag, join.Target);
                        }
                    }
                    else
                    {
                        owner.Op(IsTuple, LabelTag, (reject.NonTuple ?? reject).Target);
                        owner.Operand(XRegisterTag, 2);
                        owner.Op(TestArity, LabelTag, reject.Target);
                        owner.Operand(XRegisterTag, 2);
                        owner.Operand(BeamWire.UnsignedTag, row.StateWidth);
                        for (int field = 0; field < row.Checks.Length; field++)
                        {
                            owner.EmitTuplePart(2, field, scratch);
                            if (join is not null && field == row.Checks.Length - 1)
                            {
                                owner.Op(ExactNotEqualTest, LabelTag, join.Target);
                            }
                            else
                            {
                                owner.Op(ExactEqualTest, LabelTag, reject.Target);
                            }

                            owner.Operand(XRegisterTag, scratch);
                            owner.EmitTypedRegister(
                                columns[row.Checks[field]],
                                IntegerTypeBits,
                                byte.MinValue,
                                byte.MaxValue
                            );
                        }
                    }
                });

                if (incoming?.Shared is { } shared)
                {
                    incoming.Shared = null;
                    Place(shared);
                }

                if (join is null)
                {
                    if (finish is not null)
                    {
                        commands.Add(finish);
                    }
                    else
                    {
                        commands.Add(() =>
                        {
                            EmitCallArgumentConstructions(plan!, -1);
                            if (reenter)
                            {
                                EmitTailLocal(entry, function.Arity, null);
                            }
                            else
                            {
                                owner.instructions.WriteByte(Return);
                            }
                        });
                    }
                }

                return true;
            }
        }

        private static bool CanShareByteMatrixReturn(ByteMatrixRow row, ByteMatrixRow next)
        {
            if (row.Tail is not null || next.Tail is not null || !Equals(row.State, next.State)
                || row.State is null && (row.Checks.Length == 0 || next.Checks.Length == 0))
            {
                return false;
            }

            return IdentityTag(row) is { } tag && tag.Equals(IdentityTag(next));

            static Atom? IdentityTag(ByteMatrixRow candidate)
            {
                if (candidate.Body is not Expr.Tuple
                    {
                        Items:
                        [
                            Expr.Literal { Value: Atom tag },
                            Expr.Tuple { Items: [Expr.Variable data, Expr.Variable list, var state] }
                        ]
                    }
                    || candidate.Inputs.GetValueOrDefault(data.Name, -1) != 0
                    || candidate.Inputs.GetValueOrDefault(list.Name, -1) != 1)
                {
                    return null;
                }

                bool identity = state is Expr.Variable carried && candidate.Inputs.GetValueOrDefault(carried.Name, -1) == 2
                    || state is Expr.Literal { Value: Atom key } && key.Equals(candidate.State);

                return identity ? tag : null;
            }
        }

        private Action? ReadByteMatrixCallResult(Expr body, Dictionary<string, int> inputs)
        {
            if (body is not Expr.Tuple { Items: [Expr.Literal tag, Expr.Call transform, var rest] }
                || !TryResolveOrdinaryCallTarget(transform, out string? module)
                || module == ErlangModuleNames.Module
                || ReadCallArgumentConstructions(
                    transform.Arguments,
                    -1,
                    new Dictionary<string, int>(),
                    inputs: inputs
                ) is not { } plan)
            {
                return null;
            }

            int saved = -1;
            Term? literal = null;
            if (rest is Expr.Variable variable && inputs.TryGetValue(variable.Name, out int source))
            {
                saved = source;
            }
            else if (!AttributeLiteral.TryNormalizeConstant(rest, out literal))
            {
                return null;
            }

            return () =>
            {
                int frame = saved < 0 ? 0 : 1;
                EmitFrameAllocation(
                    Math.Max(saved + 1, plan.Live),
                    frame,
                    plan.Constructions.Sum(item => item.HeapWords)
                );
                if (saved >= 0)
                {
                    owner.MoveRegister(
                        XRegisterTag,
                        saved,
                        YRegisterTag,
                        0
                    );
                }

                EmitCallArgumentConstructions(plan, -1, heapChecked: true);
                owner.EmitCallLine(transform, location);
                Call(module, transform.Function, transform.Arguments.Count);
                owner.Op(TestHeap, BeamWire.UnsignedTag, 4);
                owner.Operand(BeamWire.UnsignedTag, 1);
                owner.EmitTupleHeader(XRegisterTag, 3);
                owner.LiteralOperand(tag.Value);
                owner.Operand(XRegisterTag, 0);
                if (saved < 0)
                {
                    owner.LiteralOperand(literal!);
                }
                else
                {
                    owner.Operand(YRegisterTag, 0);
                }

                owner.EmitFrameReturn(frame);
            };
        }

        private static ByteMatrixRow? ReadByteMatrixRow(Clause clause)
        {
            if (clause is not
                {
                    Guard: null,
                    Patterns: [var input, Pattern.Variable { Name: not VariableScopeNames.Wildcard } list, var state],
                    Body: Expr.Tuple or Expr.Call
                })
            {
                return null;
            }

            var inputs = new Dictionary<string, int>(StringComparer.Ordinal) { [list.Name] = 1 };
            if (!ReadAlias(ref input, 0) || !ReadAlias(ref state, 2))
            {
                return null;
            }

            BitPatternSegment[] bytes;
            if (input is BitPattern binary)
            {
                bytes = binary.Segments.ToArray();
            }
            else if (input is Pattern.Literal { Value: BitString { IsBinary: true } bits } && bits.ByteSpan.Length == 0)
            {
                bytes = [];
            }
            else
            {
                return null;
            }

            if (bytes.Length + ByteMatrixContext + 2 >= FirstReservedXRegister)
            {
                return null;
            }

            string? tail = null;
            var names = new HashSet<string>(inputs.Keys, StringComparer.Ordinal);
            if (bytes is [..,
                {
                    Value: Pattern.Variable suffix, Specification:
                    {
                        Type: BitSegmentTypes.Binary, Size: null, Unit: BitSyntaxDefaults.BinaryUnit,
                        Signed: false, Endian: BitByteOrders.Big
                    }
                }])
            {
                if (suffix.Name == VariableScopeNames.Wildcard || !names.Add(suffix.Name))
                {
                    return null;
                }

                tail = suffix.Name;
                bytes = bytes[..^1];
            }

            var captures = new Dictionary<string, int>(StringComparer.Ordinal);
            for (int index = 0; index < bytes.Length; index++)
            {
                var segment = bytes[index];
                if (!IsByte(segment.Specification))
                {
                    return null;
                }

                if (segment.Value is Pattern.Variable field && field.Name != VariableScopeNames.Wildcard
                    && names.Add(field.Name))
                {
                    captures.Add(field.Name, index);
                }
                else if (ReadFixedBitEquality(segment, ByteMatrixWidth) is null)
                {
                    return null;
                }
            }

            int width = 0;
            var checks = new List<int>();
            Atom? key = null;
            if (state is Pattern.Literal { Value: Atom atom })
            {
                key = atom;
            }
            else if (state is Pattern.Tuple tuple)
            {
                width = tuple.Items.Count;
                for (int index = 0; index < width; index++)
                {
                    if (IsWildcard(tuple.Items[index]))
                    {
                        continue;
                    }

                    if (index != checks.Count || tuple.Items[index] is not Pattern.Variable item
                        || !captures.TryGetValue(item.Name, out int column))
                    {
                        return null;
                    }

                    checks.Add(column);
                }
            }
            else
            {
                return null;
            }

            return new ByteMatrixRow(
                bytes,
                tail,
                inputs,
                key,
                width,
                checks.ToArray(),
                clause.Body,
                false
            );

            bool ReadAlias(ref Pattern pattern, int register)
            {
                if (pattern is not AliasPattern alias)
                {
                    return true;
                }

                if (!TryReadPatternAlias(alias, out var binding, out var shape)
                    || binding.Name == VariableScopeNames.Wildcard || !inputs.TryAdd(binding.Name, register))
                {
                    return false;
                }

                pattern = shape;

                return true;
            }
        }

        private void EmitByteMatrixTail(int failure, int live, int destination)
        {
            EmitBitMatchHeader(
                ByteMatrixContext,
                failure,
                7,
                0,
                ByteMatrixWidth
            );
            EmitByteTailOperands(live, destination);
        }

        private void EmitByteTailOperands(int live, int destination, int unit = ByteMatrixWidth)
        {
            owner.Operand(AtomTag, owner.Intern(ReadBinaryTail));
            owner.Operand(BeamWire.UnsignedTag, live);
            owner.Operand(BeamWire.UnsignedTag, unit);
            owner.Operand(XRegisterTag, destination);
        }

        private static bool IsByteString(BitSegment segment) =>
            segment is { Type: BitSegmentTypes.Binary, Unit: BitSyntaxDefaults.BinaryUnit, IsStringLiteral: false };

        private bool TryEmitIndexedByte(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || owner.receiveScratchRegisters is not null
                || owner.IsDeclaredNative((function.Name, function.Arity))
                || function.Clauses is not [
                {
                    Guard: null, Patterns: [Pattern.Variable binary, Pattern.Variable index],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Match
                        {
                            Pattern: Pattern.Variable offset,
                            Value: Expr.Binary
                            {
                                Operator: ErlangOperators.ShiftRight, Left: Expr.Variable position, Right: Expr.Literal scale
                            } address
                        },
                        Expr.Match
                        {
                            Pattern: Pattern.Variable shift,
                            Value: Expr.Binary
                            {
                                Operator: ErlangOperators.Minus, Left: Expr.Literal high,
                                Right: Expr.Binary
                                {
                                    Operator: ErlangOperators.BitwiseAnd, Left: Expr.Variable other, Right: Expr.Literal mask
                                } limit
                            } distance
                        },
                        Expr.Match
                        {
                            Value: Expr.Variable input, Pattern: BitPattern
                            {
                                Segments: [
                                { Value: Pattern.Variable prefix, Specification: { Size: Expr.Variable length } front },
                                { Value: Pattern.Variable value, Specification: var field },
                                { Value: Pattern.Variable suffix, Specification: { Size: null } tail }]
                            }
                        } match,
                        var result]
                    }
                }]
                || !DistinctBindings(
                    binary,
                    index,
                    offset,
                    shift,
                    value
                )
                || input.Name != binary.Name || length.Name != offset.Name || position.Name != index.Name || other.Name != index.Name
                || scale.Value is not Integer || !mask.Value.Equals(high.Value)
                || !high.Value.Equals(Term.I(BitSyntaxDefaults.BinaryUnit - 1))
                || !IsByteString(front) || !IsByteString(tail) || !IsUnsignedByte(field))
            {
                return false;
            }

            // A value is needed for each side of the split only when rebuilding the binary.
            // In either case retain the original term until the combined width and unit check.
            bool update = result is Expr.Bits;
            Expr.Binary operation;
            Expr.Binary combine;
            Expr.Literal bit;
            Expr.Literal? expected = null;
            if (result is Expr.Bits
                {
                    Segments: [
                    { Size: null, Value: Expr.Variable start } before,
                    {
                        Value: Expr.Binary
                        {
                            Operator: ErlangOperators.BitwiseOr, Left: Expr.Variable data,
                            Right: Expr.Binary
                            {
                                Operator: ErlangOperators.ShiftLeft, Left: Expr.Literal one, Right: Expr.Variable amount
                            } set
                        } merge
                    } middle,
                    { Size: null, Value: Expr.Variable end } after]
                }
                && DistinctBindings(
                    binary,
                    index,
                    offset,
                    shift,
                    prefix,
                    value,
                    suffix
                )
                && IsByteString(before) && IsByteString(after) && IsUnsignedByte(middle)
                && start.Name == prefix.Name && end.Name == suffix.Name && data.Name == value.Name
                && amount.Name == shift.Name && one.Value.Equals(Term.I(1)))
            {
                operation = set;
                combine = merge;
                bit = one;
            }
            else if (result is Expr.Binary
            {
                Operator: ErlangOperators.ExactEqual, Right: Expr.Literal comparison,
                Left: Expr.Binary
                {
                    Operator: ErlangOperators.BitwiseAnd, Right: Expr.Literal low,
                    Left: Expr.Binary
                    {
                        Operator: ErlangOperators.ShiftRight, Left: Expr.Variable extracted, Right: Expr.Variable count
                    } read
                } test
            }
                && IsWildcard(prefix) && IsWildcard(suffix) && extracted.Name == value.Name
                && count.Name == shift.Name && low.Value.Equals(Term.I(1)))
            {
                operation = read;
                combine = test;
                bit = low;
                expected = comparison;
            }
            else
            {
                return false;
            }

            const int width = BitSyntaxDefaults.BinaryUnit;
            const int highestBit = width - 1;
            var at = location;
            owner.EmitArithmeticLine(address.SourceLine, ref at);
            EmitCheckedArithmetic(address.Operator, 2);
            if (owner.ReadResultAlternatives()?.ProvesInteger((function.Name, function.Arity), 1) == true)
            {
                owner.EmitTypedRegister(1, IntegerTypeBits);
            }
            else
            {
                owner.Operand(XRegisterTag, 1);
            }

            owner.LiteralOperand(scale.Value);
            owner.Operand(XRegisterTag, 2);
            owner.EmitArithmeticLine(limit.SourceLine, ref at);
            EmitCheckedArithmetic(limit.Operator, 3);
            owner.EmitTypedRegister(1, IntegerTypeBits);
            owner.LiteralOperand(mask.Value);
            owner.Operand(XRegisterTag, 1);
            owner.EmitArithmeticLine(distance.SourceLine, ref at);
            EmitCheckedArithmetic(distance.Operator, 3);
            owner.LiteralOperand(high.Value);
            owner.EmitTypedRegister(
                1,
                IntegerTypeBits,
                0,
                highestBit
            );
            owner.Operand(XRegisterTag, 1);

            int failed = Label();
            owner.Op(StartBinaryMatch, LabelTag, failed);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(BeamWire.UnsignedTag, 3);
            owner.Operand(XRegisterTag, 3);
            owner.Op(update ? GetBinarySegment : SkipBinaryBits, LabelTag, failed);
            if (update)
            {
                owner.EmitMatchContext(3);
                owner.Operand(BeamWire.UnsignedTag, 4);
            }
            else
            {
                owner.Operand(XRegisterTag, 3);
            }

            owner.EmitTypedRegister(2, IntegerTypeBits);
            owner.Operand(BeamWire.UnsignedTag, width);
            owner.Operand(BeamWire.UnsignedTag, 0);
            if (update)
            {
                owner.Operand(XRegisterTag, 2);
            }

            const int ensureOperands = 3;
            const int integerOperands = 6;
            const int tailOperands = 4;
            EmitBitMatchHeader(
                3,
                failed,
                ensureOperands + integerOperands + (update ? tailOperands : 0),
                width,
                width
            );
            EmitBitSegment(
                field,
                width,
                4,
                XRegisterTag,
                0
            );
            if (update)
            {
                owner.Operand(AtomTag, owner.Intern(ReadBinaryTail));
                owner.Operand(BeamWire.UnsignedTag, 4);
                owner.Operand(BeamWire.UnsignedTag, width);
                owner.Operand(XRegisterTag, 3);
            }

            owner.EmitArithmeticLine(operation.SourceLine, ref at);
            EmitCheckedArithmetic(operation.Operator, update ? 4 : 2);
            if (update)
            {
                owner.LiteralOperand(bit.Value);
            }
            else
            {
                owner.EmitTypedRegister(
                    0,
                    IntegerTypeBits,
                    0,
                    byte.MaxValue
                );
            }

            owner.EmitTypedRegister(
                1,
                IntegerTypeBits,
                0,
                highestBit
            );
            owner.Operand(XRegisterTag, update ? 1 : 0);
            owner.EmitArithmeticLine(combine.SourceLine, ref at);
            EmitCheckedArithmetic(combine.Operator, update ? 4 : 1);
            owner.EmitTypedRegister(
                0,
                IntegerTypeBits,
                0,
                byte.MaxValue
            );
            if (update)
            {
                owner.EmitTypedRegister(
                    1,
                    IntegerTypeBits,
                    1,
                    1 << highestBit
                );
                owner.Operand(XRegisterTag, 0);
                owner.BeginBinaryConstruction(
                    0,
                    4,
                    width,
                    0,
                    3
                );
                owner.EmitBinarySegmentPrefix(
                    BinaryAppendSegment,
                    1,
                    width,
                    BitByteOrders.Big
                );
                owner.EmitTypedRegister(2, MatchableTypeBits, unit: width);
                owner.LiteralOperand(Term.A(BitSizeAtoms.All));
                owner.EmitBinarySegmentPrefix(
                    field.Type,
                    2,
                    field.Unit,
                    field.Endian
                );
                owner.EmitTypedRegister(
                    0,
                    IntegerTypeBits,
                    1,
                    byte.MaxValue
                );
                owner.LiteralOperand(Term.I(width));
                owner.EmitBinarySegmentPrefix(
                    tail.Type,
                    3,
                    width,
                    tail.Endian
                );
                owner.EmitTypedRegister(3, MatchableTypeBits, unit: width);
                owner.LiteralOperand(Term.A(BitSizeAtoms.All));
            }
            else
            {
                owner.LiteralOperand(bit.Value);
                owner.Operand(XRegisterTag, 0);
                owner.Op(BifTwo, LabelTag, 0);
                owner.Operand(BeamWire.UnsignedTag, owner.Import(ErlangModuleNames.Module, ErlangOperators.ExactEqual, 2));
                owner.EmitTypedRegister(
                    0,
                    IntegerTypeBits,
                    0,
                    1
                );
                owner.LiteralOperand(expected!.Value);
                owner.Operand(XRegisterTag, 0);
            }

            owner.instructions.WriteByte(Return);
            Mark(failed);
            owner.EmitArithmeticLine(match.SourceLine, ref at);
            owner.Op(BadMatch, XRegisterTag, 0);

            return true;
        }

        private const string EnsureExactly = "ensure_exactly";
        private const string EnsureAtLeast = "ensure_at_least";
        private const string SkipBits = "skip";
        private const string ReadBinaryTail = "get_tail";
        private const int MaximumEqualityCommandBits = 31;
        private const string SignedBits = "signed";

        private bool TryEmitDirectFixedBitPattern(FunctionDefinition function)
        {
            if (function.Clauses is not [
                { Guard: null, Patterns: [BitPattern { Segments: [var segment] }], Body: Expr.Variable result },
                { Guard: null, Patterns: [Pattern.Variable { }], Body: Expr.Literal fallback }
            ] || segment.Value is not Pattern.Variable binding || binding.Name != result.Name
                || segment.Specification.Type != BitSegmentTypes.Integer || IsByte(segment.Specification)
                || FixedSize(segment.Specification) is not int size)
            {
                return false;
            }

            int failure = Label();
            EmitBitMatchStart(0, failure);
            EmitBitMatchHeader(
                0,
                failure,
                8,
                size * segment.Specification.Unit,
                null
            );
            EmitBitSegment(
                segment.Specification,
                size,
                1,
                XRegisterTag,
                1
            );
            owner.MoveRegister(
                XRegisterTag,
                1,
                XRegisterTag,
                0
            );
            owner.instructions.WriteByte(Return);
            Mark(failure);
            owner.EmitConstant(fallback.Value, 0);
            owner.instructions.WriteByte(Return);

            return true;
        }

        private bool TryEmitRegisterBinaryRebuild(FunctionDefinition function)
        {
            if (function.Clauses is not [{ Guard: null, Body: Expr.Bits bits } clause]
                || clause.Patterns.OfType<BitPattern>().ToArray() is not [var pattern]
                || pattern.Segments.Count < 2
                || pattern.Segments[^1] is not
                {
                    Value: Pattern.Variable { Name: not VariableScopeNames.Wildcard } tail,
                    Specification: { Type: BitSegmentTypes.Binary, Size: null, Unit: BitSyntaxDefaults.BinaryUnit }
                }
                || AttributeLiteral.TryNormalizeConstant(bits, out _))
            {
                return false;
            }

            int source = -1;
            int context = function.Arity;
            int live = context + 1;
            var registers = new Dictionary<string, (int Register, bool Binary)>(StringComparer.Ordinal);
            for (int index = 0; index < clause.Patterns.Count; index++)
            {
                switch (clause.Patterns[index])
                {
                    case BitPattern:
                        source = index;
                        break;
                    case Pattern.Variable { Name: VariableScopeNames.Wildcard }:
                        break;
                    case Pattern.Variable variable when registers.TryAdd(variable.Name, (index, false)):
                        break;
                    default:
                        return false;
                }
            }

            var prefix = pattern.Segments.Take(pattern.Segments.Count - 1).ToArray();
            var sizes = new int[prefix.Length];
            int width = 0;
            int operands = 7; // ensure_at_least and get_tail
            bool captured = false;
            for (int index = 0; index < prefix.Length; index++)
            {
                var (value, spec) = prefix[index];
                if (FixedSize(spec) is not int size || spec.Signed || spec.Endian != BitByteOrders.Big
                    || spec.Type == BitSegmentTypes.Binary && spec.Unit != BitSyntaxDefaults.BinaryUnit
                    || width > int.MaxValue - size * spec.Unit)
                {
                    return false;
                }

                width += size * spec.Unit;
                sizes[index] = size;
                if (IsWildcard(value))
                {
                    operands += 2;
                    continue;
                }

                if (captured || value is not Pattern.Variable binding
                    || !registers.TryAdd(binding.Name, (source, spec.Type == BitSegmentTypes.Binary)))
                {
                    return false;
                }

                captured = true;
                operands += 6;
            }

            if (live >= FirstReservedXRegister || width % BitSyntaxDefaults.BinaryUnit != 0
                || !registers.TryAdd(tail.Name, (context, true))
                || !bits.Segments.All(segment => IsRebuildOperand(segment.Value)
                    && (segment.Size is null || IsRebuildOperand(segment.Size))))
            {
                return false;
            }

            var construction = ReadBinaryConstruction(bits);
            int functionInfo = owner.nextLabel - 2;
            int restore = Label();
            owner.Op(StartBinaryMatch, LabelTag, functionInfo);
            owner.Operand(XRegisterTag, source);
            owner.Operand(BeamWire.UnsignedTag, context);
            owner.Operand(XRegisterTag, context);
            owner.Op(GetBinaryPosition, XRegisterTag, context);
            owner.Operand(XRegisterTag, source);
            owner.Operand(BeamWire.UnsignedTag, live);
            EmitBitMatchHeader(
                context,
                restore,
                operands,
                width,
                BitSyntaxDefaults.BinaryUnit
            );
            for (int index = 0; index < prefix.Length; index++)
            {
                var (value, spec) = prefix[index];
                if (IsWildcard(value))
                {
                    owner.Operand(AtomTag, owner.Intern(SkipBits));
                    owner.Operand(BeamWire.UnsignedTag, sizes[index] * spec.Unit);
                }
                else
                {
                    EmitBitSegment(
                        spec,
                        sizes[index],
                        live,
                        XRegisterTag,
                        source
                    );
                }
            }

            owner.Operand(AtomTag, owner.Intern(ReadBinaryTail));
            owner.Operand(BeamWire.UnsignedTag, live);
            owner.Operand(BeamWire.UnsignedTag, BitSyntaxDefaults.BinaryUnit);
            owner.Operand(XRegisterTag, context);
            EmitBinaryConstructionHeader(
                bits,
                construction,
                live,
                failure: null
            );
            foreach (var segment in construction)
            {
                if (!EmitBinaryConstructionSegment(segment))
                {
                    EmitRebuildOperand(segment.Value);
                    EmitRebuildOperand(segment.Size);
                }
            }

            owner.instructions.WriteByte(Return);
            Mark(restore);
            owner.Op(SetBinaryPosition, XRegisterTag, context);
            owner.Operand(XRegisterTag, source);
            owner.Op(GetBinaryTail, XRegisterTag, context);
            owner.Operand(XRegisterTag, source);
            owner.Operand(BeamWire.UnsignedTag, live);
            owner.Op(Jump, LabelTag, functionInfo);

            return true;

            bool IsRebuildOperand(Expr expression) => expression is Expr.Variable variable
                ? registers.ContainsKey(variable.Name)
                : expression is Expr.Literal;

            void EmitRebuildOperand(Expr expression)
            {
                if (expression is Expr.Variable variable)
                {
                    var (register, binary) = registers[variable.Name];
                    if (binary)
                    {
                        owner.EmitTypedRegister(register, MatchableTypeBits, unit: BitSyntaxDefaults.BinaryUnit);
                    }
                    else
                    {
                        owner.Operand(XRegisterTag, register);
                    }
                }
                else
                {
                    owner.LiteralOperand(((Expr.Literal)expression).Value);
                }
            }
        }

        private bool TryEmitBinaryTailRecursion(FunctionDefinition function)
        {
            if (function.Clauses is not [
                {
                    Patterns: [BitPattern { Segments: [var first, var tail] }],
                    Guard: { } guard,
                    Body: Expr.Call { Module: null, DynamicRemote: false, Arguments: [Expr.Variable remaining] } call
                },
                { Guard: null, Patterns: [Pattern.Variable input], Body: Expr.Variable returned }
                ]
                || call.Function != function.Name || input.Name != returned.Name
                || first.Value is not Pattern.Variable head || head.Name == VariableScopeNames.Wildcard
                || !IsByte(first.Specification)
                || tail.Value is not Pattern.Variable rest || rest.Name != remaining.Name || rest.Name == head.Name
                || rest.Name == VariableScopeNames.Wildcard
                || tail.Specification is not { Type: BitSegmentTypes.Binary, Size: null, Unit: BitSyntaxDefaults.BinaryUnit }
                || !entries.TryGetValue((function.Name, 1), out int entry))
            {
                return false;
            }

            IReadOnlyList<Expr> alternatives = guard is Expr.GuardAlternatives disjunction ? disjunction.Items : [guard];
            var keys = new SortedSet<int>();
            foreach (Expr alternative in alternatives)
            {
                if (alternative is not Expr.Binary
                    {
                        Operator: ErlangOperators.ExactEqual or ErlangOperators.NumericEqual,
                        Left: Expr.Variable selected,
                        Right: Expr.Literal { Value: Integer key }
                    }
                    || selected.Name != head.Name || key.Value < byte.MinValue || key.Value > byte.MaxValue)
                {
                    return false;
                }

                keys.Add((int)key.Value);
            }

            if (keys.Count < 2)
            {
                return false;
            }

            bool knownBinary = HasBinaryLocalArgument(function, call);
            int context = knownBinary ? 0 : 1;
            int position = 1 - context;
            int live = context + 1;
            int repeat = Label();
            int restore = Label();
            int nonbinary = 0;
            if (knownBinary)
            {
                owner.Op(StartBinaryMatchKnown, AtomTag, owner.Intern("no_fail"));
                owner.Operand(BeamWire.UnsignedTag, 1);
                owner.Operand(XRegisterTag, 0);
                owner.Operand(XRegisterTag, 0);
            }
            else
            {
                nonbinary = Label();
                EmitBitMatchStart(context, nonbinary);
            }

            owner.Op(GetBinaryPosition, XRegisterTag, context);
            owner.Operand(XRegisterTag, position);
            owner.Operand(BeamWire.UnsignedTag, live);
            EmitBitMatchHeader(
                context,
                restore,
                9,
                BitSyntaxDefaults.BinaryUnit,
                knownBinary ? BitSyntaxDefaults.BitStringUnit : BitSyntaxDefaults.BinaryUnit
            );
            EmitBitSegment(
                first.Specification,
                BitSyntaxDefaults.BinaryUnit,
                2,
                XRegisterTag,
                2
            );
            owner.EmitMembershipSelect(
                2,
                restore,
                keys.Select(key => ((Term)Term.I(key), repeat)),
                IntegerTypeBits,
                (byte.MinValue, byte.MaxValue)
            );
            Mark(repeat);
            if (!knownBinary)
            {
                owner.MoveToX0(XRegisterTag, context);
            }

            owner.Op(TailLocalCall, BeamWire.UnsignedTag, 1);
            owner.Operand(LabelTag, entry);
            Mark(restore);
            owner.Op(SetBinaryPosition, XRegisterTag, context);
            owner.Operand(XRegisterTag, position);
            owner.Op(GetBinaryTail, XRegisterTag, context);
            owner.Operand(XRegisterTag, 0);
            owner.Operand(BeamWire.UnsignedTag, live);
            owner.instructions.WriteByte(Return);
            if (!knownBinary)
            {
                Mark(nonbinary);
                owner.instructions.WriteByte(Return);
            }

            return true;
        }

        private bool TryEmitFixedBitTuple(FunctionDefinition function)
        {
            if (function.Clauses is not [
                { Guard: null, Patterns: [BitPattern pattern], Body: Expr.Tuple result },
                { Guard: null, Patterns: [Pattern.Variable { }], Body: var fallback }
                ] || !AttributeLiteral.TryNormalizeConstant(fallback, out Term constant))
            {
                return false;
            }

            int width = 0;
            var registers = new Dictionary<string, int>(StringComparer.Ordinal);
            int nextRegister = 1;
            for (int index = 0; index < pattern.Segments.Count; index++)
            {
                var (value, specification) = pattern.Segments[index];
                bool tail = index == pattern.Segments.Count - 1
                    && specification is { Type: BitSegmentTypes.Binary, Size: null };
                if (!tail)
                {
                    if (FixedSize(specification) is not int size
                        || size * specification.Unit > int.MaxValue - width)
                    {
                        return false;
                    }

                    width += size * specification.Unit;
                    if (ReadFixedBitEquality(pattern.Segments[index], size * specification.Unit) is not null)
                    {
                        continue;
                    }
                }

                if (IsWildcard(value))
                {
                    continue;
                }

                if (value is not Pattern.Variable capture || !registers.TryAdd(capture.Name, tail ? 0 : nextRegister++))
                {
                    return false;
                }
            }

            if (registers.Count == 0 || nextRegister >= FirstReservedXRegister
                || result.Items.Any(item => item is Expr.Variable variable
                    ? !registers.ContainsKey(variable.Name)
                    : !AttributeLiteral.TryNormalizeConstant(item, out _)))
            {
                return false;
            }

            int failure = Label();
            EmitFixedBitPattern(
                pattern,
                0,
                failure,
                registers
            );
            owner.Op(TestHeap, BeamWire.UnsignedTag, result.Items.Count + 1);
            owner.Operand(BeamWire.UnsignedTag, nextRegister);
            owner.EmitTupleHeader(XRegisterTag, result.Items.Count);
            foreach (Expr item in result.Items)
            {
                if (item is Expr.Variable variable)
                {
                    owner.Operand(XRegisterTag, registers[variable.Name]);
                }
                else
                {
                    AttributeLiteral.TryNormalizeConstant(item, out Term literal);
                    owner.LiteralOperand(literal);
                }
            }

            owner.instructions.WriteByte(Return);
            Mark(failure);
            owner.EmitConstant(constant, 0);
            owner.instructions.WriteByte(Return);

            return true;
        }

        private bool TryEmitLongOpenBinaryPrefix(
            BitPattern pattern,
            int value,
            int failure,
            bool knownBinary
        )
        {
            const int maximumEnsuredStringBits = 64;
            int length = pattern.Segments.Count - 1;
            if (length <= maximumEnsuredStringBits / BitSyntaxDefaults.BinaryUnit
                || pattern.Segments[^1] is not
                {
                    Value: Pattern.Variable { Name: VariableScopeNames.Wildcard },
                    Specification:
                    {
                        Type: BitSegmentTypes.Binary, Size: null,
                        Unit: BitSyntaxDefaults.BinaryUnit or BitSyntaxDefaults.BitStringUnit
                    } tail
                })
            {
                return false;
            }

            var prefix = new byte[length];
            for (int index = 0; index < length; index++)
            {
                var segment = pattern.Segments[index];
                if (!IsByte(segment.Specification)
                    || segment.Value is not Pattern.Literal { Value: Integer literal }
                    || literal.Value < byte.MinValue || literal.Value > byte.MaxValue)
                {
                    return false;
                }

                prefix[index] = (byte)literal.Value;
            }

            Load(value);
            const int context = 1;
            EmitBitMatchStart(context, failure, knownBinary);
            owner.EmitBinaryString(prefix, failure, context);
            if (!knownBinary && tail.Unit == BitSyntaxDefaults.BinaryUnit)
            {
                // Matching the constant prefix establishes length. Binary tails
                // still require unit alignment after the last matched byte.
                EmitBitMatchHeader(
                    context,
                    failure,
                    3,
                    0,
                    tail.Unit
                );
            }

            return true;
        }

        private void EmitFixedBitPattern(
            BitPattern pattern,
            int value,
            int failure,
            IReadOnlyDictionary<string, int>? registerCaptures = null,
            bool knownBinary = false,
            int? positionedContext = null,
            int rawEntryLive = 0
        )
        {
            if (positionedContext is null && registerCaptures is null && owner.receiveScratchRegisters is null
                && TryEmitLongOpenBinaryPrefix(
                    pattern,
                    value,
                    failure,
                    knownBinary
                ))
            {
                return;
            }

            for (int index = 0; index < pattern.Segments.Count; index++)
            {
                var segment = pattern.Segments[index].Specification;
                if (FixedSize(segment) is null
                    && !(index == pattern.Segments.Count - 1 && segment is { Type: BitSegmentTypes.Binary, Size: null }))
                {
                    if (positionedContext is not null)
                    {
                        throw new NotSupportedException(Unsupported);
                    }

                    EmitSequentialBitPattern(
                        pattern,
                        value,
                        failure,
                        knownBinary
                    );

                    return;
                }
            }

            int fixedWidth = 0;
            int operandCount = 0;
            int? tailUnit = null;
            var sizes = new List<int>();
            var equalities = new Dictionary<int, (int Width, BigInteger Value, int Count)>();
            for (int index = 0; index < pattern.Segments.Count; index++)
            {
                var segment = pattern.Segments[index];
                BitSegment specification = segment.Specification;
                if (FixedSize(specification) is int size)
                {
                    int width = size * specification.Unit;
                    if (fixedWidth > int.MaxValue - width || tailUnit is not null)
                    {
                        throw new NotSupportedException(Unsupported);
                    }

                    fixedWidth += width;
                    sizes.Add(size);
                    if (ReadFixedBitEquality(segment, width) is { } literal)
                    {
                        int start = index;
                        while (index + 1 < pattern.Segments.Count)
                        {
                            var next = pattern.Segments[index + 1];
                            if (FixedSize(next.Specification) is not int nextSize)
                            {
                                break;
                            }

                            int nextWidth = nextSize * next.Specification.Unit;
                            if (nextWidth > 64 - width || fixedWidth > int.MaxValue - nextWidth
                                || ReadFixedBitEquality(next, nextWidth) is not { } suffix)
                            {
                                break;
                            }

                            literal = (literal << nextWidth) | suffix;
                            width += nextWidth;
                            fixedWidth += nextWidth;
                            sizes.Add(nextSize);
                            index++;
                        }

                        equalities.Add(start, (width, literal, index - start + 1));
                        operandCount += 4 * ((width + MaximumEqualityCommandBits - 1) / MaximumEqualityCommandBits);
                    }
                    else
                    {
                        operandCount += IsWildcard(segment.Value) ? 2 : 6;
                    }
                }
                else if (specification is { Type: BitSegmentTypes.Binary, Size: null }
                    && tailUnit is null)
                {
                    tailUnit = specification.Unit;
                    operandCount += IsWildcard(segment.Value) ? 0 : 4;
                }
                else
                {
                    throw new NotSupportedException(Unsupported);
                }
            }

            if (registerCaptures is null)
            {
                Load(value);
            }

            bool receiving = owner.receiveScratchRegisters is not null;
            int context = receiving || registerCaptures is not null ? 0 : 1;
            if (rawEntryLive == 0)
            {
                EmitBitMatchStart(context, failure, knownBinary);
            }
            else
            {
                owner.Op(StartBinaryMatchKnown, AtomTag, owner.Intern(BeamBinaryNames.NoFail));
                owner.Operand(BeamWire.UnsignedTag, rawEntryLive);
                owner.Operand(XRegisterTag, 0);
                owner.Operand(XRegisterTag, 0);
            }

            EmitBitMatchHeader(
                context,
                failure,
                operandCount + (tailUnit is null ? 2 : 3),
                fixedWidth,
                knownBinary && tailUnit == BitSyntaxDefaults.BinaryUnit && fixedWidth % BitSyntaxDefaults.BinaryUnit == 0
                    ? BitSyntaxDefaults.BitStringUnit : tailUnit
            );
            var captures = new List<(Pattern Value, int Slot)>();
            int? receiveTail = null;
            int registerLive = Math.Max(1, rawEntryLive);
            for (int index = 0; index < pattern.Segments.Count; index++)
            {
                var segment = pattern.Segments[index];
                var specification = segment.Specification;
                bool tail = index >= sizes.Count;
                if (IsWildcard(segment.Value))
                {
                    if (!tail)
                    {
                        owner.Operand(AtomTag, owner.Intern(SkipBits));
                        owner.Operand(BeamWire.UnsignedTag, sizes[index] * specification.Unit);
                    }
                    continue;
                }

                if (equalities.TryGetValue(index, out var equality))
                {
                    EmitFixedBitEquality(equality.Width, equality.Value);
                    index += equality.Count - 1;
                    continue;
                }

                int live = owner.receiveScratchRegisters is null ? 2 : ReceiveGuardLiveRegisters;
                int slot = registerCaptures is null ? Slot() : registerCaptures[((Pattern.Variable)segment.Value).Name];
                if (registerCaptures is not null)
                {
                    live = registerLive;
                }

                if (tail)
                {
                    owner.Operand(AtomTag, owner.Intern(ReadBinaryTail));
                    owner.Operand(BeamWire.UnsignedTag, live);
                    owner.Operand(BeamWire.UnsignedTag, specification.Unit);
                    owner.Operand(receiving || registerCaptures is not null ? XRegisterTag : YRegisterTag, receiving ? context : slot);
                    if (receiving)
                    {
                        receiveTail = slot;
                    }
                }
                else
                {
                    EmitBitSegment(
                        specification,
                        sizes[index],
                        live,
                        registerCaptures is null ? YRegisterTag : XRegisterTag,
                        slot
                    );
                }

                if (registerCaptures is null)
                {
                    captures.Add((segment.Value, slot));
                }
                else
                {
                    registerLive = Math.Max(registerLive, slot + 1);
                }
            }

            if (receiveTail is int destination)
            {
                owner.MoveRegister(
                    XRegisterTag,
                    context,
                    YRegisterTag,
                    destination
                );
            }

            // A positioned caller passed an open wildcard tail and owns the context only on success.
            if (positionedContext is int contextSlot)
            {
                owner.MoveRegister(
                    XRegisterTag,
                    context,
                    YRegisterTag,
                    contextSlot
                );
            }

            foreach (var capture in captures)
            {
                Pattern(capture.Value, capture.Slot, failure);
            }
        }

        private static BigInteger? ReadFixedBitEquality(BitPatternSegment segment, int width)
        {
            // A literal outside the field's value range cannot match, even if its low bits fit.
            if (segment is not
                {
                    Value: Pattern.Literal { Value: Integer expected },
                    Specification: { Type: BitSegmentTypes.Integer, Endian: BitByteOrders.Big } specification
                }
                || width is <= 0 or > 64)
            {
                return null;
            }

            BigInteger limit = BigInteger.One << (specification.Signed ? width - 1 : width);
            BigInteger minimum = specification.Signed ? -limit : BigInteger.Zero;

            return expected.Value >= minimum && expected.Value < limit
                ? expected.Value & ((BigInteger.One << width) - 1)
                : null;
        }

        private void EmitFixedBitEquality(int width, BigInteger expected)
        {
            while (width > 0)
            {
                int bits = Math.Min(width, MaximumEqualityCommandBits);
                width -= bits;
                BigInteger value = (expected >> width) & ((BigInteger.One << bits) - 1);
                owner.Operand(AtomTag, owner.Intern(ErlangOperators.ExactEqual));
                owner.Operand(AtomTag, NilAtomIndex);
                owner.Operand(BeamWire.UnsignedTag, bits);
                owner.Operand(BeamWire.UnsignedTag, value);
            }
        }

        private static bool IsWildcard(Pattern pattern) =>
            pattern is Pattern.Variable { Name: VariableScopeNames.Wildcard };

        private static int? FixedSize(BitSegment specification)
        {
            if (specification.Type is not (BitSegmentTypes.Integer or BitSegmentTypes.Binary))
            {
                return null;
            }

            if (specification.Size is Expr.Literal { Value: Integer size }
                && size.Value >= 0 && size.Value * specification.Unit <= int.MaxValue)
            {
                return (int)size.Value;
            }

            return specification is { Type: BitSegmentTypes.Integer, Size: null } ? BitSyntaxDefaults.IntegerWidth : null;
        }

        private HashSet<Expr.Match> ReadGuardedBinaryMatches(Expr body, Expr? guard)
        {
            var matches = new HashSet<Expr.Match>(ReferenceEqualityComparer.Instance);
            Visit(body, AddGuardProofs([], guard));

            return matches;

            HashSet<string> AddGuardProofs(HashSet<string> inherited, Expr? condition)
            {
                if (condition is null)
                {
                    return inherited;
                }

                var binaries = new HashSet<string>(inherited, StringComparer.Ordinal);
                foreach (Expr.Call call in PredicateConjuncts(condition).OfType<Expr.Call>())
                {
                    if (call is
                        {
                            Module: null or ErlangModuleNames.Module,
                            DynamicRemote: false,
                            Function: AutoImportNames.IsBinary,
                            Arguments: [Expr.Variable variable]
                        } && owner.ResolvesErlangBif(call))
                    {
                        binaries.Add(variable.Name);
                    }
                }

                return binaries;
            }

            void Visit(Expr expression, HashSet<string> binaries)
            {
                switch (expression)
                {
                    case Expr.Match { Pattern: BitPattern, Value: Expr.Variable input } match
                        when binaries.Contains(input.Name):
                        matches.Add(match);
                        break;
                    case Expr.Sequence sequence:
                        foreach (Expr item in sequence.Items)
                        {
                            Visit(item, binaries);
                        }

                        break;
                    case Expr.Block block:
                        Visit(block.Body, binaries);
                        break;
                    // Case and if do not shadow variables already bound in the enclosing clause.
                    case Expr.Case decision:
                        Visit(decision.Value, binaries);
                        VisitBranches(decision.Clauses, binaries);
                        break;
                    case Expr.If conditional:
                        VisitBranches(conditional.Clauses, binaries);
                        break;
                }
            }

            void VisitBranches(IReadOnlyList<Clause> clauses, HashSet<string> binaries)
            {
                foreach (Clause clause in clauses)
                {
                    Visit(clause.Body, AddGuardProofs(binaries, clause.Guard));
                }
            }
        }

        private void EmitBitMatchStart(int context, int failure, bool knownBinary = false)
        {
            int live = Math.Max(1, ReceiveGuardLiveRegisters);
            if (knownBinary)
            {
                owner.Op(StartBinaryMatchKnown, AtomTag, owner.Intern("no_fail"));
                owner.Operand(BeamWire.UnsignedTag, live);
                owner.Operand(XRegisterTag, 0);
            }
            else
            {
                owner.Op(StartBinaryMatch, LabelTag, failure);
                owner.Operand(XRegisterTag, 0);
                owner.Operand(BeamWire.UnsignedTag, live);
            }

            owner.Operand(XRegisterTag, context);
        }

        private void EmitBitMatchHeader(
            int context,
            int failure,
            int count,
            int width,
            int? tailUnit
        )
        {
            owner.Op(BinaryMatch, LabelTag, failure);
            owner.Operand(XRegisterTag, context);
            owner.instructions.WriteByte(ExtendedListOperand);
            owner.Operand(BeamWire.UnsignedTag, count);
            owner.Operand(AtomTag, owner.Intern(tailUnit is null ? EnsureExactly : EnsureAtLeast));
            owner.Operand(BeamWire.UnsignedTag, width);
            if (tailUnit is int unit)
            {
                owner.Operand(BeamWire.UnsignedTag, unit);
            }
        }

        private void EmitBitSegment(
            BitSegment segment,
            int size,
            int live,
            int destinationTag,
            int destination
        )
        {
            var flags = new List<Term>();
            if (segment.Type == BitSegmentTypes.Integer)
            {
                if (segment.Signed)
                {
                    flags.Add(Term.A(SignedBits));
                }
                if (segment.Endian != BitByteOrders.Big)
                {
                    flags.Add(Term.A(segment.Endian));
                }
            }

            owner.Operand(AtomTag, owner.Intern(segment.Type));
            owner.Operand(BeamWire.UnsignedTag, live);
            owner.LiteralOperand(Cons.From(flags));
            owner.Operand(BeamWire.UnsignedTag, size);
            owner.Operand(BeamWire.UnsignedTag, segment.Unit);
            owner.Operand(destinationTag, destination);
        }
    }
}
