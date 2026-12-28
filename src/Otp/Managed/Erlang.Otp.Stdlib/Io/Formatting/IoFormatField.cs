// SPDX-License-Identifier: Apache-2.0
// Derived from OTP-29.2.1 lib/stdlib/src/io_lib.erl and io_lib_format.erl.
// Copyright Ericsson AB. See licenses/OTP-LICENSE.txt.
namespace Erlang;

internal readonly record struct IoFormatField(
    char Control,
    Term[] Args,
    int? Width,
    int? Precision,
    bool Left,
    Term Pad,
    bool Unicode,
    bool Strings,
    Term Order
);
