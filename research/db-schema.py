"""Skydive 작업 기록 저장소(primary.sqlite3) 구조 보기 - 읽기 전용.

사용: python -I db-schema.py [--rows N]
내용은 길이만 보이고, 글자는 앞 60자까지만 보인다.
"""
import glob
import os
import sqlite3
import sys

rows = 3
if "--rows" in sys.argv:
    rows = int(sys.argv[sys.argv.index("--rows") + 1])

base = os.path.join(os.path.expanduser("~"), ".codex", "skydive", "tasks")
paths = glob.glob(os.path.join(base, "*", "*", "primary.sqlite3"))
print("저장소:", len(paths), "개")
for p in paths:
    print("=" * 70)
    print(p, os.path.getsize(p), "bytes")
    uri = "file:" + p.replace("\\", "/") + "?mode=ro"
    con = sqlite3.connect(uri, uri=True, timeout=3)
    con.row_factory = sqlite3.Row
    print("journal_mode:", con.execute("pragma journal_mode").fetchone()[0],
          "user_version:", con.execute("pragma user_version").fetchone()[0])
    objs = con.execute(
        "select type, name, sql from sqlite_master where name not like 'sqlite_%' order by type, name"
    ).fetchall()
    for o in objs:
        print("-" * 70)
        print(o["type"], o["name"])
        print(o["sql"])
        if o["type"] != "table":
            continue
        try:
            n = con.execute(f'select count(*) from "{o["name"]}"').fetchone()[0]
            print(f"  행 수: {n}")
            cur = con.execute(f'select * from "{o["name"]}" order by rowid desc limit {rows}')
            for r in cur.fetchall():
                out = {}
                for k in r.keys():
                    v = r[k]
                    if isinstance(v, bytes):
                        out[k] = f"<blob {len(v)}B {v[:16].hex()}>"
                    elif isinstance(v, str) and len(v) > 60:
                        out[k] = v[:60].replace("\n", " ") + f"...({len(v)}자)"
                    else:
                        out[k] = v
                print("  ", out)
        except Exception as e:  # 가상 테이블 등
            print("  (읽기 실패:", e, ")")
    con.close()
