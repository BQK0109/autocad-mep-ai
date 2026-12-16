using System.Collections.Generic;
using Newtonsoft.Json.Linq;

namespace AutoCADMepAi.Models
{
    public class ChatMessage
    {
        public string Role { get; set; } // "user", "assistant", "tool"
        public string Content { get; set; }
        public List<ToolCall> ToolCalls { get; set; }
        public JArray RawGeminiParts { get; set; }
        public string ToolCallId { get; set; }
        public string ToolName { get; set; }
    }

    public class ToolCall
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public JObject Arguments { get; set; } = new JObject();
        public string ThoughtSignature { get; set; }
    }

    public class LlmResponse
    {
        public string Text { get; set; } = "";
        public List<ToolCall> ToolCalls { get; set; } = new List<ToolCall>();
        public JArray RawGeminiParts { get; set; }
        public bool HasToolCalls => ToolCalls != null && ToolCalls.Count > 0;
    }

    public class ToolDefinition
    {
        public string Name { get; set; }
        public string Description { get; set; }
        public JObject ParametersSchema { get; set; }
    }
}
