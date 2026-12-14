using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        // Plan the reduction before allocating any labels. Every source operand
        // must be a value-stack member or a total constructor of such members.
        private Action<int>? PlanStackArguments(
            StackReduction plan,
            bool states,
            bool values,
            bool expanded = false
        )
        {
            if (ReadStackArgumentStages(plan) is not
                { Producer: { DynamicRemote: false, Arguments.Count: > 0 and < ReductionArgumentCount } invoke } stages
                || invoke.Arguments.Count == 1 && (plan.Values.Length < 2 || invoke.Arguments[0] is not Expr.List { Items: [Expr.Variable], Tail: Expr.Variable }))
            {
                return null;
            }

            if (invoke is { Function: AutoImportNames.Setelement, Arguments.Count: 3 }
                && owner.ResolvesErlangBif(invoke))
            {
                invoke = invoke with
                {
                    Module = ErlangModuleNames.Module
                };
            }
            else if (!BindActionCall(ref invoke) || invoke.Module is null && !HasOrdinaryClosedTryTarget(invoke))
            {
                return null;
            }

            int last = plan.Values.Length - 1;
            int[] preferred = new int[plan.Values.Length];
            Array.Fill(preferred, -1);
            for (int i = 0; i < invoke.Arguments.Count; i++)
            {
                if (!Scan(invoke.Arguments[i], i))
                {
                    return null;
                }
            }

            var held = plan.Values.Select(item => stages.Saved.GetValueOrDefault(item.Name)).ToArray();
            if (held.Where((slot, i) => slot != 0 && preferred[i] >= 0).Any())
            {
                return null;
            }

            // X3 must survive the entire failed pattern. After the state prefix
            // has been checked, X2 may hold either a captured head or the cursor.
            List<(int From, int Head, int Tail)> reads = [];
            int[] registers = new int[plan.Values.Length];
            int live = ReductionArgumentCount;
            int input = 3;
            HashSet<int> occupied = [];
            for (int i = 0; i < last; i++)
            {
                bool used = preferred[i] >= 0 || held[i] != 0;
                int next = i == 0 ? used ? live++ : 2 : input;
                int head = !used ? -1 : i == 0 ? 2 : live++;
                if (used)
                {
                    if (held[i] == 0)
                    {
                        occupied.Add(head);
                    }

                    registers[i] = head;
                }

                reads.Add((input, head, next));
                input = next;
            }

            int peak = 0;
            if (preferred[last] >= 0)
            {
                registers[last] = Take(preferred[last]);
            }

            List<Action> builders = [];
            List<(int Destination, int Source)> copies = [];
            List<(int Destination, Term Value)> constants = [];
            int words = 0;
            // The list depending on the popped heads precedes a deferred
            // record constructor. Keep its result in the first free register
            // until the next construction would overwrite that value.
            bool rematerialize = invoke.Arguments is [Expr.RecordConstruction { Fields.Count: 0 }, Expr.List];
            int first = stages.FirstArgument;
            if (rematerialize || expanded && invoke.Arguments.Any(arg => arg is Expr.RecordConstruction))
            {
                first = Array.FindIndex(invoke.Arguments.ToArray(), arg => arg is Expr.List
                    && LocalFunctionEntries.Walk(arg).Any(node => node is Expr.Variable));
            }

            foreach (int i in Enumerable.Range(0, invoke.Arguments.Count).OrderBy(index => index != first))
            {
                bool temporary = i == first && first > 0 && (expanded || rematerialize) && !occupied.Contains(0);
                var value = Build(invoke.Arguments[i], temporary ? 0 : i);
                if (rematerialize && temporary && value.Register == 0 && !occupied.Contains(i))
                {
                    builders.Add(() => owner.MoveRegister(
                        XRegisterTag,
                        0,
                        XRegisterTag,
                        i
                    ));
                    occupied.Remove(0);
                    occupied.Add(i);
                    continue;
                }

                if (value.Constant is { } literal)
                {
                    constants.Add((i, literal));
                }
                else if (value.Register != i)
                {
                    copies.Add((i, value.Register));
                }
            }

            if (live >= FirstReservedXRegister || peak >= FirstReservedXRegister)
            {
                return null;
            }

            return failure =>
            {
                for (int i = 0; i < last; i++)
                {
                    var read = reads[i];
                    if (i > 0 || !values)
                    {
                        owner.EmitNonemptyList(read.From, failure);
                    }

                    if (read.Head < 0)
                    {
                        owner.Op(GetTail, XRegisterTag, read.From);
                        owner.Operand(XRegisterTag, read.Tail);
                    }
                    else
                    {
                        owner.EmitListParts(
                            read.From,
                            XRegisterTag,
                            read.Head,
                            XRegisterTag,
                            read.Tail
                        );
                    }
                }

                if (last > 0 || !values)
                {
                    owner.EmitNonemptyList(input, failure);
                }

                int extra = stages.Saved.Count;
                int frame = ReductionArgumentCount - 1 + extra;
                EmitFrameAllocation(live, frame, words);
                for (int i = last - 1; i >= 0; i--)
                {
                    if (held[i] != 0)
                    {
                        SaveOutgoingX(registers[i], held[i]);
                    }
                }

                int cursor = last == 0 ? frame - 2 : 1 + extra;
                if (last != 0)
                {
                    SaveOutgoingX(0, cursor);
                }

                Transfer(true, extra);
                if (held[last] != 0)
                {
                    owner.EmitListParts(
                        input,
                        YRegisterTag,
                        held[last],
                        YRegisterTag,
                        0
                    );
                }
                else if (preferred[last] >= 0)
                {
                    owner.EmitListParts(
                        input,
                        XRegisterTag,
                        registers[last],
                        YRegisterTag,
                        0
                    );
                }
                else
                {
                    owner.Op(GetTail, XRegisterTag, input);
                    owner.Operand(YRegisterTag, 0);
                }

                foreach (var build in builders)
                {
                    build();
                }

                owner.EmitOrderedTailMoves(copies, constants);
                var produced = EmitBranchCall(invoke, location);
                int heap = stages.Construct?.Constructions.Sum(item => item.HeapWords) ?? 0;
                if (stages.Consumer is null)
                {
                    heap += ConsHeapWords;
                }

                if (heap != 0)
                {
                    EmitOwnedRecordHeap(heap, 1);
                }
                if (stages.Destination > 0)
                {
                    owner.MoveRegister(
                        XRegisterTag,
                        0,
                        XRegisterTag,
                        stages.Destination
                    );
                }
                if (stages.Construct is { } product)
                {
                    EmitCallArgumentConstructions(product, -1, heapChecked: true);
                }

                if (stages.Consumer is { } consume)
                {
                    if (extra > 0)
                    {
                        owner.MoveRegister(
                            YRegisterTag,
                            0,
                            YRegisterTag,
                            extra
                        );
                        frame -= extra;
                        cursor -= extra;
                        EmitRangeTrim(extra, frame);
                        extra = 0;
                    }

                    EmitBranchCall(consume, produced);
                    EmitOwnedRecordHeap(ConsHeapWords, 1);
                }
                owner.Op(PutList, XRegisterTag, 0);
                owner.Operand(YRegisterTag, 0);
                owner.Operand(XRegisterTag, 3);
                EmitStackHead(
                    (Expr.Call)plan.Target.Arguments[0],
                    cursor,
                    last == 0 && states,
                    true,
                    YRegisterTag
                );
                if (last != 0)
                {
                    ReloadOutgoingY(cursor, 2);
                }

                Transfer(false, extra);
                EmitProtectedProjectionTail(plan.Target, frame, location);
            };

            void Transfer(bool saving, int extra)
            {
                int slot = (last == 0 ? 1 : 2) + extra;
                for (int x = ReductionArgumentCount - 1; x > 0; x--)
                {
                    if (x == 3 || x == 2 && last != 0)
                    {
                        continue;
                    }

                    if (saving)
                    {
                        SaveOutgoingX(x, slot++);
                    }
                    else
                    {
                        ReloadOutgoingY(slot++, x);
                    }
                }
            }

            bool Scan(Expr item, int destination)
            {
                if (item is Expr.Variable variable)
                {
                    int index = Array.FindIndex(plan.Values, head => head.Name == variable.Name);
                    if (index < 0 || preferred[index] >= 0)
                    {
                        return false;
                    }

                    preferred[index] = destination;

                    return true;
                }

                if (item is Expr.RecordConstruction record)
                {
                    return record.Wildcard is null && RecordExpressions.Create(record).Items.All(field => Scan(field, 0));
                }
                if (TryFoldSourceConstant(item, out _))
                {
                    return true;
                }

                return item switch
                {
                    Expr.Tuple tuple => tuple.Items.All(field => Scan(field, 0)),
                    Expr.List { Items.Count: > 0 } list => list.Items.All(field => Scan(field, 0))
                        && (list.Tail is null || Scan(list.Tail, 0)),
                    _ => false
                };
            }

            int Take(int preferredRegister)
            {
                int register = preferredRegister;
                if (occupied.Contains(register))
                {
                    register = 0;
                    while (occupied.Contains(register))
                    {
                        register++;
                    }
                }

                occupied.Add(register);
                peak = Math.Max(peak, register);

                return register;
            }

            (int Register, Term? Constant) Build(Expr item, int destination)
            {
                if (item is Expr.Variable variable)
                {
                    int position = Array.FindIndex(plan.Values, head => head.Name == variable.Name);

                    return (registers[position], null);
                }

                if (item is Expr.RecordConstruction record)
                {
                    item = RecordExpressions.Create(record);
                }
                else if (TryFoldSourceConstant(item, out var literal))
                {
                    return (-1, literal);
                }

                if (item is Expr.Tuple tuple)
                {
                    var fields = tuple.Items.Select(field => Build(field, destination)).ToArray();
                    foreach (var field in fields)
                    {
                        occupied.Remove(field.Register);
                    }

                    int target = Take(destination);
                    words += fields.Length + 1;
                    builders.Add(() =>
                    {
                        owner.EmitTupleHeader(XRegisterTag, fields.Length, target);
                        foreach (var field in fields)
                        {
                            EmitOperand(field);
                        }
                    });

                    return (target, null);
                }

                var list = (Expr.List)item;
                (int Register, Term? Constant) tail = list.Tail is null ? (-1, Nil.Value) : Build(list.Tail, destination);
                foreach (var field in list.Items.Reverse())
                {
                    var head = Build(field, destination);
                    var suffix = tail;
                    occupied.Remove(head.Register);
                    occupied.Remove(suffix.Register);
                    int target = Take(destination);
                    words += ConsHeapWords;
                    builders.Add(() =>
                    {
                        owner.instructions.WriteByte(PutList);
                        EmitOperand(head);
                        EmitOperand(suffix);
                        owner.Operand(XRegisterTag, target);
                    });
                    tail = (target, null);
                }

                return tail;
            }

            void EmitOperand((int Register, Term? Constant) value)
            {
                if (value.Constant is { } literal)
                {
                    owner.LiteralOperand(literal);
                }
                else
                {
                    owner.Operand(XRegisterTag, value.Register);
                }
            }
        }
    }
}
