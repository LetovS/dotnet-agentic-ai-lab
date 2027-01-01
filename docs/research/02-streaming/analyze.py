"""Validate the three original streaming reports and regenerate derived CSVs.

Python 3.10+; standard library only. Run from any working directory:
    python docs/research/02-streaming/analyze.py
"""
from pathlib import Path
import csv
import hashlib
import json
import statistics

ROOT = Path(__file__).resolve().parent
RESULTS = ROOT / "results"
FILES = (
    ("pilot", "streaming-chat-20270101-220750.json"),
    ("chat", "streaming-chat-20270101-220851.json"),
    ("conversation", "streaming-conversation-20270101-221309.json"),
)
EXPECTED_SCRIPT_SHA = "E48226F8FD970F9D87EAA8F356AF54A29A2F970BE362C9BE0A95BF64652887A4"

def digest(text):
    return hashlib.sha256(text.encode("utf-8")).hexdigest().upper()

def percentile(values, p):
    """Linear interpolation between adjacent sorted observations."""
    values = sorted(values)
    rank = (len(values) - 1) * p
    low = int(rank)
    high = min(low + 1, len(values) - 1)
    return values[low] + (values[high] - values[low]) * (rank - low)

def verify_run(run):
    assert run["success"] and run["statusCode"] == 200 and run["error"] is None
    assert digest(run["response"]) == run["responseSha256"]
    assert len(run["response"].encode("utf-16-le")) // 2 == run["responseChars"]
    if run["mode"] == "streaming":
        chunks = run["chunks"]
        assert len(chunks) == run["chunkCount"]
        assert "".join(c["text"] for c in chunks) == run["response"]
        assert [c["index"] for c in chunks] == list(range(1, len(chunks) + 1))
        assert chunks[0]["elapsedMs"] == run["firstChunkMs"]
        assert chunks[-1]["elapsedMs"] == run["lastChunkMs"]
        assert run["headersMs"] <= run["firstChunkMs"] <= run["lastChunkMs"]
        assert run["lastChunkMs"] <= run["completedMs"] <= run["totalMs"]
        assert chunks[0]["gapMs"] is None
        for previous, current in zip(chunks, chunks[1:]):
            assert current["gapMs"] >= 0
            assert abs(current["elapsedMs"] - previous["elapsedMs"] - current["gapMs"]) < 0.002
    else:
        assert not run["chunks"]
        assert run["chunkCount"] is None

def write_csv(name, rows):
    with (RESULTS / name).open("w", encoding="utf-8", newline="") as file:
        writer = csv.DictWriter(file, fieldnames=list(rows[0]))
        writer.writeheader()
        writer.writerows(rows)

def main():
    pairs = []
    summaries = []
    warmups = []
    for label, filename in FILES:
        report = json.loads((RESULTS / filename).read_text(encoding="utf-8-sig"))
        assert report["error"] is None
        assert report["scriptSha256"] == EXPECTED_SCRIPT_SHA
        assert report["gitCommit"] == "42e0849"
        assert report["modelLabel"] == "qwen2.5:3b"
        assert report["contextLengthLabel"] == 4096
        assert len(report["runs"]) == report["pairs"] * 4
        for run in report["runs"]:
            verify_run(run)
        measured = [r for r in report["runs"] if r["phase"] == "measurement"]
        buffered = [r for r in measured if r["mode"] == "buffered"]
        streaming = [r for r in measured if r["mode"] == "streaming"]
        assert len(buffered) == len(streaming) == report["pairs"]
        for pair in range(1, report["pairs"] + 1):
            b = next(r for r in buffered if r["pair"] == pair)
            s = next(r for r in streaming if r["pair"] == pair)
            order = ", ".join(r["mode"] for r in measured if r["pair"] == pair)
            assert b["response"] == s["response"]
            comparison = next(c for c in report["comparisons"] if c["pair"] == pair)
            assert comparison["sameText"]
            assert comparison["order"] == order
            for key, value in (("bufferedTotalMs", b["totalMs"]),
                               ("streamingTotalMs", s["totalMs"]),
                               ("streamingFirstChunkMs", s["firstChunkMs"])):
                assert abs(comparison[key] - value) < 0.002
            pairs.append({
                "series": label, "pair": pair, "order": order,
                "buffered_total_ms": b["totalMs"],
                "streaming_first_chunk_ms": s["firstChunkMs"],
                "streaming_total_ms": s["totalMs"],
                "streaming_minus_buffered_ms": round(s["totalMs"] - b["totalMs"], 3),
                "first_text_gain_ms": round(b["totalMs"] - s["firstChunkMs"], 3),
                "response_chars": b["responseChars"],
                "streaming_chunks": s["chunkCount"],
                "same_text": True,
                "response_sha256": b["responseSha256"],
            })
            for m in (b, s):
                w = next(r for r in report["runs"] if r["phase"] == "warmup"
                         and r["mode"] == m["mode"] and r["pair"] == pair)
                warmups.append({
                    "series": label, "pair": pair, "mode": m["mode"],
                    "warmup_chars": w["responseChars"],
                    "measurement_chars": m["responseChars"],
                    "warmup_ms": w["totalMs"],
                    "measurement_ms": m["totalMs"],
                    "same_text": w["response"] == m["response"],
                    "warmup_sha256": w["responseSha256"],
                    "measurement_sha256": m["responseSha256"],
                })
        avg_b = statistics.mean(r["totalMs"] for r in buffered)
        avg_s = statistics.mean(r["totalMs"] for r in streaming)
        first = [r["firstChunkMs"] for r in streaming]
        avg_f = statistics.mean(first)
        gaps = [c["gapMs"] for r in streaming for c in r["chunks"] if c["gapMs"] is not None]
        stats = {
            "series": label, "pairs": report["pairs"],
            "buffered_mean_ms": avg_b, "streaming_mean_ms": avg_s,
            "first_chunk_mean_ms": avg_f, "first_chunk_min_ms": min(first),
            "first_chunk_max_ms": max(first),
            "first_text_ratio": avg_b / avg_f,
            "first_text_reduction_pct": (1 - avg_f / avg_b) * 100,
            "total_time_change_pct": (avg_s / avg_b - 1) * 100,
            "mean_first_text_gain_ms": avg_b - avg_f,
            "mean_total_time_delta_ms": avg_s - avg_b,
            "buffered_headers_mean_ms": statistics.mean(r["headersMs"] for r in buffered),
            "streaming_headers_mean_ms": statistics.mean(r["headersMs"] for r in streaming),
            "gap_count": len(gaps), "gap_mean_ms": statistics.mean(gaps),
            "gap_median_ms": statistics.median(gaps), "gap_p95_ms": percentile(gaps, 0.95),
            "gap_min_ms": min(gaps), "gap_max_ms": max(gaps),
            "gaps_above_100_ms": sum(g > 100 for g in gaps),
            "last_chunk_to_completed_mean_ms": statistics.mean(
                r["completedMs"] - r["lastChunkMs"] for r in streaming),
            "completed_to_eof_mean_ms": statistics.mean(
                r["totalMs"] - r["completedMs"] for r in streaming),
        }
        summaries.append({k: round(v, 6) if isinstance(v, float) else v for k, v in stats.items()})
    write_csv("pairs.csv", pairs)
    write_csv("summary.csv", summaries)
    write_csv("warmup-comparison.csv", warmups)
    print(f"Verified {len(pairs)} measured pairs and {len(warmups)} warmups.")
    print("All recorded response hashes and SSE reconstructions are valid.")
    script = ROOT.parents[2] / "tests" / "experiments" / "Measure-ChatStreaming.ps1"
    if script.is_file():
        actual = hashlib.sha256(script.read_bytes()).hexdigest().upper()
        print(f"Experiment script SHA256 matches: {actual == EXPECTED_SCRIPT_SHA}")
        print(f"Script SHA256: {actual}")

if __name__ == "__main__":
    main()
