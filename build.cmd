@echo off
setlocal
set "compiler=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%compiler%" set "compiler=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe"
if not exist "%compiler%" (
    echo The .NET Framework C# compiler could not be found.
    exit /b 1
)

pushd "%~dp0" || exit /b 1
if not exist dist mkdir dist
"%compiler%" /nologo /optimize+ /codepage:65001 /target:winexe /out:dist\65XLighting.exe /r:System.Windows.Forms.dll /r:System.Drawing.dll Keyboard65X.cs LightingPreview.cs CustomEffects.cs KeyboardInput.cs MusicSwitch.cs ShowEffects.cs
set "buildResult=%errorlevel%"
popd
if "%buildResult%"=="0" echo Built dist\65XLighting.exe
exit /b %buildResult%
