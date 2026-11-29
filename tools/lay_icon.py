"""Lấy icon lớn nhất từ tệp EXE (tài nguyên RT_GROUP_ICON đầu tiên) → PNG 96 px nền trong suốt.

Dùng một lần trên máy chạy CI Windows để tạo logo nhận diện ứng dụng từ bộ cài chính thức của nhà phát hành.
Cách dùng: python tools/lay_icon.py <tệp.exe> <ra.png>
"""
import io
import struct
import sys

import pefile
from PIL import Image


def extract(exe_path: str) -> Image.Image:
    pe = pefile.PE(exe_path, fast_load=True)
    pe.parse_data_directories(directories=[pefile.DIRECTORY_ENTRY["IMAGE_DIRECTORY_ENTRY_RESOURCE"]])
    if not hasattr(pe, "DIRECTORY_ENTRY_RESOURCE"):
        raise SystemExit("không có tài nguyên")

    def entries(type_id):
        for t in pe.DIRECTORY_ENTRY_RESOURCE.entries:
            if t.id == type_id:
                return t.directory.entries
        return []

    def data_of(entry):
        lang = entry.directory.entries[0]
        rva, size = lang.data.struct.OffsetToData, lang.data.struct.Size
        return pe.get_memory_mapped_image()[rva:rva + size]

    icons = {e.id: data_of(e) for e in entries(pefile.RESOURCE_TYPE["RT_ICON"]) if e.id is not None}
    groups = entries(pefile.RESOURCE_TYPE["RT_GROUP_ICON"])
    if not groups:
        raise SystemExit("không có nhóm icon")

    best = None
    for group in groups[:3]:
        grp = data_of(group)
        _, _, count = struct.unpack_from("<HHH", grp, 0)
        dir_entries, blobs = [], []
        for i in range(count):
            w, h, colors, res, planes, bits, size, icon_id = struct.unpack_from("<BBBBHHIH", grp, 6 + i * 14)
            blob = icons.get(icon_id)
            if blob is None:
                continue
            dir_entries.append((w, h, colors, res, planes, bits, len(blob)))
            blobs.append(blob)
        if not blobs:
            continue
        # Dựng lại tệp .ico rồi để Pillow đọc (hỗ trợ cả PNG 256 px lẫn DIB).
        header = struct.pack("<HHH", 0, 1, len(blobs))
        offset = 6 + 16 * len(blobs)
        table = b""
        for (w, h, colors, res, planes, bits, size) in dir_entries:
            table += struct.pack("<BBBBHHII", w, h, colors, res, planes, bits, size, offset)
            offset += size
        ico = Image.open(io.BytesIO(header + table + b"".join(blobs)))
        largest = max(ico.info.get("sizes", {ico.size}))
        ico.size = largest
        ico.load()
        img = ico.convert("RGBA")
        if best is None or img.width > best.width:
            best = img
        if best.width >= 128:
            break

    if best is None:
        raise SystemExit("không đọc được icon")
    return best


def main():
    src, out = sys.argv[1], sys.argv[2]
    img = extract(src)
    print(f"{src}: icon gốc {img.width}x{img.height}")
    # Cắt viền trong suốt thừa rồi đặt vào khung vuông 96 px.
    bbox = img.getbbox()
    if bbox:
        img = img.crop(bbox)
    side = max(img.width, img.height)
    canvas = Image.new("RGBA", (side, side), (0, 0, 0, 0))
    canvas.paste(img, ((side - img.width) // 2, (side - img.height) // 2))
    canvas.resize((96, 96), Image.LANCZOS).save(out)


if __name__ == "__main__":
    main()
