// SPDX-License-Identifier: Apache-2.0
// Derived from OTP-29.2.1 lib/stdlib/src/zip.erl and include/zip.hrl.
// Copyright Ericsson AB 2006-2026. See licenses/OTP-LICENSE.txt.

namespace Erlang;

internal static class ZipNames
{
    internal const string Module = ZipLibraryNames.Module;
    internal const string Source = "zip.erl";
    internal const string Line = "line";
    internal const string File = "file";
    internal const string Input = "binary_io";
    internal const string Disk = "file_io";
    internal const string Create = "create";
    internal const string Table = "table";
    internal const string List = "list_dir";
    internal const string Unzip = "unzip";
    internal const string Extract = "extract";
    internal const string Fold = "foldl";
    internal const string Short = "t";
    internal const string Long = "tt";
    internal const string Open = "zip_open";
    internal const string Get = "zip_get";
    internal const string GetCrc = "zip_get_crc32";
    internal const string Directory = "zip_list_dir";
    internal const string Close = "zip_close";
    internal const string OpenZip = "openzip";
    internal const string OpenRequest = "open";
    internal const string GetRequest = "get";
    internal const string CrcRequest = "get_crc32";
    internal const string ListRequest = "list_dir";
    internal const string StateRequest = "get_state";
    internal const string CloseRequest = "close";
    internal const string ParentDied = "parent_died";
    internal const string Exit = "EXIT";
    internal const string TrapExit = "trap_exit";
    internal const string ProcessFlag = "process_flag";
    internal const string SpawnLink = "spawn_link";
    internal const string Send = "!";
    internal const string Missing = "file_not_found";
    internal const string Header = "zip_file";
    internal const string ExtraHeader = "zip_file_extra";
    internal const string ArchiveComment = "zip_comment";
    internal const string FileInfo = "file_info";
    internal const string ReadInfo = "read_file_info";
    internal const string Regular = "regular";
    internal const string ReadWrite = "read_write";
    internal const string Undefined = "undefined";
    internal const string Extra = "extra";
    internal const string Extended = "extended_timestamp";
    internal const string Owners = "uid_gid";
    internal const string Verbose = "verbose";
    internal const string Cooked = "cooked";
    internal const string Raw = "raw";
    internal const string Memory = "memory";
    internal const string Cwd = "cwd";
    internal const string Comment = "comment";
    internal const string Compress = "compress";
    internal const string Uncompress = "uncompress";
    internal const string All = "all";
    internal const string Include = "add";
    internal const string Remove = "del";
    internal const string Files = "file_list";
    internal const string Filter = "file_filter";
    internal const string Keep = "keep_old_files";
    internal const string Skip = "skip_directories";
    internal const string Names = "names_only";
    internal const string BadOption = "bad_option";
    internal const string BadUnicode = "bad_unicode";
    internal const string BadRecord = "badrecord";
    internal const string BadEnd = "bad_eocd";
    internal const string BadEnd64 = "bad_eocd64";
    internal const string BadDirectory = "bad_central_directory";
    internal const string BadCentralHeader = "bad_cd_file_header";
    internal const string BadLocalHeader = "bad_local_file_header";
    internal const string BadFile = "bad_file_header";
    internal const string BadCrc = "bad_crc";
    internal const string InvalidName = "invalid_filename";
    internal const string Multiple = "multiple_disks_not_supported";
    internal const string NotArchive = "Not an archive file";
    internal const string EnsurePath = "ensure_path";
    internal const string EnsureDir = "ensure_dir";
    internal const string Delay = "delay";
    internal const string SetInfo = "set_file_info";
    internal const string Flush = "flush";
    internal const string Name = "name";
    internal const string Seek = "seek";
    internal const string Bof = "bof";
    internal const string Cur = "cur";
    internal const string Time = "time";
    internal const string Local = "local";
    internal const string Posix = "posix";
    internal const string Second = "second";
    internal const string True = "true";
    internal const string False = "false";
    internal const string LocalTime = "local_time";
    internal const string LocalConvert = "system_time_to_local_time";
    internal const string Universal = "localtime_to_universaltime";
    internal const string Timestamp = "universaltime_to_posixtime";
    internal const string SystemTime = "system_time";
    internal const string Gregorian = "datetime_to_gregorian_seconds";
    internal const string FromGregorian = "gregorian_seconds_to_datetime";
    internal const string GetValue = "get_value";
    internal const string Add = "+";
    internal const string Append = "++";
    internal const string Subtract = "--";
    internal const string Sort = "usort";
    internal const string Last = "last";
    internal const string Member = "member";
    internal const string Iolist = "iolist_to_binary";
    internal const string IoSize = "iolist_size";
    internal const string Crc = "crc32";
    internal const string PathType = "pathtype";
    internal const string Relative = "relative";
    internal const string Split = "split";
    internal const string Join = "join";
    internal const string Extension = "extension";
    internal const string Equal = "equal";
    internal const string Normalization = "nfc";
    internal const string Trim = "trim";
    internal const string Trailing = "trailing";
    internal const string IsFile = "is_file";
    internal const string IsDir = "is_dir";
    internal const string Decode = "characters_to_list";
    internal const string Encode = "characters_to_binary";
    internal const string Format = "format";
    internal const string Full = "full";
    internal const string Finish = "finish";
    internal const string Default = "default";
    internal const string Deflated = "deflated";
    internal const string Server = "-zip_open/2-fun-0-";
    internal const string GetInfo = "-foldl/3-fun-0-";
    internal const string GetEmpty = "-foldl/3-fun-1-";
    internal const string GetBin = "-foldl/3-fun-2-";
    internal const string SetLater = "-get_z_file/11-fun-0-";
    internal const string Silent = "silent";
    internal const string Feedback = "verbose_unzip";
    internal const string ReadOptions = "unzip_opts";
    internal const string ListOptions = "list_dir_opts";
    internal const string OpenOptions = "openzip_opts";
    internal const string WriteOptions = "zip_opts";
    internal const string RawInfo = "raw_file_info_public";
    internal const string RawNames = "-get_list_dir_opt/2-fun-0-";
    internal const string FileInList = "-get_unzip_opt/2-fun-1-";
    internal const string FilterFile = "-get_unzip_opt/2-fun-0-";
    internal const string KeepFile = "-get_unzip_opt/2-fun-2-";
    internal const string Both = "-fun_and_1/2-fun-0-";
    internal const string WriteFeedback = "verbose_zip";
    internal const string EmptyDirectory = "./";
    internal const string Slash = "/";
    internal const string Current = ".";
    internal const string Parent = "..";
    internal const string AbsoluteWarning = "Illegal absolute path: ~ts, converting to ~ts~n";
    internal const string LocationWarning = "Illegal path: ~ts, extracting in ~ts~n";
    internal const string EpochWarning = "Found timestamp before 1980, using 1st of Jan 1980~n";
    internal const string VerboseExtract = "extracting: ~ts\n";
    internal const string VerboseCreate = "adding: ~ts\n";
    internal const string ShortFormat = "~ts\n";
    internal const string LongFormat = "~10w ~s ~10w ~3w% ~ts ~ts\n";
    internal const string CommentFormat = "Archive comment: ~ts\n";
    internal const string DateFormat = "~s ~2w ~s:~s ~w";
    internal const string DoList = "do_list_dir";
    internal const string DoWrite = "do_zip";
    internal const string DoExtract = "do_unzip";
    internal const string DoPrint = "do_t";
    internal const string DoOpen = "do_openzip_open";
    internal const string HandleOpen = "openzip_open";
    internal const string HandleGet = "openzip_get";
    internal const string ServerLoop = "server_loop";
    internal const string CentralDir = "get_central_dir";
    internal const string EndOfDirectory = "get_end_of_central_dir";
    internal const string ReadOptionsLoop = "get_unzip_opt";
    internal const string WriteOptionsLoop = "get_zip_opt";
    internal const string ListOptionsLoop = "get_list_dir_opt";
    internal const string OpenOptionsLoop = "get_openzip_opt";
    internal const string FilterDirectories = "-do_list_dir/2-fun-0-";
    internal const string ListFilter = "-filter/2-lc$^0/1-0-";
    internal const string ListsSource = "lists.erl";
    internal const string UpdateDate = "update_extended_timestamp";
    internal const string UpdateOwner = "update_unix3";
    internal const string ParseExtra = "parse_extra";
    internal const string CheckName = "check_dir_level";
    internal const string Month = "month";
    internal static readonly string[] Suffixes = [".Z", ".zip", ".zoo", ".arc", ".lzh", ".arj"];
    internal static readonly string[] Systems =
    [
        "MS-DOS and OS/2", "Amiga", "OpenVMS", "UNIX", "VM/CMS", "Atari ST", "OS/2 H.P.F.S",
        "Macintosh", "Z-System", "CP/M", "Windows NTFS", "MVS", "VSE", "Acorn Risc", "VFAT",
        "alternate MVS", "BeOS", "Tandem", "OS/400", "OS X (Darwin)"
    ];
    internal static readonly (string Name, int Arity)[] Exports =
    [
        (Unzip, 1), (Unzip, 2), (Extract, 1), (Extract, 2), (Module, 2), (Module, 3),
        (Create, 2), (Create, 3), (Fold, 3), (List, 1), (List, 2), (Table, 1), (Table, 2),
        (Short, 1), (Long, 1), (Open, 1), (Open, 2), (Get, 1), (Get, 2), (GetCrc, 2),
        (Directory, 1), (Close, 1)
    ];
    internal const string Central = "cd_file_header";
    internal const string End = "eocd";
    internal const string Unix = "UNIX";
    internal const string ZipOptions = "get_zip_options";
    internal const string Days = "00";
    internal const string DoGet = "do_openzip_get";
    internal const string MessageError = "bad_msg";
    internal const string NotOpen = "not_open";
    internal const string NoCatch = "nocatch";
    internal const string FunctionGetCrc = "openzip_get_crc32";
    internal const string WriteFiles = "put_z_files";
    internal const string WriteFile = "put_z_file";
    internal const string ReadFiles = "get_z_files";
    internal const string ReadFile = "get_z_file";
    internal const string ReadArchive = "get_z_data";
    internal const string RawLong = "raw_long_print_info_etc";
    internal const string RawShort = "raw_short_print_info_etc";
    internal const string PrintHeader = "print_header";
    internal const string StateShort = "openzip_t";
    internal const string StateLong = "openzip_tt";
    internal const string StateShortFun = "-openzip_t/1-fun-0-";
    internal const string StateLongFun = "-openzip_tt/1-fun-0-";
    internal const string Each = "lists_foreach";
    internal const string GetCentralLoop = "get_cd_loop";
    internal const string UpdateExtras = "update_extra_fields";
    internal const string HeaderFromDirectory = "cd_file_header_to_file_info";
    internal const string FoldExtras = "-update_extra_fields/3-fun-0-";
    internal const string ListedInfo = "raw_file_info_etc";
    internal const string LocalHeader = "local_file_header";
    internal const string SystemLimit = "system_limit";
    internal const string SplitBinary = "split_binary";

    // Indices from OTP 29.2.1 zip.beam FunT. These functions escape in
    // process state, caller callbacks, delayed updates and option records.
    internal static readonly (int Index, string Name, int Arity, int Count)[] Functions =
    [
        (3, Server, 0, 1), (6, FileInList, 1, 1), (7, FilterFile, 1, 1),
        (9, Feedback, 1, 0), (10, Input, 2, 0), (11, KeepFile, 1, 0),
        (13, RawNames, 5, 0), (15, WriteFeedback, 1, 0), (16, Both, 1, 2),
        (17, Disk, 2, 0), (18, Silent, 1, 0), (19, All, 1, 0), (20, RawInfo, 5, 0),
        (28, SetLater, 1, 3), (30, GetInfo, 0, 1), (31, GetEmpty, 0, 0), (32, GetBin, 0, 2)
    ];
}
