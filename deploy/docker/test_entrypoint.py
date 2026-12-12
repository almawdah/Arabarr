"""Black-box tests for startup validation and Docker secret forwarding."""

import os
from pathlib import Path
import subprocess
import tempfile
import unittest


ENTRYPOINT = Path(__file__).with_name("entrypoint.sh")


class EntrypointTests(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory()
        self.addCleanup(self.temp.cleanup)
        self.root = Path(self.temp.name)
        self.config = self.root / "config"
        self.config.mkdir()

    def run_entrypoint(self, extra=None, command=None):
        env = {key: value for key, value in os.environ.items()
               if not key.startswith("SONARR")}
        env["SONARR_CONFIG_DIR"] = str(self.config)
        env.update(extra or {})
        return subprocess.run(
            ["/bin/sh", str(ENTRYPOINT), *(command or ["/bin/true"])],
            env=env, capture_output=True, text=True, check=False,
        )

    def test_writable_config_runs_command_and_leaves_no_probe_file(self):
        result = self.run_entrypoint(command=["/bin/sh", "-c", "exit 23"])
        self.assertEqual(result.returncode, 23, result.stderr)
        self.assertEqual(list(self.config.iterdir()), [])

    def test_missing_config_fails_without_creating_it(self):
        self.config.rmdir()
        result = self.run_entrypoint()
        self.assertNotEqual(result.returncode, 0)
        self.assertIn("config", result.stderr.lower())
        self.assertFalse(self.config.exists())

    @unittest.skipIf(os.getuid() == 0, "root bypasses directory permissions")
    def test_unwritable_config_fails_before_running_command(self):
        self.config.chmod(0o555)
        self.addCleanup(self.config.chmod, 0o755)
        marker = self.root / "started"
        result = self.run_entrypoint(command=["touch", str(marker)])
        self.assertNotEqual(result.returncode, 0)
        self.assertFalse(marker.exists())

    def test_secret_is_forwarded_without_printing_it(self):
        secret = self.root / "password"
        secret.write_text("test-only secret & value\n", encoding="utf-8")
        result = self.run_entrypoint(
            {"SONARR__AUTH__INITIALPASSWORD_FILE": str(secret)},
            ["/bin/sh", "-c", 'test "$SONARR__AUTH__INITIALPASSWORD" = "test-only secret & value"'],
        )
        self.assertEqual(result.returncode, 0, result.stderr)
        self.assertNotIn("test-only secret", result.stdout + result.stderr)

    def test_missing_secret_fails_before_running_command(self):
        marker = self.root / "started"
        result = self.run_entrypoint(
            {"SONARR__AUTH__INITIALPASSWORD_FILE": str(self.root / "missing")},
            ["touch", str(marker)],
        )
        self.assertNotEqual(result.returncode, 0)
        self.assertFalse(marker.exists())

    def test_empty_secret_fails(self):
        secret = self.root / "password"
        secret.write_text("\n", encoding="utf-8")
        result = self.run_entrypoint({"SONARR__AUTH__INITIALPASSWORD_FILE": str(secret)})
        self.assertNotEqual(result.returncode, 0)

    def test_whitespace_secret_fails_instead_of_triggering_native_generated_password(self):
        secret = self.root / "password"
        secret.write_text(" \t\n", encoding="utf-8")
        result = self.run_entrypoint({"SONARR__AUTH__INITIALPASSWORD_FILE": str(secret)})
        self.assertNotEqual(result.returncode, 0)

    def test_ambiguous_password_sources_fail_without_exposing_password(self):
        secret = self.root / "password"
        secret.write_text("test-only-file-secret", encoding="utf-8")
        result = self.run_entrypoint({
            "SONARR__AUTH__INITIALPASSWORD_FILE": str(secret),
            "SONARR__AUTH__INITIALPASSWORD": "test-only-env-secret",
        })
        self.assertNotEqual(result.returncode, 0)
        self.assertNotIn("test-only", result.stdout + result.stderr)


if __name__ == "__main__":
    unittest.main()
