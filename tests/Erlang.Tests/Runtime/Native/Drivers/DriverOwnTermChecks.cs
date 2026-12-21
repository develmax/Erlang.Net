using System.Linq.Expressions;
using System.Reflection;
using Erlang;

namespace Erlang.Tests;

internal static class DriverOwnTermChecks
{
    internal static Task Run()
    {
        Assembly assembly = typeof(ProcessRuntime).Assembly;
        Type tokensType = assembly.GetType(DriverOwnTermNames.Tokens)!;
        Type bindingType = assembly.GetType(DriverOwnTermNames.Binding)!;
        const BindingFlags instance = BindingFlags.Instance | BindingFlags.NonPublic;
        using var tokens = (IDisposable)Activator.CreateInstance(tokensType, nonPublic: true)!;
        var foreign = new PortTerm(DriverOwnTermNames.OldNode, DriverOwnTermNames.OwnPort);
        object token = tokensType.GetMethod(DriverOwnTermNames.Port, instance)!.Invoke(tokens, [DriverOwnTermNames.OwnPort, foreign])!;
        Term own = (Term)tokensType.GetMethod(DriverOwnTermNames.Resolve, instance)!.Invoke(tokens, [token])!;
        object capture = tokensType.GetMethod(DriverOwnTermNames.Capture, instance)!.Invoke(tokens, [Term.Tuple(own, foreign)])!;
        byte[] bytes = (byte[])capture.GetType().GetProperty(DriverOwnTermNames.Bytes)!.GetValue(capture)!;
        var bindings = (Array)capture.GetType().GetProperty(DriverOwnTermNames.Bindings)!.GetValue(capture)!;
        Require(bindings.Length == 1 && (int)bindingType.GetProperty(DriverOwnTermNames.Occurrence)!.GetValue(bindings.GetValue(0))! == 0);
        var current = new PortTerm(DriverOwnTermNames.NewNode, DriverOwnTermNames.OwnPort, 1);
        Type resolverType = typeof(Func<,>).MakeGenericType(bindingType, typeof(Term));
        var parameter = Expression.Parameter(bindingType);

        Delegate Resolver(Term term) => Expression.Lambda(resolverType, Expression.Constant(term, typeof(Term)), parameter).Compile();
        MethodInfo decode = assembly.GetType(DriverOwnTermNames.Codec)!.GetMethod(DriverOwnTermNames.Decode,
            BindingFlags.Static | BindingFlags.NonPublic)!;

        Term Decode(byte[] raw, Array selected, Term target) => (Term)decode.Invoke(null, [raw, selected, Resolver(target)])!;
        Require(Decode(bytes, bindings, current).Equals(Term.Tuple(current, foreign)));

        // Duplicate wire spellings must be rebound before map insertion. Build
        // a valid two-key map, then give its second key the first key's bytes.
        var other = new PortTerm(DriverOwnTermNames.OldNode, DriverOwnTermNames.OtherPort);
        byte[] mapBytes = ExternalTermFormat.Encode(new MapTerm([
            new KeyValuePair<Term, Term>(foreign, Term.I(1)),
            new KeyValuePair<Term, Term>(other, Term.I(2))]));
        byte[] oldKey = ExternalTermFormat.Encode(foreign)[1..];
        byte[] otherKey = ExternalTermFormat.Encode(other)[1..];
        int offset = mapBytes.AsSpan().IndexOf(otherKey);
        Require(offset >= 0 && oldKey.Length == otherKey.Length);
        oldKey.CopyTo(mapBytes, offset);
        var restored = (MapTerm)Decode(mapBytes, bindings, current);
        Require(restored.Entries.Count == 2 && restored.Get(current).Equals(Term.I(1)) && restored.Get(foreign).Equals(Term.I(2)));

        Array Rows(params (int Occurrence, bool Actor, ulong Handle)[] rows)
        {
            Array result = Array.CreateInstance(bindingType, rows.Length);
            for (int index = 0; index < rows.Length; index++)
                result.SetValue(Activator.CreateInstance(
                    bindingType,
                    rows[index].Occurrence,
                    rows[index].Actor,
                    rows[index].Handle
                ), index);

            return result;
        }
        foreach (Array invalid in new[] {
            Rows((-1, false, DriverOwnTermNames.OwnPort)),
            Rows((0, false, 0)),
            Rows((0, false, DriverOwnTermNames.OwnPort), (0, false, DriverOwnTermNames.OwnPort)),
            Rows((0, true, DriverOwnTermNames.OwnPort)),
            Rows((2, false, DriverOwnTermNames.OwnPort))})
        {
            try
            {
                _ = Decode(bytes, invalid, current);
                throw new InvalidOperationException(DriverOwnTermNames.Failure);
            }
            catch (TargetInvocationException failure) when (failure.InnerException is InvalidDataException
                || failure.InnerException is ErlangException guest && guest.Reason.Equals(Term.A(ErlangErrorReasons.BadArgument)))
            { }
        }
        Term longList = Nil.Value;
        for (int index = 0; index < DriverOwnTermNames.LongListLength; index++) longList = new Cons(Term.I(0), longList);
        _ = tokensType.GetMethod(DriverOwnTermNames.Capture, instance)!.Invoke(tokens, [longList]);

        return Task.CompletedTask;
    }

    private static void Require(bool value)
    {
        if (!value) throw new InvalidOperationException(DriverOwnTermNames.Failure);
    }
}
