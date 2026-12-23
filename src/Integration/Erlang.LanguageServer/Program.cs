using System.Text;
using System.Text.Json;
using Erlang.LanguageServer;

var input = new BufferedStream(Console.OpenStandardInput());
var output = Console.OpenStandardOutput();
var open = new Dictionary<string, Document>();
var roots = new HashSet<string>();
bool shutdown = false;

while (Read() is { } request)
{
    if (!request.TryGetProperty("method", out var method)) continue;
    string? name = method.GetString();
    if (name == "exit") return shutdown ? 0 : 1;
    bool reply = request.TryGetProperty("id", out var id);
    try
    {
        request.TryGetProperty("params", out var p);
        var result = Dispatch(name, p);
        if (reply) Send(new { jsonrpc = "2.0", id, result });
    }
    catch (Exception ex)
    {
        if (reply) Send(new { jsonrpc = "2.0", id, error = new { code = ex is NotSupportedException ? -32601 : -32602, message = ex.Message } });
    }
}
return 0;

object? Dispatch(string? method, JsonElement p)
{
    if (method == "initialize")
    {
        if (p.TryGetProperty("workspaceFolders", out var folders) && folders.ValueKind == JsonValueKind.Array)
            foreach (var folder in folders.EnumerateArray()) AddRoot(folder.GetProperty("uri").GetString());
        if (p.TryGetProperty("rootUri", out var root)) AddRoot(root.GetString());

        return new
        {
            capabilities = new
            {
                textDocumentSync = 1,
                definitionProvider = true,
                referencesProvider = true,
                documentSymbolProvider = true,
                hoverProvider = true,
                completionProvider = new { triggerCharacters = new[] { ":" } }
            }
        };
    }
    if (method == "shutdown")
    {
        shutdown = true;

        return null;
    }
    if (method is null || !method.StartsWith("textDocument/")) throw new NotSupportedException(method);
    var file = p.GetProperty("textDocument");
    var uri = new Uri(file.GetProperty("uri").GetString()!);
    if (!uri.IsFile || uri.IsUnc) return null;
    var path = LocalPath(uri);
    if (method is "textDocument/didOpen" or "textDocument/didChange" or "textDocument/didClose")
    {
        open.Remove(path);
        if (method != "textDocument/didClose")
        {
            var change = method.EndsWith("Open") ? file : p.GetProperty("contentChanges").EnumerateArray().Last();
            open[path] = new Document(path, change.GetProperty("text").GetString()!, true);
        }
        Send(new
        {
            jsonrpc = "2.0",
            method = "textDocument/publishDiagnostics",
            @params = new { uri, diagnostics = open.GetValueOrDefault(path)?.Diagnostics ?? [] }
        });

        return null;
    }
    if (!open.TryGetValue(path, out var doc)) return null;
    if (method == "textDocument/documentSymbol")
        return doc.Symbols.Where(x => x.Definition).DistinctBy(x => x.Key).Select(x =>
        {
            var range = doc.Range(x.Start, x.End);

            return new { name = x.Key.Label, detail = x.Key.Module, kind = 12, range, selectionRange = range };
        });
    var pos = p.GetProperty("position");
    int offset = doc.Offset(pos.GetProperty("line").GetInt32(), pos.GetProperty("character").GetInt32());
    if (method == "textDocument/completion")
    {
        int end = offset;
        while (end > 0 && Identifier(doc.Text[end - 1])) end--;
        string module = doc.Module;
        if (end > 0 && doc.Text[end - 1] == ':')
        {
            int start = --end;
            while (start > 0 && Identifier(doc.Text[start - 1])) start--;
            module = doc.Text[start..end];
        }

        return Documents(path).SelectMany(pair => pair.Value.Symbols)
            .Where(x => x.Definition && x.Key.Module == module).Select(x => x.Key).Distinct()
            .Select(x => new { label = x.Label, kind = 3, insertText = x.Name, detail = x.Module });
    }
    var item = doc.Symbols.FirstOrDefault(x => x.Start <= offset && offset <= x.End);
    if (item == null) return null;
    if (method == "textDocument/hover")
        return new
        {
            contents = new { kind = "plaintext", value = $"{item.Key.Module}:{item.Key.Label}" },
            range = doc.Range(item.Start, item.End)
        };
    if (method is not ("textDocument/definition" or "textDocument/references")) throw new NotSupportedException(method);
    bool references = method.EndsWith("references");
    bool include = !references || p.GetProperty("context").GetProperty("includeDeclaration").GetBoolean();

    return from pair in Documents(path)
           from symbol in pair.Value.Symbols
           where symbol.Key == item.Key && (symbol.Definition ? include : references)
           select new { uri = new Uri(pair.Key).AbsoluteUri, range = pair.Value.Range(symbol.Start, symbol.End) };
}

static bool Identifier(char c) => char.IsLetterOrDigit(c) || c is '_' or '@';

// VS Code percent-encodes the drive separator (file:///c%3A/...).
static string LocalPath(Uri uri)
{
    var path = uri.LocalPath;
    if (OperatingSystem.IsWindows() && path.Length >= 4 && path[0] == '/' && path[2] == ':')
        return Path.GetFullPath(path[1..]);

    return path;
}

void AddRoot(string? value)
{
    if (Uri.TryCreate(value, UriKind.Absolute, out var uri) && uri.IsFile && !uri.IsUnc)
        roots.Add(LocalPath(uri));
}

IEnumerable<KeyValuePair<string, Document>> Documents(string path)
{
    foreach (var pair in open) yield return pair;
    var seen = new HashSet<string>(open.Keys, OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
    var pending = new Queue<string>(roots);
    if (pending.Count == 0) pending.Enqueue(Path.GetDirectoryName(path)!);
    var options = new EnumerationOptions { AttributesToSkip = FileAttributes.ReparsePoint | FileAttributes.Hidden };
    int budget = 4096;
    while (pending.TryDequeue(out var dir) && --budget > 0)
    {
        string[] entries;
        try
        {
            entries = Directory.GetFileSystemEntries(dir, "*", options);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            continue;
        }
        foreach (var entry in entries)
        {
            if (Directory.Exists(entry))
            {
                if (Path.GetFileName(entry) is not ("obj" or "bin" or "node_modules" or "_build" or "artifacts"))
                    pending.Enqueue(entry);
                continue;
            }
            if (!entry.EndsWith(".erl") || !seen.Add(entry)) continue;
            if (--budget <= 0) yield break;
            Document doc;
            try
            {
                if (new FileInfo(entry).Length > 2097152) continue;
                doc = new Document(entry, File.ReadAllText(entry), false);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                continue;
            }
            yield return new(entry, doc);
        }
    }
}

JsonElement? Read()
{
    var header = new StringBuilder();
    while (header.Length < 8192)
    {
        int ch = input.ReadByte();
        if (ch == -1) return null;
        header.Append((char)ch);
        if (ch != 10 || !header.ToString().EndsWith("\r\n\r\n")) continue;
        foreach (var line in header.ToString().Split("\r\n"))
        {
            if (!line.StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase)) continue;
            int size = int.Parse(line[15..]);
            if (size is < 0 or > 33554432) return null;
            var bytes = new byte[size];
            input.ReadExactly(bytes);

            return JsonSerializer.Deserialize<JsonElement>(bytes);
        }
        break;
    }

    return null;
}

void Send(object payload)
{
    var bytes = JsonSerializer.SerializeToUtf8Bytes(payload);
    output.Write(Encoding.ASCII.GetBytes($"Content-Length: {bytes.Length}\r\n\r\n"));
    output.Write(bytes);
    output.Flush();
}
