using System.Text;
using System.Text.Json;
using Erlang.LanguageServer;

if (args is ["--analyze", var mode, var report, var manifest])
    return AnalysisCommand.Run(mode, report, manifest);

if (args is ["--catalog", var repository])
{
    Catalog.Generate(repository);

    return 0;
}

var input = new BufferedStream(Console.OpenStandardInput());
var output = Console.OpenStandardOutput();
using var workspace = new Workspace();
bool shutdown = false;
bool related = false;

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
        related = p.TryGetProperty("capabilities", out var caps) && caps.TryGetProperty("textDocument", out var client) &&
            client.TryGetProperty("publishDiagnostics", out _);
        if (p.TryGetProperty("workspaceFolders", out var folders) && folders.ValueKind == JsonValueKind.Array)
            foreach (var folder in folders.EnumerateArray()) AddRoot(folder.GetProperty("uri").GetString());
        if (p.TryGetProperty("rootUri", out var root)) AddRoot(root.GetString());

        return new
        {
            capabilities = new
            {
                textDocumentSync = 2,
                definitionProvider = true,
                workspaceSymbolProvider = true,
                referencesProvider = true,
                documentSymbolProvider = true,
                hoverProvider = true,
                renameProvider = new { prepareProvider = true },
                codeActionProvider = true,
                semanticTokensProvider = new { legend = new { tokenTypes = Document.Legend, tokenModifiers = new[] { "defaultLibrary" } }, full = true, range = true },
                signatureHelpProvider = new { triggerCharacters = new[] { "(", "," } },
                completionProvider = new { triggerCharacters = new[] { ":", "?", "#", "{", "." } }
            }
        };
    }
    if (method == "shutdown")
    {
        shutdown = true;

        return null;
    }
    if (method == "erlang/mixedCompletion") return MixedRequests.Complete(p);
    if (method == "erlang/indexStatus") return new { workspace.Parsed, workspace.Partial };
    if (method == "workspace/symbol")
    {
        workspace.Refresh();
        string query = p.GetProperty("query").GetString() ?? "";

        return (from source in workspace.Documents()
                from symbol in source.Symbols.Where(s => s.Definition).DistinctBy(s => s.Key)
                where $"{symbol.Key.Module}:{symbol.Key.Label}".Contains(query, StringComparison.OrdinalIgnoreCase)
                select new
                {
                    name = symbol.Key.Label,
                    kind = 12,
                    containerName = source.Module,
                    location = new { uri = new Uri(source.FilePath).AbsoluteUri, range = source.Range(symbol.Start, symbol.End) }
                }).Take(512);
    }
    if (method is null || !method.StartsWith("textDocument/")) throw new NotSupportedException(method);
    workspace.Refresh();
    var file = p.GetProperty("textDocument");
    var uri = new Uri(file.GetProperty("uri").GetString()!);
    if (!uri.IsFile || uri.IsUnc) return null;
    var path = LocalPath(uri);
    if (method is "textDocument/didOpen" or "textDocument/didChange" or "textDocument/didClose")
    {
        string? text = method switch
        {
            "textDocument/didOpen" => file.GetProperty("text").GetString(),
            "textDocument/didChange" => workspace.Apply(path, p.GetProperty("contentChanges")),
            _ => null
        };
        workspace.Change(path, text);
        var affectedPaths = related ? workspace.PendingBuffers.Where(other => other != path).ToArray() : [];
        var diagnostics = text == null ? [] : workspace.Get(path)!.Diagnostics;
        if (related)
        {
            foreach (var affected in affectedPaths)
            {
                var updated = workspace.Get(affected)!.Diagnostics;
                Send(new
                {
                    jsonrpc = "2.0",
                    method = "textDocument/publishDiagnostics",
                    @params = new { uri = new Uri(affected).AbsoluteUri, diagnostics = updated }
                });
            }
        }
        Send(new { jsonrpc = "2.0", method = "textDocument/publishDiagnostics", @params = new { uri, diagnostics } });

        return null;
    }
    var doc = workspace.Get(path);
    if (doc == null) return null;

    int Offset(JsonElement pos) => doc.Offset(pos.GetProperty("line").GetInt32(), pos.GetProperty("character").GetInt32());
    if (method == "textDocument/documentSymbol")
        return doc.Symbols.Where(x => x.Definition).DistinctBy(x => x.Key).Select(x =>
        {
            var range = doc.Range(x.Start, x.End);

            return new { name = x.Key.Label, detail = x.Key.Module, kind = 12, range, selectionRange = range };
        });
    if (method == "textDocument/semanticTokens/full") return doc.Semantic(0, int.MaxValue);
    if (method is "textDocument/semanticTokens/range" or "textDocument/codeAction")
    {
        var range = p.GetProperty("range");
        var start = range.GetProperty("start");
        var end = range.GetProperty("end");
        if (method.EndsWith("codeAction")) return doc.Fixes(Offset(start), Offset(end));

        return doc.Semantic(start.GetProperty("line").GetInt32(), end.GetProperty("line").GetInt32());
    }
    int offset = Offset(p.GetProperty("position"));
    if (method == "textDocument/completion") return doc.Complete(workspace, offset);
    if (method == "textDocument/signatureHelp") return doc.Signature(workspace, offset);
    if (method is not ("textDocument/definition" or "textDocument/references" or "textDocument/hover" or
        "textDocument/rename" or "textDocument/prepareRename")) throw new NotSupportedException(method);
    bool include = method != "textDocument/references" || p.GetProperty("context").GetProperty("includeDeclaration").GetBoolean();

    return doc.Lookup(
        workspace,
        method,
        offset,
        method == "textDocument/rename" ? p.GetProperty("newName").GetString()! : null,
        include
    );
}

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
        workspace.Add(LocalPath(uri));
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
