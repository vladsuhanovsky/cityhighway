import json
import unittest
from unittest.mock import Mock, patch

from unity_license_retry import STEPS, github, retry

LOG = """Failed to update license file.
Status: 408
No valid Unity Editor license found. Please activate your license.
Application will exit with return code 198"""


class RetryTests(unittest.TestCase):
    def check_run(self, expected, path=next(iter(STEPS)), log=LOG, attempt=1,
                  current=1, repo="a/b", step=None, conclusion="failure"):
        run = dict(path=path, id=12, conclusion=conclusion, run_attempt=attempt,
                   head_repository=dict(full_name=repo))
        failure = dict(name=step or STEPS[path], conclusion="failure")
        jobs = dict(total_count=1, jobs=[dict(id=34, conclusion="failure", steps=[failure])])
        api = Mock(side_effect=[json.dumps(jobs), log, json.dumps(dict(run, run_attempt=current)), ""])
        pause = Mock()
        self.assertEqual(expected, retry(run, "a/b", api, pause))
        posts = [c.args for c in api.call_args_list if len(c.args) > 1]
        self.assertEqual([("repos/a/b/actions/runs/12/rerun-failed-jobs", "POST")] if expected else [], posts)
        if expected:
            pause.assert_called_once_with(60)

    def test_both_modes(self):
        for path in STEPS:
            self.check_run(True, path=path)

    @patch("unity_license_retry.subprocess.check_output")
    def test_only_job_log_reads_allow_terminal_colors(self, output):
        path = "repos/a/b/actions/jobs/34/logs"
        github(path)
        self.assertIn("--allow-escape-sequences", output.call_args.args[0])
        for endpoint, method in [("repos/a/b/actions/runs/12", "GET"),
                                 ("repos/a/b/actions/runs/12/rerun-failed-jobs", "POST"),
                                 (path, "POST")]:
            github(endpoint, method)
            self.assertNotIn("--allow-escape-sequences", output.call_args.args[0])

    def test_colored_timeout_and_compiler_diagnostic(self):
        colored = LOG.replace("408", "\x1b[31;1m408\x1b[0m")
        self.check_run(True, log=colored)
        self.check_run(False, log=colored + "\nerror \x1b[31mCS0103\x1b[0m")

    def test_no_retry_for_game_failures_or_incomplete_logs(self):
        for log in ["", LOG.replace("408", "403"), LOG + "<test-run ", "error CS0165" + LOG,
                    LOG.replace("198", "1")]:
            self.check_run(False, log=log)
        self.check_run(False, step="Export")

    def test_no_loops_manual_reruns_forks_or_success(self):
        self.check_run(False, attempt=2)
        self.check_run(False, current=2)
        self.check_run(False, repo="other/b")
        self.check_run(False, conclusion="success")


if __name__ == "__main__":
    unittest.main()
