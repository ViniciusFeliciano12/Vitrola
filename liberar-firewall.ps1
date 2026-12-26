# Execute como administrador. Permite que celulares da rede local usem o controle remoto do Vitrola.
#Requires -RunAsAdministrator
$ErrorActionPreference = 'Stop'
$exe = Join-Path $PSScriptRoot 'publish\Vitrola.exe'
if (-not (Test-Path $exe)) { throw "Publique o app primeiro (veja o README): $exe" }

# Remove so as regras deste executavel: um aviso do Windows recusado cria BLOQUEIOS, que vencem liberacoes.
Get-NetFirewallApplicationFilter -Program $exe -ErrorAction SilentlyContinue |
    Get-NetFirewallRule | Remove-NetFirewallRule
New-NetFirewallRule -DisplayName 'Vitrola (celular)' -Direction Inbound -Action Allow -Program $exe -Protocol TCP -LocalPort 47322 -RemoteAddress LocalSubnet -Profile Any | Out-Null
'Pronto: Vitrola liberado apenas para a rede local.'
