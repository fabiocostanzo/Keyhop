@echo off
rem Builds Keyhop with the C# compiler that ships with Windows (.NET Framework 4.x).
setlocal
cd /d "%~dp0"

set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" set "CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe"
if not exist "%CSC%" (
  echo csc.exe non trovato.
  exit /b 1
)

if not exist bin mkdir bin

rem Close a running instance so the exe can be overwritten.
taskkill /im Keyhop.exe /f >nul 2>&1

"%CSC%" /nologo /target:winexe /platform:x64 /optimize+ /out:bin\Keyhop.exe ^
  /r:System.Windows.Forms.dll /r:System.Drawing.dll src\Keyhop.cs
if errorlevel 1 (
  echo Build fallita.
  exit /b 1
)
echo Build OK: bin\Keyhop.exe
