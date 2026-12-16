@echo off
setlocal
cd /d "%~dp0"
title MFG Unlock Manager - Build

rem Nutzt den C#-Compiler, der mit dem .NET Framework 4.x in jedem Windows 10/11 enthalten ist.
set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" set "CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe"
if not exist "%CSC%" (
  echo .NET Framework 4.x Compiler nicht gefunden.
  echo Bitte .NET Framework 4.8 installieren: https://dotnet.microsoft.com/download/dotnet-framework/net48
  if not defined CI pause
  exit /b 1
)

echo Baue MFG-Unlock-Manager.exe ...
"%CSC%" /nologo /target:winexe /platform:x64 /optimize+ /codepage:65001 ^
  /out:MFG-Unlock-Manager.exe /win32manifest:src\app.manifest ^
  /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll ^
  /r:System.Management.dll /r:System.Web.Extensions.dll ^
  /r:System.IO.Compression.dll /r:System.IO.Compression.FileSystem.dll ^
  src\*.cs

if errorlevel 1 (
  echo.
  echo Build fehlgeschlagen - bitte die Meldungen oben an Claude schicken.
  if not defined CI pause
  exit /b 1
)

echo.
echo Fertig: %~dp0MFG-Unlock-Manager.exe
if not defined CI start "" "%~dp0MFG-Unlock-Manager.exe"
