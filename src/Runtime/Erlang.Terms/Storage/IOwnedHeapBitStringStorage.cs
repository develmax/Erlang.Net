namespace Erlang;

internal interface IOwnedHeapBitStringStorage : IOwnedTermSequence
{
    int ReadHeapBitLength();

    byte ReadHeapByte(int index);

    byte[] CopyHeapBytes();

    BitString CopyHeapValue255();
}
