REM Run the selected tests
dotnet test -s Drafting.runsettings

REM Rename results file to what extractor expects:
ren SFTests.xml TestResult.xml

REM Extract and mail the result summary:
..\..\Utilities\ExtractSummary\bin\Debug\net8.0\ExtractSummary.exe . ../testconfig.json

pause
