using System.Text.Json.Nodes;

internal sealed partial class OtpUpdate
{
    private static void Package(string work)
    {
        string root = Path.Combine(work, "repo");
        var receipt = Read(work, "prepared.json");
        string head = Field(receipt, "head");
        string patch = Path.Combine(work, "update.patch");
        Check(!File.Exists(patch) && Run(
            root,
            "git",
            "rev-parse",
            "HEAD"
        ) == head, root);
        var boot = Read(work, "boot.json");
        Check(boot["stable"]!.GetValue<bool>() && Field(boot, "sha256") == Hash(Path.Combine(root, Boot)), Boot);
        var contracts = Read(work, "contracts-inputs.json");
        Check(
            Field(contracts, "boot") == Field(boot, "sha256") &&
            Field(contracts, "report") == Hash(Path.Combine(work, "contracts.json")),
            "contracts.json"
        );
        Check(Field(Read(root, Pin), "commit") == Field(receipt, "commit"), Pin);
        Run(
            root,
            "git",
            "add",
            "--",
            ".github/workflows",
            ":(glob)examples/**/*.csproj",
            "tools",
            "tests",
            "src",
            Pin
        );
        string tree = Run(root, "git", "write-tree");
        Run(
            root,
            "git",
            "diff",
            "--cached",
            "--binary",
            "--full-index",
            "--no-renames",
            "--no-ext-diff",
            "--output=" + patch,
            head
        );
        Save(
            Path.Combine(work, "bundle.json"),
            new JsonObject
            {
                ["head"] = head,
                ["tree"] = tree,
                ["patch"] = Hash(patch),
                ["target"] = Field(receipt, "commit"),
                ["promotionReady"] = false
            }
        );
    }

    private static void Transfer(string work, string checkout, bool reverse)
    {
        var bundle = Read(work, "bundle.json");
        string patch = Path.Combine(work, "update.patch");
        string head = Field(bundle, "head");
        Check(Field(bundle, "patch") == Hash(patch), patch);
        Check(!Inside(checkout, Environment.CurrentDirectory) && !Inside(checkout, work), checkout);
        if (!reverse && !Directory.Exists(checkout))
        {
            Run(
                ".",
                "git",
                "clone",
                "--quiet",
                "--shared",
                "--no-checkout",
                ".",
                checkout
            );
            Run(
                checkout,
                "git",
                "sparse-checkout",
                "set",
                "--cone",
                ".github",
                "examples",
                "src",
                "tools",
                "tests",
                "licenses",
                "build"
            );
            Run(
                checkout,
                "git",
                "checkout",
                "--quiet",
                "--detach",
                head
            );
            Run(
                checkout,
                "git",
                "remote",
                "remove",
                "origin"
            );
            File.WriteAllText(Path.Combine(checkout, ".git", "otp-update"), Hash(patch));
        }

        string marker = Path.Combine(checkout, ".git", "otp-update");
        Check(
            File.ReadAllText(marker) == Hash(patch) && Run(
                checkout,
                "git",
                "rev-parse",
                "HEAD"
            ) == head &&
            Run(
                checkout,
                "git",
                "rev-parse",
                "--abbrev-ref",
                "HEAD"
            ) == "HEAD",
            checkout
        );
        string original = Run(
            checkout,
            "git",
            "rev-parse",
            "HEAD^{tree}"
        );
        string target = Field(bundle, "tree");
        Check(Run(checkout, "git", "write-tree") == (reverse ? target : original), checkout);
        Check(
            Run(
                checkout,
                "git",
                "diff",
                "--name-only"
            ) == "" &&
            Run(
                checkout,
                "git",
                "ls-files",
                "--others",
                "--exclude-standard"
            ) == "",
            checkout
        );
        string[] options = reverse ? ["--reverse"] : [];
        Run(checkout, "git", ["apply", "--check", "--index", "--whitespace=nowarn", .. options, patch]);
        Run(checkout, "git", ["apply", "--index", "--whitespace=nowarn", .. options, patch]);
        string actual = Run(checkout, "git", "write-tree");
        Check(actual == (reverse ? original : target), checkout);
        Console.WriteLine(actual);
    }
}
