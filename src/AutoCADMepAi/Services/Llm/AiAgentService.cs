using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using AutoCADMepAi.Models;
using AutoCADMepAi.Services.Cad;

namespace AutoCADMepAi.Services.Llm
{
    public class AgentReplyResult
    {
        public string Text { get; set; }
        public ToolActionArtifact Artifact { get; set; }
    }

    public class AiAgentService
    {
        private const string SystemPrompt = @"Bạn là Trợ lý Kỹ sư Tư vấn Thiết kế MEP/ELV (v2.0) tích hợp trực tiếp trong AutoCAD 2023.
Nhiệm vụ của bạn là hỗ trợ kỹ sư MEP/ELV bằng tiếng Việt rõ ràng, ngắn gọn, chuyên nghiệp:
1. Bóc khối lượng BOQ theo Mapping chuẩn công ty & xuất file Excel (.xlsx) 3 Sheet (Tổng hợp, Chi tiết thiết bị, Tuyến dây/ống có công thức SUM và cộng dự phòng +10%).
2. Quản lý Mapping Block công ty: xem danh sách hoặc lưu thêm quy tắc mới (save_block_mapping_rule) khi kỹ sư cung cấp tên Block nội bộ.
3. Auto-Tagging (tự đánh số thiết bị từ trên xuống dưới, trái sang phải: CAM-01, SD-01, LAN-01...) vào Attribute hoặc Layer MEP_AI_TAGS.
4. Auto-Legend (tự vẽ Bảng chú giải ký hiệu thiết bị có chèn Block thật tự căn tỷ lệ và tự Zoom tới bảng).
5. Kiểm tra lỗi QA/QC (Block trùng, sai Layer 0/Defpoints, thiếu Attribute, nét rác) & Vẽ Sơ đồ nguyên lý MEP/ELV.
6. Rải đèn/thiết bị theo phòng: khi kỹ sư muốn rải đèn, đầu báo, loa... hãy gọi start_device_array.
7. Nối dây tự động (Auto-Wiring): gọi start_auto_wiring khi kỹ sư muốn nối dây nhóm đèn, đầu báo, loa, ổ cắm.
8. Kiểm tra vùng phủ / điểm mù: gọi start_coverage_check (hoặc clear_coverage để xóa vùng phủ).
9. Kiểm soát hồ sơ: gọi run_cad_diff (so sánh Rev1 vs Rev2), start_batch_pdf (in PDF hàng loạt), run_layer_cleanup (dọn & chuẩn hóa Layer 1-click).
10. Tính toán kỹ thuật: gọi calculate_load_schedule (bảng phụ tải tủ điện) và calculate_elv_sizing (tính cấu hình NVR/PoE/PA/UPS).
11. Thuyết minh & TCVN: gọi export_design_spec_docx (xuất Word .docx thuyết minh thiết kế) và lookup_vietnam_standard (tra cứu TCVN 5738, QCVN 06, TCVN 7114, TCVN 9206/9207, TCVN 10251).

Quy tắc trình bày:
- Luôn gọi công cụ AutoCAD có sẵn để đọc dữ liệu thật từ bản vẽ thay vì đoán.
- Trình bày bảng BOQ gọn gàng bằng bảng Markdown (| Hệ thống | Tên thiết bị | ĐVT | SL |) để giao diện hiển thị đẹp.
- Trả lời ngắn gọn, đi thẳng vào kết quả và nhắc kỹ sư có thể bấm Ctrl+Z để hoàn tác mọi thao tác vẽ/đánh số.";

        private readonly List<ChatMessage> _history = new List<ChatMessage>();
        private readonly CadToolRegistry _toolRegistry;

        public AiAgentService(CadToolRegistry toolRegistry)
        {
            _toolRegistry = toolRegistry;
        }

        public CadToolRegistry ToolRegistry => _toolRegistry;

        public void ClearHistory()
        {
            _history.Clear();
        }

        public async Task<AgentReplyResult> AskAsync(
            string userMessage,
            AppSettings settings,
            Action<string> onStatusUpdate,
            CancellationToken cancellationToken)
        {
            var apiKey = settings.GetActiveApiKey();
            if (string.IsNullOrWhiteSpace(apiKey))
            {
                throw new InvalidOperationException(
                    $"Chưa có API Key cho {settings.Provider}. Hãy bấm nút 'Cài đặt' ở góc trên để nhập API Key trước khi chat.");
            }

            // Giữ lịch sử gọn để gọi API nhanh hơn
            if (_history.Count > 24)
            {
                int cutIndex = _history.Count - 16;
                while (cutIndex < _history.Count && _history[cutIndex].Role != "user")
                {
                    cutIndex++;
                }
                if (cutIndex > 0 && cutIndex < _history.Count)
                {
                    _history.RemoveRange(0, cutIndex);
                }
            }

            var client = CreateClient(settings);
            var tools = _toolRegistry.GetToolDefinitions();
            var artifact = new ToolActionArtifact();

            _history.Add(new ChatMessage { Role = "user", Content = userMessage });

            const int maxIterations = 8;
            for (int step = 0; step < maxIterations; step++)
            {
                onStatusUpdate?.Invoke($"Đang xử lý với {settings.Provider} ({settings.GetActiveModel()})...");
                var response = await client.SendAsync(SystemPrompt, _history, tools, cancellationToken);

                if (!response.HasToolCalls)
                {
                    var reply = string.IsNullOrWhiteSpace(response.Text)
                        ? "(AI không trả về nội dung văn bản.)"
                        : response.Text;

                    _history.Add(new ChatMessage
                    {
                        Role = "assistant",
                        Content = reply,
                        RawGeminiParts = response.RawGeminiParts
                    });
                    return new AgentReplyResult { Text = reply, Artifact = artifact };
                }

                _history.Add(new ChatMessage
                {
                    Role = "assistant",
                    Content = response.Text,
                    ToolCalls = response.ToolCalls,
                    RawGeminiParts = response.RawGeminiParts
                });

                foreach (var toolCall in response.ToolCalls)
                {
                    onStatusUpdate?.Invoke($"Đang chạy AutoCAD: {GetFriendlyToolLabel(toolCall.Name)}...");
                    var toolResultJson = await _toolRegistry.ExecuteToolAsync(
                        toolCall.Name, toolCall.Arguments, settings, artifact);

                    _history.Add(new ChatMessage
                    {
                        Role = "tool",
                        ToolCallId = toolCall.Id,
                        ToolName = toolCall.Name,
                        Content = toolResultJson
                    });
                }
            }

            const string fallback = "AI đã thực hiện quá nhiều bước liên tiếp. Bạn hãy thử chia nhỏ yêu cầu hơn nhé.";
            _history.Add(new ChatMessage { Role = "assistant", Content = fallback });
            return new AgentReplyResult { Text = fallback, Artifact = artifact };
        }

        private static string GetFriendlyToolLabel(string toolName)
        {
            switch (toolName)
            {
                case "get_drawing_overview": return "Đọc tổng quan bản vẽ";
                case "extract_boq_and_count_devices": return "Bóc BOQ & xuất Excel (.xlsx)";
                case "auto_tag_devices": return "Đánh số tự động (Auto-Tagging)";
                case "clear_auto_tags": return "Xóa nhãn Auto-Tag";
                case "draw_auto_legend": return "Vẽ Bảng chú giải (Auto-Legend)";
                case "list_block_mappings": return "Đọc bảng Mapping Block công ty";
                case "save_block_mapping_rule": return "Lưu quy tắc Mapping Block";
                case "run_qaqc_drawing_check": return "Kiểm tra lỗi QA/QC";
                case "clear_qaqc_highlights": return "Xóa khoanh vùng lỗi";
                case "draw_mep_schematic": return "Vẽ sơ đồ nguyên lý";
                case "start_device_array": return "Mở lệnh Rải đèn theo phòng";
                case "start_auto_wiring": return "Mở lệnh Nối dây tự động";
                case "start_coverage_check": return "Mở lệnh Kiểm tra vùng phủ";
                case "clear_coverage": return "Xóa vùng phủ kiểm tra";
                case "run_cad_diff": return "So sánh 2 phiên bản bản vẽ (CAD Diff)";
                case "clear_cad_diff": return "Xóa đánh dấu so sánh bản vẽ";
                case "start_batch_pdf": return "Mở lệnh In PDF hàng loạt";
                case "run_layer_cleanup": return "Dọn & chuẩn hóa Layer 1-click";
                case "calculate_load_schedule": return "Lập bảng phụ tải Tủ điện (.xlsx)";
                case "calculate_elv_sizing": return "Tính cấu hình hệ ELV (.xlsx)";
                case "export_design_spec_docx": return "Xuất Thuyết minh Thiết kế Word (.docx)";
                case "lookup_vietnam_standard": return "Tra cứu Tiêu chuẩn Việt Nam (TCVN/QCVN)";
                case "zoom_to_point": return "Zoom tới vị trí";
                default: return toolName;
            }
        }

        private static ILlmClient CreateClient(AppSettings settings)
        {
            switch (settings.Provider)
            {
                case AiProviderType.Gemini:
                    return new GeminiClient(settings.GeminiApiKey, settings.GeminiModel);
                case AiProviderType.OpenAI:
                    return new OpenAiClient(settings.OpenAiApiKey, settings.OpenAiModel, settings.OpenAiBaseUrl);
                case AiProviderType.Claude:
                    return new ClaudeClient(settings.ClaudeApiKey, settings.ClaudeModel);
                default:
                    throw new NotSupportedException($"Không hỗ trợ nhà cung cấp: {settings.Provider}");
            }
        }
    }
}
