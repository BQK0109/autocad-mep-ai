using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using AutoCADMepAi.Models;
using Autodesk.AutoCAD.Geometry;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace AutoCADMepAi.Services.Cad
{
    public class ToolActionArtifact
    {
        public string ExportedExcelPath { get; set; }
        public string ExportedDocxPath { get; set; }
        public string MappingFilePath { get; set; }
        public List<QaIssueItem> QaIssues { get; set; }
        public SchematicDrawResult SchematicBounds { get; set; }
    }

    public class CadToolRegistry
    {
        private readonly CadDispatcher _dispatcher;

        public CadToolRegistry(CadDispatcher dispatcher)
        {
            _dispatcher = dispatcher;
        }

        public CadDispatcher Dispatcher => _dispatcher;

        public List<ToolDefinition> GetToolDefinitions()
        {
            return new List<ToolDefinition>
            {
                new ToolDefinition
                {
                    Name = "get_drawing_overview",
                    Description = "Lấy thông tin tổng quan bản vẽ AutoCAD đang mở: tên file, danh sách Layer, tổng số đối tượng, số Block và số đối tượng đang được chọn.",
                    ParametersSchema = new JObject
                    {
                        ["type"] = "object",
                        ["properties"] = new JObject()
                    }
                },
                new ToolDefinition
                {
                    Name = "extract_boq_and_count_devices",
                    Description = "Bóc khối lượng BOQ theo chuẩn Mapping công ty (đếm Block, Dynamic Block, Nested Block/Xref) + chiều dài tuyến dây/ống theo Layer, và xuất file Excel (.xlsx) nhiều Sheet có công thức SUM và hệ số dự phòng.",
                    ParametersSchema = new JObject
                    {
                        ["type"] = "object",
                        ["properties"] = new JObject
                        {
                            ["scope"] = new JObject
                            {
                                ["type"] = "string",
                                ["enum"] = new JArray("all", "selection"),
                                ["description"] = "'all' (toàn bộ bản vẽ) hoặc 'selection' (chỉ vùng đang chọn)."
                            },
                            ["layer_filter"] = new JObject { ["type"] = "string" },
                            ["block_filter"] = new JObject { ["type"] = "string" },
                            ["exclude_non_mep"] = new JObject { ["type"] = "boolean" },
                            ["include_nested_blocks"] = new JObject { ["type"] = "boolean" },
                            ["export_excel"] = new JObject
                            {
                                ["type"] = "boolean",
                                ["description"] = "True để xuất bảng BOQ ra file Microsoft Excel (.xlsx) chuẩn công ty."
                            }
                        }
                    }
                },
                new ToolDefinition
                {
                    Name = "auto_tag_devices",
                    Description = "Tự động đánh số thứ tự (Auto-Tagging) cho các Block thiết bị MEP/ELV theo thứ tự từ trên xuống dưới, từ trái sang phải (VD: CAM-01, CAM-02...). Nếu Block có Attribute sẽ tự ghi vào Attribute; nếu không có sẽ đặt nhãn chữ trên Layer MEP_AI_TAGS.",
                    ParametersSchema = new JObject
                    {
                        ["type"] = "object",
                        ["properties"] = new JObject
                        {
                            ["scope"] = new JObject
                            {
                                ["type"] = "string",
                                ["enum"] = new JArray("all", "selection"),
                                ["description"] = "'selection' (khuyên dùng nếu kỹ sư đã quét chọn) hoặc 'all'."
                            },
                            ["block_filter"] = new JObject
                            {
                                ["type"] = "string",
                                ["description"] = "Từ khóa tên Block cần đánh số (VD: 'CAM', 'SMOKE', 'LED')."
                            },
                            ["layer_filter"] = new JObject { ["type"] = "string" },
                            ["prefix"] = new JObject
                            {
                                ["type"] = "string",
                                ["description"] = "Tiền tố đánh số (VD: 'CAM', 'SD', 'LAN', 'PA'). Để trống để tự lấy từ Mapping."
                            },
                            ["start_number"] = new JObject { ["type"] = "integer", ["description"] = "Số bắt đầu (mặc định 1)." },
                            ["zero_pad_digits"] = new JObject { ["type"] = "integer", ["description"] = "Số chữ số đệm 0 (mặc định 2 => 01, 02)." },
                            ["target_attribute_tag"] = new JObject { ["type"] = "string", ["description"] = "Tên Attribute cụ thể cần ghi (để trống để tự tìm ID/TAG/CODE)." },
                            ["text_height"] = new JObject { ["type"] = "number", ["description"] = "Chiều cao chữ nhãn nếu Block không có Attribute (mặc định 200)." }
                        }
                    }
                },
                new ToolDefinition
                {
                    Name = "clear_auto_tags",
                    Description = "Xóa toàn bộ nhãn chữ đánh số tự động trên Layer MEP_AI_TAGS.",
                    ParametersSchema = new JObject
                    {
                        ["type"] = "object",
                        ["properties"] = new JObject()
                    }
                },
                new ToolDefinition
                {
                    Name = "draw_auto_legend",
                    Description = "Tự động vẽ Bảng chú giải ký hiệu thiết bị MEP/ELV (Auto-Legend) trực tiếp lên bản vẽ, có chèn Block ký hiệu thật tự căn tỷ lệ vừa ô, tên thiết bị tiếng Việt theo Mapping công ty, đơn vị tính, số lượng và tự Zoom tới bảng.",
                    ParametersSchema = new JObject
                    {
                        ["type"] = "object",
                        ["properties"] = new JObject
                        {
                            ["title"] = new JObject { ["type"] = "string", ["description"] = "Tiêu đề bảng Legend." },
                            ["scope"] = new JObject { ["type"] = "string", ["enum"] = new JArray("all", "selection") },
                            ["layer_filter"] = new JObject { ["type"] = "string" },
                            ["exclude_non_mep"] = new JObject { ["type"] = "boolean" },
                            ["origin_x"] = new JObject { ["type"] = "number" },
                            ["origin_y"] = new JObject { ["type"] = "number" }
                        }
                    }
                },
                new ToolDefinition
                {
                    Name = "list_block_mappings",
                    Description = "Xem danh sách quy tắc Mapping Block chuẩn công ty hiện tại (tên Block CAD -> tên thiết bị BOQ tiếng Việt, hệ thống, đơn vị, tiền tố Tag, loại cáp).",
                    ParametersSchema = new JObject
                    {
                        ["type"] = "object",
                        ["properties"] = new JObject()
                    }
                },
                new ToolDefinition
                {
                    Name = "save_block_mapping_rule",
                    Description = "Thêm hoặc cập nhật 1 quy tắc Mapping Block chuẩn công ty để lần sau bóc BOQ, vẽ Legend và Auto-Tag ra đúng tên thiết bị của công ty.",
                    ParametersSchema = new JObject
                    {
                        ["type"] = "object",
                        ["required"] = new JArray("block_pattern", "display_name", "system_group"),
                        ["properties"] = new JObject
                        {
                            ["block_pattern"] = new JObject { ["type"] = "string", ["description"] = "Tên hoặc từ khóa tên Block CAD (VD: CAM_DOME_01)." },
                            ["display_name"] = new JObject { ["type"] = "string", ["description"] = "Tên thiết bị tiếng Việt chuẩn BOQ (VD: Camera IP Dome 4MP)." },
                            ["system_group"] = new JObject { ["type"] = "string", ["description"] = "Hệ thống: CCTV, LAN/Wi-Fi, Báo cháy, Âm thanh PA, Chiếu sáng, Ổ cắm, Điện..." },
                            ["unit"] = new JObject { ["type"] = "string", ["description"] = "Đơn vị tính (Cái, Bộ, Tủ...)." },
                            ["tag_prefix"] = new JObject { ["type"] = "string", ["description"] = "Tiền tố đánh số Auto-Tag (VD: CAM, SD, AP)." },
                            ["default_cable"] = new JObject { ["type"] = "string", ["description"] = "Loại cáp mặc định (VD: Cat6 UTP)." }
                        }
                    }
                },
                new ToolDefinition
                {
                    Name = "run_qaqc_drawing_check",
                    Description = "Kiểm tra lỗi bản vẽ MEP/ELV (QA/QC): Block vẽ đè trùng vị trí, đặt nhầm Layer 0/Defpoints, Block trống Attribute, nét vẽ rác dài bằng 0, và khoanh tròn màu đỏ các vị trí lỗi.",
                    ParametersSchema = new JObject
                    {
                        ["type"] = "object",
                        ["properties"] = new JObject
                        {
                            ["duplicate_tolerance"] = new JObject { ["type"] = "number" },
                            ["check_wrong_layers"] = new JObject { ["type"] = "boolean" },
                            ["check_empty_attributes"] = new JObject { ["type"] = "boolean" },
                            ["check_zero_length"] = new JObject { ["type"] = "boolean" },
                            ["highlight_on_drawing"] = new JObject { ["type"] = "boolean" }
                        }
                    }
                },
                new ToolDefinition
                {
                    Name = "clear_qaqc_highlights",
                    Description = "Xóa toàn bộ vòng tròn và nhãn đánh dấu lỗi QA/QC trên Layer MEP_AI_QA_ISSUES.",
                    ParametersSchema = new JObject
                    {
                        ["type"] = "object",
                        ["properties"] = new JObject()
                    }
                },
                new ToolDefinition
                {
                    Name = "zoom_to_point",
                    Description = "Zoom màn hình AutoCAD tới tọa độ (X, Y) cụ thể.",
                    ParametersSchema = new JObject
                    {
                        ["type"] = "object",
                        ["required"] = new JArray("x", "y"),
                        ["properties"] = new JObject
                        {
                            ["x"] = new JObject { ["type"] = "number" },
                            ["y"] = new JObject { ["type"] = "number" },
                            ["view_size"] = new JObject { ["type"] = "number" }
                        }
                    }
                },
                new ToolDefinition
                {
                    Name = "start_device_array",
                    Description = "Khởi chạy lệnh tương tác Rải đèn/thiết bị theo phòng (MEPAI_ARRAY). Dùng khi kỹ sư muốn rải đèn, đầu báo, loa... theo lưới hàng x cột trong phòng. Người dùng sẽ tự chọn Block, khu vực và nhập thông số ở dòng lệnh AutoCAD.",
                    ParametersSchema = new JObject
                    {
                        ["type"] = "object",
                        ["properties"] = new JObject()
                    }
                },
                new ToolDefinition
                {
                    Name = "start_auto_wiring",
                    Description = "Khởi chạy lệnh tương tác Tự động nối dây thiết bị (MEPAI_WIRE) cho nhóm đèn, đầu báo cháy, loa PA, ổ cắm theo đường đi ngắn nhất (kiểu Cong, Vuông góc 90°, hoặc Thẳng).",
                    ParametersSchema = new JObject
                    {
                        ["type"] = "object",
                        ["properties"] = new JObject()
                    }
                },
                new ToolDefinition
                {
                    Name = "start_coverage_check",
                    Description = "Khởi chạy lệnh tương tác Kiểm tra vùng phủ / điểm mù (MEPAI_COVERAGE) cho Đầu báo cháy (5.5m), Wi-Fi AP (12m) hoặc hình quạt góc nhìn Camera (90°/15m).",
                    ParametersSchema = new JObject
                    {
                        ["type"] = "object",
                        ["properties"] = new JObject()
                    }
                },
                new ToolDefinition
                {
                    Name = "clear_coverage",
                    Description = "Xóa toàn bộ vùng phủ kiểm tra điểm mù trên Layer MEP_AI_COVERAGE.",
                    ParametersSchema = new JObject
                    {
                        ["type"] = "object",
                        ["properties"] = new JObject()
                    }
                },
                new ToolDefinition
                {
                    Name = "run_cad_diff",
                    Description = "So sánh bản vẽ hiện tại (Rev 2) với file bản vẽ cũ (Rev 1): mở hộp thoại chọn file .dwg cũ, tô màu Xanh (thêm mới), Đỏ (bị xóa), Vàng (dịch vị trí) và xuất file Excel (.xlsx) chênh lệch khối lượng phát sinh.",
                    ParametersSchema = new JObject
                    {
                        ["type"] = "object",
                        ["properties"] = new JObject
                        {
                            ["rev1_file_path"] = new JObject { ["type"] = "string", ["description"] = "Đường dẫn file .dwg cũ (để trống để tự mở hộp thoại chọn file)." }
                        }
                    }
                },
                new ToolDefinition
                {
                    Name = "clear_cad_diff",
                    Description = "Xóa toàn bộ vòng tròn và nhãn đánh dấu so sánh bản vẽ (MEP_AI_DIFF_*).",
                    ParametersSchema = new JObject { ["type"] = "object", ["properties"] = new JObject() }
                },
                new ToolDefinition
                {
                    Name = "start_batch_pdf",
                    Description = "Khởi chạy lệnh In PDF hàng loạt tự động (MEPAI_BATCHPDF) quét tất cả khung tên trong ModelSpace và xuất PDF.",
                    ParametersSchema = new JObject { ["type"] = "object", ["properties"] = new JObject() }
                },
                new ToolDefinition
                {
                    Name = "run_layer_cleanup",
                    Description = "Dọn & Chuẩn hóa Layer 1-click: gom các Block đang nằm nhầm Layer 0/Defpoints về đúng Layer hệ thống theo bảng Mapping công ty, xóa nét vẽ đè trùng (Overkill) và nét rác dài 0.",
                    ParametersSchema = new JObject { ["type"] = "object", ["properties"] = new JObject() }
                },
                new ToolDefinition
                {
                    Name = "calculate_load_schedule",
                    Description = "Tự lập Bảng phụ tải Tủ điện (Load Schedule - TCVN 9206) từ thiết bị trên bản vẽ hiện tại và xuất file Excel (.xlsx) có công thức công suất, Ks, dòng điện I_tt, đề xuất CB và tiết diện cáp.",
                    ParametersSchema = new JObject
                    {
                        ["type"] = "object",
                        ["properties"] = new JObject
                        {
                            ["scope"] = new JObject { ["type"] = "string", ["enum"] = new JArray("all", "selection") }
                        }
                    }
                },
                new ToolDefinition
                {
                    Name = "calculate_elv_sizing",
                    Description = "Tự tính cấu hình hệ thống ELV (CCTV băng thông & ổ cứng NVR lưu 30 ngày, số port & công suất Switch PoE +20%, Amply PA và UPS dự phòng) từ thiết bị trên mặt bằng và xuất Excel (.xlsx).",
                    ParametersSchema = new JObject
                    {
                        ["type"] = "object",
                        ["properties"] = new JObject
                        {
                            ["storage_days"] = new JObject { ["type"] = "integer", ["description"] = "Số ngày lưu trữ NVR (mặc định 30)." },
                            ["bitrate_mbps"] = new JObject { ["type"] = "number", ["description"] = "Bitrate mỗi Camera (Mbps, mặc định 4.0)." }
                        }
                    }
                },
                new ToolDefinition
                {
                    Name = "export_design_spec_docx",
                    Description = "Tự động xuất Thuyết minh Thiết kế kỹ thuật Word (.docx) đồng bộ toàn bộ số liệu BOQ, Bảng phụ tải Tủ điện và Cấu hình hệ ELV từ bản vẽ hiện tại.",
                    ParametersSchema = new JObject { ["type"] = "object", ["properties"] = new JObject() }
                },
                new ToolDefinition
                {
                    Name = "lookup_vietnam_standard",
                    Description = "Tra cứu nhanh Tiêu chuẩn / Quy chuẩn Việt Nam cho MEP/ELV: TCVN 5738 (Báo cháy), QCVN 06 (PCCC), TCVN 7114 (Độ rọi Lux), TCVN 9206/9207 (Điện), TCVN 10251 (Mạng LAN/ELV).",
                    ParametersSchema = new JObject
                    {
                        ["type"] = "object",
                        ["required"] = new JArray("query"),
                        ["properties"] = new JObject
                        {
                            ["query"] = new JObject { ["type"] = "string", ["description"] = "Từ khóa cần tra cứu (VD: TCVN 5738, độ rọi văn phòng, cáp Cat6, chọn dây ổ cắm)." }
                        }
                    }
                },
                new ToolDefinition
                {
                    Name = "draw_mep_schematic",
                    Description = "Vẽ sơ đồ nguyên lý hệ thống MEP/ELV (CCTV, LAN, Báo cháy, Âm thanh PA, Tủ điện...) trực tiếp lên bản vẽ AutoCAD và tự động Zoom vào sơ đồ.",
                    ParametersSchema = new JObject
                    {
                        ["type"] = "object",
                        ["required"] = new JArray("title", "system_name", "nodes"),
                        ["properties"] = new JObject
                        {
                            ["title"] = new JObject { ["type"] = "string" },
                            ["system_name"] = new JObject { ["type"] = "string" },
                            ["origin_x"] = new JObject { ["type"] = "number" },
                            ["origin_y"] = new JObject { ["type"] = "number" },
                            ["nodes"] = new JObject
                            {
                                ["type"] = "array",
                                ["items"] = new JObject
                                {
                                    ["type"] = "object",
                                    ["required"] = new JArray("id", "label", "level"),
                                    ["properties"] = new JObject
                                    {
                                        ["id"] = new JObject { ["type"] = "string" },
                                        ["label"] = new JObject { ["type"] = "string" },
                                        ["subtitle"] = new JObject { ["type"] = "string" },
                                        ["level"] = new JObject { ["type"] = "integer" },
                                        ["quantity"] = new JObject { ["type"] = "integer" }
                                    }
                                }
                            },
                            ["connections"] = new JObject
                            {
                                ["type"] = "array",
                                ["items"] = new JObject
                                {
                                    ["type"] = "object",
                                    ["required"] = new JArray("from_id", "to_id"),
                                    ["properties"] = new JObject
                                    {
                                        ["from_id"] = new JObject { ["type"] = "string" },
                                        ["to_id"] = new JObject { ["type"] = "string" },
                                        ["cable_label"] = new JObject { ["type"] = "string" }
                                    }
                                }
                            }
                        }
                    }
                },
                new ToolDefinition
                {
                    Name = "calculate_hvac_duct_size",
                    Description = "Tính kích thước ống gió HVAC (chữ nhật hoặc tròn), vận tốc thực tế, đường kính tương đương và tổn thất ma sát (Pa/m) theo lưu lượng CMH và vận tốc m/s.",
                    ParametersSchema = new JObject
                    {
                        ["type"] = "object",
                        ["properties"] = new JObject
                        {
                            ["airflow_cmh"] = new JObject { ["type"] = "number", ["description"] = "Lưu lượng gió (CMH / m³/h)." },
                            ["velocity_ms"] = new JObject { ["type"] = "number", ["description"] = "Vận tốc thiết kế (m/s), mặc định 6.0." },
                            ["is_round"] = new JObject { ["type"] = "boolean", ["description"] = "True cho ống tròn, False cho ống chữ nhật." },
                            ["fixed_height_mm"] = new JObject { ["type"] = "integer", ["description"] = "Chiều cao ống cố định (mm), 0 để tự chọn tối ưu." }
                        },
                        ["required"] = new JArray("airflow_cmh")
                    }
                },
                new ToolDefinition
                {
                    Name = "extract_drawing_list",
                    Description = "Quét khung tên trong bản vẽ hiện tại để tạo Danh mục Bản vẽ (Drawing List), xuất file Excel (.xlsx) và vẽ Bảng Mục lục trên CAD.",
                    ParametersSchema = new JObject
                    {
                        ["type"] = "object",
                        ["properties"] = new JObject
                        {
                            ["draw_table_on_cad"] = new JObject { ["type"] = "boolean", ["description"] = "True để vẽ luôn Bảng Danh mục trên ModelSpace." }
                        }
                    }
                },
                new ToolDefinition
                {
                    Name = "fix_vietnamese_fonts",
                    Description = "Chuyển mã lỗi font tiếng Việt 1-click (TCVN3 .VnArial/.VnTime & VNI → Unicode) cho toàn bộ DBText, MText và Attribute trên bản vẽ.",
                    ParametersSchema = new JObject
                    {
                        ["type"] = "object",
                        ["properties"] = new JObject()
                    }
                },
                new ToolDefinition
                {
                    Name = "generate_cost_estimate",
                    Description = "Lập Bảng Khái toán Dự toán MEP/ELV 1-click (Vật tư + Nhân công + VAT 10%) từ BOQ bản vẽ hiện tại và xuất Excel (.xlsx).",
                    ParametersSchema = new JObject
                    {
                        ["type"] = "object",
                        ["properties"] = new JObject
                        {
                            ["vat_percent"] = new JObject { ["type"] = "number", ["description"] = "Thuế VAT %, mặc định 10." }
                        }
                    }
                },
                new ToolDefinition
                {
                    Name = "check_mep_2d_clashes",
                    Description = "Kiểm tra nhanh Xung đột 2D giữa các thiết bị trần (đèn, sprinkler, miệng gió, đầu báo cháy) bị đè nhau hoặc quá sát (< 300mm).",
                    ParametersSchema = new JObject
                    {
                        ["type"] = "object",
                        ["properties"] = new JObject
                        {
                            ["min_clearance_mm"] = new JObject { ["type"] = "number", ["description"] = "Khoảng cách tối thiểu (mm), mặc định 300." }
                        }
                    }
                },
                new ToolDefinition
                {
                    Name = "run_fire_safety_audit",
                    Description = "Kiểm tra Hồ sơ Thẩm duyệt PCCC (QCVN 06 & TCVN 5738/7336): khoảng cách đầu báo cháy, Sprinkler, nút nhấn (≤45m), họng nước (≤60m) + xuất báo cáo Excel.",
                    ParametersSchema = new JObject
                    {
                        ["type"] = "object",
                        ["properties"] = new JObject()
                    }
                },
                new ToolDefinition
                {
                    Name = "detect_wall_sleeves",
                    Description = "Tự động phát hiện vị trí ống gió, ống PCCC, máng cáp cắt qua tường/dầm kiến trúc → đặt ký hiệu lỗ mở SL-01 và xuất Bảng Lỗ mở Excel.",
                    ParametersSchema = new JObject
                    {
                        ["type"] = "object",
                        ["properties"] = new JObject
                        {
                            ["default_size"] = new JObject { ["type"] = "string" },
                            ["default_bop"] = new JObject { ["type"] = "string" }
                        }
                    }
                }
            };
        }

        public async Task<string> ExecuteToolAsync(
            string toolName,
            JObject args,
            AppSettings settings,
            ToolActionArtifact artifactCollector = null)
        {
            args = args ?? new JObject();
            try
            {
                switch (toolName)
                {
                    case "get_drawing_overview":
                    {
                        var overview = await _dispatcher.RunOnMainThreadAsync(BoqService.GetDrawingOverview);
                        return JsonConvert.SerializeObject(overview);
                    }

                    case "extract_boq_and_count_devices":
                    {
                        var scope = args["scope"]?.ToString() ?? "all";
                        var layerFilter = args["layer_filter"]?.ToString() ?? "";
                        var blockFilter = args["block_filter"]?.ToString() ?? "";
                        var exportExcel = args["export_excel"]?.Value<bool>()
                                          ?? args["export_csv"]?.Value<bool>()
                                          ?? true;
                        var excludeNonMep = args["exclude_non_mep"]?.Value<bool>() ?? true;
                        var includeNested = args["include_nested_blocks"]?.Value<bool>() ?? true;

                        var boq = await _dispatcher.RunOnMainThreadAsync(doc =>
                            BoqService.ExtractBoq(doc, scope, layerFilter, blockFilter, exportExcel,
                                settings.DrawingUnitToMeters, excludeNonMep, includeNested));

                        if (artifactCollector != null)
                        {
                            if (!string.IsNullOrWhiteSpace(boq.ExportedExcelPath))
                                artifactCollector.ExportedExcelPath = boq.ExportedExcelPath;
                            artifactCollector.MappingFilePath = boq.MappingFilePath;
                        }

                        return JsonConvert.SerializeObject(boq);
                    }

                    case "auto_tag_devices":
                    {
                        var scope = args["scope"]?.ToString() ?? "all";
                        var blockFilter = args["block_filter"]?.ToString() ?? "";
                        var layerFilter = args["layer_filter"]?.ToString() ?? "";
                        var prefix = args["prefix"]?.ToString() ?? "";
                        var startNum = args["start_number"]?.Value<int>() ?? 1;
                        var padDigits = args["zero_pad_digits"]?.Value<int>() ?? 2;
                        var targetAttr = args["target_attribute_tag"]?.ToString() ?? "";
                        var textHeight = args["text_height"]?.Value<double>() ?? 200.0;

                        var res = await _dispatcher.RunOnMainThreadAsync(doc =>
                            AutoTagService.AutoTagDevices(doc, scope, blockFilter, layerFilter,
                                prefix, startNum, padDigits, targetAttr, textHeight, 500.0));
                        return JsonConvert.SerializeObject(res);
                    }

                    case "clear_auto_tags":
                    {
                        var removed = await _dispatcher.RunOnMainThreadAsync(AutoTagService.ClearAutoTags);
                        return JsonConvert.SerializeObject(new
                        {
                            success = true,
                            removedTags = removed,
                            message = $"Đã xóa {removed} nhãn Auto-Tag trên Layer {AutoTagService.TagLayerName}."
                        });
                    }

                    case "draw_auto_legend":
                    {
                        var title = args["title"]?.ToString() ?? "";
                        var scope = args["scope"]?.ToString() ?? "all";
                        var layerFilter = args["layer_filter"]?.ToString() ?? "";
                        var excludeNonMep = args["exclude_non_mep"]?.Value<bool>() ?? true;
                        var ox = args["origin_x"]?.Value<double>() ?? 0;
                        var oy = args["origin_y"]?.Value<double>() ?? 0;

                        var legendRes = await _dispatcher.RunOnMainThreadAsync(doc =>
                            LegendService.DrawAutoLegend(doc, title, scope, layerFilter, ox, oy, excludeNonMep));

                        if (artifactCollector != null)
                        {
                            artifactCollector.SchematicBounds = legendRes;
                        }

                        return JsonConvert.SerializeObject(legendRes);
                    }

                    case "list_block_mappings":
                    {
                        var cfg = BlockMappingService.Load();
                        if (artifactCollector != null)
                        {
                            artifactCollector.MappingFilePath = BlockMappingService.MappingFilePath;
                        }
                        return JsonConvert.SerializeObject(new
                        {
                            mappingFilePath = BlockMappingService.MappingFilePath,
                            companyName = cfg.CompanyName,
                            cableReservePercent = cfg.CableReservePercent,
                            totalRules = cfg.Rules.Count,
                            rules = cfg.Rules
                        });
                    }

                    case "save_block_mapping_rule":
                    {
                        var rule = new BlockMappingRule
                        {
                            BlockPattern = args["block_pattern"]?.ToString() ?? "",
                            DisplayName = args["display_name"]?.ToString() ?? "",
                            SystemGroup = args["system_group"]?.ToString() ?? "MEP/ELV",
                            Unit = args["unit"]?.ToString() ?? "Cái",
                            TagPrefix = args["tag_prefix"]?.ToString() ?? "",
                            DefaultCable = args["default_cable"]?.ToString() ?? ""
                        };
                        BlockMappingService.UpsertRule(rule);
                        if (artifactCollector != null)
                        {
                            artifactCollector.MappingFilePath = BlockMappingService.MappingFilePath;
                        }
                        return JsonConvert.SerializeObject(new
                        {
                            success = true,
                            savedRule = rule,
                            mappingFilePath = BlockMappingService.MappingFilePath
                        });
                    }

                    case "run_qaqc_drawing_check":
                    {
                        var tol = args["duplicate_tolerance"]?.Value<double>() ?? 5.0;
                        var checkWrong = args["check_wrong_layers"]?.Value<bool>() ?? true;
                        var checkEmpty = args["check_empty_attributes"]?.Value<bool>() ?? true;
                        var checkZero = args["check_zero_length"]?.Value<bool>() ?? true;
                        var highlight = args["highlight_on_drawing"]?.Value<bool>() ?? false;

                        var report = await _dispatcher.RunOnMainThreadAsync(doc =>
                            QaQcService.RunQaQcCheck(doc, tol, checkWrong, checkEmpty, checkZero, highlight));

                        if (artifactCollector != null && report.Issues != null && report.Issues.Count > 0)
                        {
                            artifactCollector.QaIssues = report.Issues;
                        }

                        return JsonConvert.SerializeObject(report);
                    }

                    case "clear_qaqc_highlights":
                    {
                        var removed = await _dispatcher.RunOnMainThreadAsync(QaQcService.ClearQaHighlights);
                        return JsonConvert.SerializeObject(new
                        {
                            success = true,
                            removedEntities = removed,
                            message = $"Đã xóa {removed} đối tượng đánh dấu lỗi trên Layer {QaQcService.HighlightLayerName}."
                        });
                    }

                    case "zoom_to_point":
                    {
                        var x = args["x"]?.Value<double>() ?? 0;
                        var y = args["y"]?.Value<double>() ?? 0;
                        var viewSize = args["view_size"]?.Value<double>() ?? 3000.0;
                        await _dispatcher.RunOnMainThreadAsync(doc =>
                        {
                            CadDispatcher.ZoomToPoint(doc, x, y, viewSize);
                            return true;
                        });
                        return JsonConvert.SerializeObject(new { success = true, zoomedTo = new { x, y } });
                    }

                    case "start_device_array":
                    {
                        await _dispatcher.RunOnMainThreadAsync(doc =>
                        {
                            try { Autodesk.AutoCAD.Internal.Utils.SetFocusToDwgView(); } catch { }
                            doc.SendStringToExecute("MEPAI_ARRAY ", true, false, false);
                            return true;
                        });
                        return JsonConvert.SerializeObject(new
                        {
                            success = true,
                            message = "Đã khởi chạy lệnh Rải đèn. Hướng dẫn người dùng làm theo 5 bước ở dòng lệnh: chọn Block mẫu -> khu vực (ChuNhat/Polyline) -> số cột, số hàng -> khoảng cách tâm đèn đến tường (Enter bỏ qua) -> khoảng cách giữa 2 đèn (Enter bỏ qua) -> xem trước và xác nhận."
                        });
                    }

                    case "start_auto_wiring":
                    {
                        await _dispatcher.RunOnMainThreadAsync(doc =>
                        {
                            try { Autodesk.AutoCAD.Internal.Utils.SetFocusToDwgView(); } catch { }
                            doc.SendStringToExecute("MEPAI_WIRE ", true, false, false);
                            return true;
                        });
                        return JsonConvert.SerializeObject(new
                        {
                            success = true,
                            message = "Đã khởi chạy lệnh Nối dây tự động (MEPAI_WIRE). Làm theo 3 bước ở dòng lệnh AutoCAD: chọn nhóm thiết bị -> chọn công tắc/tủ nguồn (Enter bỏ qua) -> chọn kiểu dây (Cong/VuongGoc/Thang) -> xem trước và xác nhận."
                        });
                    }

                    case "start_coverage_check":
                    {
                        await _dispatcher.RunOnMainThreadAsync(doc =>
                        {
                            try { Autodesk.AutoCAD.Internal.Utils.SetFocusToDwgView(); } catch { }
                            doc.SendStringToExecute("MEPAI_COVERAGE ", true, false, false);
                            return true;
                        });
                        return JsonConvert.SerializeObject(new
                        {
                            success = true,
                            message = "Đã khởi chạy lệnh Kiểm tra vùng phủ (MEPAI_COVERAGE). Chọn thiết bị -> chọn loại (BaoChay/WiFi/Camera/TuyChinh) -> nhập bán kính (và góc mở với Camera)."
                        });
                    }

                    case "clear_coverage":
                    {
                        var removed = await _dispatcher.RunOnMainThreadAsync(CoverageService.ClearCoverage);
                        return JsonConvert.SerializeObject(new
                        {
                            success = true,
                            removedEntities = removed,
                            message = $"Đã xóa {removed} vùng phủ trên Layer {CoverageService.CoverageLayerName}."
                        });
                    }

                    case "run_cad_diff":
                    {
                        var rev1Path = args["rev1_file_path"]?.ToString() ?? "";
                        var diff = await _dispatcher.RunOnMainThreadAsync(doc => CadDiffService.RunInteractiveDiff(doc, rev1Path));
                        if (diff == null)
                        {
                            return JsonConvert.SerializeObject(new { cancelled = true, message = "Người dùng đã hủy chọn file Rev 1." });
                        }
                        if (artifactCollector != null && !string.IsNullOrWhiteSpace(diff.ExportedExcelPath))
                        {
                            artifactCollector.ExportedExcelPath = diff.ExportedExcelPath;
                        }
                        return JsonConvert.SerializeObject(diff);
                    }

                    case "clear_cad_diff":
                    {
                        var removed = await _dispatcher.RunOnMainThreadAsync(CadDiffService.ClearDiffHighlights);
                        return JsonConvert.SerializeObject(new { success = true, removedEntities = removed });
                    }

                    case "start_batch_pdf":
                    {
                        await _dispatcher.RunOnMainThreadAsync(doc =>
                        {
                            try { Autodesk.AutoCAD.Internal.Utils.SetFocusToDwgView(); } catch { }
                            doc.SendStringToExecute("MEPAI_BATCHPDF ", true, false, false);
                            return true;
                        });
                        return JsonConvert.SerializeObject(new
                        {
                            success = true,
                            message = "Đã mở lệnh In PDF hàng loạt (MEPAI_BATCHPDF). Hãy chọn 1 khung tên mẫu và chọn khổ giấy (A3/A4/A1) ở dòng lệnh AutoCAD."
                        });
                    }

                    case "run_layer_cleanup":
                    {
                        var res = await _dispatcher.RunOnMainThreadAsync(doc => LayerCleanupService.RunCleanup(doc, 1.0));
                        return JsonConvert.SerializeObject(res);
                    }

                    case "calculate_load_schedule":
                    {
                        var scope = args["scope"]?.ToString() ?? "all";
                        var loadRep = await _dispatcher.RunOnMainThreadAsync(doc => EngineeringCalcService.CalculateLoadSchedule(doc, scope));
                        if (artifactCollector != null && !string.IsNullOrWhiteSpace(loadRep.ExportedExcelPath))
                        {
                            artifactCollector.ExportedExcelPath = loadRep.ExportedExcelPath;
                        }
                        return JsonConvert.SerializeObject(loadRep);
                    }

                    case "calculate_elv_sizing":
                    {
                        var days = args["storage_days"]?.Value<int>() ?? 30;
                        var br = args["bitrate_mbps"]?.Value<double>() ?? 4.0;
                        var elvRep = await _dispatcher.RunOnMainThreadAsync(doc => EngineeringCalcService.CalculateElvSizing(doc, days, br));
                        if (artifactCollector != null && !string.IsNullOrWhiteSpace(elvRep.ExportedExcelPath))
                        {
                            artifactCollector.ExportedExcelPath = elvRep.ExportedExcelPath;
                        }
                        return JsonConvert.SerializeObject(elvRep);
                    }

                    case "export_design_spec_docx":
                    {
                        var specRep = await _dispatcher.RunOnMainThreadAsync(DesignSpecService.GenerateDesignSpecDocx);
                        if (artifactCollector != null && !string.IsNullOrWhiteSpace(specRep.ExportedDocxPath))
                        {
                            artifactCollector.ExportedDocxPath = specRep.ExportedDocxPath;
                        }
                        return JsonConvert.SerializeObject(specRep);
                    }

                    case "lookup_vietnam_standard":
                    {
                        var query = args["query"]?.ToString() ?? "";
                        return JsonConvert.SerializeObject(TcvnKnowledgeService.Lookup(query));
                    }

                    case "calculate_hvac_duct_size":
                    {
                        double q = args["airflow_cmh"]?.Value<double>() ?? 2500;
                        double v = args["velocity_ms"]?.Value<double>() ?? 6.0;
                        bool isRound = args["is_round"]?.Value<bool>() ?? false;
                        int fixedH = args["fixed_height_mm"]?.Value<int>() ?? 0;
                        return JsonConvert.SerializeObject(HvacDuctService.Calculate(q, v, isRound, fixedH));
                    }

                    case "extract_drawing_list":
                    {
                        bool drawOnCad = args["draw_table_on_cad"]?.Value<bool>() ?? true;
                        var res = await _dispatcher.RunOnMainThreadAsync(doc =>
                            DrawingListService.ScanCurrentDrawingAndExport(doc, drawOnCad));
                        if (artifactCollector != null && !string.IsNullOrWhiteSpace(res.ExportedExcelPath))
                        {
                            artifactCollector.ExportedExcelPath = res.ExportedExcelPath;
                        }
                        return JsonConvert.SerializeObject(res);
                    }

                    case "fix_vietnamese_fonts":
                    {
                        var res = await _dispatcher.RunOnMainThreadAsync(FontConverterService.ConvertDrawingToUnicode);
                        return JsonConvert.SerializeObject(res);
                    }

                    case "generate_cost_estimate":
                    {
                        double vat = args["vat_percent"]?.Value<double>() ?? 10.0;
                        var res = await _dispatcher.RunOnMainThreadAsync(doc => CostEstimateService.GenerateCostEstimate(doc, vat));
                        if (artifactCollector != null && !string.IsNullOrWhiteSpace(res.ExportedExcelPath))
                            artifactCollector.ExportedExcelPath = res.ExportedExcelPath;
                        return JsonConvert.SerializeObject(res);
                    }

                    case "check_mep_2d_clashes":
                    {
                        double clr = args["min_clearance_mm"]?.Value<double>() ?? 300.0;
                        var res = await _dispatcher.RunOnMainThreadAsync(doc => MepClashService.DetectAndMarkClashes(doc, clr));
                        return JsonConvert.SerializeObject(res);
                    }

                    case "run_fire_safety_audit":
                    {
                        var res = await _dispatcher.RunOnMainThreadAsync(FireSafetyAuditService.RunAudit);
                        if (artifactCollector != null && !string.IsNullOrWhiteSpace(res.ExportedExcelPath))
                            artifactCollector.ExportedExcelPath = res.ExportedExcelPath;
                        return JsonConvert.SerializeObject(res);
                    }

                    case "detect_wall_sleeves":
                    {
                        string sz = args["default_size"]?.ToString() ?? "400x250";
                        string bop = args["default_bop"]?.ToString() ?? "+2.6m";
                        var res = await _dispatcher.RunOnMainThreadAsync(doc => SleeveOpeningService.DetectAndMarkOpenings(doc, sz, bop));
                        if (artifactCollector != null && !string.IsNullOrWhiteSpace(res.ExportedExcelPath))
                            artifactCollector.ExportedExcelPath = res.ExportedExcelPath;
                        return JsonConvert.SerializeObject(res);
                    }

                    case "draw_mep_schematic":
                    {
                        var req = new SchematicRequest
                        {
                            Title = args["title"]?.ToString() ?? "SO DO NGUYEN LY MEP/ELV",
                            SystemName = args["system_name"]?.ToString() ?? "ELV",
                            OriginX = args["origin_x"]?.Value<double>() ?? 0,
                            OriginY = args["origin_y"]?.Value<double>() ?? 0
                        };

                        if (args["nodes"] is JArray nodesArr)
                        {
                            foreach (var n in nodesArr)
                            {
                                req.Nodes.Add(new SchematicNodeSpec
                                {
                                    Id = n["id"]?.ToString() ?? Guid.NewGuid().ToString("N"),
                                    Label = n["label"]?.ToString() ?? "Thiet bi",
                                    Subtitle = n["subtitle"]?.ToString() ?? "",
                                    Level = n["level"]?.Value<int>() ?? 0,
                                    Quantity = n["quantity"]?.Value<int>() ?? 1
                                });
                            }
                        }

                        if (args["connections"] is JArray connArr)
                        {
                            foreach (var c in connArr)
                            {
                                req.Connections.Add(new SchematicConnectionSpec
                                {
                                    FromId = c["from_id"]?.ToString() ?? "",
                                    ToId = c["to_id"]?.ToString() ?? "",
                                    CableLabel = c["cable_label"]?.ToString() ?? ""
                                });
                            }
                        }

                        var drawResult = await _dispatcher.RunOnMainThreadAsync(doc =>
                            SchematicService.DrawSchematic(doc, req));

                        if (artifactCollector != null)
                        {
                            artifactCollector.SchematicBounds = drawResult;
                        }

                        return JsonConvert.SerializeObject(drawResult);
                    }

                    default:
                        return JsonConvert.SerializeObject(new { error = $"Không tìm thấy công cụ '{toolName}'." });
                }
            }
            catch (Exception ex)
            {
                return JsonConvert.SerializeObject(new { error = ex.Message });
            }
        }

        public Task ZoomToIssueAsync(QaIssueItem issue)
        {
            return _dispatcher.RunOnMainThreadAsync(doc =>
            {
                CadDispatcher.ZoomToPoint(doc, issue.X, issue.Y, 2500.0);
                return true;
            });
        }

        public Task ZoomToSchematicAsync(SchematicDrawResult bounds)
        {
            return _dispatcher.RunOnMainThreadAsync(doc =>
            {
                CadDispatcher.ZoomToWindow(
                    doc,
                    new Point3d(bounds.MinX, bounds.MinY, 0),
                    new Point3d(bounds.MaxX, bounds.MaxY, 0),
                    1.12);
                return true;
            });
        }
    }
}
