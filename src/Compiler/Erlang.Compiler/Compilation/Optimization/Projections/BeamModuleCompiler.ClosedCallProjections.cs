// SPDX-License-Identifier: Apache-2.0
// Bounded lowering of OTP-29.1.1 beam_ssa_pre_codegen:find_yregs/copy_retval,
// beam_ssa_opt:ssa_opt_sink and beam_ssa_codegen:prefer_xregs.
using static Erlang.Compiler.BeamEmissionFormat;
using P = Erlang.BeamOperandParameters;

namespace Erlang.Compiler;

internal sealed partial class BeamModuleCompiler
{
    private ReadOnlyMemory<byte> ScheduleClosedCallProjections(ReadOnlyMemory<byte> code, ref int labelCount)
    {
        if (ModuleOptimizationDisabled || !SsaTypeInferenceEnabled || OnLoadFunction is not null
            || !code.Span.Contains(InitYRegisters) && !code.Span.Contains(TryEnter)
            || DecodeLateAtomicProjectionSlots(code, labelCount) is not { Body: var body })
        {
            return code;
        }

        using var output = new MemoryStream();
        var incoming = new Dictionary<int, (int First, int Last)>();
        for (int i = 0; i < body.Count; i++)
        {
            foreach (var value in body[i].Operands)
            {
                if (value.Kind == P.Label)
                {
                    int key = (int)value.Value;
                    incoming[key] = (incoming.TryGetValue(key, out var old) ? old.First : i, i);
                }
            }
        }

        int copied = 0;
        int removed = 0;
        int start = 0;
        int end = 0;
        var x0 = new BeamOperand(P.X, 0);
        var x1 = new BeamOperand(P.X, 1);
        var x2 = new BeamOperand(P.X, 2);
        var x3 = new BeamOperand(P.X, 3);
        var y0 = new BeamOperand(P.Y, 0);
        var y1 = new BeamOperand(P.Y, 1);
        var y2 = new BeamOperand(P.Y, 2);
        var y3 = new BeamOperand(P.Y, 3);
        var nil = new BeamOperand(P.Atom, 0);
        for (int index = 1; index + 2 < body.Count; index++)
        {
            if (body[index - 1] is not { Definition.Opcode: FunctionInfo, Operands: [_, _, { Value.IsOne: true }] }
                || body[index].Definition.Opcode != Label)
            {
                continue;
            }

            start = index + 1;
            end = start;
            while (end < body.Count && body[end].Definition.Opcode is not (FunctionInfo or EndCode))
            {
                end++;
            }

            if (end == body.Count)
            {
                return code;
            }

            if (body[end].Definition.Opcode == FunctionInfo)
            {
                while (end > start && body[end - 1].Definition.Opcode == Line)
                {
                    end--;
                }

                if (end <= start || body[--end].Definition.Opcode != Label)
                {
                    continue;
                }
            }

            if (end - start < 12 || Enumerable.Range(start, end - start).Any(i =>
                    body[i].Definition.Opcode is DebugLine or ExecutableLine))
            {
                continue;
            }

            if (Enumerable.Range(start, end - start).Any(i =>
                    body[i].Definition.Opcode == Label
                    && incoming.TryGetValue((int)body[i].Operands[0].Value, out var edges)
                    && (edges.First < start || edges.Last >= end)))
            {
                continue;
            }

            if (PromotePrefix() || SinkProjection() || SaveProtectedResult())
            {
                copied = body[end].Offset;
            }

            index = end - 1;
        }

        if (copied == 0)
        {
            return code;
        }

        output.Write(code.Span[copied..]);
        if (RenumberOutlinedMapCaseLabels(output.ToArray(), labelCount, labelCount - removed) is not { } bytes)
        {
            return code;
        }

        labelCount -= removed;

        return RebuildLineTable(bytes, labelCount);

        BeamInstruction At(int i) => body[start + i];

        BeamOperand Arg(int i, int n) => At(i).Operands[n];

        static BeamOperand U(int n) => new(P.Unsigned, n);

        static BeamOperand Count(int n) => new(P.Count, n);

        static bool Constant(BeamOperand a) => a.Kind is P.Atom or P.Nil or P.LiteralValue or P.Integer;

        bool Is(int i, byte op, params BeamOperand?[] pattern) =>
            start + i < end && At(i).Definition.Opcode == op && At(i).Operands.Count == pattern.Length
            && pattern.Select((p, n) => p is null || p == Arg(i, n)).All(ok => ok);

        bool Target(int i, BeamOperand label) =>
            At(i).Definition.Opcode == Label && Arg(i, 0).Value == label.Value;

        void Begin() => output.Write(code.Span[copied..body[start].Offset]);

        void Copy(int i, int limit) => output.Write(code.Span[At(i).Offset..At(limit).Offset]);

        void Emit(byte op, params BeamOperand[] args)
        {
            output.WriteByte(op);
            foreach (var arg in args)
            {
                if (arg.Kind == P.Y)
                {
                    WriteRegister(output, arg);
                }
                else
                {
                    WriteMapJoinOperand(output, arg);
                }
            }
        }

        // A call kills X. Only the input survives it. The match never kills X0,
        // so both outgoing list constructors can use the final argument register.
        bool PromotePrefix()
        {
            if (!Is(
                0,
                Allocate,
                U(4),
                U(1)
            ) || !Is(
                1,
                InitYRegisters,
                Count(3),
                y0,
                y1,
                y2
            )
                || !Is(
                    2,
                    Move,
                    x0,
                    y3
                ) || At(3).Definition.Opcode != Line
                || !Is(
                    4,
                    ExternalCall,
                    U(1),
                    null
                ) || !Is(
                    5,
                    Move,
                    x0,
                    y2
                )
                || !Is(
                    6,
                    IsNonemptyList,
                    null,
                    y2
                ))
            {
                return false;
            }

            if (At(7).Definition.Opcode is not (GetHead or GetList) || Arg(7, 1) != y0 && Arg(7, 1) != y1)
            {
                return false;
            }

            var head = Arg(7, 1);
            var rest = head == y0 ? y1 : y0;
            var miss = Arg(6, 0);
            int stop = 6;
            while (start + stop + 3 < end)
            {
                var input = stop == 6 ? y2 : rest;
                if (!Is(
                    stop,
                    IsNonemptyList,
                    miss,
                    input
                )
                    || !Is(
                        stop + 2,
                        ExactEqualTest,
                        miss,
                        head,
                        null
                    ) || !Constant(Arg(stop + 2, 2)))
                {
                    return false;
                }

                if (Is(
                    stop + 1,
                    GetHead,
                    input,
                    head
                ))
                {
                    break;
                }

                if (!Is(
                    stop + 1,
                    GetList,
                    input,
                    head,
                    rest
                ))
                {
                    return false;
                }

                stop += 3;
            }

            int arm = stop + 3;
            if (!Is(
                stop + 1,
                GetHead,
                stop == 6 ? y2 : rest,
                head
            ) || start + arm + 12 != end || !Is(
                arm,
                TestHeap,
                U(ConsHeapWords),
                U(0)
            )
                || !Is(
                    arm + 1,
                    PutList,
                    y3,
                    null,
                    x1
                ) || Arg(arm + 1, 1).Kind != P.Nil
                || !Tail(arm + 2) || !Target(arm + 5, miss)
                || !Is(
                    arm + 6,
                    TestHeap,
                    U(2 * ConsHeapWords),
                    U(0)
                )
                || !Is(
                    arm + 7,
                    PutList,
                    y3,
                    Arg(arm + 1, 1),
                    x0
                )
                || !Is(
                    arm + 8,
                    PutList,
                    y2,
                    x0,
                    x1
                ) || !Tail(arm + 9))
            {
                return false;
            }

            Begin();
            Emit(Allocate, U(1), U(1));
            Emit(Move, x0, y0);
            Copy(3, 5);
            for (int i = 6; i <= stop; i += 3)
            {
                var input = i == 6 ? x0 : x2;
                Emit(IsNonemptyList, miss, input);
                if (i == stop)
                {
                    Emit(GetHead, input, x1);
                }
                else
                {
                    Emit(
                        GetList,
                        input,
                        x1,
                        x2
                    );
                }

                Emit(
                    ExactEqualTest,
                    miss,
                    x1,
                    Arg(i + 2, 2).Kind == P.Nil ? nil : Arg(i + 2, 2)
                );
            }

            Construct(arm + 2, false);
            Copy(arm + 5, arm + 6);
            Construct(arm + 9, true);

            return true;

            bool Tail(int i) => Is(
                i,
                Move,
                null,
                x0
            ) && Constant(Arg(i, 0))
                && At(i + 1).Definition.Opcode == Line && Is(
                    i + 2,
                    TailExternalCallWithFrame,
                    U(2),
                    null,
                    U(4)
                );

            void Construct(int i, bool keep)
            {
                Emit(TestHeap, U((keep ? 2 : 1) * ConsHeapWords), U(keep ? 1 : 0));
                Emit(
                    PutList,
                    y0,
                    nil,
                    x1
                );
                if (keep)
                {
                    Emit(
                        PutList,
                        x0,
                        x1,
                        x1
                    );
                }

                Copy(i, i + 2);
                Emit(
                    TailExternalCallWithFrame,
                    U(2),
                    Arg(i + 2, 1),
                    U(1)
                );
            }
        }

        // Split a fresh pair tested immediately, sink its first field's source
        // projection past the nullary call, and coalesce the two phi inputs.
        bool SinkProjection()
        {
            if (end - start < 32 || !Is(
                0,
                Allocate,
                U(4),
                U(1)
            )
                || !Is(
                    1,
                    InitYRegisters,
                    Count(4),
                    y0,
                    y1,
                    y2,
                    y3
                )
                || At(2).Definition.Opcode != Line || !Is(
                    3,
                    LocalCall,
                    U(1),
                    null
                )
                || !Is(
                    4,
                    IsTuple,
                    null,
                    null
                ) || Arg(4, 1) is not { Kind: P.X, Value.IsZero: true }
                || !Is(
                    5,
                    GetTupleElement,
                    x0,
                    null,
                    y3
                )
                || At(6).Definition.Opcode != Line || !Is(
                    7,
                    ExternalCall,
                    U(0),
                    null
                )
                || !Is(
                    8,
                    TestHeap,
                    U(3),
                    U(1)
                ) || !Is(
                    9,
                    PutTuple,
                    x0,
                    Count(2),
                    y3,
                    x0
                )
                || !Is(
                    10,
                    Move,
                    x0,
                    y2
                ) || !Is(
                    11,
                    IsTuple,
                    null,
                    y2
                )
                || !Is(
                    12,
                    TestArity,
                    Arg(11, 0),
                    y2,
                    U(2)
                ) || !Is(
                    13,
                    GetTupleElement,
                    y2,
                    U(0),
                    y1
                )
                || !Is(
                    14,
                    IsNonemptyList,
                    null,
                    y1
                ) || !Is(
                    15,
                    GetList,
                    y1,
                    x1,
                    y0
                )
                || !Is(
                    16,
                    ExactEqualTest,
                    Arg(14, 0),
                    x1,
                    null
                ) || !Constant(Arg(16, 2))
                || !Is(
                    17,
                    GetTupleElement,
                    y2,
                    U(1),
                    y1
                )
                || !Is(
                    18,
                    IsTaggedTuple,
                    Arg(14, 0),
                    y1,
                    null,
                    null
                )
                || !Is(
                    19,
                    Move,
                    y0,
                    x0
                ) || At(20).Definition.Opcode != Jump
                || !Target(21, Arg(14, 0)) || !Is(
                    22,
                    Move,
                    y3,
                    x0
                ) || !Is(23, Jump, Arg(20, 0))
                || !Target(24, Arg(11, 0)) || !Is(
                    25,
                    Move,
                    y2,
                    x0
                ) || !Is(26, CaseEnd, x0)
                || !Target(27, Arg(20, 0)) || !Is(
                    28,
                    Move,
                    x0,
                    x1
                )
                || !Is(
                    29,
                    Move,
                    null,
                    x0
                ) || !Constant(Arg(29, 0))
                || At(30).Definition.Opcode != Line || !Is(
                    31,
                    ExternalCall,
                    U(2),
                    null
                ))
            {
                return false;
            }

            int exit = end - start - 3;
            if (exit < 33 || Arg(18, 3).Kind != P.Atom || !Target(exit, Arg(4, 0)) || !Is(exit + 1, Deallocate, U(4))
                || At(exit + 2).Definition.Opcode != Return || !Is(
                    exit - 1,
                    Move,
                    null,
                    x0
                )
                || !Constant(Arg(exit - 1, 0)))
            {
                return false;
            }

            for (int i = 32; i < exit; i++)
            {
                if (At(i).Operands.Any(a => a.Kind == P.Label && a.Value == Arg(4, 0).Value)
                    || At(i).Definition.Opcode is not (Label or Move or Deallocate or Return or ExactEqualTest or Line)
                    || At(i).Operands.Any(a => a.Kind == P.Y)
                    || At(i).Definition.Opcode == Deallocate && !Is(i, Deallocate, U(4))
                    || At(i).Operands.Any(a => a.Kind == P.Label && a.Value <= Arg(20, 0).Value))
                {
                    return false;
                }
            }

            Begin();
            Emit(Allocate, U(1), U(1));
            Emit(InitYRegisters, Count(1), y0);
            Copy(2, 4);
            Emit(Move, x0, y0);
            Copy(4, 5);
            Copy(6, 8);
            Emit(
                GetTupleElement,
                y0,
                Arg(5, 1),
                x1
            );
            var fallback = Arg(14, 0);
            Emit(IsNonemptyList, fallback, x1);
            Emit(
                GetList,
                x1,
                x2,
                x3
            );
            Emit(
                ExactEqualTest,
                fallback,
                x2,
                Arg(16, 2).Kind == P.Nil ? nil : Arg(16, 2)
            );
            Emit(
                IsTaggedTuple,
                fallback,
                x0,
                Arg(18, 2),
                Arg(18, 3)
            );
            Emit(Move, x3, x1);
            Copy(21, 22);
            Emit(InitYRegisters, Count(1), y0);
            Copy(29, 32);
            for (int i = 32; i < exit; i++)
            {
                if (At(i).Definition.Opcode == Deallocate)
                {
                    Emit(Deallocate, U(1));
                }
                else
                {
                    Copy(i, i + 1);
                }
            }

            Emit(Deallocate, U(1));
            Emit(Return);
            Copy(exit, exit + 1);
            Emit(Deallocate, U(1));
            Emit(Return);
            removed += 2;

            return true;
        }

        // The sole input dies in the protected call. Reuse its slot for the
        // returned value while the handler tag is still live. Preserve every
        // exceptional edge and line, moving the terminal case failure cold.
        bool SaveProtectedResult()
        {
            int size = end - start;
            if (highestOpcode < InitYRegisters || size < 18 || !Is(
                0,
                IsList,
                null,
                x0
            ) || !Is(
                1,
                Allocate,
                U(2),
                U(1)
            )
                || !Is(
                    2,
                    Move,
                    x0,
                    y0
                ) || !Is(
                    3,
                    TryEnter,
                    y1,
                    null
                ) || !Is(
                    4,
                    Move,
                    y0,
                    x0
                )
                || At(5).Definition.Opcode != Line || !Is(
                    6,
                    ExternalCall,
                    U(1),
                    null
                )
                || !Is(7, TryEnd, y1) || !Is(
                    8,
                    Move,
                    x0,
                    y1
                )
                || !Is(
                    9,
                    Move,
                    null,
                    x0
                ) || !Constant(Arg(9, 0)) || !Is(
                    10,
                    Move,
                    y1,
                    x1
                )
                || At(11).Definition.Opcode != Line || !Is(
                    12,
                    ExternalCall,
                    U(2),
                    null
                )
                || !Target(size - 3, Arg(0, 0)) || !Is(
                    size - 2,
                    Move,
                    null,
                    x0
                )
                || !Constant(Arg(size - 2, 0)) || At(size - 1).Definition.Opcode != Return)
            {
                return false;
            }

            int handler = 13;
            while (handler < size && !Target(handler, Arg(3, 1)))
            {
                handler++;
            }

            if (handler < 16 || handler + 2 >= size || !Is(handler + 1, TryCase, y1)
                || At(handler - 1).Definition.Opcode != Return
                || Enumerable.Range(13, handler - 13).Any(i =>
                    At(i).Operands.Any(a => a.Kind == P.Label && a.Value >= Arg(3, 1).Value))
                || Enumerable.Range(handler + 2, size - handler - 2).Any(i =>
                    At(i).Operands.Any(a => a.Kind == P.Y || a.Kind == P.Label && a.Value <= Arg(3, 1).Value)))
            {
                return false;
            }

            int cold = -1;
            for (int i = 13; i < handler; i++)
            {
                if (At(i).Operands.Any(a => a.Kind == P.Y)
                    && !Is(
                        i,
                        Move,
                        x0,
                        y0
                    ) && !Is(
                        i,
                        Move,
                        y1,
                        x0
                    ) && !Is(
                        i,
                        Move,
                        y1,
                        x1
                    )
                    && !(Is(
                        i,
                        PutTuple,
                        x0,
                        Count(2),
                        null,
                        y1
                    ) && Arg(i, 2).Kind == P.Atom))
                {
                    return false;
                }

                if (At(i).Definition.Opcode is not (Line or ExternalCall or ExactEqualTest or IsList or Move
                        or Label or IsTaggedTuple or CaseEnd or Return or Deallocate or TestHeap or PutTuple))
                {
                    return false;
                }

                if (At(i).Definition.Opcode == CaseEnd)
                {
                    if (i < 16 || cold >= 0 || !Is(i, CaseEnd, x0) || At(i - 1).Definition.Opcode != Line
                        || At(i - 2).Definition.Opcode != Label || At(i - 3).Definition.Opcode != Return)
                    {
                        return false;
                    }

                    cold = i - 2;
                }
            }

            if (cold < 0)
            {
                return false;
            }

            Begin();
            Copy(0, 2);
            Emit(InitYRegisters, Count(1), y0);
            Copy(3, 4);
            Copy(5, 7);
            Emit(Move, x0, y0);
            Copy(7, 8);
            Emit(Move, x0, x1);
            Copy(9, 10);
            Copy(11, 13);
            for (int i = 13; i < handler; i++)
            {
                if ((i >= cold && i < cold + 3) || Is(
                    i,
                    Move,
                    x0,
                    y0
                ))
                {
                    continue;
                }

                if (Is(
                    i,
                    Move,
                    y1,
                    x0
                ) || Is(
                    i,
                    Move,
                    y1,
                    x1
                ))
                {
                    Emit(Move, y0, Arg(i, 1));
                }
                else if (Is(
                    i,
                    PutTuple,
                    x0,
                    Count(2),
                    null,
                    y1
                ))
                {
                    Emit(
                        PutTuple,
                        x0,
                        Count(2),
                        Arg(i, 2),
                        y0
                    );
                }
                else
                {
                    Copy(i, i + 1);
                }
            }

            Copy(handler, size);
            Copy(cold, cold + 3);

            return true;
        }
    }
}
