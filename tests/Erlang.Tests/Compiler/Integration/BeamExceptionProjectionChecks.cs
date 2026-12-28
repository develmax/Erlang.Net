using System.Security.Cryptography;
using P = Erlang.BeamOperandParameters;
using static Erlang.Tests.BeamExceptionProjectionNames;

namespace Erlang.Tests;

internal static class BeamExceptionProjectionChecks
{
    internal static void Register(Action<string, Func<Task>> test)
    {
        test(Admits, Positive);
        test(Shape, RejectChanges);
        test(Slots, RejectDestinations);
        test(Executes, Compare);
    }

    private static void Require(bool value)
    {
        if (!value)
            throw new InvalidOperationException(Failure);
    }

    private static byte[] Resource(string name, string digest)
    {
        using var source = typeof(BeamExceptionProjectionChecks).Assembly.GetManifestResourceStream(name)
            ?? throw new InvalidOperationException(Failure);
        using var copy = new MemoryStream();
        source.CopyTo(copy);
        var bytes = copy.ToArray();
        Require(Convert.ToHexString(SHA256.HashData(bytes)) == digest);

        return bytes;
    }

    private static (BeamLinkedCode Code, BeamLinkedFunction Method, int Pc) Fixture()
    {
        var code = BeamLinkedCodeReader.ReadUnbound(Resource(Image, ImageHash));
        var method = code.Functions.Single(row => row.Name == Function);
        int pc = Enumerable.Range(method.FirstInstructionIndex, method.EndInstructionIndex - method.FirstInstructionIndex)
            .Single(index => code.Instructions[index].Definition.Name == BeamLinkNames.PutTuple
                && code.Instructions[index - 1].Definition.Name == BeamLinkNames.HeapTest
                && code.Instructions[index - 2].Definition.Name == BeamTryNames.Case);

        return (code, method, pc);
    }

    private static void Validate(BeamLinkedCode code, BeamLinkedFunction method)
        => BeamFrameValidation.Validate(
            code,
            method,
            new Dictionary<int, BeamReceivePlan>(),
            false,
            _ => throw new InvalidOperationException(Failure)
        );

    private static Task Positive()
    {
        var (code, method, pc) = Fixture();
        var projection = BeamExceptionProjection.Match(code, method, pc)
            ?? throw new InvalidOperationException(Failure);
        Require(projection.ClassTarget == new BeamOperand(P.Y, 2));
        Require(projection.ReasonTarget == new BeamOperand(P.Y, 0));
        Require(projection.TraceTarget == new BeamOperand(P.X, 0));
        Require(projection.Next == pc + TraceOffset + 1);
        Validate(code, method);

        return Task.CompletedTask;
    }

    private static void Reject(int offset, int index, BeamOperand replacement)
    {
        var (code, method, pc) = Fixture();
        var instructions = code.Instructions.ToArray();
        var changed = instructions[pc + offset];
        var operands = changed.Operands.ToArray();
        Require(operands[index] != replacement);
        operands[index] = replacement;
        instructions[pc + offset] = changed with { Operands = operands };
        try
        {
            Validate(code with { Instructions = instructions }, method);
            throw new InvalidOperationException(Failure);
        }
        catch (InvalidDataException error) when (error.Message == BeamOnLoadDiagnostics.Frame)
        {
        }
    }

    private static Task RejectChanges()
    {
        Reject(HeapOffset, 0, new(P.Unsigned, 5));
        Reject(0, 0, new(P.X, 1));
        Reject(0, 2, new(P.X, 1));
        Reject(0, 3, new(P.X, 0));
        Reject(CheckOffset, 1, new(P.X, 1));
        Reject(ArityOffset, 2, new(P.Unsigned, 2));
        Reject(ClassOffset, 0, new(P.X, 1));
        Reject(ClassOffset, 1, new(P.Unsigned, 1));

        return Task.CompletedTask;
    }

    private static Task RejectDestinations()
    {
        Reject(ClassOffset, 2, new(P.Y, 0));
        Reject(ClassOffset, 2, new(P.Y, FrameSlots));
        Reject(ReasonOffset, 2, new(P.Y, FrameSlots));
        Reject(TraceOffset, 2, new(P.Y, 1));

        return Task.CompletedTask;
    }

    private static async Task Compare()
    {
        await using var runtime = new ProcessRuntime();
        var image = runtime.Modules.PrepareBeamWithRegistryImports(Resource(Image, ImageHash));
        Require(image.Name == Module && runtime.Modules.PublishPreparedBeam(image).Status == BeamPublicationStatus.Published);
        var expected = ExternalTermFormat.Decode(Resource(Oracle, OracleHash));
        int passed = 0;
        var worker = runtime.Spawn(async context =>
        {
            foreach (TupleTerm row in Cons.Items(expected))
            {
                var actual = await context.Runtime.Modules.Call(
                    context,
                    Module,
                    Function,
                    row.Items[0],
                    row.Items[1]
                );
                Require(actual.Equals(row.Items[2]));
                passed++;
            }

            return Nil.Value;
        });
        await worker.Completion.WaitAsync(Deadline);
        Require(passed == CaseCount);
    }
}
