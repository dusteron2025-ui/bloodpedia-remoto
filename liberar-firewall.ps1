# Libera o Bloodpedia Remoto no firewall do Windows SÓ para a rede do Tailscale (100.64.0.0/10).
# Rodar como administrador. Para desfazer: Remove-NetFirewallRule -DisplayName "Bloodpedia Remoto*"
$edge = "${env:ProgramFiles(x86)}\Microsoft\Edge\Application\msedge.exe"
$log = Join-Path $env:TEMP "bloodpedia-firewall.log"
try {
  Remove-NetFirewallRule -DisplayName "Bloodpedia Remoto*" -ErrorAction SilentlyContinue
  New-NetFirewallRule -DisplayName "Bloodpedia Remoto (Tailscale)" -Direction Inbound -Action Allow -Protocol TCP -LocalPort 8787 -RemoteAddress 100.64.0.0/10 -Profile Any | Out-Null
  New-NetFirewallRule -DisplayName "Bloodpedia Remoto video (Tailscale)" -Direction Inbound -Action Allow -Protocol UDP -Program $edge -RemoteAddress 100.64.0.0/10 -Profile Any | Out-Null
  "ok" | Out-File $log -Encoding utf8
} catch { $_.Exception.Message | Out-File $log -Encoding utf8 }
