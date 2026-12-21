using System.Collections.Concurrent;

var builder = WebApplication.CreateBuilder(args);
var app = builder.Build();

// Kho bộ nhớ tạm cho bản MVP (khi chạy production nối sang PostgreSQL / Supabase)
var licenses = new ConcurrentDictionary<string, LicenseRecord>(StringComparer.OrdinalIgnoreCase)
{
    ["demo@polamep.vn"] = new LicenseRecord("demo@polamep.vn", "polamep2026", "PRO_MONTHLY", DateTime.UtcNow.AddDays(30), 500)
};

string teamMappingJson = """
{
  "CompanyName": "CÔNG TY TƯ VẤN THIẾT KẾ POLAMEP",
  "CableReservePercent": 10.0,
  "DeviceReservePercent": 0.0,
  "Rules": [
    { "BlockPattern": "CAM_DOME", "DisplayName": "Camera IP Dome 4MP", "SystemGroup": "CCTV", "Unit": "Cái", "TagPrefix": "CAM", "DefaultCable": "Cat6 UTP" },
    { "BlockPattern": "SMOKE", "DisplayName": "Đầu báo khói quang địa chỉ", "SystemGroup": "Báo cháy", "Unit": "Cái", "TagPrefix": "SD", "DefaultCable": "Chống cháy 2x1.5mm2" },
    { "BlockPattern": "LED", "DisplayName": "Đèn LED Panel 600x600", "SystemGroup": "Chiếu sáng", "Unit": "Bộ", "TagPrefix": "L", "DefaultCable": "Cu/PVC 2x1.5mm2" }
  ]
}
""";

app.MapGet("/health", () => Results.Ok(new { service = "PolaMepServer", status = "ok", version = "1.0.0" }));

// 1. Đăng nhập lấy token + thông tin gói bản quyền (thay cho việc khách tự lấy API Key)
app.MapPost("/api/auth/login", (LoginRequest req) =>
{
    if (!licenses.TryGetValue(req.Email ?? "", out var lic) || lic.Password != req.Password)
        return Results.Unauthorized();

    if (lic.ExpiresAtUtc < DateTime.UtcNow)
        return Results.Json(new { error = "Gói bản quyền đã hết hạn. Vui lòng gia hạn." }, statusCode: 403);

    var token = Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes($"{lic.Email}:{Guid.NewGuid():N}"));
    return Results.Ok(new
    {
        token,
        email = lic.Email,
        plan = lic.Plan,
        expiresAtUtc = lic.ExpiresAtUtc,
        remainingAiCredits = lic.RemainingCredits
    });
});

// 2. Đồng bộ bảng Mapping Block dùng chung cho toàn Team
app.MapGet("/api/mapping/team", () => Results.Content(teamMappingJson, "application/json"));

app.MapPut("/api/mapping/team", async (HttpRequest httpReq) =>
{
    using var reader = new StreamReader(httpReq.Body);
    var body = await reader.ReadToEndAsync();
    if (string.IsNullOrWhiteSpace(body)) return Results.BadRequest(new { error = "Nội dung JSON rỗng." });
    teamMappingJson = body;
    return Results.Ok(new { updated = true, updatedAtUtc = DateTime.UtcNow });
});

app.Run();

record LoginRequest(string Email, string Password);
record LicenseRecord(string Email, string Password, string Plan, DateTime ExpiresAtUtc, int RemainingCredits);
