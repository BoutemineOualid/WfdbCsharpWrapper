"""Render VSTest TRX counts and failures in the GitHub Actions run summary."""

import os
import sys
from html import escape
from pathlib import Path
from xml.etree import ElementTree


def summarize(directory, target):
    lines = [f"## WFDB test results for {target}", ""]
    reports = sorted(directory.rglob("*.trx"))
    if not reports:
        return "\n".join(lines + ["No TRX report was produced. See the job log for details."])

    totals = {key: 0 for key in ("total", "passed", "failed")}
    skipped = 0
    failures = []
    for report in reports:
        root = ElementTree.parse(report).getroot()
        counters = root.find("{*}ResultSummary/{*}Counters")
        for key in totals:
            totals[key] += int(counters.get(key, 0))
        results = root.findall("{*}Results/{*}UnitTestResult")
        # VSTest can report skipped tests in the result entries alone.
        skipped += max(int(counters.get("notExecuted", 0)),
                       sum(result.get("outcome") in ("NotExecuted", "Skipped") for result in results))
        for result in results:
            if result.get("outcome") == "Failed":
                failures.append(result.get("testName", "(unnamed test)"))

    other = totals["total"] - totals["passed"] - totals["failed"] - skipped
    lines.extend([
        "| Total | Passed | Failed | Skipped | Other |",
        "| ---: | ---: | ---: | ---: | ---: |",
        f"| {totals['total']} | {totals['passed']} | {totals['failed']} | {skipped} | {other} |",
        "",
        "Download this job's TRX artifact for the full results and failure messages.",
    ])
    if failures:
        lines.extend(["", "### Failed tests", "", "<pre>", escape("\n".join(failures)), "</pre>"])
    return "\n".join(lines)


if __name__ == "__main__":
    with Path(os.environ["GITHUB_STEP_SUMMARY"]).open("a", encoding="utf-8") as summary:
        print(summarize(Path(sys.argv[1]), os.environ["TEST_TARGET"]), file=summary)
