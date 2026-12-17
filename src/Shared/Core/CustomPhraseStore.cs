using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace RimeWeaselSuite
{
    public sealed class CustomPhraseEntry
    {
        public string Text = "";
        public string Code = "";
        public int Weight = 1;
        public bool HasExplicitWeight = false;
        public List<string> LeadingComments = new List<string>();

        public CustomPhraseEntry Clone()
        {
            var copy = new CustomPhraseEntry
            {
                Text = Text ?? "",
                Code = Code ?? "",
                Weight = Weight,
                HasExplicitWeight = HasExplicitWeight
            };
            if (LeadingComments != null)
            {
                copy.LeadingComments.AddRange(LeadingComments);
            }
            return copy;
        }
    }

    public sealed class CustomPhraseDocument
    {
        public List<string> HeaderLines = new List<string>();
        public List<CustomPhraseEntry> Entries = new List<CustomPhraseEntry>();
        public List<string> FooterLines = new List<string>();

        public CustomPhraseDocument Clone()
        {
            var copy = new CustomPhraseDocument();
            if (HeaderLines != null) copy.HeaderLines.AddRange(HeaderLines);
            if (Entries != null)
            {
                for (int i = 0; i < Entries.Count; i++)
                {
                    if (Entries[i] != null) copy.Entries.Add(Entries[i].Clone());
                }
            }
            if (FooterLines != null) copy.FooterLines.AddRange(FooterLines);
            return copy;
        }
    }

    public static class CustomPhraseStore
    {
        private static readonly Encoding Utf8NoBom = new UTF8Encoding(false);

        public static string SanitizeField(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return "";
            string clean = raw.Replace("\r", "").Replace("\n", "").Replace("\t", "");
            return clean.Trim();
        }

        public static int WeightToRankIndex(int weight)
        {
            if (weight >= 90) return 0; // 置顶
            if (weight >= 5) return 1;  // 靠前
            return 2;                   // 普通
        }

        public static int RankIndexToWeight(int rankIndex)
        {
            if (rankIndex == 0) return 100;
            if (rankIndex == 1) return 10;
            return 1;
        }

        public static string RankIndexToLabel(int rankIndex)
        {
            if (rankIndex == 0) return "置顶";
            if (rankIndex == 1) return "靠前";
            return "普通";
        }

        public static List<string> CreateDefaultHeaderLines()
        {
            return new List<string>
            {
                "# Rime table",
                "# coding: utf-8",
                "#@/db_name\tcustom_phrase.txt",
                "#@/db_type\ttabledb",
                "#",
                "# Rime 自定义短语文件 (custom_phrase.txt)",
                "# 格式：短语文本<Tab>编码<Tab>权重（每行一条，修改后需点击「重新部署」）",
                "# 示例：",
                "# yourname@example.com\tyx\t99",
                "# 13800138000\tsj\t99",
                "# 北京市朝阳区某某路\tdz\t99"
            };
        }

        public static CustomPhraseDocument Load(string userDataDir)
        {
            var doc = new CustomPhraseDocument();
            if (string.IsNullOrWhiteSpace(userDataDir))
            {
                doc.HeaderLines = CreateDefaultHeaderLines();
                return doc;
            }

            string path = Path.Combine(userDataDir, "custom_phrase.txt");
            if (!File.Exists(path))
            {
                doc.HeaderLines = CreateDefaultHeaderLines();
                return doc;
            }

            string raw = File.ReadAllText(path, Encoding.UTF8);
            string[] lines = raw.Split(new[] { "\r\n", "\n", "\r" }, StringSplitOptions.None);

            // File.ReadAllLines strips the single trailing newline, whereas Split adds a phantom "" at EOF.
            int effectiveLen = lines.Length;
            if (effectiveLen > 0 && lines[effectiveLen - 1].Length == 0)
            {
                effectiveLen--;
            }

            bool seenData = false;
            var pendingComments = new List<string>();

            for (int i = 0; i < effectiveLen; i++)
            {
                string line = lines[i];
                string trimmedStart = line.TrimStart();
                bool isCommentOrBlank = (trimmedStart.Length == 0 || trimmedStart[0] == '#');

                if (isCommentOrBlank)
                {
                    if (!seenData)
                    {
                        doc.HeaderLines.Add(line);
                    }
                    else
                    {
                        pendingComments.Add(line);
                    }
                    continue;
                }

                string[] parts = line.Split('\t');
                if (parts.Length >= 2)
                {
                    string text = SanitizeField(parts[0]);
                    string code = SanitizeField(parts[1]);
                    if (!string.IsNullOrEmpty(text) && !string.IsNullOrEmpty(code))
                    {
                        seenData = true;
                        int w = 1;
                        bool hasW = false;
                        if (parts.Length >= 3)
                        {
                            int parsed;
                            if (int.TryParse(parts[2].Trim(), out parsed) && parsed >= 0)
                            {
                                w = parsed;
                                hasW = true;
                            }
                        }

                        var entry = new CustomPhraseEntry
                        {
                            Text = text,
                            Code = code,
                            Weight = w,
                            HasExplicitWeight = hasW
                        };
                        if (pendingComments.Count > 0)
                        {
                            entry.LeadingComments.AddRange(pendingComments);
                            pendingComments.Clear();
                        }
                        doc.Entries.Add(entry);
                        continue;
                    }
                }

                // Preserve any unrecognized/malformed non-empty line safely
                seenData = true;
                if (pendingComments.Count > 0)
                {
                    doc.FooterLines.AddRange(pendingComments);
                    pendingComments.Clear();
                }
                doc.FooterLines.Add(line);
            }

            if (pendingComments.Count > 0)
            {
                doc.FooterLines.AddRange(pendingComments);
                pendingComments.Clear();
            }

            if (doc.HeaderLines.Count == 0 && doc.Entries.Count == 0 && doc.FooterLines.Count == 0)
            {
                doc.HeaderLines = CreateDefaultHeaderLines();
            }

            return doc;
        }

        public static void Save(string userDataDir, CustomPhraseDocument doc)
        {
            if (string.IsNullOrWhiteSpace(userDataDir))
            {
                throw new ArgumentException("UserDataDir cannot be empty");
            }
            if (!Directory.Exists(userDataDir))
            {
                Directory.CreateDirectory(userDataDir);
            }

            var sb = new StringBuilder();
            List<string> headers = (doc != null && doc.HeaderLines != null && doc.HeaderLines.Count > 0)
                ? doc.HeaderLines
                : CreateDefaultHeaderLines();

            for (int i = 0; i < headers.Count; i++)
            {
                sb.AppendLine(headers[i] ?? "");
            }

            if (doc != null && doc.Entries != null)
            {
                for (int i = 0; i < doc.Entries.Count; i++)
                {
                    CustomPhraseEntry entry = doc.Entries[i];
                    if (entry == null) continue;
                    string text = SanitizeField(entry.Text);
                    string code = SanitizeField(entry.Code);
                    if (string.IsNullOrEmpty(text) || string.IsNullOrEmpty(code)) continue;

                    if (entry.LeadingComments != null)
                    {
                        for (int c = 0; c < entry.LeadingComments.Count; c++)
                        {
                            sb.AppendLine(entry.LeadingComments[c] ?? "");
                        }
                    }

                    if (entry.HasExplicitWeight)
                    {
                        sb.Append(text).Append('\t').Append(code).Append('\t').Append(Math.Max(0, entry.Weight)).AppendLine();
                    }
                    else
                    {
                        sb.Append(text).Append('\t').Append(code).AppendLine();
                    }
                }
            }

            if (doc != null && doc.FooterLines != null)
            {
                for (int i = 0; i < doc.FooterLines.Count; i++)
                {
                    sb.AppendLine(doc.FooterLines[i] ?? "");
                }
            }

            string path = Path.Combine(userDataDir, "custom_phrase.txt");
            string tmp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllText(tmp, sb.ToString(), Utf8NoBom);
                if (File.Exists(path))
                {
                    try
                    {
                        File.Replace(tmp, path, null);
                    }
                    catch (UnauthorizedAccessException)
                    {
                        File.Copy(tmp, path, true);
                        try { File.Delete(tmp); } catch { }
                    }
                    catch (IOException)
                    {
                        File.Copy(tmp, path, true);
                        try { File.Delete(tmp); } catch { }
                    }
                }
                else
                {
                    File.Move(tmp, path);
                }
            }
            catch
            {
                try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
                throw;
            }
        }
    }
}
