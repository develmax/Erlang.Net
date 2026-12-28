// OTP 29.2.1 lib/stdlib/src/erl_anno.erl. Copyright Ericsson AB.
// See licenses/OTP-LICENSE.txt and the retained source.
using static Erlang.ErlAnnoNames;

namespace Erlang;

internal static class ErlAnnoModule
{
    internal static void Register(ModuleRegistry registry)
        => registry.InstallPreloaded(target =>
        {
            void Add(int arity, params string[] names)
            {
                foreach (var name in names)
                    target.RegisterReviewedManagedLibrary789(
                        Module,
                        name,
                        arity,
                        (context, args) => Invoke(context, name, args)
                    );
            }

            Add(
                1,
                New,
                FromTerm,
                ToTerm
            );
            Add(
                1,
                IsAnno,
                Location,
                Line
            );
            Add(
                1,
                Column,
                Generated,
                Text
            );
            Add(
                1,
                Record,
                ErlAnnoNames.File,
                EndLocation
            );
            Add(2, SetLine, SetLocation);
            Add(2, SetEndLocation, SetFile);
            Add(
                2,
                SetGenerated,
                SetRecord,
                SetText
            );
        });

    private static bool ValidLocation(Term value) => value switch
    {
        Integer line => line.Value >= 0,
        TupleTerm { Items.Count: 2 } pair => pair.Items[0] is Integer l && l.Value >= 0
            && pair.Items[1] is Integer c && c.Value > 0,
        _ => false
    };

    private static bool Valid(string key, Term value) => key switch
    {
        Location or EndLocation => ValidLocation(value),
        Generated or Record => value is Atom { Name: True },
        Text => value is Cons or Nil,
        ErlAnnoNames.File => value is Cons or Nil or BitString { IsBinary: true },
        _ => false
    };

    private static async ValueTask<bool> IsAnnotation(ProcessContext context, Term value)
    {
        if (ValidLocation(value))
            return true;
        bool found = false;
        while (value is Cons cell)
        {
            await context.ReduceAsync();
            if (cell.Head is not TupleTerm { Items.Count: 2 } pair || pair.Items[0] is not Atom key
                || !Valid(key.Name, pair.Items[1]))
                return false;
            found |= key.Name == Location;
            value = cell.Tail;
        }

        return found && value is Nil;
    }

    private static async ValueTask<Term> Get(ProcessContext context, Term anno, string key)
    {
        Term fallback = key switch
        {
            Location => Term.I(0),
            Generated or Record => Term.A(False),
            _ => Term.A(Undefined)
        };
        if (ValidLocation(anno))
            return key == Location ? anno : fallback;

        return await Find(
            context,
            anno,
            key,
            fallback
        );
    }

    private static async ValueTask<Term> Find(
        ProcessContext context,
        Term anno,
        string key,
        Term fallback
    )
    {
        Term result = await context.Runtime.Modules.Call(
            context,
            ListModuleNames.Module,
            Keyfind,
            Term.A(key),
            Term.I(1),
            anno
        );

        return result switch
        {
            Atom { Name: False } => fallback,
            TupleTerm { Items.Count: 2 } pair => pair.Items[1],
            _ => throw new ErlangException(Term.Tuple(Term.A(TryClause), result))
        };
    }

    private static async ValueTask<Term> Invoke(ProcessContext context, string name, IReadOnlyList<Term> args)
    {
        var anno = args[^1];
        switch (name)
        {
            case New:
                return ValidLocation(anno) ? anno : throw new ErlangException(Badarg);
            case FromTerm:
                if (anno is Integer old && old.Value < 0)
                    return Term.List(Term.Tuple(Term.A(Generated), Term.A(True)), Term.Tuple(Term.A(Location), new Integer(-old.Value)));

                return anno;
            case ToTerm:
                return anno;
            case IsAnno:
                return CoreModules.Boolean(await IsAnnotation(context, anno));
            case Line or Column:
                var loc = await Get(context, anno, Location);
                if (loc is TupleTerm { Items.Count: 2 } pair)
                    return pair.Items[name == Line ? 0 : 1];

                return name == Line ? loc : Term.A(Undefined);
            case EndLocation:
                var end = await Get(context, anno, EndLocation);
                if (end is not Atom { Name: Undefined })
                    return end;
                var text = await Get(context, anno, Text);
                if (text is Atom { Name: Undefined })
                    return text;

                return await Advance(context, await Get(context, anno, Location), text);
            default:
                if (args.Count == 1)
                    return await Get(context, anno, name);

                return await Set(context, name, args);
        }
    }

    private static async ValueTask<Term> Advance(ProcessContext context, Term location, Term text)
    {
        var pair = location as TupleTerm;
        Term line = pair?.Items.Count == 2 ? pair.Items[0] : location;
        Term? column = pair?.Items.Count == 2 ? pair.Items[1] : null;
        while (text is Cons cell)
        {
            await context.ReduceAsync();
            if (cell.Head is Integer c && c.Value == 10)
            {
                line = line is Integer l ? new Integer(l.Value + 1) : throw new ErlangException(Badarith);
                if (column is not null)
                    column = Term.I(1);
            }
            else if (column is not null)
                column = column is Integer n ? new Integer(n.Value + 1) : throw new ErlangException(Badarith);
            text = cell.Tail;
        }
        if (text is not Nil)
            throw new ErlangException(ErlangErrorReasons.FunctionClause);

        return column is null ? line : Term.Tuple(line, column);
    }

    private static async ValueTask<Term> Set(ProcessContext context, string name, IReadOnlyList<Term> args)
    {
        Term anno = args[1];
        Term value = args[0];
        if (name == SetLine && await Get(context, anno, Location) is TupleTerm { Items.Count: 2 } pair)
            value = Term.Tuple(value, pair.Items[1]);
        string key = name switch
        {
            SetLine or SetLocation => Location,
            SetEndLocation => EndLocation,
            SetGenerated => Generated,
            SetRecord => Record,
            SetFile => ErlAnnoNames.File,
            SetText => Text,
            _ => throw new ErlangException(Badarg)
        };
        bool reset = key is Generated or Record && value is Atom { Name: False };
        if (!reset && !Valid(key, value))
            throw new ErlangException(Badarg);
        if (ValidLocation(anno))
        {
            if (key == Location)
                return value;
            anno = Term.List(Term.Tuple(Term.A(Location), anno));
        }
        if (anno is not Cons)
            throw new ErlangException(Badarg);

        var item = Term.A(key);
        var entry = Term.Tuple(item, value);
        Term result;
        if (reset)
            result = await context.Runtime.Modules.Call(
                context,
                ListModuleNames.Module,
                Keydelete,
                item,
                Term.I(1),
                anno
            );
        else if (await Find(
            context,
            anno,
            key,
            Term.A(Undefined)
        ) is Atom { Name: Undefined })
            result = new Cons(entry, anno);
        else
            result = await context.Runtime.Modules.Call(
                context,
                ListModuleNames.Module,
                Keyreplace,
                item,
                Term.I(1),
                anno,
                entry
            );

        if (result is Cons { Tail: Nil, Head: TupleTerm { Items.Count: 2 } single } && single.Items[0] is Atom { Name: Location })
            return single.Items[1];

        return result;
    }
}
