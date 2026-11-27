@echo off
rem Compila o Bloodpedia Remoto (prototipo) com o compilador C# do Windows.
rem Antes, se o jogo atualizar: node ferramentas\ler-magias.js / icones-magias.js / pacote-itens.js
set NET=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319
cd /d "%~dp0"
"%NET%\csc.exe" -nologo -target:exe -platform:anycpu -optimize+ -out:BloodpediaRemoto.exe -win32icon:web\icone.ico -win32manifest:src\app.manifest ^
  -resource:web\celular.html,celular.html -resource:web\host.html,host.html -resource:web\manifest.webmanifest,manifest.webmanifest -resource:web\icone.png,icone.png ^
  -resource:web\magias.json,magias.json -resource:web\itens.json,itens.json -resource:web\icones-magias.json,icones-magias.json ^
  -r:System.Web.Extensions.dll src\Remoto.cs src\Barra.cs
