"""Prints the version, and writes the text of its release page to a file.
What changed comes from the part "## <version>" of CHANGELOG.md, when there is one.

Usage: python -I tools/release_info.py [NOTES_FILE]"""
import pathlib, re, sys

REPO = pathlib.Path(__file__).resolve().parent.parent
version = re.search(r"<Version>(\d+\.\d+\.\d+)</Version>", (REPO / "src/Vinyl/Version.props").read_text(encoding="utf-8"))[1]
FILES = f"https://github.com/curious-grapes/vinyl/releases/download/v{version}"
log = REPO / "CHANGELOG.md"
part = re.search(rf"^## {re.escape(version)}\b[^\n]*\n(.*?)(?=^## |\Z)", log.read_text(encoding="utf-8"), re.M | re.S) if log.exists() else None
changes = part[1].strip() + "\n\n---\n" if part and part[1].strip() else ""
if len(sys.argv) > 1:
    pathlib.Path(sys.argv[1]).write_text(changes + f"""| | Most computers (x64) | ARM (arm64) | 32-bit Windows (x86) |
| --- | --- | --- | --- |
| **Installer** | [Vinyl-setup-x64.exe]({FILES}/Vinyl-setup-x64.exe) | [Vinyl-setup-arm64.exe]({FILES}/Vinyl-setup-arm64.exe) | [Vinyl-setup-x86.exe]({FILES}/Vinyl-setup-x86.exe) |
| **Portable** | [Vinyl-portable-x64.zip]({FILES}/Vinyl-portable-x64.zip) | [Vinyl-portable-arm64.zip]({FILES}/Vinyl-portable-arm64.zip) | [Vinyl-portable-x86.zip]({FILES}/Vinyl-portable-x86.zip) |

**Linux:** [Vinyl-linux-x64.deb]({FILES}/Vinyl-linux-x64.deb), or [Vinyl-linux-arm64.deb]({FILES}/Vinyl-linux-arm64.deb) for 64-bit ARM. For Debian 12, Ubuntu 22.04, Mint 21 or newer. `Packages` and `InRelease` below are for its updates.

**Windows:** for Windows 10 and 11. Needs the .NET 8 Runtime: [x64](https://aka.ms/dotnet/8.0/dotnet-runtime-win-x64.exe), [arm64](https://aka.ms/dotnet/8.0/dotnet-runtime-win-arm64.exe) or [x86](https://aka.ms/dotnet/8.0/dotnet-runtime-win-x86.exe), the same as your download.
""", encoding="utf-8")
print(version)
