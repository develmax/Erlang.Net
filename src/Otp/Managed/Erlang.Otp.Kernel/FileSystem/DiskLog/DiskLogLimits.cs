// SPDX-License-Identifier: Apache-2.0
// Based on OTP-29.2.1 lib/kernel/src/disk_log_1.erl and disk_log.hrl.
// Copyright Ericsson AB 1997-2026. See licenses/OTP-LICENSE.txt.
namespace Erlang;

internal static class DiskLogLimits
{
    // A BitString holds its bit count in a signed 32-bit integer.
    internal const int BinaryBytes = (int.MaxValue - 7) / 8;
}
