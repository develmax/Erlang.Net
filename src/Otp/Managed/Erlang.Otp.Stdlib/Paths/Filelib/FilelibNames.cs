// SPDX-License-Identifier: Apache-2.0
// Copyright Ericsson AB 1997-2025. All Rights Reserved.
// C# port of OTP-29.2.1 lib/stdlib/src/filelib.erl. See licenses/OTP-LICENSE.txt.
namespace Erlang;

internal static class FilelibNames
{
    internal const string Wildcard = "wildcard";
    internal const string CompileWildcard = "compile_wildcard";
    internal const string IsDir = "is_dir";
    internal const string IsFile = "is_file";
    internal const string IsRegular = "is_regular";
    internal const string LastModified = "last_modified";
    internal const string FileSize = "file_size";
    internal const string EnsureDir = "ensure_dir";
    internal const string EnsurePath = "ensure_path";
    internal const string FoldFiles = "fold_files";
    internal const string FindFile = "find_file";
    internal const string FindSource = "find_source";
    internal const string SafeRelativePath = "safe_relative_path";
    internal const string ReadInfo = "read_file_info";
    internal const string ReadLinkInfo = "read_link_info";
    internal const string ListDir = "list_dir";
    internal const string ReadLink = "read_link";
    internal const string MakeDir = "make_dir";
    internal const string DirectoryType = "directory";
    internal const string RegularType = "regular";
    internal const string Record = "file_info";
    internal const string Invalid = "einval";
    internal const string AlreadyExists = "eexist";
    internal const string NotFound = "not_found";
    internal const string Unsafe = "unsafe";
    internal const string BadRecord = "badrecord";
    internal const string Compiled = "compiled_wildcard";
    internal const string Literal = "exists";
    internal const string Escaped = "escaped";
    internal const string Accept = "accept";
    internal const string DoubleStar = "double_star";
    internal const string Star = "star";
    internal const string Question = "question";
    internal const string OneOf = "one_of";
    internal const string Alternative = "alt";
    internal const string BadPattern = "badpattern";
    internal const string MissingDelimiter = "missing_delimiter";
    internal const string ParentDir = "..";
    internal const string Clear = "clear";
    internal const string Placeholder = "x";
    internal const string GetEnv = "get_env";
    internal const string Kernel = "kernel";
    internal const string SearchRules = "source_search_rules";
    internal const string Undefined = "undefined";
    internal const string Subtract = "-";

    internal const int InfoArity = 14;
    internal const int InfoSize = 1;
    internal const int InfoType = 2;
    internal const int InfoModified = 5;
}
