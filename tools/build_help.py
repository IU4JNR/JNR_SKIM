"""Builds the HTML help (docs/help_en.html, docs/help_it.html) from docs/HELP.md and docs/HELP_IT.md.
Run: python3 tools/build_help.py   (needs: pip install markdown)"""
import re, pathlib, markdown
from markdown.extensions.toc import TocExtension

def slug(value, sep):
    # same anchors as GitHub: lower case, punctuation dropped, spaces -> '-', accented letters kept
    v = value.strip().lower()
    v = re.sub(r"[^\w\- ]", "", v, flags=re.UNICODE)
    return v.replace(" ", "-")

CSS = """
body{font-family:Segoe UI,Arial,sans-serif;max-width:980px;margin:0 auto;padding:24px 28px 60px;color:#1d2330;line-height:1.5;background:#fbfcfe}
h1{color:#0b5394;border-bottom:3px solid #0b5394;padding-bottom:6px}
h2{color:#0b5394;margin-top:34px;border-bottom:1px solid #d5dde8;padding-bottom:3px}
code,pre{font-family:Consolas,monospace;background:#eef2f7;border-radius:4px}
code{padding:1px 4px} pre{padding:10px;overflow:auto}
table{border-collapse:collapse;margin:10px 0;width:100%}
th,td{border:1px solid #cfd8e3;padding:6px 9px;vertical-align:top;text-align:left}
th{background:#e7eef7}
tr:nth-child(even) td{background:#f4f7fb}
a{color:#0b5394}
"""

root = pathlib.Path(__file__).resolve().parent.parent / "docs"
for src, dst, lang, other, other_html in [("HELP.md", "help_en.html", "en", "HELP_IT.md", "help_it.html"),
                                          ("HELP_IT.md", "help_it.html", "it", "HELP.md", "help_en.html")]:
    text = (root / src).read_text(encoding="utf-8").replace(f"]({other})", f"]({other_html})")
    body = markdown.markdown(text, extensions=["tables", "fenced_code", TocExtension(slugify=slug)])
    title = "JNR_SKM — " + ("User guide" if lang == "en" else "Guida all'uso")
    html = f"<!DOCTYPE html>\n<html lang=\"{lang}\"><head><meta charset=\"utf-8\"><title>{title}</title><style>{CSS}</style></head>\n<body>\n{body}\n</body></html>\n"
    (root / dst).write_text(html, encoding="utf-8")
    print(dst, len(html))
