using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using AutoCADMepAi.Models;

namespace AutoCADMepAi.Services.Llm
{
    public interface ILlmClient
    {
        Task<LlmResponse> SendAsync(
            string systemPrompt,
            List<ChatMessage> history,
            List<ToolDefinition> tools,
            CancellationToken cancellationToken);
    }
}
