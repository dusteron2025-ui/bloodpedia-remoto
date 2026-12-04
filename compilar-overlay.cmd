@echo off
rem Compila o Bloodpedia Overlay (barras de magias e buffs por cima do jogo no PC).
rem Dados do jogo (fora do git): web\magias.json, web\icones-magias.json e web\efeitos.json
rem   node ferramentas\efeitos.js "<pasta Efeitos do jogo>"   (gera web\efeitos.json com nomes e icones dos buffs)
set NET=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319
cd /d "%~dp0"
if not exist web\efeitos.json echo {}> web\efeitos.json
"%NET%\csc.exe" -nologo -target:winexe -platform:anycpu -optimize+ -out:%1BloodpediaOverlay.exe -win32icon:web\icone.ico -win32manifest:src\overlay.manifest ^
  -resource:web\magias.json,magias.json -resource:web\icones-magias.json,icones-magias.json -resource:web\efeitos.json,efeitos.json -resource:web\itens.json,itens.json ^
  -r:System.Web.Extensions.dll -r:System.Windows.Forms.dll -r:System.Drawing.dll src\Overlay.cs src\OverlayApp.cs src\OverlayTema.cs src\OverlayBuffs.cs src\Barra.cs src\Efeitos.cs src\Itens.cs
