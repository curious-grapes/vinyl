"""Prints the version, and writes the text of its release page to a file.
What changed comes from the part "## <version>" of CHANGELOG.md, when there is one.

Usage: python -I tools/release_info.py [NOTES_FILE]"""
import pathlib, re, sys

REPO = pathlib.Path(__file__).resolve().parent.parent
version = re.search(r"<Version>(\d+\.\d+\.\d+)</Version>", (REPO / "src/Vinyl/Version.props").read_text(encoding="utf-8"))[1]
log = REPO / "CHANGELOG.md"
part = re.search(rf"^## {re.escape(version)}\b[^\n]*\n(.*?)(?=^## |\Z)", log.read_text(encoding="utf-8"), re.M | re.S) if log.exists() else None
changes = part[1].strip() + "\n\n---\n" if part and part[1].strip() else ""
if len(sys.argv) > 1:
    pathlib.Path(sys.argv[1]).write_text(changes + "For 64-bit Windows 10 and 11. Needs the "
        "[.NET 8 Runtime](https://dotnet.microsoft.com/download/dotnet/8.0). Unpack the zip anywhere and start `Vinyl.exe`.\n", encoding="utf-8")
print(version)
