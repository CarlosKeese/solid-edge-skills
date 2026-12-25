<#
.SYNOPSIS
  Builds the local Solid Edge API reference of this machine: api.json + a browsable SDK (Markdown).

.DESCRIPTION
  1. Finds the Program folder of the installed Solid Edge (or use -ProgramDir).
  2. Finds the type libraries EMBEDDED in .dll/.exe/.dcx: PropAuto.dll and SEScreenCapture.dll by name, the
     others through the HKCR\TypeLib entries that point into the install.
  3. Runs ApiDump (REGKIND_NONE; Solid Edge does not need to be open or licensed) and writes api.json +
     typelibs.json to the inventory folder: SOLID_EDGE_COM_DATA, or ~\.solid-edge-com (apiq.py --inventory-dir).
  4. Runs build_sdk.py, which writes sdk\ in the same folder: one page per object, with the official
     description, direction of each parameter, measured notes and a link to the Siemens page.
  Everything is generated per machine and per Solid Edge version. Do not commit it: the text is Siemens'.

.PARAMETER Project
  Folder of a project whose own measured notes go into the pages (docs\MEMORIA_SOLID_EDGE_COM.md,
  docs\INTER-PART.md). Default: APIQ_PROJECT, if set.

.PARAMETER SkipDump
  Reuses the existing api.json and only rewrites the pages.

.EXAMPLE
  powershell -ExecutionPolicy Bypass -File build-sdk.ps1
#>
[CmdletBinding()]
param(
    [string]$ProgramDir,
    [string]$Project,
    [switch]$SkipDump
)
$ErrorActionPreference = 'Stop'

# C:\PROGRA~1\... -> C:\Program Files\... (Windows API: .NET 5+ file searches do not match 8.3 names)
$kernel = Add-Type -PassThru -Namespace SolidEdgeSdk -Name Kernel -MemberDefinition @'
[DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
public static extern uint GetLongPathName(string path, System.Text.StringBuilder result, uint size);
'@
function Expand-ShortPath([string]$Path) {
    if ($Path -notlike '*~*') { return $Path }
    $long = New-Object System.Text.StringBuilder 1024
    $n = $kernel::GetLongPathName($Path, $long, 1024)
    if ($n -gt 0 -and $n -lt 1024) { return $long.ToString() }
    return $Path
}

$py = Get-Command python -ErrorAction SilentlyContinue
if (-not $py) { $py = Get-Command py -ErrorAction Stop }
# apiq.py decides the folder, so PowerShell and Python agree on it
$inventory = & $py.Source (Join-Path $PSScriptRoot 'apiq.py') --inventory-dir
if ($LASTEXITCODE -ne 0 -or -not $inventory) { throw 'Inventory folder not resolved (see apiq.py).' }
$apiJson = Join-Path $inventory 'api.json'

if (-not $SkipDump) {
    if (-not $ProgramDir) {
        $candidates = @()
        foreach ($k in 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\Edge.exe') {
            $p = (Get-ItemProperty $k -ErrorAction SilentlyContinue).'(default)'
            if ($p) { $candidates += (Split-Path -Parent $p) }
        }
        $candidates += Get-ChildItem 'C:\Program Files\Siemens' -Directory -Filter 'Solid Edge*' -ErrorAction SilentlyContinue |
            Sort-Object Name -Descending | ForEach-Object { Join-Path $_.FullName 'Program' }
        $ProgramDir = $candidates | Where-Object { Test-Path (Join-Path $_ 'framewrk.tlb') } | Select-Object -First 1
    }
    if (-not $ProgramDir -or -not (Test-Path (Join-Path $ProgramDir 'framewrk.tlb'))) {
        throw "Solid Edge Program folder not found. Pass -ProgramDir 'C:\Program Files\Siemens\Solid Edge 2026\Program'."
    }
    Write-Host "Solid Edge: $ProgramDir"

    # embedded typelibs: HKCR\TypeLib\{libid}\{version}\{lcid}\win64 -> a file of the install that is not a .tlb
    $installRoot = (Split-Path -Parent $ProgramDir).TrimEnd('\')
    $embedded = New-Object System.Collections.Generic.SortedSet[string]([StringComparer]::OrdinalIgnoreCase)
    # known ones first: SEScreenCapture.dll is not registered at all on SE 2026
    foreach ($name in 'PropAuto.dll', 'SEScreenCapture.dll') {
        $file = Join-Path $ProgramDir $name
        if (Test-Path -LiteralPath $file) { [void]$embedded.Add($file) }
    }
    # .NET registry API: the PowerShell provider takes minutes on the thousands of keys under TypeLib
    $typeLib = [Microsoft.Win32.Registry]::ClassesRoot.OpenSubKey('TypeLib')
    foreach ($libid in $typeLib.GetSubKeyNames()) {
        $libKey = $typeLib.OpenSubKey($libid)
        if (-not $libKey) { continue }
        foreach ($version in $libKey.GetSubKeyNames()) {
            $versionKey = $libKey.OpenSubKey($version)
            if (-not $versionKey) { continue }
            foreach ($lcid in $versionKey.GetSubKeyNames()) {
                foreach ($plat in 'win64', 'win32') {
                    $platKey = $versionKey.OpenSubKey("$lcid\$plat")
                    if (-not $platKey) { continue }
                    $v = [string]$platKey.GetValue('')
                    $platKey.Close()
                    if (-not $v) { continue }
                    $file = Expand-ShortPath ($v -replace '\\\d+$', '').Trim('"')
                    if ($file.StartsWith($installRoot, [StringComparison]::OrdinalIgnoreCase) -and
                        [IO.Path]::GetExtension($file) -ne '.tlb' -and (Test-Path -LiteralPath $file)) {
                        [void]$embedded.Add($file)
                    }
                }
            }
            $versionKey.Close()
        }
        $libKey.Close()
    }
    $typeLib.Close()
    Write-Host ("Embedded typelibs: {0} ({1})" -f $embedded.Count, (($embedded | ForEach-Object { Split-Path -Leaf $_ }) -join ', '))

    New-Item -ItemType Directory -Force $inventory | Out-Null
    $dumpArgs = @('--dir', $ProgramDir, '--out', $apiJson, '--typelibs', (Join-Path $inventory 'typelibs.json'))
    foreach ($f in $embedded) { $dumpArgs += @('--file', $f) }
    & dotnet run -c Release --project (Join-Path $PSScriptRoot 'ApiDump') -- @dumpArgs
    if ($LASTEXITCODE -ne 0) { throw "ApiDump failed ($LASTEXITCODE)." }
}

$sdkArgs = @('--db', $apiJson, '--out', (Join-Path $inventory 'sdk'))
if ($Project) { $sdkArgs += @('--project', $Project) }
& $py.Source -I (Join-Path $PSScriptRoot 'build_sdk.py') @sdkArgs
if ($LASTEXITCODE -ne 0) { throw "build_sdk.py failed ($LASTEXITCODE)." }
Write-Host "Done: $(Join-Path $inventory 'sdk\README.md')"
