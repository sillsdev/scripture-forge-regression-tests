#!/bin/bash

# For cron: Go to where we want to be when running this script
cd /home/michael_pelley/repos/ScriptureForge/SFTests

# Run the selected tests
# The xvfb is to provide a virtual display so that getting data from the clipboard works.
 xvfb-run --auto-servernum --server-args="-screen 0 1920x1080x24" dotnet test -s draftingLinux.runsettings

# Remove the old file so the rename works
rm -f TestResult.xml

# Rename results file to what extractor expects
mv SFTests.xml TestResult.xml

# Extract and mail the result summary:
../../Utilities/ExtractSummary/bin/Debug/net8.0/ExtractSummary . ../testconfig.json TRUE

