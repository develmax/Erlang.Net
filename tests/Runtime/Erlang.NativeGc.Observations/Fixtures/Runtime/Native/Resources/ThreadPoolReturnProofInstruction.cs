namespace Erlang.Tests;

internal sealed record ThreadPoolReturnProofInstruction(
    int Offset,
    int End,
    string Opcode,
    string? Operand,
    int[] Targets
);
