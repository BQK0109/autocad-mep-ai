using System.Collections.Generic;

namespace AutoCADMepAi.Models
{
    public class BlockCountItem
    {
        public string BlockName { get; set; }
        public string DisplayName { get; set; }
        public string SystemGroup { get; set; }
        public string Unit { get; set; } = "Cái";
        public string DefaultCable { get; set; }
        public string Layer { get; set; }
        public int Count { get; set; }
        public Dictionary<string, string> SampleAttributes { get; set; } = new Dictionary<string, string>();
    }

    public class LinearLengthItem
    {
        public string Layer { get; set; }
        public int SegmentCount { get; set; }
        public double TotalDrawingUnits { get; set; }
        public double TotalMeters { get; set; }
    }

    public class BoqSummaryResult
    {
        public string DrawingName { get; set; }
        public string Scope { get; set; }
        public double UnitToMeters { get; set; }
        public int TotalBlocks { get; set; }
        public List<BlockCountItem> Blocks { get; set; } = new List<BlockCountItem>();
        public List<LinearLengthItem> LinearLengths { get; set; } = new List<LinearLengthItem>();
        public string ExportedExcelPath { get; set; }
        public string ExportedCsvPath { get; set; }
        public string MappingFilePath { get; set; }
    }

    public class QaIssueItem
    {
        public string Severity { get; set; } // "ERROR", "WARNING"
        public string Category { get; set; } // "DUPLICATE_BLOCK", "WRONG_LAYER", "EMPTY_ATTRIBUTE", "ZERO_LENGTH"
        public string Handle { get; set; }
        public string Layer { get; set; }
        public string EntityName { get; set; }
        public double X { get; set; }
        public double Y { get; set; }
        public string Message { get; set; }
    }

    public class QaReportResult
    {
        public string DrawingName { get; set; }
        public int TotalCheckedEntities { get; set; }
        public int TotalIssues { get; set; }
        public Dictionary<string, int> SummaryByCategory { get; set; } = new Dictionary<string, int>();
        public List<QaIssueItem> Issues { get; set; } = new List<QaIssueItem>();
        public bool HighlightedOnDrawing { get; set; }
        public string HighlightLayer { get; set; }
    }

    public class SchematicNodeSpec
    {
        public string Id { get; set; }
        public string Label { get; set; }
        public string Subtitle { get; set; }
        public int Level { get; set; } // 0 = Trung tâm (NVR/Tủ chính), 1 = Trung gian (Switch/Tủ tầng), 2 = Thiết bị cuối (Camera/Đầu báo/Đèn)
        public int Quantity { get; set; } = 1;
    }

    public class SchematicConnectionSpec
    {
        public string FromId { get; set; }
        public string ToId { get; set; }
        public string CableLabel { get; set; }
    }

    public class SchematicRequest
    {
        public string Title { get; set; }
        public string SystemName { get; set; } // CCTV, LAN, FIRE_ALARM, PA, ELECTRICAL
        public double OriginX { get; set; } = 0;
        public double OriginY { get; set; } = 0;
        public List<SchematicNodeSpec> Nodes { get; set; } = new List<SchematicNodeSpec>();
        public List<SchematicConnectionSpec> Connections { get; set; } = new List<SchematicConnectionSpec>();
    }
}
