@echo off
rem Builds bin\IncogtinoCapture.exe with the C# compiler that ships with Windows (.NET Framework 4.8).
rem No SDK or Visual Studio needed.
setlocal
cd /d "%~dp0"
set CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe
if not exist "%CSC%" set CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe
if not exist bin mkdir bin

"%CSC%" /nologo /target:winexe /optimize+ /utf8output /codepage:65001 ^
  /out:bin\IncogtinoCapture.exe ^
  /win32manifest:src\app.manifest ^
  /r:System.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll ^
  src\*.cs
if errorlevel 1 (
  echo.
  echo BUILD GAGAL
  exit /b 1
)
echo.
echo OK: bin\IncogtinoCapture.exe
