using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using AutoCADMepAi.Models;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace AutoCADMepAi.Services.Llm
{
    public class OpenAiClient : ILlmClient
    {
        private static readonly HttpClient Http;
        private readonly string _apiKey;
        private readonly string _model;
        private readonly string _baseUrl;

        static OpenAiClient()
        {
#if NET48
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
#endif
            Http = new HttpClient { Timeout = TimeSpan.FromSeconds(120) };
        }

        public OpenAiClient(string apiKey, string model, string baseUrl = "https://api.openai.com/v1")
        {
            _apiKey = apiKey;
            _model = string.IsNullOrWhiteSpace(model) ? "gpt-4o-mini" : model;
            _baseUrl = string.IsNullOrWhiteSpace(baseUrl) ? "https://api.openai.com/v1" : baseUrl.TrimEnd('/');
        }

        public async Task<LlmResponse> SendAsync(
            string systemPrompt,
            List<ChatMessage> history,
            List<ToolDefinition> tools,
            CancellationToken cancellationToken)
        {
            var url = $"{_baseUrl}/chat/completions";
            var messages = new JArray
            {
                new JObject { ["role"] = "system", ["content"] = systemPrompt }
            };

            foreach (var msg in history)
            {
                if (msg.Role == "user")
                {
                    messages.Add(new JObject { ["role"] = "user", ["content"] = msg.Content ?? "" });
                }
                else if (msg.Role == "assistant")
                {
                    var obj = new JObject { ["role"] = "assistant" };
                    if (!string.IsNullOrEmpty(msg.Content))
                    {
                        obj["content"] = msg.Content;
                    }
                    else
                    {
                        obj["content"] = JValue.CreateNull();
                    }

                    if (msg.ToolCalls != null && msg.ToolCalls.Count > 0)
                    {
                        var tcs = new JArray();
                        foreach (var tc in msg.ToolCalls)
                        {
                            tcs.Add(new JObject
                            {
                                ["id"] = tc.Id,
                                ["type"] = "function",
                                ["function"] = new JObject
                                {
                                    ["name"] = tc.Name,
                                    ["arguments"] = (tc.Arguments ?? new JObject()).ToString(Formatting.None)
                                }
                            });
                        }
                        obj["tool_calls"] = tcs;
                    }

                    messages.Add(obj);
                }
                else if (msg.Role == "tool")
                {
                    messages.Add(new JObject
                    {
                        ["role"] = "tool",
                        ["tool_call_id"] = msg.ToolCallId ?? "",
                        ["content"] = msg.Content ?? "{}"
                    });
                }
            }

            var payload = new JObject
            {
                ["model"] = _model,
                ["messages"] = messages
            };

            if (tools != null && tools.Count > 0)
            {
                var toolArr = new JArray();
                foreach (var tool in tools)
                {
                    toolArr.Add(new JObject
                    {
                        ["type"] = "function",
                        ["function"] = new JObject
                        {
                            ["name"] = tool.Name,
                            ["description"] = tool.Description,
                            ["parameters"] = tool.ParametersSchema
                        }
                    });
                }
                payload["tools"] = toolArr;
                payload["tool_choice"] = "auto";
            }

            using (var req = new HttpRequestMessage(HttpMethod.Post, url))
            {
                req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _apiKey);
                req.Content = new StringContent(payload.ToString(Formatting.None), Encoding.UTF8, "application/json");
                using (var resp = await Http.SendAsync(req, cancellationToken))
                {
                    var body = await resp.Content.ReadAsStringAsync();
                    if (!resp.IsSuccessStatusCode)
                    {
                        throw new Exception($"Lỗi OpenAI API ({(int)resp.StatusCode}): {ExtractError(body)}");
                    }

                    return ParseResponse(body);
                }
            }
        }

        private static LlmResponse ParseResponse(string json)
        {
            var root = JObject.Parse(json);
            var msg = root["choices"]?[0]?["message"];
            var result = new LlmResponse();
            if (msg == null) return result;

            result.Text = msg["content"]?.Type == JTokenType.String ? msg["content"].ToString().Trim() : "";

            var toolCalls = msg["tool_calls"] as JArray;
            if (toolCalls != null)
            {
                foreach (var tc in toolCalls)
                {
                    var argStr = tc["function"]?["arguments"]?.ToString() ?? "{}";
                    JObject parsedArgs;
                    try
                    {
                        parsedArgs = JObject.Parse(argStr);
                    }
                    catch
                    {
                        parsedArgs = new JObject();
                    }

                    result.ToolCalls.Add(new ToolCall
                    {
                        Id = tc["id"]?.ToString() ?? Guid.NewGuid().ToString("N"),
                        Name = tc["function"]?["name"]?.ToString() ?? "",
                        Arguments = parsedArgs
                    });
                }
            }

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
