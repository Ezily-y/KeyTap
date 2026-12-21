@echo off
chcp 65001 >nul
cd /d "%~dp0"
set "cs=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist bin mkdir bin
if not exist bin\vk mkdir bin\vk
copy /y ..\vk\dfy_hid.exe bin\vk\dfy_hid.exe >nul || exit /b 1
if not exist bin\licenses mkdir bin\licenses
copy /y "使用说明.txt" "bin\使用说明.txt" >nul || exit /b 1
copy /y helper\lib\HIDMaestro-LICENSE.txt bin\licenses\ >nul || exit /b 1
copy /y helper\lib\HIDMaestro-THIRD-PARTY-NOTICES.txt bin\licenses\ >nul || exit /b 1
"%cs%" /nologo /out:bin\Art.exe Tools\Art.cs UI\KeyGlyph.cs || exit /b 1
bin\Art.exe || exit /b 1
set "flags=/lib:%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\WPF /r:UIAutomationClient.dll /r:UIAutomationTypes.dll /r:WindowsBase.dll /nologo /platform:x64 /optimize+ /win32icon:Assets\QingLian.ico /resource:Assets\Keyboard.txt,Keyboard.txt /resource:Assets\Portrait.png,portrait /resource:Assets\On.wav,on /resource:Assets\Off.wav,off /resource:Assets\Switch.wav,switch /resource:Assets\QingLian.ico,icon /r:Microsoft.CSharp.dll /r:System.Core.dll /r:System.Xml.Linq.dll"
if /i "%1"=="test" goto tests
if /i "%1"=="raid" goto raid
if /i "%1"=="preview" goto preview
"%cs%" %flags% /target:winexe /win32manifest:app.manifest /out:bin\轻连按键.exe Core\*.cs UI\*.cs Input\*.cs
exit /b %errorlevel%
:tests
"%cs%" %flags% /main:Tests /out:bin\Check.exe Core\*.cs UI\*.cs Input\*.cs Tests\*.cs || exit /b 1
bin\Check.exe
exit /b %errorlevel%

:raid
"%cs%" %flags% /main:RawWindowCheck /out:bin\RawWindowCheck.exe Core\*.cs UI\*.cs Input\*.cs Tests\*.cs || exit /b 1
bin\RawWindowCheck.exe
exit /b %errorlevel%

:preview
"%cs%" %flags% /define:PREVIEW /target:winexe /win32manifest:app.manifest /out:bin\轻连按键-预览.exe Core\*.cs UI\*.cs Input\*.cs
exit /b %errorlevel%

