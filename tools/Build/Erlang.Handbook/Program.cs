using System.Net;
using System.Text.RegularExpressions;
using Markdig;

const string source = "docs/handbook";
const string site = "artifacts/handbook/site";
const string wiki = "artifacts/handbook/wiki";
string[] names = ["Home", "Applications", "Components", "Cookbook", "Editors", "VisualStudio", "Releases"];
if (!names.ToHashSet().SetEquals(Directory.GetFiles(source, "*.md").Select(path => Path.GetFileNameWithoutExtension(path))))
    throw new InvalidDataException(HandbookErrors.Chapter);
Directory.CreateDirectory(site);
Directory.CreateDirectory(wiki);
File.Copy("docs/brand/erlang-net.svg", site + "/mark.svg", true);
var pipeline = new MarkdownPipelineBuilder().UsePipeTables().DisableHtml().Build();
foreach (string name in names)
{
    string text = File.ReadAllText($"{source}/{name}.md");
    if (!text.StartsWith("# "))
        throw new InvalidDataException(HandbookErrors.Chapter);
    string title = WebUtility.HtmlEncode(text.Split('\n')[0][2..].Trim());
    string mirror = Regex.Replace(text, @"\]\(([^)/:]+)\.md\)", m => $"]({Validate(m.Groups[1].Value)})");
    const string logo = "<img src=\"https://raw.githubusercontent.com/develmax/Erlang.Net/main/docs/brand/erlang-net.svg\" width=\"64\" height=\"64\" alt=\"Erlang.Net\" />";
    mirror = logo + "\n\n" + mirror;
    File.WriteAllText($"{wiki}/{name}.md", mirror);
    string body = Regex.Replace(Markdown.ToHtml(text, pipeline), "href=\"([^\"/:]+)\\.md\"",
        m => $"href=\"{FileName(m.Groups[1].Value)}\"");
    string nav = string.Join(" ", names.Select(n =>
        $"<a href=\"{FileName(n)}\" aria-current=\"{(n == name ? "true" : "false")}\">{n}</a>"));
    string page = $$"""
<!doctype html>
<html lang="en"><meta charset="utf-8"><meta name="viewport" content="width=device-width, initial-scale=1">
<title>{{title}} · Erlang.Net</title><link rel="icon" href="mark.svg">
<style>
body{font:17px/1.65 system-ui;color:#202540;margin:2rem auto;max-width:64rem;padding:0 5%}
header,nav{display:flex;align-items:center;gap:1rem;flex-wrap:wrap}header{font-size:1.4rem;font-weight:700}
nav{margin:1rem 0 3rem;border-bottom:1px solid #ccd0e3;padding-bottom:1rem}
a{color:#4936bd;text-underline-offset:4px}[aria-current=true]{font-weight:bold}
h1,h2{line-height:1.2;letter-spacing:-.03em}h2{margin-top:2em}p,li{max-width:78ch}
pre{background:#181b36;color:#edeeff;padding:1.25rem;border-radius:.6rem;overflow:auto}
table{display:block;overflow:auto;border-collapse:collapse}td,th{padding:.6rem;text-align:left;vertical-align:top;border-bottom:1px solid #dee1ef}
th{background:#f0effc}td{min-width:8rem}code{font-size:.93em}
</style><header><img src="mark.svg" width="56" height="56" alt="">Erlang.Net</header>
<nav>{{nav}}</nav><main>{{body}}</main></html>
""";
    File.WriteAllText($"{site}/{FileName(name)}", page);
}
File.WriteAllLines(wiki + "/Handbook-Index.md", new[] { "# Erlang.Net handbook", "" }.Concat(names.Select(n => $"- [[{n}]]")));

string Validate(string name) => names.Contains(name) ? name : throw new InvalidDataException(HandbookErrors.Chapter + ": " + name);

string FileName(string name) => Validate(name) == "Home" ? "index.html" : name + ".html";
