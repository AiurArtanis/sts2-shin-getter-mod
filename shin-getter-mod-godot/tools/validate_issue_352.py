"""Check the native large relic icon and the small atlas reference agree."""
from hashlib import md5
from pathlib import Path

from PIL import Image

ROOT = Path(__file__).resolve().parents[1]
NAME = "s_g_r_mycelial_silencer"
SOURCE = f"res://images/relics/{NAME}.png"


def main():
    icon = ROOT / SOURCE.removeprefix("res://")
    assert icon.is_file(), f"Missing RelicModel.BigIconPath: {SOURCE}"
    atlas = ROOT / "images/atlases"
    descriptor = (atlas / f"relic_atlas.sprites/{NAME}.tres").read_text("utf-8")
    assert "sgr_atlas_shin_getter.png" in descriptor
    assert "region = Rect2(384, 256, 128, 128)" in descriptor
    with Image.open(icon) as big, Image.open(atlas / "sgr_atlas_shin_getter.png") as sheet:
        tile = sheet.crop((384, 256, 512, 384)).convert("RGBA")
        assert big.size == tile.size and tile.getchannel("A").getextrema() == (0, 255)
        # Atlas packing clears RGB under fully transparent pixels.
        rgba = big.convert("RGBA")
        pixels = ((rgba.getpixel((x, y)), tile.getpixel((x, y)))
                  for y in range(tile.height) for x in range(tile.width))
        assert all(a == b or a[3] == b[3] == 0 for a, b in pixels), "Wrong relic artwork"

    meta = icon.with_suffix(".png.import").read_text("utf-8")
    dest = f"res://.godot/imported/{NAME}.png-{md5(SOURCE.encode()).hexdigest()}.ctex"
    assert f'source_file="{SOURCE}"' in meta and 'importer="texture"' in meta
    assert f'path="{dest}"' in meta and f'dest_files=["{dest}"]' in meta
    assert SOURCE in (ROOT / "tools/validate-mod-resources.gd").read_text("utf-8")
    print("issue#352: large icon, atlas pixels and import paths PASS")


if __name__ == "__main__":
    main()
