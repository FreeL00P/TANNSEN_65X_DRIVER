@echo off
setlocal
set "framework=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319"
if not exist "%framework%\csc.exe" set "framework=%WINDIR%\Microsoft.NET\Framework\v4.0.30319"
set "compiler=%framework%\csc.exe"
if not exist "%compiler%" (
    echo The .NET Framework C# compiler could not be found.
    exit /b 1
)

pushd "%~dp0" || exit /b 1
if not exist dist mkdir dist
"%compiler%" /nologo /optimize+ /codepage:65001 /target:winexe /out:dist\65XLighting.exe /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Management.dll /r:System.Web.Extensions.dll /r:"%framework%\WPF\UIAutomationClient.dll" /r:"%framework%\WPF\UIAutomationTypes.dll" Keyboard65X.cs KeyboardHi75C.cs DualKeyboard.cs LightingPreview.cs CustomEffects.cs KeyboardInput.cs MusicSwitch.cs ShowEffects.cs MusicShows.cs AiStatus.cs AiTypingMonitor.cs CodexTurnMonitor.cs AiLightProfiles.cs AiLightEditor.cs AiClientWatch.cs LightingTheme.cs
set "buildResult=%errorlevel%"
popd
if "%buildResult%"=="0" echo Built dist\65XLighting.exe
exit /b %buildResult%
