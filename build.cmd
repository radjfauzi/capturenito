@echo off
rem Builds bin\Capturenito.exe and bin\Capturenito-Setup.exe with the C# compiler that ships with Windows (.NET Framework 4.8).
rem No SDK or Visual Studio needed.
setlocal
cd /d "%~dp0"
set CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe
if not exist "%CSC%" set CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe
if not exist bin mkdir bin

"%CSC%" /nologo /target:winexe /optimize+ /utf8output /codepage:65001 ^
  /out:bin\Capturenito.exe ^
  /win32manifest:src\app.manifest ^
  /r:System.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll ^
  src\*.cs
if errorlevel 1 (
  echo.
  echo BUILD GAGAL: Capturenito.exe
  exit /b 1
)

"%CSC%" /nologo /target:winexe /optimize+ /utf8output /codepage:65001 ^
  /out:bin\Capturenito-Setup.exe ^
  /win32manifest:src\app.manifest ^
  /resource:bin\Capturenito.exe,Capturenito.exe ^
  /r:System.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll ^
  installer\Setup.cs
if errorlevel 1 (
  echo.
  echo BUILD GAGAL: Capturenito-Setup.exe
  exit /b 1
)

echo.
echo OK: bin\Capturenito.exe
echo OK: bin\Capturenito-Setup.exe
