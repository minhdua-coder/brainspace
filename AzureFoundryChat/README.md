# Azure Foundry Chat

Ứng dụng desktop (.NET 10 + WPF) đơn giản để chat với model triển khai trên **Azure AI Foundry / Azure OpenAI**.

## Tính năng
- Giao diện chat: bong bóng tin nhắn, trả lời dạng **streaming**, nút **Dừng**, **Xóa hội thoại**.
  `Enter` = gửi, `Shift+Enter` = xuống dòng.
- Tin nhắn của model được **render markdown**: **in đậm**, *nghiêng*, ~~gạch ngang~~, `code` inline, tiêu đề, danh sách,
  trích dẫn, bảng, link (mở bằng trình duyệt) và **block code** có tên ngôn ngữ + nút *Sao chép*.
  Block ```` ```json ```` (hoặc JSON tự nhận diện) được tô màu, JSON một dòng được tự xuống dòng/thụt lề.
- Màn hình **Cài đặt**: `API URL`, `Model`, `API Key` (+ `API Version`) và nút **Test connection**.
- **Lịch sử hội thoại** được lưu tự động và giữ lại sau khi tắt app: danh sách bên trái, nút **＋ Cuộc trò chuyện mới**,
  chuột phải để xóa. Mỗi hội thoại là một file JSON tại `%APPDATA%\AzureFoundryChat\conversations\<id>.json`
  (ghi sau khi gửi câu hỏi và khi model trả lời xong). Tiêu đề lấy từ câu hỏi đầu tiên.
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
- `Services/ConversationStore.cs`, `Models/Conversation.cs` – lưu/đọc lịch sử hội thoại
- `Services/MarkdownRenderer.cs`, `Services/JsonHighlighter.cs`, `Controls/MarkdownViewer.cs` – render markdown / JSON
- `MainWindow.*` – giao diện chat; `SettingsWindow.*` – giao diện cài đặt
