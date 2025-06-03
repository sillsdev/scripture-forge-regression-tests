REM Run the selected tests
dotnet test -s Daily.runsettings

REM Rename file to what extractor expects
DEL TestResult.xml
ren SFTests.xml TestResult.xml

REM Extract and mail the result summary:
..\..\Utilities\ExtractSummary\bin\Debug\net8.0\ExtractSummary.exe . ..\actualconfig.json
