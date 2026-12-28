// SPDX-License-Identifier: Apache-2.0
// Copyright Ericsson AB 1997-2025. All Rights Reserved.
// C# port of OTP-29.2.1 lib/stdlib/src/filelib.erl. See licenses/OTP-LICENSE.txt.
using static Erlang.FilelibNames;

namespace Erlang;

internal static class FilelibFrames
{
    private static CollectionFrame At(string operation, int arity, int line)
        => new(
            FilelibLibraryNames.Module,
            operation,
            arity,
            line
        );

    internal static readonly CollectionFrame WildcardClause1 = At(Wildcard, 1, 159);
    internal static readonly CollectionFrame Pattern1 = At(Wildcard, 1, 160);
    internal static readonly CollectionFrame WildcardClause2 = At(Wildcard, 2, 169);
    internal static readonly CollectionFrame Pattern2 = At(Wildcard, 2, 170);
    internal static readonly CollectionFrame PatternBackend = At(Wildcard, 2, 172);
    internal static readonly CollectionFrame WildcardClause3 = At(Wildcard, 3, 176);
    internal static readonly CollectionFrame Pattern3 = At(Wildcard, 3, 178);
    internal static readonly CollectionFrame DirClause = At(IsDir, 2, 188);
    internal static readonly CollectionFrame FileClause = At(IsFile, 2, 199);
    internal static readonly CollectionFrame RegularClause = At(IsRegular, 2, 210);
    internal static readonly CollectionFrame FoldClause = At(FoldFiles, 6, 243);
    internal static readonly CollectionFrame TimeClause = At(LastModified, 2, 257);
    internal static readonly CollectionFrame SizeClause = At(FileSize, 2, 268);
    internal static readonly CollectionFrame DirInfo = At("do_is_dir", 2, 274);
    internal static readonly CollectionFrame FileInfo = At("do_is_file", 2, 282);
    internal static readonly CollectionFrame RegularInfo = At("do_is_regular", 2, 292);
    internal static readonly CollectionFrame CompileFilter = At("do_fold_files", 6, 306);
    internal static readonly CollectionFrame FoldList = At("do_fold_files1", 7, 310);
    internal static readonly CollectionFrame FoldVisit = At("do_fold_files2", 8, 323);
    internal static readonly CollectionFrame FoldCallback = At("do_fold_files2", 8, 334);
    internal static readonly CollectionFrame FoldDirectory = At("do_fold_files2", 8, 342);
    internal static readonly CollectionFrame FoldStep = At("do_fold_files2", 8, 344);
    internal static readonly CollectionFrame TimeInfo = At("do_last_modified", 2, 353);
    internal static readonly CollectionFrame TimeValue = At("do_last_modified", 2, 355);
    internal static readonly CollectionFrame SizeInfo = At("do_file_size", 2, 361);
    internal static readonly CollectionFrame SizeValue = At("do_file_size", 2, 363);
    internal static readonly CollectionFrame EnsureName = At(EnsureDir, 1, 387);
    internal static readonly CollectionFrame EnsureParent = At(EnsurePath, 1, 412);
    internal static readonly CollectionFrame BuildPattern = At("do_wildcard", 3, 436);
    internal static readonly CollectionFrame WildFiles = At("do_wildcard", 3, 437);
    internal static readonly CollectionFrame LiteralFile = At("do_wildcard_1", 2, 447);
    internal static readonly CollectionFrame WildNext = At("do_wildcard_2", 4, 455);
    internal static readonly CollectionFrame WildChildren = At("do_wildcard_3", 4, 470);
    internal static readonly CollectionFrame DoubleChildren = At("do_double_star", 6, 526);
    internal static readonly CollectionFrame CompileClause = At(CompileWildcard, 1, 573);
    internal static readonly CollectionFrame Compile = At(CompileWildcard, 1, 574);
    internal static readonly CollectionFrame EncodePattern = At(CompileWildcard, 2, 577);
    internal static readonly CollectionFrame SplitPattern = At(CompileWildcard, 2, 578);
    internal static readonly CollectionFrame BasePart = At("compile_wildcard_2", 2, 588);
    internal static readonly CollectionFrame TailPart = At("compile_wildcard_3", 2, 612);
    internal static readonly CollectionFrame Charset = At("compile_part", 3, 655);
    internal static readonly CollectionFrame Alternatives = At("compile_part", 3, 662);
    internal static readonly CollectionFrame AddRange = At("compile_charset1", 2, 683);
    internal static readonly CollectionFrame Range = At("compile_range", 3, 694);
    internal static readonly CollectionFrame AltPart = At("compile_alt", 2, 702);
    internal static readonly CollectionFrame EscapeClause = At("convert_escapes", 1, 716);
    internal static readonly CollectionFrame EncodeAt = At("convert_escapes", 1, 717);
    internal static readonly CollectionFrame EncodeSlash = At("convert_escapes", 1, 719);
    internal static readonly CollectionFrame EncodeChar = At("convert_escapes", 1, 721);
    internal static readonly CollectionFrame LiteralInfo = At("exists", 2, 743);
    internal static readonly CollectionFrame LoaderFile = At("eval_read_file_info", 2, 775);
    internal static readonly CollectionFrame LoaderLink = At("eval_read_link_info", 2, 785);
    internal static readonly CollectionFrame LoaderList = At("eval_list_dir", 2, 795);
    internal static readonly CollectionFrame DirRules = At("-keep_dir_search_rules/1-lc$^0/1-0-", 1, 805);
    internal static readonly CollectionFrame SuffixRules = At("-keep_suffix_search_rules/1-lc$^0/1-0-", 1, 808);
    internal static readonly CollectionFrame GetRules = At("get_search_rules", 0, 811);
    internal static readonly CollectionFrame FindFileRules = At(FindFile, 3, 873);
    internal static readonly CollectionFrame SourceName = At(FindSource, 1, 888);
    internal static readonly CollectionFrame FindSourceRules = At(FindSource, 3, 917);
    internal static readonly CollectionFrame SourceExt = At("try_suffix_rules", 3, 920);
    internal static readonly CollectionFrame SourceRoot = At("try_suffix_rules", 3, 921);
    internal static readonly CollectionFrame SourceRule = At("try_suffix_rules", 4, 925);
    internal static readonly CollectionFrame TryRules = At("try_dir_rules", 3, 940);
    internal static readonly CollectionFrame TryRule = At("try_dir_rules", 3, 942);
    internal static readonly CollectionFrame DirSuffix = At("try_dir_rule", 4, 950);
    internal static readonly CollectionFrame DirName = At("try_dir_rule", 4, 953);
    internal static readonly CollectionFrame DirWildcard = At("try_dir_rule", 4, 956);
    internal static readonly CollectionFrame SafeSplit = At(SafeRelativePath, 2, 1005);
    internal static readonly CollectionFrame SafeJoin = At("srp_segment", 5, 1037);
}
