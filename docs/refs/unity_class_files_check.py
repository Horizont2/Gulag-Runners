#!/usr/bin/env python3
"""
Every component and asset type lives in a file of its own name.

Unity binds a scene's component or an asset to a SCRIPT FILE, and finds the class in it by
the file's name. A ScriptableObject declared in somebody else's file compiles, works in
code, and cannot be loaded from an asset at all: AssetDatabase hands back null. That is how
Cosmetics.asset went "missing" for the UI installer while sitting right where it was --
CosmeticCatalogue lived in Cosmetic.cs.

    python3 unity_class_files_check.py
"""
import pathlib
import re
import sys

GAME = pathlib.Path(__file__).resolve().parents[2] / "Gulag runners" / "Assets" / "_Game"
BASES = ("MonoBehaviour", "ScriptableObject", "EditorWindow", "StateMachineBehaviour")
# Nested helpers that are only ever added from code at runtime, never saved in a scene.
ALLOWED = {("ShopList.cs", "ShopRowTouch")}


def main():
    problems = []
    for f in GAME.rglob("*.cs"):
        src = f.read_text(errors="ignore")
        for m in re.finditer(r"class\s+(\w+)\s*(?:<[^>]*>)?\s*:\s*([\w.]+)", src):
            name, base = m.group(1), m.group(2).split(".")[-1]
            if base in BASES and name != f.stem and (f.name, name) not in ALLOWED:
                problems.append(f"{f.relative_to(GAME)}: {base} '{name}' is not in {name}.cs -- "
                                f"Unity cannot load it from a scene or an asset")
    for p in problems:
        print("  " + p)
    print(f"unity_class_files_check: {len(problems)} problem(s)")
    return 1 if problems else 0


if __name__ == "__main__":
    sys.exit(main())
