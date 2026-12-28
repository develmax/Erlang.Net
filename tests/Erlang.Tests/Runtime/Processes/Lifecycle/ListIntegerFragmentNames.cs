namespace Erlang.Tests;

internal static class ListIntegerFragmentNames
{
    internal const string Physical = "runtime/lists-sequence-integer-fragments-relocate-borrow-and-retire";
    internal const string Failure = "Unexpected numeric fragment lifetime, capacity or owner.";
    internal const string Allocate = "CreateArithmeticIntegerInto";
    internal const string Divide = "DivideIntegerInto";
    internal const string Offset = "AllocationOffset526";
    internal const string BadArithmetic = "badarith";
    internal const int TailBit = 63;
    internal const string Adopt = "AdoptGuestInto507";
    internal const string Alias = "SetLocalGraph507";
    internal const string Fragments = "BifFragmentCapacity";
    internal const string Block = "Slab";
    internal const string Fragment = "BifFragment";
    internal const string Borrow = "Borrow";
    internal const string Owner = "Owner";
    internal const string Words = "AllocationWords526";
    internal const string Young = "YoungCapacityWords";
    internal const string SystemLimit = "system_limit";
    internal const int DigitLimit = 65535;
}
