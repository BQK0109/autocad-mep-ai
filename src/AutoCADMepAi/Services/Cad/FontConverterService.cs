using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;

namespace AutoCADMepAi.Services.Cad
{
    public class FontConvertReport
    {
        public int ConvertedDbTexts { get; set; }
        public int ConvertedMTexts { get; set; }
        public int ConvertedAttributes { get; set; }
        public int UpdatedTextStyles { get; set; }
        public int TotalConverted => ConvertedDbTexts + ConvertedMTexts + ConvertedAttributes;
    }

    /// <summary>
    /// Chuyển mã lỗi font tiếng Việt 1-click (TCVN3 .VnArial/.VnTime & VNI-Windows → Unicode)
    /// cho toàn bộ DBText, MText và AttributeReference trên bản vẽ AutoCAD.
    /// </summary>
    public static class FontConverterService
    {
        // Bảng ánh xạ đầy đủ TCVN3 (ABC) -> Unicode
        private static readonly Dictionary<char, char> Tcvn3Map = new Dictionary<char, char>
        {
            ['¸'] = 'á', ['µ'] = 'à', ['¶'] = 'ả', ['·'] = 'ã', ['¹'] = 'ạ',
            ['¨'] = 'ă', ['¾'] = 'ắ', ['»'] = 'ằ', ['¼'] = 'ẳ', ['½'] = 'ẵ', ['Æ'] = 'ặ',
            ['©'] = 'â', ['Ê'] = 'ấ', ['Ç'] = 'ầ', ['È'] = 'ẩ', ['É'] = 'ẫ', ['Ë'] = 'ậ',
            ['®'] = 'đ',
            ['Ð'] = 'é', ['Ì'] = 'è', ['Î'] = 'ẻ', ['Ï'] = 'ẽ', ['Ñ'] = 'ẹ',
            ['ª'] = 'ê', ['Õ'] = 'ế', ['Ò'] = 'ề', ['Ó'] = 'ể', ['Ô'] = 'ễ', ['Ö'] = 'ệ',
            ['Ý'] = 'í', ['×'] = 'ì', ['Ø'] = 'ỉ', ['Ü'] = 'ĩ', ['Þ'] = 'ị',
            ['ã'] = 'ó', ['ß'] = 'ò', ['á'] = 'ỏ', ['â'] = 'õ', ['ä'] = 'ọ',
            ['«'] = 'ô', ['è'] = 'ố', ['å'] = 'ồ', ['æ'] = 'ổ', ['ç'] = 'ỗ', ['é'] = 'ộ',
            ['¬'] = 'ơ', ['í'] = 'ớ', ['ê'] = 'ờ', ['ë'] = 'ở', ['ì'] = 'ỡ', ['î'] = 'ợ',
            ['ó'] = 'ú', ['ï'] = 'ù', ['ñ'] = 'ủ', ['ò'] = 'ũ', ['ô'] = 'ụ',
            ['­'] = 'ư', ['ø'] = 'ứ', ['õ'] = 'ừ', ['ö'] = 'ử', ['÷'] = 'ữ', ['ù'] = 'ự',
            ['ý'] = 'ý', ['ú'] = 'ỳ', ['û'] = 'ỷ', ['ü'] = 'ỹ', ['þ'] = 'ỵ',
            // Chữ hoa TCVN3 (chữ cái cơ bản có dấu mũ/móc)
            ['¡'] = 'Ă', ['¢'] = 'Â', ['§'] = 'Đ', ['£'] = 'Ê', ['¤'] = 'Ô', ['¥'] = 'Ơ', ['¦'] = 'Ư'
        };

        // Bảng ánh xạ VNI-Windows (cặp 2 ký tự trước, đơn ký tự sau) -> Unicode
        private static readonly (string Vni, string Uni)[] VniPairs =
        {
            // Thường
            ("aù", "á"), ("aø", "à"), ("aû", "ả"), ("aõ", "ã"), ("aï", "ạ"),
            ("aê", "ă"), ("aé", "ắ"), ("aè", "ằ"), ("aú", "ẳ"), ("aü", "ẵ"), ("aë", "ặ"),
            ("aâ", "â"), ("aá", "ấ"), ("aà", "ầ"), ("aå", "ẩ"), ("aã", "ẫ"), ("aä", "ậ"),
            ("eù", "é"), ("eø", "è"), ("eû", "ẻ"), ("eõ", "ẽ"), ("eï", "ẹ"),
            ("eâ", "ê"), ("eá", "ế"), ("eà", "ề"), ("eå", "ể"), ("eã", "ễ"), ("eä", "ệ"),
            ("où", "ó"), ("oø", "ò"), ("oû", "ỏ"), ("oõ", "õ"), ("oï", "ọ"),
            ("oâ", "ô"), ("oá", "ố"), ("oà", "ồ"), ("oå", "ổ"), ("oã", "ỗ"), ("oä", "ộ"),
            ("oô", "ơ"), ("ôù", "ớ"), ("ôø", "ờ"), ("ôû", "ở"), ("ôõ", "ỡ"), ("ôï", "ợ"),
            ("uù", "ú"), ("uø", "ù"), ("uû", "ủ"), ("uõ", "ũ"), ("uï", "ụ"),
            ("uô", "ư"), ("öù", "ứ"), ("öø", "ừ"), ("öû", "ử"), ("öõ", "ữ"), ("öï", "ự"),
            ("yù", "ý"), ("yø", "ỳ"), ("yû", "ỷ"), ("yõ", "ỹ"), ("î", "ỵ"),
            // Hoa
            ("AÙ", "Á"), ("AØ", "À"), ("AÛ", "Ả"), ("AÕ", "Ã"), ("AÏ", "Ạ"),
            ("AÊ", "Ă"), ("AÉ", "Ắ"), ("AÈ", "Ằ"), ("AÚ", "Ẳ"), ("AÜ", "Ẵ"), ("AË", "Ặ"),
            ("AÂ", "Â"), ("AÁ", "Ấ"), ("AÀ", "Ầ"), ("AÅ", "Ẩ"), ("AÃ", "Ẫ"), ("AÄ", "Ậ"),
            ("EÙ", "É"), ("EØ", "È"), ("EÛ", "Ẻ"), ("EÕ", "Ẽ"), ("EÏ", "Ẹ"),
            ("EÂ", "Ê"), ("EÁ", "Ế"), ("EÀ", "Ề"), ("EÅ", "Ể"), ("EÃ", "Ễ"), ("EÄ", "Ệ"),
            ("OÙ", "Ó"), ("OØ", "Ò"), ("OÛ", "Ỏ"), ("OÕ", "Õ"), ("OÏ", "Ọ"),
            ("OÂ", "Ô"), ("OÁ", "Ố"), ("OÀ", "Ồ"), ("OÅ", "Ổ"), ("OÃ", "Ỗ"), ("OÄ", "Ộ"),
            ("ÔÙ", "Ớ"), ("ÔØ", "Ờ"), ("ÔÛ", "Ở"), ("ÔÕ", "Ỡ"), ("ÔÏ", "Ợ"),
            ("UÙ", "Ú"), ("UØ", "Ù"), ("UÛ", "Ủ"), ("UÕ", "Ũ"), ("UÏ", "Ụ"),
            ("ÖÙ", "Ứ"), ("ÖØ", "Ừ"), ("ÖÛ", "Ử"), ("ÖÕ", "Ữ"), ("ÖÏ", "Ự"),
            ("YÙ", "Ý"), ("YØ", "Ỳ"), ("YÛ", "Ỷ"), ("YÕ", "Ỹ"), ("Î", "Ỵ"),
            // Đơn ký tự VNI
            ("ñ", "đ"), ("Ñ", "Đ"),
            ("í", "í"), ("ì", "ì"), ("æ", "ỉ"), ("ó", "ĩ"), ("ò", "ị"),
            ("Í", "Í"), ("Ì", "Ì"), ("Æ", "Ỉ"), ("Ó", "Ĩ"), ("Ò", "Ị"),
            ("ô", "ơ"), ("Ô", "Ơ"), ("ö", "ư"), ("Ö", "Ư")
        };

        private static readonly Regex MTextFontOverrideRegex =
            new Regex(@"\\f([^|;]+)\|([^;]*);", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        public static FontConvertReport ConvertDrawingToUnicode(Document doc)
        {
            var report = new FontConvertReport();
            if (doc == null) return report;

            var db = doc.Database;
            var styleEncodings = new Dictionary<ObjectId, string>();

            using (doc.LockDocument())
            using (var tr = db.TransactionManager.StartTransaction())
            {
                // 1. Quét TextStyleTable để nhận diện style dùng font TCVN3 (.Vn*) hoặc VNI (VNI-*)
                var tst = (TextStyleTable)tr.GetObject(db.TextStyleTableId, OpenMode.ForRead);
                foreach (ObjectId tsId in tst)
                {
                    var tsr = tr.GetObject(tsId, OpenMode.ForRead) as TextStyleTableRecord;
                    if (tsr == null) continue;

                    string enc = DetectEncodingFromFontName(tsr.FileName, tsr.Font.TypeFace, tsr.Name);
                    if (!string.IsNullOrEmpty(enc))
                    {
                        styleEncodings[tsId] = enc;
                        tsr.UpgradeOpen();
                        tsr.Font = new Autodesk.AutoCAD.GraphicsInterface.FontDescriptor("Arial", tsr.Font.Bold, tsr.Font.Italic, 0, 0);
                        report.UpdatedTextStyles++;
                    }
                }

                // 2. Quét toàn bộ ModelSpace và PaperSpace
                var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
                foreach (ObjectId btrId in bt)
                {
                    var btr = tr.GetObject(btrId, OpenMode.ForRead) as BlockTableRecord;
                    if (btr == null || !btr.IsLayout) continue;

                    foreach (ObjectId entId in btr)
                    {
                        var ent = tr.GetObject(entId, OpenMode.ForRead);

                        if (ent is DBText dbt && !string.IsNullOrEmpty(dbt.TextString))
                        {
                            string enc = styleEncodings.TryGetValue(dbt.TextStyleId, out var se)
                                ? se
                                : DetectEncodingHeuristic(dbt.TextString);

                            if (!string.IsNullOrEmpty(enc))
                            {
                                string converted = ConvertString(dbt.TextString, enc);
                                if (converted != dbt.TextString)
                                {
                                    dbt.UpgradeOpen();
                                    dbt.TextString = converted;
                                    report.ConvertedDbTexts++;
                                }
                            }
                        }
                        else if (ent is MText mt && !string.IsNullOrEmpty(mt.Contents))
                        {
                            string enc = DetectEncodingFromMTextOverride(mt.Contents);
                            if (string.IsNullOrEmpty(enc) && styleEncodings.TryGetValue(mt.TextStyleId, out var se))
                                enc = se;
                            if (string.IsNullOrEmpty(enc))
                                enc = DetectEncodingHeuristic(mt.Text);

                            if (!string.IsNullOrEmpty(enc))
                            {
                                string converted = ConvertMTextContents(mt.Contents, enc);
                                if (converted != mt.Contents)
                                {
                                    mt.UpgradeOpen();
                                    mt.Contents = converted;
                                    report.ConvertedMTexts++;
                                }
                            }
                        }
                        else if (ent is BlockReference br && br.AttributeCollection.Count > 0)
                        {
                            foreach (ObjectId attId in br.AttributeCollection)
                            {
                                var att = tr.GetObject(attId, OpenMode.ForRead) as AttributeReference;
                                if (att == null || string.IsNullOrEmpty(att.TextString)) continue;

                                string enc = styleEncodings.TryGetValue(att.TextStyleId, out var se)
                                    ? se
                                    : DetectEncodingHeuristic(att.TextString);

                                if (!string.IsNullOrEmpty(enc))
                                {
                                    string converted = ConvertString(att.TextString, enc);
                                    if (converted != att.TextString)
                                    {
                                        att.UpgradeOpen();
                                        att.TextString = converted;
                                        report.ConvertedAttributes++;
                                    }
                                }
                            }
                        }
                    }
                }

                tr.Commit();
            }

            doc.Editor.WriteMessage(
                $"\n[PolaMEP] CHUYỂN MÃ FONT TIẾNG VIỆT (TCVN3 / VNI → UNICODE) HOÀN TẤT:" +
                $"\n  • Đã chuyển: {report.ConvertedDbTexts} DBText | {report.ConvertedMTexts} MText | {report.ConvertedAttributes} Attribute" +
                $"\n  • Đã chuẩn hóa sang font Arial Unicode: {report.UpdatedTextStyles} TextStyle" +
                $"\n  • Tổng cộng: {report.TotalConverted} đối tượng chữ. (Nhấn Ctrl+Z nếu muốn hoàn tác)\n");

            return report;
        }

        private static string DetectEncodingFromFontName(string fileName, string typeFace, string styleName)
        {
            string combined = $"{fileName} {typeFace} {styleName}".ToLowerInvariant();
            if (combined.Contains(".vn") || combined.Contains("vntime") || combined.Contains("vnarial") ||
                combined.Contains("tcvn") || combined.Contains("vnavant") || combined.Contains("vnhelve") ||
                combined.Contains("vnsimli"))
                return "TCVN3";
            if (combined.Contains("vni-") || combined.Contains("vni_") || combined.Contains("vni ") ||
                combined.StartsWith("vni"))
                return "VNI";
            return null;
        }

        private static string DetectEncodingFromMTextOverride(string contents)
        {
            var m = MTextFontOverrideRegex.Match(contents);
            if (!m.Success) return null;
            return DetectEncodingFromFontName(m.Groups[1].Value, "", "");
        }

        private static string DetectEncodingHeuristic(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return null;

            // Nếu đã có ký tự Unicode tiếng Việt chuẩn (> 0x0100) thì bỏ qua
            foreach (char c in text)
            {
                if (c >= '\u0102' && c <= '\u1EF9') return null;
            }

            // Kiểm tra dấu hiệu VNI rõ ràng (cặp ký tự đặc trưng)
            if (text.Contains("aù") || text.Contains("aø") || text.Contains("aâ") || text.Contains("eâ") ||
                text.Contains("oâ") || text.Contains("oô") || text.Contains("uô") || text.Contains("ñ") ||
                text.Contains("Ñ") || text.Contains("aê") || text.Contains("eù") || text.Contains("où"))
                return "VNI";

            // Kiểm tra dấu hiệu TCVN3 đặc trưng
            int tcvnHits = 0;
            foreach (char c in text)
            {
                if (c == '¸' || c == 'µ' || c == '¶' || c == '·' || c == '¹' ||
                    c == '¨' || c == '©' || c == 'ª' || c == '«' || c == '¬' || c == '®' ||
                    c == 'Ê' || c == 'Ç' || c == 'Ð' || c == 'Õ' || c == 'Ò' || c == 'ã' ||
                    c == 'è' || c == 'å' || c == 'í' || c == 'ê' || c == 'ó' || c == 'ø' ||
                    c == '¡' || c == '¢' || c == '£' || c == '¤' || c == '§')
                {
                    tcvnHits++;
                }
            }
            if (tcvnHits >= 1) return "TCVN3";

            return null;
        }

        public static string ConvertString(string input, string encoding)
        {
            if (string.IsNullOrEmpty(input)) return input;
            if (encoding == "TCVN3") return ConvertTcvn3(input);
            if (encoding == "VNI") return ConvertVni(input);
            return input;
        }

        private static string ConvertMTextContents(string contents, string encoding)
        {
            // Thay thế font override \f.VnArial|...; -> \fArial|...;
            string cleaned = MTextFontOverrideRegex.Replace(contents, m =>
            {
                var fontName = m.Groups[1].Value;
                if (!string.IsNullOrEmpty(DetectEncodingFromFontName(fontName, "", "")))
                {
                    return $"\\fArial|{m.Groups[2].Value};";
                }
                return m.Value;
            });

            // Chỉ chuyển phần text thực, giữ nguyên mã điều khiển MText (\P, \H..., \C..., \f...;, \W...)
            var sb = new StringBuilder(cleaned.Length);
            int i = 0;
            while (i < cleaned.Length)
            {
                if (cleaned[i] == '\\' && i + 1 < cleaned.Length)
                {
                    char next = cleaned[i + 1];
                    if (next == 'P' || next == '~' || next == '{' || next == '}' || next == '\\' ||
                        next == 'L' || next == 'l' || next == 'O' || next == 'o')
                    {
                        sb.Append(cleaned, i, 2);
                        i += 2;
                        continue;
                    }
                    int semi = cleaned.IndexOf(';', i);
                    if (semi > i)
                    {
                        sb.Append(cleaned, i, semi - i + 1);
                        i = semi + 1;
                        continue;
                    }
                }

                // Gom đoạn text thường cho tới ký tự đặc biệt tiếp theo
                int start = i;
                while (i < cleaned.Length && cleaned[i] != '\\' && cleaned[i] != '{' && cleaned[i] != '}')
                    i++;

                if (i > start)
                {
                    sb.Append(ConvertString(cleaned.Substring(start, i - start), encoding));
                }
                else
                {
                    sb.Append(cleaned[i]);
                    i++;
                }
            }

            return sb.ToString();
        }

        private static string ConvertTcvn3(string text)
        {
            var sb = new StringBuilder(text.Length);
            foreach (char c in text)
            {
                sb.Append(Tcvn3Map.TryGetValue(c, out char mapped) ? mapped : c);
            }
            return sb.ToString();
        }

        private static string ConvertVni(string text)
        {
            string result = text;
            foreach (var (vni, uni) in VniPairs)
            {
                if (result.Contains(vni))
                {
                    result = result.Replace(vni, uni);
                }
            }
            return result;
        }
    }
}
