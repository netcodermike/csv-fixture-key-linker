"""Verify sample output and malformed inputs with an already built project."""
import json
from pathlib import Path
import subprocess
from tempfile import TemporaryDirectory

ROOT = Path(__file__).resolve().parent
COMMAND = ["dotnet", str(ROOT / "bin/Release/net8.0/App.dll")]


def run(path, expected_code=0):
    result = subprocess.run([*COMMAND, str(path)], cwd=ROOT, text=True, capture_output=True)
    assert result.returncode == expected_code, (result.returncode, result.stdout, result.stderr)
    return json.loads(result.stdout) if expected_code == 0 else result.stderr.strip()


def variant(data, expected_code=0, files=None):
    with TemporaryDirectory() as directory:
        path = Path(directory) / "input.json"
        path.write_text(json.dumps(data), encoding="utf-8")
        for name, contents in (files or {}).items():
            (path.parent / name).write_text(contents, encoding="utf-8")
        return run(path, expected_code)


sample = json.loads((ROOT / "sample.json").read_text(encoding="utf-8"))
report = run(ROOT / "sample.json")
assert variant({}, 2), "Expected a clear error for missing input fields"

assert (report["tableCount"], report["relationshipCount"], report["dataRecordCount"]) == (2, 1, 8)
assert report["issueCount"] == 4 and not report["clean"]
assert [issue["kind"] for issue in report["issues"]] == [
    "duplicate-primary-key", "missing-primary-key", "ambiguous-reference", "unresolved-reference"
]
assert report["issues"][-1]["record"] == 3
fixtures = {"people.csv": "person_id,name\na,A\n", "bookings.csv": 'booking_id,person_id,note\nb,a,"fine, thanks"\nc,,Guest\n'}
assert variant(sample, files=fixtures)["clean"]
required = {**sample, "relationships": [{**sample["relationships"][0], "allowBlank": False}]}
assert variant(required, files=fixtures)["issues"][0]["record"] == 2
assert "unexpected column count" in variant(sample, 2, {**fixtures, "people.csv": "person_id,name\na\n"})
assert "manifest directory" in variant({**sample, "tables": [{**sample["tables"][0], "path": "../outside.csv"}]}, 2)
print("Sample, edge case and invalid input checks passed.")
