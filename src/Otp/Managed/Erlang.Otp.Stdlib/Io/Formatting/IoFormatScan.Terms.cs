// SPDX-License-Identifier: Apache-2.0
// Derived from OTP-29.2.1 lib/stdlib/src/io_lib.erl and io_lib_format.erl.
// Copyright Ericsson AB. See licenses/OTP-LICENSE.txt.
using System.Numerics;
using Erlang.Otp;
using N = Erlang.IoFormatScanNames;
using M = Erlang.IoFormatTextNames;
using static Erlang.Term;

namespace Erlang;

internal sealed partial class IoFormatScan
{
    private sealed class AtomNeeded(Term value, Term encoding) : Exception
    {
        internal Term Value { get; } = value;
        internal Term Encoding { get; } = encoding;
    }

    private ValueTask<Term> AtomText(Term atom, Term encoding)
    {
        if (!UseAtomWriter)
            return ValueTask.FromResult(ProcLibReportAtomWriter.Write(atom, encoding));
        var function = encoding is Atom { Name: N.Latin } ? IoTermWriterNames.AtomLatin : IoTermWriterNames.WriteAtom;

        return context.Runtime.Modules.Call(
            context,
            Library,
            function,
            [atom]
        );
    }

    private sealed class OrderNeeded(MapTerm map) : Exception
    {
        internal MapTerm Map { get; } = map;
    }

    private async ValueTask<Term> RenderField(IoFormatField field, BigInteger allowed, BigInteger indent)
    {
        Term value = field.Args[0];
        int depth = field.Args.Length == 1 ? -1 : Number(field.Args[1]);
        bool write = field.Control is 'w' or 'W';
        if (!write && field.Left) throw Invalid();
        var encoding = A(field.Unicode ? N.Unicode : N.Latin);
        if (write && allowed.Sign < 0)
        {
            var term = await WriteValue(
                value,
                depth,
                encoding,
                field.Order
            );

            return await TermField(term, field);
        }

        // The pretty printer requests a map only when its depth and character
        // budgets reach it. A custom comparator can suspend, so resolve that
        // particular iterator before resuming layout. Reuse only observations
        // already made during this traversal. Two occurrences of the same
        // map are two independent calls to the comparator.
        var sorted = new List<IReadOnlyList<KeyValuePair<Term, Term>>>();
        int occurrence = 0;

        IReadOnlyList<KeyValuePair<Term, Term>> Entries(MapTerm map)
        {
            if (field.Order is Atom order)
                return ReadIterator(MapIteration.Iterator(map, order.Name));
            if (occurrence < sorted.Count) return sorted[occurrence++];
            throw new OrderNeeded(map);
        }

        // Quoting depends on the selected scanner and its current feature
        // table. Resolve only the atoms reached by this field's layout.
        var atoms = new Dictionary<(Term Name, Term Encoding), Term>();

        Term ResolveAtom(Term name, Term requestedEncoding)
            => atoms.TryGetValue((name, requestedEncoding), out var text)
                ? text : throw new AtomNeeded(name, requestedEncoding);

        var printer = new ProcLibReportPrettyPrinter(
            context.Runtime,
            !write && field.Strings,
            Entries,
            UseAtomWriter ? ResolveAtom : null
        );
        while (true)
        {
            try
            {
                occurrence = 0;
                Term rendered = printer.Render(
                    value,
                    I(depth),
                    encoding,
                    new Integer(allowed),
                    write ? 0 : field.Width ?? M.DefaultWidth,
                    write ? 1 : field.Precision ?? (int)BigInteger.Min(indent + 1, int.MaxValue)
                );

                return write ? await TermField(rendered, field) : rendered;
            }
            catch (AtomNeeded atom)
            {
                atoms.Add((atom.Value, atom.Encoding), await AtomText(atom.Value, atom.Encoding));
            }
            catch (OrderNeeded request)
            {
                sorted.Add(await Sorted(request.Map, field.Order));
            }
        }
    }

    private async ValueTask<IReadOnlyList<KeyValuePair<Term, Term>>> Sorted(MapTerm map, Term order)
    {
        Term iterator;
        try
        {
            iterator = await context.Runtime.Modules.Call(
                context,
                MapModuleNames.Module,
                M.Iterator,
                map,
                order
            );
        }
        catch (ErlangException) when (request is not null && order is FunctionTerm { Arity: 2 }
            && map.Entries.Count > 1 && context.Runtime.Modules.HasExport(MapModuleNames.Module, M.Iterator, 2)
            && context.Runtime.LibrarySelection.Modules.Any(item =>
                item.Module == MapModuleNames.Module && item.Backend == RuntimeModuleBackend.Managed))
        {
            // This iterator calls lists:sort/2 through its local implementation.
            // An undef or system_limit raised here can be the comparator's
            // own reason. Keep a missing MFA or a field size guard distinct.
            request.ComparatorFailed = true;
            throw;
        }

        return ReadIterator(iterator);
    }

    private IReadOnlyList<KeyValuePair<Term, Term>> ReadIterator(Term iterator)
    {
        var items = new List<KeyValuePair<Term, Term>>();
        while (true)
        {
            var result = MapIteration.Next(iterator, context.Runtime);
            if (result is Atom { Name: N.None }) return items;
            if (result is not TupleTerm { Items: [var key, var value, var next] }) throw Invalid();
            items.Add(new(key, value));
            iterator = next;
        }
    }
}
