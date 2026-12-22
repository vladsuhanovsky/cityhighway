import json
import unittest
from unittest.mock import Mock

from unity_license_retry import STEPS, retry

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
