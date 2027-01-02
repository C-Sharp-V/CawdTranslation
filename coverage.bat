@echo off
rem Measures the coverage of the translation library, then its mutation score with Stryker.
rem   coverage.bat        runs the fast tests only: those of the projects given to Stryker, and those of the C#V and framework projects that don't run Dafny.
rem   coverage.bat all    runs the tests of the solution, including those that run Dafny, and merges their coverage.

setlocal

set SCOPE=%~1
if "%SCOPE%"=="" set SCOPE=fast
if /I not "%SCOPE%"=="fast" if /I not "%SCOPE%"=="all" goto error_usage

set PROJECTNAME=CawdTranslation
rem Each test project is given to Stryker with the assembly it tests, named in its configuration file.
set TESTPROJECTNAMES=%PROJECTNAME%.Core.Test %PROJECTNAME%.Analysis.Test %PROJECTNAME%.Expressions.Test %PROJECTNAME%.Statements.Test %PROJECTNAME%.Test
rem The C#V project compiles its programs with the C#V compiler, which replaces the Roslyn assemblies. Most of its tests run Dafny, and are in a category.
set CSHARPVTESTPROJECTNAME=%PROJECTNAME%.CSharpV.Test
rem The framework project tests the builder of the framework, and translates programs with the framework it builds. Most of its tests run Dafny, and are in a category.
set FRAMEWORKTESTPROJECTNAME=CawdFramework.Test
set "DAFNYFILTER=TestCategory!=Rational&TestCategory!=FloatingPoint&TestCategory!=Builder&TestCategory!=Contracts&TestCategory!=Collections&TestCategory!=Features&TestCategory!=Members"
set PLATFORM=x64
set CONFIGURATION=Debug
set FRAMEWORK=net10.0
set RESULTDIRECTORY=.\TestResults\Coverage

set REPORTGENERATOR_VERSION=5.4.1
set REPORTGENERATOR=ReportGenerator.%REPORTGENERATOR_VERSION%
set REPORTGENERATOR_EXE=".\packages\%REPORTGENERATOR%\tools\net8.0\ReportGenerator.exe"

nuget install ReportGenerator -Version %REPORTGENERATOR_VERSION% -OutputDirectory packages
dotnet tool install -g dotnet-stryker --version 4.16.0

if not exist %REPORTGENERATOR_EXE% goto error_package_not_found

for %%T in (%TESTPROJECTNAMES%) do (
    if exist ".\Test\%%T\publish" rd /S /Q ".\Test\%%T\publish"
    dotnet build ./Test/%%T /p:Platform=%PLATFORM% -c %CONFIGURATION% -f %FRAMEWORK%
    if exist .\Test\%%T\*.log del .\Test\%%T\*.log
)

if exist %RESULTDIRECTORY% rd /S /Q %RESULTDIRECTORY%
set REPORTS="%RESULTDIRECTORY%\*.cobertura.xml"

if /I "%SCOPE%"=="all" goto test_all

for %%T in (%TESTPROJECTNAMES%) do (
    dotnet test --project ./Test/%%T -c %CONFIGURATION% -p:Platform=%PLATFORM% --output Detailed --results-directory %RESULTDIRECTORY% --coverage --coverage-output-format cobertura
    if errorlevel 1 goto error_tests_failed
)

rem The tests of the C#V project that don't run Dafny cover the code that only the C#V compiler reaches, such as the old operator, and those of the framework
rem project the code that only the framework built from the contract catalog reaches.
dotnet test --project ./Test/%CSHARPVTESTPROJECTNAME% -c %CONFIGURATION% -p:Platform=%PLATFORM% --output Detailed --results-directory %RESULTDIRECTORY% --coverage --coverage-output-format cobertura --filter "%DAFNYFILTER%"
if errorlevel 1 goto error_tests_failed
dotnet test --project ./Test/%FRAMEWORKTESTPROJECTNAME% -c %CONFIGURATION% -p:Platform=%PLATFORM% --output Detailed --results-directory %RESULTDIRECTORY% --coverage --coverage-output-format cobertura --filter "%DAFNYFILTER%"
if errorlevel 1 goto error_tests_failed
goto report

:test_all
rem The limit on the number of tests that run in parallel applies to each project, so the projects run one after another. Each one writes its own report.
dotnet test -c %CONFIGURATION% --output Detailed --max-parallel-test-modules 1 --results-directory %RESULTDIRECTORY% --coverage --coverage-output-format cobertura
if errorlevel 1 goto error_tests_failed

:report

%REPORTGENERATOR_EXE% -reports:%REPORTS% -targetdir:.\CoverageReports -reporttypes:Html;TextSummary "-assemblyfilters:+CSharpV.Cawd.Translation;+CSharpV.Cawd.Translation.*;+CSharpV.Cawd.Framework" "-filefilters:-*.g.cs"

rem Stryker runs in the folder of each test project: in the folder of the solution, it would run the tests of all projects, including those that run Dafny.
for %%T in (%TESTPROJECTNAMES%) do (
    pushd ".\Test\%%T"
    rem A run that fails leaves the report of an earlier run, which the summary below would show as current.
    if exist reports rd /S /Q reports
    dotnet stryker --config-file stryker-config.json --configuration:%CONFIGURATION% --reporter progress --reporter html --reporter json --output .
    popd
    if exist .\Test\%%T\.gitignore del .\Test\%%T\.gitignore
)

echo.
echo Coverage:
if exist .\CoverageReports\Summary.txt findstr /C:"coverage: " .\CoverageReports\Summary.txt
echo Mutation Score:
rem The score is printed once all runs are over, since the output of the runs is too long to find them. Errors and ignored mutants are not part of the score.
powershell -NoProfile -Command "foreach ($Name in '%TESTPROJECTNAMES%'.Split(' ')) { $Path = '.\Test\' + $Name + '\reports\mutation-report.json'; if (-not (Test-Path $Path)) { Write-Host ('  ' + $Name + ': no mutation report'); continue }; $Count = @{}; foreach ($File in (Get-Content -Raw $Path | ConvertFrom-Json).files.PSObject.Properties) { foreach ($Mutant in $File.Value.mutants) { $Count[$Mutant.status] = 1 + $Count[$Mutant.status] } }; $Detected = [int]$Count['Killed'] + [int]$Count['Timeout']; $Total = $Detected + [int]$Count['Survived'] + [int]$Count['NoCoverage']; $Score = if ($Total -gt 0) { (100 * $Detected / $Total).ToString('F2') + '%%' } else { 'n/a' }; Write-Host ('  {0}: {1} ({2} killed, {3} timeout, {4} survived, {5} no coverage)' -f $Score, $Name, [int]$Count['Killed'], [int]$Count['Timeout'], [int]$Count['Survived'], [int]$Count['NoCoverage']) }"

goto end

:error_usage
echo ERROR: Unknown argument '%SCOPE%'. Usage: coverage.bat [fast^|all]
goto end

:error_package_not_found
echo ERROR: ReportGenerator not found.
goto end

:error_tests_failed
echo ERROR: Tests failed.
goto end

:end
if exist *.log del *.log
if exist *Result*.xml del *Result*.xml
