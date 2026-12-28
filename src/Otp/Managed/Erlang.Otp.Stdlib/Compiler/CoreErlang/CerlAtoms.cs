// SPDX-License-Identifier: Apache-2.0
// Copyright 1999-2002 Richard Carlsson
// Copyright Ericsson AB 1999-2026. All Rights Reserved.
// Modified: C# implementation of OTP-29.2.1 lib/compiler/src/cerl.erl
// and lib/compiler/src/core_parse.hrl. See licenses/OTP-LICENSE.txt and the retained sources.

namespace Erlang;

internal static class CerlAtoms
{
    internal const string AliasKind = "alias";
    internal const string ApplyKind = "apply";
    internal const string BinaryKind = "binary";
    internal const string BitstrKind = "bitstr";
    internal const string CallKind = "call";
    internal const string CaseKind = "case";
    internal const string CatchKind = "catch";
    internal const string ClauseKind = "clause";
    internal const string ConsKind = "cons";
    internal const string FunKind = "fun";
    internal const string LetKind = "let";
    internal const string LetrecKind = "letrec";
    internal const string LiteralKind = "literal";
    internal const string MapKind = "map";
    internal const string MapPairKind = "map_pair";
    internal const string RecordKind = "record";
    internal const string RecordPairKind = "record_pair";
    internal const string ModuleKind = "module";
    internal const string OpaqueKind = "opaque";
    internal const string PrimopKind = "primop";
    internal const string ReceiveKind = "receive";
    internal const string SeqKind = "seq";
    internal const string TryKind = "try";
    internal const string TupleKind = "tuple";
    internal const string ValuesKind = "values";
    internal const string VarKind = "var";
    internal const string LiteralTag = "c_literal";
    internal const string OpaqueTag = "c_opaque";
    internal const string InlinedFoldLiteralList = "-inlined-fold_literal_list/1-";
    internal const string InlinedMetaList = "-inlined-meta_list/1-";
    internal const string InlinedFoldTuples = "-inlined-fold_tuples/1-";
    internal const string InlinedConcrete = "-inlined-concrete/1-";
    internal const string BadRecord = "badrecord";
    internal const string Atomic = "atomic";
    internal const string Exact = "exact";
    internal const string Assoc = "assoc";
    internal const string None = "none";
    internal const string AllBits = "all";
    internal const string AnyBits = "any";
    internal const string UtfBits = "utf";
    internal const string Utf8Bits = "utf8";
    internal const string Utf16Bits = "utf16";
    internal const string Utf32Bits = "utf32";
    internal const string DefaultSize = "undefined";
    internal const string BinaryBits = "binary";
    internal const string NoTimeout = "infinity";
    internal const string DefaultRecordArg = "ok";
    internal const string MetaVar = "meta_var";
    internal const string ModuleVarsComprehension = "-module_vars/1-lc$^0/1-0-";
    internal const string LetrecVarsComprehension = "-letrec_vars/1-lc$^0/1-0-";
    internal const string MetaLetrecComprehension = "-meta_1/2-lc$^0/1-0-";
    internal const string MetaAttributesComprehension = "-meta_1/2-lc$^2/1-1-";
    internal const string MetaDefinitionsComprehension = "-meta_1/2-lc$^1/1-2-";
}
