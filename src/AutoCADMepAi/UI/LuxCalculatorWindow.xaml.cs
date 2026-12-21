using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;

namespace AutoCADMepAi.UI
{
    public partial class LuxCalculatorWindow : Window
    {
        public int RecommendedCols { get; private set; } = 3;
        public int RecommendedRows { get; private set; } = 2;
        public bool LaunchArrayRequested { get; private set; }

        public LuxCalculatorWindow()
        {
            InitializeComponent();
            Recalculate();
        }

        private void Inputs_Changed(object sender, EventArgs e)
        {
            if (!IsLoaded) return;
            Recalculate();
        }

        private void Recalculate()
        {
            if (RoomTypeCombo?.SelectedItem is ComboBoxItem item &&
                double.TryParse(item.Tag?.ToString(), NumberStyles.Any, CultureInfo.InvariantCulture, out var targetLux) &&
                TryParsePos(LengthBox?.Text, out var len) &&
                TryParsePos(WidthBox?.Text, out var wid) &&
                TryParsePos(LumenBox?.Text, out var lm) &&
                TryParsePos(UfBox?.Text, out var uf) &&
                TryParsePos(MfBox?.Text, out var mf))
            {
                double area = len * wid;
                double rawCount = (targetLux * area) / (lm * uf * mf);
                int minCount = Math.Max(1, (int)Math.Ceiling(rawCount));

                // Chọn lưới Cột x Hàng cân đối theo tỷ lệ dài/rộng phòng
                double aspect = len / wid;
                int bestCols = 1, bestRows = minCount;
                double bestScore = double.MaxValue;

                for (int c = 1; c <= Math.Max(minCount, 20); c++)
                {
                    int r = (int)Math.Ceiling((double)minCount / c);
                    double gridAspect = (double)c / r;
                    double extra = (c * r - minCount) * 0.35;
                    double score = Math.Abs(gridAspect - aspect) + extra;
                    if (score < bestScore)
                    {
                        bestScore = score;
                        bestCols = c;
                        bestRows = r;
                    }
                }

                RecommendedCols = bestCols;
                RecommendedRows = bestRows;
                int totalLamps = bestCols * bestRows;
                double actualLux = (totalLamps * lm * uf * mf) / area;

                ResultSummaryText.Text =
                    $"• Diện tích phòng: {area:0.#} m²  |  Yêu cầu: {targetLux:0} Lux\n" +
                    $"• Số đèn tối thiểu: {minCount} bộ\n" +
                    $"• Lưới đề xuất: {bestCols} Cột × {bestRows} Hàng = {totalLamps} bộ đèn\n" +
                    $"• Độ rọi thực tế đạt được: ~{actualLux:0} Lux (Đạt chuẩn TCVN 7114)";
            }
            else if (ResultSummaryText != null)
            {
                ResultSummaryText.Text = "Hãy nhập các thông số dương hợp lệ (dùng dấu chấm cho số thập phân, VD: 8.5).";
            }
        }

        private static bool TryParsePos(string s, out double val)
        {
            return double.TryParse((s ?? "").Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out val) && val > 0;
        }

        private void ApplyArray_Click(object sender, RoutedEventArgs e)
        {
            LaunchArrayRequested = true;
            DialogResult = true;
            Close();
        }

        private void Close_Click(object sender, RoutedEventArgs e)
        {
            LaunchArrayRequested = false;
            Close();
        }
    }
}
