# Copia o APK de uma Release do repositório do código para o repositório público dos instaláveis,
# que é onde o app (0.2.0 em diante) procura atualização. Usa o login do gh deste PC.
# Uso: powershell -File ferramentas\publicar-apk.ps1 v0.2.0
param([Parameter(Mandatory)][string]$Tag)
$ErrorActionPreference = 'Stop'
$codigo = 'dusteron2025-ui/bloodpedia-remoto'
$instalaveis = 'dusteron2025-ui/bloodpedia-remoto-app'
$pasta = Join-Path $env:TEMP "apk-$Tag"
Remove-Item -Recurse -Force $pasta -ErrorAction SilentlyContinue
New-Item -ItemType Directory $pasta | Out-Null
gh release download $Tag -R $codigo -p '*.apk' -D $pasta
if ($LASTEXITCODE) { throw "Release $Tag sem APK em $codigo (o build já terminou?)" }
$apk = Get-ChildItem $pasta -Filter *.apk | Select-Object -First 1
$notas = Join-Path $PSScriptRoot "..\android\notas\$Tag.md"
if (Test-Path $notas) { gh release create $Tag $apk.FullName -R $instalaveis --title "App $Tag" --notes-file $notas }
else { gh release create $Tag $apk.FullName -R $instalaveis --title "App $Tag" --notes "Versão $($Tag.TrimStart('v')) do app Android." }
if ($LASTEXITCODE) { throw 'Falha ao publicar' }
Remove-Item -Recurse -Force $pasta
"Publicado: https://github.com/$instalaveis/releases/tag/$Tag"
