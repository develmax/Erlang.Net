// SPDX-License-Identifier: Apache-2.0
// Based on OTP-29.2.1 erts/preloaded/src/erl_prim_loader.erl.
// Copyright Ericsson AB 1996-2026. See licenses/OTP-LICENSE.txt.
namespace Erlang;

internal static class LocalLoaderLayout
{
    internal static readonly TimeSpan Idle = TimeSpan.FromMinutes(6);
    internal const int MaximumWorkers = 32;
    internal const int InfoFields = 14;
    internal const int TypeField = 2;
    internal const int ModifiedField = 5;

    // Closure indices and captures in the original OTP FunT. The native
    // transport and its two static function references are never created.
    internal static readonly (int Index, string Name, int Arity, int Captures)[] Functions =
    [
        (0, LocalLoaderNames.Main, 0, 1),
        (3, LocalLoaderNames.Parallel, 0, 5),
        (4, LocalLoaderNames.Worker, 0, 4),
        (5, LocalLoaderNames.Read, 2, 1),
        (6, LocalLoaderNames.List, 2, 1),
        (7, LocalLoaderNames.Info, 2, 1),
        (8, LocalLoaderNames.Open, 2, 2),
        (9, LocalLoaderNames.VirtualInfo, 0, 1),
        (10, LocalLoaderNames.VirtualContents, 0, 0),
        (11, LocalLoaderNames.Fold, 2, 1),
        (12, LocalLoaderNames.Ebins, 2, 0)
    ];
}
