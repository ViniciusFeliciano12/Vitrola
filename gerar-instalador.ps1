# Gera instalador\saida\Vitrola-<versao>-instalador.exe
$ErrorActionPreference = 'Stop'
$versao = ([xml](Get-Content "$PSScriptRoot\Vitrola.csproj")).SelectSingleNode('//ApplicationDisplayVersion').InnerText
$origem = "$PSScriptRoot\obj\instalador\app"
$inno = "$PSScriptRoot\obj\innosetup-6.7.3"

# Compilador do Inno Setup: baixado do NuGet para a pasta obj, sem instalar nada no Windows.
if (-not (Test-Path "$inno\tools\ISCC.exe")) {
    $ProgressPreference = 'SilentlyContinue'
    New-Item -ItemType Directory -Force $inno | Out-Null
    Invoke-WebRequest -UseBasicParsing 'https://api.nuget.org/v3-flatcontainer/tools.innosetup/6.7.3/tools.innosetup.6.7.3.nupkg' -OutFile "$inno.zip"
    Expand-Archive "$inno.zip" $inno -Force
}
$assinatura = Get-AuthenticodeSignature "$inno\tools\ISCC.exe"
if ($assinatura.Status -ne 'Valid') { throw "ISCC.exe sem assinatura valida: $($assinatura.Status)" }

if (Test-Path $origem) { Remove-Item $origem -Recurse -Force }
# .NET embutido: quem instala nao precisa ter nada antes.
dotnet publish "$PSScriptRoot\Vitrola.csproj" -c Release --self-contained true -o $origem
if ($LASTEXITCODE) { throw 'Falha ao publicar o app.' }

$icone = Get-ChildItem "$PSScriptRoot\obj\Release" -Recurse -Filter appicon.ico | Select-Object -First 1 -ExpandProperty FullName
& "$inno\tools\ISCC.exe" /Qp "/DVersao=$versao" "/DOrigem=$origem" "/DIcone=$icone" "$PSScriptRoot\instalador\Vitrola.iss"
if ($LASTEXITCODE) { throw 'Falha ao gerar o instalador.' }
Get-Item "$PSScriptRoot\instalador\saida\Vitrola-$versao-instalador.exe"
