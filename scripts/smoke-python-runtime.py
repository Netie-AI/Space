"""Smoke test for the bundled Python in a package folder (DR-0003, Confirmation).

    <dist>\\python\\python.exe scripts\\smoke-python-runtime.py <dist>

Run it with the bundled interpreter: the fixtures are drawn with the bundled reportlab and Pillow.
Every conversion runs <dist>\\python\\python.exe <dist>\\tools\\convert_engine.py as the app does,
with PATH cut to the Windows folders and PYTHONHOME / PYTHONPATH pointing at an empty folder, so
no other Python on the machine can take part. Prints PASS / FAIL per case; exit 0 only when all pass.
"""
from __future__ import annotations

import json
import os
import struct
import subprocess
import sys
import tempfile
import time
import zipfile
import zlib
from pathlib import Path

DIST = Path(sys.argv[1]).resolve() if len(sys.argv) > 1 else None
TIMEOUT_S = 180


def png(width: int = 8, height: int = 4) -> bytes:
    raw = zlib.compress(b"".join(b"\x00" + b"\x28\xa0\x96" * width for _ in range(height)))

    def chunk(kind: bytes, data: bytes) -> bytes:
        return struct.pack(">I", len(data)) + kind + data + struct.pack(">I", zlib.crc32(kind + data) & 0xFFFFFFFF)

    return (b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", struct.pack(">IIBBBBB", width, height, 8, 2, 0, 0, 0))
            + chunk(b"IDAT", raw) + chunk(b"IEND", b""))


def make_docx(path: Path) -> None:
    ns = ('xmlns:w="http://schemas.openxmlformats.org/wordprocessingml/2006/main" '
          'xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships" '
          'xmlns:wp="http://schemas.openxmlformats.org/drawingml/2006/wordprocessingDrawing" '
          'xmlns:a="http://schemas.openxmlformats.org/drawingml/2006/main" '
          'xmlns:pic="http://schemas.openxmlformats.org/drawingml/2006/picture"')
    pic = ('<w:p><w:r><w:drawing><wp:inline><wp:extent cx="76200" cy="38100"/><wp:docPr id="1" name="p" descr="Sales chart"/>'
           '<a:graphic><a:graphicData uri="http://schemas.openxmlformats.org/drawingml/2006/picture"><pic:pic>'
           '<pic:nvPicPr><pic:cNvPr id="1" name="p"/><pic:cNvPicPr/></pic:nvPicPr>'
           '<pic:blipFill><a:blip r:embed="rImg"/></pic:blipFill><pic:spPr/></pic:pic></a:graphicData></a:graphic>'
           '</wp:inline></w:drawing></w:r></w:p>')

    def cell(t: str) -> str:
        return f"<w:tc><w:p><w:r><w:t>{t}</w:t></w:r></w:p></w:tc>"

    body = ('<w:p><w:pPr><w:pStyle w:val="Heading1"/></w:pPr><w:r><w:t>Quarterly memo</w:t></w:r></w:p>'
            f"<w:tbl><w:tr>{cell('Quarter')}{cell('Revenue')}</w:tr><w:tr>{cell('Q1')}{cell('120')}</w:tr></w:tbl>" + pic)
    rel = "http://schemas.openxmlformats.org/officeDocument/2006/relationships"
    with zipfile.ZipFile(path, "w") as zf:
        zf.writestr("[Content_Types].xml",
                    '<?xml version="1.0"?><Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types">'
                    '<Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/>'
                    '<Default Extension="xml" ContentType="application/xml"/><Default Extension="png" ContentType="image/png"/>'
                    '<Override PartName="/word/document.xml" ContentType="application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml"/>'
                    "</Types>")
        zf.writestr("_rels/.rels",
                    '<?xml version="1.0"?><Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">'
                    f'<Relationship Id="rId1" Type="{rel}/officeDocument" Target="word/document.xml"/></Relationships>')
        zf.writestr("word/_rels/document.xml.rels",
                    '<?xml version="1.0"?><Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">'
                    f'<Relationship Id="rImg" Type="{rel}/image" Target="media/image1.png"/>'
                    f'<Relationship Id="rSt" Type="{rel}/styles" Target="styles.xml"/></Relationships>')
        zf.writestr("word/styles.xml",
                    '<?xml version="1.0"?><w:styles xmlns:w="http://schemas.openxmlformats.org/wordprocessingml/2006/main">'
                    '<w:style w:type="paragraph" w:styleId="Heading1"><w:name w:val="heading 1"/></w:style></w:styles>')
        zf.writestr("word/document.xml", f'<?xml version="1.0"?><w:document {ns}><w:body>{body}</w:body></w:document>')
        zf.writestr("word/media/image1.png", png())


def make_pptx(path: Path) -> None:
    """Two slides whose show order (presentation.xml) is the reverse of their file numbers."""
    p = "http://schemas.openxmlformats.org/presentationml/2006/main"
    r = "http://schemas.openxmlformats.org/officeDocument/2006/relationships"
    a = "http://schemas.openxmlformats.org/drawingml/2006/main"

    def slide(title: str, bullet: str) -> str:
        return (f'<?xml version="1.0"?><p:sld xmlns:p="{p}" xmlns:a="{a}"><p:cSld><p:spTree>'
                f'<p:sp><p:nvSpPr><p:nvPr><p:ph type="title"/></p:nvPr></p:nvSpPr><p:txBody><a:p><a:r><a:t>{title}</a:t></a:r></a:p></p:txBody></p:sp>'
                f'<p:sp><p:nvSpPr><p:nvPr/></p:nvSpPr><p:txBody><a:p><a:r><a:t>{bullet}</a:t></a:r></a:p></p:txBody></p:sp>'
                "</p:spTree></p:cSld></p:sld>")

    with zipfile.ZipFile(path, "w") as zf:
        zf.writestr("ppt/presentation.xml",
                    f'<?xml version="1.0"?><p:presentation xmlns:p="{p}" xmlns:r="{r}"><p:sldIdLst>'
                    '<p:sldId id="256" r:id="rId1"/><p:sldId id="257" r:id="rId2"/></p:sldIdLst></p:presentation>')
        zf.writestr("ppt/_rels/presentation.xml.rels",
                    '<?xml version="1.0"?><Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">'
                    f'<Relationship Id="rId1" Type="{r}/slide" Target="slides/slide2.xml"/>'
                    f'<Relationship Id="rId2" Type="{r}/slide" Target="slides/slide1.xml"/></Relationships>')
        zf.writestr("ppt/slides/slide1.xml", slide("Wrap up", "Thanks"))
        zf.writestr("ppt/slides/slide2.xml", slide("Kick off", "Goals"))


def make_text_pdf(path: Path) -> None:
    from reportlab.lib import colors
    from reportlab.lib.pagesizes import A4
    from reportlab.lib.styles import getSampleStyleSheet
    from reportlab.platypus import Paragraph, SimpleDocTemplate, Spacer, Table, TableStyle

    style = getSampleStyleSheet()["Normal"]
    table = Table([["Quarter", "Revenue"], ["Q1", "120"], ["Q2", "145"]])
    table.setStyle(TableStyle([("GRID", (0, 0), (-1, -1), 0.8, colors.black)]))
    SimpleDocTemplate(str(path), pagesize=A4).build(
        [Paragraph("Opening paragraph about sales.", style), Spacer(1, 12), table, Spacer(1, 12),
         Paragraph("Closing paragraph after the table.", style)])


def make_scan_pdf(path: Path) -> None:
    from PIL import Image, ImageDraw

    page = Image.new("RGB", (620, 877), "white")
    ImageDraw.Draw(page).rectangle((60, 60, 560, 160), outline="black", width=4)
    page.save(path, "PDF", resolution=72.0)


def engine_env(junk: Path) -> dict[str, str]:
    env = {k: v for k, v in os.environ.items() if not k.upper().startswith(("PYTHON", "VIRTUAL_ENV", "CONDA"))}
    windir = os.environ.get("SystemRoot", r"C:\Windows")
    env["PATH"] = os.pathsep.join([str(Path(windir) / "System32"), windir])
    env["PYTHONHOME"] = str(junk)
    env["PYTHONPATH"] = str(junk)
    return env


def main() -> int:
    if DIST is None or not (DIST / "python" / "python.exe").is_file():
        print("usage: smoke-python-runtime.py <package folder with python\\python.exe>")
        return 1
    python = DIST / "python" / "python.exe"
    engine = DIST / "tools" / "convert_engine.py"
    failures = 0
    with tempfile.TemporaryDirectory(prefix="netie-smoke-") as tmp:
        work = Path(tmp)
        junk = work / "junk"
        junk.mkdir()
        env = engine_env(junk)
        docx, text_pdf, scan_pdf, html = (work / "memo with pics.docx", work / "report.pdf",
                                          work / "scan.pdf", work / "plan.html")
        deck = work / "deck.pptx"
        make_docx(docx)
        make_pptx(deck)
        make_text_pdf(text_pdf)
        make_scan_pdf(scan_pdf)
        html.write_text("<html><head><style>p{}</style><script>var x=1</script></head><body><h1>Plan</h1>"
                        "<p>See <a href='https://example.com'>the site</a>.</p><ul><li>one</li><li>two</li></ul>"
                        "</body></html>", encoding="utf-8")

        def run(name: str, args: list[str], check) -> None:
            nonlocal failures
            started = time.perf_counter()
            try:
                proc = subprocess.run([str(python), str(engine), *args], env=env, cwd=str(work),
                                      capture_output=True, text=True, timeout=TIMEOUT_S)
                lines = [ln for ln in proc.stdout.splitlines() if ln.startswith("{")]
                result = json.loads(lines[-1]) if lines else {"success": False, "error": proc.stderr[-400:]}
                problem = None if result.get("success") else f"engine said {result}"
                if problem is None:
                    problem = check(result)
            except Exception as exc:  # noqa: BLE001 - one case must not stop the others
                result, problem = {}, f"{type(exc).__name__}: {exc}"
            took = time.perf_counter() - started
            if problem:
                failures += 1
                print(f"FAIL {name} ({took:.1f} s): {problem}")
            else:
                print(f"PASS {name} ({took:.1f} s, tool {result.get('tool')})")

        def text_of(result: dict) -> str:
            return Path(result["output_path"]).read_text(encoding="utf-8")

        def docx_md(result: dict) -> str | None:
            text = text_of(result)
            for needle in ("# Quarterly memo", "| Quarter | Revenue |",
                           "![Sales chart](memo%20with%20pics.assets/image1.png)"):
                if needle not in text:
                    return f"missing {needle!r}"
            if not (work / "memo with pics.assets" / "image1.png").read_bytes().startswith(b"\x89PNG"):
                return "picture not written"
            return None

        def text_pdf_md(result: dict) -> str | None:
            text = text_of(result)
            want = ["Opening paragraph", "| Quarter | Revenue |", "| --- | --- |", "| Q2 | 145 |", "Closing paragraph"]
            missing = [w for w in want if w not in text]
            if missing:
                return f"missing {missing}"
            if not text.index("Opening") < text.index("| Quarter") < text.index("Closing"):
                return "reading order lost"
            return None

        def has(*needles: str):
            def check(result: dict) -> str | None:
                text = text_of(result)
                missing = [n for n in needles if n not in text]
                return f"missing {missing}" if missing else None
            return check

        def html_md(result: dict) -> str | None:
            text = text_of(result)
            missing = [n for n in ("# Plan", "[the site](https://example.com)", "- one") if n not in text]
            if missing:
                return f"missing {missing}"
            return "script text leaked" if "var x" in text else None

        protected, unlocked = work / "locked.pdf", work / "unlocked.pdf"

        def is_locked(_result: dict) -> str | None:
            import pikepdf
            try:
                pikepdf.open(protected).close()
                return "opened without a password"
            except pikepdf.PasswordError:
                return None

        def is_unlocked(_result: dict) -> str | None:
            import pikepdf
            with pikepdf.open(unlocked) as pdf:
                return "still encrypted" if pdf.is_encrypted else None

        run("docx-to-md", ["to-md", str(docx), str(work / "memo with pics.md")], docx_md)
        run("text-pdf-to-md", ["to-md", str(text_pdf), str(work / "report.md")], text_pdf_md)
        run("text-pdf-to-html", ["export-as", str(text_pdf), str(work / "report.html")],
            has("<html", "<th>Quarter</th>", "<td>145</td>", "Closing paragraph"))
        run("scan-pdf-to-md", ["to-md", str(scan_pdf), str(work / "scan.md")], has("## Page 1", "data:image/png;base64,"))
        run("scan-pdf-to-html", ["export-as", str(scan_pdf), str(work / "scan.html")], has("<html", "<img"))
        run("html-to-md", ["to-md", str(html), str(work / "plan.md")], html_md)

        def deck_md(result: dict) -> str | None:
            text = text_of(result)
            missing = [n for n in ("## Slide 1: Kick off", "- Goals", "## Slide 2: Wrap up", "- Thanks") if n not in text]
            return f"missing {missing}" if missing else None

        run("pptx-to-md", ["to-md", str(deck), str(work / "deck.md")], deck_md)
        run("pdf-protect", ["pdf-protect", str(text_pdf), str(protected), "--password", "smoke-pass-1"], is_locked)
        run("pdf-unlock", ["pdf-unlock", str(protected), str(unlocked), "--password", "smoke-pass-1"], is_unlocked)

    print("SMOKE OK" if failures == 0 else f"SMOKE FAILED: {failures} case(s)")
    return 0 if failures == 0 else 1


if __name__ == "__main__":
    raise SystemExit(main())
