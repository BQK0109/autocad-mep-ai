using System;

namespace AutoCADMepAi.Models
{
    public enum AiProviderType
    {
        Gemini,
        OpenAI,
        Claude
    }

    public class AppSettings
    {
        public AiProviderType Provider { get; set; } = AiProviderType.Gemini;
        public string GeminiApiKey { get; set; } = "";
        public string GeminiModel { get; set; } = "gemini-3.5-flash-lite";

        public string OpenAiApiKey { get; set; } = "";
        public string OpenAiModel { get; set; } = "gpt-4o-mini";
        public string OpenAiBaseUrl { get; set; } = "https://api.openai.com/v1";

        public string ClaudeApiKey { get; set; } = "";
        public string ClaudeModel { get; set; } = "claude-3-5-sonnet-latest";

        /// <summary>
        /// Hệ số quy đổi đơn vị bản vẽ sang mét (mặc định 0.001 cho bản vẽ vẽ theo mm).
        /// </summary>
        public double DrawingUnitToMeters { get; set; } = 0.001;

        /// <summary>
        /// URL trỏ tới file version.json (GitHub Releases / Web Server) để tự động kiểm tra cập nhật.
        /// </summary>
        public string UpdateManifestUrl { get; set; } = "https://raw.githubusercontent.com/BQK0109/autocad-mep-ai/main/version.json";

        /// <summary>
        /// URL file block-mapping.json dùng chung cho toàn team/công ty (đồng bộ 1-click).
        /// </summary>
        public string TeamMappingUrl { get; set; } = "";

        /// <summary>
        /// Ngôn ngữ giao diện: "vi" (Tiếng Việt) hoặc "en" (English).
        /// </summary>
        public string Language { get; set; } = "vi";

        public string GetActiveApiKey()
        {
            switch (Provider)
            {
                case AiProviderType.Gemini: return GeminiApiKey?.Trim() ?? "";
                case AiProviderType.OpenAI: return OpenAiApiKey?.Trim() ?? "";
                case AiProviderType.Claude: return ClaudeApiKey?.Trim() ?? "";
                default: return "";
            }
        }

        public string GetActiveModel()
        {
            switch (Provider)
            {
                case AiProviderType.Gemini: return string.IsNullOrWhiteSpace(GeminiModel) ? "gemini-3.5-flash-lite" : GeminiModel.Trim();
                case AiProviderType.OpenAI: return string.IsNullOrWhiteSpace(OpenAiModel) ? "gpt-4o-mini" : OpenAiModel.Trim();
                case AiProviderType.Claude: return string.IsNullOrWhiteSpace(ClaudeModel) ? "claude-3-5-sonnet-latest" : ClaudeModel.Trim();
                default: return "";
            }
        }
    }
}
