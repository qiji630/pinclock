@echo off
setlocal
rem By default the exe is written next to the source folder (..\PinClock.exe).
rem Pass a full path as the first argument to build somewhere else.
set "OUT=..\PinClock.exe"
if not "%~1"=="" set "OUT=%~1"
set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
set "WPF=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\WPF"
if not exist "%CSC%" set "CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe"
if not exist "%CSC%" (
  echo Could not find the .NET Framework C# compiler.
  exit /b 1
)
if not exist "%WPF%\PresentationFramework.dll" set "WPF=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\WPF"

"%CSC%" /nologo /target:winexe /platform:anycpu /optimize+ /debug- /warn:4 ^
  /win32icon:icon.ico /win32manifest:app.manifest ^
  /resource:icon.ico,PinClock.icon.ico ^
  /r:System.dll /r:System.Core.dll /r:System.Xaml.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll ^
  /r:"%WPF%\WindowsBase.dll" /r:"%WPF%\PresentationCore.dll" /r:"%WPF%\PresentationFramework.dll" ^
  /out:"%OUT%" ^
  Settings.cs ClockFace.cs IconButton.cs ResizeGrip.cs ClockMenu.cs StartupManager.cs TrayIcon.cs ClockApp.cs GameCapturePresenter.cs ClockWindow.cs Program.cs
if errorlevel 1 exit /b 1
echo Built %OUT%
exit /b 0
