using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;

namespace AutoCADMepAi.Models
{
    public class BlockMappingRule
    {
        /// <summary>
        /// Từ khóa khớp với tên Block trong AutoCAD (không phân biệt hoa thường, VD: "CAM", "DOME", "SMOKE").
        /// </summary>
        public string BlockPattern { get; set; } = "";

        /// <summary>
        /// Tên thiết bị chuẩn hiển thị trong BOQ & Legend (VD: "Camera IP Dome 4MP").
        /// </summary>
        public string DisplayName { get; set; } = "";

        /// <summary>
        /// Hệ thống MEP/ELV (VD: "CCTV", "LAN", "Báo cháy", "PA", "Chiếu sáng", "Ổ cắm", "Điện").
        /// </summary>
        public string SystemGroup { get; set; } = "MEP/ELV";

        /// <summary>
        /// Đơn vị tính chuẩn BOQ (VD: "Cái", "Bộ", "Tủ").
        /// </summary>
        public string Unit { get; set; } = "Cái";

        /// <summary>
        /// Tiền tố mặc định khi chạy Auto-Tagging (VD: "CAM", "SD", "LAN", "PA").
        /// </summary>
        public string TagPrefix { get; set; } = "";

        /// <summary>
        /// Loại cáp/ống mặc định ghi chú (VD: "Cat6 UTP", "Chống cháy 2x1.5mm2").
        /// </summary>
        public string DefaultCable { get; set; } = "";

        /// <summary>
        /// Đơn giá vật tư tham khảo (VNĐ) dùng cho Dự toán Khái toán 1-click.
        /// </summary>
        public double MaterialUnitPriceVnd { get; set; } = 0;

        /// <summary>
        /// Đơn giá nhân công lắp đặt tham khảo (VNĐ) dùng cho Dự toán Khái toán 1-click.
        /// </summary>
        public double LaborUnitPriceVnd { get; set; } = 0;
    }

    public class CompanyBoqConfig
    {
        public string CompanyName { get; set; } = "POLARIS CONSULTANTS";
        public double CableReservePercent { get; set; } = 10.0;
        public double DeviceReservePercent { get; set; } = 0.0;
        public List<BlockMappingRule> Rules { get; set; } = new List<BlockMappingRule>();
    }
}

namespace AutoCADMepAi.Services
{
    using AutoCADMepAi.Models;

    public static class BlockMappingService
    {
        private static readonly string AppDataDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "AutoCADMepAi");

        public static string MappingFilePath => Path.Combine(AppDataDir, "block-mapping.json");

        public static CompanyBoqConfig Load()
        {
            try
            {
                if (!File.Exists(MappingFilePath))
                {
                    var defaults = CreateDefaultConfig();
                    Save(defaults);
                    return defaults;
                }

                var json = File.ReadAllText(MappingFilePath);
                var cfg = JsonConvert.DeserializeObject<CompanyBoqConfig>(json);
                if (cfg == null || cfg.Rules == null)
                {
                    cfg = CreateDefaultConfig();
                    Save(cfg);
                }
                return cfg;
            }
            catch
            {
                return CreateDefaultConfig();
            }
        }

        public static void Save(CompanyBoqConfig config)
        {
            Directory.CreateDirectory(AppDataDir);
            var json = JsonConvert.SerializeObject(config, Formatting.Indented);
            File.WriteAllText(MappingFilePath, json);
        }

        public static BlockMappingRule MatchBlock(CompanyBoqConfig config, string blockName)
        {
            if (config?.Rules == null || string.IsNullOrWhiteSpace(blockName)) return null;

            // Ưu tiên khớp chính xác trước, sau đó khớp theo chuỗi dài nhất (cụ thể nhất)
            var exact = config.Rules.FirstOrDefault(r =>
                !string.IsNullOrWhiteSpace(r.BlockPattern) &&
                string.Equals(r.BlockPattern.Trim(), blockName.Trim(), StringComparison.OrdinalIgnoreCase));
            if (exact != null) return exact;

            return config.Rules
                .Where(r => !string.IsNullOrWhiteSpace(r.BlockPattern) &&
                            blockName.IndexOf(r.BlockPattern.Trim(), StringComparison.OrdinalIgnoreCase) >= 0)
                .OrderByDescending(r => r.BlockPattern.Length)
                .FirstOrDefault();
        }

        public static BlockMappingRule UpsertRule(BlockMappingRule rule)
        {
            var cfg = Load();
            var existing = cfg.Rules.FirstOrDefault(r =>
                string.Equals(r.BlockPattern, rule.BlockPattern, StringComparison.OrdinalIgnoreCase));

            if (existing != null)
            {
                existing.DisplayName = rule.DisplayName;
                existing.SystemGroup = rule.SystemGroup;
                existing.Unit = string.IsNullOrWhiteSpace(rule.Unit) ? "Cái" : rule.Unit;
                existing.TagPrefix = rule.TagPrefix ?? "";
                existing.DefaultCable = rule.DefaultCable ?? "";
            }
            else
            {
                cfg.Rules.Add(rule);
            }

            Save(cfg);
            return rule;
        }

        public static async System.Threading.Tasks.Task<int> SyncFromTeamUrlAsync(string teamUrl)
        {
            if (string.IsNullOrWhiteSpace(teamUrl))
                throw new ArgumentException("Chưa nhập URL file block-mapping.json của Team.");

            string json;
            var trimmed = teamUrl.Trim();
            if (trimmed.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                trimmed.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
#if NET48
                System.Net.ServicePointManager.SecurityProtocol |= System.Net.SecurityProtocolType.Tls12;
#endif
                using (var http = new System.Net.Http.HttpClient { Timeout = TimeSpan.FromSeconds(30) })
                {
                    json = await http.GetStringAsync(trimmed);
                }
            }
            else if (File.Exists(trimmed))
            {
                json = File.ReadAllText(trimmed);
            }
            else
            {
                throw new FileNotFoundException($"Không tìm thấy file Mapping Team tại: {trimmed}");
            }

            var remoteCfg = JsonConvert.DeserializeObject<CompanyBoqConfig>(json);
            if (remoteCfg == null || remoteCfg.Rules == null || remoteCfg.Rules.Count == 0)
                throw new Exception("File Mapping Team không hợp lệ hoặc không có quy tắc nào.");

            Save(remoteCfg);
            return remoteCfg.Rules.Count;
        }

        private static CompanyBoqConfig CreateDefaultConfig()
        {
            return new CompanyBoqConfig
            {
                CompanyName = "CÔNG TY TƯ VẤN THIẾT KẾ MEP/ELV",
                CableReservePercent = 10.0,
                DeviceReservePercent = 0.0,
                Rules = new List<BlockMappingRule>
                {
                    new BlockMappingRule { BlockPattern = "CAM_DOME", DisplayName = "Camera IP Dome trong nhà", SystemGroup = "CCTV", Unit = "Cái", TagPrefix = "CAM", DefaultCable = "Cat6 UTP" },
                    new BlockMappingRule { BlockPattern = "CAM_BULLET", DisplayName = "Camera IP Thân ngoài trời", SystemGroup = "CCTV", Unit = "Cái", TagPrefix = "CAM", DefaultCable = "Cat6 UTP" },
                    new BlockMappingRule { BlockPattern = "CAM", DisplayName = "Camera quan sát IP", SystemGroup = "CCTV", Unit = "Cái", TagPrefix = "CAM", DefaultCable = "Cat6 UTP" },
                    new BlockMappingRule { BlockPattern = "NVR", DisplayName = "Đầu ghi hình mạng NVR", SystemGroup = "CCTV", Unit = "Bộ", TagPrefix = "NVR", DefaultCable = "Cat6 UTP" },
                    new BlockMappingRule { BlockPattern = "WIFI", DisplayName = "Bộ phát Wi-Fi Access Point", SystemGroup = "LAN/Wi-Fi", Unit = "Bộ", TagPrefix = "AP", DefaultCable = "Cat6 UTP" },
                    new BlockMappingRule { BlockPattern = "LAN", DisplayName = "Ổ cắm mạng RJ45 Cat6", SystemGroup = "LAN/Wi-Fi", Unit = "Bộ", TagPrefix = "LAN", DefaultCable = "Cat6 UTP" },
                    new BlockMappingRule { BlockPattern = "SW", DisplayName = "Bộ chuyển mạch mạng Switch PoE", SystemGroup = "LAN/Wi-Fi", Unit = "Bộ", TagPrefix = "SW", DefaultCable = "Quang 4FO" },
                    new BlockMappingRule { BlockPattern = "RACK", DisplayName = "Tủ mạng Rack ELV", SystemGroup = "LAN/Wi-Fi", Unit = "Tủ", TagPrefix = "RACK", DefaultCable = "" },
                    new BlockMappingRule { BlockPattern = "SMOKE", DisplayName = "Đầu báo khói quang địa chỉ", SystemGroup = "Báo cháy", Unit = "Cái", TagPrefix = "SD", DefaultCable = "Chống cháy 2x1.5mm2" },
                    new BlockMappingRule { BlockPattern = "HEAT", DisplayName = "Đầu báo nhiệt gia tăng", SystemGroup = "Báo cháy", Unit = "Cái", TagPrefix = "HD", DefaultCable = "Chống cháy 2x1.5mm2" },
                    new BlockMappingRule { BlockPattern = "MCP", DisplayName = "Nút nhấn báo cháy khẩn cấp", SystemGroup = "Báo cháy", Unit = "Cái", TagPrefix = "MCP", DefaultCable = "Chống cháy 2x1.5mm2" },
                    new BlockMappingRule { BlockPattern = "BELL", DisplayName = "Chuông đèn báo cháy", SystemGroup = "Báo cháy", Unit = "Bộ", TagPrefix = "CB", DefaultCable = "Chống cháy 2x1.5mm2" },
                    new BlockMappingRule { BlockPattern = "SPK", DisplayName = "Loa âm trần thông báo PA", SystemGroup = "Âm thanh PA", Unit = "Cái", TagPrefix = "SPK", DefaultCable = "Chống cháy 2x1.5mm2" },
                    new BlockMappingRule { BlockPattern = "PA", DisplayName = "Thiết bị âm thanh thông báo PA", SystemGroup = "Âm thanh PA", Unit = "Cái", TagPrefix = "PA", DefaultCable = "2x1.5mm2" },
                    new BlockMappingRule { BlockPattern = "LED", DisplayName = "Đèn LED chiếu sáng", SystemGroup = "Chiếu sáng", Unit = "Bộ", TagPrefix = "L", DefaultCable = "Cu/PVC 2x1.5mm2" },
                    new BlockMappingRule { BlockPattern = "EXIT", DisplayName = "Đèn chỉ dẫn thoát nạn EXIT", SystemGroup = "Chiếu sáng", Unit = "Bộ", TagPrefix = "EX", DefaultCable = "Chống cháy 2x1.5mm2" },
                    new BlockMappingRule { BlockPattern = "SOCKET", DisplayName = "Ổ cắm điện đôi 3 chấu", SystemGroup = "Ổ cắm", Unit = "Bộ", TagPrefix = "S", DefaultCable = "Cu/PVC 3x2.5mm2" },
                    new BlockMappingRule { BlockPattern = "OC", DisplayName = "Ổ cắm điện", SystemGroup = "Ổ cắm", Unit = "Bộ", TagPrefix = "S", DefaultCable = "Cu/PVC 3x2.5mm2" },
                    new BlockMappingRule { BlockPattern = "DB", DisplayName = "Tủ điện phân phối", SystemGroup = "Điện", Unit = "Tủ", TagPrefix = "DB", DefaultCable = "Cu/XLPE/PVC" }
                }
            };
        }
    }
}
