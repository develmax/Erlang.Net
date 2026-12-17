using System.Numerics;
using System.Text;

namespace Erlang.Compiler.Passes;

internal static partial class PassPrimitives
{
    // Bound materialization just as the runtime bounds oversized shift results.
    private const int MaximumMaterializedShift = 1 << 24;

    public static object Narrow(BigInteger i) => i >= long.MinValue && i <= long.MaxValue ? (object)(long)i : i;

    public static BigInteger Big(object a) => a switch
    {
        long n => n,
        BigInteger i => i,
        _ => throw Failure(ErlangErrorReasons.BadArithmetic)
    };

    public static int Int(object a) => a is long n && n >= int.MinValue && n <= int.MaxValue ? (int)n : throw Failure(ErlangErrorReasons.BadArgument);

    public static double Num(object a) => a switch
    {
        long n => n,
        double d => d,
        BigInteger i => new Integer(i).TryToDouble(out double converted) ? converted : throw Failure(ErlangErrorReasons.BadArithmetic),
        _ => throw Failure(ErlangErrorReasons.BadArithmetic)
    };

    public static object Finite(double value) => double.IsFinite(value) ? value : throw Failure(ErlangErrorReasons.BadArithmetic);

    public static object Unary(string op, object a) => op switch
    {
        "not" => Bool(!Truth(a)),
        "bnot" => Narrow(~Big(a)),
        "-" when a is double d => -d,
        "-" => Narrow(-Big(a)),
        "+" when a is long or double or BigInteger => a,
        _ => throw Failure(ErlangErrorReasons.BadArithmetic)
    };

    public static object Binary(string op, object a, object b)
    {
        if (a is long i && b is long j && i >= int.MinValue && i <= int.MaxValue && j >= int.MinValue && j <= int.MaxValue)
        {
            switch (op)
            {
                case "+":
                    return i + j;
                case "-":
                    return i - j;
                case "*":
                    return i * j;
                case "band":
                    return i & j;
                case "bor":
                    return i | j;
                case "bxor":
                    return i ^ j;
                case "div" when j != 0:
                    return i / j;
                case "rem" when j != 0:
                    return i % j;
            }
        }

        switch (op)
        {
            case "=:=":
                return Bool(Same(a, b));
            case "=/=":
                return Bool(!Same(a, b));
            case "==":
                return Bool(Cmp(a, b) == 0);
            case "/=":
                return Bool(Cmp(a, b) != 0);
            case "<":
                return Bool(Cmp(a, b) < 0);
            case "=<":
                return Bool(Cmp(a, b) <= 0);
            case ">":
                return Bool(Cmp(a, b) > 0);
            case ">=":
                return Bool(Cmp(a, b) >= 0);
            case "and":
                return Bool(Truth(a) & Truth(b));
            case "or":
                return Bool(Truth(a) | Truth(b));
            case "xor":
                return Bool(Truth(a) ^ Truth(b));
            case "++":
                return Append(a, b);
            case "--":
                var xs = Each(a).ToList();
                foreach (var sub in Each(b))
                {
                    int p = xs.FindIndex(t => Same(t, sub));
                    if (p >= 0)
                    {
                        xs.RemoveAt(p);
                    }
                }

                return From(xs);
            case "!":
                Send(a, b);

                return b;
            case "/":
                return Finite(Num(a) / Num(b));
            case "+" when a is double || b is double:
                return Finite(Num(a) + Num(b));
            case "-" when a is double || b is double:
                return Finite(Num(a) - Num(b));
            case "*" when a is double || b is double:
                return Finite(Num(a) * Num(b));
        }

        var x = Big(a);
        var y = Big(b);
        if ((op == "div" || op == "rem") && y == 0)
        {
            throw Failure(ErlangErrorReasons.BadArithmetic);
        }

        if (op is ErlangOperators.ShiftLeft or ErlangOperators.ShiftRight)
        {
            BigInteger leftShift = op == ErlangOperators.ShiftLeft ? y : -y;
            if (!x.IsZero && leftShift > MaximumMaterializedShift)
            {
                throw Failure(ErlangErrorReasons.SystemLimit);
            }

            // A huge right shift saturates to the sign bit. A zero operand
            // never needs the large allocation implied by a large left shift.
            return ToValue(CoreModules.Arithmetic(op, new Integer(x), new Integer(y)));
        }

        return Narrow(op switch
        {
            "+" => x + y,
            "-" => x - y,
            "*" => x * y,
            "div" => x / y,
            "rem" => x % y,
            "band" => x & y,
            "bor" => x | y,
            "bxor" => x ^ y,
            _ => throw Failure(ErlangErrorReasons.BadArithmetic)
        });
    }

    public static object Append(object a, object b)
    {
        if (a == Empty)
        {
            return b;
        }

        if (b == Empty && a is Link)
        {
            // Reusing the left operand still requires the proper-list proof.
            object tail = a;
            while (tail is Link cell)
            {
                tail = cell.Tail;
            }

            return tail == Empty ? a : throw Failure(ErlangErrorReasons.BadArgument);
        }

        return ListOn(b, Each(a).ToArray());
    }

    public static object ToValue(Term t)
    {
        switch (t)
        {
            case Atom a:
                return a.Name;
            case Integer i:
                return Narrow(i.Value);
            case FloatTerm d:
                return d.Value;
            case BitString b:
                return b;
            case Nil:
                return Empty;
            case Cons:
                var values = new List<object>();
                while (t is Cons c)
                {
                    values.Add(ToValue(c.Head));
                    t = c.Tail;
                }

                return ListOn(ToValue(t), values.ToArray());
            case TupleTerm tuple:
                return tuple.Items.Select(ToValue).ToArray();
            case FunctionTerm { ExternalIdentity: { } id }:
                return new Closure(
                    id.Arity,
                    arguments => Dyn(id.Module.Name, id.Function.Name, arguments),
                    id.Module.Name,
                    id.Function.Name
                )
                {
                    Export = true
                };
            case MapTerm map:
                Table table = Table.Empty;
                foreach (var kv in map.Entries)
                {
                    table = table.Set(ToValue(kv.Key), ToValue(kv.Value));
                }

                return table;
            default:
                throw new NotSupportedException(PassDiagnostics.UnsupportedValue(t.GetType().Name));
        }
    }

    public static Term ToTerm(object x)
    {
        if (x == Empty)
        {
            return Nil.Value;
        }

        switch (x)
        {
            case long l:
                return Term.I(l);
            case BigInteger i:
                return new Integer(i);
            case double d:
                return new FloatTerm(d);
            case string a:
                return Term.A(a);
            case BitString b:
                return b;
            case Link:
                List<Term> ts = [];
                while (x is Link link)
                {
                    ts.Add(ToTerm(link.Head));
                    x = link.Tail;
                }

                return Cons.From(ts, ToTerm(x));
            case object[] tuple:
                return new TupleTerm(tuple.Select(ToTerm).ToArray());
            case Closure { Export: true, Module: { } owner, Name: { } name } fn:
                return new FunctionTerm(
                    new ExternalFunctionIdentity(Term.A(owner), Term.A(name), fn.Arity),
                    (_, arguments) => ValueTask.FromResult(ToTerm(fn.Body(arguments.Select(ToValue).ToArray())))
                );
            case Table map:
                return new MapTerm(map.Items.Select(kv => new KeyValuePair<Term, Term>(ToTerm(kv.Key), ToTerm(kv.Value))));
            default:
                throw new NotSupportedException(PassDiagnostics.UnsupportedValue(x.GetType().Name));
        }
    }

    public static string Chars(object list)
    {
        StringBuilder text = new();
        foreach (var item in Each(list))
        {
            int code = Int(item);
            if (!Rune.IsValid(code))
            {
                throw Failure(ErlangErrorReasons.BadArgument);
            }

            text.Append(new Rune(code));
        }

        return text.ToString();
    }
}
