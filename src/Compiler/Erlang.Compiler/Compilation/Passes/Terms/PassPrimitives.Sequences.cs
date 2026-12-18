using System.Numerics;
using System.Globalization;

namespace Erlang.Compiler.Passes;

internal static partial class PassPrimitives
{
    public static object Rev(object a, object tail)
    {
        while (a is Link cell)
        {
            tail = new Link(cell.Head, tail);
            a = cell.Tail;
        }

        if (a != Empty)
        {
            throw Failure(ErlangErrorReasons.BadArgument);
        }

        return tail;
    }

    static IEnumerable<object> Flatten(object v)
    {
        foreach (var x in Each(v))
        {
            if (x is Link || x == Empty)
            {
                foreach (var y in Flatten(x))
                {
                    yield return y;
                }
            }
            else
            {
                yield return x;
            }
        }
    }

    static object[] Tup(object x) => x as object[] ?? throw Failure(ErlangErrorReasons.BadArgument);

    internal static object Element(object x, int k) => x is object[] tuple && k >= 1 && k <= tuple.Length ? tuple[k - 1] : throw Failure(ErlangErrorReasons.BadArgument);

    static object ListFunction(string name, object[] args)
    {
        var a = args[0];
        object b = args.Length > 1 ? args[1] : Empty, c = args.Length > 2 ? args[2] : Empty;

        int Size(object t) => Int(t);

        object Key(object x) => Element(x, Size(a));

        object Value(object item) => Apply(a, [item]);

        bool Test(object item) => Truth(Value(item));
        switch (name)
        {
            case "append" when args.Length == 2:
                return Append(a, b);
            case "subtract":
                return Binary("--", a, b);
            case "append":
                var outer = Each(a).ToList();
                object result = Empty;
                for (int i = outer.Count - 1; i >= 0; i--)
                {
                    result = i == outer.Count - 1 ? outer[i] : Append(outer[i], result);
                }

                return result;
            case "reverse":
                return Rev(a, b);
            case "member":
                return Bool(Each(b).Any(x => Same(a, x)));
            case "sum":
                return Each(a).Aggregate((object)0L, (total, item) => Binary("+", total, item));
            case "nth":
                if (Size(a) < 1)
                {
                    throw Failure(ErlangErrorReasons.FunctionClause);
                }

                for (int n = Size(a); n > 1; n--)
                {
                    b = b is Link link ? link.Tail : throw Failure(ErlangErrorReasons.FunctionClause);
                }

                return b is Link h ? h.Head : throw Failure(ErlangErrorReasons.FunctionClause);
            case "last":
                return Each(a).Last();
            case "min":
            case "max":
                return Each(a).Aggregate((p, q) => (name == "min" ? Cmp(p, q) > 0 : Cmp(p, q) < 0) ? q : p);
            case "duplicate":
                return From(Enumerable.Repeat(b, Size(a)));
            case "seq":
                return From(Enumerable.Range(Size(a), Size(b) - Size(a) + 1).Select(x => (object)(long)x));
            case "flatten":
                return args.Length == 1 ? From(Flatten(a)) : ListOn(b, Flatten(a).ToArray());
            case "flatlength":
                return (long)Flatten(a).Count();
            case "prefix":
                while (a is Link preTail && b is Link sequence && Same(preTail.Head, sequence.Head))
                {
                    a = preTail.Tail;
                    b = sequence.Tail;
                }

                if ((a != Empty && a is not Link) || (b != Empty && b is not Link))
                {
                    throw Failure(ErlangErrorReasons.FunctionClause);
                }

                return Bool(a == Empty);
            case "suffix":
                var pattern = Each(a).ToArray();
                var text = Each(b).ToArray();

                return Bool(text.Length >= pattern.Length && text.Skip(text.Length - pattern.Length).SequenceEqual(pattern, Exact.Instance));
            case "join":
                var joined = new List<object>();
                foreach (object item in Each(b))
                {
                    if (joined.Count != 0)
                    {
                        joined.Add(a);
                    }
                    joined.Add(item);
                }

                return From(joined);
            case "concat":
                return From(Each(a).SelectMany(x => Each(x switch
                {
                    string s => Text(s),
                    long or BigInteger or double => Text(Convert.ToString(x, CultureInfo.InvariantCulture)!),
                    _ => x
                })));
            case "enumerate":
                return From(Each(args[^1]).Select((item, i) => new object[] { Binary("+", a, Binary("*", (long)i, args.Length == 2 ? 1L : b)), item }));
            case "zip":
                return From(ZipAll(Each(a), Each(b)));
            case "unzip":
                var pairs = Each(a).Select(Tup).ToList();

                return new object[]
                {
                    From(pairs.Select(p => p[0])),
                    From(pairs.Select(p => p[1]))
                };
            case "all":
                return Bool(Each(b).All(Test));
            case "any":
                return Bool(Each(b).Any(Test));
            case "search":
                foreach (var it in Each(b))
                {
                    if (Test(it))
                    {
                        return new object[]
                        {
                            "value",
                            it
                        };
                    }
                }

                return "false";
            case "map":
                return From(Each(b).Select(Value));
            case "uniq" when args.Length == 1:
                return From(Each(a).Distinct(Exact.Instance));
            case "uniq":
                if (a is not Closure { Arity: 1 })
                {
                    throw Failure(ErlangErrorReasons.FunctionClause);
                }

                // lists:uniq/2 keeps the first element for each exact key.
                // Evaluate the key once even for later duplicates.
                return From(Each(b).DistinctBy(Value, Exact.Instance));
            case "nthtail":
                int skip = Int(a);
                if (skip < 0)
                {
                    throw Failure(ErlangErrorReasons.FunctionClause);
                }

                for (int offset = 0; offset < skip; offset++)
                {
                    b = b is Link consCell ? consCell.Tail : throw Failure(ErlangErrorReasons.FunctionClause);
                }

                return b;
            case "filtermap":
                var filtered = new List<object>();
                foreach (var it in Each(b))
                {
                    var tested = Value(it);
                    if (tested is "true")
                    {
                        filtered.Add(it);
                    }
                    else if (tested is object[] { Length: 2 } pair && pair[0] is "true")
                    {
                        filtered.Add(pair[1]);
                    }
                    else if (tested is not "false")
                    {
                        throw Failure(ErlangErrorReasons.CaseClause, tested);
                    }
                }

                return From(filtered);
            case "filter":
                return From(Each(b).Where(Test));
            case "flatmap":
                return From(Each(b).SelectMany(item => Each(Value(item))));
            case "foreach":
                foreach (var it in Each(b))
                {
                    Value(it);
                }

                return "ok";
            case "foldl":
                foreach (var it in Each(c))
                {
                    b = Apply(a, [it, b]);
                }

                return b;
            case "foldr":
                foreach (var it in Each(c).Reverse())
                {
                    b = Apply(a, [it, b]);
                }

                return b;
            case "mapfoldl":
                var mapped = new List<object>();
                foreach (var it in Each(c))
                {
                    var pair = Tup(Apply(a, [it, b]));
                    mapped.Add(pair[0]);
                    b = pair[1];
                }

                return new object[]
                {
                    From(mapped),
                    b
                };
            case "partition":
                var yes = new List<object>();
                var no = new List<object>();
                foreach (var it in Each(b))
                {
                    (Test(it) ? yes : no).Add(it);
                }

                return new object[]
                {
                    From(yes),
                    From(no)
                };
            case "dropwhile":
            case "takewhile":
            case "splitwith":
                object kept = Empty;
                while (b is Link test && Test(test.Head))
                {
                    kept = new Link(test.Head, kept);
                    b = test.Tail;
                }

                if (name == "dropwhile")
                {
                    return b;
                }

                kept = Rev(kept, Empty);

                return name == "splitwith" ? new object[]
                {
                    kept,
                    b
                }

                : kept;
            case "split":
                var acc = new List<object>();
                for (int i = 0; i < Size(a); i++)
                {
                    if (b is not Link test)
                    {
                        throw Failure(ErlangErrorReasons.BadArgument);
                    }

                    acc.Add(test.Head);
                    b = test.Tail;
                }

                return new object[]
                {
                    From(acc),
                    b
                };
            case "sublist":
                return From(Each(a).Skip(Size(b) - 1).Take(Size(c)));
            case "droplast":
                return From(Each(a).SkipLast(1));
            case "delete":
                var copy = Each(b).ToList();
                int at = copy.FindIndex(x => Same(a, x));
                if (at >= 0)
                {
                    copy.RemoveAt(at);
                }

                return From(copy);
            case "keydelete":
            case "keysearch":
            case "keyfind":
            case "keymember":
            case "keyreplace":
            case "keytake":
                var prefix = new List<object>();
                for (var t = c; t is Link part; t = part.Tail)
                {
                    if (part.Head is object[] row && row.Length >= Size(b) && Cmp(row[Size(b) - 1], a) == 0)
                    {
                        if (name == "keysearch")
                        {
                            return new object[] { "value", row };
                        }

                        if (name == "keyfind")
                        {
                            return row;
                        }

                        if (name == "keymember")
                        {
                            return "true";
                        }

                        var suffix = part.Tail;
                        if (name == "keyreplace")
                        {
                            suffix = new Link(args[3], suffix);
                        }

                        var rest = ListOn(suffix, prefix.ToArray());

                        return name == "keytake" ? new object[]
                        {
                            "value",
                            row,
                            rest
                        }

                        : rest;
                    }

                    prefix.Add(part.Head);
                }

                return name is "keymember" or "keyfind" or "keysearch" or "keytake" ? "false" : c;
            case "merge":
            case "keysort":
            case "ukeysort":
            case "sort":
            case "usort":
            case "umerge":
                bool custom = name == "sort" && args.Length == 2;
                var compare = Comparer<object>.Create((x, y) => custom ? (Truth(Apply(a, [x, y])) ? Truth(Apply(a, [y, x])) ? 0 : -1 : 1) : Cmp(x, y));
                var entries = name is "merge" or "umerge" ? (args.Length == 1 ? Each(a).SelectMany(Each) : Each(a).Concat(Each(b))) : Each(args[^1]);
                bool keys = name.Contains("key");
                Func<object, object> key = keys ? Key : x => x;
                var sorted = entries.OrderBy(key, compare);
                if (name[0] != 'u')
                {
                    return From(sorted);
                }

                List<object> output = [];
                foreach (var item in sorted)
                {
                    if (output.Count == 0 || compare.Compare(key(output[^1]), key(item)) != 0)
                    {
                        output.Add(item);
                    }
                }

                return From(output);
        }

        throw new NotSupportedException(PassDiagnostics.MissingPrimitive("lists", name, args.Length));
    }

    private sealed class Iter(Table m, object[] keys, int i)
    {
        public object Next() => i >= keys.Length ? "none" : new object[]
        {
            keys[i],
            m.Get(keys[i]),
            new Iter(m, keys, i + 1)
        };
    }

    static object Maps(string name, object[] args)
    {
        object a = args.Length > 0 ? args[0] : Empty, b = args.Length > 1 ? args[1] : Empty, c = args.Length > 2 ? args[2] : Empty;
        switch (name)
        {
            case "new":
                return Table.Empty;
            case "get":
                return ExpectMap(b).Find(a, out var found) ? found : args.Length == 3 ? c : throw Failure(ErlangErrorReasons.BadKey, a);
            case "find":
                return ExpectMap(b).Find(a, out var v) ? new object[]
                {
                    "ok",
                    v
                }

                : "error";
            case "is_key":
                return Bool(ExpectMap(b).Find(a, out _));
            case "size":
                return (long)ExpectMap(a).Count;
            case "update":
                return ExpectMap(c).Set(a, b, exact: true);
            case "put":
                return ExpectMap(c).Set(a, b);
            case "remove":
                return ExpectMap(b).Remove(a);
            case "take":
                return ExpectMap(b).Find(a, out var taken) ? new object[]
                {
                    taken,
                    ExpectMap(b).Remove(a)
                }

                : "error";
            case "update_with":
                var map = ExpectMap(args[^1]);

                return map.Set(a, map.Find(a, out var current) ? Apply(b, [current]) : args.Length == 4 ? c : throw Failure(ErlangErrorReasons.BadKey, a));
            case "to_list":
                return From(MapItems(a));
            case "keys":
                return From(ExpectMap(a).Sorted());
            case "values":
                var t = ExpectMap(a);

                return From(t.Sorted().Select(t.Get));
            case "from_list":
                return MapFromPairs(Each(a));
            case "from_keys":
                var m = Table.Empty;
                foreach (var k in Each(a))
                {
                    m = m.Set(k, b);
                }

                return m;
            case "groups_from_list":
                var groups = Table.Empty;
                foreach (var item in Each(b).Reverse())
                {
                    var k = Apply(a, [item]);
                    groups = groups.Set(k, new Link(item, groups.Find(k, out var old) ? old : Empty));
                }

                return groups;
            case "with":
                var selected = Table.Empty;
                foreach (var k in Each(a))
                {
                    if (ExpectMap(b).Find(k, out var val))
                    {
                        selected = selected.Set(k, val);
                    }
                }

                return selected;
            case "without":
                var left = ExpectMap(b);
                foreach (var k in Each(a))
                {
                    left = left.Remove(k);
                }

                return left;
            case "intersect":
                var matches = Table.Empty;
                foreach (var kv in ExpectMap(b).Items)
                {
                    if (ExpectMap(a).Find(kv.Key, out _))
                    {
                        matches = matches.Set(kv.Key, kv.Value);
                    }
                }

                return matches;
            case "merge":
            case "merge_with":
                var result = ExpectMap(args[^2]);
                foreach (var kv in ExpectMap(args[^1]).Items)
                {
                    result = result.Set(kv.Key, name == "merge_with" && result.Find(kv.Key, out var x) ? Apply(a, [kv.Key, x, kv.Value]) : kv.Value);
                }

                return result;
            case "iterator":
                var src = ExpectMap(a);
                var keys = src.Sorted();
                if (b is "reversed")
                {
                    Array.Reverse(keys);
                }

                return new Iter(src, keys, 0);
            case "next":
                return a is Iter iter ? iter.Next() : a;
            case "fold":
                foreach (var row in MapItems(c))
                {
                    var pair = (object[])row;
                    b = Apply(a, [pair[0], pair[1], b]);
                }

                return b;
        }

        throw new NotSupportedException(PassDiagnostics.MissingPrimitive("maps", name, args.Length));
    }
}
