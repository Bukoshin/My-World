"""Engine-independent SQLite crash experiment; not production code."""
import argparse
import os
import sqlite3
import subprocess
import sys
import tempfile
from pathlib import Path

def connect(path):
    db = sqlite3.connect(path, isolation_level=None, timeout=10)
    db.execute("PRAGMA journal_mode=WAL")
    db.execute("PRAGMA synchronous=FULL")
    return db

def init(path):
    with connect(path) as db:
        db.executescript("""
        CREATE TABLE IF NOT EXISTS inventory(id INTEGER PRIMARY KEY CHECK(id=1), wood INTEGER NOT NULL CHECK(wood>=0));
        INSERT OR IGNORE INTO inventory VALUES(1,100);
        CREATE TABLE IF NOT EXISTS voxels(x INTEGER PRIMARY KEY, material TEXT NOT NULL);
        CREATE TABLE IF NOT EXISTS commands(id INTEGER PRIMARY KEY);
        """)

def place(path, command, crash="none"):
    db = connect(path)
    try:
        db.execute("BEGIN IMMEDIATE")
        if db.execute("SELECT 1 FROM commands WHERE id=?", (command,)).fetchone():
            db.rollback()
            return
        db.execute("UPDATE inventory SET wood=wood-1 WHERE id=1")
        if crash == "inventory":
            os._exit(71)
        db.execute("INSERT INTO voxels VALUES(?, 'wood')", (command,))
        db.execute("INSERT INTO commands VALUES(?)", (command,))
        if crash == "before":
            os._exit(72)
        db.commit()
        if crash == "after":
            os._exit(73)
    finally:
        db.close()

def verify(path, expected):
    db = connect(path)
    try:
        assert db.execute("PRAGMA integrity_check").fetchone() == ("ok",)
        wood = db.execute("SELECT wood FROM inventory").fetchone()[0]
        voxels = {r[0] for r in db.execute("SELECT x FROM voxels")}
        commands = {r[0] for r in db.execute("SELECT id FROM commands")}
        assert voxels == commands == expected
        assert wood + len(voxels) == 100
    finally:
        db.close()

def run():
    with tempfile.TemporaryDirectory() as tmp:
        path = str(Path(tmp) / "world.db")
        init(path)
        expected = set()
        for i in range(100):
            phase = ("inventory", "before", "after")[i % 3]
            child = subprocess.run([sys.executable, __file__, "--worker", path, str(i), phase], check=False)
            assert child.returncode == {"inventory":71,"before":72,"after":73}[phase]
            if phase == "after":
                expected.add(i)
            verify(path, expected)
            place(path, i)
            expected.add(i)
            place(path, i)
            verify(path, expected)
        print("100 process exits; integrity, atomicity and retry invariants passed")

if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("--worker", nargs=3)
    args = parser.parse_args()
    if args.worker:
        path, command, phase = args.worker
        place(path, int(command), phase)
    else:
        run()
