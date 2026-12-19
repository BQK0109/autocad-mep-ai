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
    public class GeminiClient : ILlmClient
    {
        private static readonly HttpClient Http;
        private readonly string _apiKey;
        private readonly string _model;

        static GeminiClient()
        {
#if NET48
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
#endif
            Http = new HttpClient { Timeout = TimeSpan.FromSeconds(120) };
        }

        public GeminiClient(string apiKey, string model)
        {
            _apiKey = apiKey;
            _model = string.IsNullOrWhiteSpace(model) ? "gemini-3.5-flash-lite" : model;
        }

        public async Task<LlmResponse> SendAsync(
            string systemPrompt,
            List<ChatMessage> history,
            List<ToolDefinition> tools,
            CancellationToken cancellationToken)
        {
            var url = $"https://generativelanguage.googleapis.com/v1beta/models/{Uri.EscapeDataString(_model)}:generateContent?key={Uri.EscapeDataString(_apiKey)}";

            var contents = new JArray();
            foreach (var msg in history)
            {
                if (msg.Role == "user")
                {
                    contents.Add(new JObject
                    {
                        ["role"] = "user",
                        ["parts"] = new JArray { new JObject { ["text"] = msg.Content ?? "" } }
                    });
                }
                else if (msg.Role == "assistant")
                {
                    if (msg.RawGeminiParts != null && msg.RawGeminiParts.Count > 0)
                    {
                        contents.Add(new JObject
                        {
                            ["role"] = "model",
                            ["parts"] = msg.RawGeminiParts.DeepClone()
                        });
                    }
                    else
                    {
                        var parts = new JArray();
                        if (!string.IsNullOrEmpty(msg.Content))
                        {
                            parts.Add(new JObject { ["text"] = msg.Content });
                        }
                        if (msg.ToolCalls != null)
                        {
                            foreach (var tc in msg.ToolCalls)
                            {
                                var fcPart = new JObject
                                {
                                    ["functionCall"] = new JObject
                                    {
                                        ["name"] = tc.Name,
                                        ["args"] = tc.Arguments ?? new JObject()
                                    }
                                };
                                if (!string.IsNullOrEmpty(tc.ThoughtSignature))
                                {
                                    fcPart["thoughtSignature"] = tc.ThoughtSignature;
                                }
                                parts.Add(fcPart);
                            }
                        }
                        if (parts.Count > 0)
                        {
                            contents.Add(new JObject { ["role"] = "model", ["parts"] = parts });
                        }
                    }
                }
                else if (msg.Role == "tool")
                {
                    JToken responseObj;
                    try
                    {
                        responseObj = JToken.Parse(msg.Content ?? "{}");
                        if (responseObj.Type != JTokenType.Object)
                        {
                            responseObj = new JObject { ["result"] = responseObj };
                        }
                    }
                    catch
                    {
                        responseObj = new JObject { ["result"] = msg.Content ?? "" };
                    }

                    contents.Add(new JObject
                    {
                        ["role"] = "user",
                        ["parts"] = new JArray
                        {
                            new JObject
                            {
                                ["functionResponse"] = new JObject
                                {
                                    ["name"] = msg.ToolName ?? "tool",
                                    ["response"] = responseObj
                                }
                            }
                        }
                    });
                }
            }

            var payload = new JObject
            {
                ["systemInstruction"] = new JObject
                {
                    ["parts"] = new JArray { new JObject { ["text"] = systemPrompt } }
                },
                ["contents"] = contents
            };

            if (tools != null && tools.Count > 0)
            {
                var declarations = new JArray();
                foreach (var tool in tools)
                {
                    declarations.Add(new JObject
                    {
                        ["name"] = tool.Name,
                        ["description"] = tool.Description,
                        ["parameters"] = tool.ParametersSchema
                    });
                }

                payload["tools"] = new JArray
                {
                    new JObject { ["functionDeclarations"] = declarations }
                };
            }

            using (var req = new HttpRequestMessage(HttpMethod.Post, url))
            {
                req.Content = new StringContent(payload.ToString(Formatting.None), Encoding.UTF8, "application/json");
                using (var resp = await Http.SendAsync(req, cancellationToken))
                {
                    var body = await resp.Content.ReadAsStringAsync();
                    if (!resp.IsSuccessStatusCode)
                    {
                        throw new Exception($"Lỗi Gemini API ({(int)resp.StatusCode}): {ExtractError(body)}");
                    }

                    return ParseResponse(body);
                }
            }
        }

        private static LlmResponse ParseResponse(string json)
        {
            var root = JObject.Parse(json);
            var result = new LlmResponse();
            var parts = root["candidates"]?[0]?["content"]?["parts"] as JArray;
            if (parts == null) return result;

            // Giữ nguyên raw parts (bao gồm thoughtSignature) theo yêu cầu của Gemini 3+
            result.RawGeminiParts = (JArray)parts.DeepClone();

            var sb = new StringBuilder();
            int callIndex = 0;
            foreach (var part in parts)
            {
                bool isThought = part["thought"]?.Type == JTokenType.Boolean && part["thought"].Value<bool>();
                if (part["text"] != null && !isThought)
                {
                    sb.Append(part["text"].ToString());
                }
                else if (part["functionCall"] != null)
                {
                    var fc = part["functionCall"];
                    result.ToolCalls.Add(new ToolCall
                    {
                        Id = $"gemini_call_{++callIndex}_{Guid.NewGuid():N}",
                        Name = fc["name"]?.ToString() ?? "",
                        Arguments = fc["args"] as JObject ?? new JObject(),
                        ThoughtSignature = part["thoughtSignature"]?.ToString() ?? part["thought_signature"]?.ToString()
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
