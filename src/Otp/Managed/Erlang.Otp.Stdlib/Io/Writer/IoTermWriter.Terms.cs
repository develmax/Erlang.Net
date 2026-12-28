// SPDX-License-Identifier: Apache-2.0
// Derived from OTP-29.2.1 lib/stdlib/src/io_lib.erl.
// Copyright Ericsson AB. See licenses/OTP-LICENSE.txt.
using W = Erlang.IoTermWriterNames;
using static Erlang.Term;

namespace Erlang;

internal sealed partial class IoTermWriter
{
    private async ValueTask<Term> WriteTerm(Term value)
    {
        if (!System.Runtime.CompilerServices.RuntimeHelpers.TryEnsureSufficientExecutionStack())
            await context.YieldExecution();
        await context.ReduceAsync();
        switch (value)
        {
            case Atom:
                return await WriteAtom(value, true);
            case Integer:
                return await Call(ErlangModuleNames.Module, ErlangDataBifNames.IntegerToList, value);
            case FloatTerm:
                return await Call(IoFormatScanNames.Formatter, IoFormatTextNames.FwriteG, value);
            case PortTerm:
                return await Call(ErlangModuleNames.Module, W.PortList, value);
            case Pid:
                return await Call(ErlangModuleNames.Module, W.PidList, value);
            case ReferenceTerm:
                return await Call(ErlangModuleNames.Module, ReferenceTextNames.ToList, value);
            case FunctionTerm:
                return await Call(ErlangModuleNames.Module, ErlangFunctionInfoNames.ToList, value);
            case BitString bits:
                return await IoFormatScan.UnlimitedBits(context, bits);
            case Nil:
                return Term.String(W.EmptyList);
            case Cons:
                return await WriteList(value);
            case TupleTerm tuple:
                return await WriteTuple(tuple);
            case MapTerm map:
                return await WriteMap(map);
            case NativeRecordTerm record:
                return await WriteRecord(record);
            default:
                throw Source(W.WriteOne, 4, 885).Clause(context, [value, I(-1), A(W.AllowLatin), A(W.MapOrder)]);
        }
    }

    private async ValueTask<Term> WriteList(Term value)
    {
        var items = new List<Term>();
        while (value is Cons cell)
        {
            if (items.Count > 0)
                items.Add(I(','));
            items.Add(await WriteTerm(cell.Head));
            value = cell.Tail;
        }
        if (value is not Nil)
        {
            items.Add(I('|'));
            items.Add(await WriteTerm(value));
        }

        return List(I('['), Cons.From(items), I(']'));
    }

    private async ValueTask<Term> WriteTuple(TupleTerm tuple)
    {
        if (tuple.Items.Count == 0)
            return Term.String(W.EmptyTuple);
        var items = new List<Term>();
        foreach (var member in tuple.Items)
        {
            if (items.Count > 0)
                items.Add(I(','));
            items.Add(await WriteTerm(member));
        }

        return List(I('{'), Cons.From(items), I('}'));
    }

    private async ValueTask<Term> WriteMap(MapTerm map)
    {
        Term iterator = await Call(
            MapModuleNames.Module,
            W.MapIterator,
            map,
            A(W.MapOrder)
        );
        var items = new List<Term>();
        while (true)
        {
            Term item = await Call(MapModuleNames.Module, W.MapNext, iterator);
            if (item is Atom { Name: W.MapEnd })
                break;
            if (item is not TupleTerm { Items: [var key, var value, var rest] })
                throw Source(W.WriteMap, 4, 952).Case(context, item);
            if (items.Count > 0)
                items.Add(I(','));
            items.Add(List(await WriteTerm(key), Term.String(W.MapArrow), await WriteTerm(value)));
            iterator = rest;
        }

        return items.Count == 0 ? Term.String(W.EmptyMap) : List(
            I('#'),
            I('{'),
            Cons.From(items),
            I('}')
        );
    }

    private async ValueTask<Term> WriteRecord(NativeRecordTerm record)
    {
        Term module = await Call(NativeRecordNames.Module, NativeRecordNames.GetModule, record);
        Term name = await Call(NativeRecordNames.Module, NativeRecordNames.GetName, record);
        Term fields = await Call(NativeRecordNames.Module, NativeRecordNames.GetFieldNames, record);
        var items = new List<Term>();
        foreach (var field in Cons.Items(fields))
        {
            if (items.Count > 0)
                items.Add(Term.String(W.Comma));
            items.Add(await WriteTerm(field));
            items.Add(Term.String(W.RecordAssign));
            items.Add(await WriteTerm(await Call(
                NativeRecordNames.Module,
                NativeRecordNames.Get,
                field,
                record
            )));
        }

        return List(
            I('#'),
            await WriteAtom(module, true),
            I(':'),
            await WriteAtom(name, true),
            I('{'),
            Cons.From(items),
            I('}')
        );
    }
}
