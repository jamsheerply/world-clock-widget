@echo off
rem Builds WorldClock.exe with the C# compiler that ships with Windows. Nothing to install.
setlocal
cd /d "%~dp0"
set FW=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319
"%FW%\csc.exe" /nologo /target:winexe /platform:anycpu /optimize+ /warnaserror+ /out:WorldClock.exe /win32icon:WorldClock.ico /resource:WorldClock.ico,WorldClock.ico /lib:"%FW%\WPF" /r:PresentationFramework.dll,PresentationCore.dll,WindowsBase.dll,"%FW%\System.Xaml.dll",System.Windows.Forms.dll,System.Drawing.dll,Microsoft.CSharp.dll,System.Core.dll WorldClock.cs
