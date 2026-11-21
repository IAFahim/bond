#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/.."
export DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1

echo "=== Building current Bond.Tests (net10.0 Release) ==="
dotnet build tests/Bond.Tests/Bond.Tests.csproj -c Release -v quiet --nologo

BASE_DLL="baseline-bin/Bond.Tests.dll"
CURR_DLL="tests/Bond.Tests/bin/Release/net10.0/Bond.Tests.dll"

[ -f "$BASE_DLL" ] || { echo "missing $BASE_DLL" >&2; exit 1; }
[ -f "$CURR_DLL" ] || { echo "missing $CURR_DLL" >&2; exit 1; }

python3 - "$BASE_DLL" "$CURR_DLL" <<'PY'
import re, statistics, subprocess, sys

base_dll, curr_dll = sys.argv[1], sys.argv[2]
rounds = 5
base_rows = {}
curr_rows = {}
order = []

def run_once(dll):
    cmd = ["taskset", "-c", "0", "dotnet", dll, "bench"]
    out = subprocess.check_output(cmd, text=True)
    rows = {}
    for line in out.splitlines():
        m = re.match(r"^\s{2}(.+?)\s{2,}([0-9.]+)\s+(ns|us|ms)\s+per\s+\S+", line)
        if not m:
            continue
        name = m.group(1).strip()
        val = float(m.group(2))
        unit = m.group(3)
        ns = val if unit == "ns" else (val * 1000.0 if unit == "us" else val * 1_000_000.0)
        rows[name] = (ns, f"{val:.2f} {unit}" if unit != "ns" else f"{val:.1f} ns")
        if name not in order:
            order.append(name)
    return rows

for r in range(rounds):
    rb = run_once(base_dll)
    rc = run_once(curr_dll)
    for k, v in rb.items():
        base_rows.setdefault(k, []).append(v[0])
    for k, v in rc.items():
        curr_rows.setdefault(k, []).append(v[0])

def fmt(ns):
    if ns >= 1_000_000.0:
        return f"{ns / 1_000_000.0:7.2f} ms"
    if ns >= 1_000.0:
        return f"{ns / 1_000.0:7.2f} us"
    return f"{ns:7.1f} ns"

print(f"\n=== Pinned Core-0 A/B Bench ({rounds} alternating rounds, taskset -c 0) ===")
print(f"{'Benchmark':<58} | {'Baseline':>10} | {'Current':>10} | {'Speedup':>8}")
print("-" * 96)
for name in order:
    b = statistics.median(base_rows[name])
    c = statistics.median(curr_rows[name])
    sp = b / c if c > 0 else 0.0
    print(f"{name:<58} | {fmt(b)} | {fmt(c)} | {sp:7.2f}x")
PY
