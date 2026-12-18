using System.Collections.Immutable;
using System.Numerics;
using System.Text;

namespace Erlang.Compiler.Passes;

/// <summary>
/// Private immutable value representation used only by the translated passes.
/// Atoms are strings, integers are canonical long or BigInteger, and a tuple
/// is an object array. Arrays are never modified after escaping a constructor.
/// Only the compiler boundary, ETF and bit syntax convert to public Term values.
/// </summary>
internal static partial class PassPrimitives
{
    // This control value never crosses the pass boundary as an Erlang term.
    // Ordinary callers enter through CompleteTransfers; tail edges call the
    // next step directly to keep the CLR stack independent of the token count.
    private sealed class TailTransfer(Func<object> invoke, object? head = null, Func<object, object>? resume = null)
    {
        internal bool HasContinuation => head is not null || resume is not null;

        internal object Resume(object value) => resume is null ? new Link(head!, value) : resume(value);

        internal object Invoke() => invoke();
    }

    internal static object Transfer(Func<object> invoke) => new TailTransfer(invoke);

    internal static object TransferCons(object head, Func<object> invoke) => new TailTransfer(invoke, head);

    internal static object TransferAfter(Func<object> invoke, Func<object, object> resume) =>
        new TailTransfer(invoke, resume: resume);

    internal static object CompleteTransfers(object result)
    {
        Stack<TailTransfer>? pending = null;
        while (result is TailTransfer next)
        {
            if (next.HasContinuation)
            {
                (pending ??= new()).Push(next);
            }

            result = next.Invoke();
        }

        // Construct the spine only after a successful tail result. A fault
        // discards all pending constructors, as in the original expression.
        while (pending is not null && pending.TryPop(out TailTransfer? item))
        {
            result = item.Resume(result);
        }

        return result;
    }

    public static readonly object Empty = new object();
    internal sealed class Link(object head, object tail)
    {
        public readonly object Head = head, Tail = tail;
    }

    internal sealed class Table
    {
        public static readonly Table Empty = new(ImmutableDictionary.Create<object, object>(Exact.Instance));
        public readonly ImmutableDictionary<object, object> Items;

        public Table(ImmutableDictionary<object, object> items) => Items = items;

        public int Count => Items.Count;

        public bool Find(object k, out object v) => Items.TryGetValue(k, out v!);

        public object Get(object k) => Find(k, out var v) ? v : throw Failure(ErlangErrorReasons.BadKey, k);

        public Table Set(object k, object v, bool exact = false)
        {
            if (exact && !Items.ContainsKey(k))
            {
                throw Failure(ErlangErrorReasons.BadKey, k);
            }

            return new(Items.SetItem(k, v));
        }

        public Table Remove(object k) => new(Items.Remove(k));

        public object[] Sorted() => Items.Keys.OrderBy(k => k, Exact.Instance).ToArray();
    }

    internal sealed class Closure(
        int arity,
        Func<object[], object> body,
        string? module = null,
        string? name = null
    )
    {
        public bool Export { get; init; }

        public readonly int Arity = arity;
        public readonly Func<object[], object> Body = body;
        public readonly string? Module = module, Name = name;
        public readonly long Id = ++counter;
    }

    // Each compilation runs on a fresh worker. Private child sessions share
    // the ordering of closures with their parent, independently of other files.
    [ThreadStatic]
    private static long counter;
    internal sealed class Fault(
        object reason,
        string kind = ErlangExceptionClasses.Error,
        object? stack = null,
        string? message = null
    ) : Exception(message ?? Show(reason))
    {
        public object Reason = reason;
        public string Kind = kind;
        public object Trace = stack ?? Empty;
        public object Triple
        {
            get
            {
                Local.Caught = this;

                return new object[]
                {
                    Kind,
                    Reason,
                    Trace
                };
            }
        }
    }

    public static Fault Failure(string reason) => new(reason);

    public static Fault Failure(string tag, object x) => new(new object[] { tag, x });

    public static Fault NoClause(string m, string f, object[] args) => new(ErlangErrorReasons.FunctionClause, message: PassDiagnostics.MissingClause(m, f, Show(args)));

    public static object Bool(bool b) => b ? "true" : "false";

    public static bool Truth(object t) => t is "true" ? true : t is "false" ? false : throw Failure(ErlangErrorReasons.BadArgument);

    public static bool Guard(Func<object> test)
    {
        try
        {
            return test() is "true";
        }
        catch (Fault)
        {
            return false;
        }
    }

    public static object Evaluate(Func<object> f) => f();

    public static object CatchValue(Func<object> f)
    {
        try
        {
            return f();
        }
        catch (Fault ex)
        {
            return ex.Kind == ErlangExceptionClasses.Throw ? ex.Reason : new object[]
            {
                CatchResultAtoms.Exit,
                ex.Kind == ErlangExceptionClasses.Exit ? ex.Reason : new object[]
                {
                    ex.Reason,
                    ex.Trace
                }
            };
        }
    }

    public static object Apply(object f, object[] args) => f is Closure c ? c.Arity == args.Length ? c.Body(args) : throw Failure(ErlangErrorReasons.BadArity, f) : throw Failure(ErlangErrorReasons.BadFunction, f);

    public static bool IsRecord(object v, string s, int n) => v is object[] t && t.Length == n && n > 0 && s.Equals(t[0]);

    public static object[] Record(object v, string s, int n) => IsRecord(v, s, n) ? (object[])v : throw Failure(RecordAtoms.BadRecord, v);

    public static Table ExpectMap(object t) => t as Table ?? throw Failure(ErlangErrorReasons.BadMap, t);

    public static object MapOf(params object[] pairs)
    {
        var map = Table.Empty;
        for (int i = 0; i < pairs.Length; i += 2)
        {
            map = map.Set(pairs[i], pairs[i + 1]);
        }

        return map;
    }

    public static object MapFromPairs(IEnumerable<object> pairs)
    {
        var map = Table.Empty;
        foreach (var p in pairs)
        {
            if (p is not object[] { Length: 2 } kv)
            {
                throw Failure(ErlangErrorReasons.BadArgument);
            }

            map = map.Set(kv[0], kv[1]);
        }

        return map;
    }

    public static IEnumerable<object> MapItems(object input)
    {
        if (input is Iter or "none" or object[])
        {
            while (input is not "none")
            {
                object next = input is Iter it ? it.Next() : input;
                if (next is "none")
                {
                    yield break;
                }

                if (next is not object[] { Length: 3 } row)
                {
                    throw Failure(ErlangErrorReasons.BadMap, input);
                }

                yield return new object[]
                {
                    row[0],
                    row[1]
                };
                input = row[2];
            }

            yield break;
        }

        Table m = ExpectMap(input);
        foreach (var k in m.Sorted())
        {
            yield return new object[]
            {
                k,
                m.Get(k)
            };
        }
    }

    public static object Text(string text) => From(text.EnumerateRunes().Select(x => (object)(long)x.Value));

    public static object ListOn(object tail, object[] items)
    {
        for (int i = items.Length - 1; i >= 0; i--)
        {
            tail = new Link(items[i], tail);
        }

        return tail;
    }

    public static object From(IEnumerable<object> items) => ListOn(Empty, items.ToArray());

    public static IEnumerable<object> Each(object t)
    {
        while (t is Link link)
        {
            yield return link.Head;
            t = link.Tail;
        }

        if (t != Empty)
        {
            throw Failure(ErlangErrorReasons.BadArgument);
        }
    }

    public static IEnumerable<object> ZipAll(params IEnumerable<object>[] iterables)
    {
        var xs = iterables.Select(x => x.GetEnumerator()).ToArray();
        try
        {
            while (true)
            {
                int count = 0;
                foreach (var x in xs)
                {
                    if (x.MoveNext())
                    {
                        count++;
                    }
                }

                if (count == 0)
                {
                    yield break;
                }

                if (count != xs.Length)
                {
                    throw Failure(ComprehensionErrorReasons.BadGenerators);
                }

                yield return xs.Select(x => x.Current).ToArray();
            }
        }
        finally
        {
            foreach (var x in xs)
            {
                x.Dispose();
            }
        }
    }

    public static string Show(object t, int depth = 6, int width = 12)
    {
        if (t == Empty)
        {
            return "[]";
        }

        if (depth < 0)
        {
            return "...";
        }

        string Repr(object x) => Show(x, depth - 1, width);
        switch (t)
        {
            case Link:
                var parts = new List<string>();
                while (t is Link a && parts.Count < width)
                {
                    parts.Add(Repr(a.Head));
                    t = a.Tail;
                }

                return "[" + string.Join(",", parts) + (t == Empty ? "" : "|" + (t is Link ? "..." : Repr(t))) + "]";
            case object[] u:
                return "{" + string.Join(",", u.Take(width).Select(Repr)) + (u.Length > width ? ",..." : "") + "}";
            case Table m:
                return "#{" + string.Join(",", m.Items.Take(width).Select(kv => Repr(kv.Key) + "=>" + Repr(kv.Value))) + "}";
            case BitString b:
                return "<<" + b.BitLength + ">>";
            case Closure f:
                return "#Fun<" + f.Module + ":" + f.Name + "/" + f.Arity + ">";
            default:
                return t?.ToString() ?? "null";
        }
    }

    internal sealed class Exact : IEqualityComparer<object>, IComparer<object>
    {
        public static readonly Exact Instance = new();

        bool IEqualityComparer<object>.Equals(object? x, object? y) => Same(x!, y!);

        public int GetHashCode(object x) => Hash(x);

        public int Compare(object? x, object? y) => Cmp(x!, y!, true);
    }

    // A lightweight internal hash. Distinct maps with equal entries must hash
    // alike regardless of insertion order. Erlang phash uses ErlangPortableHash.
    public static int Hash(object x)
    {
        int h = 0;
        unchecked
        {
            switch (x)
            {
                case Link:
                    while (x is Link c)
                    {
                        h = h * 31 + Hash(c.Head);
                        x = c.Tail;
                    }

                    return h * 31 + Hash(x);
                case object[] values:
                    foreach (var v in values)
                    {
                        h = h * 31 + Hash(v);
                    }

                    return h * 31 + values.Length;
                case Table m:
                    foreach (var kv in m.Items)
                    {
                        h ^= (Hash(kv.Key) * 31 + Hash(kv.Value));
                    }

                    return h;
                case Closure f when f.Name != null:
                    return HashCode.Combine(f.Module, f.Name, f.Arity);
                default:
                    return x.GetHashCode();
            }
        }
    }

    public static bool Same(object a, object b)
    {
        while (a != b)
        {
            switch (a)
            {
                case Link cell when b is Link other:
                    if (!Same(cell.Head, other.Head))
                    {
                        return false;
                    }

                    a = cell.Tail;
                    b = other.Tail;
                    continue;
                case string s:
                    return b is string z && s == z;
                case long l:
                    return b is long r && l == r;
                case double d:
                    return b is double g && BitConverter.DoubleToInt64Bits(d) == BitConverter.DoubleToInt64Bits(g);
                case object[] x when b is object[] y:
                    if (x.Length != y.Length)
                    {
                        return false;
                    }

                    for (int i = 0; i < x.Length; i++)
                    {
                        if (!Same(x[i], y[i]))
                        {
                            return false;
                        }
                    }

                    return true;
                case Table m when b is Table n:
                    if (m.Count != n.Count)
                    {
                        return false;
                    }

                    foreach (var kv in m.Items)
                    {
                        if (!n.Find(kv.Key, out object value) || !Same(kv.Value, value))
                        {
                            return false;
                        }
                    }

                    return true;
                case Closure f when b is Closure k:
                    return f.Name != null && f.Name == k.Name && f.Export == k.Export && f.Module == k.Module && f.Arity == k.Arity;
                default:
                    return a.Equals(b);
            }
        }

        return true;
    }

    private static int Order(object t) => t switch
    {
        long or BigInteger => 0,
        double => 1,
        string => 2,
        Closure => 3,
        object[] => 4,
        Table => 5,
        Link => 7,
        BitString => 8,
        _ => 6
    };

    public static int Cmp(object a, object b, bool exact = false)
    {
        while (a != b)
        {
            int kind = Order(a), other = Order(b);
            if (kind != other)
            {
                if (kind <= 1 && other <= 1 && !exact)
                {
                    return ToTerm(a).CompareTo(ToTerm(b));
                }

                return kind.CompareTo(other);
            }

            switch (a)
            {
                case long l when b is long r:
                    return l.CompareTo(r);
                case long or BigInteger:
                    return Big(a).CompareTo(Big(b));
                case double d:
                    int c = d.CompareTo((double)b);

                    return c != 0 || !exact ? c : BitConverter.DoubleToInt64Bits(d).CompareTo(BitConverter.DoubleToInt64Bits((double)b));
                case string s:
                    string otherAtom = (string)b;
                    // The fast path is exact for ASCII. Supplementary characters
                    // must be compared as code points rather than UTF-16 units.
                    if (System.Text.Ascii.IsValid(s) && System.Text.Ascii.IsValid(otherAtom))
                    {
                        return string.CompareOrdinal(s, otherAtom);
                    }

                    return TermOrder.Compare(Term.A(s), Term.A(otherAtom), exact: true);
                case Closure f:
                    return Same(a, b) ? 0 : f.Id.CompareTo(((Closure)b).Id);
                case Link left:
                    var right = (Link)b;
                    var head = Cmp(left.Head, right.Head, exact);
                    if (head != 0)
                    {
                        return head;
                    }

                    a = left.Tail;
                    b = right.Tail;
                    continue;
                case object[] t:
                    var u = (object[])b;
                    if (t.Length != u.Length)
                    {
                        return t.Length.CompareTo(u.Length);
                    }

                    for (int i = 0; i < t.Length; i++)
                    {
                        int delta = Cmp(t[i], u[i], exact);
                        if (delta != 0)
                        {
                            return delta;
                        }
                    }

                    return 0;
                case Table m:
                    var n = (Table)b;
                    if (m.Count != n.Count)
                    {
                        return m.Count.CompareTo(n.Count);
                    }

                    var keys = m.Sorted();
                    int keysOrder = Cmp(keys, n.Sorted(), true);
                    if (keysOrder != 0)
                    {
                        return keysOrder;
                    }

                    foreach (var key in keys)
                    {
                        int delta = Cmp(m.Get(key), n.Get(key), exact);
                        if (delta != 0)
                        {
                            return delta;
                        }
                    }

                    return 0;
                case BitString bs:
                    return bs.CompareTo((BitString)b);
                default:
                    return 0;
            }
        }

        return 0;
    }
}
