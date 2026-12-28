using Erlang;
using System.Security.Cryptography;
using System.Text.Json;
using static DirectCheckNames;

internal static class DirectAdmission
{
    internal static async Task<int> Inspect(string file)
    {
        byte[] bytes = await File.ReadAllBytesAsync(file);
        string imageSha256 = Convert.ToHexString(SHA256.HashData(bytes));
        await using var runtime = new ProcessRuntime();
        try
        {
            var image = runtime.Modules.PrepareBeamWithRegistryImports(bytes);
            if (image.Name != CompilerModules[^1])
                throw new InvalidOperationException(Invalid);

            Console.WriteLine(JsonSerializer.Serialize(new { status = Admitted, imageSha256, image.Name }));
        }
        catch (InvalidDataException error)
        {
            var details = error.Data.Keys.Cast<object>().ToDictionary(
                key => key.ToString()!,
                key => error.Data[key]?.ToString(),
                StringComparer.Ordinal
            );
            Console.WriteLine(JsonSerializer.Serialize(new { status = Refused, imageSha256, error.Message, details }));
        }

        return 0;
    }
}
