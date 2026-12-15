"""Merge selected Codex sidebar entries while the destination is closed."""
import json
import sqlite3
import sys
import uuid
from pathlib import Path

HOME = Path.home()
SOURCE = HOME / ".codex"
TARGET = HOME / "Library/Application Support/DualCodex/codex"
SETTINGS = ".codex-global-state.sqlite"
STATE = "state_5.sqlite"
SECTION_KEY = "sidebar-custom-sections-v3"
LINKS = "app-server-project-id-by-legacy-project-id-by-host"
ORDER = "unified-sidebar-project-order-v1"
PREFIX = "codex:project:"


def read(db, key, default, scope="global"):
    row = db.execute("SELECT value FROM settings WHERE scope=? AND key=?", (scope, key)).fetchone()
    return json.loads(row[0]) if row else default


def write(db, key, value, scope="global"):
    db.execute("""INSERT INTO settings(scope,key,value) VALUES (?,?,?)
                  ON CONFLICT(scope,key) DO UPDATE SET value=excluded.value""",
               (scope, key, json.dumps(value, ensure_ascii=False, separators=(",", ":"))))


def groups(db):
    rows = db.execute("SELECT scope,value FROM settings WHERE key=?", (SECTION_KEY,)).fetchall()
    if not rows:
        return None, {}, []
    if len(rows) != 1 or len(json.loads(rows[0][1])) != 1:
        raise ValueError("检测到多个工作区，无法确定分类属于哪个账号。")
    scope, raw = rows[0]
    data = json.loads(raw)
    return scope, data, next(iter(data.values()))["sections"]


def key_for(project):
    if "hostId" in project:
        return (project["hostId"], project["remotePath"].rstrip("/") or "/")
    return ("local", tuple(sorted(project["rootPaths"])))


def projects(db):
    return list(read(db, "local-projects", {}).values()) + read(db, "remote-projects", [])


def inventory(source):
    rows = []
    for p in projects(source):
        remote = "hostId" in p
        rows.append(dict(id=p["id"], kind="远程项目" if remote else "本地项目",
                         name=p.get("label") or p.get("name") or p.get("remotePath"),
                         detail=p["hostId"] + " · " + p["remotePath"] if remote else " · ".join(p["rootPaths"])))
    for group in groups(source)[2]:
        rows.append(dict(id=group["id"], kind="分类", name=group["name"], detail="仅关联已存在或同时选中的项目"))
    return rows


def merge(source, target, selected, root):
    scope, data, sections = groups(target)
    _, _, source_sections = groups(source)
    local = read(target, "local-projects", {})
    remote = read(target, "remote-projects", [])
    hosts = {p["hostId"] for p in read(target, "codex-managed-remote-connections", [])}
    known = {key_for(p): p["id"] for p in projects(target)}
    links = read(target, LINKS, {})
    mapping = links.setdefault("local:" + str(root), {})
    order = read(target, "project-order", [])
    appearance = read(target, "project-appearances", {})
    styles = read(source, "project-appearances", {})
    ids = {}
    added = skipped = assignments = categories = 0
    for p in projects(source):
        old = p["id"]
        key = key_for(p)
        if key in known:
            ids[old] = known[key]
            continue
        if old not in selected:
            continue
        new = old if old not in known.values() else str(uuid.uuid4())
        if "hostId" in p:
            if p["hostId"] not in hosts:
                skipped += 1
                continue
            remote.append(dict(p, id=new))
        else:
            if not p["rootPaths"] or not all(Path(x).is_dir() for x in p["rootPaths"]):
                skipped += 1
                continue
            local[new] = dict(p, id=new)
            sql_id = str(uuid.uuid4())
            position = target.execute("SELECT coalesce(max(position), -1)+1 FROM state.projects").fetchone()[0]
            target.execute("""INSERT INTO state.projects(id,name,metadata,position,created_at_ms,updated_at_ms)
                              VALUES(?,?,?,?,?,?)""", (sql_id, p["name"], "{}", position, p["createdAt"], p["updatedAt"]))
            target.executemany("INSERT INTO state.project_roots(project_id,position,path) VALUES (?,?,?)",
                               [(sql_id, i, path) for i, path in enumerate(p["rootPaths"])])
            mapping[new] = sql_id
        if old in styles:
            appearance[new] = styles[old]
        known[key] = ids[old] = new
        added += 1
    for old in read(source, "project-order", []) + list(ids):
        if old in selected and old in ids and ids[old] not in order:
            order.append(ids[old])
    write(target, "local-projects", local)
    write(target, "remote-projects", remote)
    write(target, "project-order", order)
    write(target, LINKS, links)
    write(target, "project-appearances", appearance)
    hosts_by_id = {p["id"]: p["hostId"] for p in remote}
    assignments_map = read(target, "thread-project-assignments", {})
    membership = read(target, "thread-project-membership-host-ids", {})
    source_hosts = read(source, "thread-project-membership-host-ids", {})
    for tid, entry in read(source, "thread-project-assignments", {}).items():
        old = entry.get("projectId")
        new = ids.get(old)
        if old not in selected or new not in hosts_by_id or tid in assignments_map:
            continue
        if source_hosts.get(tid) == hosts_by_id[new]:
            assignments_map[tid] = dict(entry, projectId=new)
            membership[tid] = source_hosts[tid]
            assignments += 1
    write(target, "thread-project-assignments", assignments_map)
    write(target, "thread-project-membership-host-ids", membership)
    if scope:
        current = read(target, ORDER, [], scope)
        write(target, ORDER, list(dict.fromkeys(current + [PREFIX + x for x in order])), scope)
    for group in source_sections:
        if group["id"] not in selected:
            continue
        if not scope:
            raise ValueError("请先在副本里打开 Codex 并创建一个分类，再同步分类。")
        dest = next((s for s in sections if s["name"] == group["name"]), None)
        if dest is None:
            row = target.execute("SELECT id FROM state.thread_sections WHERE name=?", (group["name"],)).fetchone()
            local_id = row[0] if row else str(uuid.uuid4())
            if not row:
                target.execute("INSERT INTO state.thread_sections(id,name) VALUES (?,?)", (local_id, group["name"]))
            dest = dict(id=str(uuid.uuid4()), name=group["name"], hostSectionIds={"local": local_id},
                        itemKeys=[], appearance=group.get("appearance"))
            sections.append(dest)
        for item in group["itemKeys"]:
            if item.startswith(PREFIX) and item[len(PREFIX):] in ids:
                mapped = PREFIX + ids[item[len(PREFIX):]]
                if mapped not in dest["itemKeys"]:
                    dest["itemKeys"].append(mapped)
        categories += 1
    if categories:
        write(target, SECTION_KEY, data, scope)
    return f"新增 {added} 个项目，合并 {categories} 个分类，关联 {assignments} 条远程对话。跳过 {skipped} 个路径或主机不可用的项目。"


def main():
    src = sqlite3.connect((SOURCE / SETTINGS).as_uri() + "?mode=ro", uri=True)
    src.execute("BEGIN")
    if sys.argv[1] == "list":
        print(json.dumps(inventory(src)))
        return
    if sys.argv[1] != "sync" or not (TARGET / STATE).exists():
        raise ValueError("请先打开 DualChatGPT 并登录 Codex。")
    dest = sqlite3.connect((TARGET / SETTINGS).as_uri() + "?mode=rw", uri=True, timeout=10)
    dest.execute("ATTACH DATABASE ? AS state", (str(TARGET / STATE),))
    with dest:
        dest.execute("BEGIN IMMEDIATE")
        print(merge(src, dest, set(sys.argv[2:]), TARGET))


if __name__ == "__main__":
    try:
        main()
    except (ValueError, KeyError, sqlite3.Error, OSError) as error:
        sys.exit("项目同步失败，" + str(error))
