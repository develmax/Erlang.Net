// SPDX-License-Identifier: Apache-2.0
// Based on OTP-29.2.1 erts/preloaded/src/zlib.erl and erts/emulator/nifs/common/zlib_nif.c.
// Copyright Ericsson AB 2003-2025, 2017-2026. Copyright Ericsson 2017-2024.
namespace Erlang;

internal enum ZlibMemberPhase
{
    Prefix,
    DictionaryId,
    Dictionary,
    GzipHeader,
    GzipExtraSize,
    GzipExtra,
    GzipName,
    GzipComment,
    GzipChecksum,
    Payload,
    Trailer,
    Finished,
    Invalid
}
