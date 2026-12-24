@echo off
rem Crea ScreenManagement.exe con el compilador que ya trae Windows. No hay que instalar nada.
rem Con /q no espera una tecla al final.
setlocal
if /i not "%~1"=="/q" title Compilar Screen Management
rem pushd y no cd: tambien sirve si la carpeta se abre desde otro PC por la red.
pushd "%~dp0"
if not exist "src\ui.xaml" goto sincarpeta
set "FW=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319"
if not exist "%FW%\csc.exe" set "FW=%WINDIR%\Microsoft.NET\Framework\v4.0.30319"
if not exist "%FW%\csc.exe" goto sincompilador
if not exist "ScreenManagement.exe" goto diseno
rem Si la app esta abierta, Windows no deja escribir en su archivo.
( >>"ScreenManagement.exe" (call ) ) 2>nul || goto abierta

:diseno
echo Compilando...
rem El compilador no revisa ui.xaml: un error ahi solo se nota cuando la app no abre.
where powershell >nul 2>nul
if errorlevel 1 goto compilar
powershell -NoProfile -STA -Command "Add-Type -AssemblyName PresentationFramework; $s = [IO.File]::OpenRead('src\ui.xaml'); try { [void][Windows.Markup.XamlReader]::Load($s) } catch { $e = $_.Exception.GetBaseException(); $x = $_.Exception; while ($x -and -not $x.LineNumber) { $x = $x.InnerException }; Write-Host ''; Write-Host ('src\ui.xaml(' + $x.LineNumber + ',' + $x.LinePosition + '): ' + $e.Message); exit 1 } finally { $s.Close() }"
if errorlevel 1 goto error

:compilar
"%FW%\csc.exe" /nologo /codepage:65001 /nowarn:0649 /optimize+ /target:winexe /platform:anycpu /out:ScreenManagement.exe ^
 /win32manifest:src\app.manifest /win32icon:src\icono.ico /resource:src\ui.xaml,ui.xaml /resource:src\icono.ico,icono.ico ^
 /lib:"%FW%\WPF" /r:WindowsBase.dll /r:PresentationCore.dll /r:PresentationFramework.dll /r:System.Xaml.dll ^
 /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.Web.Extensions.dll /r:Microsoft.CSharp.dll ^
 src\*.cs
if errorlevel 1 goto error
echo.
echo Listo. Abre ScreenManagement.exe, en esta misma carpeta.
set "R=0"
goto fin

:error
echo.
echo Hay un error y no se creo el programa.
echo Arriba dice el archivo y la linea. Por ejemplo, src\MainWindow.cs(120,15) es la linea 120.
set "R=1"
goto fin

:abierta
echo.
echo No puedo reemplazar ScreenManagement.exe. Si la app esta abierta, cierrala y vuelve a intentar.
set "R=2"
goto fin

:sincarpeta
echo.
echo No encuentro la carpeta src, que va junto a este archivo.
echo Si lo abriste dentro del .zip, primero extrae la carpeta completa.
set "R=4"
goto fin

:sincompilador
echo.
echo No encontre el compilador de Windows. Activa .NET Framework 4.8 en
echo "Activar o desactivar las caracteristicas de Windows" y vuelve a intentar.
set "R=3"

:fin
popd
echo.
if /i not "%~1"=="/q" pause
exit /b %R%
