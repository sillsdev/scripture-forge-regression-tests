REM Run the selected tests
dotnet test SFTests --logger:"nunit;LogFilePath=TestResult.xml" -e server=Qa

REM Rename file to what extractor expects
ren SFTests.xml TestResult.xml

REM Extract and mail the result summary:
../../Utilities/ExtractSummary/bin/Debug/net6.0/ExtractSummary.exe . ../actualconfig.json
