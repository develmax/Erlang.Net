using System;
using System.Collections.Generic;
using System.ComponentModel.Composition;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.LanguageServer.Client;
using Microsoft.VisualStudio.Threading;
using Microsoft.VisualStudio.Utilities;

namespace Erlang.Net.VisualStudio;

[Export(typeof(ILanguageClient))]
[ContentType("ErlangNet")]
public sealed class ErlangLanguageClient : ILanguageClient
{
    [Export, Name("ErlangNet"), BaseDefinition(CodeRemoteContentDefinition.CodeRemoteContentTypeName)]
    internal static readonly ContentTypeDefinition Erlang = null;

    [Export, FileExtension(".erl"), ContentType("ErlangNet")]
    internal static readonly FileExtensionToContentTypeDefinition Module = null;

    [Export, FileExtension(".hrl"), ContentType("ErlangNet")]
    internal static readonly FileExtensionToContentTypeDefinition Header = null;

    public string Name => "Erlang.Net";
    public IEnumerable<string> ConfigurationSections => null;
    public object InitializationOptions => null;
    public IEnumerable<string> FilesToWatch => null;
    public bool ShowNotificationOnInitializeFailed => true;
    public event AsyncEventHandler<EventArgs> StartAsync;
    public event AsyncEventHandler<EventArgs> StopAsync { add { } remove { } }

    public Task OnLoadedAsync() => StartAsync.InvokeAsync(this, EventArgs.Empty);

    public Task OnServerInitializedAsync() => Task.CompletedTask;

    public Task<InitializationFailureContext> OnServerInitializeFailedAsync(ILanguageClientInitializationInfo info)
        => Task.FromResult(new InitializationFailureContext { FailureMessage = "Check the Erlang.Net server and .NET 10 or 11 installation." });

    public Task<Connection> ActivateAsync(CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        string folder = Path.GetDirectoryName(typeof(ErlangLanguageClient).Assembly.Location);
        string server = Path.Combine(folder, "server", "Erlang.LanguageServer.dll");
        using var process = Process.Start(new ProcessStartInfo("dotnet", "\"" + server + "\"")
        {
            WorkingDirectory = folder,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true
        });

        return Task.FromResult(new Connection(process.StandardOutput.BaseStream, process.StandardInput.BaseStream));
    }
}
