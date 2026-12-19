using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using AutoCADMepAi.Models;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace AutoCADMepAi.Services.Llm
{
    public class ClaudeClient : ILlmClient
    {
        private static readonly HttpClient Http;
        private readonly string _apiKey;
        private readonly string _model;

        static ClaudeClient()
        {
#if NET48
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
#endif
            Http = new HttpClient { Timeout = TimeSpan.FromSeconds(120) };
        }

        public ClaudeClient(string apiKey, string model)
        {
            _apiKey = apiKey;
            _model = string.IsNullOrWhiteSpace(model) ? "claude-3-5-sonnet-latest" : model;
        }

        public async Task<LlmResponse> SendAsync(
            string systemPrompt,
            List<ChatMessage> history,
            List<ToolDefinition> tools,
            CancellationToken cancellationToken)
        {
            const string url = "https://api.anthropic.com/v1/messages";
            var messages = new JArray();

            foreach (var msg in history)
            {
                if (msg.Role == "user")
                {
                    messages.Add(new JObject
                    {
                        ["role"] = "user",
                        ["content"] = msg.Content ?? ""
                    });
                }
                else if (msg.Role == "assistant")
                {
                    var blocks = new JArray();
                    if (!string.IsNullOrEmpty(msg.Content))
                    {
                        blocks.Add(new JObject { ["type"] = "text", ["text"] = msg.Content });
                    }
                    if (msg.ToolCalls != null)
                    {
                        foreach (var tc in msg.ToolCalls)
                        {
                            blocks.Add(new JObject
                            {
                                ["type"] = "tool_use",
                                ["id"] = tc.Id,
                                ["name"] = tc.Name,
                                ["input"] = tc.Arguments ?? new JObject()
                            });
                        }
                    }
                    if (blocks.Count > 0)
                    {
                        messages.Add(new JObject { ["role"] = "assistant", ["content"] = blocks });
                    }
                }
                else if (msg.Role == "tool")
                {
                    var toolResultBlock = new JObject
                    {
                        ["type"] = "tool_result",
                        ["tool_use_id"] = msg.ToolCallId ?? "",
                        ["content"] = msg.Content ?? "{}"
                    };

                    // Claude yêu cầu các tool_result liên tiếp gộp vào cùng 1 user message
                    if (messages.Count > 0 &&
                        messages[messages.Count - 1]["role"]?.ToString() == "user" &&
                        messages[messages.Count - 1]["content"] is JArray prevArr &&
                        prevArr.Count > 0 &&
                        prevArr[0]["type"]?.ToString() == "tool_result")
                    {
                        prevArr.Add(toolResultBlock);
                    }
                    else
                    {
                        messages.Add(new JObject
                        {
                            ["role"] = "user",
                            ["content"] = new JArray { toolResultBlock }
                        });
                    }
                }
            }

            var payload = new JObject
            {
                ["model"] = _model,
                ["max_tokens"] = 4096,
                ["system"] = systemPrompt,
                ["messages"] = messages
            };

            if (tools != null && tools.Count > 0)
            {
                var toolArr = new JArray();
                foreach (var tool in tools)
                {
                    toolArr.Add(new JObject
                    {
                        ["name"] = tool.Name,
                        ["description"] = tool.Description,
                        ["input_schema"] = tool.ParametersSchema
                    });
                }
                payload["tools"] = toolArr;
            }

            using (var req = new HttpRequestMessage(HttpMethod.Post, url))
            {
                req.Headers.Add("x-api-key", _apiKey);
                req.Headers.Add("anthropic-version", "2023-06-01");
                req.Content = new StringContent(payload.ToString(Formatting.None), Encoding.UTF8, "application/json");
                using (var resp = await Http.SendAsync(req, cancellationToken))
                {
                    var body = await resp.Content.ReadAsStringAsync();
                    if (!resp.IsSuccessStatusCode)
                    {
                        throw new Exception($"Lỗi Claude API ({(int)resp.StatusCode}): {ExtractError(body)}");
                    }

                    return ParseResponse(body);
                }
            }
        }

        private static LlmResponse ParseResponse(string json)
        {
            var root = JObject.Parse(json);
            var content = root["content"] as JArray;
            var result = new LlmResponse();
            if (content == null) return result;

            var sb = new StringBuilder();
            foreach (var block in content)
            {
                var type = block["type"]?.ToString();
                if (type == "text")
                {
                    sb.Append(block["text"]?.ToString());
                }
                else if (type == "tool_use")
                {
                    result.ToolCalls.Add(new ToolCall
                    {
                        Id = block["id"]?.ToString() ?? Guid.NewGuid().ToString("N"),
                        Name = block["name"]?.ToString() ?? "",
                        Arguments = block["input"] as JObject ?? new JObject()
                    });
                }
            }

            result.Text = sb.ToString().Trim();
            return result;
        }

        private static string ExtractError(string body)
        {
            try
            {
                var obj = JObject.Parse(body);
                return obj["error"]?["message"]?.ToString() ?? body;
            }
            catch
            {
                return body;
            }
        }
    }
}
