"""Compile the shared vector icons with rsvg-convert. macOS also needs iconutil."""
import argparse
from pathlib import Path
import struct
import subprocess
import sys

root = Path(__file__).resolve().parent
source = root / "SourceArt"
out = root / "Art"


def render(name, size, inset=0):
    side = str(size - inset * 2)
    return subprocess.check_output([
        "rsvg-convert", "--width", side, "--height", side,
        "--page-width", str(size), "--page-height", str(size),
        "--left", str(inset), "--top", str(inset), str(source / (name + ".svg")),
    ])


def write_ico(filename, name, sizes):
    # Each entry embeds a separately rasterized RGBA PNG, including the small tray sizes.
    directory = bytearray(struct.pack("<HHH", 0, 1, len(sizes)))
    data = bytearray()
    for size in sizes:
        png = render(name, size)
        offset = 6 + 16 * len(sizes) + len(data)
        directory.extend(struct.pack("<BBBBHHII", size % 256, size % 256, 0, 0, 1, 32, len(png), offset))
        data.extend(png)
    (out / filename).write_bytes(directory + data)


def mac_icon():
    iconset = root.parent / "build" / "mac-artwork" / "CampusRelink.iconset"
    iconset.mkdir(parents=True, exist_ok=True)
    for points in (16, 32, 128, 256, 512):
        for scale in (1, 2):
            size = points * scale
            suffix = "" if scale == 1 else "@2x"
            file = iconset / f"icon_{points}x{points}{suffix}.png"
            file.write_bytes(render("mark", size, round(size * 0.10)))
    subprocess.run(["iconutil", "-c", "icns", "-o", str(out / "CampusRelink.icns"), str(iconset)], check=True)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--mac-icon-only", action="store_true")
    args = parser.parse_args()
    out.mkdir(exist_ok=True)
    if args.mac_icon_only or sys.platform == "darwin":
        mac_icon()
    if args.mac_icon_only:
        return
    (out / "mark.png").write_bytes(render("mark", 128))
    write_ico("LightLink.ico", "mark", (16, 20, 24, 32, 40, 48, 64, 128, 256))
    for name in ("offline", "weak", "good"):
        (out / (name + ".png")).write_bytes(render(name, 192))
        (out / ("tray-" + name + ".png")).write_bytes(render("tray-" + name, 54))
        write_ico(name + ".ico", "tray-" + name, (16, 20, 24, 32, 40, 48, 64))


if __name__ == "__main__":
    main()
