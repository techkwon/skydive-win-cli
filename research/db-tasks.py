"""tasks 표의 마지막 몇 건을 읽기 전용으로 보여 준다(request는 앞 60자만). 쓰는 법: python -I db-tasks.py [건수]"""
import glob, json, os, sqlite3, sys
n = int(sys.argv[1]) if len(sys.argv) > 1 else 5
dbs = glob.glob(os.path.join(os.path.expanduser("~"), ".codex", "skydive", "tasks", "*", "*", "primary.sqlite3"))
db = max(dbs, key=os.path.getmtime)
con = sqlite3.connect("file:" + db.replace("\\", "/") + "?mode=ro", uri=True)
for i, rec in reversed(con.execute("SELECT id, record FROM tasks ORDER BY id DESC LIMIT ?", (n,)).fetchall()):
    d = json.loads(bytes(rec).decode("utf-8"))
    print(i, d.get("state"), "| title:", repr(d.get("title")), "| request:", repr((d.get("request") or "")[:60]), "| keys:", sorted(d.keys()))
