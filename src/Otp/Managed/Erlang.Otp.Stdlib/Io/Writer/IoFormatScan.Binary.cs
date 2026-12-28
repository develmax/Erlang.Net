// SPDX-License-Identifier: Apache-2.0
// Derived from OTP-29.2.1 lib/stdlib/src/io_lib.erl.
// Copyright Ericsson AB. See licenses/OTP-LICENSE.txt.
namespace Erlang;

internal sealed partial class IoFormatScan
{
    // io_lib:write/1 and the format control share the byte and final-bit layout.
    internal static ValueTask<Term> UnlimitedBits(ProcessContext caller, BitString binary)
        => new IoFormatScan(caller).WriteBinary(binary, -1);
}
