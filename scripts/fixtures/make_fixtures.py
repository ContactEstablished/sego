# /// script
# requires-python = ">=3.11"
# dependencies = ["pillow>=11", "pillow-heif>=1.0", "piexif>=1.1.3"]
# ///
"""
Regenerates the synthetic image fixtures used by the ingest spike tests.

Dev-only and optional (the generated files are committed). Run with:
    uv run scripts/fixtures/make_fixtures.py

All images are drawn here (gradients and shapes), so they contain no personal content and are
released under CC0. GPS points are public landmarks.
"""
from pathlib import Path

import piexif
from PIL import Image, ImageDraw
import pillow_heif

OUT = Path(__file__).resolve().parents[2] / "apps/api/tests/Journey.Ingest.Tests/Fixtures"


def canvas(w: int, h: int, a: tuple, b: tuple) -> Image.Image:
    img = Image.new("RGB", (w, h))
    px = img.load()
    for y in range(h):
        t = y / (h - 1)
        row = tuple(int(a[i] + (b[i] - a[i]) * t) for i in range(3))
        for x in range(w):
            px[x, y] = row
    d = ImageDraw.Draw(img)
    # An arrow pointing "up" in the stored pixels makes orientation bugs obvious.
    d.polygon([(w // 2, h // 6), (w // 2 - w // 8, h // 2), (w // 2 + w // 8, h // 2)], fill=(250, 244, 234))
    d.rectangle([w // 2 - w // 30, h // 2, w // 2 + w // 30, h * 5 // 6], fill=(250, 244, 234))
    d.ellipse([w // 12, h // 12, w // 12 + w // 8, h // 12 + w // 8], fill=(227, 179, 65))
    return img


def rational(value: float, denominator: int = 10000) -> tuple:
    return (int(round(value * denominator)), denominator)


def gps_ifd(lat: float, lon: float) -> dict:
    def dms(v: float):
        v = abs(v)
        d = int(v)
        m = int((v - d) * 60)
        s = (v - d - m / 60) * 3600
        return ((d, 1), (m, 1), rational(s, 100))

    return {
        piexif.GPSIFD.GPSVersionID: (2, 3, 0, 0),
        piexif.GPSIFD.GPSLatitudeRef: b"N" if lat >= 0 else b"S",
        piexif.GPSIFD.GPSLatitude: dms(lat),
        piexif.GPSIFD.GPSLongitudeRef: b"E" if lon >= 0 else b"W",
        piexif.GPSIFD.GPSLongitude: dms(lon),
    }


def exif_bytes(taken: str, offset: str, lat: float, lon: float, orientation: int = 1) -> bytes:
    return piexif.dump({
        "0th": {
            piexif.ImageIFD.Make: b"Journey Studio",
            piexif.ImageIFD.Model: b"Fixture Generator",
            piexif.ImageIFD.Orientation: orientation,
        },
        "Exif": {
            piexif.ExifIFD.DateTimeOriginal: taken.encode(),
            piexif.ExifIFD.OffsetTimeOriginal: offset.encode(),
        },
        "GPS": gps_ifd(lat, lon),
    })


def main() -> None:
    OUT.mkdir(parents=True, exist_ok=True)
    pillow_heif.register_heif_opener()

    # HEIC like an iPhone photo: capture time with offset + GPS (Eiffel Tower).
    heic = canvas(1200, 900, (164, 71, 47), (15, 22, 38))
    heic.save(OUT / "sample-gps.heic", format="HEIF", quality=80,
              exif=exif_bytes("2026:03:14 15:09:26", "+01:00", 48.858370, 2.294481))

    # JPEG rotated via EXIF Orientation=6 (stored landscape, displays portrait) + GPS (Sydney Opera House).
    jpg = canvas(1600, 1200, (31, 92, 91), (244, 162, 122))
    jpg.save(OUT / "sample-gps.jpg", format="JPEG", quality=85,
             exif=exif_bytes("2025:11:02 09:41:00", "+11:00", -33.856784, 151.215297, orientation=6))

    # JPEG with no metadata at all.
    canvas(640, 480, (230, 218, 202), (95, 81, 72)).save(OUT / "sample-nometa.jpg", format="JPEG", quality=80)

    for f in sorted(OUT.iterdir()):
        print(f"{f.name}: {f.stat().st_size} bytes")


if __name__ == "__main__":
    main()
