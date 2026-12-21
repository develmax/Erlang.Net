using System.Buffers.Binary;
using System.Text;
using static Erlang.Tests.OriginalCountersProtocol;

namespace Erlang.Tests;

// Bounded wire traversal, not an encoder/normalizer. Whole outside spans remain
// literally compared, including map wire order, tags, lengths and all frames.
internal sealed class OriginalCountersWire(byte[] data, IReadOnlyDictionary<string, ReferenceTerm> roles)
{
    private int position, terms;
    private readonly List<OriginalCountersOccurrence> words = new();

    internal IReadOnlyList<OriginalCountersOccurrence> Read()
    {
        Require(data.Length > OriginalAtomicsWireNames.VersionBytes && data.Length <= OriginalAtomicsWireNames.MaxEncodedBytes && Byte() == OriginalAtomicsWireNames.Version);
        Term(0);
        Require(position == data.Length);

        return words;
    }

    private byte Byte()
    {
        Require(position < data.Length);

        return data[position++];
    }

    private int U16()
    {
        int n = Byte();

        return (n << OriginalAtomicsWireNames.ByteShift) | Byte();
    }

    private int Count()
    {
        uint n = U32();
        Require(n <= OriginalAtomicsWireNames.MaxCollectionLength);

        return (int)n;
    }

    private uint U32()
    {
        Require(position <= data.Length - OriginalAtomicsWireNames.UInt32Bytes);
        uint n = BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(position, OriginalAtomicsWireNames.UInt32Bytes));
        position += OriginalAtomicsWireNames.UInt32Bytes;

        return n;
    }

    private void Skip(int count)
    {
        Require(count >= 0 && position <= data.Length - count);
        position += count;
    }

    private void Children(int count, int depth)
    {
        Require(count >= 0 && count <= OriginalAtomicsWireNames.MaxTerms - terms);
        for (int i = 0; i < count; i++) Term(depth + 1);
    }

    private string Atom()
    {
        int tag = Byte();
        Require(tag is OriginalAtomicsWireNames.AtomExt or OriginalAtomicsWireNames.SmallAtomExt or OriginalAtomicsWireNames.AtomUtf8Ext or OriginalAtomicsWireNames.SmallAtomUtf8Ext);
        int length = tag is OriginalAtomicsWireNames.SmallAtomExt or OriginalAtomicsWireNames.SmallAtomUtf8Ext ? Byte() : U16();
        Require(position <= data.Length - length);
        string text = (tag is OriginalAtomicsWireNames.AtomUtf8Ext or OriginalAtomicsWireNames.SmallAtomUtf8Ext ? new UTF8Encoding(false, true) : Encoding.Latin1).GetString(data, position, length);
        position += length;

        return text;
    }

    private void Term(int depth)
    {
        Require(depth <= OriginalAtomicsWireNames.MaxDepth && ++terms <= OriginalAtomicsWireNames.MaxTerms);
        int tag = Byte();
        switch (tag)
        {
            case OriginalAtomicsWireNames.SmallIntegerExt: Skip(OriginalAtomicsWireNames.SmallIntegerBytes); break;
            case OriginalAtomicsWireNames.IntegerExt: Skip(OriginalAtomicsWireNames.IntegerBytes); break;
            case OriginalAtomicsWireNames.NewFloatExt: Skip(OriginalAtomicsWireNames.NewFloatBytes); break;
            case OriginalAtomicsWireNames.FloatExt: Skip(OriginalAtomicsWireNames.OldFloatBytes); break;
            case OriginalAtomicsWireNames.AtomExt: case OriginalAtomicsWireNames.AtomUtf8Ext: case OriginalAtomicsWireNames.StringExt: Skip(U16()); break;
            case OriginalAtomicsWireNames.SmallAtomExt: case OriginalAtomicsWireNames.SmallAtomUtf8Ext: Skip(Byte()); break;
            case OriginalAtomicsWireNames.NilExt: break;
            case OriginalAtomicsWireNames.SmallTupleExt: Children(Byte(), depth); break;
            case OriginalAtomicsWireNames.LargeTupleExt: Children(Count(), depth); break;
            case OriginalAtomicsWireNames.ListExt:
                {
                    int count = Count();
                    Children(count, depth);
                    Term(depth + 1);
                    break;
                }
            case OriginalAtomicsWireNames.MapExt: Children(checked(Count() * OriginalAtomicsWireNames.MapEntryTerms), depth); break;
            case OriginalAtomicsWireNames.BinaryExt: Skip(Count()); break;
            case OriginalAtomicsWireNames.BitBinaryExt:
                {
                    int count = Count();
                    Skip(checked(count + OriginalAtomicsWireNames.BitBinarySizeByte));
                    break;
                }
            case OriginalAtomicsWireNames.SmallBigExt:
                {
                    int count = Byte();
                    Skip(checked(count + OriginalAtomicsWireNames.BigSignByte));
                    break;
                }
            case OriginalAtomicsWireNames.LargeBigExt:
                {
                    int count = Count();
                    Skip(checked(count + OriginalAtomicsWireNames.BigSignByte));
                    break;
                }
            case OriginalAtomicsWireNames.NewerReferenceExt:
                {
                    Require(U16() == OriginalAtomicsWireNames.ExpectedReferenceWords);
                    string node = Atom();
                    uint creation = U32();
                    int start = position;
                    uint[] actual = [U32(), U32(), U32()];
                    string[] matches = roles.Where(pair => node == pair.Value.Node
                        && creation == pair.Value.Creation && actual.SequenceEqual(pair.Value.Words))
                        .Select(pair => pair.Key).ToArray();
                    Require(matches.Length == 1);
                    // Tags/count/node/creation remain in exact whole-wire spans.
                    // Only the authenticated named role's twelve number bytes differ.
                    words.Add(new(start, matches[0]));
                    break;
                }
            default: throw new InvalidDataException(OriginalAtomicsWireNames.UnexpectedTagPrefix + tag);
        }
    }
}
