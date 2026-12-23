"""Render the same chapters for Pages and the GitHub Wiki."""
from pathlib import Path
import html
import re
import shutil

import markdown

root = Path(__file__).resolve().parents[2]
out = root / "artifacts/handbook"
site, wiki = out / "site", out / "wiki"
for directory in (site, wiki):
    directory.mkdir(exist_ok=True, parents=True)

chapters = ["Home", "Applications", "Components", "Cookbook", "Editors", "Releases"]
source = root / "docs/handbook"
if set(chapters) != {p.stem for p in source.glob("*.md")}:
    raise ValueError("Update the handbook navigation for changed chapters")
shutil.copyfile(root / "docs/brand/erlang-net.png", site / "mark.png")


def filename(name):
    if name not in chapters:
        raise ValueError(f"Unknown chapter {name}")
    return "index.html" if name == "Home" else name + ".html"


def link(match):
    name = match[1]
    filename(name)
    return "](" + name + ")"


for chapter in chapters:
    text = (source / (chapter + ".md")).read_text(encoding="utf8")
    if not text.startswith("# "):
        raise ValueError(f"No heading in {chapter}")
    title = html.escape(text.splitlines()[0][2:])
    wiki_text = re.sub(r"\]\(([^)]+)\.md\)", lambda m: m[0] if "://" in m[1] else link(m), text)
    (wiki / (chapter + ".md")).write_text(wiki_text, encoding="utf8")
    body = markdown.markdown(text, extensions=["tables", "fenced_code"])
    body = re.sub(r'href="([^"/:]+)\.md"', lambda m: f'href="{filename(m[1])}"', body)
    nav = " ".join(f'<a href="{filename(name)}" aria-current="{str(name == chapter).lower()}">{name}</a>'
                   for name in chapters)
    page = f"""<!doctype html>
<html lang="en"><meta charset="utf-8"><meta name="viewport" content="width=device-width, initial-scale=1">
<title>{title} · Erlang.Net</title><link rel="icon" href="mark.png">
<style>
body{{font:17px/1.65 system-ui;color:#202540;margin:2rem auto;max-width:64rem;padding:0 5%}}
header,nav{{display:flex;align-items:center;gap:1rem;flex-wrap:wrap}}header{{font-size:1.4rem;font-weight:700}}
nav{{margin:1rem 0 3rem;border-bottom:1px solid #ccd0e3;padding-bottom:1rem}}
a{{color:#4936bd;text-underline-offset:4px}}[aria-current=true]{{font-weight:bold}}
h1,h2{{line-height:1.2;letter-spacing:-.03em}}h2{{margin-top:2em}}p,li{{max-width:78ch}}
pre{{background:#181b36;color:#edeeff;padding:1.25rem;border-radius:.6rem;overflow:auto}}
table{{display:block;overflow:auto;border-collapse:collapse}}td,th{{padding:.6rem;text-align:left;vertical-align:top;border-bottom:1px solid #dee1ef}}
th{{background:#f0effc}}td{{min-width:8rem}}code{{font-size:.93em}}
</style><header><img src="mark.png" width="56" height="56" alt="">Erlang.Net</header>
<nav>{nav}</nav><main>{body}</main></html>"""
    (site / filename(chapter)).write_text(page, encoding="utf8")

(wiki / "Handbook-Index.md").write_text(
    "# Erlang.Net handbook\n\n" + "\n".join(f"- [[{name}]]" for name in chapters) + "\n", encoding="utf8")
