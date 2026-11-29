# Thông báo bên thứ ba

Làm 1 Chạm đóng gói các thành phần sau.

## Lucide Icons

- Nguồn: https://lucide.dev — npm `lucide-static@0.460.0`
- Dùng: 53 icon, chuyển thành dữ liệu đường vẽ vector tại `src/LamMotCham.App/Converters/IconGlyphs.cs` (sinh bằng `tools/gen_icons.py`).
- Giấy phép: ISC (một phần MIT từ Feather)

```
ISC License

Copyright (c) for portions of Lucide are held by Cole Bemis 2013-2022 as part of Feather (MIT). All other copyright (c) for Lucide are held by Lucide Contributors 2022.

Permission to use, copy, modify, and/or distribute this software for any
purpose with or without fee is hereby granted, provided that the above
copyright notice and this permission notice appear in all copies.

THE SOFTWARE IS PROVIDED "AS IS" AND THE AUTHOR DISCLAIMS ALL WARRANTIES
WITH REGARD TO THIS SOFTWARE INCLUDING ALL IMPLIED WARRANTIES OF
MERCHANTABILITY AND FITNESS. IN NO EVENT SHALL THE AUTHOR BE LIABLE FOR
ANY SPECIAL, DIRECT, INDIRECT, OR CONSEQUENTIAL DAMAGES OR ANY DAMAGES
WHATSOEVER RESULTING FROM LOSS OF USE, DATA OR PROFITS, WHETHER IN AN
ACTION OF CONTRACT, NEGLIGENCE OR OTHER TORTIOUS ACTION, ARISING OUT OF
OR IN CONNECTION WITH THE USE OR PERFORMANCE OF THIS SOFTWARE.
```

## Phông chữ Inter

- Nguồn: https://github.com/rsms/inter (bản 4.1)
- Dùng: 5 độ đậm (Regular, Medium, SemiBold, Bold, ExtraBold), cắt bớt chỉ giữ ký tự Latin + tiếng Việt, tại `src/LamMotCham.App/Assets/Fonts/`.
- Giấy phép: SIL Open Font License 1.1 (không có Reserved Font Name)

```
Copyright (c) 2016 The Inter Project Authors (https://github.com/rsms/inter)

This Font Software is licensed under the SIL Open Font License, Version 1.1.
This license is copied below, and is also available with a FAQ at:
http://scripts.sil.org/OFL

-----------------------------------------------------------
SIL OPEN FONT LICENSE Version 1.1 - 26 February 2007
-----------------------------------------------------------

PREAMBLE
The goals of the Open Font License (OFL) are to stimulate worldwide
development of collaborative font projects, to support the font creation
efforts of academic and linguistic communities, and to provide a free and
open framework in which fonts may be shared and improved in partnership
with others.

The OFL allows the licensed fonts to be used, studied, modified and
redistributed freely as long as they are not sold by themselves. The
fonts, including any derivative works, can be bundled, embedded,
redistributed and/or sold with any software provided that any reserved
names are not used by derivative works. The fonts and derivatives,
however, cannot be released under any other type of license. The
requirement for fonts to remain under this license does not apply
to any document created using the fonts or their derivatives.

DEFINITIONS
"Font Software" refers to the set of files released by the Copyright
Holder(s) under this license and clearly marked as such. This may
include source files, build scripts and documentation.

"Reserved Font Name" refers to any names specified as such after the
copyright statement(s).

"Original Version" refers to the collection of Font Software components as
distributed by the Copyright Holder(s).

"Modified Version" refers to any derivative made by adding to, deleting,
or substituting -- in part or in whole -- any of the components of the
Original Version, by changing formats or by porting the Font Software to a
new environment.

"Author" refers to any designer, engineer, programmer, technical
writer or other person who contributed to the Font Software.

PERMISSION AND CONDITIONS
Permission is hereby granted, free of charge, to any person obtaining
a copy of the Font Software, to use, study, copy, merge, embed, modify,
redistribute, and sell modified and unmodified copies of the Font
Software, subject to the following conditions:

1) Neither the Font Software nor any of its individual components,
in Original or Modified Versions, may be sold by itself.

2) Original or Modified Versions of the Font Software may be bundled,
redistributed and/or sold with any software, provided that each copy
contains the above copyright notice and this license. These can be
included either as stand-alone text files, human-readable headers or
in the appropriate machine-readable metadata fields within text or
binary files as long as those fields can be easily viewed by the user.

3) No Modified Version of the Font Software may use the Reserved Font
Name(s) unless explicit written permission is granted by the corresponding
Copyright Holder. This restriction only applies to the primary font name as
presented to the users.

4) The name(s) of the Copyright Holder(s) or the Author(s) of the Font
Software shall not be used to promote, endorse or advertise any
Modified Version, except to acknowledge the contribution(s) of the
Copyright Holder(s) and the Author(s) or with their explicit written
permission.

5) The Font Software, modified or unmodified, in part or in whole,
must be distributed entirely under this license, and must not be
distributed under any other license. The requirement for fonts to
remain under this license does not apply to any document created
using the Font Software.

TERMINATION
This license becomes null and void if any of the above conditions are
not met.

DISCLAIMER
THE FONT SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND,
EXPRESS OR IMPLIED, INCLUDING BUT NOT LIMITED TO ANY WARRANTIES OF
MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT
OF COPYRIGHT, PATENT, TRADEMARK, OR OTHER RIGHT. IN NO EVENT SHALL THE
COPYRIGHT HOLDER BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER LIABILITY,
INCLUDING ANY GENERAL, SPECIAL, INDIRECT, INCIDENTAL, OR CONSEQUENTIAL
DAMAGES, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING
FROM, OUT OF THE USE OR INABILITY TO USE THE FONT SOFTWARE OR FROM
OTHER DEALINGS IN THE FONT SOFTWARE.
```

## .NET Runtime và WPF

Bản EXE self-contained đóng gói .NET Runtime và Windows Desktop Runtime của Microsoft (giấy phép MIT). Xem https://github.com/dotnet/runtime/blob/main/LICENSE.TXT và https://github.com/dotnet/wpf/blob/main/LICENSE.TXT.

## Phần mềm được cài qua WinGet

Làm 1 Chạm không đóng gói và không phân phối lại các ứng dụng trong danh mục (Chrome, Brave, UniKey, 7-Zip, Adobe Acrobat Reader, SumatraPDF, VLC, Microsoft 365, Zalo, Zoom). WinGet tải chúng từ nguồn của nhà phát hành; mỗi ứng dụng có điều khoản riêng mà người dùng chấp nhận khi xác nhận cài đặt. ## Logo ứng dụng (`src/LamMotCham.App/Assets/Logos`)

Logo được đóng gói chỉ để nhận diện ứng dụng trong danh mục. Mọi logo là nhãn hiệu của chủ sở hữu tương ứng; Làm 1 Chạm không liên kết với và không được các chủ sở hữu này bảo trợ. Ảnh PNG 96 px được tạo lại từ các nguồn sau:

| File | Nguồn | Giấy phép của nguồn |
|---|---|---|
| `brave.png` | `brave/brave-core` — app/theme/brave/product_logo_256.png | MPL-2.0 (mã nguồn); logo là nhãn hiệu của Brave Software |
| `7zip.png` | `ip7z/7zip` — CPP/7zip/UI/FileManager/FM.ico (ảnh 48 px phóng to) | LGPL; icon của 7-Zip |
| `chrome.png`, `zoom.png` | Iconify, bộ `logos` (`chrome`, `zoom-icon`) — npm `@iconify-json/logos` | CC0-1.0 |
| `acrobat.png`, `vlc.png`, `m365.png`, `zalo.png` | Iconify, bộ `simple-icons` (`adobeacrobatreader`, `vlcmediaplayer`, `microsoftoffice`, `zalo`) — npm `@iconify-json/simple-icons`, tô màu thương hiệu | CC0-1.0 |
| `youtube.png`, `facebook.png`, `whatsapp.png` | Iconify, bộ `logos` (`youtube-icon`, `facebook`, `whatsapp-icon`) — npm `@iconify-json/logos` 1.2.21 | CC0-1.0 |
| `viber.png` | Iconify, bộ `simple-icons` (`viber`) — npm `@iconify-json/simple-icons` 1.2.104, tô màu thương hiệu #7360F2 | CC0-1.0 |
| `foxit.png`, `sumatra.png`, `klite.png`, `unikey.png`, `winrar.png`, `eset.png`, `kaspersky.png` | Icon trong bộ cài chính thức của nhà phát hành (Foxit Software, Krzysztof Kowalczyk, codecguide.com, Phạm Kim Long, win.rar GmbH, ESET, AO Kaspersky Lab); chữ ký số đã kiểm tra, trừ K-Lite (bộ cài không ký, tải từ codecguide.com) | Nhãn hiệu của nhà phát hành; chỉ dùng để nhận diện |
| `ultraviewer.png`, `wps.png` | Icon chương trình sau khi cài thử trên máy CI (UltraViewer_Desktop.exe của DucFabulous; ksolaunch.exe của Kingsoft) | Nhãn hiệu của nhà phát hành; chỉ dùng để nhận diện |

Icon từ bộ cài được lấy bằng `tools/lay_icon.py` qua workflow `lay-icon` (tải từ trang chính thức, kiểm tra chữ ký, thu về 96 px).
