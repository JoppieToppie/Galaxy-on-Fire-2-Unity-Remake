"""Run the tests in the open Editor (through the `unity` CLI) and print only what matters: the totals, then each
failed test with its message and the stack lines from the project's own code.

    python -I Reference/tools/tests/run_tests.py                     # the edit-mode suite
    python -I Reference/tools/tests/run_tests.py --filter GoF2Remake.Tests.ShopPriceTests
    python -I Reference/tools/tests/run_tests.py --mode PlayMode --filter GoF2Remake.Tests.SceneSmokeTests
    python -I Reference/tools/tests/run_tests.py --reload            # after Play mode: drop its leftover statics first

The full result (every test's record) stays in Temp/test_results.json for a closer look. Exit code 1 when a test failed
or the run didn't finish.
"""
import argparse
import json
import os
import shutil
import subprocess
import sys
import time

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", "..", ".."))
UNITY = shutil.which("unity") or shutil.which("unity.cmd") or "unity"
STACK_LINES = 4
MESSAGE_CHARS = 600


def unity(*args, timeout=None):
    run = subprocess.run([UNITY, *args], cwd=ROOT, capture_output=True, text=True, encoding="utf-8",
                         errors="replace", timeout=timeout)
    return run.returncode, run.stdout + run.stderr


def result_json(text):
    """The first JSON value in the CLI's output (an object; pipeline 1.0's `test run` prints the list of results)."""
    starts = [i for i in (text.find("{"), text.find("[")) if i >= 0]
    if not starts:
        return None
    start = min(starts)
    try:
        return json.JSONDecoder().raw_decode(text[start:])[0]
    except ValueError:
        return None


def editor_ready():
    code, out = unity("command", "editor", "status", "--result-only", timeout=60)
    status = result_json(out) or {}
    return (code == 0 and status.get("status") == "ready" and not status.get("compiling")
            and not status.get("domainReloadInProgress") and status.get("playMode") == "stopped")


def wait_ready(limit_s=300):
    deadline = time.time() + limit_s
    while time.time() < deadline:
        try:
            if editor_ready():
                return True
        except subprocess.TimeoutExpired:
            pass
        time.sleep(2)
    return False


def find(node, key):
    """The first value of 'key' anywhere in a JSON tree (the CLI nests the runner's response; the edit-mode result
    capitalizes its keys, test_status's play-mode result doesn't)."""
    if isinstance(node, dict):
        for k, v in node.items():
            if k.lower() == key.lower():
                return v
        for v in node.values():
            found = find(v, key)
            if found is not None:
                return found
    elif isinstance(node, list):
        for v in node:
            found = find(v, key)
            if found is not None:
                return found
    return None


def project_stack(trace):
    lines = [l.strip() for l in (trace or "").splitlines() if l.strip()]
    own = [l for l in lines if "Assets/" in l.replace("\\", "/")]
    root = ROOT.replace("\\", "/") + "/"
    return [l[3:] if l.startswith("at ") else l for l in
            (l.replace("\\", "/").replace(root, "") for l in (own or lines)[:STACK_LINES])]


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("--mode", default="EditMode", choices=["EditMode", "PlayMode"])
    ap.add_argument("--filter", help="a test, fixture or namespace name")
    ap.add_argument("--reload", action="store_true", help="recompile first (after Play mode, for clean statics)")
    ap.add_argument("--timeout", type=int, default=900, help="seconds to wait for the run")
    a = ap.parse_args()

    if not wait_ready(60):
        print("The Editor isn't ready (not running, compiling, or in Play mode). Check `unity status`.")
        return 1
    if a.reload:
        try:
            code, out = unity("command", "script", "eval", "--code", "UnityEditor.Compilation.CompilationPipeline.RequestScriptCompilation("
                              "UnityEditor.Compilation.RequestScriptCompilationOptions.CleanBuildCache); return 0;", timeout=60)
        except subprocess.TimeoutExpired:
            print("The reload request timed out.")
            return 1
        if code != 0:
            print("Reload was rejected.", out.strip()[:2000])
            return 1
        time.sleep(3)
        if not wait_ready(600):
            print("The Editor didn't finish recompiling.")
            return 1

    # com.unity.pipeline 1.0 (Unity 7000.0.0a23): `test run` / `test status`, modes editor / playmode.
    args = ["--mode", "playmode" if a.mode == "PlayMode" else "editor"]
    if a.filter:
        args += ["--filter", a.filter]
    # Always asynchronous: a run with a failed test otherwise ends in the CLI's error, the names without the records.
    args += ["--async-tests", "true"]
    started = time.monotonic()
    deadline = started + a.timeout
    try:
        code, out = unity("command", "test", "run", "--result-only", "--timeout", str(a.timeout), *args,
                          timeout=max(0.01, a.timeout))
    except subprocess.TimeoutExpired:
        print("Test run request timed out.")
        return 1
    if code != 0:
        print("Test run was rejected.", out.strip()[:2000])
        return 1
    data = result_json(out)
    while time.monotonic() < deadline:
        time.sleep(max(0, min(2 if a.mode == "EditMode" else 5, deadline - time.monotonic())))
        remaining = deadline - time.monotonic()
        if remaining <= 0:
            data = None
            break
        try:
            code, out = unity("command", "test", "status", "--result-only", timeout=remaining)
        except subprocess.TimeoutExpired:
            data = None
            break
        data = result_json(out) or {}
        if code != 0 and not (isinstance(data, dict) and find(data, "Summary") is not None) and not isinstance(data, list):
            print("Status request failed.", out.strip()[:2000])
            return 1
        if isinstance(data, list) and data: break
        state = str(find(data, "status") or "").lower() if isinstance(data, dict) else ""
        if (isinstance(data, dict) and find(data, "Summary") is not None) or state in ("completed", "error", "cancelled", "no_tests"):
            break
    else:
        data = None

    with open(os.path.join(ROOT, "Temp", "test_results.json"), "w", encoding="utf-8") as fh:
        fh.write(out)
    # A record's keys are capitalized or not as the summary's are (field() reads either).
    field = lambda r, key: next((v for k, v in r.items() if k.lower() == key.lower()), None)
    results = data if isinstance(data, list) else (find(data, "Results") or []) if data else []
    summary = find(data, "Summary") if isinstance(data, dict) else None
    if summary is None and results:   # (the edit-mode run prints the records alone: count them)
        states = [str(field(r, "Status")).lower() for r in results]
        summary = {"Total": len(states), "Passed": states.count("passed"), "Skipped": states.count("skipped"),
                   "Inconclusive": states.count("inconclusive"),
                   "Failed": sum(1 for x in states if x not in ("passed", "skipped", "inconclusive"))}
    if summary is None:
        print("No test result. The CLI said:")
        print(out.strip()[:2000])
        return 1

    failed = [r for r in results if str(field(r, "Status")).lower() not in ("passed", "skipped")]
    count = lambda key: summary.get(key, summary.get(key.lower(), 0))
    print("{mode}: {p}/{t} passed, {f} failed, {s} skipped{i} ({sec:.0f} s){flt}".format(
        mode=a.mode, p=count("Passed"), t=count("Total"), f=count("Failed"), s=count("Skipped"),
        i=", {} inconclusive".format(count("Inconclusive")) if count("Inconclusive") else "",
        sec=time.monotonic() - started, flt=" [filter {}]".format(a.filter) if a.filter else ""))
    for r in failed:
        print()
        print("FAILED " + (field(r, "FullName") or "?") + " (" + str(field(r, "Status")) + ")")
        message = (field(r, "Message") or "").strip()
        if message:
            message = message if len(message) <= MESSAGE_CHARS else message[:MESSAGE_CHARS] + " ..."
            print("  " + message.replace("\n", "\n  "))
        for line in project_stack(field(r, "StackTrace")):
            print("    at " + line)
    if failed:
        print()
        print("Full records: Temp/test_results.json")
    return 1 if failed or count("Failed") else 0


if __name__ == "__main__":
    sys.exit(main())
