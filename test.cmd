@echo off
rem Builds the app with its tests into the "pruebas" folder and runs them. Your displays and settings are not changed.
rem   test             every test, about a minute
rem   test images      redraws the README images
rem With /q at the end it does not wait for a key.
setlocal
set "Q="
set "QUE=todo"
if /i "%~1"=="/q" set "Q=1"
if /i "%~2"=="/q" set "Q=1"
if not "%~1"=="" if /i not "%~1"=="/q" set "QUE=%~1"
if /i "%QUE%"=="images" set "QUE=imagenes"
pushd "%~dp0"
set "FW=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319"
if not exist "%FW%\csc.exe" set "FW=%WINDIR%\Microsoft.NET\Framework\v4.0.30319"
if not exist pruebas mkdir pruebas
echo Building the tests...
"%FW%\csc.exe" /nologo /codepage:65001 /nowarn:0649 /optimize+ /target:exe /platform:anycpu /main:ScreenManagement.Tests /out:pruebas\Tests.exe ^
 /win32manifest:src\app.manifest /win32icon:src\icono.ico /resource:src\ui.xaml,ui.xaml /resource:src\icono.ico,icono.ico ^
 /lib:"%FW%\WPF" /r:WindowsBase.dll /r:PresentationCore.dll /r:PresentationFramework.dll /r:System.Xaml.dll ^
 /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.Web.Extensions.dll /r:Microsoft.CSharp.dll ^
 src\*.cs tests\*.cs
if errorlevel 1 goto error
pruebas\Tests.exe %QUE% pruebas
if errorlevel 1 goto error
if /i not "%QUE%"=="imagenes" goto good
copy /y pruebas\jugar.png docs\play.png >nul || goto error
copy /y pruebas\pantallas.png docs\displays.png >nul || goto error
copy /y pruebas\icono.png docs\icon.png >nul || goto error
echo The new images are in docs.
:good
set "R=0"
goto end
:error
echo.
echo Something failed. The details are above.
set "R=1"
:end
popd
if not defined Q pause
exit /b %R%
