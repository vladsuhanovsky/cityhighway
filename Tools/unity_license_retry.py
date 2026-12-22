"""One retry for GameCI entitlement timeouts before Unity starts testing."""
import json
import os
from pathlib import Path
import re
import subprocess
import time

STEPS = {
    ".github/workflows/unity-editmode.yml": "Запустить тесты Unity Edit Mode",
    ".github/workflows/unity-playmode.yml": "Запустить быстрые проверки Unity Play Mode",
}


def activation_timeout(log):
    # Never print job logs: the activation phase contains account metadata.
    log = re.sub(r"\x1b\[[0-?]*[ -/]*[@-~]", "", log)
    markers = (
        "Failed to update license file.",
        "Status: 408",
        "No valid Unity Editor license found.",
        "Application will exit with return code 198",
    )
    if any(signal in log for signal in ("<test-run ", "<test-case ", "error CS", "Test run completed")):
        return False
    for marker in markers:
        _, found, log = log.partition(marker)
        if not found:
            return False
    return True


def retry(run, repo, api, pause):
    step = STEPS.get(run["path"])
    if (not step or run["conclusion"] != "failure" or run["run_attempt"] != 1
            or (run.get("head_repository") or {}).get("full_name") != repo):
        return False
    endpoint = f"repos/{repo}/actions/runs/{int(run['id'])}"
    result = json.loads(api(endpoint + "/attempts/1/jobs"))
    jobs = [job for job in result["jobs"] if job["conclusion"] == "failure"]
    if result["total_count"] != len(result["jobs"]) or len(jobs) != 1:
        return False
    failed = [s["name"] for s in jobs[0]["steps"] or [] if s["conclusion"] == "failure"]
    if failed != [step]:
        return False
    if not activation_timeout(api(f"repos/{repo}/actions/jobs/{int(jobs[0]['id'])}/logs")):
        return False
    pause(60)
    # A maintainer may already have rerun the job during the backoff.
    current = json.loads(api(endpoint))
    if current["run_attempt"] != 1 or current["conclusion"] != "failure":
        return False
    api(endpoint + "/rerun-failed-jobs", "POST")
    return True


def github(path, method="GET"):
    command = ["gh", "api", "--method", method]
    # Only job logs may contain terminal colors. Keep stdout in the pipe.
    if method == "GET" and re.fullmatch(r"repos/[^/]+/[^/]+/actions/jobs/[0-9]+/logs", path):
        command.append("--allow-escape-sequences")
    return subprocess.check_output([*command, path],
                                   text=True, encoding="utf-8", errors="replace", timeout=60)


if __name__ == "__main__":
    event = json.loads(Path(os.environ["GITHUB_EVENT_PATH"]).read_text())
    repeated = retry(event["workflow_run"], os.environ["GITHUB_REPOSITORY"], github, time.sleep)
    print("Повтор запрошен." if repeated else "Нет оснований для автоматического повтора.")
