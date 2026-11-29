Add-Type -TypeDefinition @"
using System.Runtime.InteropServices;
public static class HandleProbe {
    [DllImport("kernel32.dll")] public static extern nint GetStdHandle(int id);
    [DllImport("kernel32.dll")] public static extern uint GetFileType(nint handle);
    [DllImport("kernel32.dll")] public static extern bool GetConsoleMode(nint handle, out uint mode);
}
"@
$rows=foreach ($id in -10,-11,-12) {
    $handle=[HandleProbe]::GetStdHandle($id)
    $mode=[uint32]0
    @{Selector=$id;FileType=[HandleProbe]::GetFileType($handle);ConsoleMode=[HandleProbe]::GetConsoleMode($handle,[ref]$mode)}
}
$rows | ConvertTo-Json
