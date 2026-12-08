# Ручная сборка решения MetagraphLinq без NuGet restore
# (в песочнице агента NuGet падает на резолюции системных папок).
# На обычной машине достаточно: dotnet build
$ErrorActionPreference = 'Stop'

$dotnet = 'C:\Program Files\dotnet\dotnet.exe'
$csc    = 'C:\Program Files\dotnet\sdk\10.0.300\Roslyn\bincore\csc.dll'
$refDir = 'C:\Program Files\dotnet\packs\Microsoft.NETCore.App.Ref\10.0.8\ref\net10.0'
$root   = Split-Path -Parent $MyInvocation.MyCommand.Path
$out    = Join-Path $root 'build'
New-Item -ItemType Directory -Force -Path $out | Out-Null

$refs = (Get-ChildItem "$refDir\*.dll" | ForEach-Object { "-r:`"$($_.FullName)`"" }) -join ' '

function Invoke-Csc([string]$argsLine) {
    $psi = New-Object System.Diagnostics.ProcessStartInfo
    $psi.FileName = $dotnet
    $psi.Arguments = "exec `"$csc`" -nologo -nullable:enable -langversion:latest $refs $argsLine"
    $psi.RedirectStandardOutput = $true
    $psi.RedirectStandardError = $true
    $psi.UseShellExecute = $false
    $p = [System.Diagnostics.Process]::Start($psi)
    $stdout = $p.StandardOutput.ReadToEnd()
    $stderr = $p.StandardError.ReadToEnd()
    $p.WaitForExit()
    if ($stdout) { Write-Host $stdout }
    if ($stderr) { Write-Host $stderr -ForegroundColor Red }
    if ($p.ExitCode -ne 0) { throw "csc failed with code $($p.ExitCode)" }
}

Write-Host '== FuzzyLib =='
Invoke-Csc "-target:library -out:`"$out\FuzzyLib.dll`" -recurse:`"$root\src\FuzzyLib\*.cs`""

Write-Host '== MetaGraph =='
Invoke-Csc "-target:library -out:`"$out\MetaGraph.dll`" -r:`"$out\FuzzyLib.dll`" -recurse:`"$root\src\MetaGraph\*.cs`""

Write-Host '== MetaGraph.Demo =='
Invoke-Csc "-target:exe -out:`"$out\MetaGraph.Demo.dll`" -r:`"$out\FuzzyLib.dll`" -r:`"$out\MetaGraph.dll`" -recurse:`"$root\src\MetaGraph.Demo\*.cs`""

@'
{
  "runtimeOptions": {
    "tfm": "net10.0",
    "framework": { "name": "Microsoft.NETCore.App", "version": "10.0.8" }
  }
}
'@ | Set-Content -Encoding utf8 "$out\MetaGraph.Demo.runtimeconfig.json"

Write-Host "`nСборка готова: $out" -ForegroundColor Green
