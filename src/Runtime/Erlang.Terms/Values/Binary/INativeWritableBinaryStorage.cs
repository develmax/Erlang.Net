namespace Erlang;

internal interface INativeWritableBinaryStorage : INativeBinaryStorage
{
    void PinWritable();

    byte ReadWritableByte(int index);

    IDisposable RetainCopyRead();
}
