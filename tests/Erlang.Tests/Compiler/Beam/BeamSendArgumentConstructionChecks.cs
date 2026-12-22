using System.Collections;
using System.Numerics;
using Erlang;
using Erlang.Compiler;
using static Erlang.Compiler.BeamEmissionFormat;
using static Erlang.Tests.BeamBinaryHostAccess;

namespace Erlang.Tests;

internal static class BeamSendArgumentConstructionChecks
{
    internal const string TestName = "compiler/beam/constructs-a-tuple-message-directly-in-x1";
    private const string IncorrectSchedule = "The send argument constructor should keep the original recipient and a zero-slot frame.";

    internal static async Task Run()
    {
        await CheckExistingCases();
        await CheckSourceCases();
    }

    private static async Task CheckSourceCases()
    {
        const string source = """
            -module(beam_send_argument_construction).
            -export([probe/0, literal/1, nested/3, retained/2, collected/2]).

            literal(Pid) -> Pid ! {user,stop}.
            nested(Pid,Tag,X) -> Pid ! {tag,{Tag,X}}.
            retained(Pid,X) -> {Pid ! {tag,X},Pid,X}.
            collected(Pid,X) -> Pid ! {tag,[atom_to_list(X)]}.
            next() -> receive V -> V after 0 -> none end.

            probe() ->
                P = self(), {user,stop} = literal(P),
                {tag,{x,y}} = nested(P,x,y),
                {{tag,z},P,z} = retained(P,z),
                {tag,["ok"]} = collected(P,ok),
                {user,stop} = next(), {tag,{x,y}} = next(),
                {tag,z} = next(), {tag,["ok"]} = next(), none = next(),
                {'EXIT',{badarg,_}} = catch literal(42),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_send_argument_construction",
            source,
            "f3d2374e0041f4b271629be536012b783f69ce2297ff79c186a95af4011541a3"
        );
    }

    private static async Task CheckExistingCases()
    {
        await CheckEntrySends();
    }

    private static async Task CheckEntrySends()
    {
        const string fixture = """
            -module(beam_register_send).
            -export([literal/1, nested/3, variable/2, preserve/2]).

            literal(Pid) -> Pid ! {user,stop}.
            nested(Pid, Tag, Payload) -> Pid ! {user,{Tag,Payload}}.
            variable(Pid, Payload) -> Pid ! Payload.
            preserve(Pid, Payload) ->
                Pid ! {user,Payload},
                Payload.
            """;

        byte[] image = CodeGeneration.CompileBeamModule(fixture, "beam_register_send.erl");
        object code = Code(image);
        object structure = Property(code, "Structure");
        string[] atoms = Values(structure, "Atoms").Cast<string>().ToArray();
        object[] instructions = Values(code, "Instructions");
        foreach (string function in new[] { "literal", "nested", "variable" })
        {
            int entry = Array.FindIndex(instructions, instruction => Opcode(instruction) == FunctionInfo
                && atoms[Value(Values(instruction, "Operands")[1])] == function);
            if (entry < 0)
            {
                throw new InvalidOperationException(IncorrectSchedule);
            }

            object[] body = instructions.Skip(entry + 1).TakeWhile(instruction => Opcode(instruction) != FunctionInfo).ToArray();
            if (body.Count(instruction => Opcode(instruction) == Send) != 1
                || body.Where(instruction => Opcode(instruction) is Allocate or AllocateHeap or Deallocate)
                    .Select(instruction => Value(Values(instruction, "Operands")[0])).ToArray() is not [0, 0])
            {
                throw new InvalidOperationException(IncorrectSchedule);
            }
        }

        var module = BeamModule.Prepare(image);
        await using var runtime = new ProcessRuntime();
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await actor.InvokeAsync(async context =>
        {
            Term user = Term.A("user");
            Term tag = Term.A("event");
            Term payload = Term.List(Term.I(1), Term.I(2));
            Term literalMessage = Term.Tuple(user, Term.A("stop"));
            Term constructedMessage = Term.Tuple(user, Term.Tuple(tag, payload));
            Term retainedMessage = Term.Tuple(user, payload);
            await Verify(
                "literal",
                literalMessage,
                literalMessage,
                [context.Self]
            );
            await Verify(
                "nested",
                constructedMessage,
                constructedMessage,
                [context.Self, tag, payload]
            );
            await Verify(
                "variable",
                payload,
                payload,
                [context.Self, payload]
            );
            await Verify(
                "preserve",
                retainedMessage,
                payload,
                [context.Self, payload]
            );

            return Nil.Value;

            async Task Verify(
                string name,
                Term expectedMessage,
                Term expectedResult,
                Term[] args
            )
            {
                Term returned = await module.Invoke(context, name, args);
                Term? received = await context.ReceiveAsync(message => message, TimeSpan.FromSeconds(1));
                if (!expectedResult.Equals(returned) || !expectedMessage.Equals(received))
                {
                    throw new InvalidOperationException(IncorrectSchedule);
                }
            }
        });

        static object[] Values(object item, string property) => ((IEnumerable)Property(item, property)).Cast<object>().ToArray();

        static int Value(object operand) => (int)(BigInteger)Property(operand, "Value");

        static byte Opcode(object operation) => (byte)Property(Property(operation, "Definition"), "Opcode");
    }

}
