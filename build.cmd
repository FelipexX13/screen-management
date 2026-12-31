@echo off
rem Builds ScreenManagement.exe with the compiler that ships with Windows. Nothing to install.
rem With /q it does not wait for a key at the end.
setlocal
if /i not "%~1"=="/q" title Build Screen Management
rem pushd and not cd: it also works when the folder is on another PC over the network.
pushd "%~dp0"
if not exist "src\ui.xaml" goto nofolder
set "FW=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319"
if not exist "%FW%\csc.exe" set "FW=%WINDIR%\Microsoft.NET\Framework\v4.0.30319"
if not exist "%FW%\csc.exe" goto nocompiler
if not exist "ScreenManagement.exe" goto layout
rem While the app is open, Windows does not allow writing to its file.
( >>"ScreenManagement.exe" (call ) ) 2>nul || goto open

:layout
echo Building...
rem The compiler does not check ui.xaml: an error there only shows when the app fails to open.
where powershell >nul 2>nul
if errorlevel 1 goto compile
powershell -NoProfile -STA -Command "Add-Type -AssemblyName PresentationFramework; $s = [IO.File]::OpenRead('src\ui.xaml'); try { [void][Windows.Markup.XamlReader]::Load($s) } catch { $e = $_.Exception.GetBaseException(); $x = $_.Exception; while ($x -and -not $x.LineNumber) { $x = $x.InnerException }; Write-Host ''; Write-Host ('src\ui.xaml(' + $x.LineNumber + ',' + $x.LinePosition + '): ' + $e.Message); exit 1 } finally { $s.Close() }"
if errorlevel 1 goto error

:compile
"%FW%\csc.exe" /nologo /codepage:65001 /nowarn:0649 /optimize+ /target:winexe /platform:anycpu /out:ScreenManagement.exe ^
 /win32manifest:src\app.manifest /win32icon:src\icono.ico /resource:src\ui.xaml,ui.xaml /resource:src\icono.ico,icono.ico ^
 /lib:"%FW%\WPF" /r:WindowsBase.dll /r:PresentationCore.dll /r:PresentationFramework.dll /r:System.Xaml.dll ^
 /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.Web.Extensions.dll /r:Microsoft.CSharp.dll ^
 src\*.cs
if errorlevel 1 goto error
echo.
echo Done. Open ScreenManagement.exe, in this same folder.
set "R=0"
goto end

:error
echo.
echo There is an error and the program was not built.
echo The file and line are above. For example, src\MainWindow.cs(120,15) is line 120.
set "R=1"
goto end

:open
echo.
echo Cannot replace ScreenManagement.exe. If the app is open, close it and try again.
echo If a display has "Dim the taskbar" on, turn it off first.
set "R=2"
goto end

:nofolder
echo.
echo Cannot find the src folder, which goes next to this file.
echo If you opened it inside the .zip, extract the whole folder first.
set "R=4"
goto end

:nocompiler
echo.
echo Cannot find the Windows compiler. Turn on .NET Framework 4.8 in
echo "Turn Windows features on or off" and try again.
set "R=3"

:end
popd
echo.
if /i not "%~1"=="/q" pause
exit /b %R%
