using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private void EmitSelectedLinearRow(SelectedLinearRow plan, int width, int[] saved)
        {
            var at = location;
            for (int index = 0; index < plan.Stages.Count; index++)
            {
                var stage = plan.Stages[index];
                bool entry = index == 0;
                var args = stage.Arguments;
                if (stage.Call is not { } call)
                {
                    EmitOwnedRecordHeap(args.Length + 1, stage.Incoming!.Last == index ? 1 : 0);
                    EmitSelectedLinearTuple(args, 0, false);
                    owner.EmitFrameReturn(plan.Width);

                    return;
                }

                var retired = plan.Values.Where(v => v.Last == index && v.Slot >= 0 && v != stage.Incoming
                    && v.Slot != stage.Incoming?.Slot).Select(v => v.Slot).Order().ToArray();

                if (plan.Forks.TryGetValue(index, out var fork))
                {
                    int alternate = Label();
                    int merge = Label();
                    owner.EmitClosureAllocation(fork.Captures.Count, 0, 1);
                    EmitStackBoundClosure(fork.Closure, fork.Captures.ToDictionary(pair => pair.Key, pair => pair.Value.Slot), 0);
                    owner.Op(ExactEqualTest, LabelTag, alternate);
                    owner.Operand(YRegisterTag, fork.Selector.Slot);
                    owner.LiteralOperand(fork.Key);
                    EmitSelectedLinearList(
                        fork.First,
                        1,
                        false,
                        [0]
                    );
                    JumpTo(merge);
                    Mark(alternate);
                    EmitSelectedLinearList(
                        fork.Second,
                        1,
                        false,
                        [0]
                    );
                    Mark(merge);
                    if (retired.Length > 0)
                    {
                        owner.EmitSlotKills(retired);
                    }
                }
                else
                {
                    for (int part = 0; part < stage.Children.Count; part++)
                    {
                        var child = stage.Children[part];
                        owner.Op(GetTupleElement, XRegisterTag, 0);
                        owner.Operand(BeamWire.UnsignedTag, part);
                        owner.Operand(child.Slot >= 0 ? YRegisterTag : XRegisterTag,
                            child.Slot >= 0 ? child.Slot : child.Register);
                    }

                    int constructed = Array.FindIndex(args, arg => arg.Fields is not null);
                    if (constructed >= 0)
                    {
                        var live = args.Where(arg => arg.Value is { } v && (entry || v.Slot < 0))
                            .Select(arg => arg.Value!.Register).ToHashSet();
                        EmitSelectedLinearList(
                            args[constructed],
                            constructed,
                            entry,
                            live
                        );
                    }

                    EmitSelectedLinearMoves(stage, entry, retired);
                    if (entry)
                    {
                        int[] unused = saved.Select((register, ordinal) => (register, ordinal))
                            .Where(pair => plan.Values[pair.register].Last <= 0)
                            .Select(pair => width - pair.ordinal - 1).Order().ToArray();
                        if (unused.Length > 0)
                        {
                            owner.EmitSlotKills(unused);
                        }
                        if (plan.Width < width)
                        {
                            EmitRangeTrim(width - plan.Width, plan.Width);
                        }
                    }
                }
                at = EmitBranchCall(call, at);
            }
        }

        private void EmitSelectedLinearTuple(LinearOperand[] tuple, int destination, bool entry)
        {
            owner.EmitTupleHeader(XRegisterTag, tuple.Length, destination);
            foreach (var field in tuple)
            {
                if (field.Value is { } value)
                {
                    if (entry || value.Slot < 0)
                    {
                        owner.Operand(XRegisterTag, value.Register);
                    }
                    else
                    {
                        owner.Operand(YRegisterTag, value.Slot);
                    }
                }
                else
                {
                    owner.LiteralOperand(field.Literal!);
                }
            }
        }

        private void EmitSelectedLinearList(
            LinearOperand list,
            int destination,
            bool entry,
            HashSet<int> live
        )
        {
            var items = list.Fields!;
            foreach (var field in items.SelectMany(item => item.Fields!))
            {
                if (field.Value is { } v && (entry || v.Slot < 0))
                {
                    live.Add(v.Register);
                }
            }

            EmitOwnedRecordHeap(list.Words, live.Count == 0 ? 0 : live.Max() + 1);
            int suffix = -1;
            for (int i = items.Length - 1; i >= 0; i--)
            {
                var fields = items[i].Fields!;
                foreach (var field in fields)
                {
                    if (field.Value is { } v && (entry || v.Slot < 0))
                    {
                        live.Remove(v.Register);
                    }
                }

                int scratch = 0;
                while (live.Contains(scratch) || suffix == scratch)
                {
                    scratch++;
                }
                EmitSelectedLinearTuple(fields, scratch, entry);
                owner.Op(PutList, XRegisterTag, scratch);
                if (suffix >= 0)
                {
                    owner.Operand(XRegisterTag, suffix);
                }
                else
                {
                    owner.LiteralOperand(list.Tail!);
                }
                suffix = i == 0 ? destination : scratch;
                owner.Operand(XRegisterTag, suffix);
            }
        }

        private void EmitSelectedLinearMoves(LinearStage stage, bool entry, int[] retired)
        {
            var x = new List<(int Destination, int Source)>();
            var y = new List<(int Destination, int Source)>();
            var literals = new List<(int Destination, Term Value)>();
            var args = stage.Arguments;
            int saved = stage.Incoming?.Slot ?? -1;
            int old = -1;
            for (int i = 0; i < args.Length; i++)
            {
                if (args[i].Literal is { } literal)
                {
                    literals.Add((i, literal));
                }
                else if (args[i].Value is { } value)
                {
                    if (entry || value == stage.Incoming || value.Slot < 0)
                    {
                        if (value.Register != i)
                        {
                            x.Add((i, value.Register));
                        }
                    }
                    else if (value.Slot == saved)
                    {
                        old = i;
                    }
                    else
                    {
                        y.Add((i, value.Slot));
                    }
                }
            }

            if (old == 0)
            {
                owner.Op(Swap, YRegisterTag, saved);
                owner.Operand(XRegisterTag, 0);

                return;
            }

            // A literal destination can serve as a temporary receiver until
            // all uses of the incoming X0 have moved to their final homes.
            if (saved >= 0 && literals.Count > 0 && y is [(0, var receiver), ..])
            {
                int scratch = literals[0].Destination;
                bool defer = old > 0 || retired.Length != 0;
                if (!defer)
                {
                    SaveOutgoingX(0, saved);
                }
                if (old > 0 && old < scratch)
                {
                    ReloadOutgoingY(saved, old);
                }
                ReloadOutgoingY(receiver, scratch);
                if (old > scratch)
                {
                    ReloadOutgoingY(saved, old);
                }
                if (defer)
                {
                    SaveOutgoingX(0, saved);
                }
                foreach (var (destination, source) in y.Skip(1).OrderBy(pair => pair.Source))
                {
                    ReloadOutgoingY(source, destination);
                }
                foreach (var (destination, source) in x)
                {
                    owner.MoveRegister(
                        XRegisterTag,
                        source,
                        XRegisterTag,
                        destination
                    );
                }
                foreach (var literal in literals.Skip(1).Reverse())
                {
                    owner.EmitConstant(literal.Value, literal.Destination);
                }
                owner.MoveToX0(XRegisterTag, scratch);
                owner.EmitConstant(literals[0].Value, scratch);
                if (retired.Length > 0)
                {
                    owner.EmitSlotKills(retired);
                }

                return;
            }

            if (old > 0)
            {
                ReloadOutgoingY(saved, old);
            }
            if (saved >= 0)
            {
                SaveOutgoingX(0, saved);
            }
            owner.EmitOrderedTailMoves(
                x,
                literals,
                y,
                retired
            );
        }
    }
}
