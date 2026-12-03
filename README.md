# WinPaintMacPaint

使用 Avalonia 與 .NET 10 製作的繁體中文小畫家，支援 Windows、macOS 與 Linux。

[下載桌面版](https://github.com/goldshoot0720/WinPaintMacPaint/releases/latest)

## 啟動

- **Windows x64**：解壓縮 Windows ZIP，開啟資料夾中的 `MiniPaint.exe`。
- **macOS**：依處理器選擇 Apple Silicon（arm64）或 Intel（x64）ZIP，將 `MiniPaint.app` 拖入「應用程式」。
- **Linux x64**：Debian／Ubuntu 可安裝提供的 `.deb`；使用可攜版時，解開 `.tar.gz` 後執行 `./MiniPaint`。桌面環境需提供 X11 或 XWayland，繁體中文顯示建議安裝 Noto CJK 字型。

## 畫布與檔案

預設畫布為 1152 × 648 像素。左側滑桿可調整筆畫粗細與不透明度。左鍵拖曳使用主要色彩，右鍵拖曳使用次要色彩，右鍵單擊可開啟畫布選單。拖曳畫布邊緣的控制點可延展或裁短畫布，工具列的「調整影像大小」可縮放整張圖。

畫好直線或曲線後可拖曳端點或曲線控制點。其他形狀可用邊框控制點縮放、旋轉，也能按右鍵調整外框與填滿。點一下空白畫布即可結束形狀編輯。

選擇文字工具後，在畫布上點一下或拖出文字框即可輸入。上方工具列可設定字型、字級、粗體、斜體、底線、刪除線、對齊及背景填滿。拖曳文字框邊緣可移動，拖曳控制點可縮放或旋轉。點框外套用文字，按 Esc 取消。

使用「編輯 → 貼上」或 Ctrl+V（Mac 使用 ⌘V）即可將剪貼簿圖片放入新圖層。拖曳選取範圍可移動圖片。使用「檔案 → 另存專案」以 `.wpaint` 保留圖層，或用「另存新檔」輸出 PNG、JPEG、GIF、TIFF 及四種色深的 BMP。

右下角可選擇 5% 至 1000% 的顯示比例。拖曳畫布邊框或角落的小方塊時，底部會即時顯示新的像素尺寸。左側上方滑桿調整筆寬（1–256 px），下方滑桿調整不透明度。

## 從原始碼執行

安裝 .NET 10 SDK 後，在專案根目錄執行：

```sh
dotnet run --project MiniPaint.csproj
```

繪圖、檔案、剪貼簿和視窗操作測試可透過以下指令執行：

```sh
dotnet run --project Tests/MiniPaint.Smoke.csproj -c Release
```

更新 `MiniPaint.csproj` 的 `<Version>` 並推送至 `main` 後，GitHub Actions 會在各平台執行測試、封裝桌面程式，再建立對應的版本標籤及包含 SHA-256 校驗檔的 Release。也可以直接推送形如 `v1.0.2` 的版本標籤來發佈。
