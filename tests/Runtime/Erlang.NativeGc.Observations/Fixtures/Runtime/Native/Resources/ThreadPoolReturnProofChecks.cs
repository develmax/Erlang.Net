using System.Reflection;
using System.Reflection.Emit;
using System.Security.Cryptography;
using System.Text.Json;

// Read-only IL inspection. This program never executes the inspected queue method.
namespace Erlang.Tests;

internal static class ThreadPoolReturnProofChecks
{
    private static readonly Dictionary<ushort, OpCode> Codes = typeof(OpCodes)
        .GetFields(BindingFlags.Public | BindingFlags.Static)
        .Where(f => f.FieldType == typeof(OpCode))
        .Select(f => (OpCode)f.GetValue(null)!)
        .ToDictionary(c => unchecked((ushort)c.Value));

    internal static void Run()
    {
        var instructions = new List<ThreadPoolReturnProofInstruction>();
        try
        {
            if (Environment.Version != new Version(10, 0, 11))
                throw new InvalidOperationException(ThreadPoolReturnProofNames.RuntimeMismatch);
            Assembly core = typeof(ThreadPool).Assembly;
            string path = Path.GetFullPath(core.Location);
            string sha = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));
            MethodInfo method = typeof(ThreadPool).GetMethod(
                ThreadPoolReturnProofNames.MethodName,
                BindingFlags.Public | BindingFlags.Static,
                null,
                [typeof(IThreadPoolWorkItem), typeof(bool)],
                null
            )
                ?? throw new MissingMethodException(ThreadPoolReturnProofNames.MissingMethod);
            if (method.ReturnType != typeof(bool)) throw new InvalidOperationException(ThreadPoolReturnProofNames.ReturnType);
            MethodBody body = method.GetMethodBody() ?? throw new InvalidOperationException(ThreadPoolReturnProofNames.MissingBody);
            if (body.ExceptionHandlingClauses.Count != 0)
                throw new InvalidOperationException(ThreadPoolReturnProofNames.ExceptionRegion);
            byte[] il = body.GetILAsByteArray() ?? throw new InvalidOperationException(ThreadPoolReturnProofNames.MissingIl);
            Decode(method, il, instructions);
            var offsets = instructions.Select(i => i.Offset).ToHashSet();
            foreach (ThreadPoolReturnProofInstruction instruction in instructions)
                foreach (int target in instruction.Targets)
                    if (!offsets.Contains(target)) throw new InvalidOperationException(ThreadPoolReturnProofNames.InvalidTarget);
            var incoming = instructions.SelectMany(i => i.Targets).ToHashSet();
            int returns = 0;
            for (int index = 0; index < instructions.Count; index++)
            {
                ThreadPoolReturnProofInstruction instruction = instructions[index];
                if (instruction.Opcode == ThreadPoolReturnProofNames.JumpOpcode) throw new InvalidOperationException(ThreadPoolReturnProofNames.JumpRefused);
                if (instruction.Opcode != ThreadPoolReturnProofNames.ReturnOpcode) continue;
                returns++;
                if (index == 0 || instructions[index - 1].End != instruction.Offset
                    || instructions[index - 1].Opcode != ThreadPoolReturnProofNames.TrueOpcode || incoming.Contains(instruction.Offset))
                    throw new InvalidOperationException(ThreadPoolReturnProofNames.NonConstantReturn);
            }
            if (returns == 0) throw new InvalidOperationException(ThreadPoolReturnProofNames.NoReturns);
            Console.WriteLine(JsonSerializer.Serialize(
                new
                {
                    Status = ThreadPoolReturnProofNames.ProvedStatus,
                    CoreLib = path,
                    Sha256 = sha,
                    RuntimeVersion = Environment.Version.ToString(),
                    AssemblyVersion = core.GetName().Version?.ToString(),
                    Method = method.ToString(),
                    MethodToken = $"0x{method.MetadataToken:X8}",
                    IlSha256 = Convert.ToHexString(SHA256.HashData(il)),
                    Returns = returns,
                    ExceptionRegions = body.ExceptionHandlingClauses.Count,
                    Instructions = instructions,
                    Scope = ThreadPoolReturnProofNames.ProofScope
                },
                new JsonSerializerOptions { WriteIndented = true }
            ));

            return;
        }
        catch (Exception error)
        {
            Console.WriteLine(JsonSerializer.Serialize(
                new
                {
                    Status = ThreadPoolReturnProofNames.RefusedStatus,
                    Error = error.ToString(),
                    Instructions = instructions
                },
                new JsonSerializerOptions { WriteIndented = true }
            ));
            throw new InvalidOperationException(ThreadPoolReturnProofNames.ProofRefused, error);
        }
    }

    private static void Decode(MethodInfo method, byte[] il, List<ThreadPoolReturnProofInstruction> result)
    {
        int position = 0;
        while (position < il.Length)
        {
            int offset = position;
            ushort key = il[position++];
            if (key == 0xFE)
            {
                Require(il, position, 1);
                key = (ushort)(0xFE00 | il[position++]);
            }
            if (!Codes.TryGetValue(key, out OpCode code)) throw new InvalidOperationException(ThreadPoolReturnProofNames.UnknownOpcode + offset);
            string? operand = null;
            int[] targets = [];
            switch (code.OperandType)
            {
                case OperandType.InlineNone: break;
                case OperandType.ShortInlineBrTarget:
                    Require(il, position, 1);
                    int shortDelta = unchecked((sbyte)il[position++]);
                    targets = [checked(position + shortDelta)];
                    operand = $"IL_{targets[0]:X4}";
                    break;
                case OperandType.InlineBrTarget:
                    int delta = Read32(il, ref position);
                    targets = [checked(position + delta)];
                    operand = $"IL_{targets[0]:X4}";
                    break;
                case OperandType.InlineSwitch:
                    int count = Read32(il, ref position);
                    if (count < 0 || count > (il.Length - position) / 4) throw new InvalidOperationException(ThreadPoolReturnProofNames.InvalidSwitch);
                    int origin = checked(position + 4 * count);
                    targets = new int[count];
                    for (int i = 0; i < count; i++) targets[i] = checked(origin + Read32(il, ref position));
                    operand = string.Join(ThreadPoolReturnProofNames.TargetSeparator, targets.Select(t => $"IL_{t:X4}"));
                    break;
                case OperandType.InlineField:
                case OperandType.InlineMethod:
                case OperandType.InlineType:
                case OperandType.InlineTok:
                case OperandType.InlineSig:
                case OperandType.InlineString:
                    int token = Read32(il, ref position);
                    operand = $"0x{token:X8} " + Resolve(method.Module, code.OperandType, token);
                    break;
                case OperandType.ShortInlineI:
                case OperandType.ShortInlineVar:
                    Require(il, position, 1);
                    operand = il[position++].ToString();
                    break;
                case OperandType.InlineVar:
                    Require(il, position, 2);
                    operand = BitConverter.ToUInt16(il, position).ToString(); position += 2;
                    break;
                case OperandType.InlineI:
                    operand = Read32(il, ref position).ToString(); break;
                case OperandType.InlineI8:
                    Require(il, position, 8); operand = BitConverter.ToInt64(il, position).ToString(); position += 8; break;
                case OperandType.ShortInlineR:
                    Require(il, position, 4); operand = BitConverter.ToSingle(il, position).ToString(ThreadPoolReturnProofNames.RoundTripFormat); position += 4; break;
                case OperandType.InlineR:
                    Require(il, position, 8); operand = BitConverter.ToDouble(il, position).ToString(ThreadPoolReturnProofNames.RoundTripFormat); position += 8; break;
                default: throw new InvalidOperationException(ThreadPoolReturnProofNames.UnsupportedOperand + code.OperandType);
            }
            result.Add(new(
                offset,
                position,
                code.Name ?? throw new InvalidOperationException(ThreadPoolReturnProofNames.UnnamedOpcode),
                operand,
                targets
            ));
        }
    }

    private static string Resolve(Module module, OperandType kind, int token) => kind switch
    {
        OperandType.InlineString => JsonSerializer.Serialize(module.ResolveString(token)),
        OperandType.InlineSig => Convert.ToHexString(module.ResolveSignature(token)),
        _ => module.ResolveMember(token)?.ToString() ?? throw new InvalidOperationException(ThreadPoolReturnProofNames.UnresolvedToken)
    };

    private static int Read32(byte[] bytes, ref int position)
    {
        Require(bytes, position, 4);
        int value = BitConverter.ToInt32(bytes, position);
        position += 4;

        return value;
    }

    private static void Require(byte[] bytes, int offset, int count)
    {
        if (offset < 0 || count < 0 || offset > bytes.Length - count)
            throw new InvalidOperationException(ThreadPoolReturnProofNames.TruncatedOperand);
    }
}
