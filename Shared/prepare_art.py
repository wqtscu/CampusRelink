"""Package the approved Image 2.6 output into small app assets. Requires Pillow."""
import argparse
from pathlib import Path
import subprocess
import sys

from PIL import Image

root = Path(__file__).resolve().parent
raw = root / "SourceArt"
out = root / "Art"


def save_palette(image, name):
    image.quantize(colors=128, method=Image.Quantize.FASTOCTREE).save(out / name, optimize=True)


def save_mac_icon(mark):
    iconset = root.parent / "build" / "mac-artwork" / "GinkgoLink.iconset"
    iconset.mkdir(parents=True, exist_ok=True)
    for points in (16, 32, 128, 256, 512):
        for scale in (1, 2):
            pixels = points * scale
            suffix = "" if scale == 1 else "@2x"
            image = mark.resize((pixels, pixels), Image.Resampling.LANCZOS)
            if pixels > 64:
                # Reduce the number of colors while keeping the PNG stored as RGBA.
                image = image.quantize(colors=128, method=Image.Quantize.FASTOCTREE).convert("RGBA")
            image.save(iconset / f"icon_{points}x{points}{suffix}.png", optimize=True)
    subprocess.run(["/usr/bin/iconutil", "-c", "icns", "-o", str(out / "GinkgoLink.icns"), str(iconset)], check=True)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--mac-icon-only", action="store_true")
    args = parser.parse_args()
    out.mkdir(exist_ok=True)
    mark = Image.open(raw / "mark.png").convert("RGBA")
    if args.mac_icon_only or sys.platform == "darwin":
        save_mac_icon(mark)
    if args.mac_icon_only:
        return

    save_palette(mark.resize((48, 48), Image.Resampling.LANCZOS), "mark.png")
    mark.save(out / "LightLink.ico", sizes=[(16, 16), (24, 24), (32, 32), (48, 48), (64, 64), (128, 128), (256, 256)])

    states = Image.open(raw / "states.png").convert("RGBA")
    for name, x0, x1 in [("offline", 0, 330), ("weak", 330, 650), ("good", 650, 1024)]:
        tile = states.crop((x0, 335, x1, 670))
        tile = tile.crop(tile.getchannel("A").getbbox())
        tile.thumbnail((144, 144), Image.Resampling.LANCZOS)
        result = Image.new("RGBA", (160, 160))
        result.alpha_composite(tile, ((160 - tile.width) // 2, 152 - tile.height))
        save_palette(result, f"{name}.png")
        result.save(out / f"{name}.ico", sizes=[(16, 16), (24, 24), (32, 32)])


if __name__ == "__main__":
    main()
