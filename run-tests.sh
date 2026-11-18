#!/bin/bash
# Run the SFTests locally.
#
# Usage:
#   ./run-tests.sh                 # Quick suite (one smoke test)
#   ./run-tests.sh daily           # Daily suite (also: quick, drafting)
#   ./run-tests.sh DOK433          # every test whose name contains "DOK433"
#   ./run-tests.sh daily -v n      # anything after the first argument goes to `dotnet test`
#
# Settings (accounts, server URL, project) come from QaTestSetup.json next to this script.
# Results land in SFTests/SFTests.xml, and SFTests/TestReport.html is generated from them.

set -euo pipefail

cd "$(dirname "$0")/SFTests"

target="${1:-quick}"
shift || true

case "${target,,}" in
  quick | daily | drafting)
    selection=(-s "${target,,}Linux.runsettings")
    ;;
  *)
    # Not a suite name, so treat it as part of a test name. NUnit.TestOutputXml matches the runsettings files.
    selection=(--filter "Name~$target")
    set -- "$@" -- NUnit.TestOutputXml=../../..
    ;;
esac

# The project targets net8.0. Without a .NET 8 runtime, let it run on the newest one installed.
if ! dotnet --list-runtimes | grep -q '^Microsoft.NETCore.App 8\.'; then
  export DOTNET_ROLL_FORWARD=Major
fi

dotnet build

# Install the Chromium build that this Playwright version expects (no-op when it is already there).
# This uses the driver bundled in the build output, so PowerShell is not needed.
out=bin/Debug/net8.0/.playwright
"$out/node/linux-x64/node" "$out/package/cli.js" install chromium

# The browser runs headed, and clipboard reads need a display, so use a virtual one when there is none.
runner=()
if [ -z "${DISPLAY:-}" ] && command -v xvfb-run > /dev/null; then
  runner=(xvfb-run --auto-servernum --server-args="-screen 0 1920x1080x24")
fi

status=0
"${runner[@]}" dotnet test --no-build "${selection[@]}" "$@" || status=$?

if [ -f SFTests.xml ]; then
  python3 nunit_report.py && echo "Report: $PWD/TestReport.html"
fi

exit $status
