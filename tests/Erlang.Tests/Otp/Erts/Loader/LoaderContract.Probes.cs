using static Erlang.Tests.LoaderContractNames;

namespace Erlang.Tests;

internal sealed partial class LoaderContract
{
    private async ValueTask<Term> Probe(Term key)
    {
        switch (key)
        {
            case TupleTerm { Items: [Atom { Name: Command }, Atom name, var arguments] }:
                return await Call(name.Name, Cons.Items(arguments).ToArray());
            case Atom { Name: StateKey }:
                return await Call(PrimInit);
            case Atom { Name: Config }:
                return await Invoke(Persistent, Get, Term.A(Module));
            case Atom { Name: DirectoryKey or Drive or DirectDirectory or DirectDrive } query:
                var drive = Term.String(root[..DriveLength]);
                Term current = query.Name switch
                {
                    DirectoryKey => await Call(GetCwd),
                    Drive => await Call(GetCwd, drive),
                    DirectDirectory => await Direct(PrimCwd, Nil.Value),
                    _ => await Direct(PrimCwd, Term.List(drive))
                };
                Require(current.Equals(Success(Term.String(root))));

                return OkValue;
            case TupleTerm { Items: [Atom { Name: InfoKey }, Atom operation, var path] }:
                return await Describe(path, await Call(operation.Name, path));
            case TupleTerm { Items: [Atom { Name: Primitive }, Atom function, var source] }:
                return await Direct(function.Name, source);
            case TupleTerm { Items: [Atom { Name: DirectInfo }, var file, var follow] }:
                return await Describe(file, await Direct(PrimReadInfo, file, follow));
            case Atom { Name: Cache }:
                return await Cached();
            case Atom { Name: ArchiveTuple }:
                return await Call(ReadFile, ArchivePath(ObjectFile));
            case Atom { Name: DirectArchive }:
                return await Direct(PrimList, ArchivePath(ArchiveDir));
            case Atom { Name: PurgeKey }:
                return await Call(Purge);
            case TupleTerm { Items: [Atom { Name: Batch }, Atom mode, var modules, var paths] }:
                return await RunBatch(mode, modules, paths);
            case Atom { Name: Reset }:
                var empty = Term.A(Undefined);

                return await Call(
                    SetPrimary,
                    empty,
                    empty,
                    empty,
                    empty
                );
            case Atom { Name: MainConfig }:
                Require((await Invoke(Persistent, Get, Term.A(Module)))
                    .Equals(Term.Tuple(Term.A(Efile), Absolute(Primary))));

                return OkValue;
            case TupleTerm { Items: [Atom { Name: MainArchive }, Atom request] }:
                return await SelectPrimary(request.Name);
            case Atom { Name: Parsed }:
                var received = await caller.ReceiveAsync(value =>
                    value is TupleTerm { Items: [Atom { Name: Refreshed }, _, _] } ? value : null, TimeSpan.Zero);

                return received is TupleTerm { Items: [_, var item, var worker] }
                    ? Term.Tuple(Bool(item.Equals(Absolute(Primary))), worker) : Term.A(Missing);
            default:
                throw new InvalidDataException($"{Failure} {key}");
        }
    }

    private Term Absolute(string file) => Term.String(root + Separator + file);

    private Term ArchivePath(string item) => Term.Tuple(Term.A(Archive), Absolute(Sample), Term.String(item));

    private async ValueTask<Term> Direct(string operation, params Term[] args)
    {
        if (await Call(operation, [state, .. args]) is not TupleTerm { Items: [var result, var next] }
            || !state.Equals(next)) throw new InvalidDataException(Failure);

        return result;
    }

    private async ValueTask SnapshotContainer()
    {
        var stat = (TupleTerm)await Invoke(PrimFile, ReadInfo, Term.String(Sample));
        containerInfo = (TupleTerm)stat.Items[1];
    }

    private async ValueTask<Term> Describe(Term name, Term value)
    {
        if (value is not TupleTerm { Items: [Atom { Name: Ok }, TupleTerm info] }) return value;
        if (info.Items[TypeField] is Atom { Name: DirectoryKind })
        {
            var container = Cons.From(Cons.Items(name).TakeWhile(ch => !ch.Equals(Term.I('/'))));
            // The root is a fresh stat. Virtual directories have the exact
            // snapshot from before the first archive read, including atime.
            var source = name.Equals(container)
                ? (TupleTerm)((TupleTerm)await Invoke(PrimFile, ReadInfo, container)).Items[1]
                : container.Equals(Term.String(Sample)) && containerInfo != null ? containerInfo
                : throw new InvalidDataException(Failure);
            var fields = source.Items.ToArray();
            fields[TypeField] = Term.A(DirectoryKind);
            Require(info.Equals(Term.Tuple(fields)));

            return Term.Tuple(OkValue, Term.A(DirectoryKind), info.Items[SizeField]);
        }
        if (name.Equals(Term.String(Plain)) || name.Equals(Term.String(DiskModule)))
        {
            Require(value.Equals(await Invoke(PrimFile, ReadInfo, name)));

            return Term.Tuple(OkValue, Term.A(Regular), info.Items[SizeField]);
        }

        return value;
    }

    private async ValueTask<Term> Cached()
    {
        var cached = await Invoke(Runtime, Get, Absolute(Sample));
        if (cached is not TupleTerm
            {
                Items: [TupleTerm
                {
                    Items: [Atom { Name: Ok }, TupleTerm { Items: [Atom { Name: CacheZip }, var rows, _, _, _] }]
                }, TupleTerm info]
            } || info.Items[TypeField] is not Atom { Name: DirectoryKind })
            throw new InvalidDataException(Failure);
        var result = new List<Term>();
        foreach (TupleTerm row in Cons.Items(rows))
        {
            Require(row.Items[0] is Atom { Name: Entry });
            var inspect = Term.A(Name);
            result.Add(Term.Tuple(
                row.Items[1],
                await Invoke(
                    Runtime,
                    FunInfo,
                    row.Items[2],
                    inspect
                ),
                await Invoke(
                    Runtime,
                    FunInfo,
                    row.Items[3],
                    inspect
                )
            ));
        }

        return Cons.From(result);
    }

    private Term Data(string name) => Cons.Items(files).Cast<TupleTerm>()
        .Single(item => item.Items[0].Equals(Term.String(name))).Items[1];

    private async ValueTask<Term> SelectPrimary(string mode)
    {
        var name = Term.String(Primary);
        var stat = (TupleTerm)await Invoke(PrimFile, ReadInfo, name);
        var metadata = ((TupleTerm)stat.Items[1]).Items.ToArray();
        if (mode == Stale) metadata[MtimeField] = Term.A(Undefined);
        Term bytes = mode == Broken ? new BitString(System.Text.Encoding.ASCII.GetBytes(Bad)) : Data(Primary);
        var parent = caller.Self;
        var alternate = Data(Changed);
        var parser = new FunctionTerm(
            1,
            (execution, args) =>
        {
            var process = (ProcessContext)execution;
            var server = process.Self.Equals(process.Runtime.WhereIs(Module));
            process.Runtime.Send(parent, Term.Tuple(Term.A(Refreshed), args[0], Bool(server)));

            return ValueTask.FromResult(Success(alternate));
        }
        );
        var result = await Call(
            SetPrimary,
            name,
            bytes,
            Term.Tuple(metadata),
            parser
        );
        if (result is not TupleTerm { Items: [Atom { Name: Ok }, Cons directories] }) return result;
        Require(directories.Head.Equals(Absolute(Primary)));

        return Success(directories.Tail);
    }
}
