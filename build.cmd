@echo off
cd /d "%~dp0"
"%windir%\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /target:winexe /out:Reminder.exe Reminder.cs AlarmOutputs.cs
exit /b %errorlevel%
