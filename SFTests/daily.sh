#!/bin/bash

# For cron: Go to where we want to be when running this script
cd /home/michael_pelley/repos/ScriptureForge/SFTests

# Run the selected tests
dotnet test -s dailyLinux.runsettings

# Remove the old file so the rename works
rm -f TestResult.xml

# Rename results file to what extractor expects
mv SFTests.xml TestResult.xml

# Extract and mail the result summary:
../../Utilities/ExtractSummary/bin/Debug/net8.0/ExtractSummary . ../actualconfig.json

