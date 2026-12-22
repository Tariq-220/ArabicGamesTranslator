#!/usr/bin/env python3
"""Verify the approved Dex Translator artwork, platform variants and stable update identities.

Requires Pillow. Run from any directory: python scripts/test-branding-icons.py
The canonical image is pinned to the explicitly approved original bytes; no redraw/crop.
"""
import hashlib
import json
import xml.etree.ElementTree as ET
from pathlib import Path
import sys

ROOT = Path(__file__).resolve().parents[1]
APPROVED_SHA = "298593e1aa03a76fd711bcbf03268da0f4ee3d2ad8016cfdbd37113d3184423d"
DEFAULT_LAYOUT_SHA = "7e41114ddd4877a0a2a5353980819094542939cb32d013421f4f34843f4c0383"
CANONICAL = ROOT / "release/branding/dex-original.png"

def digest(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()

metadata = json.loads((ROOT/"release/branding.json").read_text(encoding="utf8"))
assert metadata["icon"] == "branding/dex-original.png"
assert metadata["preserveApplicationIds"] is True
assert digest(CANONICAL) == metadata["iconSha256"] == APPROVED_SHA
assert digest(ROOT/"guide/dex-icon.png") == APPROVED_SHA
assert digest(ROOT/"release"/metadata["publicDefaults"]) == metadata["publicDefaultsSha256"] == DEFAULT_LAYOUT_SHA
assert metadata["displayName"] == "Dex Translator"
# CI can verify exact reviewed output bytes without requiring Pillow/network.
# Pixel-level comparison remains the default locally.
variants = {
    "windows/src/GameTranslator.App/Assets/logo.png": "591494cd921c48854719565f60e70a1523f9fa2cc4f2d71ec2315fc8fbcec2f3",
    "windows/src/GameTranslator.App/Assets/GameTranslator.ico": "52c6128a7fa9cdc67100d083ff8f181f8d74a6302e3de240c9b388fb9d37b93c",
    "tv/webos/icon.png": "7d24fb275afb94c499b42b9e45c5d30f29521bf1c8840e1b1494ef347fba3b27",
    "tv/webos/largeIcon.png": "77cfa1c1ff2381c7c67fe7a52c9809db089ba580728be5bc0b30e4c0b379046c",
}
for path,expected in variants.items():
    assert digest(ROOT/path)==expected, path
if "--hash-only" not in sys.argv:
    from PIL import Image
    source = Image.open(CANONICAL).convert("RGBA")
    assert source.size == (1024,1024) and source.getpixel((0,0))[3] == 0
    for path,size in {
        "windows/src/GameTranslator.App/Assets/logo.png":512,
        "tv/webos/icon.png":80,
        "tv/webos/largeIcon.png":130,
    }.items():
        actual = Image.open(ROOT/path).convert("RGBA")
        assert actual.size == (size,size), path
        assert actual.tobytes() == source.resize(actual.size,Image.Resampling.LANCZOS).tobytes(), path
        print(f"PASS: {path} faithful {size}x{size} RGBA artwork")
    sizes = {(n,n) for n in (16,24,32,48,64,128,256)}
    with Image.open(ROOT/"windows/src/GameTranslator.App/Assets/GameTranslator.ico") as ico:
        assert ico.ico.sizes() == sizes
        for size in sizes:
            assert ico.ico.getimage(size).convert("RGBA").tobytes() == source.resize(size,Image.Resampling.LANCZOS).tobytes(), size
    print("PASS: Windows ICO contains all seven exact square artwork variants, including 16px through 256px")

# Ensure the actual app/installer/package entry points still reference the approved assets.
project = (ROOT/"windows/src/GameTranslator.App/GameTranslator.App.csproj").read_text()
setup = (ROOT/"installer/Dex-Setup.iss").read_text()
assert r"<ApplicationIcon>Assets\GameTranslator.ico</ApplicationIcon>" in project
assert r'<Resource Include="Assets\logo.png"' in project
assert r'<Resource Include="Assets\GameTranslator.ico"' in project
assert "<AssemblyName>GameTranslator</AssemblyName>" in project
assert r"SetupIconFile=..\windows\src\GameTranslator.App\Assets\GameTranslator.ico" in setup
assert "AppId=DexArabicGamesInstaller" in setup and r"DefaultDirName={localappdata}\ArabicGamesLauncher" in setup
appinfo=json.loads((ROOT/"tv/webos/appinfo.json").read_text())
assert appinfo["id"]=="com.gametranslator.tv" and appinfo["icon"]=="icon.png" and appinfo["largeIcon"]=="largeIcon.png"
ns={"w":"http://www.w3.org/ns/widgets","t":"http://tizen.org/ns/widgets"}
tizen=ET.parse(ROOT/"tv/tizen/config.xml").getroot()
assert tizen.find("w:icon",ns).attrib["src"] == "icon.png"
assert tizen.find("t:application",ns).attrib["id"] == "ArGamesTV1.ArabicGames"
assert tizen.find("t:application",ns).attrib["package"] == "ArGamesTV1"
assert "shared=root/'tv/webos'" in (ROOT/"scripts/package-samsung.py").read_text()
assert "root/'guide/dex-icon.png'" in (ROOT/"scripts/package-guide.py").read_text()
print("PASS: approved icon references, package/install identities, and unchanged public defaults")
