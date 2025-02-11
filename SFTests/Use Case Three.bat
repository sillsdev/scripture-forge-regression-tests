REM This is a batch file for evaluating "Use Case Two" test results.
REM This should be run AFTER the draft has been completed.
REM The Serval build folder could be a live AWS S3 folder exposed by rclone.

REM Parameter 1 is the path to the Serval build folder.
REM Parameter 2 is the path to the Paratext project folder for the training source.
REM Parameter 3 is the path to the Paratext project folder for the alternate training source.
REM Parameter 4 is the path to the Paratext project folder for the training target.
REM Parameter 5 is the path to the Repos folder.
REM Parameter 6 is the path to the Paratext project folder with the translation target with just Exodus.
REM The drafted target needs to be copied here before running this batch file.
REM Parameter 7 is the path to the Paratext project folder with the "Gold Standard" translation target with just Exodus.

REM Assumptions:
REM 1. The whole.bat file is in the common root of folder of Parameters 2 and 3.
REM 2. The generated draft of Genesis was downloaded, unzipped, and copied into folder specified in Parameter 5.


REM Generate the "whole.sfm" files
PUSHD %2
CALL ..\WholeNt.bat
POPD
PUSHD %3
CALL ..\WholeNt.bat
POPD
PUSHD %4
CALL ..\WholeNtPlusGenesis.bat
POPD

REM Generate the "stripped" files
%5\ServalApi\ExtractTextFromParatext\bin\Debug\net8.0\ExtractTextFromParatext.exe false %2\01GENUC3SA.sfm %2\Genesis.txt
%5\ServalApi\ExtractTextFromParatext\bin\Debug\net8.0\ExtractTextFromParatext.exe true %2\02EXOUC3SA.sfm %2\Exodus.txt
%5\ServalApi\ExtractTextFromParatext\bin\Debug\net8.0\ExtractTextFromParatext.exe false %2\whole.sfm %2\stripped.txt
%5\ServalApi\ExtractTextFromParatext\bin\Debug\net8.0\ExtractTextFromParatext.exe false %3\whole.sfm %3\stripped.txt
%5\ServalApi\ExtractTextFromParatext\bin\Debug\net8.0\ExtractTextFromParatext.exe false %4\whole.sfm %4\stripped.txt

REM Compare the training files
%5\ServalApi\CompareSources\bin\Debug\net8.0\CompareSources.exe %1\train.src.txt %2\Genesis.txt > UC3Genesis.txt
%5\ServalApi\CompareSources\bin\Debug\net8.0\CompareSources.exe %1\train.src.txt %2\stripped.txt %3\stripped.txt > UC3TrainingSources.txt
%5\ServalApi\CompareSources\bin\Debug\net8.0\CompareSources.exe %1\train.trg.txt %4\stripped.txt > UC3TrainingTargets.txt

REM Verify the PreTranslation source has the right content
%5\ServalApi\ComparePretranslationSource\bin\Debug\net8.0\ComparePretranslationSource.exe %2\Exodus.txt %1\pretranslate.src.json EXO > UC3Pretranslate.txt

REM Evaluate the generated draft
compare_translations.py  --projects %6 %7 --output-file compareTranslationUC3.txt
