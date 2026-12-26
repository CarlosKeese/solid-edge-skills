<#
  Testa scripts\build-sdk.ps1 sem Solid Edge, sem Python e sem .NET SDK: a "instalacao" e uma pasta com a
  stdole2.tlb do Windows no lugar da framewrk.tlb. Roda no CI e em qualquer Windows (uns 5 segundos).
#>
$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
$gerador = Join-Path $repo 'plugins\solid-edge-com\skills\solid-edge-com\scripts\build-sdk.ps1'
$tmp = Join-Path ([IO.Path]::GetTempPath()) ("sdk teste " + [guid]::NewGuid().ToString('N'))   # com espaco, de proposito
$program = Join-Path $tmp 'Solid Edge\Program'
$dados = Join-Path $tmp 'dados'
$projeto = Join-Path $tmp 'projeto'
New-Item -ItemType Directory -Force $program, (Join-Path $projeto 'docs') | Out-Null
Copy-Item (Join-Path $env:WINDIR 'System32\stdole2.tlb') (Join-Path $program 'framewrk.tlb')
[IO.File]::WriteAllText((Join-Path $projeto 'docs\MEMORIA_SOLID_EDGE_COM.md'), "# Notas`n`n## Fonte`n`nMedido: ``IFont.Bold`` aceita so 0 e -1.`n")

function Assert-That($condicao, [string]$mensagem) { if (-not $condicao) { throw "FALHOU: $mensagem" }; Write-Host "ok: $mensagem" }
function Invoke-Generator {
    # a barra no fim e o jeito comum de colar uma pasta
    try { & $gerador -ProgramDir "$program\" -Project "$projeto\" | Out-Host; return $true }
    catch { Write-Host $_; return $false }
}

$antes = $env:PATH, $env:SOLID_EDGE_COM_DATA
try {
    $env:PATH = "$env:WINDIR\System32"   # sem a C:\Windows: o instalador do Python poe o py.exe nela
    $env:SOLID_EDGE_COM_DATA = $dados
    foreach ($p in 'python', 'py', 'dotnet') { Assert-That (-not (Get-Command $p -ErrorAction SilentlyContinue)) "$p fora do caminho" }

    Assert-That ((Invoke-Generator)) 'gerou o SDK'
    $api = [IO.File]::ReadAllText((Join-Path $dados 'api.json')) | ConvertFrom-Json
    $font = $api.typelibs[0].types | Where-Object { $_.name -eq 'IFont' }
    $bold = @($font.members | Where-Object { $_.name -eq 'Bold' })
    Assert-That ($api.typelibs[0].name -eq 'stdole' -and $bold.Count -eq 2) 'api.json tem stdole.IFont.Bold, leitura e escrita'
    $clone = $font.members | Where-Object { $_.name -eq 'Clone' }
    Assert-That ($clone.params[0].type -eq 'IFont**' -and $clone.params[0].flags -contains 'out') 'tipo de outro objeto e direcao do parametro'
    Assert-That (($api.typelibs[0].types | Where-Object { $_.name -eq 'OLE_TRISTATE' }).vars[1].value -eq 1) 'valor de enum'

    $pagina = [IO.File]::ReadAllText((Join-Path $dados 'sdk\stdole\IFont.md'))
    Assert-That ($pagina.Contains('### Bold') -and $pagina.Contains('MEMORIA_SOLID_EDGE_COM.md:5')) 'pagina com o membro e a nota medida do projeto'

    Assert-That ((Invoke-Generator)) 'gera de novo por cima do SDK anterior'

    # Uma pasta com arquivos de outra pessoa nunca pode ser esvaziada.
    $meu = Join-Path $dados 'sdk\README.md'
    [IO.File]::WriteAllText($meu, 'meu arquivo')
    $gerou = Invoke-Generator
    Assert-That (-not $gerou -and [IO.File]::ReadAllText($meu) -eq 'meu arquivo' -and (Test-Path (Join-Path $dados 'sdk\stdole\IFont.md'))) 'recusa uma pasta que nao e SDK, sem apagar nada'
    Write-Host 'SDK: tudo certo.'
}
finally {
    $env:PATH, $env:SOLID_EDGE_COM_DATA = $antes
    Remove-Item -Recurse -Force $tmp -ErrorAction SilentlyContinue
}

# o codigo de saida da recusa acima nao e falha do teste
exit 0
