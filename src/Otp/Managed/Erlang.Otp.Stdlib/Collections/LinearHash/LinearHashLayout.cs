// SPDX-License-Identifier: Apache-2.0
// Copyright Ericsson AB 2000-2026. All Rights Reserved.
// Modified: C# implementation of OTP-29.2.1 lib/stdlib/src/sets.erl and dict.erl.
// See licenses/OTP-LICENSE.txt and the retained upstream sources.

namespace Erlang;

internal static class LinearHashLayout
{
    internal const int RecordArity = 9;
    internal const int Tag = 0;
    internal const int Size = 1;
    internal const int Active = 2;
    internal const int Capacity = 3;
    internal const int BuddyOffset = 4;
    internal const int ExpandSize = 5;
    internal const int ContractSize = 6;
    internal const int EmptySegment = 7;
    internal const int Segments = 8;

    internal const int SegmentSize = 16;
    internal const int ExpandLoad = 5;
    internal const int ContractLoad = 3;
    internal const int SplitFactor = 2;
}
