// SPDX-License-Identifier: Apache-2.0
// Based on OTP-29.2.1 lib/kernel/src/application_controller.erl and application_master.hrl.
// Copyright Ericsson AB 1996-2026. See licenses/OTP-LICENSE.txt.
using E = Erlang.RuntimeEtsFacetNames;
using L = Erlang.ListModuleNames;
using N = Erlang.ApplicationEnvironmentNames;
using P = Erlang.ApplicationProtocol;
using static Erlang.Term;

namespace Erlang;

internal sealed partial class ApplicationEnvironmentController
{
    private async ValueTask<(ApplicationDescriptor Descriptor, Term Environment)> Descriptor(Term spec)
    {
        if (spec is Atom)
            throw Throw(Failure(N.UnsupportedDescriptor, spec));
        if (spec is not TupleTerm { Items: [Atom { Name: ApplicationModule.Name }, var name, var options] })
            throw Throw(Failure(P.BadApplication, spec));
        if (!IsList(options)) throw Throw(Failure(N.InvalidOptions, options));
        if (name is not Atom) throw Throw(Failure(N.InvalidName, name));

        async ValueTask<Term> Option(string key, Term? fallback = null)
        {
            var pair = await Lists(
                L.KeyFind,
                A(key),
                I(1),
                options
            );

            return pair is TupleTerm { Items: [_, var value] } ? value : fallback ?? Empty;
        }

        var description = await Option(N.Description);
        var id = await Option(N.Id);
        var version = await Option(N.Version);
        var modules = await Option(N.Modules);
        var registered = await Option(N.Registered);
        var applications = await Option(P.Applications);
        var module = await Option(P.Mod);
        if (module is not (Nil or TupleTerm { Items: [Atom, _] })) throw Throw(Failure(N.InvalidSpec, module));
        var phases = await Option(N.Phases, Undefined);
        var environment = await Option(P.Env);
        if (await CheckParameters(environment, name) is TupleTerm { Items: [Atom { Name: P.Error }, var reason] })
            throw Throw(Failure(N.InvalidOptions, reason));

        var maxP = await Option(N.MaxP, Infinity);
        var maxT = await Option(N.MaxT, Infinity);
        var included = await Option(N.Included);
        var optional = await Option(P.OptionalApplications);

        return (new(
            name,
            description,
            id,
            version,
            modules,
            maxP,
            maxT,
            registered,
            included,
            optional,
            applications,
            module,
            phases
        ), environment);
    }

    private async ValueTask LoadDescriptor(
        ApplicationDescriptor descriptor,
        Term environment,
        Term configuration
    )
    {
        var work = new Stack<Term>();
        await Store(descriptor, environment, configuration);
        foreach (var item in Cons.Items(descriptor.Included).Reverse()) work.Push(item);
        while (work.TryPop(out var child))
        {
            if (await GetLoaded(child) is TupleTerm) continue;
            var (included, pairs) = await Descriptor(child);
            await Store(included, pairs, configuration);
            foreach (var item in Cons.Items(included.Included).Reverse()) work.Push(item);
        }
    }

    private async ValueTask Store(
        ApplicationDescriptor descriptor,
        Term environment,
        Term configuration
    )
    {
        var name = descriptor.Name;
        var found = await Lists(
            L.KeyFind,
            name,
            I(1),
            configuration
        );
        var overlay = found is TupleTerm { Items: [_, var values] } ? values : Empty;
        var merged = Merge(environment, overlay);
        var flags = await Call(InitializationNames.Module, InitializationNames.GetArgument, name);
        if (flags is TupleTerm { Items: [Atom { Name: P.Ok }, var groups] })
        {
            // The embedded launcher only supplies home. A key/value launch
            // override requires the scanner and parser of a full boot profile.
            foreach (var group in Cons.Items(groups))
                if (group is Cons { Tail: Cons }) throw Throw(Failure(N.UnsupportedConfig, name));
        }

        await AddEnvironment(name, Merge(merged, Empty));
        _ = await Table(E.Insert, T(Loaded(name), descriptor.ToRecord()));
    }

    private async ValueTask<Term> LoadApplication(Term app, Term configuration)
    {
        try
        {
            if (await GetLoaded(app) is TupleTerm) return Failure(P.AlreadyLoaded, app);
            var (descriptor, environment) = await Descriptor(app);
            await LoadDescriptor(descriptor, environment, configuration);

            return Ok;
        }
        catch (ErlangException failure)
        {
            return failure.ExceptionClass == ErlangExceptionClasses.Throw
                ? failure.Reason : Error(ExitReason(failure));
        }
    }

    private Term ExitReason(ErlangException fault)
        => fault.ExceptionClass == ErlangExceptionClasses.Error
            ? T(fault.Reason, context.CaptureSourceFailure(fault).StackTraceTerm)
            : fault.Reason;

    private async ValueTask Unload(Term app)
    {
        var work = new Stack<Term>();
        work.Push(app);
        while (work.TryPop(out var name))
        {
            if (await GetLoaded(name) is not TupleTerm) continue;
            var children = await Key(name, A(N.Included));
            if (children is not TupleTerm { Items: [Atom { Name: P.Ok }, var included] })
                throw new ErlangException(T(A(ErlangErrorReasons.BadMatch), children));

            _ = await Table(N.MatchDelete, T(EnvironmentKey(name, A(N.Any)), A(N.Any)));
            _ = await Table(E.Delete, Loaded(name));
            foreach (var child in Cons.Items(included).Reverse()) work.Push(child);
        }
    }
}
