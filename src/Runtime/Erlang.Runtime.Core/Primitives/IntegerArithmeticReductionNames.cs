namespace Erlang;

internal static class IntegerArithmeticReductionNames
{
    // OTP-29.2.1 global.h ERTS_ARITH_WORDS_PER_REDUCTION and
    // erl_arith.c erts_shift scratch size and overflow check.
    internal const int WordsPerReduction = 16;
    internal const int FullyShiftedDigits = 3;
    internal const int ShiftSlack = 8;
}
