"""Write the Dalamud custom repository file for a packaged plugin.

Usage: make_repo_json.py MANIFEST OWNER/REPO OUTPUT
"""
import json
import sys
import time


def main() -> None:
    manifest_path, repository, output = sys.argv[1:]
    with open(manifest_path, encoding="utf-8-sig") as f:
        entry = json.load(f)

    url = f"https://github.com/{repository}"
    download = f"{url}/releases/download/v{entry['AssemblyVersion']}/latest.zip"
    entry.update(
        Author=repository.split("/")[0],
        RepoUrl=url,
        DownloadLinkInstall=download,
        DownloadLinkUpdate=download,
        DownloadLinkTesting=download,
        IsHide=False,
        IsTestingExclusive=False,
        DownloadCount=0,
        LastUpdate=int(time.time()),
    )
    with open(output, "w", encoding="utf-8") as f:
        json.dump([entry], f, indent=2)


if __name__ == "__main__":
    main()
