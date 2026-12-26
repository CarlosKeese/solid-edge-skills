<#
.SYNOPSIS
  Builds the local Solid Edge API reference of this machine: api.json + a browsable SDK (Markdown).

.DESCRIPTION
  1. Finds the Program folder of the installed Solid Edge (or use -ProgramDir).
  2. Finds the type libraries EMBEDDED in .dll/.exe/.dcx: PropAuto.dll and SEScreenCapture.dll by name, the
     others through the HKCR\TypeLib entries that point into the install.
  3. Compiles ApiDump with the C# compiler that ships with Windows (.NET Framework 4.x) and runs it (REGKIND_NONE;
     Solid Edge does not need to be open or licensed). Nothing to install: no Python, no .NET SDK, no internet.
     In the inventory folder - SOLID_EDGE_COM_DATA, or ~\.solid-edge-com - it writes:
       api.json, typelibs.json   the full record, which apiq.py queries when there is Python
       sdk\                      one page per object: official description, direction of each parameter, measured
                                 notes and a link to the Siemens page
  Everything is generated per machine and per Solid Edge version. Do not commit it: the text is Siemens'.

.PARAMETER Project
  Folder of a project whose own measured notes go into the pages (docs\MEMORIA_SOLID_EDGE_COM.md,
  docs\INTER-PART.md). Default: APIQ_PROJECT, if set.

.PARAMETER SkipDump
  Accepted for older callers and ignored: the whole run takes seconds, and pages and api.json never disagree.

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

if ($SkipDump) { Write-Host '-SkipDump is no longer needed: everything is read again.' }
if (-not $Project) { $Project = $env:APIQ_PROJECT }

# the same folder as inventory_dir() in apiq.py
$inventory = $env:SOLID_EDGE_COM_DATA
if (-not $inventory) { $inventory = '~\.solid-edge-com' }
if ($inventory -match '^~(?=$|[\\/])') { $inventory = $env:USERPROFILE + $inventory.Substring(1) }

# absolute (ApiDump does not see PowerShell's current folder) and with no final \ (it would escape the closing quote)
function Resolve-Folder([string]$Path) {
    if (-not $Path) { return $Path }
    return $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Path).TrimEnd('\', '/')
}
$inventory = Resolve-Folder $inventory
$Project = Resolve-Folder $Project
$ProgramDir = Resolve-Folder $ProgramDir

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

$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path $csc)) { throw "C# compiler not found: $csc. It is part of the .NET Framework 4.x of 64-bit Windows." }
$bin = Join-Path $inventory 'bin'
New-Item -ItemType Directory -Force $bin | Out-Null
$exe = Join-Path $bin 'ApiDump.exe'
& $csc /nologo /codepage:65001 /platform:x64 /optimize+ "/out:$exe" (Join-Path $PSScriptRoot 'ApiDump\*.cs')
if ($LASTEXITCODE -ne 0) { throw "ApiDump did not compile ($LASTEXITCODE)." }

$sdk = Join-Path $inventory 'sdk'
$dumpArgs = @('--dir', $ProgramDir, '--out', (Join-Path $inventory 'api.json'), '--typelibs', (Join-Path $inventory 'typelibs.json'),
    '--sdk', $sdk, '--skill', (Split-Path -Parent $PSScriptRoot))
foreach ($f in $embedded) { $dumpArgs += @('--file', $f) }
if ($Project) { $dumpArgs += @('--project', $Project) }
& $exe @dumpArgs
if ($LASTEXITCODE -ne 0) { throw "ApiDump failed ($LASTEXITCODE)." }
Write-Host "Done: $(Join-Path $sdk 'README.md')"
