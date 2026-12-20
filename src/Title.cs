using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;

namespace SkydiveWinCli
{
    /// <summary>
    /// 제목 답 방식(맥판 skydive-mac-cli의 TitleReply와 같은 약속, MIT, 원작자 PallavAg).
    /// 지시문 끝에 "작업 제목을 OK 답 표식 꼴로 적고 끝내라"는 부탁을 붙이고,
    /// 작업 기록의 title을 읽는다. 표식은 요청마다 무작위라 남의 작업·잘린 답과 섞이지 않는다.
    /// 표식은 그 답이 이 요청의 것임을 알려 줄 뿐, 답이 참이라는 보증은 아니다.
    /// </summary>
    internal sealed class TitleRequest
    {
        public const int MaxPromptBytes = 8192;
        public const int MaxTitleBytes = 65536;
        public readonly string Marker = Guid.NewGuid().ToString("N").Substring(0, 8).ToUpperInvariant();
        public readonly string Format;

        public TitleRequest(string format) { Format = format; }

        /// <summary>Skydive 입력창에 실제로 넣을 글. 탭·줄 바꿈은 빈칸으로 바꾼다(기록의 request와 글자 그대로 견주기 위해).</summary>
        public string Instructions(string task)
        {
            var flat = new StringBuilder(task.Length);
            foreach (char c in task) flat.Append(c == '\r' || c == '\n' || c == '\t' ? ' ' : c);
            string formatPart =
                Format == "json" ? " Return the complete result as one compact JSON object or array. No Markdown, duplicate keys or commentary."
                : Format == "lines" ? " Encode the result as a compact JSON array of strings, one string per line in order. The caller adds the line breaks."
                : "";
            string multiline = Format == "text" ? " For line breaks replace <answer> with LINES followed by a JSON array of strings." : "";
            return flat.ToString().Trim() + formatPart
                + " Finish silently by setting this task's title to \u201cOK <answer> " + Marker + "\u201d or \u201cNO <reason> " + Marker + "\u201d if blocked. Replace the placeholder with the complete result."
                + multiline + " No on-screen or typed reply.";
        }

        /// <summary>끝난 작업의 제목에서 답을 꺼낸다. 표식이 없거나 잘렸으면 false.</summary>
        public bool TryParse(string title, out string text, out bool blocked, out bool lines)
        {
            text = null; blocked = false; lines = false;
            if (string.IsNullOrEmpty(title) || Encoding.UTF8.GetByteCount(title) > MaxTitleBytes) return false;
            string suffix = " " + Marker;
            bool bareLines = Format == "text" && title.StartsWith("LINES ", StringComparison.Ordinal);
            bool nestedLines = Format == "text" && title.StartsWith("OK LINES [", StringComparison.Ordinal);
            bool ok = title.StartsWith("OK ", StringComparison.Ordinal), no = title.StartsWith("NO ", StringComparison.Ordinal);
            if (!title.EndsWith(suffix, StringComparison.Ordinal) || !(bareLines || ok || no) || !Clean(title)) return false;
            int head = bareLines ? 6 : nestedLines ? 9 : 3;
            if (title.Length < head + suffix.Length) return false;
            string body = title.Substring(head, title.Length - head - suffix.Length);
            if (body.Length == 0 || !Clean(body) || body.EndsWith("\u2026", StringComparison.Ordinal) || body.EndsWith("...", StringComparison.Ordinal)
                || body.Contains(Marker) || body.Contains("<answer>") || body.Contains("<reason>")) return false;
            text = body; blocked = no; lines = bareLines || nestedLines;
            return true;
        }

        /// <summary>앞뒤 빈칸·제어 문자가 없는 글인지.</summary>
        static bool Clean(string s)
        {
            if (s.Length == 0 || s != s.Trim()) return false;
            foreach (char c in s) if (char.IsControl(c)) return false;
            return true;
        }
    }

    /// <summary>제목에서 꺼낸 답을 --format에 맞춰 결과에 담는다.</summary>
    internal static class AnswerFormatter
    {
        public static bool Apply(Result r, string text, bool linesFlag, string format)
        {
            if (format == "json")
            {
                object value;
                if (!TryParseJson(text, out value) || !(value is IDictionary<string, object> || value is IEnumerable && !(value is string))) return false;
                string compact = Serialize(value);
                r.Answer = compact; r.Data = compact; r.Lines = new List<string> { compact };
                return true;
            }
            if (format == "lines" || linesFlag)
            {
                object value;
                if (!TryParseJson(text, out value)) return false;
                var items = value as IEnumerable;
                if (items == null || value is string || value is IDictionary<string, object>) return false;
                var lines = new List<string>();
                foreach (object item in items)
                {
                    string line = item as string;
                    // 줄 안의 제어 문자(줄 바꿈, ESC 등)는 받지 않는다: 터미널에 그대로 찍히면 화면을 조작할 수 있다.
                    if (line == null || line.Any(char.IsControl)) return false;
                    lines.Add(line);
                }
                r.Lines = lines; r.Answer = string.Join("\n", lines); r.Data = Json.Array(lines);
                return true;
            }
            r.Answer = text; r.Lines = new List<string> { text };
            return true;
        }

        static bool TryParseJson(string text, out object value)
        {
            value = null;
            if (text.Length == 0 || (text[0] != '{' && text[0] != '[')) return false;
            try
            {
                value = new JavaScriptSerializer { MaxJsonLength = 4 * 1024 * 1024, RecursionLimit = 64 }.DeserializeObject(text);
                return value != null;
            }
            catch (ArgumentException) { return false; }
            catch (InvalidOperationException) { return false; }
        }

        /// <summary>읽어 들인 값을 다시 엄격한 JSON으로 쓴다(느슨하게 읽힌 글이 봉투를 깨지 않게).</summary>
        static string Serialize(object v)
        {
            var sb = new StringBuilder();
            Write(sb, v);
            return sb.ToString();
        }

        static void Write(StringBuilder sb, object v)
        {
            if (v == null) { sb.Append("null"); return; }
            if (v is string) { sb.Append(Json.Quote((string)v)); return; }
            if (v is bool) { sb.Append((bool)v ? "true" : "false"); return; }
            var dict = v as IDictionary<string, object>;
            if (dict != null)
            {
                sb.Append('{'); bool first = true;
                foreach (var pair in dict)
                {
                    if (!first) sb.Append(',');
                    sb.Append(Json.Quote(pair.Key)).Append(':'); Write(sb, pair.Value); first = false;
                }
                sb.Append('}'); return;
            }
            var list = v as IEnumerable;
            if (list != null)
            {
                sb.Append('['); bool first = true;
                foreach (object item in list) { if (!first) sb.Append(','); Write(sb, item); first = false; }
                sb.Append(']'); return;
            }
            if (v is double || v is float)
            {
                double d = Convert.ToDouble(v, CultureInfo.InvariantCulture);
                sb.Append(double.IsNaN(d) || double.IsInfinity(d) ? "null" : d.ToString("R", CultureInfo.InvariantCulture));
                return;
            }
            if (v is DateTime)
            {
                // JavaScriptSerializer는 "\/Date(n)\/" 꼴 문자열을 날짜로 바꿔 버린다. 원래의 문자열 꼴로 되돌려 쓴다.
                long ms = (long)(((DateTime)v).ToUniversalTime() - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalMilliseconds;
                sb.Append(Json.Quote("/Date(" + ms.ToString(CultureInfo.InvariantCulture) + ")/"));
                return;
            }
            // 숫자만 따옴표 없이 쓴다. 그 밖의 형은 문자열로 써서 봉투가 깨지지 않게 한다.
            if (v is int || v is long || v is decimal || v is short || v is byte || v is uint || v is ulong || v is ushort || v is sbyte)
                sb.Append(((IFormattable)v).ToString(null, CultureInfo.InvariantCulture));
            else sb.Append(Json.Quote(Convert.ToString(v, CultureInfo.InvariantCulture)));
        }
    }
}
