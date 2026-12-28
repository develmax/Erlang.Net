// SPDX-License-Identifier: Apache-2.0
// Based on OTP-29.2.1 lib/kernel/src/application_controller.erl and application_master.hrl.
// Copyright Ericsson AB 1996-2026. See licenses/OTP-LICENSE.txt.
// io_lib.erl printable_list/1, as used by the controller's startup error protocol.
namespace Erlang;

internal static class ApplicationEnvironmentText
{
    private const int LatinStart = 0xA0;
    private const int LatinEnd = 0xFF;
    private const int HighSurrogate = 0xD800;
    private const int LowSurrogateEnd = 0xDFFF;
    private const int ByteOrderMarkReversed = 0xFFFE;
    private const int PlaneZeroEnd = 0xFFFF;
    private const int UnicodeEnd = 0x10FFFF;

    internal static bool Printable(Term value, RuntimePrintableRange range)
    {
        while (value is Cons cell)
        {
            if (cell.Head is not Integer code || code.Value < 0 || code.Value > UnicodeEnd) return false;
            int c = (int)code.Value;
            if (c is not (>= ' ' and <= '~' or '\n' or '\r' or '\t' or '\v' or '\b' or '\f' or '\e'))
            {
                if (range == RuntimePrintableRange.Unicode)
                {
                    if (c < LatinStart || c is >= HighSurrogate and <= LowSurrogateEnd or >= ByteOrderMarkReversed and <= PlaneZeroEnd)
                        return false;
                }
                else if (c is < LatinStart or > LatinEnd)
                    return false;
            }
            value = cell.Tail;
        }

        return value is Nil;
    }
}
