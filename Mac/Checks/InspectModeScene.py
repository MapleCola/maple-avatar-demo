"""Check --mode-scene logs and report observations, never a rate of occurrence.

python3 Mac/Checks/InspectModeScene.py [--record] /path/to/scene*.log
Use the same prefix for .log and .mp4 when checking a recording.
"""
import argparse
import math
from pathlib import Path

PHASES = {
    "free": ["open", "narrow"], "work": ["quiet", "active", "switch"],
    "video": ["open", "partial", "covered", "return"],
    **{key: [key] for key in ("game", "boss", "hunt", "rest")},
}
FIELDS = "lane x y art face travel seated indoors greeting covered pace1000 lift video game corner friend".split()


def require(ok, reason):
    if not ok:
        raise ValueError(reason)


def inspect(lines, recording=False):
    phases, events, verdicts = {}, [], []
    last = -1
    start = stop = decision = arranged = None
    for number, line in enumerate(lines):
        if line == "recording own windows":
            require(start is None, "duplicate recorder start")
            start = number
        if line == "finished":
            require(stop is None, "duplicate recorder finish")
            stop = number
        require("FAIL" not in line and "record error" not in line, "app reported failure")
        if not line.startswith("mode-scene "):
            continue
        _, tag, *row = line.split()
        if tag == "greeting":
            arranged = number
        if tag == "verdict":
            verdicts.append(row)
            decision = number
        if tag not in ("sample", "phase"):
            continue
        t, name = float(row[0]), row[1]
        require(math.isfinite(t) and t >= max(last, 0) and decision is None, "invalid timeline")
        last = t
        if tag == "phase":
            require(name not in phases, "duplicate phase")
            phases[name] = []
            continue
        require(phases and name == next(reversed(phases)) and len(row) == len(FIELDS)+2, "invalid sample")
        values = dict(zip(FIELDS, map(int, row[2:])))
        require(0 <= values["pace1000"] <= 1000 and all(values[k] in (0, 1)
                for k in FIELDS[6:] if k != "pace1000"), "invalid diagnostic")
        phases[name].append((t, values))
    require(len(verdicts) == 1 and len(verdicts[0]) == 6, "missing or ambiguous verdict")
    passed, mode, count_label, n, frames_label, frames = verdicts[0]
    count = int(n)
    require(passed == "true" and count_label == "count" and count in (1, 2, 6)
            and frames_label == "frames" and int(frames) > 0, "invalid verdict")
    require(list(phases) == PHASES.get(mode), "incomplete phase sequence")
    if recording or start is not None or stop is not None:
        require(start is not None and stop is not None and start < decision < stop, "unfinished recording")
    summary = []
    for name, rows in phases.items():
        require({p["lane"] for _, p in rows} == set(range(count)), "missing lane in "+name)
        previous, observed, exposed = {}, {}, set()
        mixed_rest = None
        sample = {}
        for t, p in rows:
            lane = p["lane"]
            if p["video"]:
                require(mode == "video" and name != "covered", "watching an unavailable video")
            if p["game"]:
                require(mode == "game", "watching outside game mode")
            if p["friend"]:
                require(p["greeting"] and not p["covered"], "hidden or detached gesture")
                if not previous.get(lane, {}).get("friend"):
                    events.append(f'{t:.2f}s #{lane} A{p["art"]:02d} E{p["face"]:02d}')
            previous[lane] = p
            if not p["covered"]:
                exposed.add(lane)
            for key in ("video", "game", "corner", "lift", "indoors", "seated"):
                if p[key] and not p["covered"]:
                    observed.setdefault(key, set()).add(lane)
            if mode == "rest" and mixed_rest is None and not p["covered"]:
                # Only compare samples from the same tick. A pose from an
                # earlier callback might have ended before the next one.
                sample.setdefault(t, set()).add("in" if p["indoors"] else "out" if p["seated"] else "moving")
                if {"in", "out"} <= sample[t]:
                    mixed_rest = t
        seen = " ".join(f"{key}={sorted(lanes)}" for key, lanes in sorted(observed.items()))
        summary.append(f"{name} not-fully-masked={sorted(exposed)} {seen}".rstrip())
        if mode == "rest":
            summary.append(f"indoor and seated outside together at {mixed_rest:.2f}s" if mixed_rest is not None
                           else "indoor and seated outside together not sampled")
    if mode == "work":
        before = min(p["pace1000"] for _, p in phases["quiet"])
        after = max(p["pace1000"] for key in ("active", "switch") for _, p in phases[key])
        require(before <= 350 and after >= 700, "missing pace contrast")
        summary.append(f"pace per mille {before} -> {after}")
    if arranged is not None:
        require(mode == "hunt" and count == 2 and events, "missing arranged gesture")
    return [f"{mode} count={count} frames={frames}", *summary, *events]


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--record", action="store_true", help="require own-window start, finish and a nonempty .mp4")
    parser.add_argument("logs", nargs="+", type=Path)
    args = parser.parse_args()
    failures = 0
    for path in args.logs:
        try:
            report = inspect(path.read_text().splitlines(), args.record)
            if args.record:
                movie = path.with_suffix(".mp4")
                require(movie.is_file() and movie.stat().st_size > 0, "missing recording")
            print(path.name, "PASS", "\n  ".join(report))
        except (OSError, ValueError, IndexError) as exc:
            failures += 1
            print(path.name, "FAIL", exc)
    return int(failures > 0)


if __name__ == "__main__":
    raise SystemExit(main())
