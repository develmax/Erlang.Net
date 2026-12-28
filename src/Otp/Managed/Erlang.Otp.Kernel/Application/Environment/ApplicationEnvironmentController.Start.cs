// SPDX-License-Identifier: Apache-2.0
// Based on OTP-29.2.1 lib/kernel/src/application_controller.erl and application_master.hrl.
// Copyright Ericsson AB 1996-2026. See licenses/OTP-LICENSE.txt.
using System.Buffers.Binary;
using API = Erlang.ApplicationApi;
using E = Erlang.RuntimeEtsFacetNames;
using N = Erlang.ApplicationEnvironmentNames;
using P = Erlang.ApplicationProtocol;
using static Erlang.Term;

namespace Erlang;

internal sealed partial class ApplicationEnvironmentController
{
    private sealed record StartRecipe(RuntimeFunctionEntries Owner, LocalFunctionIdentity Identity)
        : IRuntimeStoredFunctionRecipe
    {
        public FunctionTerm Rebind(IReadOnlyList<Term> environment)
        {
            var code = new FunctionTerm(
                Identity,
                0,
                environment,
                (execution, _) => new ApplicationEnvironmentController((ProcessContext)execution).Initialize(environment[0], environment[1])
            );
            Owner.RegisterStoredSource(code, this);

            return code;
        }
    }

    private FunctionTerm Worker(Term descriptor)
    {
        var functions = context.Runtime.Functions;
        var id = (BitString)context.Runtime.Modules.ModuleInformation(P.Controller, ModuleInformationKeys.Md5);
        int legacy = (int)(BinaryPrimitives.ReadUInt32BigEndian(id.ToArray())
            >> (FunctionCodeLayout.UniquePrefixBits - FunctionCodeLayout.OldUniqueBits));
        var identity = new LocalFunctionIdentity(
            A(P.Controller),
            A(N.StartWorker),
            N.StartIndex,
            legacy,
            id
        );
        Term[] captures = [context.Self, descriptor];
        identity = functions.Register(
            identity,
            0,
            captures.Length,
            environment => new StartRecipe(functions, identity).Rebind(environment)
        );

        return new StartRecipe(functions, identity).Rebind(captures);
    }

    private async ValueTask<Term> Start(Term descriptor)
    {
        var process = await Runtime(N.SpawnLink, Worker(descriptor));
        var signal = await context.ReceiveErlangAsync(
            item => item switch
            {
                TupleTerm { Items: [Atom { Name: N.Ack }, var pid, Atom { Name: P.Ok }] } when pid.Equals(process) => item,
                TupleTerm { Items: [Atom { Name: N.Ack }, var pid, TupleTerm { Items: [Atom { Name: P.Error }, _] }] }
                    when pid.Equals(process) => item,
                TupleTerm { Items: [Atom { Name: P.ExitSignal }, _, _] } => item,
                _ => null
            },
            Infinity
        );

        return signal switch
        {
            TupleTerm { Items: [Atom { Name: N.Ack }, _, Atom { Name: P.Ok }] } => Success(process),
            TupleTerm { Items: [Atom { Name: N.Ack }, _, TupleTerm { Items: [_, var reason] }] } => await Describe(reason),
            TupleTerm { Items: [Atom { Name: P.ExitSignal }, _, var reason] } => await Describe(reason),
            _ => throw Clause()
        };
    }

    private async ValueTask<Term> Initialize(Term parent, Term kernel)
    {
        _ = await Runtime(N.Register, A(P.Controller), context.Self);
        _ = await Runtime(N.Flag, A(N.Trap), True);
        _ = await Runtime(N.Put, A(N.Ancestors), Term.List(parent));
        _ = await Runtime(N.Put, A(N.InitialCall), T(A(P.Controller), A(API.Start), I(1)));

        ValueTask<Term> Ack(Term result) => Runtime(N.Send, parent, T(A(N.Ack), context.Self, result));

        var arguments = await Call(InitializationNames.Module, InitializationNames.GetArguments);
        foreach (var option in Cons.Items(arguments))
        {
            if (option is TupleTerm { Items: [Atom { Name: N.Config or N.ConfigFd }, _] })
                return await Ack(Error(await Describe(T(A(N.UnsupportedConfig), option))));
        }

        var options = Term.List(
            A(N.Set),
            A(N.Public),
            A(N.NamedTable),
            T(A(N.ReadConcurrency), True)
        );
        _ = await Table(E.New, options);
        var state = ApplicationEnvironmentState.Empty;
        var (descriptor, environment) = await Descriptor(kernel);
        try
        {
            await LoadDescriptor(descriptor, environment, state.Configuration);
        }
        catch (ErlangException failure)
        {
            var reason = failure.ExceptionClass == ErlangExceptionClasses.Throw
                && failure.Reason is TupleTerm { Items: [Atom { Name: P.Error }, var cause] }
                ? cause : T(A(N.LoadError), ExitReason(failure));

            return await Ack(Error(await Describe(reason)));
        }

        _ = await Ack(Ok);

        return await Call(
            P.GenServer,
            N.EnterLoop,
            A(P.Controller),
            Empty,
            state.ToRecord(),
            T(A(N.Local), A(P.Controller))
        );
    }
}
