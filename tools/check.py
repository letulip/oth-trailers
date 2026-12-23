#!/usr/bin/env python3
"""The test trailer's gate (docs/test-plan.md): what a change passes before the owner plays it.

- the mod builds in Release with 0 warnings and 0 errors (rebuilt in full, so the warnings are counted);
- the unit tests pass (`dotnet test` from the repo root: tests/TestTrailer.Tests, no game needed);
- one version everywhere: Mod.cs's MelonInfo, README's "What it does (x)" and the top History entry;
- the public texts (README.md, docs/**/*.md) use the short dash only, never the long one;
- every Models/*.bin is the OTHM version Model.cs reads (TrailerModel.Version);
- the built DLL embeds every Models/*.bin and Icons/*.png, byte for byte, under the names the code reads;
- every line the player sees on the screen has its entry in the Chinese table (src/TestTrailer/Pure/Zh.cs, spec 58);
- the built DLL finds every game member it names in each build of the game in ref/ (the current one and the beta of
  17 November 2026), by tools/bincheck of the oth-long-protector repository, called as its pr_check.py calls it.

Prints PASS or FAIL per item; exits 1 when anything fails. python3, standard library only.
Usage: python3 tools/check.py [--no-build] [--no-test]
"""
import re
import subprocess
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
MOD = ROOT / "src" / "TestTrailer"
DLL = MOD / "bin" / "Release" / "net6.0" / "OverlandTrailers.dll"
BINCHECK_REPO = Path("/Users/letulip/Projects/Claude/oth-long-protector")
GUARDED = ["Il2Cpp.GlobalCapsuleMask::get_capsuleRadius", "Il2Cpp.GlobalCapsuleMask::get_playerPos"]
GAME_BUILDS = [ROOT / "ref" / "Il2CppAssemblies", ROOT / "ref" / "Il2CppAssemblies_beta_2026-11-17", ROOT / "ref" / "Il2CppAssemblies_beta_2026-12-05"]
LONG_DASH = "\u2014"


class Report:
    def __init__(self):
        self.failed = 0
        self.passed = 0

    def ok(self, what):
        self.passed += 1
        print(f"PASS  {what}")

    def fail(self, what):
        self.failed += 1
        print(f"FAIL  {what}")

    def check(self, good, what, why=""):
        if good:
            self.ok(what)
        else:
            self.fail(what + (f" – {why}" if why else ""))


def run(args, cwd=ROOT):
    r = subprocess.run(args, cwd=cwd, capture_output=True, text=True)
    return r.returncode, r.stdout + r.stderr


def check_build(rep):
    code, out = run(["dotnet", "build", str(MOD), "-c", "Release", "--no-incremental", "-nologo"])
    warnings = re.search(r"(\d+) Warning\(s\)", out)
    errors = re.search(r"(\d+) Error\(s\)", out)
    w = int(warnings.group(1)) if warnings else -1
    e = int(errors.group(1)) if errors else -1
    lines = sorted({l.strip() for l in out.splitlines() if ": warning " in l or ": error " in l})
    last = out.strip().splitlines()[-1] if out.strip() else ""
    rep.check(code == 0 and w == 0 and e == 0, f"dotnet build -c Release: {w} warnings, {e} errors", "; ".join(lines[:3]) or last)


def check_tests(rep):
    code, out = run(["dotnet", "test", "-nologo"])
    m = re.search(r"(Passed|Failed)!\s+-\s+Failed:\s+(\d+),\s+Passed:\s+(\d+),\s+Skipped:\s+(\d+),\s+Total:\s+(\d+)", out)
    if not m:
        tail = [l for l in out.splitlines() if l.strip()][-3:]
        rep.fail("dotnet test – no result line: " + " | ".join(tail))
        return
    failed, passed, total = int(m.group(2)), int(m.group(3)), int(m.group(5))
    names = [l.strip() for l in out.splitlines() if l.strip().startswith("Failed TestTrailer")]
    rep.check(code == 0 and failed == 0, f"dotnet test: {passed} of {total} passed, {failed} failed", "; ".join(names[:5]))


def check_versions(rep):
    mod = (MOD / "Mod.cs").read_text(encoding="utf-8")
    readme = (ROOT / "README.md").read_text(encoding="utf-8")
    melon = re.search(r'MelonInfo\(typeof\([^)]*\),\s*"[^"]*",\s*"([^"]+)"', mod)
    what = re.search(r"^## What it does \(([^)]+)\)", readme, re.M)
    history = readme.split("## History", 1)[1] if "## History" in readme else ""
    top = re.search(r"^- \*\*([0-9][^*]*)\*\*", history, re.M)
    found = [x.group(1) if x else None for x in (melon, what, top)]
    rep.check(None not in found and len(set(found)) == 1,
              f"one version: MelonInfo {found[0]}, README 'What it does' {found[1]}, top History entry {found[2]}")


def check_dashes(rep):
    texts = [ROOT / "README.md"] + sorted((ROOT / "docs").rglob("*.md"))
    bad = []
    for path in texts:
        for n, line in enumerate(path.read_text(encoding="utf-8").splitlines(), 1):
            if LONG_DASH in line:
                bad.append(f"{path.relative_to(ROOT)}:{n}")
    rep.check(not bad, f"short dashes only in README.md and docs/ ({len(texts)} files)",
              f"the long dash in {len(bad)} line(s): " + ", ".join(bad[:5]))


def check_models(rep):
    model = (MOD / "Model.cs").read_text(encoding="utf-8")
    m = re.search(r"public const int Version = (\d+);", model)
    if not m:
        rep.fail("Model.cs: no 'public const int Version'")
        return
    want = int(m.group(1))
    for path in sorted((MOD / "Models").glob("*.bin")):
        data = path.read_bytes()
        good = data[:4] == b"OTHM" and len(data) >= 8
        version = int.from_bytes(data[4:8], "little") if good else None
        rep.check(good and version == want, f"Models/{path.name}: OTHM v{version}, Model.cs reads v{want}")


def check_embedded(rep):
    if not DLL.exists():
        rep.fail(f"{DLL.relative_to(ROOT)} not built")
        return
    dll = DLL.read_bytes()
    items = [(p, f"TestTrailer.Models.{p.stem}.bin") for p in sorted((MOD / "Models").glob("*.bin"))]
    items += [(p, f"TestTrailer.Fold.{p.stem}.bin") for p in sorted((MOD / "Fold").glob("*.bin"))]
    items += [(p, f"TestTrailer.Icons.{p.stem}.png") for p in sorted((MOD / "Icons").glob("*.png"))]
    for path, name in items:
        named = name.encode("utf-8") in dll
        whole = path.read_bytes() in dll
        rep.check(named and whole, f"the DLL embeds {path.relative_to(MOD)} as '{name}'",
                  "name missing" if not named else "its bytes differ from the file (rebuild)")
    code = (MOD / "Model.cs").read_text(encoding="utf-8") + (MOD / "MapMark.cs").read_text(encoding="utf-8")
    rep.check('"TestTrailer.Models.{name}.bin"' in code.replace("$", "") and '"TestTrailer.Icons.trailer.png"' in code,
              "the code reads the resources under those names (Model.cs, MapMark.cs)")


def check_bincheck(rep):
    tool_dir = BINCHECK_REPO / "tools" / "bincheck"
    if not tool_dir.is_dir():
        rep.fail(f"{tool_dir} not here: what the DLL names in the game not checked")
        return
    if not DLL.exists():
        rep.fail(f"{DLL.relative_to(ROOT)} not built: bincheck not run")
        return
    code, out = run(["dotnet", "build", str(tool_dir), "-c", "Release", "-nologo", "-v", "q"])
    if code != 0:
        rep.fail("tools/bincheck did not build: " + out.strip().splitlines()[-1])
        return
    tool = tool_dir / "bin" / "Release" / "net10.0" / "bincheck.dll"
    for build in GAME_BUILDS:
        if not build.is_dir():
            rep.fail(f"ref/{build.name} not here: not checked against it")
            continue
        code, out = run(["dotnet", str(tool), str(build), str(DLL)])
        m = re.search(r"== \w+\.dll: (\d+) not in the interop", out)
        missing = [l.strip() for l in out.splitlines() if l.startswith("    ")]
        if not m:
            rep.fail(f"bincheck against ref/{build.name}: no result ({out.strip()[-200:]})")
            continue
        # members the mod uses only after checking at run time that the game has them (0.0.36: the see-through patch is
        # put only where GlobalCapsuleMask still has playerPos and capsuleRadius); any other missing member fails
        unguarded = [x for x in missing if not any(g in x for g in GUARDED)]
        rep.check(not unguarded, f"the built DLL finds everything it names in ref/{build.name}"
                  + (f" (but {len(missing)} guarded at run time: {'; '.join(missing)})" if missing and not unguarded else ""),
                  f"{len(unguarded)} missing: " + "; ".join(unguarded[:3]))


# Spec 58: every line on the screen is put into Chinese by its English (Zh.Line). Each string literal that reaches the
# screen – an argument of Notify or Look.Say, a refusal's or a tent's say, a reason a hitched trailer comes off for – with
# its {holes} filled by a sample must be matched by some entry of the table. A few lines stay English on purpose: KEPT.
SCREEN = re.compile(r'Notify\(|Look\.Say\(|\bsay = |\breason ?= ?"|\btext = |ParkedLine =>|\bmessage = |Refuse\(preset, ')
LITERAL = re.compile(r'\$?"((?:[^"\\]|\\.)*)"')
KEPT = [
    "Fusion's physics step never called the wheels",  # a fault of the build, for the log and the owner
    "its checks failed (",
]


def zh_table():
    text = (MOD / "Pure" / "Zh.cs").read_text(encoding="utf-8")
    rows = re.findall(r'\{ "(ot\.[\w.]+)", "((?:[^"\\]|\\.)*)", "((?:[^"\\]|\\.)*)" \}', text)
    patterns = []
    for _id, english, _zh in rows:
        parts, at = ["^"], 0
        for m in re.finditer(r"\{(\w+)\}", english):
            parts.append(re.escape(english[at:m.start()]))
            parts.append(".+?")
            at = m.end()
        parts.append(re.escape(english[at:]) + "$")
        patterns.append(re.compile("".join(parts)))
    return rows, patterns


def fill(literal):
    # an interpolated string's {expr} (nested braces counted) as a sample word
    out, depth = [], 0
    for c in literal:
        if c == "{":
            depth += 1
            if depth == 1:
                out.append("7")
        elif c == "}":
            depth -= 1
        elif depth == 0:
            out.append(c)
    return "".join(out).replace("\\u2026", "\u2026")


def check_chinese(rep):
    rows, patterns = zh_table()
    lines = []
    for path in sorted(MOD.rglob("*.cs")):
        if "/obj/" in str(path) or "/bin/" in str(path) or path.name == "Zh.cs":
            continue
        for n, line in enumerate(path.read_text(encoding="utf-8").splitlines(), 1):
            code = line.split("//")[0] if not line.strip().startswith("//") else ""
            if "MelonLogger" in code or not SCREEN.search(code):
                continue
            # a text = or message = is a line on the screen only where those files show it
            if not re.search(r'Notify\(|Look\.Say\(|\bsay = |\breason ?= ?"|ParkedLine =>|Refuse\(preset, ', code) \
                    and path.name not in ("Keeper.cs", "Ghosts.cs", "Coop.cs", "Finishes.cs"):
                continue
            found = LITERAL.findall(code)
            if code.lstrip().startswith("Refuse(preset, ") or "Refuse(preset, " in code:
                found = found[-1:]  # the first is the log's reason, the last what the player is told
            for lit in found:
                lines.append((f"{path.relative_to(ROOT)}:{n}", fill(lit)))
    # the reasons a hitched trailer comes off for (Rig.Check): "Trailer unhitched and parked: " + the reason
    trailer = (MOD / "Trailer.cs").read_text(encoding="utf-8").splitlines()
    start = next(i for i, l in enumerate(trailer) if "public string Check(out bool park)" in l)
    end = next(i for i, l in enumerate(trailer) if "public string ParkedCheck()" in l)
    for i in range(start, end):
        for lit in re.findall(r'return \$?"((?:[^"\\]|\\.)*)"', trailer[i]):
            if "turned over ({" in lit:
                continue  # its detail filled in below, as it reads
            lines.append((f"src/TestTrailer/Trailer.cs:{i + 1}", fill(lit)))
    # the turned-over details a reason carries (TurnOver.Over)
    for lit in re.findall(r'\$"((?:[^"\\]|\\.)*)"', (MOD / "Pure" / "HitchReach.cs").read_text(encoding="utf-8")):
        if "upright" in lit or "rolled" in lit:
            for who in ("trailer", "car"):
                lines.append(("src/TestTrailer/Pure/HitchReach.cs", f"the {who} turned over ({fill(lit)})"))
    missing = [f"{where}: «{text}»" for where, text in lines
               if re.search(r"[A-Za-z]{2}", text) and not text.startswith("v=1;") and not any(text.startswith(k) for k in KEPT)
               and not any(p.match(text) for p in patterns)]
    rep.check(not missing, f"every line on the screen has its Chinese ({len(lines)} lines, {len(rows)} entries)",
              "no entry for " + "; ".join(missing))


def main():
    rep = Report()
    if "--no-build" not in sys.argv:
        check_build(rep)
    if "--no-test" not in sys.argv:
        check_tests(rep)
    check_versions(rep)
    check_dashes(rep)
    check_models(rep)
    check_embedded(rep)
    check_chinese(rep)
    check_bincheck(rep)
    print(f"\n{rep.passed} passed, {rep.failed} failed")
    return 1 if rep.failed else 0


if __name__ == "__main__":
    sys.exit(main())
