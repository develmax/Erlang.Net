namespace Erlang.Tests;

internal static class BinaryMoveNames
{
    internal const string ChainCase = "runtime/ordinary-binary-move/alias-chain-promotion-and-sweep";
    internal const string ReturnCase = "runtime/ordinary-binary-move/portable-return-slice-copy-and-retirement";
    internal const string ReturnAcrossCase = "runtime/ordinary-binary-move/portable-return-isolation-across-actors";
    internal const string PinCase = "runtime/ordinary-binary-move/borrow-and-published-address";
    internal const string NativeCase = "runtime/ordinary-binary-move/nif-resource-chain-address-and-retirement";
    internal const string Borrow = "Borrow";
    internal const string Module = "erlang";
    internal const string Gc = "garbage_collect";
    internal const string Type = "type";
    internal const string Minor = "minor";
    internal const string Info = "process_info";
    internal const string Binaries = "binary";
    internal const string NativeBinary = "Binary";
    internal const int BinRefWords = 3;
    internal const int NextOffset = 2;
    internal const string Failure = "A binary chain lost its address, storage, root or alias during collection.";
}
