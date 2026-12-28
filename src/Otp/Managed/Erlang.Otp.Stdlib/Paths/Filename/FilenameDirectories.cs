// SPDX-License-Identifier: Apache-2.0
// Copyright Ericsson AB 1997-2025. All Rights Reserved.
// C# port of OTP-29.2.1 lib/stdlib/src/filename.erl. See licenses/OTP-LICENSE.txt.
namespace Erlang;

internal static class FilenameDirectories
{
    internal const string XdgDataHome = "XDG_DATA_HOME";
    internal const string XdgConfigHome = "XDG_CONFIG_HOME";
    internal const string XdgCacheHome = "XDG_CACHE_HOME";
    internal const string XdgDataDirs = "XDG_DATA_DIRS";
    internal const string XdgConfigDirs = "XDG_CONFIG_DIRS";
    internal const string DataHome = ".local/share";
    internal const string ConfigHome = ".config";
    internal const string CacheHome = ".cache";
    internal const string DataDirs = "/usr/local/share/:/usr/share/";
    internal const string ConfigDirs = "/etc/xdg";
    internal const string LinuxLog = "log";
    internal const string LibrarySupport = "Library/Application Support";
    internal const string LibraryCaches = "Library/Caches";
    internal const string LibraryLogs = "Library/Logs";
    internal const string SiteSupport = "/Library/Application Support";
    internal const string AppData = "APPDATA";
    internal const string LocalAppData = "LOCALAPPDATA";
    internal const string Local = "Local";
    internal const string Roaming = "Roaming";
    internal const string WindowsLog = "Logs";
    internal const string WindowsCache = "Cache";
}
