"""Builds, makes the test music, runs the test classes at the same time (each in its own process) and deletes the test music again.

Usage: python -I tools/run_tests.py [--jobs 5] [--no-build] [--keep] [CLASS ...]      (no CLASS: all but the screenshots)
  --keep   leaves the test music in testdata/, for running Vinyl with it or "dotnet test". It is used as it is the next time.
Needs Pillow (python -m pip install pillow).
Ends with code 1 if anything failed."""
import argparse, concurrent.futures as cf, os, pathlib, re, shutil, subprocess, sys, tempfile, time

REPO = pathlib.Path(__file__).resolve().parent.parent
PROJ = "tests/Vinyl.Tests"
DATA = REPO / "testdata"
DOTNET = shutil.which("dotnet") or r"C:\Program Files\dotnet\dotnet.exe"
SLOW_FIRST = ["Round3Tests", "FlowTests", "Round4Tests", "UxTests", "Round5Tests", "FormatTests"]

def run(args, limit):
    try:
        r = subprocess.run([DOTNET, *args], cwd=REPO, capture_output=True, text=True, encoding="utf-8", errors="replace", timeout=limit)
        return r.returncode, r.stdout + r.stderr
    except subprocess.TimeoutExpired as e:
        return 1, f"timed out after {limit} s\n" + (e.stdout.decode("utf-8", "replace") if e.stdout else "")

def one(name):
    t = time.time()
    code, out = run(["test", PROJ, "--no-build", "-nologo", "--filter", f"FullyQualifiedName~Vinyl.Tests.{name}."], 600)
    m = re.search(r"Passed:\s+(\d+)", out)
    n = int(m[1]) if m else 0
    return name, code == 0 and n > 0, n, time.time() - t, out

def make_music():
    """True when it was made here; an earlier one is used as it is."""
    if DATA.exists(): return False
    t = time.time()
    for script in "make_testlib.py", "make_formats.py":
        r = subprocess.run([sys.executable, "-I", f"tools/{script}"], cwd=REPO, capture_output=True, text=True, encoding="utf-8", errors="replace")
        if r.returncode:
            shutil.rmtree(DATA, ignore_errors=True)
            sys.exit(f"{script} failed\n{r.stdout}{r.stderr}")
    print(f"test music made, {time.time() - t:.0f} s", flush=True)
    return True

def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--jobs", type=int, default=5); ap.add_argument("--no-build", action="store_true"); ap.add_argument("--keep", action="store_true"); ap.add_argument("names", nargs="*")
    a = ap.parse_args()
    if not a.no_build:
        code, out = run(["build", PROJ, "-nologo", "-v", "q"], 900)
        if code: print(out[-6000:]); return 1
    names = a.names or sorted({c for f in (REPO / PROJ).glob("*.cs") for c in re.findall(r"public class (\w+Tests)\b", f.read_text(encoding="utf-8"))},
                              key=lambda c: (SLOW_FIRST.index(c) if c in SLOW_FIRST else 99, c))
    made = make_music()
    tmp = tempfile.mkdtemp(prefix="vinyl-tests-") # the settings and copies of music of every test, deleted at the end
    os.environ["TEMP"] = os.environ["TMP"] = tmp
    try: return run_all(names, a.jobs)
    finally:
        shutil.rmtree(tmp, ignore_errors=True)
        if made and not a.keep: shutil.rmtree(DATA, ignore_errors=True)

def run_all(names, jobs):
    total, bad = 0, []
    with cf.ThreadPoolExecutor(jobs) as pool:
        for f in cf.as_completed([pool.submit(one, n) for n in names]):
            name, ok, n, sec, out = f.result(); total += n
            print(f"{'ok    ' if ok else 'FAILED'} {name}: {n} passed, {sec:.0f} s", flush=True)
            if not ok: bad.append(name); print(out[-6000:], flush=True)
    print(f"{total} tests passed" + (f"; failed: {', '.join(bad)}" if bad else ""))
    return 1 if bad or not total else 0

sys.exit(main())
