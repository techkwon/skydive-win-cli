using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Web.Script.Serialization;

namespace SkydiveWinCli
{
    /// <summary>Skydive 작업 기록(tasks 표의 평문 JSON)에서 읽은 작업 하나.</summary>
    internal sealed class TaskRecord
    {
        public long Id;
        public string State = "";
        public string Request = "";
        public string Title = "";
        public string SubmissionId = "";
        public bool Deactivated;
    }

    /// <summary>
    /// Skydive 로컬 작업 기록 저장소를 읽기 전용으로 읽는다.
    /// tasks 표만 본다. history_items의 암호화된 내용은 읽지도 풀지도 않는다.
    /// </summary>
    internal static class TaskStore
    {
        public static string FindDatabase(string userHome)
        {
            string codexHome = Environment.GetEnvironmentVariable("CODEX_HOME");
            string root = string.IsNullOrEmpty(codexHome) ? Path.Combine(userHome, ".codex") : codexHome;
            string tasks = Path.Combine(root, "skydive", "tasks");
            if (!Directory.Exists(tasks)) return null;
            try
            {
                return Directory.EnumerateFiles(tasks, "primary.sqlite3", SearchOption.AllDirectories)
                    .OrderByDescending(LastActivity)
                    .FirstOrDefault();
            }
            catch (IOException) { return null; }
            catch (UnauthorizedAccessException) { return null; }
        }

        static DateTime LastActivity(string db)
        {
            DateTime t = File.GetLastWriteTimeUtc(db);
            string wal = db + "-wal";
            if (File.Exists(wal)) { DateTime w = File.GetLastWriteTimeUtc(wal); if (w > t) t = w; }
            return t;
        }

        /// <summary>id가 afterId보다 큰 작업을 id 오름차순으로 돌려준다. 저장소를 못 읽으면 null.</summary>
        public static List<TaskRecord> ReadTasks(string dbPath, long afterId)
        {
            if (dbPath == null) return null;
            IntPtr db = IntPtr.Zero, stmt = IntPtr.Zero;
            try
            {
                if (Native.sqlite3_open_v2(Utf8Z(dbPath), out db, Native.SQLITE_OPEN_READONLY, IntPtr.Zero) != Native.SQLITE_OK) return null;
                Native.sqlite3_busy_timeout(db, 1500);
                byte[] sql = Utf8Z("select id, record from tasks where id > ? order by id");
                if (Native.sqlite3_prepare_v2(db, sql, -1, out stmt, IntPtr.Zero) != Native.SQLITE_OK) return null;
                if (Native.sqlite3_bind_int64(stmt, 1, afterId) != Native.SQLITE_OK) return null;
                var list = new List<TaskRecord>();
                var json = new JavaScriptSerializer();
                int rc;
                while ((rc = Native.sqlite3_step(stmt)) == Native.SQLITE_ROW)
                {
                    long id = Native.sqlite3_column_int64(stmt, 0);
                    int n = Native.sqlite3_column_bytes(stmt, 1);
                    IntPtr p = Native.sqlite3_column_blob(stmt, 1);
                    var rec = new TaskRecord { Id = id };
                    if (n > 0 && p != IntPtr.Zero)
                    {
                        byte[] buf = new byte[n];
                        Marshal.Copy(p, buf, 0, n);
                        try
                        {
                            var d = json.Deserialize<Dictionary<string, object>>(Encoding.UTF8.GetString(buf));
                            rec.State = Str(d, "state");
                            rec.Request = Str(d, "request");
                            rec.Title = Str(d, "title");
                            rec.SubmissionId = Str(d, "submission_id");
                            // deactivated는 끝난 시각(숫자)이다. 없거나 null·false면 아직 끝나지 않은 것으로 본다.
                            rec.Deactivated = d.TryGetValue("deactivated", out object dv) && dv != null && !(dv is bool b && !b);
                        }
                        catch (Exception) { /* 형식이 바뀐 기록은 빈 값으로 둔다 */ }
                    }
                    list.Add(rec);
                }
                // 읽다가 난 오류(잠김 등)를 "목록 끝"으로 읽으면 마지막 번호를 잘못 알게 된다.
                if (rc != Native.SQLITE_DONE) return null;
                return list;
            }
            catch (DllNotFoundException) { return null; }
            catch (EntryPointNotFoundException) { return null; }
            finally
            {
                if (stmt != IntPtr.Zero) Native.sqlite3_finalize(stmt);
                if (db != IntPtr.Zero) Native.sqlite3_close(db);
            }
        }

        public static long MaxTaskId(string dbPath)
        {
            var all = ReadTasks(dbPath, 0);
            if (all == null) return -1;
            return all.Count == 0 ? 0 : all[all.Count - 1].Id;
        }

        static string Str(Dictionary<string, object> d, string key)
        {
            return d.TryGetValue(key, out object v) && v != null ? v.ToString() : "";
        }

        static byte[] Utf8Z(string s)
        {
            byte[] b = Encoding.UTF8.GetBytes(s);
            byte[] z = new byte[b.Length + 1];
            Buffer.BlockCopy(b, 0, z, 0, b.Length);
            return z;
        }
    }
}
