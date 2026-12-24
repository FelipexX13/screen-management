@echo off
rem Compila la app con sus pruebas en la carpeta "pruebas" y las corre. No cambia tus pantallas ni tus ajustes.
rem   probar             todas las pruebas, cerca de un minuto
rem   probar imagenes    vuelve a hacer las imagenes del README
rem Con /q al final no espera una tecla.
setlocal
set "Q="
set "QUE=todo"
if /i "%~1"=="/q" set "Q=1"
if /i "%~2"=="/q" set "Q=1"
if not "%~1"=="" if /i not "%~1"=="/q" set "QUE=%~1"
pushd "%~dp0"
set "FW=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319"
if not exist "%FW%\csc.exe" set "FW=%WINDIR%\Microsoft.NET\Framework\v4.0.30319"
if not exist pruebas mkdir pruebas
echo Compilando las pruebas...
"%FW%\csc.exe" /nologo /codepage:65001 /nowarn:0649 /optimize+ /target:exe /platform:anycpu /main:ScreenManagement.Tests /out:pruebas\Tests.exe ^
 /win32manifest:src\app.manifest /win32icon:src\icono.ico /resource:src\ui.xaml,ui.xaml /resource:src\icono.ico,icono.ico ^
 /lib:"%FW%\WPF" /r:WindowsBase.dll /r:PresentationCore.dll /r:PresentationFramework.dll /r:System.Xaml.dll ^
 /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.Web.Extensions.dll /r:Microsoft.CSharp.dll ^
 src\*.cs tests\*.cs
if errorlevel 1 goto error
pruebas\Tests.exe %QUE% pruebas
if errorlevel 1 goto error
if /i not "%QUE%"=="imagenes" goto bien
for %%F in (jugar pantallas icono) do copy /y "pruebas\%%F.png" "docs\%%F.png" >nul || goto error
echo Las imagenes nuevas estan en docs.
:bien
set "R=0"
goto fin
:error
echo.
echo Algo fallo. Arriba dice que.
set "R=1"
:fin
popd
if not defined Q pause
exit /b %R%
