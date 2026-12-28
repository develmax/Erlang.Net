// SPDX-License-Identifier: Apache-2.0
// Based on OTP-29.2.1 erts/preloaded/src/erl_prim_loader.erl.
// Copyright Ericsson AB 1996-2026. See licenses/OTP-LICENSE.txt.
namespace Erlang;

internal static class LocalLoaderNames
{
    internal const string Module = CodeLibraryDependencies.Loader;
    internal const string State = "prim_state";
    internal const string Efile = "efile";
    internal const string Get = "get";
    internal const string Put = "put";
    internal const string Loader = "loader";
    internal const string Debug = "loader_debug";
    internal const string Primary = "primary";
    internal const string ConfigError = "The selected local loader supports only an efile bootstrap";
    internal const string NeedFiles = "Select managed loader init, local file server, prim_file and prim_zip for the local archive loader";
    internal const string InvalidDirectory = "invalid_current_directory";
    internal const string InvalidReport = "Invalid current directory or invalid filename mode: loader cannot read current directory\n";
    internal const string Archive = LocalDirectoryLoaderNames.Archive;
    internal const string PrimaryRequest = "set_primary_archive";
    internal const string Purge = "purge_archive_cache";
    internal const string GetFile = "get_file";
    internal const string GetPath = "get_path";
    internal const string SetPath = "set_path";
    internal const string Basename = "is_basename";
    internal const string GetModules = "get_modules";
    internal const string GetCwd = WorkingDirectoryNames.Request;
    internal const string PrimInit = "prim_init";
    internal const string PrimReadFile = "prim_read_file";
    internal const string PrimListDir = "prim_list_dir";
    internal const string PrimReadInfo = "prim_read_file_info";
    internal const string PrimGetCwd = "prim_get_cwd";
    internal const string ListDir = PrimFileDirectory.List;
    internal const string ReadInfo = PrimFileMetadata.ReadFile;
    internal const string LinkInfo = PrimFileMetadata.ReadLink;
    internal const string ReadLink = "read_link";
    internal const string Undefined = PrimZipNames.Undefined;
    internal const string True = ErlangBooleanAtoms.True;
    internal const string False = ErlangBooleanAtoms.False;
    internal const string Schedulers = "schedulers_online";
    internal const string SystemInfo = "system_info";
    internal const string OsType = "os_type";
    internal const string Windows = "win32";
    internal const string Spawn = "spawn_link";
    internal const string SpawnMonitor = "spawn_monitor";
    internal const string Registered = "registered_name";
    internal const string ProcessInfo = "process_info";
    internal const string Register = "register";
    internal const string Send = "send";
    internal const string Down = "DOWN";
    internal const string Process = "process";
    internal const string Exit = "EXIT";
    internal const string Crash = "crash";
    internal const string Returned = "bad_return";
    internal const string Missing = "enoent";
    internal const string NotDirectory = "enotdir";
    internal const string ManyFiles = "emfile";
    internal const string Invalid = "einval";
    internal const string Gc = "garbage_collect";
    internal const string Display = "display";
    internal const string EarlyStop = "ignore";
    internal const string Read = "-prim_read_file/2-fun-0-";
    internal const string List = "-prim_list_dir/2-fun-0-";
    internal const string Info = "-prim_read_file_info/3-fun-0-";
    internal const string Open = "-open_archive/4-fun-0-";
    internal const string VirtualInfo = "-ensure_virtual_dirs/6-fun-0-";
    internal const string VirtualContents = "-ensure_virtual_dirs/6-fun-1-";
    internal const string Fold = "-foldl_archive/3-fun-0-";
    internal const string Ebins = "-load_prim_archive/3-fun-0-";
    internal const string Main = "-start/0-fun-0-";
    internal const string Parallel = "-efile_get_mods_par/3-fun-0-";
    internal const string Worker = "-efile_gm_spawn_1/6-fun-0-";
    internal const string BinaryDirs = "/ebin";
    internal const string ReverseEbin = "nibe";
    internal const string Parent = "..";
    internal const string Current = ".";
    internal const string DeepMember = "deep_member";
    internal const string NameSplit = LocalDirectoryLoaderNames.Split;
    internal const string BadState = "badrecord";
    internal const string Paths = "to_strs";
    internal const string SplitPath = "path_split";
    internal const string Normalize = "normalize";
    internal const string ArchiveExtension = "archive_extension";
    internal const string BinaryExtension = "objfile_extension";
    internal const string Ez = LocalDirectoryLoaderNames.Extension;
    internal const string Beam = ".beam";
    internal static readonly string[] Required =
    [
        ErlangModuleNames.Module, InitializationNames.Module, ListModuleNames.Module, OsNativeNames.Module,
        PersistentTermNativeNames.Module, LocalFileNames.Module, PrimZipNames.Module
    ];

    internal static readonly (string Name, int Arity)[] Exports =
    [
        (LocalFileNames.Start, 0), (SetPath, 1), (GetPath, 0), (GetFile, 1), (LocalFileNames.ReadFile, 1),
        (ListDir, 1), (ReadInfo, 1), (LinkInfo, 1), (GetCwd, 0), (GetCwd, 1), (PrimInit, 0),
        (PrimReadFile, 2), (PrimListDir, 2), (PrimReadInfo, 3), (PrimGetCwd, 2),
        (PrimaryRequest, 4), (Purge, 0), (GetModules, 3), (GetModules, 2), (Basename, 1)
    ];
}
