using static Erlang.Compiler.BeamEmissionFormat;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private sealed partial class GeneralEmitter
    {
        private bool TryEmitDictionarySnapshot(FunctionDefinition function)
        {
            if (recursiveClosure is not null || !CanUseEntryTypeFacts() || function.Clauses is not [
                {
                    Guard: null, Patterns.Count: 0,
                    Body: Expr.Sequence { Items: [_, .., Expr.Tuple { Items: [Expr.Literal tag, Expr.List { Tail: null } output] }] } steps
                }
            ] || output.Items.Count != steps.Items.Count - 1 || output.Items.Count >= FirstReservedXRegister - 1)
            {
                return false;
            }

            var names = new HashSet<string>(StringComparer.Ordinal);
            var entries = new List<(Atom Name, Atom Key)>();
            for (int i = 0; i < output.Items.Count; i++)
            {
                if (steps.Items[i] is not Expr.Match
                    {
                        Pattern: Erlang.Pattern.Variable binding,
                        Value: Expr.Tuple
                        {
                            Items: [
                            Expr.Literal { Value: Atom name },
                            Expr.Call
                            {
                                DynamicRemote: false, Function: AutoImportNames.Get, Arguments: [Expr.Literal { Value: Atom key }]
                            } get
                        ]
                        }
                    } || !owner.ResolvesErlangBif(get) || !BindOnce(names, binding)
                    || output.Items[i] is not Expr.Variable returned || returned.Name != binding.Name)
                {
                    return false;
                }

                entries.Add((name, key));
            }

            var remaining = entries.GroupBy(item => item.Key).ToDictionary(group => group.Key, group => group.Count());
            var active = new Dictionary<Atom, int>();
            int next = 0;
            var registers = new int[entries.Count];
            EmitOwnedRecordHeap(entries.Count * (3 + ConsHeapWords) + 3, 0);
            for (int i = 0; i < entries.Count; i++)
            {
                var (name, key) = entries[i];
                if (!active.TryGetValue(key, out int register))
                {
                    register = next++;
                    owner.EmitDictionaryLookup(register, key);
                    active[key] = register;
                }
                int tuple = --remaining[key] == 0 ? register : next++;
                owner.EmitTupleHeader(XRegisterTag, 2, tuple);
                owner.LiteralOperand(name);
                owner.Operand(XRegisterTag, register);
                registers[i] = tuple;
            }

            int? tail = null;
            for (int i = registers.Length - 1; i >= 0; i--)
            {
                int destination = i == 0 ? 0 : Math.Min(registers[i], tail ?? registers[i]);
                EmitBranchCons(() => owner.Operand(XRegisterTag, registers[i]), tail, destination);
                tail = destination;
            }
            owner.EmitTupleHeader(XRegisterTag, 2);
            owner.LiteralOperand(tag.Value);
            owner.Operand(XRegisterTag, 0);
            owner.instructions.WriteByte(Return);

            return true;
        }

        private bool TryEmitTaggedDictionaryWriter(FunctionDefinition function)
        {
            if (recursiveClosure is { SelfName: not null } or { GuardFailure: not null } or { CaptureCount: > 0 }
                || !CanUseEntryTypeFacts() || function.Clauses.Count < 3)
            {
                return false;
            }

            var actions = new SortedDictionary<Atom, (Expr.Call Target, Term Slot)>(AtomDispatchOrder);
            foreach (var row in function.Clauses)
            {
                if (row is not
                    {
                        Guard: null,
                        Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Variable value] }],
                        Body: Expr.Call
                        {
                            DynamicRemote: false, Function: AutoImportNames.Put, Arguments: [Expr.Literal key, Expr.Variable input]
                        } call
                    } || !owner.ResolvesErlangBif(call) || IsWildcard(value) || value.Name != input.Name
                    || !actions.TryAdd(tag, (call, key.Value)))
                {
                    return false;
                }
            }

            int info = owner.nextLabel - 2;
            var rows = actions.Reverse().Select(item => (item.Key, item.Value, Label: Label())).ToArray();
            EmitTupleArityGuard(0, 2, info);
            owner.EmitTuplePart(0, 0, 1);
            owner.EmitTuplePart(0, 1, 2);
            EmitAtomMatrixSelection(1, info, rows.Reverse().Select(row => (row.Key, row.Label)));
            foreach (var (_, item, block) in rows)
            {
                Mark(block);
                owner.MoveRegister(
                    XRegisterTag,
                    2,
                    XRegisterTag,
                    1
                );
                owner.EmitConstant(item.Slot, 0);
                EmitRegisterTailTarget(item.Target with { Module = ErlangModuleNames.Module }, 2, location);
            }

            return true;
        }

        private bool TryEmitCaughtPidTuple(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || function.Clauses is not [
                {
                    Guard: null, Patterns: [var nil], Body: Expr.Case
                    {
                        Value: Expr.Catch { Operand: Expr.Call call },
                        Clauses: [
                        {
                            Patterns: [Erlang.Pattern.Variable receiver], Guard: Expr.Call gate,
                            Body: Expr.Tuple { Items: [Expr.Literal prefix, _, ..] } reply
                        },
                        { Guard: null, Patterns: [var ignored], Body: var failure }
                        ]
                    }
                }
            ] || !IsEmptyListPattern(nil) || !IsEffectWildcard(ignored) || IsWildcard(receiver)
                || !IsDirectStateBif(gate, AutoImportNames.IsPid, receiver.Name)
                || reply.Items.Skip(1).Any(item => item is not Expr.Variable variable || variable.Name != receiver.Name)
                || !AttributeLiteral.TryNormalizeConstant(failure, out var fallback) || ReadEntryCall(call, []) is not { } plan)
            {
                return false;
            }

            int info = owner.nextLabel - 2;
            int caught = Label();
            int invalid = Label();
            owner.EmitNilTest(XRegisterTag, 0, info);
            EmitFrameAllocation(0, 1);
            owner.Op(CatchEnter, YRegisterTag, 0);
            owner.Operand(LabelTag, caught);
            EmitEntryCall(plan);
            Mark(caught);
            owner.Op(CatchEnd, YRegisterTag, 0);
            owner.Op(IsPid, LabelTag, invalid);
            owner.Operand(XRegisterTag, 0);
            EmitOwnedRecordHeap(reply.Items.Count + 1, 1);
            owner.EmitTupleHeader(XRegisterTag, reply.Items.Count);
            owner.LiteralOperand(prefix.Value);
            for (int i = 1; i < reply.Items.Count; i++)
            {
                owner.Operand(XRegisterTag, 0);
            }
            owner.EmitFrameReturn(1);
            Mark(invalid);
            owner.EmitConstant(fallback, 0);
            owner.EmitFrameReturn(1);

            return true;
        }

        private bool TryEmitDiscardedProtectedCall(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable, Erlang.Pattern.Variable input],
                    Body: Expr.Sequence
                    {
                        Items: [
                        Expr.Catch { Operand: Expr.Call { Arguments: [Expr.Variable arg, Expr.Literal option] } apply },
                        Expr.Literal reply
                    ]
                    }
                } row
            ] || !HasUnconditionalParameters(row) || input.Name != arg.Name || IsWildcard(input)
                || !TryResolveOrdinaryCallTarget(apply, out var target))
            {
                return false;
            }

            int handler = Label();
            int done = Label();
            EmitFrameAllocation(2, 1);
            owner.Op(TryEnter, YRegisterTag, 0);
            owner.Operand(LabelTag, handler);
            owner.MoveToX0(XRegisterTag, 1);
            owner.EmitConstant(option.Value, 1);
            EmitBranchCall(apply with { Module = target }, location);
            owner.Op(TryEnd, YRegisterTag, 0);
            JumpTo(done);
            Mark(handler);
            owner.Op(TryCase, YRegisterTag, 0);
            Mark(done);
            owner.EmitConstant(reply.Value, 0);
            owner.EmitFrameReturn(1);

            return true;
        }

        private bool TryEmitUnwrappedProduct(FunctionDefinition function)
        {
            if (!CanUseEntryTypeFacts() || recursiveClosure is not null || function.Clauses is not [
                {
                    Guard: null, Patterns: [Erlang.Pattern.Variable input],
                    Body: Expr.Case
                    {
                        Value: var expression, Clauses: [
                        {
                            Guard: null,
                            Patterns: [Erlang.Pattern.Tuple { Items: [Erlang.Pattern.Literal { Value: Atom tag }, Erlang.Pattern.Tuple tuple] }],
                            Body: Expr.Tuple result
                        },
                        { Guard: null, Patterns: [var other], Body: Expr.Literal fallback }
                        ]
                    }
                }
            ] || ReadProjectionChain(expression, input.Name) is not { Length: > 0 } calls || !IsEffectWildcard(other)
                || IsWildcard(input) || tuple.Items.Count != result.Items.Count)
            {
                return false;
            }

            var slots = new HashSet<string>(StringComparer.Ordinal) { input.Name };
            for (int i = 0; i < tuple.Items.Count; i++)
            {
                if (tuple.Items[i] is not Erlang.Pattern.Variable field || !BindOnce(slots, field)
                    || result.Items[i] is not Expr.Variable value || value.Name != field.Name)
                {
                    return false;
                }
            }

            int reject = Label();
            EmitFrameAllocation(1, 0);
            EmitProjectionChain(calls);
            owner.EmitRecordTest(
                reject,
                XRegisterTag,
                0,
                tag,
                2
            );
            owner.EmitTuplePart(0, 1, 0);
            EmitTupleArityGuard(0, tuple.Items.Count, reject);
            owner.EmitFrameReturn(0);
            Mark(reject);
            owner.EmitConstant(fallback.Value, 0);
            owner.EmitFrameReturn(0);

            return true;
        }
    }
}
