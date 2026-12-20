"""Skydive 작업 기록의 record(JSON)를 그대로 보여 준다 - 읽기 전용.

사용: python -I db-records.py [--limit N] [--max 600]
"""
import glob
import json
import os
import sqlite3
import sys


def arg(name, default):
    return int(sys.argv[sys.argv.index(name) + 1]) if name in sys.argv else default


limit = arg("--limit", 20)
maxlen = arg("--max", 600)
base = os.path.join(os.path.expanduser("~"), ".codex", "skydive", "tasks")
for p in glob.glob(os.path.join(base, "*", "*", "primary.sqlite3")):
    con = sqlite3.connect("file:" + p.replace("\\", "/") + "?mode=ro", uri=True, timeout=3)

    def show(rec):
        try:
            text = json.dumps(json.loads(rec), ensure_ascii=False, indent=1)
        except Exception:
            text = repr(rec[:200])
        if len(text) > maxlen:
            text = text[:maxlen] + f"\n...({len(text)}자)"
        print(text)

    print("#### tasks")
    for rid, rec in con.execute("select id, record from tasks order by id desc limit ?", (limit,)):
        print("--- task", rid)
        show(rec)
    print("#### history_items")
    for rid, kind, created, rec in con.execute(
        "select id, kind, created, record from history_items order by created desc, id desc limit ?", (limit,)
    ):
        print("---", rid, kind, created)
        show(rec)
    print("#### history_session / state")
    for row in con.execute("select number, id, confirmed, activity, writer_pid from history_session"):
        print(row)
    for row in con.execute("select revision, next_task_id from state"):
        print(row)
    con.close()
