# Run the tests:
dotnet test SFTests --logger:"nunit;LogFilePath=TestResult.xml" -e server=Local

# Send mail with the results of the tests
../Utilities/ExtractSummary/bin/Debug/net6.0/ExtractSummary ~/repos/TestAutomation/ScriptureForge/SFTests ../testconfig.json

