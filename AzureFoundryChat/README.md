# Azure Foundry Chat

Ứng dụng desktop (.NET 10 + WPF) đơn giản để chat với model triển khai trên **Azure AI Foundry / Azure OpenAI**.

## Hai tab
- **💬 Chat tự do** – chat với model (các tính năng bên dưới).
- **✏ Sửa prompt gốc** – trình sửa prompt kiểu diff (thiết kế theo artifact “Trình sửa prompt”):
  - Dán prompt vào ô **Bản chỉnh sửa** (bên phải); **Bản gốc** (bên trái, chỉ đọc) hiện ngay và đối chiếu từng dòng / từng từ:
    dòng thêm tô xanh, dòng xóa hoặc đã đổi tô đỏ, vạch đỏ đánh dấu chỗ đã xóa dòng, thống kê `+N −M`.
  - Gõ yêu cầu ở khung **Chat chỉnh sửa** (`Ctrl + Enter` để gửi): model chỉ trả về các thay đổi tối thiểu `find → replace`,
    app áp lên đúng chỗ, báo đã áp dụng bao nhiêu thay đổi và cho xem chi tiết từng thay đổi (kể cả thay đổi bị từ chối vì không tìm thấy / trùng nhiều chỗ).
  - Thanh công cụ: **Hoàn tác lần sửa AI**, **Lấy bản sửa làm gốc**, **Bỏ thay đổi**, **Sao chép bản sửa**, **Xoá hết**.
  - Nội dung tab được lưu tại `%APPDATA%\AzureFoundryChat\prompt-editor.json`. Dùng cùng cấu hình model với tab chat.

## Tính năng chat
- Giao diện chat: bong bóng tin nhắn, trả lời dạng **streaming**, nút **Dừng**, **Xóa chat**.
  `Enter` = gửi, `Shift+Enter` = xuống dòng.
- Tin nhắn của model được **render markdown**: **in đậm**, *nghiêng*, ~~gạch ngang~~, `code` inline, tiêu đề, danh sách,
  trích dẫn, bảng, link (mở bằng trình duyệt) và **block code** có tên ngôn ngữ + nút *Sao chép*.
  Block ```` ```json ```` (hoặc JSON tự nhận diện) được tô màu, JSON một dòng được tự xuống dòng/thụt lề.
- Dưới mỗi tin trả lời có nút **⧉ Sao chép markdown** (chép nội dung gốc dạng markdown) và **📌 Ghim**.
- Panel **📌 Đã ghim** bên phải (kéo thanh giữa để đổi độ rộng, nút *📌 Ghim (n)* ở thanh trên để ẩn/hiện):
  bấm một mục để cuộn tới tin đó (tin nhấp sáng ngắn), nhấp đúp hoặc bấm ✎ để **đổi tên** (Enter = lưu, Esc = hủy), ✕ để bỏ ghim.
  Mục ghim gắn với tin trong cuộc chat hiện tại nên sẽ mất khi *Xóa chat* hoặc đóng app.
- **Đính kèm ảnh / tệp**: bấm 📎, **dán ảnh** bằng `Ctrl+V` (ảnh chụp màn hình, ảnh copy từ trình duyệt, tệp copy trong Explorer)
  hoặc **kéo thả** tệp vào cửa sổ. Tối đa 10 tệp mỗi tin.
  - Ảnh (png, jpg, gif, bmp, webp) được gửi cho model dạng *vision*; ảnh lớn tự thu nhỏ về tối đa 2048 px. Model/deployment cần hỗ trợ ảnh.
  - Tệp văn bản / code (txt, md, json, csv, xml, yaml, log, cs, py, js, sql, ...; tối đa 256 KB) được nhúng vào nội dung tin nhắn.
  - Chưa hỗ trợ pdf, docx, zip...; ảnh đính kèm được gửi lại trong lịch sử ở mỗi lượt hỏi.
- Màn hình **Cài đặt**: `API URL`, `Model`, `API Key` (+ `API Version`) và nút **Test connection**.
- Cấu hình lưu tại `%APPDATA%\AzureFoundryChat\settings.json`; API Key được mã hóa bằng Windows DPAPI.

## Cách nhập API URL
| Bạn nhập | URL thực tế được gọi |
|---|---|
| `https://<res>.openai.azure.com` | `.../openai/deployments/<Model>/chat/completions?api-version=<ver>` |
| `https://<res>.openai.azure.com/openai/v1` | `.../openai/v1/chat/completions` (Model gửi trong body) |
| `https://<res>.services.ai.azure.com` | `.../models/chat/completions?api-version=2024-05-01-preview` (Model gửi trong body) |
| URL đầy đủ có `/chat/completions` | dùng nguyên URL |

Xác thực bằng header `api-key`. Với Azure OpenAI, **Model** chính là *tên deployment*.

## Chạy
Yêu cầu Windows + [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0).

```bash
cd AzureFoundryChat
dotnet run
```
Lần đầu chạy app tự mở màn hình Cài đặt; nhập thông tin, bấm **Test connection**, rồi **Lưu**.

## Cấu trúc
- `Services/AzureFoundryClient.cs` – gọi API (streaming SSE, test kết nối, dựng URL)
- `Services/SettingsStore.cs` – đọc/ghi cấu hình
- `Services/AttachmentLoader.cs`, `Models/Attachment.cs` – đọc ảnh / tệp đính kèm
- `Services/MarkdownRenderer.cs`, `Services/JsonHighlighter.cs`, `Controls/MarkdownViewer.cs` – render markdown / JSON
- `Views/PromptEditorView.*` – tab Sửa prompt; `Services/TextDiff.cs`, `Services/PromptPatch.cs`, `Services/PromptEditorStore.cs` – diff, áp patch, lưu trạng thái
- `MainWindow.*` – cửa sổ chính (2 tab) và tab chat; `SettingsWindow.*` – giao diện cài đặt
