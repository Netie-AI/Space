"""Contract for epic #359: the installer's "Open with" registration.

The real registry check is scripts/check-installer.ps1 on Windows. This pins what Linux can see:
the .iss writes HKCU only, its command is the form App.TryExtractPreviewPath reads, it offers the
same types as register-open-with.ps1, and that list covers every type the parser previews.
"""
from __future__ import annotations

import re
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
ISS = (ROOT / "installer/NetieSpace.iss").read_text(encoding="ascii")
SCRIPT = (ROOT / "scripts/register-open-with.ps1").read_text(encoding="ascii")
KEY = r"Software\Classes\Applications\{#MyAppExe}"


def registry_lines() -> list[str]:
    section = ISS.split("\n[Registry]\n", 1)
    assert len(section) == 2, "installer has no [Registry] section"
    body = section[1].split("\n[", 1)[0]
    return [line for line in body.splitlines() if line.strip() and not line.startswith(";")]


def installer_types() -> list[str]:
    return re.findall(r'\\SupportedTypes"; ValueType: string; ValueName: "(\.[a-z0-9]+)"', ISS)


def script_types() -> list[str]:
    block = re.search(r"\$exts = @\((.*?)\n\)", SCRIPT, re.S).group(1)
    return re.findall(r"'(\.[a-z0-9]+)'", block)


def test_installer_registers_under_the_app_key_in_hkcu_only():
    lines = registry_lines()
    for line in lines:
        assert line.startswith(f'Root: HKCU; Subkey: "{KEY}'), line
        assert "UserChoice" not in line
    assert f'Subkey: "{KEY}"; ' in lines[0] and "uninsdeletekey" in lines[0]


def test_command_is_the_form_the_app_reads():
    want = 'ValueData: """{app}\\{#MyAppExe}"" --preview ""%1"""'
    assert any(f"{KEY}\\shell\\open\\command" in line and want in line for line in registry_lines())
    assert '--preview `"%1`"' in SCRIPT
    app = (ROOT / "src/NetieSpace/App.xaml.cs").read_text(encoding="utf-8")
    assert '"--preview"' in app


def test_installer_and_script_offer_the_same_types():
    types = installer_types()
    assert types and len(types) == len(set(types))
    assert sorted(types) == sorted(script_types())


def test_every_previewed_type_is_offered():
    parser = (ROOT / "src/NetieSpace/Services/ContentParserService.cs").read_text(encoding="utf-8")
    previewed = {".svg", ".md", ".markdown", ".html", ".htm", ".skill", ".zip"}
    for name in ("TextExtensions", "ImageExtensions", "VideoExtensions", "OfficeExtensions"):
        block = re.search(rf"HashSet<string> {name}\s*=(.*?);", parser, re.S).group(1)
        previewed.update(re.findall(r'"(\.[a-z0-9]+)"', block))
    kind = (ROOT / "src/NetieSpace/Services/ContentParserService.Kind.cs").read_text(encoding="utf-8")
    audio = re.search(r"return ext switch\s*\{(.*?)=> PreviewKind\.Audio", kind, re.S).group(1)
    previewed.update(re.findall(r'"(\.[a-z0-9]+)"', audio))
    missing = previewed - set(installer_types())
    assert not missing, f"previewed but not offered in Open with: {sorted(missing)}"


if __name__ == "__main__":
    for name, fn in list(globals().items()):
        if name.startswith("test_"):
            fn()
            print(f"OK {name}")
