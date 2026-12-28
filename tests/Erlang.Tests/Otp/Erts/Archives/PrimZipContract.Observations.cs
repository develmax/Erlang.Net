using static Erlang.Tests.PrimZipContractNames;

namespace Erlang.Tests;

internal sealed partial class PrimZipContract
{
    private ValueTask<Term> Apply(Term term, params Term[] args)
        => term is FunctionTerm code ? code.Invoke(context, args)
            : throw new ErlangException(Term.Tuple(Term.A(ErlangErrorReasons.BadFunction), term));

    private async ValueTask<Term> Callback(Term code)
    {
        if (code is not FunctionTerm) return code;
        var items = new List<Term>();
        foreach (var key in CallbackKeys)
            items.Add(await Bif(FunInfo, code, Term.A(key)));
        var pair = (TupleTerm)await Bif(FunInfo, code, Term.A(PrimZipContractNames.Environment));
        items.Add(Term.Tuple(Term.A(Captured), Term.I(Cons.Items(pair.Items[1]).Count())));

        return Cons.From(items);
    }

    private async ValueTask<Term> Description(Term file)
    {
        if (file is not TupleTerm { Items: [Atom { Name: Entry }, var name, var info, var data] })
            throw new InvalidDataException(Failure);

        return Term.Tuple(
            name,
            await Callback(info),
            await Observe(() => Apply(info)),
            await Callback(data),
            await Observe(() => Apply(data))
        );
    }

    private async ValueTask<Term> Entries(Term list)
    {
        var result = new List<Term>();
        foreach (var entry in Cons.Items(list)) result.Add(await Description(entry));

        return Cons.From(result);
    }

    private async ValueTask<Term> Summary(Term opened)
    {
        if (opened is not TupleTerm
            {
                Items: [Atom { Name: Ok }, TupleTerm
                {
                    Items: [Atom { Name: Archive }, var files, var stream, var input, var state]
                }, var acc]
            }) return opened;
        Term shape = state switch
        {
            TupleTerm { Items: [Integer position, BitString bytes] }
                => Term.Tuple(position, Term.I(bytes.BitLength / 8)),
            TupleTerm { Items: [Atom { Name: Descriptor }, Atom { Name: PrimFile }, MapTerm map] }
                when map.TryGet(Term.A(Owner), out var owner) => Term.Tuple(Term.A(Disk), Bool(context.Self.Equals(owner))),
            _ => throw new InvalidDataException($"{Failure} {state}")
        };

        return Term.Tuple(
            Term.A(Ok),
            Bool(stream is ReferenceTerm),
            await Callback(input),
            shape,
            acc,
            await Entries(files)
        );
    }

    private async ValueTask<Term> Finish(Term result)
    {
        if (result is not TupleTerm { Items: [Atom { Name: Ok }, TupleTerm archive, _] })
            return result;
        var summary = await Summary(result);
        Term closed = await Observe(() => Call(Close, archive));
        Term late = archive.Items[1] is Cons cell ? await Description(cell.Head) : Nil.Value;

        return Term.Tuple(
            summary,
            closed,
            late,
            await Observe(() => Call(Close, archive))
        );
    }

    private async ValueTask<Term> RoundTripFun(TupleTerm archive, string mode)
    {
        Term original = mode == CallbackInfo ? ((TupleTerm)((Cons)archive.Items[1]).Head).Items[2] : archive.Items[3];
        var restored = await Bif(BinaryToTerm, await Bif(TermToBinary, original));
        var data = Term.Tuple(Term.I(1), new BitString([1, 2, 3]));

        return Term.Tuple(
            Bool(restored.Equals(original)),
            await Callback(restored),
            mode == CallbackInfo ? await Apply(restored) : await Apply(restored, Term.Tuple(Term.A(Read), Term.I(2)), data)
        );
    }

    private static async ValueTask<Term> RunInput(string mode, BitString data, Func<Term, ValueTask<Term>> test)
    {
        if (mode == Memory) return await test(SizedSource(data));
        var folder = Directory.CreateTempSubdirectory(Prefix);
        var path = Path.Combine(folder.FullName, Filename);
        try
        {
            File.WriteAllBytes(path, data.ToArray());
            var result = await test(Term.String(path));
            using var file = File.Open(
                path,
                FileMode.Open,
                FileAccess.Read,
                FileShare.None
            );
            using var copy = new MemoryStream();
            file.CopyTo(copy);
            Require(copy.ToArray().AsSpan().SequenceEqual(data.ToArray()));

            return result;
        }
        finally
        {
            File.Delete(path);
            folder.Delete();
        }
    }

    private async ValueTask<Term> Transfer(Term source)
    {
        var opened = (TupleTerm)await Call(Open, source);
        var archive = (TupleTerm)opened.Items[1];
        var vm = context.Runtime;
        var sender = context.Self;
        var worker = vm.Spawn(async child =>
        {
            Term message = (await child.ReceiveAsync(item => item))!;
            var copy = (TupleTerm)message;
            var reader = new PrimZipContract(child, new BitString([]));
            var result = await reader.Entries(copy.Items[1]);
            _ = await vm.Modules.Call(
                child,
                Runtime,
                Send,
                sender,
                result
            );

            return Nil.Value;
        });
        _ = await Bif(Send, worker.Pid, archive);
        var exit = await worker.Completion.WaitAsync(TimeSpan.FromSeconds(5));
        Require(exit is Atom { Name: Normal });
        var rows = await context.ReceiveAsync(item => item);

        return Term.Tuple(rows!, await Summary(opened), await Call(Close, archive));
    }
}
