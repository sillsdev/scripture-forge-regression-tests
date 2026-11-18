#!/usr/bin/env python3
"""Turn an NUnit 3 results file (SFTests.xml) into a self-contained HTML report.

Usage:
    python3 nunit_report.py                  # SFTests.xml -> TestReport.html (next to this script)
    python3 nunit_report.py path/to/run.xml  # explicit input, output alongside it
    python3 nunit_report.py -o out.html --open

Only the Python standard library is used, so it runs on any Python 3.8+.
"""

import argparse
import html
import os
import re
import sys
import webbrowser
import xml.etree.ElementTree as ET
from datetime import datetime

HERE = os.path.dirname(os.path.abspath(__file__))
DEFAULT_INPUTS = ["SFTests.xml", "TestResult.xml"]

# ---------------------------------------------------------------------------
# Parsing
# ---------------------------------------------------------------------------


def text_of(node, path):
    """Return the stripped text of the first element at path, or ''."""
    if node is None:
        return ""
    found = node.find(path)
    return (found.text or "").strip() if found is not None else ""


def parse_duration(value):
    try:
        return float(value)
    except (TypeError, ValueError):
        return 0.0


def fmt_duration(seconds):
    seconds = int(round(seconds))
    if seconds < 60:
        return f"{seconds}s"
    minutes, seconds = divmod(seconds, 60)
    if minutes < 60:
        return f"{minutes}m {seconds:02d}s"
    hours, minutes = divmod(minutes, 60)
    return f"{hours}h {minutes:02d}m {seconds:02d}s"


def parse_time(value):
    """NUnit writes '2026-09-23 18:57:39Z' at run level and ISO 8601 with seven
    fractional digits elsewhere. Returns a datetime or None."""
    if not value:
        return None
    value = re.sub(r"\.\d+Z$", "Z", value.strip())
    for pattern in ("%Y-%m-%d %H:%M:%SZ", "%Y-%m-%dT%H:%M:%SZ"):
        try:
            return datetime.strptime(value, pattern)
        except ValueError:
            continue
    return None


def fmt_time(value):
    parsed = parse_time(value)
    return parsed.strftime("%Y-%m-%d %H:%M:%S UTC") if parsed else (value or "")


def fmt_clock(value):
    parsed = parse_time(value)
    return parsed.strftime("%H:%M:%S") if parsed else (value or "")


def parse_run(path):
    tree = ET.parse(path)
    run = tree.getroot()
    if run.tag != "test-run":
        sys.exit(f"{path}: expected an NUnit 3 <test-run> document, found <{run.tag}>")

    summary = {
        "name": run.get("name", ""),
        "result": run.get("result", ""),
        "total": int(run.get("total", 0)),
        "passed": int(run.get("passed", 0)),
        "failed": int(run.get("failed", 0)),
        "skipped": int(run.get("skipped", 0)),
        "inconclusive": int(run.get("inconclusive", 0)),
        "warnings": int(run.get("warnings", 0)),
        "start": fmt_time(run.get("start-time", "")),
        "end": fmt_time(run.get("end-time", "")),
        "duration": fmt_duration(parse_duration(run.get("duration"))),
        "filter": describe_filter(run.find("filter")),
        "engine": run.get("engine-version", ""),
    }

    cases = []
    for case in run.iter("test-case"):
        failure = case.find("failure")
        categories = [
            p.get("value", "")
            for p in case.findall("properties/property")
            if p.get("name") == "Category"
        ]
        cases.append(
            {
                "name": case.get("name", ""),
                "fullname": case.get("fullname", ""),
                "result": case.get("result", ""),
                "label": case.get("label", ""),
                "site": case.get("site", ""),
                "categories": categories,
                "start": fmt_time(case.get("start-time", "")),
                "clock": fmt_clock(case.get("start-time", "")),
                "seconds": parse_duration(case.get("duration")),
                "message": text_of(failure, "message"),
                "stack": text_of(failure, "stack-trace"),
                "reason": text_of(case.find("reason"), "message"),
                "output": text_of(case, "output"),
                "asserts": case.get("asserts", "0"),
            }
        )

    # Fixture- and suite-level failures (constructor, OneTimeSetUp) are reported on
    # the <test-suite>, and every child test just says "OneTimeSetUp: ...".
    suite_failures = []
    for suite in run.iter("test-suite"):
        failure = suite.find("failure")
        message = text_of(failure, "message")
        if failure is None or message in ("", "One or more child tests had errors"):
            continue
        suite_failures.append(
            {
                "name": suite.get("fullname") or suite.get("name", ""),
                "site": suite.get("site", ""),
                "message": message,
                "stack": text_of(failure, "stack-trace"),
                "output": text_of(suite, "output"),
            }
        )

    return summary, cases, suite_failures


def describe_filter(node):
    """Flatten NUnit's <filter> tree into something like 'test ~ SFTests and cat == Daily'."""
    if node is None or len(node) == 0:
        return "all tests"

    def walk(el):
        tag = el.tag
        if tag in ("and", "or"):
            return f" {tag} ".join(walk(child) for child in el)
        if tag == "not":
            return "not " + walk(el[0])
        op = "~" if el.get("re") == "1" else "=="
        return f"{tag} {op} {(el.text or '').strip()}"

    return " and ".join(walk(child) for child in node)


# ---------------------------------------------------------------------------
# Rendering
# ---------------------------------------------------------------------------

STATUS_CLASS = {
    "Passed": "passed",
    "Failed": "failed",
    "Skipped": "skipped",
    "Inconclusive": "inconclusive",
    "Warning": "warning",
}

CSS = """
:root {
  --bg: #fafafa; --fg: #1f2328; --muted: #656d76; --line: #d0d7de; --card: #fff;
  --passed: #1a7f37; --failed: #cf222e; --skipped: #9a6700; --inconclusive: #6e7781;
  --passed-bg: #dafbe1; --failed-bg: #ffebe9; --skipped-bg: #fff8c5; --inconclusive-bg: #eaeef2;
  --pre-bg: #f6f8fa;
}
@media (prefers-color-scheme: dark) {
  :root {
    --bg: #0d1117; --fg: #e6edf3; --muted: #8b949e; --line: #30363d; --card: #161b22;
    --passed: #3fb950; --failed: #f85149; --skipped: #d29922; --inconclusive: #8b949e;
    --passed-bg: #12261e; --failed-bg: #2d1416; --skipped-bg: #2a2111; --inconclusive-bg: #21262d;
    --pre-bg: #0d1117;
  }
}
* { box-sizing: border-box; }
body { margin: 0; padding: 1.5rem; background: var(--bg); color: var(--fg);
       font: 14px/1.45 system-ui, -apple-system, "Segoe UI", Roboto, sans-serif; }
h1 { font-size: 1.4rem; margin: 0 0 .25rem; }
.meta { color: var(--muted); margin-bottom: 1rem; }
.meta span + span::before { content: " · "; }
.totals { display: flex; flex-wrap: wrap; gap: .5rem; margin-bottom: 1rem; }
.chip { border: 1px solid var(--line); border-radius: 999px; padding: .25rem .8rem; cursor: pointer;
        background: var(--card); color: var(--fg); font: inherit; }
.chip b { font-variant-numeric: tabular-nums; }
.chip.active { outline: 2px solid var(--fg); outline-offset: -2px; }
.chip.passed b { color: var(--passed); } .chip.failed b { color: var(--failed); }
.chip.skipped b { color: var(--skipped); } .chip.inconclusive b { color: var(--inconclusive); }
.bar { display: flex; height: 8px; border-radius: 4px; overflow: hidden; background: var(--line); margin-bottom: 1rem; }
.bar div { height: 100%; }
.bar .passed { background: var(--passed); } .bar .failed { background: var(--failed); }
.bar .skipped { background: var(--skipped); } .bar .inconclusive { background: var(--inconclusive); }
.toolbar { display: flex; gap: .75rem; align-items: center; flex-wrap: wrap; margin-bottom: 1rem; }
input[type=search] { flex: 1 1 16rem; padding: .4rem .6rem; border: 1px solid var(--line); border-radius: 6px;
                     background: var(--card); color: var(--fg); font: inherit; }
label.toggle { color: var(--muted); user-select: none; }
.alert { border-left: 4px solid var(--failed); background: var(--failed-bg); padding: .75rem 1rem; margin-bottom: 1rem;
         border-radius: 0 6px 6px 0; }
.alert h2 { margin: 0 0 .25rem; font-size: 1rem; }
table { width: 100%; table-layout: fixed; border-collapse: collapse; background: var(--card); border: 1px solid var(--line); border-radius: 6px; }
col.c-result { width: 9rem; } col.c-start { width: 7rem; } col.c-dur { width: 7rem; }
@media (max-width: 700px) { col.c-start { width: 0; } th:nth-child(3), td.num:nth-child(3) { display: none; } }
th, td { text-align: left; padding: .5rem .75rem; border-top: 1px solid var(--line); vertical-align: top; }
th { border-top: 0; color: var(--muted); font-weight: 600; position: sticky; top: 0; background: var(--card); }
tr.case { cursor: pointer; }
tr.case:hover td { background: color-mix(in srgb, var(--fg) 4%, transparent); }
tr.case.hidden, tr.detail.hidden { display: none; }
.status { display: inline-block; min-width: 5.5rem; text-align: center; border-radius: 4px; padding: .1rem .4rem;
          font-weight: 600; font-size: .85em; }
.status.passed { color: var(--passed); background: var(--passed-bg); }
.status.failed { color: var(--failed); background: var(--failed-bg); }
.status.skipped { color: var(--skipped); background: var(--skipped-bg); }
.status.inconclusive, .status.warning { color: var(--inconclusive); background: var(--inconclusive-bg); }
td.num { text-align: right; font-variant-numeric: tabular-nums; white-space: nowrap; }
td.name { font-weight: 600; }
.cat { color: var(--muted); font-weight: 400; margin-left: .5rem; font-size: .9em; }
td.name { overflow: hidden; }
.first-line { color: var(--muted); font-weight: 400; display: block; white-space: nowrap; overflow: hidden;
              text-overflow: ellipsis; }
tr.detail td { background: var(--pre-bg); padding: .75rem 1rem 1rem 2.5rem; overflow: hidden; }
tr.detail h3 { margin: .75rem 0 .25rem; font-size: .9rem; color: var(--muted); text-transform: uppercase; letter-spacing: .03em; }
tr.detail h3:first-child { margin-top: 0; }
pre { margin: 0; padding: .75rem; background: var(--card); border: 1px solid var(--line); border-radius: 6px;
      overflow-x: auto; white-space: pre-wrap; word-break: break-word; font: 12px/1.5 ui-monospace, SFMono-Regular,
      Menlo, Consolas, monospace; max-height: 60vh; overflow-y: auto; }
pre.log .ts { color: var(--muted); }
details summary { cursor: pointer; color: var(--muted); }
.empty { padding: 2rem; text-align: center; color: var(--muted); }
footer { margin-top: 1.5rem; color: var(--muted); font-size: .85em; }
"""

JS = """
(function () {
  const rows = Array.from(document.querySelectorAll('tr.case'));
  const chips = Array.from(document.querySelectorAll('.chip[data-status]'));
  const search = document.getElementById('search');
  const expandAll = document.getElementById('expand-all');
  const empty = document.getElementById('empty');
  let status = 'all';

  function apply() {
    const q = search.value.trim().toLowerCase();
    let shown = 0;
    for (const row of rows) {
      const detail = row.nextElementSibling;
      const matchStatus = status === 'all' || row.dataset.status === status;
      const matchText = !q || row.dataset.search.includes(q);
      const show = matchStatus && matchText;
      row.classList.toggle('hidden', !show);
      if (!show) detail.classList.add('hidden');
      else if (expandAll.checked) detail.classList.remove('hidden');
      if (show) shown++;
    }
    empty.hidden = shown > 0;
    chips.forEach(c => c.classList.toggle('active', c.dataset.status === status));
  }

  chips.forEach(c => c.addEventListener('click', () => { status = c.dataset.status; apply(); }));
  search.addEventListener('input', apply);
  expandAll.addEventListener('change', () => {
    rows.forEach(r => { if (!r.classList.contains('hidden')) r.nextElementSibling.classList.toggle('hidden', !expandAll.checked); });
  });
  rows.forEach(r => r.addEventListener('click', () => r.nextElementSibling.classList.toggle('hidden')));

  // ?status=failed opens the report pre-filtered.
  const wanted = new URLSearchParams(location.search).get('status');
  if (wanted && chips.some(c => c.dataset.status === wanted)) status = wanted;
  apply();
})();
"""


def esc(value):
    return html.escape(value or "", quote=True)


def render_log(text):
    """Dim the leading UTC timestamp that SFTests.Log() puts on every line."""
    out = []
    for line in text.splitlines():
        if len(line) > 21 and line[4] == "-" and line[10] == " " and line[19] == "Z" and line[20] == " ":
            out.append(f'<span class="ts">{esc(line[:20])}</span> {esc(line[21:])}')
        else:
            out.append(esc(line))
    return "\n".join(out)


def render_detail(case):
    parts = []
    if case["message"]:
        parts.append(f"<h3>Failure</h3><pre>{esc(case['message'])}</pre>")
    if case["reason"]:
        parts.append(f"<h3>Reason</h3><pre>{esc(case['reason'])}</pre>")
    if case["stack"]:
        parts.append(
            "<details><summary>Stack trace</summary>"
            f"<pre>{esc(case['stack'])}</pre></details>"
        )
    if case["output"]:
        lines = case["output"].count("\n") + 1
        parts.append(f"<h3>Output ({lines} lines)</h3><pre class=\"log\">{render_log(case['output'])}</pre>")
    if not parts:
        parts.append('<span class="empty">No output was captured for this test.</span>')
    return "".join(parts)


def render_case(case):
    status = case["result"]
    cls = STATUS_CLASS.get(status, "inconclusive")
    label = status if not case["label"] else f"{status}: {case['label']}"
    first_line = (case["message"] or case["reason"]).splitlines()[0] if (case["message"] or case["reason"]) else ""
    categories = "".join(f'<span class="cat">{esc(c)}</span>' for c in case["categories"])
    search_blob = " ".join([case["name"], status, *case["categories"], case["message"], case["reason"]]).lower()
    return (
        f'<tr class="case" data-status="{cls}" data-search="{esc(search_blob)}">'
        f'<td><span class="status {cls}">{esc(label)}</span></td>'
        f'<td class="name">{esc(case["name"])}{categories}'
        + (f'<span class="first-line">{esc(first_line)}</span>' if first_line else "")
        + f'</td><td class="num" title="{esc(case["start"])}">{esc(case["clock"])}</td><td class="num">{fmt_duration(case["seconds"])}</td></tr>'
        f'<tr class="detail hidden"><td colspan="4">{render_detail(case)}</td></tr>'
    )


def render_suite_failures(failures):
    if not failures:
        return ""
    blocks = []
    for f in failures:
        where = f" ({f['site']})" if f["site"] else ""
        blocks.append(
            f"<div class=\"alert\"><h2>Fixture failure in {esc(f['name'])}{where}</h2>"
            f"<pre>{esc(f['message'])}</pre>"
            + (f"<details><summary>Stack trace</summary><pre>{esc(f['stack'])}</pre></details>" if f["stack"] else "")
            + (
                f"<details><summary>Fixture output</summary><pre class=\"log\">{render_log(f['output'])}</pre></details>"
                if f["output"]
                else ""
            )
            + "</div>"
        )
    return "".join(blocks)


def render(summary, cases, suite_failures, source_path):
    total = max(summary["total"], 1)
    counts = [
        ("passed", "Passed", summary["passed"]),
        ("failed", "Failed", summary["failed"]),
        ("skipped", "Skipped", summary["skipped"]),
        ("inconclusive", "Inconclusive", summary["inconclusive"]),
    ]
    bar = "".join(
        f'<div class="{cls}" style="width:{100 * n / total:.2f}%" title="{label}: {n}"></div>'
        for cls, label, n in counts
        if n
    )
    chips = f'<button class="chip active" data-status="all">All <b>{summary["total"]}</b></button>' + "".join(
        f'<button class="chip {cls}" data-status="{cls}">{label} <b>{n}</b></button>' for cls, label, n in counts
    )
    rows = "".join(render_case(c) for c in cases)
    generated = datetime.now().strftime("%Y-%m-%d %H:%M:%S")
    title = f"SF test results {summary['start'][:10]}".strip()

    return f"""<!doctype html>
<html lang="en">
<head>
<meta charset="utf-8">
<meta name="viewport" content="width=device-width, initial-scale=1">
<title>{esc(title)}</title>
<style>{CSS}</style>
</head>
<body>
<h1>Scripture Forge test results <span class="status {STATUS_CLASS.get(summary['result'], 'inconclusive')}">{esc(summary['result'])}</span></h1>
<div class="meta">
  <span>{esc(summary['name'])}</span>
  <span>started {esc(summary['start'])}</span>
  <span>ran {esc(summary['duration'])}</span>
  <span>filter: {esc(summary['filter'])}</span>
</div>
<div class="bar">{bar}</div>
<div class="totals">{chips}</div>
{render_suite_failures(suite_failures)}
<div class="toolbar">
  <input id="search" type="search" placeholder="Filter by test name, category, or failure text">
  <label class="toggle"><input id="expand-all" type="checkbox"> Expand all</label>
</div>
<table>
<colgroup><col class="c-result"><col><col class="c-start"><col class="c-dur"></colgroup>
<thead><tr><th>Result</th><th>Test</th><th>Started (UTC)</th><th>Duration</th></tr></thead>
<tbody>{rows}</tbody>
</table>
<div id="empty" class="empty" hidden>No tests match the current filter.</div>
<footer>Generated {esc(generated)} from {esc(source_path)} · NUnit engine {esc(summary['engine'])} · click a row to see its log</footer>
<script>{JS}</script>
</body>
</html>
"""


# ---------------------------------------------------------------------------
# Main
# ---------------------------------------------------------------------------


def find_default_input():
    for name in DEFAULT_INPUTS:
        candidate = os.path.join(HERE, name)
        if os.path.exists(candidate):
            return candidate
    sys.exit(f"No results file found. Looked for {', '.join(DEFAULT_INPUTS)} in {HERE}. Run the tests first or pass a path.")


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("input", nargs="?", help="NUnit 3 results XML (default: SFTests.xml next to this script)")
    parser.add_argument("-o", "--output", help="HTML file to write (default: TestReport.html next to the input)")
    parser.add_argument("--open", action="store_true", help="open the report in your browser afterwards")
    args = parser.parse_args()

    source = os.path.abspath(args.input) if args.input else find_default_input()
    output = os.path.abspath(args.output) if args.output else os.path.join(os.path.dirname(source), "TestReport.html")

    summary, cases, suite_failures = parse_run(source)
    with open(output, "w", encoding="utf-8") as fh:
        fh.write(render(summary, cases, suite_failures, os.path.relpath(source, os.path.dirname(output))))

    print(
        f"{output}: {summary['total']} tests, {summary['passed']} passed, {summary['failed']} failed, "
        f"{summary['skipped']} skipped ({summary['duration']})"
    )
    if args.open:
        webbrowser.open("file://" + output)


if __name__ == "__main__":
    main()
