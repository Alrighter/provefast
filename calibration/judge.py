import csv, math, statistics as st, sys
from math import comb
def p(b, c):
    lo, hi = sum(y < x for x, y in zip(b, c)), sum(y > x for x, y in zip(b, c)); n = lo + hi
    return 1 if n == 0 else min(1, 2 * sum(comb(n, i) for i in range(min(lo, hi) + 1)) / 2 ** n)
def verdict(b, c, eff): return p(b, c) < .05 and abs(st.median(y / x for x, y in zip(b, c)) - 1) >= eff
def wilson(k, n):
    z = 1.96; q = k / n; d = 1 + z*z/n; m = (q + z*z/2/n) / d; h = z * math.sqrt(q*(1-q)/n + z*z/4/n/n) / d
    return f"{100*max(0,m-h):.0f}-{100*(m+h):.0f}%"
N = int(sys.argv[1])
for path in sys.argv[2:]:
    rows = [r for r in csv.DictReader(open(path)) if r["ns"] and r["cpu"]]
    x = [float(r["ns"]) for r in rows]; a = [float(r["bytes"]) for r in rows]; cpu = [float(r["cpu"]) for r in rows]; ms = st.median(float(r["process_ms"]) for r in rows)
    gap = round(120000 / ms)
    print(f"\n{path}: {len(x)} runs, CPU median {st.median(cpu):.0f}% (min {min(cpu):.0f}, max {max(cpu):.0f}), process {ms:.0f} ms, ns median {st.median(x):.0f} min {min(x):.0f} max {max(x):.0f}")
    for label, v, eff in (("time", x, .03), ("memory", a, .01)):
        seq = [(v[i:i+N], v[i+N+gap:i+2*N+gap]) for i in range(0, len(v) - 2*N - gap + 1, N)]
        adj = [(v[i:i+N], v[i+N:i+2*N]) for i in range(0, len(v) - 2*N + 1, 2*N)]
        alt = [([v[i+2*k+(k%2)] for k in range(N)], [v[i+2*k+1-(k%2)] for k in range(N)]) for i in range(0, len(v) - 2*N + 1, 2*N)]
        one = [(v[i], v[i+1+gap]) for i in range(0, len(v) - gap - 1)]
        k1 = sum(abs(c/b-1) >= .05 for b, c in one)
        print(f"  {label}: one run, 2 min, one run: >=5% apart {k1}/{len(one)} = {k1/len(one):.0%}")
        for name, plan in ((f"{N}, 2 min pause, {N}", seq), (f"{N} then {N}", adj), ("alternating", alt)):
            k = sum(verdict(b, c, eff) for b, c in plan); k5 = sum(abs(st.median(c)/st.median(b)-1) >= .05 for b, c in plan)
            print(f"  {label}: {name:20} n={len(plan):3} false verdicts {k} = {k/len(plan):.0%} (95% {wilson(k, len(plan))}); medians >=5% apart {k5/len(plan):.0%}")
    v = x
    for factor in (.95, .9, .8, .67, .5):
        alt = [([v[i+2*k+(k%2)] for k in range(N)], [factor * v[i+2*k+1-(k%2)] for k in range(N)]) for i in range(0, len(v) - 2*N + 1, 2*N)]
        good = sum(verdict(b, c, .03) and st.median(y/x for x, y in zip(b, c)) < 1 for b, c in alt); bad = sum(verdict(b, c, .03) and st.median(y/x for x, y in zip(b, c)) > 1 for b, c in alt)
        print(f"  planted {factor}x: found {good}/{len(alt)} = {good/len(alt):.0%}, wrong way {bad}")
