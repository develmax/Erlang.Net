using static Erlang.Tests.LoaderContractNames;

namespace Erlang.Tests;

internal sealed partial class LoaderContract
{
    private async Task<Pid> Boot()
    {
        var vm = caller.Runtime;
        Require((await Invoke(FileApi, SetCwd, Term.String(root))).Equals(OkValue));
        Require(vm.WhereIs(Module) is Atom { Name: Undefined });
        var parent = caller.Self;
        var logger = vm.Spawn(async context =>
        {
            var reference = vm.Monitor(context, parent);
            while (true)
            {
                var value = await context.ReceiveAsync(item => item);
                if (value is TupleTerm { Items: [Atom { Name: Down }, ReferenceTerm id, _, _, _] }
                    && reference.Equals(id)) return OkValue;
                vm.Send(parent, value!);
            }
        });
        vm.Register(Logger, logger.Pid);
        caller.TrapExits = true;
        if (await Call(Start) is not TupleTerm { Items: [Atom { Name: Ok }, Pid child] })
            throw new InvalidDataException(Failure);
        Require(vm.WhereIs(Module).Equals(child));
        // start/0 acknowledges before the child finishes initialization.
        // A real get_path request is the synchronization point.
        Require((await Call(GetPath)).Equals(Success(Nil.Value)));
        state = await Call(PrimInit);

        return child;
    }

    private async ValueTask Reports()
    {
        foreach (string text in new[] { InvalidDrive, InvalidFolder })
        {
            var item = await caller.ReceiveAsync(value =>
                value is TupleTerm { Items: [Atom { Name: Log }, _, _, _] } ? value : null, TimeSpan.FromSeconds(1));
            if (item is not TupleTerm { Items: [_, Atom { Name: Error }, MapTerm message, MapTerm metadata] })
                throw new InvalidDataException($"{Failure} {item}");
            Require(message.Get(Term.A(Label)).Equals(Term.Tuple(Term.A(Module), Term.A(FileError))));
            Require(message.Get(Term.A(Report)).Equals(Term.String(text)));
            Require(metadata.Get(Term.A(Time)) is Integer && metadata.Get(Term.A(PidKey)).Equals(caller.Self));
            Require(metadata.Get(Term.A(Leader)) is Pid);
            var legacy = (MapTerm)metadata.Get(Term.A(Legacy));
            Require(legacy.Get(Term.A(Tag)).Equals(Term.A(ErrorReport))
                && legacy.Get(Term.A(LoaderContractNames.Type)).Equals(Term.A(StandardError)));
        }
    }

    private static Task CheckExit(ProcessRuntime vm, Pid pid)
        => OsContract.Exercise(
            vm,
            async observer =>
        {
            var monitor = vm.Monitor(observer, pid);
            var report = await observer.ReceiveAsync(
                value =>
                value is TupleTerm { Items: [Atom { Name: Down }, ReferenceTerm id, Atom { Name: Process }, Pid child, _] }
                    && id.Equals(monitor) && child.Equals(pid) ? value : null,
                TimeSpan.FromSeconds(2)
            );
            Require(report != null && vm.WhereIs(Module) is Atom { Name: Undefined });
        }
        );

    private async ValueTask<Term> RunBatch(Atom mode, Term modules, Term paths)
    {
        var callback = new FunctionTerm(
            3,
            (execution, args) =>
        {
            var target = (ProcessContext)execution;
            var payload = Term.Tuple(args[1], args[2], Bool(target.Self.Equals(target.Runtime.WhereIs(Module))));
            Term result = mode.Name switch
            {
                Ok => Success(payload),
                Failed => Term.Tuple(Term.A(Error), payload),
                Alternate => Term.Tuple(Term.A(Unknown), payload),
                Throw => throw new ErlangException(payload, Throw),
                Exit => throw new ErlangException(payload, Exit),
                _ => throw new ErlangException(payload)
            };

            return ValueTask.FromResult(result);
        }
        );
        bool implicitPath = paths is Atom { Name: Default };
        var result = implicitPath ? await Call(GetModules, modules, callback)
            : await Call(
                GetModules,
                modules,
                callback,
                paths
            );
        if (result is not TupleTerm { Items: [Atom { Name: Ok }, TupleTerm { Items: [var success, var failure] } records] })
            throw new InvalidDataException($"{Failure} {result}");
        if (implicitPath) paths = ((TupleTerm)await Call(GetPath)).Items[1];
        if (paths is Cons head && head.Head.Equals(Term.String(ArchiveRoot))) return records;

        // OTP collects parallel callback replies in arrival order. Sort only
        // the independent worker groups exactly as in the reference script.
        return Term.Tuple(await Invoke(Lists, Sort, success), await Invoke(Lists, Sort, failure));
    }
}
