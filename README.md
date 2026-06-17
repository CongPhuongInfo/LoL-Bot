# LoLBot — Bot League of Legends (VN Server)
VB.NET · WinForms · OpenCV + Tesseract · .NET 4.8 · x64

Kiến trúc giống hệt VLTKBotReader nhưng được thiết kế lại hoàn toàn cho LoL.

---

## Tính năng

### 1. Đọc chỉ số (Stat Reading)
| Thanh | Màu detect | HUD vị trí (1920×1080) |
|-------|-----------|------------------------|
| HP    | Xanh lá `G >> R, G >> B` | `(690, 1044, 540, 14)` |
| Mana  | Xanh dương `B >> R, B > G` | `(690, 1060, 540, 10)` |
| EXP   | Gradient sáng | `(0, 1072, 1920, 6)` |

- Nút **Pick** → kéo vùng trực tiếp trên màn hình để hiệu chỉnh
- Auto scale khi cửa sổ LoL không phải 1920×1080

### 2. Phát hiện (OpenCV Detect - 300ms/tick)
- **Minion** — quét màu thanh HP đỏ/xanh phía trên minion (không cần template)
- **Champion** — Template Matching với PNG trong `templates/champions/`
- **Skillshot** — Template Matching với PNG trong `templates/skillshots/`
- Preview vẽ khung đỏ/xanh trực tiếp lên hình chụp
- **AutoAttack** — tự click enemy gần nhất khi detect
- **AutoSkill Q** — tự bấm Q khi enemy trong 300px

### 3. Record / Replay Waypoint
- Hook chuột + bàn phím toàn cục (`SetWindowsHookEx`)
- F12 → dừng record nhanh
- **Phân biệt UseSkill** (Q/W/E/R/D/F) khác KeyPress thường
- Lưu JSON theo map (SummonersRift / ARAM / TFT / Custom)
- Loop vô hạn hoặc N lần, điều chỉnh tốc độ replay (x0.5 → x3.0)

### 4. 3 Chế độ Input
| Mode | Cách hoạt động | Phù hợp |
|------|---------------|---------|
| RealMouse | `SetCursorPos` + `mouse_event` | Mặc định, an toàn nhất |
| PostMessage | `PostMessage` → hwnd game | Background (cửa sổ bị che) |
| SendMessage | `SendMessage` đồng bộ | Debug / test |

---

## Cấu trúc thư mục

```
LoLBot/
├── src/
│   └── LoLBot.vb           ← Source chính
├── libs/                   ← Copy từ VLTKBotReader
│   ├── OpenCvSharp.dll
│   ├── OpenCvSharp.Extensions.dll
│   ├── OpenCvSharp.Blob.dll
│   ├── OpenCvSharpExtern.dll
│   ├── Tesseract.dll
│   ├── x64/               ← Native OpenCV DLL
│   └── tessdata/
│       ├── vie.traineddata
│       └── eng.traineddata
├── templates/
│   ├── champions/          ← PNG: Ashe.png, Zed.png, ...
│   └── skillshots/         ← PNG: lux_q.png, ezreal_q.png, ...
├── profiles/               ← JSON waypoint files (tự tạo khi chạy)
├── LoLBot.vbproj
├── build.bat
└── README.md
```

---

## Hướng dẫn cài đặt

### Bước 1 — Copy libs
```
Sao chép toàn bộ thư mục libs\ từ dự án VLTKBotReader sang đây.
Bổ sung thêm OpenCvSharp.Extensions.dll (nếu thiếu):
  NuGet: Install-Package OpenCvSharp4.Extensions
```

### Bước 2 — Tessdata (tùy chọn, dùng cho OCR số HP)
```
Tải về: https://github.com/tesseract-ocr/tessdata
Cần:  vie.traineddata  +  eng.traineddata
Đặt vào: libs\tessdata\
```

### Bước 3 — Build
```cmd
build.bat
```
Hoặc mở Visual Studio → Open Project → `LoLBot.vbproj` → Build x64 Release.

### Bước 4 — Chuẩn bị Template PNG
```
Chụp màn hình trong game, cắt ra icon/hình ảnh champion hoặc skillshot.
Lưu vào templates/champions/TenChampion.png
              templates/skillshots/ten_skill.png

Kích thước khuyến nghị: 40×40 đến 120×120 px
Độ trong suốt (alpha) được hỗ trợ.
```

---

## Điều chỉnh màu HP/Mana

LoL thay đổi màu theo skin và hiệu ứng. Nếu detect sai:

1. Bấm **ACTIVE** → quan sát ProgressBar
2. Dùng nút **Pick** để chọn lại vùng
3. Hoặc chỉnh thẳng trong code `ReadBarPercent`:

```vb
Case "hp"
    ' Đổi điều kiện màu nếu skin thay đổi
    match = (c.G > 150 AndAlso c.G > c.R * 2 AndAlso c.G > c.B * 1)
```

---

## Phím tắt trong Record

| Phím | Tác dụng |
|------|---------|
| F12 | Dừng record nhanh |
| Q/W/E/R/D/F | Ghi dưới dạng `UseSkill` (có tọa độ chuột) |
| Chuột trái | `MouseLeftClick` |
| Chuột phải | `MouseRightClick` (di chuyển nhân vật LoL) |

---

## Lưu ý quan trọng

- **Riot Vanguard** (anti-cheat) của LoL phát hiện bot ở kernel level.
  Công cụ này dùng `SetWindowsHookEx` và `mouse_event` ở **user-mode**,
  không inject vào process — rủi ro thấp hơn nhưng không phải bằng không.
- Dùng `PostMessage` mode nếu muốn chạy khi cửa sổ LoL bị thu nhỏ/che.
- Template matching chỉ hoạt động tốt khi resolution và skin nhất quán.
- JSON profile khác nhau theo map → đặt tên rõ ràng, VD: `sr_clear_bot.json`.
