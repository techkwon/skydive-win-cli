using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace SkydiveWinCli
{
    internal static class ExitCodes
    {
        public const int Ok = 0;
        public const int Error = 1;          // 그 밖의 오류
        public const int Usage = 2;          // 잘못된 인자
        public const int Unavailable = 3;    // Skydive를 못 찾음 / 입력창이 안 열림
        public const int Busy = 4;           // 다른 작업이 진행 중
        public const int Draft = 5;          // 입력창에 쓰던 글이 있음
        public const int Timeout = 6;        // 제한 시간 안에 안 끝남(작업은 계속 돌고 있을 수 있음)
        public const int Elevation = 7;      // 관리자 권한을 못 얻음(UAC 거절 등)
        public const int NotSubmitted = 8;   // 보냈는지 확인 못 함
        public const int TaskFailed = 9;     // 작업이 done이 아닌 상태로 끝남
        public const int Blocked = 10;       // Skydive가 "못 한다(NO)"고 답함
    }

    /// <summary>--json 상태 봉투.</summary>
    internal sealed class Result
    {
        public bool Ok;
        public bool Submitted;
        public long ElapsedMs;
        public string Kind = "";         // answer | blocked | title_unconfirmed | invalid_response | no_answer | answer_unreadable | unconfirmed | busy | draft | timeout | unavailable | elevation | not_submitted | task_<state> | error | usage
        public string Answer = "";
        public List<string> Lines = new List<string>();
        public string Error;             // 사람이 읽는 오류 설명(없으면 null)
        public bool Retryable;           // 같은 요청을 다시 보내도 중복 실행 걱정이 없는지
        public long TaskId = -1;
        public string SubmissionId = "";
        public string State = "";
        public string AnswerSource = "none"; // title | ocr | none
        public string Mode = "";         // title(작업 제목으로 답 받기) | panel(화면 말풍선을 글자 인식)
        public string Data;              // --format lines/json일 때 답을 JSON 값 그대로(없으면 null)
        public bool AnswerFresh;         // 이번 요청 뒤 새로 생긴 말풍선에서 읽었는지
        public int ExitCode;

        public static Result Fail(int exit, string kind, string error, bool retryable, bool submitted = false)
        {
            return new Result { Ok = false, ExitCode = exit, Kind = kind, Error = error, Retryable = retryable, Submitted = submitted };
        }

        public string ToJson()
        {
            var sb = new StringBuilder();
            sb.Append('{');
            Field(sb, "ok", Ok ? "true" : "false", true);
            Field(sb, "submitted", Submitted ? "true" : "false");
            Field(sb, "elapsed_ms", ElapsedMs.ToString(CultureInfo.InvariantCulture));
            Field(sb, "kind", Json.Quote(Kind));
            Field(sb, "answer", Json.Quote(Answer));
            Field(sb, "lines", Json.Array(Lines));
            Field(sb, "error", Error == null ? "null" : Json.Quote(Error));
            Field(sb, "retryable", Retryable ? "true" : "false");
            Field(sb, "task_id", TaskId < 0 ? "null" : TaskId.ToString(CultureInfo.InvariantCulture));
            Field(sb, "submission_id", string.IsNullOrEmpty(SubmissionId) ? "null" : Json.Quote(SubmissionId));
            Field(sb, "state", string.IsNullOrEmpty(State) ? "null" : Json.Quote(State));
            Field(sb, "answer_source", Json.Quote(AnswerSource));
            Field(sb, "answer_fresh", AnswerFresh ? "true" : "false");
            if (Mode.Length > 0) Field(sb, "mode", Json.Quote(Mode));
            if (Data != null) Field(sb, "data", Data);
            sb.Append('}');
            return sb.ToString();
        }

        static void Field(StringBuilder sb, string name, string rawValue, bool first = false)
        {
            if (!first) sb.Append(',');
            sb.Append('"').Append(name).Append("\":").Append(rawValue);
        }
    }

    internal static class Json
    {
        public static string Quote(string s)
        {
            if (s == null) return "null";
            var sb = new StringBuilder(s.Length + 2);
            sb.Append('"');
            foreach (char c in s)
            {
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (char.IsControl(c) || c == '\u2028' || c == '\u2029') sb.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                        else sb.Append(c);
                        break;
                }
            }
            sb.Append('"');
            return sb.ToString();
        }

        public static string Array(IEnumerable<string> items)
        {
            var sb = new StringBuilder("[");
            bool first = true;
            foreach (string s in items) { if (!first) sb.Append(','); sb.Append(Quote(s)); first = false; }
            return sb.Append(']').ToString();
        }
    }
}
