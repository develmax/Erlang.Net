using System.Buffers.Binary;
using System.Numerics;

namespace Erlang;

internal sealed unsafe class MatchFragmentReader(MatchSavedFragment owner) : IDisposable
{
    private readonly object gate = new();
    private MatchSavedFragment? owned = owner;

    internal bool Owns604(MatchSavedFragment candidate) => ReferenceEquals(owned, candidate);

    internal Term Materialize604(CancellationToken cancellation)
    {
        lock (gate)
            return (owned ?? throw new ObjectDisposedException(MatchFragmentNames.Closed)).Materialize604(this, cancellation);
    }

    public void Dispose()
    {
        MatchSavedFragment? release;
        lock (gate)
        {
            release = owned;
            owned = null;
        }
        release?.ReleaseReader604();
    }

    internal static Term Decode604(
        ProcessRuntime runtime,
        nint memory,
        int extent,
        ulong root,
        CancellationToken cancellation
    )
    {
        using var atomScope = new AtomNameScope(runtime.AtomNames);
        var decoded = new Dictionary<ulong, Term>();
        var active = new HashSet<ulong>();
        var pending = new Stack<(ulong Word, ulong[]? Children, bool Tuple)>();
        pending.Push((root, null, false));
        nuint start = checked((nuint)memory + MatchFragmentNames.PrefixBytes);
        nuint bytes = checked((nuint)extent * MatchFragmentNames.WordBytes);

        ulong* Locate(ulong tagged, int count)
        {
            nuint pointer = (nuint)(tagged & ~(ulong)MatchFragmentNames.PrimaryMask);
            if (pointer < start || (pointer - start) % MatchFragmentNames.WordBytes != 0
                || (nuint)count > (nuint)extent || pointer - start > bytes - (nuint)count * MatchFragmentNames.WordBytes)
                throw new InvalidOperationException(MatchFragmentNames.Invalid);

            return (ulong*)pointer;
        }
        while (pending.TryPop(out var work))
        {
            cancellation.ThrowIfCancellationRequested();
            if (decoded.ContainsKey(work.Word)) continue;
            if (decoded.Count + active.Count >= MatchFragmentNames.MaximumNodes)
                throw new InvalidOperationException(MatchFragmentNames.Invalid);
            if (work.Children is not null)
            {
                Term[] children = work.Children.Select(word => decoded[word]).ToArray();
                decoded.Add(work.Word, work.Tuple ? new TupleTerm(children) : new Cons(children[0], children[1]));
                active.Remove(work.Word);
                continue;
            }
            if (work.Word == MatchFragmentNames.Nil)
            {
                decoded.Add(work.Word, Nil.Value);
                continue;
            }
            if ((work.Word & MatchFragmentNames.SmallMask) == MatchFragmentNames.SmallTag)
            {
                decoded.Add(work.Word, Term.I(unchecked((long)work.Word) >> MatchFragmentNames.SmallShift));
                continue;
            }
            if ((work.Word & MatchFragmentNames.AtomMask) == MatchFragmentNames.AtomTag)
            {
                ulong index = work.Word >> MatchFragmentNames.AtomShift;
                if (index > int.MaxValue || !runtime.AtomNames.TryNameAt((int)index, out string name))
                    throw new InvalidOperationException(MatchFragmentNames.Invalid);
                decoded.Add(work.Word, Term.A(name));
                continue;
            }
            bool tuple = (work.Word & MatchFragmentNames.PrimaryMask) == MatchFragmentNames.BoxedTag;
            bool list = (work.Word & MatchFragmentNames.PrimaryMask) == MatchFragmentNames.ListTag;
            if ((!tuple && !list) || !active.Add(work.Word)) throw new InvalidOperationException(MatchFragmentNames.Invalid);
            ulong* data = Locate(work.Word, tuple ? 1 : 2);
            int count = 2;
            if (tuple)
            {
                ulong header = *data;
                if (header == (ulong)BoxedFloatNames.Header)
                {
                    data = Locate(work.Word, BoxedFloatNames.HeaderWords + BoxedFloatNames.PayloadWords);
                    double number = BitConverter.Int64BitsToDouble(unchecked((long)data[BoxedFloatNames.HeaderWords]));
                    if (!double.IsFinite(number)) throw new InvalidOperationException(MatchFragmentNames.Invalid);
                    decoded.Add(work.Word, new FloatTerm(number));
                    active.Remove(work.Word);
                    continue;
                }
                ulong subtag = header & MatchFragmentNames.AtomMask;
                if (subtag == (ulong)BoxedIntegerNames.PositiveSubtag || subtag == (ulong)BoxedIntegerNames.NegativeSubtag)
                {
                    ulong digits = header >> BoxedIntegerNames.HeaderArityShift;
                    if (digits == 0 || digits > BoxedIntegerNames.MaximumDigits)
                        throw new InvalidOperationException(MatchFragmentNames.Invalid);
                    int length = checked((int)digits);
                    data = Locate(work.Word, checked(length + BoxedIntegerNames.HeaderWords));
                    if (data[length] == 0) throw new InvalidOperationException(MatchFragmentNames.Invalid);
                    var digitBytes = new byte[checked(length * BoxedIntegerNames.DigitBytes)];
                    for (int index = 0; index < length; index++)
                        BinaryPrimitives.WriteUInt64LittleEndian(
                            digitBytes.AsSpan(index * BoxedIntegerNames.DigitBytes, BoxedIntegerNames.DigitBytes),
                            data[index + BoxedIntegerNames.HeaderWords]
                        );
                    BigInteger number = new(digitBytes, isUnsigned: true, isBigEndian: false);
                    if (subtag == (ulong)BoxedIntegerNames.NegativeSubtag) number = -number;
                    if (number >= MatchFragmentNames.MinimumSmall && number <= MatchFragmentNames.MaximumSmall)
                        throw new InvalidOperationException(MatchFragmentNames.Invalid);
                    decoded.Add(work.Word, new Integer(number));
                    active.Remove(work.Word);
                    continue;
                }
                if ((header & MatchFragmentNames.AtomMask) != 0 || (header >> MatchFragmentNames.ArityShift) > int.MaxValue - 1)
                    throw new InvalidOperationException(MatchFragmentNames.Invalid);
                count = (int)(header >> MatchFragmentNames.ArityShift);
                data = Locate(work.Word, checked(count + 1)) + 1;
            }
            var words = new ulong[count];
            for (int index = 0; index < count; index++) words[index] = data[index];
            pending.Push((work.Word, words, tuple));
            for (int index = words.Length - 1; index >= 0; index--)
                pending.Push((words[index], null, false));
        }

        return decoded[root];
    }
}
