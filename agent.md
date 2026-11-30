# 小畫家專案協作規則

- 使用 C#、.NET 10 與 Avalonia 開發，維持 Windows、macOS、Linux 共用的桌面程式碼。介面使用繁體中文。
- 完成變更後，執行 `dotnet build -c Release`，並驗證本次修改影響的操作。
- 驗證通過後，自動將本次工作的相關檔案提交到 Git，再推送到 `origin` 的對應分支。此專案的預設分支為 `main`。
- 遠端儲存庫為 https://github.com/goldshoot0720/WinPaintMacPaint 。推送前確認遠端分支狀態，保留既有歷史及其他人的工作。
- 提交訊息應說明實際變更。建置輸出、個人設定、憑證與測試產生的暫存圖片留在本機。
