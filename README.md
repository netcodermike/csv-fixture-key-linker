# CSV Fixture Key Linker

Check linked fixture tables for duplicate primary keys and unresolved foreign keys before loading a test database.

![Excerpt of the sample command output](docs/demo.webp)

## Run

Install the .NET 8 SDK and run these commands from the repository root.

```sh
dotnet build --nologo -c Release
dotnet bin/Release/net8.0/App.dll sample.json
```

## Input and results

The JSON manifest declares each `tables` entry's display name, path relative
to the manifest, and primary key column. Each `relationships` entry links
one `fromTable` and `fromColumn` to the primary key of `toTable`.
Set `allowBlank` for optional relationships.

Use comma-delimited files with a header. Quoted commas and quoted line breaks
are supported. Column names and key text are case-sensitive. Reports use
one-based data record numbers, excluding the header and skipped blank lines.
A duplicate key makes a reference ambiguous even though the key exists.
`clean` is false when the report contains issues. Unreadable inputs and
invalid schemas exit with code 2.

## Verify

After building, run `python check.py` with Python 3.11 or newer.
The checks cover the sample, edge cases, and invalid inputs.
