"""Plot an NSM flight log (captures/<tag>_path.csv from NSM_RUN=path): plan view, altitude, lateral g, bank."""
import sys, csv
import matplotlib
matplotlib.use("Agg")
import matplotlib.pyplot as plt
rows = list(csv.DictReader(open(sys.argv[1])))
t = [float(r["t"]) for r in rows]; x = [float(r["x"]) for r in rows]; y = [float(r["y"]) for r in rows]; z = [float(r["z"]) for r in rows]
g = [float(r["glat"]) for r in rows]; bank = [float(r["bank"]) for r in rows]; spd = [float(r["speed"]) for r in rows]
fig, ax = plt.subplots(2, 2, figsize=(13, 8))
ax[0][0].plot(x, [-v for v in z]); ax[0][0].set_aspect("equal"); ax[0][0].set_title("plan view (m)")
ax[0][1].plot(t, y); ax[0][1].set_title("altitude (m)"); ax[0][1].set_xlabel("s"); ax[0][1].grid(alpha=.3)
ax[1][0].plot(t, g); ax[1][0].set_title("lateral g"); ax[1][0].set_xlabel("s"); ax[1][0].grid(alpha=.3)
ax[1][1].plot(t, spd); ax[1][1].set_title("speed (m/s)"); ax[1][1].set_xlabel("s"); ax[1][1].grid(alpha=.3)
plt.tight_layout(); plt.savefig(sys.argv[2], dpi=90)
d = [abs(g[i + 1] - g[i]) / max(t[i + 1] - t[i], 1e-3) for i in range(len(g) - 1)]
print(f"max |g| {max(abs(v) for v in g):.2f}, max jerk {max(d):.2f} g/s, max alt after 8 s {max(y[i] for i in range(len(t)) if t[i] > 8):.1f}, final alt {y[-1]:.1f}")
